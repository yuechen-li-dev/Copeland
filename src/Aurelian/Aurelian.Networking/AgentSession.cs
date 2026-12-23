using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Aurelian.World.Agents;

namespace Aurelian.Networking;

/// <summary>
/// One authority, one simulation thread. Only sending already projected datagrams runs in parallel.
/// A session without a listen address needs no sockets.
/// </summary>
public sealed class AgentSession<TView, TIntent, TResult> : IDisposable
{
    private sealed class Slot(string actor, int index)
    {
        public readonly AgentSeat Seat = new(actor);
        public readonly int Index = index;
        public SeatLease Lease;
        public AgentChannel<TView, TIntent, TResult>? Local;
        public SeatInvitation? Ticket;
        public SocketAddress? Endpoint;
        public long LastHeard;
        public long LastHello;
        public bool Leaving;
        public long? ClearAt;
        public long LastInput;
        public AgentRequest<TIntent>? Input;
        public AgentRequest<TIntent>? Command;
        public CommandReceipt<TResult>? Receipt;
        public byte[]? Snapshot;
        public byte[]? Reply;
        public bool Connected => Local != null || Endpoint != null;
    }

    private sealed class Outbound(Socket socket, Slot[] slots) : IPublicationShard
    {
        private int dropped;
        public int Count => slots.Length;
        public int Dropped => dropped;

        public void PublishBatch(int first, int end)
        {
            for (int i = first; i < end; i++)
            {
                Slot slot = slots[i];
                if (slot.Endpoint == null) continue;
                if (slot.Reply != null && !SessionWire.Send(socket, slot.Reply, slot.Endpoint))
                    Interlocked.Increment(ref dropped);
                slot.Reply = null;
                if (slot.Snapshot != null && !SessionWire.Send(socket, slot.Snapshot, slot.Endpoint))
                    Interlocked.Increment(ref dropped);
            }
        }

        public void CommitBatches(int tick) { }
    }

    private readonly ISessionGame<TView, TIntent, TResult> game;
    private readonly ISessionCodec<TView, TIntent>? codec;
    private readonly Slot[] slots;
    private readonly Dictionary<string, Slot> actors;
    private readonly Dictionary<Guid, Slot> connections = [];
    private readonly Priorities priorities;
    private readonly int timeout;
    private readonly Socket? socket;
    private readonly SocketAddress? source;
    private readonly Outbound? outbound;
    private readonly PublicationBatches? batches;
    private readonly byte[] revisionKey = RandomNumberGenerator.GetBytes(32);
    private int nextView;
    private bool disposed;

    public AgentSession(ISessionGame<TView, TIntent, TResult> game, IEnumerable<string> actorIds,
        IPEndPoint? listen = null, int timeoutTicks = 120, int batchSize = 64,
        ISessionCodec<TView, TIntent>? codec = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeoutTicks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        this.game = game;
        this.codec = codec;
        timeout = timeoutTicks;
        slots = AgentAuthoring.OrderDeclarations(actorIds, id => id)
            .Select((id, index) => new Slot(id, index)).ToArray();
        if (slots.Length == 0) throw new ArgumentException("A session needs at least one actor.", nameof(actorIds));
        actors = slots.ToDictionary(slot => slot.Seat.ActorId, StringComparer.Ordinal);
        priorities = new(slots.Length, Scheduling.Grouped);
        if (listen != null)
        {
            source = new SocketAddress(listen.AddressFamily);
            socket = SessionWire.Open(listen);
            outbound = new(socket, slots);
            batches = new([outbound], batchSize, new ParallelOptions());
        }
    }

    public IPEndPoint? EndPoint => (IPEndPoint?)socket?.LocalEndPoint;
    public int Tick { get; private set; }
    public int PriorityEvents => priorities.Events;
    public int PriorityDecisions => priorities.Calls;
    public int DroppedSends => outbound?.Dropped ?? 0;
    public long RejectedPackets { get; private set; }
    public long ReplayedReceipts { get; private set; }
    /// <summary>Application datagrams per publication, in bytes. Local views and reliable receipts are exempt.</summary>
    public long ViewByteBudget
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = long.MaxValue;
    public long ScheduledViewBytes { get; private set; }
    public long ThrottledViews { get; private set; }
    public event Action<Resolution<TIntent, TResult>>? Resolved;

    public bool Connected(SeatLease lease) =>
        actors.TryGetValue(lease.ActorId, out var slot) && slot.Lease == lease && slot.Connected;

    public AgentChannel<TView, TIntent, TResult> AttachLocal(string actor, string participant, ControllerKind kind)
    {
        Slot slot = Assign(actor, participant, kind);
        var lease = slot.Lease;
        slot.Local = new(lease, game.Describe, (submission, _) => Stage(slot, submission));
        return slot.Local;
    }

    public SeatInvitation Invite(string actor, string participant, ControllerKind kind)
    {
        if (socket == null) throw new InvalidOperationException("Supply a listen endpoint for remote agents.");
        Slot slot = Assign(actor, participant, kind);
        slot.Ticket = new(slot.Lease, Guid.NewGuid(), RandomNumberGenerator.GetBytes(32));
        connections.Add(slot.Ticket.Binding, slot);
        return slot.Ticket with { Secret = slot.Ticket.Secret.ToArray() };
    }

    private Slot Assign(string actor, string participant, ControllerKind kind)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(participant);
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        Slot slot = actors[actor];
        if (slot.Seat.Owner != null) Release(slot.Lease);
        slot.Lease = slot.Seat.Assign(participant, kind);
        slot.LastHeard = Tick;
        priorities.Reset(slot.Index);
        return slot;
    }

    public bool Release(SeatLease lease)
    {
        if (!actors.TryGetValue(lease.ActorId, out var slot) || !slot.Seat.Release(lease)) return false;
        if (slot.Ticket != null) connections.Remove(slot.Ticket.Binding);
        slot.Local?.Close();
        slot.Local = null;
        slot.Ticket = null;
        slot.Endpoint = null;
        slot.Input = slot.Command = null;
        slot.Receipt = null;
        slot.Snapshot = slot.Reply = null;
        slot.ClearAt = null;
        slot.LastInput = slot.LastHello = 0;
        slot.Leaving = false;
        game.ClearInput(lease.ActorId);
        return true;
    }

    // The host can verify even an old observation without retaining every past view.
    // Session-private key, stable actor index, assignment generation and observation tick.
    private Guid Revision(Slot slot, long tick)
    {
        Span<byte> data = stackalloc byte[20];
        BinaryPrimitives.WriteInt32LittleEndian(data, slot.Index);
        BinaryPrimitives.WriteInt64LittleEndian(data[4..], slot.Lease.Generation);
        BinaryPrimitives.WriteInt64LittleEndian(data[12..], tick);
        Span<byte> tag = stackalloc byte[32];
        HMACSHA256.HashData(revisionKey, data, tag);
        return new Guid(tag[..16]);
    }

    private bool Stage(Slot slot, Submission<TIntent> submission)
    {
        var request = submission.Request;
        if (!slot.Connected || request.Seat != slot.Lease || request.Sequence <= 0 ||
            request.ObservedTick < 0 || request.ObservedTick > Tick || request.Intent is null ||
            submission.Revision != Revision(slot, request.ObservedTick) ||
            game.Describe(request.Intent) is not { } rule || rule.MaximumAge < 0)
            return false;

        if (rule.Delivery == IntentDelivery.LatestInput)
        {
            if (request.Sequence <= (slot.Input?.Sequence ?? slot.LastInput)) return false;
            slot.Input = request;
        }
        else if (rule.Delivery == IntentDelivery.OrderedCommand)
        {
            long previous = slot.Receipt?.Sequence ?? 0;
            if (slot.Receipt is { } cached && request.Sequence == previous)
            {
                Reply(slot, cached);
                ReplayedReceipts++;
                return true;
            }
            if (request.Sequence != previous + 1) return false;
            if (slot.Command.HasValue) return true;
            slot.Command = request;
        }
        else return false;
        slot.LastHeard = Tick;
        return true;
    }

    /// <summary>Bounded nonblocking ingress. No game mutation before Advance.</summary>
    public void Pump(int maxPackets = 1024)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (socket == null) return;
        Span<byte> buffer = stackalloc byte[SessionWire.Limit + 1];
        for (int i = 0; i < maxPackets; i++)
        {
            try
            {
                int size = socket.ReceiveFrom(buffer, SocketFlags.None, source!);
                if (!Receive(buffer[..size], source!)) RejectedPackets++;
            }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.MessageSize)
            {
                RejectedPackets++;
            }
            catch (SocketException e) when (SessionWire.Transient(e.SocketErrorCode))
            {
                break;
            }
        }
    }

    private bool Receive(ReadOnlySpan<byte> packet, SocketAddress sender)
    {
        if (!connections.TryGetValue(SessionWire.Binding(packet), out var slot) ||
            !SessionWire.Authenticate(slot.Ticket!, packet, out var kind) ||
            (slot.Endpoint != null && !slot.Endpoint.Equals(sender))) return false;

        if (slot.Leaving) return false;
        if (kind == PacketKind.Leave && slot.Endpoint != null &&
            SessionWire.TryRead(packet, out long goodbye) && goodbye > slot.LastHello)
        {
            slot.Leaving = true;
            return true;
        }
        if (kind == PacketKind.Hello)
        {
            if (!SessionWire.TryRead(packet, out long hello) || hello <= slot.LastHello) return false;
            if (slot.Endpoint == null)
            {
                slot.Endpoint = new SocketAddress(sender.Family, sender.Size);
                sender.Buffer.Span[..sender.Size].CopyTo(slot.Endpoint.Buffer.Span);
            }
            slot.LastHello = hello;
            slot.LastHeard = Tick;
            return true;
        }
        return SessionWire.ReadIntent(slot.Ticket!, kind, packet, codec, out var submission) && Stage(slot, submission);
    }

    /// <summary>Project once on the simulation thread, then send independent full views.</summary>
    public void Publish()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        foreach (var slot in slots)
        {
            if (!slot.Connected) continue;
            var priority = priorities.Update(slot.Index, game.Interest(slot.Seat.ActorId), Tick);
            var observation = slot.Seat.Observe(slot.Seat.Owner!, Tick, actor => game.Project(actor, priority));
            var view = new IssuedView<TView>(observation, Revision(slot, Tick));
            if (slot.Local != null) slot.Local.Observe(view);
            else slot.Snapshot = SessionWire.View(slot.Ticket!, view, codec);
        }
        if (connections.Count == 0) return;
        BudgetViews();
        batches!.Publish(Tick);
    }

    // Rotate at the first unsent view. Keep no backlog of stale observations.
    private void BudgetViews()
    {
        long remaining = ViewByteBudget;
        int firstMiss = -1;
        int index = nextView;
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[index];
            if (slot.Snapshot is { } packet)
            {
                if (packet.Length <= remaining)
                {
                    remaining -= packet.Length;
                    ScheduledViewBytes += packet.Length;
                }
                else
                {
                    // An oversize packet can never use the first slot. Do not
                    // let it pin the cursor and starve later eligible seats.
                    if (firstMiss < 0 && packet.Length <= ViewByteBudget)
                        firstMiss = index;
                    slot.Snapshot = null;
                    ThrottledViews++;
                }
            }
            if (++index == slots.Length) index = 0;
        }
        if (firstMiss >= 0) nextView = firstMiss;
    }

    /// <summary>Resolve commands then latest controls in ordinal actor order. Never wait for a peer.</summary>
    public void Advance()
    {
        ResolvePending(1024);
        game.Step(Tick);
        PublishNextTick();
    }

    // NetworkLab can join disjoint input buffers before a shared world step.
    // A session still has exactly one owner at each phase boundary.
    internal void ResolvePending(int packetBudget)
    {
        Pump(packetBudget);
        foreach (var slot in slots)
        {
            if (slot.Leaving || (slot.Ticket != null && Tick - slot.LastHeard >= timeout))
                Release(slot.Lease);
            if (!slot.Connected) continue;
            if (slot.Command is { } command) Resolve(slot, command, IntentDelivery.OrderedCommand);
            if (slot.Input is { } input) Resolve(slot, input, IntentDelivery.LatestInput);
            slot.Command = slot.Input = null;
            if (slot.ClearAt <= Tick)
            {
                game.ClearInput(slot.Lease.ActorId);
                slot.ClearAt = null;
            }
        }
    }

    internal void PublishNextTick()
    {
        Tick = checked(Tick + 1);
        Publish();
    }

    private void Resolve(Slot slot, AgentRequest<TIntent> request, IntentDelivery delivery)
    {
        if (game.Describe(request.Intent) is not { } rule || rule.Delivery != delivery) return;
        var status = slot.Seat.Admit(slot.Seat.Owner!, request, delivery, Tick, rule.MaximumAge);
        TResult? result = default;
        if (status == Admission.Admitted)
        {
            result = game.Resolve(slot.Lease.ActorId, request.Intent);
            if (delivery == IntentDelivery.LatestInput)
                slot.ClearAt = request.ObservedTick + rule.MaximumAge + 1;
        }
        if (delivery == IntentDelivery.OrderedCommand)
        {
            var receipt = new CommandReceipt<TResult>(request.Sequence, status, result);
            slot.Receipt = receipt;
            Reply(slot, receipt);
        }
        else slot.LastInput = request.Sequence;
        Resolved?.Invoke(new(Tick, request, delivery, status, result));
    }

    private static void Reply(Slot slot, CommandReceipt<TResult> receipt)
    {
        if (slot.Local != null) slot.Local.Complete(receipt);
        else slot.Reply = SessionWire.Encode(slot.Ticket!, PacketKind.Receipt, receipt);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        socket?.Dispose();
        foreach (var slot in slots)
            if (slot.Seat.Owner != null) Release(slot.Lease);
    }
}

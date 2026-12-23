using System.Net;
using System.Net.Sockets;
using Aurelian.World.Agents;
using Xunit;

namespace Aurelian.Networking.Tests;

public sealed class SessionTests
{
    private readonly record struct Action(int Value, bool Command = false);
    private readonly record struct View(string Name, int Total, Priority Priority);

    private sealed class Game : ISessionGame<View, Action, int>
    {
        public Dictionary<string, int> Held { get; } = [];
        public List<string> Log { get; } = [];
        public Signals Flags { get; set; }
        public int Total { get; private set; }

        public IntentRule? Describe(Action intent)
        {
            if (intent.Value is < 0 or > 10) return null;
            if (intent.Command) return new(IntentDelivery.OrderedCommand, 2);
            return new(IntentDelivery.LatestInput, 1);
        }

        public Signals Interest(string actorId) => Flags;
        public View Project(string actorId, Priority priority) => new(actorId, Total, priority);

        public int Resolve(string actorId, Action intent)
        {
            Log.Add($"{actorId}/{intent.Value}");
            if (intent.Command) Total += intent.Value;
            else Held[actorId] = intent.Value;
            return Total;
        }

        public void ClearInput(string actorId) => Held.Remove(actorId);
        public void Step(long tick) => Total += Held.Values.Sum();
    }

    private static IPEndPoint Loopback => new(IPAddress.Loopback, 0);

    private static void Until(Func<bool> predicate)
    {
        Assert.True(SpinWait.SpinUntil(predicate, TimeSpan.FromSeconds(3)), "Timed out pumping loopback.");
    }

    [Fact]
    public void ViewBudgetRotatesSeatsAndDoesNotBlockCommandsOrLocalViews()
    {
        var game = new Game();
        using var host = new AgentSession<View, Action, int>(game, ["a", "b", "c"], Loopback);
        var local = host.AttachLocal("c", "human", ControllerKind.Human);
        var a = host.Invite("a", "one", ControllerKind.Dominatus);
        var b = host.Invite("b", "two", ControllerKind.Dominatus);
        using var first = new RemoteAgent<View, Action, int>(host.EndPoint!, a, game.Describe);
        using var second = new RemoteAgent<View, Action, int>(host.EndPoint!, b, game.Describe);
        Until(() =>
        {
            host.Pump();
            return host.Connected(a.Seat) && host.Connected(b.Seat);
        });
        host.Publish();
        Until(() =>
        {
            first.Pump();
            second.Pump();
            return first.Channel.Latest.HasValue && second.Channel.Latest.HasValue;
        });
        long pair = host.ScheduledViewBytes;
        host.ViewByteBudget = pair - 1;
        host.Advance();
        Until(() =>
        {
            first.Pump();
            return first.Channel.Latest?.Tick == 1;
        });
        Assert.True(first.Channel.TrySubmit(first.Channel.Latest!.Value, new(3, true)));
        host.Advance();
        Until(() =>
        {
            first.Pump();
            second.Pump();
            return !first.Channel.CommandPending && second.Channel.Latest?.Tick == 2;
        });
        Assert.Equal(1, first.Channel.Latest?.Tick);
        Assert.Equal(3, second.Channel.Latest?.View.Total);
        Assert.Equal(2, host.ThrottledViews);
        host.ViewByteBudget = 0;
        host.Advance();
        Assert.Equal(3, local.Latest?.Tick);
        Assert.Equal(4, host.ThrottledViews);
        Assert.Throws<ArgumentOutOfRangeException>(() => host.ViewByteBudget = -1);
    }

    [Fact]
    public void LocalAndRemoteShareOneOrderedSimulationAndSeatSpecificViews()
    {
        var game = new Game();
        using var host = new AgentSession<View, Action, int>(game, ["z", "a"], Loopback);
        var local = host.AttachLocal("z", "human", ControllerKind.Human);
        var invitation = host.Invite("a", "agent", ControllerKind.Dominatus);
        using var remote = new RemoteAgent<View, Action, int>(host.EndPoint!, invitation, game.Describe);
        Until(() =>
        {
            host.Pump();
            return host.Connected(invitation.Seat);
        });
        host.Publish();
        Until(() =>
        {
            remote.Pump();
            return remote.Channel.Latest.HasValue;
        });
        var mine = local.Latest!.Value;
        var theirs = remote.Channel.Latest!.Value;
        Assert.Equal("z", mine.View.Name);
        Assert.Equal("a", theirs.View.Name);
        Assert.False(local.TrySubmit(theirs, new(2)));
        Assert.False(local.TrySubmit(mine, new(11)));
        Assert.True(local.TrySubmit(mine, new(1)));
        Assert.True(local.TrySubmit(mine, new(3)));
        Assert.True(remote.Channel.TrySubmit(theirs, new(4)));
        Assert.True(remote.Channel.TrySubmit(theirs, new(5, true)));
        Assert.False(remote.Channel.TrySubmit(theirs, new(6, true)));
        host.Advance();
        Until(() =>
        {
            remote.Pump();
            return !remote.Channel.CommandPending && remote.Channel.Latest?.Tick == 1;
        });
        Assert.Equal(["a/5", "a/4", "z/3"], game.Log);
        Assert.Equal(12, local.Latest?.View.Total);
        Assert.Equal(12, remote.Channel.Latest?.View.Total);
        Assert.True(remote.Channel.TryTakeReceipt(out var receipt));
        Assert.Equal(new CommandReceipt<int>(1, Admission.Admitted, 5), receipt);
        Assert.Equal(1, host.PriorityDecisions);
        Assert.Equal(2, host.PriorityEvents);
        game.Flags = Signals.Focus | Signals.Limited;
        host.Advance();
        Assert.Equal(Priority.Conserve, local.Latest?.View.Priority);
        Assert.Equal(2, host.PriorityDecisions);
        Assert.Equal(19, game.Total);
        host.Advance();
        Assert.Empty(game.Held);
        Assert.Equal(19, game.Total);
    }

    [Fact]
    public void TransferClearsHeldControlsAndQueuedActionsWithoutRecreatingTheActor()
    {
        var game = new Game();
        using var host = new AgentSession<View, Action, int>(game, ["car"]);
        Assert.Null(host.EndPoint);
        var first = host.AttachLocal("car", "owner", ControllerKind.Human);
        host.Publish();
        Assert.True(first.TrySubmit(first.Latest!.Value, new(7)));
        host.Advance();
        var observation = first.Latest!.Value;
        Assert.True(first.TrySubmit(observation, new(9, true)));
        Assert.True(first.TrySubmit(observation, new(8)));
        var next = host.AttachLocal("car", "owner", ControllerKind.LanguageModel);
        Assert.Null(first.Latest);
        Assert.False(first.TrySubmit(observation, new(2)));
        Assert.False(host.Release(first.Seat));
        Assert.Empty(game.Held);
        host.Advance();
        Assert.Equal(7, game.Total);
        Assert.Equal(2, next.Seat.Generation);
        Assert.True(next.TrySubmit(next.Latest!.Value, new(4, true)));
        host.Advance();
        Assert.True(next.TryTakeReceipt(out var receipt));
        Assert.Equal(1, receipt.Sequence);
        Assert.Equal(11, game.Total);
    }

    [Fact]
    public void BatchesReachEveryDistinctClientAndSilenceRevokesLeases()
    {
        var game = new Game();
        var names = Enumerable.Range(0, 130).Select(i => $"driver-{i}").ToArray();
        using var host = new AgentSession<View, Action, int>(game, names, Loopback, timeoutTicks: 3);
        var clients = new List<RemoteAgent<View, Action, int>>();
        try
        {
            foreach (var name in names)
            {
                var invitation = host.Invite(name, name, ControllerKind.Replay);
                clients.Add(new(host.EndPoint!, invitation, game.Describe));
            }
            Until(() =>
            {
                host.Pump();
                return clients.All(c => host.Connected(c.Channel.Seat));
            });
            host.Publish();
            Until(() =>
            {
                foreach (var client in clients) client.Pump();
                return clients.All(c => c.Channel.Latest.HasValue);
            });
            foreach (var client in clients)
            {
                var observation = client.Channel.Latest!.Value;
                Assert.Equal(client.Channel.Seat.ActorId, observation.View.Name);
                Assert.True(client.Channel.TrySubmit(observation, new(1)));
            }
            host.Advance();
            Assert.Equal(130, game.Total);
            Assert.Equal(1, host.PriorityDecisions);
            for (int i = 0; i < 4; i++) host.Advance();
            Assert.All(clients, c => Assert.False(host.Connected(c.Channel.Seat)));
            Assert.Empty(game.Held);
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }
    }

    [Fact]
    public void LeavingDiscardsQueuedActionsAndAnotherSessionCannotReuseTheInvitation()
    {
        var game = new Game();
        using var session = new AgentSession<View, Action, int>(game, ["car"], Loopback);
        var invite = session.Invite("car", "driver", ControllerKind.Human);
        using var client = new RemoteAgent<View, Action, int>(session.EndPoint!, invite, game.Describe);
        Until(() =>
        {
            session.Pump();
            return session.Connected(invite.Seat);
        });
        session.Publish();
        Until(() =>
        {
            client.Pump();
            return client.Channel.Latest.HasValue;
        });
        Assert.True(client.Channel.TrySubmit(client.Channel.Latest!.Value, new(5)));
        session.Advance();
        Assert.Equal(5, game.Total);
        Assert.True(client.Channel.TrySubmit(client.Channel.Latest.Value, new(2, true)));
        client.Dispose();
        session.Advance();
        Assert.False(session.Connected(invite.Seat));
        Assert.Empty(game.Held);
        Assert.Equal(5, game.Total);

        using var next = new AgentSession<View, Action, int>(game, ["car"], Loopback);
        var replacement = next.Invite("car", "driver", ControllerKind.Human);
        Assert.Equal(invite.Seat, replacement.Seat);
        using var old = new RemoteAgent<View, Action, int>(next.EndPoint!, invite, game.Describe);
        Until(() =>
        {
            next.Pump();
            return next.RejectedPackets > 0;
        });
        Assert.False(next.Connected(replacement.Seat));
    }

    [Fact]
    public void LostCommandRetransmitsTheOriginalObservationAndSequence()
    {
        var game = new Game();
        using var host = new AgentSession<View, Action, int>(game, ["car"], Loopback);
        var invitation = host.Invite("car", "driver", ControllerKind.Dominatus);
        using var server = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        server.Bind(Loopback);
        server.ReceiveTimeout = 3000;
        using var remote = new RemoteAgent<View, Action, int>((IPEndPoint)server.LocalEndPoint!,
            invitation, game.Describe);
        byte[] data = new byte[SessionWire.Limit];
        EndPoint peer = Loopback;
        server.ReceiveFrom(data, ref peer);
        var view = new IssuedView<View>(new(invitation.Seat, 2, new("car", 7, Priority.Track)), Guid.NewGuid());
        server.SendTo(SessionWire.Encode(invitation, PacketKind.View, view), peer);
        Until(() =>
        {
            remote.Pump();
            return remote.Channel.Latest.HasValue;
        });
        Assert.True(remote.Channel.TrySubmit(remote.Channel.Latest!.Value, new(3, true)));
        byte[] ReadIntent()
        {
            while (true)
            {
                int bytes = server.Receive(data);
                if (SessionWire.Authenticate(invitation, data.AsSpan(0, bytes), out var kind)
                    && kind == PacketKind.Intent)
                    return data[..bytes];
            }
        }
        byte[] dropped = ReadIntent();
        var newer = view with { Observation = view.Observation with { Tick = 3 }, Revision = Guid.NewGuid() };
        server.SendTo(SessionWire.Encode(invitation, PacketKind.View, newer), peer);
        Until(() =>
        {
            remote.Pump();
            return remote.Retries > 0;
        });
        Assert.Equal(3, remote.Channel.Latest?.Tick);
        Assert.Equal(dropped, ReadIntent());
    }

    [Fact]
    public void RetransmissionReplaysOneResultAndInvalidRequestsCannotConsumeSequence()
    {
        var game = new Game();
        using var host = new AgentSession<View, Action, int>(game, ["car"], Loopback);
        var ticket = host.Invite("car", "remote", ControllerKind.Dominatus);
        using var client = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        client.ReceiveTimeout = 3000;
        client.Connect(host.EndPoint!);
        client.Send(SessionWire.Encode(ticket, PacketKind.Hello, 1L));
        Until(() =>
        {
            host.Pump();
            return host.Connected(ticket.Seat);
        });
        host.Publish();
        byte[] buffer = new byte[SessionWire.Limit];
        int size = client.Receive(buffer);
        Assert.True(SessionWire.TryRead(buffer.AsSpan(0, size), out IssuedView<View> view));
        byte[] Command(long sequence, long tick, Guid proof, int value = 3)
        {
            var request = new AgentRequest<Action>(ticket.Seat, tick, sequence, new(value, true));
            return SessionWire.Encode(ticket, PacketKind.Intent, new Submission<Action>(request, proof));
        }
        byte[] valid = Command(1, 0, view.Revision);
        byte[] tampered = valid.ToArray();
        tampered[^1] ^= 1;
        client.Send(tampered);
        client.Send(valid[..12]);
        client.Send(Command(1, 0, Guid.NewGuid()));
        client.Send(Command(1, 0, view.Revision, 99));
        client.Send(Command(2, 0, view.Revision));
        using var impostor = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        impostor.SendTo(valid, host.EndPoint!);
        Until(() =>
        {
            host.Pump();
            return host.RejectedPackets == 6;
        });
        client.Send(valid);
        host.Advance();
        Assert.Equal(3, game.Total);
        // Drop the original receipt and view. The repeated command must not apply again.
        client.Receive(buffer);
        client.Receive(buffer);
        client.Send(valid);
        host.Advance();
        size = client.Receive(buffer);
        Assert.True(SessionWire.Authenticate(ticket, buffer.AsSpan(0, size), out var kind));
        Assert.Equal(PacketKind.Receipt, kind);
        Assert.True(SessionWire.TryRead(buffer.AsSpan(0, size), out CommandReceipt<int> replay));
        Assert.Equal(new CommandReceipt<int>(1, Admission.Admitted, 3), replay);
        Assert.Equal(1, host.ReplayedReceipts);
        Assert.Single(game.Log);

        host.Advance();
        List<Resolution<Action, int>> trace = [];
        host.Resolved += trace.Add;
        client.Send(Command(2, 1, view.Revision));
        client.Send(Command(2, 0, view.Revision));
        host.Advance();
        Assert.Equal(Admission.StaleObservation, Assert.Single(trace).Admission);
        Assert.Equal(7, host.RejectedPackets);
        Assert.Equal(3, game.Total);

        var replacement = host.AttachLocal("car", "human", ControllerKind.Human);
        client.Send(valid);
        host.Advance();
        Assert.True(host.Connected(replacement.Seat));
        Assert.Equal(8, host.RejectedPackets);
        Assert.Single(game.Log);
    }
}

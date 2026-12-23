using Aurelian.World.Agents;
using Dominatus.RTSBenchmark.Simulation;

namespace Aurelian.NetworkLab;

// Each lane owns a socket and disjoint commander slots. All lanes read the
// same committed battle. A lane never runs a private copy of simulation.
internal sealed class FleetLane : IDisposable
{
    private readonly FleetBattle battle;
    private readonly List<RemoteAgent<byte[], FleetOrder, bool>> clients = [];
    private readonly int first;
    private readonly int[] delivered;
    private readonly HashSet<int> sampledEnemies = [];
    private bool limited;

    public AgentSession<byte[], FleetOrder, bool> Host { get; }
    public long Records { get; private set; }
    public int WorstAge { get; private set; }
    public int Echoes { get; private set; }
    public int LimitedTicks { get; private set; }
    public int MinViews => delivered.Min();
    public int MaxViews => delivered.Max();
    public int Views => delivered.Sum();
    public int DistinctEnemiesSeenByFirstPlayer => sampledEnemies.Count;

    public FleetLane(FleetBattle battle, int first, int count, bool packed)
    {
        this.battle = battle;
        this.first = first;
        delivered = new int[count];
        var names = Enumerable.Range(first, count).Select(FleetBattle.Actor).ToArray();
        var codec = packed ? new FleetCodec() : null;
        Host = new(battle, names, new IPEndPoint(IPAddress.Loopback, 0), batchSize: count, codec: codec);
        try
        {
            for (int i = 0; i < count; i++)
            {
                var ticket = Host.Invite(names[i], $"admiral.{first + i}", ControllerKind.Dominatus);
                clients.Add(new(Host.EndPoint!, ticket, battle.Describe, codec));
                if (i % 128 == 127) Host.Pump();
            }
            Host.Pump();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public bool Connect()
    {
        Host.Pump(clients.Count * 2);
        Host.Publish();
        foreach (var client in clients) client.Pump();
        return clients.All(c => c.Channel.Latest.HasValue);
    }

    public void ResetCounters()
    {
        Array.Clear(delivered);
        sampledEnemies.Clear();
        Records = WorstAge = Echoes = LimitedTicks = 0;
    }

    public void SendOrders()
    {
        for (int i = 0; i < clients.Count; i++)
        {
            var channel = clients[i].Channel;
            var view = channel.Latest!.Value;
            var bytes = view.View;
            int fleet = first + i;
            if (BinaryPrimitives.ReadInt32LittleEndian(bytes) != fleet)
                throw new InvalidDataException("A fleet view crossed seats.");
            int own = battle.FleetSize;
            int contacts = (bytes.Length - FleetBattle.Header) / FleetBattle.Record - own;
            if (contacts <= 0)
                throw new InvalidDataException("Missing enemy contacts.");
            int phase = (int)(view.Tick / 4 + fleet);
            int contact = own + phase % contacts;
            var enemy = bytes.AsSpan(FleetBattle.Header + contact * FleetBattle.Record);
            int target = battle.Captain(BinaryPrimitives.ReadInt32LittleEndian(enemy));
            var action = (phase % 8) switch
            {
                0 => ShipActionType.Retreat,
                1 => ShipActionType.Advance,
                _ => ShipActionType.FocusFire,
            };
            if (!channel.TrySubmit(view, new(action, target)))
                throw new InvalidDataException("A live fleet order was rejected locally.");
            if (i % 128 == 127) Host.Pump();
        }
        Host.ResolvePending(clients.Count * 3);
    }

    public void Publish(int budget, bool adapt)
    {
        bool conserve = budget > 0 && limited && adapt;
        if (conserve) LimitedTicks++;
        Array.Fill(battle.Limited, conserve, first, clients.Count);
        Host.ViewByteBudget = budget == 0 ? long.MaxValue : (long)budget * clients.Count;
        long prior = Host.ThrottledViews;
        Host.PublishNextTick();
        // Hold the compact profile for this capacity window after actual shedding.
        limited = budget > 0 && (limited || Host.ThrottledViews != prior);
    }

    public void ReceiveViews()
    {
        for (int i = 0; i < clients.Count; i++)
        {
            var client = clients[i];
            long before = client.Channel.Latest!.Value.Tick;
            client.Pump();
            var observation = client.Channel.Latest!.Value;
            WorstAge = Math.Max(WorstAge, checked((int)(Host.Tick - observation.Tick)));
            if (observation.Tick <= before) continue;
            var view = observation.View;
            if (BinaryPrimitives.ReadInt32LittleEndian(view) != first + i)
                throw new InvalidDataException("Unexpected commander.");
            if (BinaryPrimitives.ReadInt32LittleEndian(view.AsSpan(20)) == observation.Tick - 1)
                Echoes++;
            Records += (view.Length - FleetBattle.Header) / FleetBattle.Record;
            if (first + i == 0)
            {
                int start = FleetBattle.Header + battle.FleetSize * FleetBattle.Record;
                for (int offset = start; offset < view.Length; offset += FleetBattle.Record)
                    sampledEnemies.Add(BinaryPrimitives.ReadInt32LittleEndian(view.AsSpan(offset)));
            }
            delivered[i]++;
        }
    }

    public void Dispose()
    {
        foreach (var client in clients) client.Dispose();
        Host.Dispose();
    }
}

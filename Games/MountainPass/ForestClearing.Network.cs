using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Aurelian.Networking;
using Aurelian.World.Agents;

internal static partial class ForestClearing
{
    // N3 is a time trial. Each driver gets the existing car physics on an isolated
    // copy of the stage. The authority owns the common start, clock and standings.
    private enum RaceAction { Ready, Drive, Finish, Recover }
    private readonly record struct RaceIntent(RaceAction Action, RallyInput Input);
    private readonly record struct RaceView(DriverObservation Road, float Station, float? Rival, bool Complete)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public byte[]? Motion { get; init; }
    }
    private sealed record Join(int Port, SeatInvitation Invitation, bool Shared = false);

    private sealed partial class ForestDrive
    {
        public bool Ready { get; set; }
        public bool Confirmed { get; set; }
        public int Contacts { get; private set; }
        public int Inputs { get; set; }
        public float MaxError { get; private set; }
        public bool Finished => finished;
        public float Station => progress;
        public DriverObservation Sensors(bool analog) => ObserveRoad(analog);

        public void ClearDriver()
        {
            controls.Reset();
            held = RallyInput.ReleasedSeat;
        }

        public void Hold(RallyInput input)
        {
            held = input;
            Inputs++;
        }

        public void DriveInterval()
        {
            for (int i = 0; i < 120 / PiperDriver.DecisionsPerSecond && !finished; i++)
            {
                if (Step(ManualCommand(held))) Contacts++;
                MaxError = Math.Max(MaxError, location.Distance);
            }
        }

        public object Standing() => new
        {
            Seconds = stageTicks / 120d, Station, Inputs, Contacts, MaxError, Finished, Confirmed
        };
    }

    private static IntentRule? DescribeRace(RaceIntent intent)
    {
        var input = intent.Input;
        if (intent.Action == RaceAction.Drive)
        {
            if (input.Turn is >= -1 and <= 1 && input.Gas is >= 0 and <= 1 &&
                input.Reverse is >= 0 and <= 1)
                return new(IntentDelivery.LatestInput, 1);
        }
        else if (intent.Action is RaceAction.Ready or RaceAction.Finish && input == default)
        {
            return new(IntentDelivery.OrderedCommand, 16);
        }
        return null;
    }

    private sealed class TimeTrial(ForestDrive local, ForestDrive remote) : ISessionGame<RaceView, RaceIntent, bool>
    {
        public bool Complete => local.Finished && remote.Finished;
        private ForestDrive Car(string actor) => actor == "local" ? local : remote;
        public IntentRule? Describe(RaceIntent intent) => DescribeRace(intent);
        public void ClearInput(string actor) => Car(actor).ClearDriver();

        public Signals Interest(string actor)
        {
            if (Car(actor).Finished) return Signals.Limited;
            if (Math.Abs(local.Station - remote.Station) < 20) return Signals.Focus;
            return Signals.None;
        }

        public RaceView Project(string actor, Priority priority)
        {
            var car = Car(actor);
            var rival = actor == "local" ? remote : local;
            float? rivalStation = priority == Priority.Track ? rival.Station : null;
            return new(car.Sensors(actor == "remote"), car.Station, rivalStation, Complete);
        }

        public bool Resolve(string actor, RaceIntent intent)
        {
            var car = Car(actor);
            switch (intent.Action)
            {
                case RaceAction.Ready:
                    car.Ready = true;
                    return true;
                case RaceAction.Drive when car.Ready && intent.Input.Analog == (actor == "remote"):
                    car.Hold(intent.Input);
                    return true;
                case RaceAction.Finish when Complete:
                    car.Confirmed = true;
                    return true;
                default:
                    return false;
            }
        }

        public void Step(long tick)
        {
            if (!local.Ready || !remote.Ready) return;
            local.DriveInterval();
            remote.DriveInterval();
        }
    }

    private sealed class Entrant(AgentChannel<RaceView, RaceIntent, bool> channel, bool analog, int stride = 1)
    {
        private readonly PiperDriver driver = new();
        private long observed = -1;
        private int receipts;
        public bool Done => receipts == 2;

        public void Think()
        {
            if (channel.TryTakeReceipt(out var receipt))
            {
                if (receipt.Admission != Admission.Admitted || !receipt.Result)
                    throw new InvalidDataException($"Rally command {receipt.Sequence} rejected.");
                receipts++;
            }
            if (Done || channel.Latest is not { } observation || observation.Tick == observed) return;
            bool decide = observed < 0 || observed / stride != observation.Tick / stride;
            observed = observation.Tick;
            var view = observation.View;
            if (!channel.CommandPending && (receipts == 0 || view.Complete))
            {
                var action = receipts == 0 ? RaceAction.Ready : RaceAction.Finish;
                if (!channel.TrySubmit(observation, new(action, default)))
                    throw new InvalidOperationException("Could not queue rally command.");
            }
            if (decide && !view.Road.Finished)
            {
                var input = driver.Think(view.Road).Input(analog);
                if (!channel.TrySubmit(observation, new(RaceAction.Drive, input)))
                    throw new InvalidOperationException("Could not send Piper's controls.");
            }
        }
    }

    public static int RunRemotePiper()
    {
        var join = JsonSerializer.Deserialize<Join>(Console.ReadLine() ?? "")
            ?? throw new InvalidDataException("Missing host invitation.");
        using var link = new RemoteAgent<RaceView, RaceIntent, bool>(
            new IPEndPoint(IPAddress.Loopback, join.Port), join.Invitation, DescribeRace);
        var pilot = new Entrant(link.Channel, analog: true, stride: join.Shared ? 120 / PiperDriver.DecisionsPerSecond : 1);
        var idle = Stopwatch.StartNew();
        long seen = -1;
        while (!pilot.Done)
        {
            link.Pump();
            pilot.Think();
            if (link.Channel.Latest is { } current && current.Tick != seen)
            {
                seen = current.Tick;
                idle.Restart();
            }
            // A first Vulkan frame can compile pipelines before the host pumps its first packet.
            int timeout = join.Shared && seen < 0 ? 60 : 10;
            if (idle.Elapsed.TotalSeconds > timeout) throw new TimeoutException("Remote Piper lost the host.");
            Thread.Sleep(1);
        }
        Console.WriteLine($"Remote Piper confirmed the finish at tick {seen}, {link.Retries} command retries.");
        return 0;
    }

    private static Process StartPeer()
    {
        string executable = Environment.ProcessPath!;
        var options = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
        };
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            options.ArgumentList.Add(typeof(ForestClearing).Assembly.Location);
        options.ArgumentList.Add("--network-peer");
        return Process.Start(options) ?? throw new InvalidOperationException("Cannot start the remote driver.");
    }

    public static int RunNetworkRally(string assets, string file, string output, int speed)
    {
        if (speed is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(speed));
        var pack = RoutePack.Load(file);
        ForestDrive Open() => new(assets, "", pack.Road, true, true, pack.Surfaces, pack);
        using var local = Open();
        using var remote = Open();
        var race = new TimeTrial(local, remote);
        using var session = new AgentSession<RaceView, RaceIntent, bool>(
            race, ["local", "remote"], new IPEndPoint(IPAddress.Loopback, 0));
        var channel = session.AttachLocal("local", "keys", ControllerKind.Dominatus);
        var driver = new Entrant(channel, analog: false);
        var invite = session.Invite("remote", "pad", ControllerKind.Dominatus);
        Directory.CreateDirectory(output);
        using var trace = new StreamWriter(Path.Combine(output, "session.jsonl"));
        session.Resolved += resolution => trace.WriteLine(JsonSerializer.Serialize(resolution));

        using var peer = StartPeer();
        try
        {
            peer.StandardInput.WriteLine(JsonSerializer.Serialize(new Join(session.EndPoint!.Port, invite)));
            peer.StandardInput.Close();
            var join = Stopwatch.StartNew();
            while (!session.Connected(invite.Seat))
            {
                session.Pump();
                if (peer.HasExited || join.Elapsed.TotalSeconds > 10)
                    throw new TimeoutException("The second driver did not join.");
                Thread.Sleep(1);
            }
            session.Publish();
            var period = TimeSpan.FromSeconds(1d / (PiperDriver.DecisionsPerSecond * speed));
            var clock = Stopwatch.StartNew();
            while (!driver.Done || !peer.HasExited)
            {
                if (peer.HasExited && (!remote.Confirmed || peer.ExitCode != 0))
                    throw new InvalidOperationException("Remote Piper left before the finish.");
                if (session.Tick > 4000 || (!remote.Confirmed && !session.Connected(invite.Seat)))
                    throw new TimeoutException("Rally timed out or lost its remote seat.");
                driver.Think();
                var remaining = period - clock.Elapsed;
                if (remaining > TimeSpan.Zero) Thread.Sleep(remaining);
                clock.Restart();
                session.Advance();
            }
            if (!race.Complete || !local.Confirmed || !remote.Confirmed || peer.ExitCode != 0 ||
                local.Inputs == 0 || remote.Inputs == 0)
                throw new InvalidDataException("Incomplete network time trial.");
            var report = new
            {
                Stage = pack.Name, Host = Environment.ProcessId, Peer = peer.Id, Speed = speed,
                session.Tick, session.PriorityDecisions, session.PriorityEvents, session.RejectedPackets,
                session.ReplayedReceipts, session.DroppedSends,
                Local = local.Standing(), Remote = remote.Standing(),
            };
            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(Path.Combine(output, "session.json"), json);
            Console.WriteLine(json);
            return 0;
        }
        finally
        {
            if (!peer.HasExited) peer.Kill();
            peer.WaitForExit();
        }
    }
}

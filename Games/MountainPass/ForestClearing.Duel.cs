using System.Diagnostics;
using System.Net;
using System.Numerics;
using System.Text.Json;
using Aurelian.NativeComposition;
using Aurelian.Networking;
using Aurelian.Physics3D;
using Aurelian.World.Agents;

internal static partial class ForestClearing
{
    private sealed partial class ForestDrive
    {
        private readonly Duel? duel;

        // One authority. Both suspension solves apply forces before the same 120 Hz BEPU step.
        private sealed partial class Duel : ISessionGame<RaceView, RaceIntent, bool>, IDisposable
        {
            private const int Stride = 120 / PiperDriver.DecisionsPerSecond;
            private const float Lane = 1.32f;
            private readonly ForestDrive home;
            private readonly RaycastCar3D rival;
            private readonly RallyControls pedals = new();
            private PhysicsBodyState3D other;
            private RoadSample3D there;
            private RallyInput remoteInput;
            private CarInput3D rivalCommand;
            private AgentSession<RaceView, RaceIntent, bool> session = null!;
            private AgentChannel<RaceView, RaceIntent, bool> channel = null!;
            private SeatInvitation invitation = null!;
            private PiperDriver pilot = new();
            private Process? peer;
            private int decision;
            private bool ready;
            private bool confirmed;
            private int localTime;
            private int rivalTime;
            private int remoteInputs;
            private int humanInputs;
            private int localInputs;
            private int recoveries;
            private int contactTicks;
            private int manualContacts;
            private int resumedInputs;
            private int firstContact;
            private float maxResponse;
            private int stuck;
            private int localStuck;
            private int contactNotice;
            private int lastRemote;

            public RallyModel Model { get; }
            public bool Human { get; private set; }
            public int Ticks { get; private set; }
            public int Countdown { get; private set; }
            public bool Complete => localTime != 0 && rivalTime != 0;
            public bool Confirmed => confirmed;
            public float Gap => home.location.Station - there.Station;
            public bool Contact => contactNotice > 0;
            public int LocalFinish => localTime;
            public int RivalFinish => rivalTime;
            public bool Waiting => !ready;
            public bool Linked => ready && remoteInputs > 0 && (prediction == null || prediction.Ready);
            private bool holdingGrid;
            public bool Lagging => !Complete && rivalTime == 0 && session.Tick - lastRemote > 40;
            public bool Ahead => localTime != 0
                ? rivalTime == 0 || localTime <= rivalTime
                : rivalTime == 0 && Gap >= 0;

            public Duel(ForestDrive home, RallyModel model)
            {
                this.home = home;
                Model = model;
                home.world.AddBody(Chassis("rival"));
                rival = new(home.world, "rival", new(1, 2));
                other = home.world.GetBody("rival");
            }

            public void Start()
            {
                Stop();
                home.Reset(0);
                Place(false, 0);
                Place(true, 0);
                home.chase = Vector3.Zero;
                home.held = remoteInput = default;
                localTime = rivalTime = Ticks = decision = 0;
                localInputs = remoteInputs = humanInputs = recoveries = 0;
                contactTicks = firstContact = contactNotice = stuck = lastRemote = 0;
                manualContacts = resumedInputs = 0;
                maxResponse = 0;
                ready = confirmed = Human = false;
                metrics = Studying ? new PredictionMetrics() : null;
                testPilot = null;
                testControls = default;
                nextTestDecision = 0;
                humanRecoveries = 0;
                resetEpoch = 0;
                handoff = rivalHandoff = Vector3.Zero;
                Countdown = 360;
                pilot = new PiperDriver();
                session = new(this, ["local", "remote"], new IPEndPoint(IPAddress.Loopback, 0), timeoutTicks: 1200);
                if (options != null) session.Resolved += TrackApplied;
                channel = session.AttachLocal("local", "piper-03", ControllerKind.Dominatus);
                invitation = session.Invite("remote", "piper-07", ControllerKind.Dominatus);
                peer = StartPeer();
                peer.StandardInput.WriteLine(JsonSerializer.Serialize(new Join(session.EndPoint!.Port, invitation, true)));
                peer.StandardInput.Close();
                if (options != null) SetHuman(true);
                session.Publish();
            }

            public void Pose() => Model.Pose(RivalPose, rival);

            private void Stop()
            {
                ClosePrediction();
                session?.Dispose();
                if (peer == null) return;
                if (!peer.HasExited) peer.Kill();
                peer.WaitForExit();
                peer.Dispose();
                peer = null;
            }

            public void Dispose()
            {
                Stop();
                predictor?.Dispose();
            }

            public void SetHuman(bool manual)
            {
                if (Human == manual || home.finished) return;
                Human = manual;
                localStuck = 0;
                if (prediction != null)
                {
                    handoff = PlayerPose.Position - home.body.Pose.Position;
                    rivalHandoff = RivalPose.Position - other.Pose.Position;
                }
                ClosePrediction();
                if (manual && options != null) OpenPrediction(options);
                else
                    channel = session.AttachLocal("local", manual ? "device" : "piper-03",
                        manual ? ControllerKind.Human : ControllerKind.Dominatus);
                if (!manual) pilot = new PiperDriver();
                decision = 0;
                session.Publish();
            }

            public void Advance(RallyInput manual)
            {
                if (manual.Active) SetHuman(true);
                if (!confirmed && (peer!.HasExited || session.Tick > 1200 && !session.Connected(invitation.Seat)))
                    throw new IOException("Remote Piper disconnected from the race.");
                if (prediction != null)
                {
                    prediction.Submit(session.Tick, manual, holdingGrid, handoff);
                }
                else if (channel.Latest is { } view && !home.finished && (Human || session.Tick >= decision))
                {
                    RallyInput input = Human ? manual : pilot.Think(view.View.Road).Input(false);
                    if (!channel.TrySubmit(view, new(RaceAction.Drive, input)))
                        throw new InvalidOperationException("Unable to submit local controls.");
                    decision = session.Tick + Stride;
                }
                session.Advance();
                if (options != null) UpdatePresentation();
                if (Ticks > 0 && metrics != null)
                {
                    metrics.ObserveDisplay(Ticks, PlayerPose.Position, prediction?.DisplayEpoch ?? resetEpoch,
                        RivalPose.Position, home.body.Velocity.Linear, other.Velocity.Linear,
                        prediction?.Paired == true, prediction?.ReplayLead ?? 0);
                }
            }

            // Exercise the real link, including the first remote driving sample,
            // while the renderer warms up. Neither race clock may advance here.
            public void PumpGrid()
            {
                holdingGrid = true;
                try
                {
                    Advance(default);
                }
                finally
                {
                    holdingGrid = false;
                }
            }

            public IntentRule? Describe(RaceIntent intent)
            {
                if (options != null && intent.Action == RaceAction.Recover && intent.Input == default)
                    return new(IntentDelivery.OrderedCommand, 120);
                var rule = DescribeRace(intent);
                if (rule == null) return null;
                // The remote pilot sends a full sample every 15 physics ticks.
                return rule.Value with { MaximumAge = intent.Action == RaceAction.Drive ? 40 : 240 };
            }

            public Signals Interest(string actor)
            {
                if (actor == "local" ? home.finished : rivalTime > 0) return Signals.Limited;
                return Math.Abs(Gap) < 24 ? Signals.Focus : Signals.None;
            }

            public RaceView Project(string actor, Priority priority)
            {
                bool remote = actor == "remote";
                var position = remote ? there : home.location;
                float separation = Math.Clamp((20 - Math.Abs(Gap)) / 10, 0, 1);
                float line = (remote ? Lane : -Lane) * separation;
                var sensors = remote
                    ? home.ObserveRoad(true, rival, other, there, rivalTime > 0, line)
                    : home.ObserveRoad(false, home.car, home.body, home.location, home.finished, line);
                float? opponent = null;
                if (priority == Priority.Track) opponent = remote ? home.location.Station : there.Station;
                var view = new RaceView(sensors, position.Station, opponent, Complete);
                if (!remote && prediction != null) view = view with { Motion = Snapshot().Encode() };
                return view;
            }

            public bool Resolve(string actor, RaceIntent intent)
            {
                if (actor == "local" && prediction != null && intent.Action == RaceAction.Recover && !home.finished)
                {
                    humanRecoveries++;
                    Recover(false);
                    return true;
                }
                if (actor == "local" && intent.Action == RaceAction.Drive)
                {
                    home.Hold(intent.Input);
                    if (Human) humanInputs++;
                    else
                    {
                        localInputs++;
                        if (humanInputs > 0) resumedInputs++;
                    }
                    return true;
                }
                if (actor != "remote") return false;
                switch (intent.Action)
                {
                    case RaceAction.Ready:
                        ready = true;
                        return true;
                    case RaceAction.Drive when intent.Input.Analog && ready:
                        remoteInput = intent.Input;
                        remoteInputs++;
                        lastRemote = session.Tick;
                        return true;
                    case RaceAction.Finish when Complete:
                        confirmed = true;
                        return true;
                    default:
                        return false;
                }
            }

            public void ClearInput(string actor)
            {
                if (actor == "local") home.ClearDriver();
                else
                {
                    pedals.Reset();
                    remoteInput = RallyInput.Keys(false, false, false, false, true, false);
                }
            }

            public void Step(long tick)
            {
                if (holdingGrid || !ready || remoteInputs == 0 || Complete) return;
                if (Countdown > 0)
                {
                    Countdown--;
                    return;
                }

                Ticks++;
                if (Ticks == 1) metrics?.Start(tick);
                if (contactNotice > 0) contactNotice--;
                var slip = (rival.Wheels[2].LateralSpeed + rival.Wheels[3].LateralSpeed) * .5f;
                var throttle = pedals.Update(remoteInput, rival.Speed, Dt, slip);
                if (rivalTime > 0) throttle = new(0, 0, 1);
                rivalCommand = throttle;
                rival.Drive(rivalCommand, home.stage!.Contact);
                home.Step(home.ManualCommand(home.held), out var result);
                var prior = other;
                other = home.world.GetBody("rival");
                there = home.road.Nearest(other.Pose.Position.X, other.Pose.Position.Z);
                if (!home.finished) home.stageTicks = Ticks;
                if (home.finished && localTime == 0) home.stageTicks = localTime = Ticks;
                if (rivalTime == 0 && there.Station >= home.road.Length && there.Distance <= home.road.Width * .5f)
                    rivalTime = Ticks;

                foreach (var pair in result.Contacts)
                {
                    if (pair != new PhysicsContactPair3D("car", "rival")) continue;
                    if (firstContact == 0) firstContact = Ticks;
                    contactTicks++;
                    metrics?.Contact(tick + 1);
                    if (Human) manualContacts++;
                    contactNotice = 45;
                    float delta = Vector3.Distance(other.Velocity.Linear, prior.Velocity.Linear);
                    maxResponse = Math.Max(maxResponse, delta);
                }

                if (!home.finished && (Outside(home.body, home.location) || !Human && IsStalled(home.car, ref localStuck)))
                    Recover(false);
                if (rivalTime == 0 && (Outside(other, there) || IsStalled(rival, ref stuck)))
                    Recover(true);
            }

            private static bool Outside(PhysicsBodyState3D state, RoadSample3D at) =>
                at.Distance > 12 || state.Pose.Position.Y < at.Center.Y - 4;

            private static bool IsStalled(RaycastCar3D car, ref int timer)
            {
                timer = car.Speed < 1 ? timer + 1 : 0;
                return timer > 480;
            }

            public void Recover(bool remote)
            {
                float station = remote ? there.Station : home.location.Station;
                if (Math.Abs(Gap) < 7)
                {
                    float opponent = remote ? home.location.Station : there.Station;
                    station = Math.Max(0, Math.Min(station, opponent - 8));
                    // Near the grid there may be no room behind a stopped car.
                    if (opponent < 6) station = opponent + 8;
                }
                Place(remote, station);
                if (!remote)
                {
                    resetEpoch++;
                    handoff = Vector3.Zero;
                }
                recoveries++;
            }

            private void Place(bool remote, float station)
            {
                var at = home.road.At(station);
                var right = Vector3.Normalize(Vector3.Cross(at.Forward, Vector3.UnitY));
                var center = at.Center + right * (remote ? Lane : -Lane);
                float yaw = MathF.Atan2(-at.Forward.X, -at.Forward.Z);
                var pose = new PhysicsPose3D(center + Vector3.UnitY * home.car.RideHeight,
                    Quaternion.CreateFromYawPitchRoll(yaw, MathF.Asin(at.Forward.Y), 0));
                home.world.SetMotion(remote ? "rival" : "car", pose, default);
                var sample = home.road.Nearest(center.X, center.Z);
                if (remote)
                {
                    stuck = 0;
                    rival.Reset();
                    rivalCommand = default;
                    pedals.Reset();
                    other = home.world.GetBody("rival");
                    there = sample;
                }
                else
                {
                    localStuck = 0;
                    home.controls.Reset();
                    home.car.Reset();
                    home.body = home.world.GetBody("car");
                    home.location = sample;
                    home.progress = sample.Station;
                    home.Scene = home.stage!.Window(station);
                    home.chase = Vector3.Zero;
                }
            }

            public void Report(string output, bool checkContact)
            {
                Directory.CreateDirectory(output);
                string report = JsonSerializer.Serialize(new
                {
                    Stage = home.pack!.Name, Host = Environment.ProcessId, Peer = peer!.Id,
                    Ticks, LocalTime = localTime * (double)Dt, RivalTime = rivalTime * (double)Dt,
                    LocalMetres = home.location.Station, RivalMetres = there.Station,
                    LocalInputs = localInputs, RemoteInputs = remoteInputs, HumanInputs = humanInputs,
                    LocalGeneration = channel.Seat.Generation, RemoteGeneration = invitation.Seat.Generation,
                    FirstContact = firstContact, ContactTicks = contactTicks, ManualContactTicks = manualContacts,
                    MaxRivalVelocityChange = maxResponse, ResumedInputs = resumedInputs,
                    Recoveries = recoveries, Complete, RemoteConfirmed = confirmed,
                    session.PriorityDecisions, session.RejectedPackets, session.DroppedSends,
                }, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(Path.Combine(output, "race.json"), report);
                Console.WriteLine(report);
                if (localInputs == 0 || remoteInputs == 0 || Ticks == 0)
                    throw new InvalidDataException("Both Pipers must drive.");
                if (checkContact && (manualContacts == 0 || maxResponse < .2f))
                    throw new InvalidDataException($"Expected manual contact and a velocity change of at least 0.2 m/s. " +
                        $"Observed {manualContacts} manual contact ticks and {maxResponse:F3} m/s.");
                if (checkContact && (humanInputs == 0 || resumedInputs == 0 || Human ||
                    channel.Seat.Generation != 3 || invitation.Seat.Generation != 1))
                    throw new InvalidDataException("Expected Piper to resume after takeover with no remote seat change.");
            }
        }
    }
}

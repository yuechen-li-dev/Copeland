using System.Numerics;
using Aurelian.Networking;
using Aurelian.Physics3D;
using Aurelian.Physics3D.Bepu;
using Aurelian.World.Agents;

internal static partial class ForestClearing
{
    // Keep the complete collision mesh. Only the prediction world's static
    // tree broad phase is local, checked before each replay step for both cars.
    internal sealed class PredictionTrunks(IPhysicsWorld3D world, PhysicsBody3D[] trunks)
    {
        private const float Radius = 64;
        private const float Recenter = 24;
        private readonly bool[] active = new bool[trunks.Length];
        private Vector3? center;
        private Vector3 rivalCenter;

        public void Refresh(Vector3 position, Vector3 rival)
        {
            if (center is { } previous &&
                Vector3.DistanceSquared(position, previous) < Recenter * Recenter &&
                Vector3.DistanceSquared(rival, rivalCenter) < Recenter * Recenter)
                return;

            center = position;
            rivalCenter = rival;
            for (int i = 0; i < trunks.Length; i++)
            {
                var trunk = trunks[i];
                var root = trunk.Pose.Position;
                bool needed = Vector3.DistanceSquared(position, root) <= Radius * Radius ||
                    Vector3.DistanceSquared(rival, root) <= Radius * Radius;
                if (needed == active[i]) continue;
                if (needed) world.AddBody(trunk);
                else world.RemoveBody(trunk.Id);
                active[i] = needed;
            }
        }
    }

    private sealed partial class ForestDrive
    {
        public void EnablePrediction(PredictionOptions settings) => duel!.Configure(settings);

        private sealed partial class Duel
        {
            private PredictionOptions? options;
            private CarPredictor? predictor;
            private HumanClient? prediction;
            private long applied;
            private int resetEpoch;
            private int humanRecoveries;
            private Vector3 handoff;
            private Vector3 rivalHandoff;
            private PredictionMetrics? metrics;

            public bool Predicting => prediction != null;
            public bool UsesPrediction => options != null;
            public PhysicsPose3D PlayerPose
            {
                get
                {
                    var pose = prediction?.Display ?? home.body.Pose;
                    return pose with { Position = pose.Position + handoff };
                }
            }
            public RaycastCar3D? PlayerCar => prediction?.Vehicle;
            public CarInput3D? PlayerCommand => prediction?.Command;
            public Vector3? PlayerVelocity => prediction?.Velocity;
            public int RoundTripMs => options?.RoundTripMs ?? 0;

            private PhysicsPose3D RivalPose
            {
                get
                {
                    var pose = prediction?.Opponent ?? other.Pose;
                    return pose with { Position = pose.Position + rivalHandoff };
                }
            }

            // While the seat connects, the renderer still has the local view.
            // Ease both displayed cars onto the input timeline over one RTT.
            // The offsets never feed the simulation or the network.
            private void UpdatePresentation()
            {
                bool joining = prediction != null && prediction.Display == null;
                int targetLead = joining ? options!.OneWayTicks : 0;
                handoff = SeatPresentation.Advance(handoff, home.body.Velocity.Linear, targetLead, Dt);
                rivalHandoff = SeatPresentation.Advance(rivalHandoff, other.Velocity.Linear, targetLead, Dt);
                prediction?.Receive(session.Tick);
                if (joining && prediction?.Display is { } first && prediction.Opponent is { } opponent)
                {
                    handoff += home.body.Pose.Position - first.Position;
                    rivalHandoff += other.Pose.Position - opponent.Position;
                }
            }

            public void Configure(PredictionOptions settings)
            {
                options = settings;
                predictor = new CarPredictor(home);
            }

            private void OpenPrediction(PredictionOptions settings)
            {
                applied = 0;
                var ticket = session.Invite("local", "device", ControllerKind.Human);
                prediction = new HumanClient(session.EndPoint!, ticket, settings, Describe, predictor!, metrics);
                channel = prediction.Channel;
            }

            private void ClosePrediction()
            {
                prediction?.Dispose();
                prediction = null;
            }

            private void TrackApplied(Resolution<RaceIntent, bool> resolution)
            {
                if (prediction == null || resolution.Request.Seat != channel.Seat ||
                    resolution.Delivery != IntentDelivery.LatestInput || resolution.Admission != Admission.Admitted ||
                    !resolution.Result) return;
                applied = resolution.Request.Sequence;
            }

            private RallySnapshot Snapshot() => new(applied, Countdown, resetEpoch, home.finished,
                home.body.Pose, home.body.Velocity, home.car.Capture(), home.controls.Capture(), other.Pose, other.Velocity.Linear,
                new(other.Velocity.Angular, rival.Steering, rival.Gear, rival.Capture().ShiftTime, rivalCommand));

            public void RequestRecovery()
            {
                if (prediction == null) Recover(false);
                else prediction.Recover();
            }
        }

        // Only static course geometry and the existing vehicle rules are shared.
        // Predicted contacts never publish events or advance authoritative race state.
        private sealed class CarPredictor : IDisposable
        {
            private readonly BepuPhysicsWorld3D world = new(new() { FixedDeltaSeconds = Dt, EnableSleeping = false });
            private readonly RallyControls controls = new();
            private readonly Func<Vector3, TireSurface3D> contact;
            private readonly PredictionTrunks trees;
            private RaycastCar3D? rival;
            private CarInput3D rivalCommand;

            public RaycastCar3D Car { get; }
            public CarInput3D Command { get; private set; }
            public PhysicsBodyState3D Body { get; private set; }
            public PhysicsBodyState3D? RivalBody { get; private set; }
            public bool Paired => rival != null;

            public CarPredictor(ForestDrive stage)
            {
                contact = stage.stage!.Contact;
                world.AddBody(stage.world.GetBodyDescription("stage"));
                var trunks = new PhysicsBody3D[stage.stage.TrunkCount];
                for (int i = 0; i < trunks.Length; i++)
                    trunks[i] = stage.world.GetBodyDescription($"trunk-{i}");
                trees = new PredictionTrunks(world, trunks);
                world.AddBody(Chassis());
                Car = new(world, "car", new(1, 2));
                Body = world.GetBody("car");
            }

            public void Restore(RallySnapshot state)
            {
                world.SetMotion("car", state.Pose, state.Velocity);
                Car.Restore(state.Car);
                controls.Restore(state.Controls);
                RestoreRival(state);
                ReadBodies();
            }

            private void RestoreRival(RallySnapshot state)
            {
                // Cover a full replay window of relative travel plus both
                // chassis radii. Keep the body a little longer on separation.
                if (!state.WithinContactRange(rival != null, PredictionOptions.HistoryCapacity * Dt))
                {
                    if (rival != null) world.RemoveBody("rival");
                    rival = null;
                    return;
                }
                if (rival == null)
                {
                    world.AddBody(Chassis("rival"));
                    rival = new(world, "rival", new(1, 2));
                }
                var drive = state.Rival;
                world.SetMotion("rival", state.Opponent, new(state.OpponentVelocity, drive.Angular));
                rival.Restore(new(0, drive.Steering, drive.Gear, 0, drive.ShiftTime, default, default, default, default));
                rivalCommand = drive.Command;
            }

            public void Step(RallyInput input)
            {
                rival?.Drive(rivalCommand, contact);
                Command = controls.Update(input, Car, Dt);
                Car.Drive(Command, contact);
                world.Step(new(world.Tick + 1));
                ReadBodies();
            }

            private void ReadBodies()
            {
                Body = world.GetBody("car");
                RivalBody = rival == null ? null : world.GetBody("rival");
                trees.Refresh(Body.Pose.Position, RivalBody?.Pose.Position ?? Body.Pose.Position);
            }

            public void Dispose() => world.Dispose();
        }

        private sealed class HumanClient : IDisposable
        {
            private readonly record struct Sample(RallyInput Input, bool Moving);
            private readonly PredictionLink relay;
            private readonly PredictionOptions settings;
            private readonly RemoteAgent<RaceView, RaceIntent, bool> link;
            private readonly CarPredictor simulator;
            private readonly PredictionMetrics? metrics;
            private readonly InputHistory<Sample> history;
            private RallySnapshot? latest;
            private long received = -1;
            private Vector3 offset;
            private Quaternion rotation = Quaternion.Identity;
            private int simulatedTick;
            private bool recover;
            private float presentationSeconds;

            public AgentChannel<RaceView, RaceIntent, bool> Channel => link.Channel;
            public bool Ready => latest is { Applied: > 0 };
            public int? DisplayEpoch => latest?.Reset;
            public bool Paired => latest.HasValue && simulator.Paired;
            public long ReplayLead { get; private set; }
            public RaycastCar3D? Vehicle => latest.HasValue ? simulator.Car : null;
            public CarInput3D? Command => latest.HasValue ? simulator.Command : null;
            public Vector3? Velocity => latest.HasValue ? simulator.Body.Velocity.Linear : null;
            public PhysicsPose3D? Display
            {
                get
                {
                    if (!latest.HasValue) return null;
                    var pose = simulator.Body.Pose;
                    return new(DisplayPosition, Quaternion.Normalize(rotation * pose.Orientation));
                }
            }
            public PhysicsPose3D? Opponent { get; private set; }
            private Vector3 DisplayPosition => SeatPresentation.Position(simulator.Body, presentationSeconds) + offset;

            public HumanClient(System.Net.IPEndPoint host, SeatInvitation invitation, PredictionOptions settings,
                Func<RaceIntent, IntentRule?> describe, CarPredictor simulator, PredictionMetrics? metrics)
            {
                this.simulator = simulator;
                this.settings = settings;
                this.metrics = metrics;
                relay = new PredictionLink(host, settings);
                link = new(relay.Address, invitation, describe);
                history = new(invitation.Seat, PredictionOptions.HistoryCapacity);
            }

            public void Recover() => recover = true;

            public void Submit(int tick, RallyInput input, bool holdingGrid, Vector3 presentationOffset)
            {
                link.Pump();
                if (Channel.Latest is { } view && latest is { } state)
                {
                    if (recover && Channel.TrySubmit(view, new(RaceAction.Recover, default))) recover = false;
                    if (!Channel.TrySubmit(view, new(RaceAction.Drive, input)))
                        throw new InvalidOperationException("Human input was not submitted.");
                    bool moving = !holdingGrid && !state.Finished && tick - received >= state.Countdown;
                    history.Append(Channel.LastInputSequence, new(input, moving));
                    if (moving && !history.Overflowed)
                    {
                        simulator.Step(input);
                        offset *= .85f;
                        rotation = Quaternion.Slerp(rotation, Quaternion.Identity, .15f);
                        metrics?.Sent(Channel.LastInputSequence, tick, simulator.Body.Pose.Position,
                            DisplayPosition + presentationOffset, state.Pose.Position, state.Reset);
                    }
                }
                relay.Pump(tick);
            }

            public void Receive(int tick)
            {
                simulatedTick = tick;
                relay.Pump(tick);
                link.Pump();
                Channel.TryTakeReceipt(out _);
                if (Channel.Latest is { } view && view.Tick > received && view.View.Motion != null)
                {
                    var state = RallySnapshot.Decode(view.View.Motion);
                    if (history.Accept(view.Seat, view.Tick, state.Applied))
                        Reconcile(state, view.Tick);
                }
                if (latest is not { } snapshot) return;
                // Project 07 to the same time as 03, including the input trip to
                // the host. Limit coast during a lost burst to a quarter second.
                float age = Math.Clamp(tick - received + settings.OneWayTicks, 0, 30) * Dt;
                var velocity = snapshot.OpponentVelocity;
                var target = snapshot.Opponent with
                {
                    Position = snapshot.Opponent.Position + velocity * age,
                };
                if (simulator.RivalBody is { } other)
                {
                    velocity = other.Velocity.Linear;
                    target = other.Pose with { Position = SeatPresentation.Position(other, presentationSeconds) };
                }
                // Follow velocity between snapshots and interpolate the residual.
                if (Opponent is { } previous && Vector3.DistanceSquared(previous.Position, target.Position) < 4)
                {
                    var position = Vector3.Lerp(previous.Position + velocity * Dt, target.Position, .35f);
                    Opponent = new(position, Quaternion.Slerp(previous.Orientation, target.Orientation, .35f));
                }
                else Opponent = target;
            }

            private void Reconcile(RallySnapshot state, long tick)
            {
                var before = Display;
                bool reset = latest?.Reset != state.Reset || history.Overflowed || state.Finished;
                if (latest?.Applied != state.Applied)
                    metrics?.Ack(state.Applied, simulatedTick, tick, state.Pose.Position, state.Reset);
                received = tick;
                latest = state;
                simulator.Restore(state);
                int replayed = 0;
                if (!history.Overflowed && !state.Finished)
                {
                    int brakeSteps = settings.BrakeSteps(state, simulatedTick - tick, history.Count);
                    for (int i = 0; i < brakeSteps; i++)
                    {
                        simulator.Step(RallyInput.ReleasedSeat);
                        replayed++;
                    }
                    for (int i = 0; i < history.Count; i++)
                    {
                        var sample = history[i];
                        if (!sample.Moving) continue;
                        simulator.Step(sample.Input);
                        replayed++;
                    }
                }
                var corrected = simulator.Body.Pose;
                ReplayLead = tick + replayed - simulatedTick;
                presentationSeconds = state.Countdown > 0 || state.Finished || history.Overflowed
                    ? 0
                    : SeatPresentation.TimeAdjustment(settings.OneWayTicks, ReplayLead, Dt);
                offset = Vector3.Zero;
                rotation = Quaternion.Identity;
                if (before is not { } old) return;
                var position = SeatPresentation.Position(simulator.Body, presentationSeconds);
                float distance = Vector3.Distance(old.Position, position);
                if (!reset && distance < 2)
                {
                    offset = old.Position - position;
                    rotation = Quaternion.Normalize(old.Orientation * Quaternion.Inverse(corrected.Orientation));
                }
                metrics?.Correction(distance, replayed, reset, history.Overflowed);
            }

            public void Dispose()
            {
                metrics?.Link(relay.Dropped, relay.PeakBytes);
                link.Dispose();
                relay.Dispose();
            }
        }
    }
}

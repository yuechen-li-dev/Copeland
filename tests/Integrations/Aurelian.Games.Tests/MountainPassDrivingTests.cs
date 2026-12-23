using System.Numerics;
using Aurelian.Audio;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Physics3D;
using Aurelian.Physics3D.Bepu;
using Aurelian.Rendering.Contracts.Models;
using Xunit;

namespace Aurelian.Games.Tests;

public sealed class MountainPassDrivingTests
{
    private const float Dt = 1f / 120;

    [Fact]
    public void PredictionBudgetLeavesInputOnTheSameTick()
    {
        var normal = FramePacer.Schedule(80, 100, 30);
        var client = FramePacer.Schedule(80, 100, 30, prediction: true);
        Assert.Equal(normal.Start, client.Start);
        Assert.Equal(normal.Next, client.Next);
        Assert.Equal(122, client.Release);
    }

    [Fact]
    public void PredictionKeepsTrunkContactsAcrossReplayRecoveryAndRivalMovement()
    {
        using var world = new BepuPhysicsWorld3D(new() { FixedDeltaSeconds = Dt, EnableSleeping = false });
        static PhysicsBody3D Trunk(string name, float x)
        {
            return new(name, new PhysicsShape3D.Capsule(.48f, 4), PhysicsPose3D.At(new(x, 0, 0)))
            {
                MotionType = PhysicsMotionType3D.Static,
                Layer = 4,
            };
        }
        var trees = new ForestClearing.PredictionTrunks(world, [Trunk("near", 0), Trunk("far", 200)]);
        world.AddBody(ForestClearing.Chassis());
        var start = new Vector3(1.2f, 0, 0);
        var end = start + Vector3.UnitX * 200;
        trees.Refresh(start, start);
        Assert.False(world.TryGetBody("far", out _));
        world.SetMotion("car", PhysicsPose3D.At(start), default);
        Assert.Contains(new PhysicsContactPair3D("car", "near"), world.Step(new(1)).Contacts);

        trees.Refresh(start, end);
        Assert.True(world.TryGetBody("far", out _));
        Assert.True(world.TryGetBody("near", out _));
        trees.Refresh(end, end);
        Assert.False(world.TryGetBody("near", out _));
        world.SetMotion("car", PhysicsPose3D.At(end), default);
        Assert.Contains(new PhysicsContactPair3D("car", "far"), world.Step(new(2)).Contacts);

        trees.Refresh(start, start);
        world.SetMotion("car", PhysicsPose3D.At(start), default);
        Assert.Contains(new PhysicsContactPair3D("car", "near"), world.Step(new(3)).Contacts);
        Assert.Equal(2, world.BodyCount);
    }

    [Fact]
    public void MovingTakeoverBridgesOnlyTheUnfilledPartOfTheFirstRoundTrip()
    {
        var settings = new PredictionOptions(150, 15, 5, false);
        var fresh = default(RallySnapshot);
        Assert.Equal(18, settings.BrakeSteps(fresh, 9, 0));
        Assert.Equal(13, settings.BrakeSteps(fresh, 9, 5));
        Assert.Equal(0, settings.BrakeSteps(fresh, 9, 20));
        Assert.Equal(2, settings.BrakeSteps(fresh, 100, 46));
        Assert.Equal(0, settings.BrakeSteps(fresh with { Applied = 1 }, 9, 5));
        Assert.Equal(0, settings.BrakeSteps(fresh with { Countdown = 1 }, 9, 5));
        Assert.Equal(0, settings.BrakeSteps(fresh with { Finished = true }, 9, 5));
        Assert.True(RallyInput.ReleasedSeat.Brake);
    }

    [Fact]
    public void ReorderedAcknowledgementsCannotRunAConstantSpeedRivalBackwards()
    {
        var velocity = new Vector3(0, 0, -22);
        Vector3 DisplayAt(int tick, int replayLead)
        {
            var position = velocity * ((tick + replayLead) * Dt);
            var body = new PhysicsBodyState3D("rival", null, PhysicsMotionType3D.Dynamic,
                PhysicsPose3D.At(position), new(velocity, Vector3.Zero), true);
            float adjustment = SeatPresentation.TimeAdjustment(9, replayLead, Dt);
            return SeatPresentation.Position(body, adjustment);
        }

        var before = DisplayAt(614, 11);
        var after = DisplayAt(615, 7);
        Assert.InRange(Vector3.Distance(after - before, velocity * Dt), 0, .00002f);
        Assert.Equal(6 * Dt, SeatPresentation.TimeAdjustment(9, -100, Dt));
        Assert.Equal(-6 * Dt, SeatPresentation.TimeAdjustment(9, 100, Dt));
    }

    [Fact]
    public void SwitchingTimelinesKeepsBothCarsMovingForward()
    {
        var velocity = new Vector3(0, 0, -24);
        var offset = Vector3.Zero;
        for (int tick = 0; tick < 36; tick++)
        {
            int lead = tick < 18 ? 9 : 0;
            var next = SeatPresentation.Advance(offset, velocity, lead, Dt);
            var motion = velocity * Dt + next - offset;
            Assert.InRange(-motion.Z, .0999f, .3001f);
            offset = next;
            if (tick == 17) Assert.Equal(-1.8f, offset.Z, 4);
        }
        Assert.Equal(0f, offset.Z, 4);
        Assert.Equal(Vector3.Zero, SeatPresentation.Advance(Vector3.Zero, Vector3.Zero, 9, Dt));
    }

    [Fact]
    public void RivalContactRangeIncludesClosingSpeedAndKeepsAnActivePairAcrossTheBoundary()
    {
        var state = new RallySnapshot
        {
            Pose = PhysicsPose3D.At(Vector3.Zero),
            Opponent = PhysicsPose3D.At(Vector3.UnitX * 7),
        };
        const float horizon = Dt * PredictionOptions.HistoryCapacity;
        Assert.False(state.WithinContactRange(false, horizon));
        Assert.True(state.WithinContactRange(true, horizon));
        var approaching = state with { OpponentVelocity = -Vector3.UnitX * 10 };
        Assert.True(approaching.WithinContactRange(false, horizon));
        var distant = approaching with { Opponent = PhysicsPose3D.At(Vector3.UnitX * 20) };
        Assert.False(distant.WithinContactRange(true, horizon));
    }

    [Fact]
    public void CarAndPedalCheckpointReplaysTheSameInputAfterAReset()
    {
        using var world = new BepuPhysicsWorld3D(new() { FixedDeltaSeconds = Dt, EnableSleeping = false });
        world.AddBody(ForestClearing.Chassis());
        var car = new RaycastCar3D(world, "car", new(1, 2));
        var controls = new RallyControls();
        var gas = RallyInput.Keys(false, true, true, false, false, false);
        world.SetMotion("car", PhysicsPose3D.At(Vector3.UnitY), new(new(0, 0, -22), Vector3.Zero));
        void Drive()
        {
            car.Drive(controls.Update(gas, car, Dt), _ => TireSurface3D.Gravel);
            world.Step(new(world.Tick + 1));
        }
        for (int i = 0; i < 4; i++) Drive();
        var body = world.GetBody("car");
        var sent = new RallySnapshot(27, 0, 3, false, body.Pose, body.Velocity,
            car.Capture(), controls.Capture(), PhysicsPose3D.At(Vector3.UnitX), Vector3.UnitZ,
            new(Vector3.UnitY, .2f, 2, .1f, new(.6f, -.2f, .3f, true)));
        Assert.True(sent.Car.ShiftTime > 0);
        var received = RallySnapshot.Decode(sent.Encode());
        Assert.Equal(sent, received);
        for (int i = 0; i < 8; i++) Drive();
        var expected = car.Capture();
        var expectedControls = controls.Capture();
        var expectedPose = world.GetBody("car").Pose;
        car.Reset();
        controls.Reset();
        world.SetMotion("car", received.Pose, received.Velocity);
        car.Restore(received.Car);
        controls.Restore(received.Controls);
        for (int i = 0; i < 8; i++) Drive();
        Assert.Equal(expected, car.Capture());
        Assert.Equal(expectedControls, controls.Capture());
        Assert.Equal(expectedPose, world.GetBody("car").Pose);
    }

    [Fact]
    public void RallySnapshotRejectsTruncatedAndTrailingData()
    {
        var pose = PhysicsPose3D.At(Vector3.Zero);
        var snapshot = new RallySnapshot(1, 2, 3, false, pose, default, default, default, pose, default, default);
        var bytes = snapshot.Encode();
        Assert.Throws<EndOfStreamException>(() => RallySnapshot.Decode(bytes[..^1]));
        Assert.Throws<InvalidDataException>(() => RallySnapshot.Decode([.. bytes, 0]));
    }

    [Fact]
    public void RigidBatchUsesRestPoseAndPreservesTangentSign()
    {
        var vertex = new NativeModel3DVertex(Vector3.UnitX, Vector3.UnitY, Vector4.One, Vector2.One, new(1, 0, 0, -1));
        var batch = new NativeModel3DBatch(new NativeModel3DVertex[1], new("metal"));
        var pose = Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(2, 3, 4);
        batch.SetRigidPose([vertex], pose);
        var result = batch.Vertices[0];
        Assert.True(Vector3.Distance(new(2, 4, 4), result.Position) < .0001f);
        Assert.True(Vector3.Distance(-Vector3.UnitX, result.Normal) < .0001f);
        Assert.True(Vector4.Distance(new(0, 1, 0, -1), result.Tangent) < .0001f);
        batch.SetRigidPose([vertex], Matrix4x4.Identity);
        Assert.Equal(vertex, batch.Vertices[0]);
        Assert.Throws<ArgumentException>(() => batch.SetRigidPose([], pose));
    }

    [Theory]
    [InlineData(100, 0, 100)]
    [InlineData(118, 130, 130)]
    [InlineData(132, 130, 130)]
    [InlineData(145, 130, 130)]
    [InlineData(160, 130, 160)]
    [InlineData(900, 130, 900)]
    public void PacingKeepsTheDeadlineGridUntilAWholeFrameIsLost(long now, long next, long expected)
    {
        var frame = FramePacer.Schedule(now, next, period: 30);
        Assert.Equal(expected, frame.Start);
        Assert.Equal(expected + 10, frame.Release);
        Assert.Equal(expected + 30, frame.Next);
    }

    [Fact]
    public void DistantBarkOnlyLosesWholeDisconnectedStrips()
    {
        static ModelVertex Vertex(float x, float y) =>
            new(new(x, y, 0), Vector3.UnitZ, Vector2.Zero, Vector4.UnitX, Vector4.One);

        // The small second triangle belongs to the large first strip.
        // Dropping it independently would open a hole in the trunk.
        var bark = new ModelPrimitive("bark",
            [
                Vertex(0, 0), Vertex(1, 0), Vertex(0, 1), Vertex(.51f, .51f),
                Vertex(0, 1), Vertex(.4f, 1), Vertex(0, 2),
                Vertex(0, 2), Vertex(.02f, 2), Vertex(0, 3),
            ],
            [0, 1, 2, 2, 1, 3, 4, 5, 6, 7, 8, 9], new ModelMaterial("bark"));

        var prepared = ForestClearing.PrepareBranches(bark);
        prepared.ValidateLods();
        Assert.Equal(bark.Vertices, prepared.Vertices);
        Assert.Equal(bark.Indices, prepared.Indices);
        Assert.Equal(2, prepared.Lods.Length);
        Assert.Equal(bark.Indices.Take(9), prepared.Lods[0].Indices);
        Assert.Equal(bark.Indices.Take(6), prepared.Lods[1].Indices);
    }

    [Fact]
    public void RallyChassisTransferMomentumThroughTheSharedSolver()
    {
        using var world = new BepuPhysicsWorld3D(new() { FixedDeltaSeconds = Dt, EnableSleeping = false });
        world.AddBody(ForestClearing.Chassis());
        world.AddBody(ForestClearing.Chassis("rival"));
        world.SetMotion("car", PhysicsPose3D.At(new(0, 0, 5)), new(new(0, 0, -20), Vector3.Zero));
        world.SetMotion("rival", PhysicsPose3D.At(Vector3.Zero), default);

        // With no road, engine or steering, only the car contact can accelerate the rival along Z.
        bool touched = false;
        for (int i = 0; i < 24; i++)
        {
            var step = world.Step(new(world.Tick + 1));
            touched |= step.Contacts.Contains(new PhysicsContactPair3D("car", "rival"));
        }

        var local = world.GetBody("car");
        var rival = world.GetBody("rival");
        Assert.True(touched);
        Assert.True(local.Velocity.Linear.Z > -15);
        Assert.True(rival.Velocity.Linear.Z < -5);
        Assert.True(local.Pose.Position.Z - rival.Pose.Position.Z > 3.8f);
    }

    [Fact]
    public void ShortTapAtSpeedDoesNotDemandFullLockAndReleaseReturnsToCentre()
    {
        var driver = new RallyControls();
        var right = RallyInput.Keys(false, true, false, false, false, false);
        for (int i = 0; i < 14; i++) driver.Update(right, 20, Dt);
        float tap = driver.Update(right, 20, Dt).Steering;
        Assert.InRange(tap, .02f, .05f);
        for (int i = 0; i < 6; i++) driver.Update(default, 20, Dt);
        Assert.Equal(0, driver.Update(default, 20, Dt).Steering);
        for (int i = 0; i < 60; i++) driver.Update(right, 20, Dt);
        Assert.InRange(driver.Update(right, 20, Dt).Steering, .14f, .17f);
        Assert.Equal(1, driver.Update(right, 0, Dt).Steering);
        driver.Reset();
        Assert.Equal(default, driver.Update(default, 0, Dt));
    }

    [Fact]
    public void RearSlipAssistIsBoundedAndReleasesForHandbrakeOrReverse()
    {
        var driver = new RallyControls();
        Assert.Equal(0, driver.Update(default, 20, Dt, .4f).Steering);
        Assert.Equal(-.14f, driver.Update(default, 20, Dt, -5).Steering);
        Assert.Equal(0, driver.Update(default, -8, Dt, 5).Steering);
        var slide = driver.Update(RallyInput.Pad(0, -1, 1, false, true), 20, Dt, 5);
        Assert.True(slide.Handbrake);
        Assert.Equal(0, slide.Steering);
        Assert.Equal(0, slide.Throttle);
    }

    [Fact]
    public void BrakingThroughZeroRequiresADeliberateHoldToReverse()
    {
        var driver = new RallyControls();
        var back = RallyInput.Keys(false, false, false, true, false, false);
        for (int i = 0; i < 120; i++) Assert.Equal(1, driver.Update(back, 4, Dt).Brake);
        for (int i = 0; i < 32; i++) Assert.Equal(0, driver.Update(back, 0, Dt).Throttle);
        driver.Update(default, 0, Dt);
        for (int i = 0; i < 32; i++) Assert.Equal(1, driver.Update(back, 0, Dt).Brake);
        for (int i = 0; i < 24; i++) driver.Update(back, 0, Dt);
        Assert.True(driver.Update(back, 0, Dt).Throttle < 0);
        var brake = driver.Update(RallyInput.Pad(0, -1, 0, false, false), -4, Dt);
        Assert.Equal(0, brake.Throttle);
        Assert.InRange(brake.Brake, .45f, .5f);
    }

    [Fact]
    public void PadRejectsDriftAndPreservesPartialTriggerAndStickTravel()
    {
        Assert.False(RallyInput.Pad(-.11f, -.92f, -.92f, false, false).Active);
        var pad = RallyInput.Pad(-.6f, -1, 0, false, false);
        Assert.InRange(pad.Turn, -.6f, -.3f);
        Assert.InRange(pad.Gas, .45f, .5f);
        Assert.Equal(1, RallyInput.Pad(1, 0, 0, false, false).Turn);
        Assert.Equal(-1, RallyInput.Pad(-1, 0, 0, false, false).Turn);
    }

    [Fact]
    public void SoundTracksTelemetryAndVideoUsesExactlyTheSubmittedSamples()
    {
        using var sink = new Recording();
        var mixer = new RallySound(sink);
        var road = new RallySound.SoundState(3300, 1, .7f, 14, 1, 0, 0, false, false);
        for (int i = 0; i < 4; i++) mixer.Render(road);
        Assert.Equal(1600, sink.SubmittedFrames);
        Assert.Equal(sink.Samples.ToArray(), mixer.VideoFrame.ToArray());
        Assert.All(mixer.VideoFrame.ToArray(), x => Assert.InRange(x, -.98f, .98f));
        Assert.Contains(mixer.VideoFrame.ToArray(), sample => Math.Abs(sample) > .05f);
        foreach (var changed in new[]
        {
            road with { Rpm = 5800 },
            road with { Gear = 3 },
            road with { Roughness = 1 },
            road with { Slip = 1 },
            road with { Impact = true },
        })
        {
            var other = new RallySound(null);
            for (int i = 0; i < 4; i++) other.Render(changed);
            Assert.False(mixer.VideoFrame.SequenceEqual(other.VideoFrame));
        }
        mixer.Muted = true;
        for (int i = 0; i < 16; i++) mixer.Render(road);
        Assert.All(mixer.VideoFrame.ToArray(), x => Assert.InRange(Math.Abs(x), 0, .00001f));
    }

    [Fact]
    public void HighlightCutsFadeWithoutInsertingOrDroppingSamples()
    {
        string path = Path.GetTempFileName();
        try
        {
            float[] block = Enumerable.Repeat(.4f, 3200).ToArray();
            using (var track = new RallyRecording(path))
            {
                track.Append(4, block);
                track.Append(8, block);
                track.Append(600, block);
            }
            using var wave = new NAudio.Wave.WaveFileReader(path);
            Assert.Equal(4800, wave.SampleCount);
            Assert.Equal(48000, wave.WaveFormat.SampleRate);
            Assert.Equal(2, wave.WaveFormat.Channels);
            wave.Position = 1599 * 4;
            Assert.InRange(wave.ReadNextSampleFrame()![0], .39f, .41f);
            Assert.InRange(wave.ReadNextSampleFrame()![0], .39f, .41f);
            wave.Position = 3199 * 4;
            Assert.Equal(0, wave.ReadNextSampleFrame()![0]);
            Assert.Equal(0, wave.ReadNextSampleFrame()![0]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class Recording : IAudioOutputBackend
    {
        public List<float> Samples { get; } = [];
        public string Name => "Recording";
        public bool IsAvailable => true;
        public long SubmittedFrames => Samples.Count / 2;
        public void Submit(ReadOnlySpan<float> samples, int sampleRateHz)
        {
            Assert.Equal(48000, sampleRateHz);
            Assert.Equal(800, samples.Length);
            Samples.AddRange(samples);
        }

        public void Dispose() { }
    }
}

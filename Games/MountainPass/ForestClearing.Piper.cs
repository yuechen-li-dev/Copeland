using System.Numerics;
using Aurelian.NativeComposition;
using Aurelian.Physics3D;
using static System.MathF;

internal static partial class ForestClearing
{
    private sealed partial class ForestDrive
    {
        private bool UsesPiper => Driver is Pilot.Piper or Pilot.PiperPad;
        private PiperDriver? piper;
        private RallyInput piperInput;
        private int decisionTicks;
        private int driverTick;
        private List<string>? decisions;

        private void ResetPiper()
        {
            piper = null;
            piperInput = default;
            decisionTicks = 0;
            driverTick = 0;
        }

        private CarInput3D PiperCommand(bool analog)
        {
            piper ??= new PiperDriver();
            if (decisionTicks == 0 || finished && piper.Intent != DrivingIntent.Stop)
            {
                var observation = ObserveRoad(analog);
                var choice = piper.Think(observation);
                piperInput = choice.Input(analog);
                decisionTicks = 120 / PiperDriver.DecisionsPerSecond;
                if (decisions is not null) TraceDecision(choice, observation);
            }
            decisionTicks--;
            driverTick++;
            return ManualCommand(piperInput);
        }

        private DriverObservation ObserveRoad(bool analog) =>
            ObserveRoad(analog, car, body, location, finished, 0);

        private DriverObservation ObserveRoad(bool analog, RaycastCar3D car, PhysicsBodyState3D body,
            RoadSample3D location, bool finished, float lane)
        {
            float speed = car.Speed;
            if (finished) return new(speed, 0, 0, 0, 0, true);
            // A stick can trim the line more precisely than a held key.
            float preview = analog ? Math.Clamp(4 + .34f * speed, 6, 13) : Math.Clamp(5 + .53f * speed, 7, 19);
            float station = location.Station + preview;
            var point = road.At(station);
            // Continue along the exit tangent when the lookahead crosses the line.
            var aim = point.Center + point.Forward * Max(0, station - road.Length);
            if (lane != 0) aim += Vector3.Normalize(Vector3.Cross(point.Forward, Vector3.UnitY)) * lane;
            var local = Vector3.Transform(aim - body.Pose.Position, Quaternion.Conjugate(body.Pose.Orientation));
            float curvature = 2 * local.X / Max(1, local.X * local.X + local.Z * local.Z);
            float turn = Atan(car.WheelBase * curvature) * RallyControls.SteeringDivisor(speed) / RaycastCar3D.MaxSteer;
            float slip = .5f * (car.Wheels[2].LateralSpeed + car.Wheels[3].LateralSpeed);
            float error = location.Distance;
            if (lane != 0)
            {
                var right = Vector3.Normalize(Vector3.Cross(location.Forward, Vector3.UnitY));
                error = Abs(Vector3.Dot(body.Pose.Position - location.Center, right) - lane);
            }
            return new(speed, PreviewSpeed(location), turn, slip, error / (.5f * road.Width), finished);
        }

        private float PreviewSpeed(RoadSample3D location)
        {
            // Plan from a bounded strip of the road book. For each bend or grip
            // change, work backwards from its speed limit using v² = u² + 2as.
            float target = 27;
            float brakingRoom = 0;
            for (int ahead = 0; ahead <= 100; ahead += 5)
            {
                float station = location.Station + ahead;
                var start = road.At(station);
                var end = road.At(station + 15);
                float grip = StageForest.Surface(stage!.Kind(station)).Grip;
                float bend = (end.Forward - start.Forward).Length() / 15;
                float cornerLimit = Sqrt(5.4f * grip / Max(.001f, bend));
                float limit = Min(23 * grip, cornerLimit);
                target = Min(target, Sqrt(limit * limit + brakingRoom));
                float deceleration = Math.Clamp(5.5f * grip + 9.81f * start.Forward.Y, 1.8f, 5);
                brakingRoom += 2 * deceleration * 5;
            }
            return target;
        }

        private void TraceDecision(DriverDecision choice, DriverObservation state)
        {
            var brain = piper!;
            // After the timing line, distance to the last point includes the runout.
            var right = Vector3.Normalize(Vector3.Cross(location.Forward, Vector3.UnitY));
            float offset = Vector3.Dot(body.Pose.Position - location.Center, right);
            decisions!.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{driverTick},{location.Station:F2},{stage!.Kind(location.Station)},{offset:F3}," +
                $"{state.Speed:F3},{state.TargetSpeed:F3},{state.RearSlip:F3},{choice.Intent}," +
                $"{piperInput.Turn:F3},{piperInput.Gas:F3},{piperInput.Brake},{piperInput.Reverse:F3}," +
                $"{brain.Score(DrivingIntent.Accelerate):F3},{brain.Score(DrivingIntent.Lift):F3}," +
                $"{brain.Score(DrivingIntent.Brake):F3},{brain.Score(DrivingIntent.Stabilize):F3},{brain.Score(DrivingIntent.Stop):F3}"));
        }

        private void WriteDecisions(string output)
        {
            const string header = "tick,station_m,surface,offset_m,speed_mps,target_mps,rear_slip_mps,intent," +
                "turn,gas,brake_key,left_trigger,accelerate_score,lift_score,brake_score,stabilize_score,stop_score";
            File.WriteAllLines(Path.Combine(output, "piper.csv"), decisions!.Prepend(header));
            Console.WriteLine($"Dominatus {Driver} issued {decisions!.Count} decisions.");
        }
    }
}

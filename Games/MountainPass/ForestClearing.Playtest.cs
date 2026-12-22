using Aurelian.Physics3D;

internal static partial class ForestClearing
{
    private enum Pilot { Auto, Keyboard, Gamepad, Variable, Piper, PiperPad }

    private sealed partial class ForestDrive
    {
        private readonly RallyControls controls = new();
        private RallyInput held;
        public Pilot Driver { get; init; }

        private int nextDecision;
        private int interval;
        private static readonly int[] Intervals = [12, 19, 14, 18, 15, 13, 20, 16];

        // A deterministic test pilot chooses controls about eight times a second. Only
        // the pilot gets lookahead. Its output must pass through the live input path.
        private CarInput3D PlaytestCommand(int tick)
        {
            if (Driver == Pilot.Auto) return TestDriver();
            if (UsesPiper) return PiperCommand(Driver == Pilot.PiperPad);
            if (tick == 0 || tick >= nextDecision)
            {
                int duration = Driver == Pilot.Variable ? Intervals[interval++ % Intervals.Length] : 15;
                nextDecision = tick + duration;
                var aim = TestDriver();
                float turn = aim.Steering * RallyControls.SteeringDivisor(car.Speed);
                if (Driver == Pilot.Gamepad)
                {
                    float stick = Math.Clamp(turn * 1.25f, -1, 1);
                    held = RallyInput.Pad(stick, 2 * aim.Brake - 1, 2 * aim.Throttle - 1, false, false);
                }
                else
                {
                    held = RallyInput.Keys(turn < -.10f, turn > .10f, aim.Throttle >= .26f,
                        false, aim.Brake >= .25f, false);
                }
            }
            return ManualCommand(held);
        }

        private CarInput3D ManualCommand(RallyInput input)
        {
            if (pack is null)
            {
                float pedal = input.Gas - input.Reverse;
                bool brake = input.Brake || pedal * car.Speed < -.35f;
                float steer = input.Turn / (1 + .006f * car.Speed * car.Speed);
                return new(brake ? 0 : pedal, steer, brake ? 1 : 0, input.Handbrake);
            }
            float rearSlip = (car.Wheels[2].LateralSpeed + car.Wheels[3].LateralSpeed) * .5f;
            return controls.Update(input, car.Speed, Dt, rearSlip);
        }
    }
}

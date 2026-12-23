using Aurelian.Physics3D;
using static System.MathF;

internal readonly record struct RallyInput(float Turn, float Gas, float Reverse, bool Brake, bool Handbrake, bool Analog)
{
    public bool Active => Turn != 0 || Gas != 0 || Reverse != 0 || Brake || Handbrake;

    public static RallyInput ReleasedSeat => Keys(false, false, false, false, true, false);

    public static RallyInput Keys(bool left, bool right, bool gas, bool reverse, bool brake, bool handbrake)
    {
        float turn = (right ? 1 : 0) - (left ? 1 : 0);
        return new(turn, gas ? 1 : 0, reverse ? 1 : 0, brake, handbrake, false);
    }

    // Silk's GLFW provider forwards gamepad axes, including -1 at trigger rest.
    public static RallyInput Pad(float stick, float leftTrigger, float rightTrigger, bool brake, bool handbrake)
    {
        static float Axis(float value, float deadZone)
        {
            if (!float.IsFinite(value)) return 0;
            return Math.Clamp((value - deadZone) / (1 - deadZone), 0, 1);
        }
        float turn = Axis(Abs(stick), .12f);
        turn *= .65f + .35f * turn;
        float gas = Axis((rightTrigger + 1) * .5f, .05f);
        float reverse = Axis((leftTrigger + 1) * .5f, .05f);
        return new(CopySign(turn, stick), gas, reverse, brake, handbrake, true);
    }
}

// Manual controls only. All rates are per second at the fixed simulation step.
// No access to the road, intended line, or automatic driver.
internal sealed class RallyControls
{
    public readonly record struct State(float Wheel, float Throttle, float ReverseHold);

    public State Capture() => new(wheel, throttle, reverseHold);

    public void Restore(State state)
    {
        wheel = state.Wheel;
        throttle = state.Throttle;
        reverseHold = state.ReverseHold;
    }

    public CarInput3D Update(RallyInput input, RaycastCar3D car, float dt)
    {
        float slip = (car.Wheels[2].LateralSpeed + car.Wheels[3].LateralSpeed) * .5f;
        return Update(input, car.Speed, dt, slip);
    }

    private float wheel;
    private float throttle;
    private float reverseHold;

    public static float SteeringDivisor(float speed) => 1 + .014f * speed * speed;

    public void Reset()
    {
        wheel = 0;
        throttle = 0;
        reverseHold = 0;
    }

    public CarInput3D Update(RallyInput input, float speed, float dt, float rearSlip = 0)
    {
        bool returning = input.Turn == 0 || input.Turn * wheel < 0;
        float rate = input.Analog ? 12 : 2.8f;
        if (returning) rate = 18;
        wheel += Math.Clamp(input.Turn - wheel, -rate * dt, rate * dt);
        float turn = wheel / SteeringDivisor(speed);
        if (!input.Analog) turn *= .42f + .58f * Abs(wheel);
        // Unwind the front wheels as the rear steps out. Keep deliberate
        // handbrake slides and low-speed manoeuvres fully under driver control.
        if (!input.Handbrake && speed > 5)
        {
            float correction = Math.Clamp((Abs(rearSlip) - .55f) * .045f, 0, .14f);
            turn += CopySign(correction, rearSlip);
        }

        // S / LT first brakes to a stop. Require a deliberate hold to back up.
        bool reverse = input.Reverse > 0 && input.Gas == 0 && !input.Brake;
        if (!reverse || speed > .35f) reverseHold = 0;
        else reverseHold += dt;
        float brake = 0;
        if (input.Brake || (input.Gas > 0 && input.Reverse > 0)) brake = 1;
        else if (reverse && reverseHold < .32f) brake = input.Reverse;
        else if (input.Gas > 0 && speed < -.35f) brake = input.Gas;

        float demand = input.Gas - input.Reverse;
        if (brake > 0 || input.Handbrake || demand == 0) throttle = 0;
        else
        {
            if (throttle * demand < 0) throttle = 0;
            throttle += Math.Clamp(demand - throttle, -7 * dt, 7 * dt);
        }
        return new(throttle, turn, brake, input.Handbrake);
    }
}

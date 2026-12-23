namespace Aurelian.Physics3D;

/// <summary>Arcade tire tuning. Grip scales normal load, rolling resistance opposes travel,
/// and lateral response controls the slip velocity needed for cornering force.</summary>
public readonly record struct TireSurface3D
{
    public float Grip { get; }
    public float RollingResistance { get; }
    public float LateralResponse { get; }

    public TireSurface3D(float grip, float rollingResistance, float lateralResponse)
    {
        if (!float.IsFinite(grip + rollingResistance + lateralResponse) ||
            grip < 0 || rollingResistance < 0 || lateralResponse < 0)
            throw new ArgumentException("Tire coefficients must be finite and nonnegative.");
        Grip = grip;
        RollingResistance = rollingResistance;
        LateralResponse = lateralResponse;
    }

    public static TireSurface3D Asphalt => new(1.13f, .014f, 1.14f);
    public static TireSurface3D Gravel => new(.79f, .046f, .8f);
    public static TireSurface3D Dirt => new(.63f, .073f, .66f);
    public static TireSurface3D Grass => new(.46f, .105f, .48f);

    public static TireSurface3D Blend(TireSurface3D a, TireSurface3D b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        return new(float.Lerp(a.Grip, b.Grip, t), float.Lerp(a.RollingResistance, b.RollingResistance, t),
            float.Lerp(a.LateralResponse, b.LateralResponse, t));
    }
}

/// <summary>A five-speed automatic with a short torque cut on shifts. Wheel speed is estimated
/// from chassis speed. The clutch slips below idle, with a fixed reverse ratio.</summary>
internal sealed class RallyDrive3D
{
    private static readonly float[] Ratios = [3.1f, 3.45f, 2.12f, 1.48f, 1.16f, .92f];
    private const float FinalDrive = 4.1f;
    private float shiftTime;
    public int Gear { get; private set; } = 1;
    public float Rpm { get; private set; } = 950;
    public float ShiftTime => shiftTime;

    public void Restore(int gear, float rpm, float remaining)
    {
        if (gear == 0 || gear < -1 || gear >= Ratios.Length || !float.IsFinite(rpm + remaining)
            || rpm < 0 || remaining < 0)
            throw new ArgumentException("Invalid automatic transmission state.");
        Gear = gear;
        Rpm = rpm;
        shiftTime = remaining;
    }

    public void Reset()
    {
        Gear = 1;
        Rpm = 950;
        shiftTime = 0;
    }

    public float Acceleration(float speed, float throttle, float radius, float mass, float dt)
    {
        float shaft = Math.Abs(speed) * 60 / (MathF.Tau * radius) * FinalDrive;
        shiftTime = Math.Max(0, shiftTime - dt);
        if (Math.Abs(speed) < .6f && throttle != 0)
        {
            Gear = throttle < 0 ? -1 : 1;
            shiftTime = 0;
        }
        if (Gear > 0 && shiftTime <= 0)
        {
            float rpm = shaft * Ratios[Gear];
            if (rpm > 6200 && Gear + 1 < Ratios.Length)
            {
                Gear++;
                shiftTime = .14f;
            }
            else if (Gear > 1 && rpm < 2900)
            {
                Gear--;
                shiftTime = .11f;
            }
        }
        float ratio = Ratios[Math.Max(0, Gear)] * FinalDrive;
        Rpm = Math.Max(950, Math.Abs(speed) * 60 / (MathF.Tau * radius) * ratio);
        if (Rpm >= 6900 || (Gear < 0 && speed < -10)) return 0;
        float distance = (Rpm - 4200) / 4200;
        float torque = 275 * (1 - .46f * distance * distance);
        float clutch = 1 - .84f * Math.Clamp(shiftTime / .1f, 0, 1);
        return throttle * torque * ratio * .86f * clutch / (radius * mass);
    }
}

using Aurelian.Audio;
using Aurelian.Physics3D;
using static System.MathF;

// A fixed tick produces exactly 400 stereo frames. The same samples drive
// WaveOut and the four-tick video capture, independent of render frame rate.
internal sealed class RallySound(IAudioOutputBackend? device)
{
    public const int Rate = 48000;
    private const int Frames = Rate / 120;
    private readonly float[] video = new float[Frames * 2 * 4];
    private int block;
    private uint seed = 0x2d6d;
    private float shaft;
    private float squeal;
    private float rpm = 950;
    private float load;
    private float roll;
    private float grit;
    private float scrub;
    private float air;
    private float shift;
    private float impact;
    private float master;
    private float exhaust;
    private float rumble;
    private float breeze;
    private float pebble;
    private float flutter;
    private int lastGear = 1;
    private bool contact;
    private bool deviceFailed;
    public bool Muted { get; set; }
    public ReadOnlySpan<float> VideoFrame => video;

    public void Tick(RaycastCar3D car, CarInput3D input, bool hit, bool hood)
    {
        float roughness = 0;
        float skid = 0;
        int grounded = 0;
        for (int i = 0; i < car.Wheels.Count; i++)
        {
            var tire = car.Wheels[i];
            if (!tire.Grounded) continue;
            grounded++;
            // Use actual tire contacts so a single wheel on the verge is audible.
            float loose = Math.Clamp((1.13f - tire.Surface.Grip) / .67f, 0, 1);
            roughness += loose * .25f;
            float slip = Math.Clamp((Abs(tire.LateralSpeed) - .55f) * .46f, 0, 1);
            if (input.Handbrake && i >= 2) slip = 1;
            if (tire.Sliding) slip = Max(slip, input.Brake * .78f);
            skid += slip * .25f;
        }
        var state = new SoundState(car.Rpm, car.Gear, Abs(input.Throttle), Abs(car.Speed),
            grounded * .25f, roughness, skid, hit, hood);
        Render(state);
    }

    internal readonly record struct SoundState(float Rpm, int Gear, float Throttle, float Speed,
        float Grounded, float Roughness, float Slip, bool Impact, bool Hood);

    internal void Render(SoundState state)
    {
        if (state.Gear != lastGear) shift = 1;
        if (state.Impact && !contact) impact = Math.Clamp(state.Speed / 8, .18f, 1);
        contact = state.Impact;
        lastGear = state.Gear;
        float pace = Math.Clamp(state.Speed / 25, 0, 1);
        float speed = Min(state.Speed / 6, 1);
        float targetRoll = state.Grounded * Sqrt(pace);
        float targetSlip = state.Slip * speed;
        float targetLoad = state.Throttle * (1 - .88f * shift);
        float targetRpm = Math.Clamp(state.Rpm + 580 * state.Throttle * (1 - speed), 850, 7400);
        float gain = state.Hood ? .84f : .73f;
        if (Muted) gain = 0;
        var samples = video.AsSpan(block * Frames * 2, Frames * 2);
        block = (block + 1) % 4;
        for (int i = 0; i < samples.Length; i += 2)
        {
            master += .004f * (gain - master);
            rpm += .00052f * (targetRpm - rpm);
            load += .00038f * (targetLoad - load);
            roll += .0006f * (targetRoll - roll);
            grit += .0008f * (state.Roughness - grit);
            scrub += .0011f * (targetSlip - scrub);
            air += .00024f * (pace * pace - air);
            float left = Noise();
            float right = Noise();
            float noise = (left + right) * .5f;
            flutter += .0009f * (noise - flutter);
            rumble += .024f * (noise - rumble);
            breeze += .073f * (left - breeze);

            // Four-cylinder firing order with a half-speed component, a
            // load-dependent intake rasp and a short torque cut on shifts.
            shaft += rpm * (Tau / (60 * Rate)) * (1 + .17f * flutter);
            if (shaft >= 2 * Tau) shaft -= 2 * Tau;
            float pulse = Sin(2 * shaft + .18f * Sin(.5f * shaft)) + .37f * Sin(shaft + .55f);
            float intake = .48f * Sin(4 * shaft) + .29f * Sin(6 * shaft + .7f)
                + .18f * Sin(8 * shaft) + .11f * Sin(12 * shaft + 1.1f);
            exhaust += .19f * (noise - exhaust);
            float engine = (.104f + .112f * load) * (pulse + (.39f + load) * intake)
                + exhaust * (.1f + .37f * load) * (.65f + Abs(pulse));

            // Low tread wash and individual stones give way to a brighter
            // sliding tone on sealed roads. Air and debris have stereo width.
            if (right > 1 - grit * roll * .006f) pebble = left;
            pebble *= .958f;
            squeal += (Tau / Rate) * (690 + 225 * scrub + 300 * flutter + 52 * noise);
            if (squeal >= Tau) squeal -= Tau;
            float tire = roll * ((.42f + grit) * rumble + .18f * grit * pebble);
            tire += scrub * ((1 - grit) * .15f * Sin(squeal + .5f * Sin(3 * squeal)) + .45f * exhaust);
            float thump = shift * (.065f * Sin(shaft) + .4f * rumble) + impact * (1.9f * rumble + .2f * noise);
            float center = engine + tire + .17f * air * breeze + thump;
            float width = .027f * roll + .055f * air + .085f * grit * roll;
            samples[i] = Math.Clamp(master * (center + width * left), -.98f, .98f);
            samples[i + 1] = Math.Clamp(master * (center + width * right), -.98f, .98f);
            shift *= .99954f;
            impact *= .99962f;
        }

        if (device is null || deviceFailed) return;
        try
        {
            if (!device.IsAvailable) throw new InvalidOperationException("Output device stopped.");
            device.Submit(samples, Rate);
        }
        catch (Exception error)
        {
            deviceFailed = true;
            Console.Error.WriteLine($"Audio stopped. Continuing silently. {error.Message}");
        }
    }

    private float Noise()
    {
        seed = unchecked(seed * 1664525 + 1013904223);
        return (seed >> 8) * (1f / 8388608) - 1;
    }
}

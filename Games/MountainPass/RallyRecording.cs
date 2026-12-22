using NAudio.Wave;

// Hold a single frame so highlight cuts can fade on both sides without
// changing sample counts or the continuous live mix.
internal sealed class RallyRecording(string path) : IDisposable
{
    private readonly WaveFileWriter writer = new(path, new WaveFormat(RallySound.Rate, 16, 2));
    private readonly float[] pending = new float[2 * RallySound.Rate / 30];
    private int previousTick;

    public void Append(int tick, ReadOnlySpan<float> samples)
    {
        if (samples.Length != pending.Length || tick <= previousTick || tick % 4 != 0)
            throw new ArgumentException("Expected one 30 Hz stereo block on a four-tick boundary.");
        bool cut = previousTick == 0 || tick != previousTick + 4;
        Flush(cut);
        samples.CopyTo(pending);
        if (cut) Fade(start: true);
        previousTick = tick;
    }

    private void Fade(bool start)
    {
        const int frames = RallySound.Rate / 125;
        for (int i = 0; i < frames; i++)
        {
            int index = start ? 2 * i : pending.Length - 2 * (i + 1);
            float gain = i / (frames - 1f);
            pending[index] *= gain;
            pending[index + 1] *= gain;
        }
    }

    private void Flush(bool cut)
    {
        if (previousTick == 0) return;
        if (cut) Fade(start: false);
        writer.WriteSamples(pending, 0, pending.Length);
    }

    public void Dispose()
    {
        try
        {
            Flush(true);
            previousTick = 0;
        }
        finally
        {
            writer.Dispose();
        }
    }
}

using Aurelian.Audio;
using Aurelian.Musica;

namespace TinyFarm;

internal static class MusicPreview
{
    private const int Rate = 48_000;

    public static void WriteOverture(string output) =>
        Render(output, WillowOverture.Compile(), "Where-the-Willow-Bends", new("willow.overture"));

    public static void WriteDuet(string output) =>
        Render(output, AshDuet.Compile(), "The-Ash-Beneath-the-Mere", new("ash.duet"), acousticDuet: true);

    private static void Render(string output, CompiledScore music, string name, AudioEventId eventId, bool acousticDuet = false)
    {
        Directory.CreateDirectory(output);
        File.WriteAllBytes(Path.Combine(output, name + ".mid"), music.ToMidi());
        File.WriteAllText(Path.Combine(output, name + ".mir.json"), music.Inspect());

        using var resources = new AudioResourceScope();
        var backend = new NullAudioOutputBackend();
        using var mixer = new AurelianAudioRuntime(resources, backend);
        var layers = new List<MusicLayer>();
        foreach (var part in music.Score.Parts)
        {
            var clip = music.PreparePart(part.Name, new AudioAssetId(part.Name), Rate);
            resources.Add(clip);
            layers.Add(new(clip.Id));
            if (acousticDuet)
            {
                WriteWave(output, $"{name}-{layers.Count}", checked((int)clip.FrameCount),
                    DuetRoom.Process([clip.Samples]));
            }
        }
        using var voice = mixer.PlayMusicLayers(eventId, layers)
            ?? throw new InvalidOperationException($"Could not start {name}.");
        int frames = checked((int)resources.Get(layers[0].Asset).FrameCount);
        var blocks = Blocks();
        WriteWave(output, name, frames, acousticDuet ? DuetRoom.Process(blocks) : blocks);
        Console.WriteLine($"{music.Score.Bars} bars, {music.Performance.Length} notes, {frames} stereo frames.");

        IEnumerable<float[]> Blocks()
        {
            for (int start = 0; start < frames; start += Rate)
            {
                int count = Math.Min(Rate, frames - start);
                mixer.Update(TimeSpan.FromSeconds((double)count / Rate));
                yield return backend.LastSubmission;
            }
        }
    }

    public static void WriteWave(string output, string name, int frames, IEnumerable<float[]> blocks)
    {
        int bytes = checked(frames * 4);
        using var writer = new BinaryWriter(File.Create(Path.Combine(output, name + ".wav")));
        writer.Write("RIFF"u8);
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(Rate);
        writer.Write(Rate * 4);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);
        foreach (float[] block in blocks)
        {
            foreach (float sample in block)
            {
                if (!float.IsFinite(sample) || Math.Abs(sample) > 1)
                {
                    throw new InvalidDataException($"Invalid PCM level in '{name}'.");
                }
                writer.Write((short)Math.Round(sample * short.MaxValue));
            }
        }
        if (writer.BaseStream.Position != 44 + bytes)
        {
            throw new InvalidDataException("The mixer did not produce the requested number of stereo frames.");
        }
    }
}

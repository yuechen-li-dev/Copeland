using System.Text.Json;
using Aurelian.Musica.Counterpoint;
using Aurelian.Audio;
using Aurelian.Musica;

namespace TinyFarm;

internal static class MusicPreview
{
    private const int Rate = 48_000;

    public static void WriteOverture(string output) =>
        Render(output, WillowOverture.Compile(), "Where-the-Willow-Bends", new("willow.overture"));

    public static void WriteDuet(string output) =>
        Render(output, AshDuet.Compile(), "The-Ash-Beneath-the-Mere", new("ash.duet"), withRoom: true);

    public static void WriteRooks(string output)
    {
        const string name = "The-Rooks-of-February";
        var (music, trace) = FebruaryRooks.Compose(Strategy.Dominatus);
        Render(output, music, name, new("rooks.duet"), withRoom: true);
        var json = JsonSerializer.Serialize(trace, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(output, name + ".decisions.json"), json);

        var solo = FebruaryRooks.Compose(Strategy.DominatusSolo);
        Render(output, solo.Music, name + "-soloists", new("rooks.soloists"), withRoom: true);

        var control = FebruaryRooks.Compose(Strategy.NearestChordTone);
        Render(output, control.Music, name + "-control", new("rooks.control"), withRoom: true);
    }

    public static void WriteOrchard(string output)
    {
        InstrumentBank bank = OrchardBank.Load();
        var rooks = FebruaryRooks.Compose(Strategy.Dominatus).Music.Perform(GuitarPerformances.Rooks());
        var ash = AshDuet.Compile().Perform(GuitarPerformances.Ash());
        Compare("The-Rooks-of-February", rooks);
        Compare("The-Ash-Beneath-the-Mere", ash);

        void Compare(string name, CompiledScore take)
        {
            Render(output, take, name + "-m4", new(name + ".m4"), withRoom: true);
            Render(output, OrchardBank.Arrange(take, bank), name, new(name + ".steel"), withRoom: true);
            Render(output, OrchardBank.Arrange(take, bank, cedar: true), name + "-cedar",
                new(name + ".cedar"), withRoom: true);
        }
    }

    public static void WritePerformances(string output)
    {
        var rooks = FebruaryRooks.Compose(Strategy.Dominatus).Music;
        Compare("The-Rooks-of-February", rooks, GuitarPerformances.Rooks());
        Compare("The-Ash-Beneath-the-Mere", AshDuet.Compile(), GuitarPerformances.Ash());

        void Compare(string name, CompiledScore original, PerformancePlan plan)
        {
            Render(output, original, name + "-original", new(name + ".original"), withRoom: true);
            Render(output, original.Perform(plan), name, new(name + ".performed"), withRoom: true);
        }
    }

    private static void Render(string output, CompiledScore music, string name, AudioEventId eventId, bool withRoom = false)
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
            if (withRoom)
            {
                WriteWave(output, $"{name}-{layers.Count}", checked((int)clip.FrameCount),
                    DuetRoom.Process([clip.Samples]));
            }
        }
        using var voice = mixer.PlayMusicLayers(eventId, layers)
            ?? throw new InvalidOperationException($"Could not start {name}.");
        int frames = checked((int)resources.Get(layers[0].Asset).FrameCount);
        var blocks = Blocks();
        WriteWave(output, name, frames, withRoom ? DuetRoom.Process(blocks) : blocks);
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

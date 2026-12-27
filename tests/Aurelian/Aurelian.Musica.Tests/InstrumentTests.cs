using Aurelian.Audio;
using NAudio.Midi;
using Xunit;

namespace Aurelian.Musica.Tests;

public sealed class InstrumentTests
{
    private static readonly SampleRegion Soft = new("Soft", 60, 48, 72, 0, 800, 1, 63);
    private static readonly SampleRegion Hard = new("Hard", 60, 48, 72, 800, 800, 64, 127);

    private static byte[] Wave()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(3236);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(16000);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(3200);
        for (int i = 0; i < 1600; i++)
        {
            double phase = Math.Tau * (i % 800) / 40;
            writer.Write((short)(i < 800 ? Math.Sin(phase) * 16000 : -12000));
        }
        return stream.ToArray();
    }

    private static InstrumentBank Bank()
    {
        var definition = new BankDefinition("House",
        [
            new InstrumentPatch("Keys", "notes.wav", 2, [Soft, Soft with { Name = "Alternate" }, Hard]),
            new InstrumentPatch("Bell", "notes.wav", 14, [Soft with { MaxVelocity = 127, LoopStart = 40, LoopEnd = 760 }])
        ]);
        int reads = 0;
        var bank = InstrumentBank.Create(definition, _ =>
        {
            reads++;
            return Wave();
        });
        Assert.Equal(1, reads);
        return bank;
    }

    [Fact]
    public void RoundRobinIsPerPlayerPitchAndLayerAndFollowsPerformanceOrder()
    {
        var score = new Score("Tests", Key.DMajor, Meter.FourFour, 120, 1);
        foreach (string name in new[] { "Left", "Right" })
        {
            var bar = score.Part(name, MusicTone.Pluck).Bar(1);
            bar.At(3, new Pitch(60), 1, .4f);
            bar.At(0, new Pitch(60), 1, .4f);
            bar.At(1, new Pitch(60), 1, .5f);
            bar.At(2, new Pitch(61), 1, .4f);
        }

        var bank = Bank();
        var original = MusicCompiler.Compile(score);
        var binding = new InstrumentBinding(MusicTone.Pluck, "Keys");
        var assigned = original.WithInstruments(bank, binding);
        Assert.Equal(["Alternate", "Soft", "Hard", "Soft", "Alternate", "Soft", "Hard", "Soft"],
            assigned.Performance.Select(note => note.Instrument!.Region.Name));
        var plan = new PerformancePlan(Gain: .5f);
        var softer = assigned.Perform(plan);
        Assert.Equal("Alternate", softer.Performance[2].Instrument!.Region.Name);
        Assert.Equal(softer.Inspect(), original.Perform(plan).WithInstruments(bank, binding).Inspect());
        Assert.DoesNotContain("\"Samples\"", assigned.Inspect());
        Assert.Equal(original.Inspect(), assigned.WithInstruments(bank).Inspect());
    }

    [Fact]
    public void SamplesTransposeAtTheTargetRateAndSustainDoesNotReadTheAdjacentRegion()
    {
        var score = new Score("Tests", Key.DMajor, Meter.FourFour, 120, 1);
        score.Part("A", MusicTone.Pluck).Bar(1).At(0, new Pitch(72), 1, .4f, -1);
        score.Part("B", MusicTone.Pluck).Bar(1).At(0, new Pitch(60), 1, .4f, -1);
        score.Part("C", MusicTone.Pipe).Bar(1).At(1, new Pitch(76), 1);
        var original = MusicCompiler.Compile(score);
        var take = original.WithInstruments(Bank(), new InstrumentBinding(MusicTone.Pluck, "Keys"),
            new InstrumentBinding(MusicTone.Pluck, "Bell", "A"));
        var held = take.PreparePart("A", new("A"), 16000);
        var shortNote = take.PreparePart("B", new("B"), 16000);
        // The octave transposition offsets the doubled sample rate. Each 40 frames is one cycle.
        for (int i = 100; i < 5000; i += 40)
        {
            Assert.InRange(held.Samples[2 * (i + 10)], -.2f, -.19f);
            Assert.Equal(0, held.Samples[2 * i + 1]);
        }
        Assert.Equal(0, held.Samples[2 * 8000]);
        Assert.All(shortNote.Samples.Skip(3200), value => Assert.Equal(0, value));
        Assert.Equal(original.PreparePart("C", new("original")).ContentHash, take.PreparePart("C", new("C")).ContentHash);
        Assert.Equal(held.ContentHash, take.PreparePart("A", new("again"), 16000).ContentHash);

        using var stream = new MemoryStream(take.ToMidi());
        var file = new MidiFile(stream, true);
        Assert.Equal([14, 2, 73], Enumerable.Range(1, 3)
            .Select(i => (int)file.Events[i].OfType<PatchChangeEvent>().Single().Patch));
    }

    [Fact]
    public void InvalidZonesAndMissingCoverageAreExplicitErrors()
    {
        void Reject(params SampleRegion[] regions)
        {
            var patch = new InstrumentPatch("Broken", "notes.wav", 0, [.. regions]);
            Assert.Throws<InvalidDataException>(() => InstrumentBank.Create(new BankDefinition("B", [patch]), _ => Wave()));
        }

        Reject(Hard with { Frames = 801 });
        Reject(Soft with { LoopStart = 20 });
        Reject(Soft with { LoopStart = 100, LoopEnd = 80 });
        Reject(Soft, Hard with { MinVelocity = 63 });
        Reject(Hard with { Gain = float.NaN });
        var score = new Score("Outside", Key.DMajor, Meter.FourFour, 120, 1);
        score.Part("Treble", MusicTone.Pluck).Bar(1).At(0, new Pitch(73), 1);
        var music = MusicCompiler.Compile(score);
        var bank = Bank();
        var error = Assert.Throws<MusicDiagnosticException>(() =>
            music.WithInstruments(bank, new InstrumentBinding(MusicTone.Pluck, "Keys")));
        Assert.Equal("MUS1501", error.Code);
        Assert.Equal("Treble", error.Part);
        Assert.Equal(1, error.Bar);
        Assert.Equal("MUS1500", Assert.Throws<MusicDiagnosticException>(() =>
            music.WithInstruments(bank, new InstrumentBinding(MusicTone.Pluck, "Unknown"))).Code);
    }
}

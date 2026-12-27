using System.Text.Json;
using Aurelian.Audio;
using Xunit;
using static Aurelian.Musica.Duration;

namespace Aurelian.Musica.Tests;

public sealed class CompilerTests
{
    [Fact]
    public void WrittenRhythmAndPerformanceAreIndependentAndFrozen()
    {
        var score = new Score("Triplets", Key.DMajor, Meter.ThreeFour, 120, 1);
        Bar bar = score.Part("Melody", MusicTone.Pipe).Bar(1);
        bar.Rest(Quarter);
        for (int step = 1; step <= 3; step++)
        {
            bar.Play(new Degree(step), Eighth.Triplet());
        }
        bar.Play(new Degree(4), Quarter, gate: Duration.Half);
        var result = MusicCompiler.Compile(score);
        bar.Rest(Quarter);
        var written = result.Score.Parts[0].Bars[0];
        Assert.Equal(Duration.Half.Dotted(), written.WrittenLength);
        Assert.Equal(new Degree(4), written.Notes[3].Pitch.Relative);
        Assert.Equal([62, 64, 66, 67], result.Performance.Select(note => note.Pitch.Midi));
        Assert.Equal(new Duration(5, 3), result.Performance[2].Start);
        Assert.Equal(NoteAction.Off, result.Events[1].Action);
        Assert.Equal(NoteAction.On, result.Events[2].Action);
        Assert.Equal(result.Events[1].Time, result.Events[2].Time);
        Assert.Equal(Whole, result.Events[^1].Time);
        using var document = JsonDocument.Parse(result.Inspect());
        Assert.Equal(8, document.RootElement.GetProperty("Events").GetArrayLength());
        Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score));
    }

    [Fact]
    public void PcmBackendPreservesFractionalLoopLengthAndRingingTails()
    {
        var score = new Score("Short", Key.DMajor, new Meter(3, 8), 120, 1);
        var bar = score.Part("A", MusicTone.Pluck).Bar(1);
        bar.At(Quarter, new Pitch(60), Quarter, .5f, -1);
        var result = MusicCompiler.Compile(score);
        var clip = result.PreparePart("A", new("short"), 8_000);
        Assert.Equal(6_000, clip.FrameCount);
        Assert.NotEqual(0, clip.Samples[2]);
        Assert.Equal(0, clip.Samples[3]);
        Assert.Equal(0, clip.Samples[6_000]);
        Assert.Throws<KeyNotFoundException>(() => result.PreparePart("B", new("missing")));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void MeterErrorsIdentifyPartAndBar(int beats)
    {
        var score = new Score("Waltz", Key.DMajor, Meter.ThreeFour, 90, 8);
        score.Part("Pipe", MusicTone.Pipe).Bar(7).Play(new Degree(1), beats);
        var error = Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score));
        Assert.Equal("MUS1101", error.Code);
        Assert.Equal("Pipe", error.Part);
        Assert.Equal(7, error.Bar);
    }

    [Fact]
    public void RejectsBadPositionsPitchesAndDynamicsBeforeRendering()
    {
        void Reject(Action<Part> write, string diagnostic)
        {
            var score = new Score("Invalid", Key.DMajor, Meter.FourFour, 90, 1);
            write(score.Part("Test", MusicTone.Mallet));
            var error = Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score));
            Assert.Equal(diagnostic, error.Code);
        }
        Reject(part => part.Bar(2), "MUS1100");
        Reject(part => part.Bar(1).At(4, new Pitch(50), 1), "MUS1102");
        Reject(part => part.Bar(1).At(0, new Pitch(50), 0), "MUS1102");
        Reject(part => part.Bar(1).At(0, new Degree(1), 1, float.NaN), "MUS1103");
        Reject(part => part.Bar(1).At(0, new Degree(0), 1), "MUS1104");
        Reject(part => part.Bar(1).At(0, new Pitch(128), 1), "MUS1104");
    }

    [Fact]
    public void HeaderAndPartValidationPrecedeBarArithmetic()
    {
        var score = new Score("Bad meter", Key.DMajor, new Meter(3, 0), 90, 1);
        score.Part("A", MusicTone.Bass).Bar(1);
        Assert.Equal("MUS1000", Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score)).Code);
        var duplicate = new Score("Names", Key.DMajor, Meter.FourFour, 90, 1);
        duplicate.Part("A", MusicTone.Bass);
        duplicate.Part("A", MusicTone.Pipe);
        Assert.Equal("MUS1001", Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(duplicate)).Code);
    }
}

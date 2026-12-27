using Aurelian.Musica.Counterpoint;
using NAudio.Midi;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class OrchardBankTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RealBankCoversTheEntirePerformanceWithoutRewritingNotes(bool rooks)
    {
        var take = rooks
            ? FebruaryRooks.Compose(Strategy.Dominatus).Music.Perform(GuitarPerformances.Rooks())
            : AshDuet.Compile().Perform(GuitarPerformances.Ash());
        var bank = OrchardBank.Load();
        var steel = OrchardBank.Arrange(take, bank);
        var cedar = OrchardBank.Arrange(take, bank, cedar: true);
        Assert.Equal(take.Events, steel.Events);
        Assert.Contains(steel.Performance, note => note.Instrument?.Variation > 0);
        Assert.All(steel.Performance, note =>
        {
            Assert.NotNull(note.Instrument);
            Assert.Equal(take.Performance[note.Id], note with { Instrument = null });
            var other = cedar.Performance[note.Id];
            Assert.Equal(note with { Instrument = null }, other with { Instrument = null });
            Assert.Equal(note.Part == take.Score.Parts[0].Name, other.Instrument!.Patch == "Cedar");
        });
        using var stream = new MemoryStream(cedar.ToMidi());
        var midi = new MidiFile(stream, true);
        Assert.Equal(24, midi.Events[1].OfType<PatchChangeEvent>().First().Patch);
        Assert.Equal(25, midi.Events[2].OfType<PatchChangeEvent>().First().Patch);
        if (rooks)
        {
            Assert.Equal(33, midi.Events[3].OfType<PatchChangeEvent>().First().Patch);
        }
        string lower = take.Score.Parts[0].Name;
        var a = steel.PreparePart(lower, new("steel"), 24000);
        var b = cedar.PreparePart(lower, new("nylon"), 24000);
        Assert.Equal(a.FrameCount, b.FrameCount);
        Assert.NotEqual(a.ContentHash, b.ContentHash);
        Assert.Equal(a.ContentHash, OrchardBank.Arrange(take, bank).PreparePart(lower, new("repeat"), 24000).ContentHash);
    }
}

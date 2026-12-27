using Aurelian.Musica;
using Aurelian.Musica.Counterpoint;
using NAudio.Midi;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class GuitarPerformanceTests
{
    [Theory]
    [InlineData(true, 525)]
    [InlineData(false, 610)]
    public void TheSameWrittenNotesReachTheMidiTracksWithPerformedTimingAndDynamics(bool rooks, int count)
    {
        var written = rooks ? FebruaryRooks.Compose(Strategy.Dominatus).Music : AshDuet.Compile();
        var plan = rooks ? GuitarPerformances.Rooks() : GuitarPerformances.Ash();
        var take = written.Perform(plan);
        Assert.Equal(count, take.Performance.Length);
        Assert.Equal(written.Length, take.Length);
        Assert.Equal(take.ToMidi(), written.Perform(plan).ToMidi());
        Assert.Contains(take.Performance, note => note.Expression?.Touch?.Legato > 0);
        Assert.Contains(take.Performance, note => note.Expression?.Touch?.Shift > 0);
        Assert.Contains(take.Performance, note => note.Start < written.Performance[note.Id].Start);
        Assert.Contains(take.Performance, note => note.Start > written.Performance[note.Id].Start);
        Assert.All(take.Performance, note =>
        {
            var original = written.Performance[note.Id];
            var expression = Assert.IsType<NoteExpression>(note.Expression);
            Assert.Equal(original, note with
            {
                Start = note.Position.FromStart(take.Score.Meter),
                Gate = expression.WrittenGate,
                Velocity = expression.WrittenVelocity,
                Expression = null
            });
            Assert.True(note.Velocity is > 0 and < 1);
            Assert.True(note.Start + note.Gate <= take.Length);
        });

        using var stream = new MemoryStream(take.ToMidi());
        var midi = new MidiFile(stream, true);
        // Convert the rational to ticks before division so exact half-ticks stay exact.
        long Tick(Duration time)
        {
            decimal ticks = (decimal)time.Numerator * midi.DeltaTicksPerQuarterNote / time.Denominator;
            return (long)Math.Round(ticks, MidpointRounding.AwayFromZero);
        }

        for (int i = 0; i < take.Score.Parts.Length; i++)
        {
            var part = take.Score.Parts[i];
            var track = midi.Events[i + 1];
            var played = take.Performance.Where(note => note.Part == part.Name).OrderBy(note => note.Start).ToArray();
            var attacks = track.OfType<NoteOnEvent>().ToArray();
            Assert.Equal(played.Length, attacks.Length);
            Assert.Equal(Tick(take.Length), track.Last().AbsoluteTime);
            for (int j = 0; j < played.Length; j++)
            {
                var note = played[j];
                var attack = attacks[j];
                Assert.Equal(note.Pitch.Midi, attack.NoteNumber);
                Assert.Equal((int)Math.Round(note.Velocity * 127), attack.Velocity);
                Assert.Equal(Tick(note.Start), attack.AbsoluteTime);
                Assert.Equal(Tick(note.Start + note.Gate), attack.OffEvent.AbsoluteTime);
            }
        }
    }
}

using Aurelian.Audio;
using Xunit;

namespace Aurelian.Musica.Tests;

public sealed class ExpressionTests
{
    private static CompiledScore Melody()
    {
        var score = new Score("Pulse", Key.DMajor, Meter.FourFour, 120, 1);
        var guitar = score.Part("Lead", MusicTone.SteelString);
        guitar.Bar(1).At(0, new Pitch(60), Duration.Eighth, .8f);
        guitar.Bar(1).At(Duration.Eighth, new Pitch(62), 1, .8f);
        guitar.Bar(1).At(2, new Pitch(69), 1, .8f);
        score.Part("Bass", MusicTone.Bass).Bar(1).At(2, new Pitch(40), 1, .6f);
        return MusicCompiler.Compile(score);
    }

    [Fact]
    public void GestureShapesTheEnsembleWhileSwingAndShorteningBelongToOnePlayer()
    {
        var original = Melody();
        var plan = new PerformancePlan()
            .Conduct(new Gesture(1), new Gesture(1, .5f, 100, Offset: 2))
            .ForPart("Lead", new Feel(Swing: .625f, Gate: .5f));
        var take = original.Perform(plan);
        Assert.Same(original.Score, take.Score);
        Assert.Equal(.4f, take.Performance[2].Velocity);
        Assert.Equal(.3f, take.Performance[3].Velocity);
        Assert.Equal(new Duration(11, 5), take.Performance[2].Start);
        Assert.Equal(take.Performance[2].Start, take.Performance[3].Start);
        Assert.Equal(Duration.Eighth, take.Performance[2].Gate);
        Assert.Equal(Duration.Quarter, take.Performance[3].Gate);
        // Quarter of the way along the curve, smoothstep is 5/32.
        Assert.Equal(new Duration(21, 32), take.Performance[1].Start);
        Assert.Equal(Duration.Eighth, original.Performance[1].Start);
        Assert.Equal(original.ToMidi(), take.Perform(new PerformancePlan()).ToMidi());
        Assert.Equal(take.Inspect(), take.Perform(plan).Inspect());
    }

    [Fact]
    public void StrumSortsByPitchWithStableIdsAndCannotPassTheFollowingAttack()
    {
        var score = new Score("Roll", Key.DMajor, Meter.FourFour, 120, 1);
        var bar = score.Part("Hand", MusicTone.Pluck).Bar(1);
        foreach (int pitch in new[] { 64, 60, 67 })
        {
            bar.At(0, new Pitch(pitch), 1);
        }
        bar.At(new Duration(1, 8), new Pitch(60), 1);
        var plan = new PerformancePlan().ForPart("Hand", new Feel(StrumMs: -120));
        var take = MusicCompiler.Compile(score).Perform(plan);
        var attacks = take.Events.Where(item => item.Action == NoteAction.On).ToArray();
        Assert.Equal([2, 0, 1, 3], attacks.Select(item => item.NoteId));
        Assert.True(attacks[2].Time < attacks[3].Time);
        Assert.Equal(4, attacks.Select(item => item.Time).Distinct().Count());
    }

    [Fact]
    public void TouchChangesPcmWithoutChangingMidiAndVariationIsReproducible()
    {
        var score = Melody();
        var plan = new PerformancePlan(24).ForPart("Lead", new Feel(Guitar: new GuitarStyle()));
        var take = score.Perform(plan);
        Assert.Equal(score.ToMidi(), take.ToMidi());
        Assert.True(take.Performance[1].Expression!.Touch!.Value.Legato > 0);
        Assert.True(take.Performance[2].Expression!.Touch!.Value.Shift > 0);
        Assert.Null(take.Performance[3].Expression);
        var before = score.PreparePart("Lead", new("before"));
        var after = take.PreparePart("Lead", new("after"));
        Assert.Equal(before.FrameCount, after.FrameCount);
        Assert.False(before.Samples.SequenceEqual(after.Samples));
        Assert.Equal(after.Samples, score.Perform(plan).PreparePart("Lead", new("repeat")).Samples);

        var varied = new PerformancePlan(17).ForPart("Lead", new Feel(TimingMs: 9, Dynamics: .12f));
        var first = score.Perform(varied);
        var second = score.Perform(varied with { Seed = 19 });
        Assert.Equal(first.ToMidi(), score.Perform(varied).ToMidi());
        Assert.NotEqual(first.Performance[1].Start, second.Performance[1].Start);
        Assert.Equal(first.Performance[3], second.Performance[3]);
    }

    [Fact]
    public void InvalidPlansAndTimeReversalsAreDiagnosed()
    {
        var score = Melody();
        var plan = new PerformancePlan();
        void Reject(PerformancePlan settings, string code)
        {
            Assert.Equal(code, Assert.Throws<MusicDiagnosticException>(() => score.Perform(settings)).Code);
        }
        Reject(plan.ForPart("Ghost", new Feel()), "MUS1400");
        Reject(plan.ForPart("Lead", new Feel(Swing: float.NaN)), "MUS1400");
        Reject(plan.ForPart("Lead", new Feel()).ForPart("Lead", new Feel()), "MUS1400");
        Reject(plan.Conduct(new Gesture(1), new Gesture(1)), "MUS1401");
        Reject(plan.Conduct(new Gesture(2)), "MUS1401");
        Reject(plan.Conduct(new Gesture(1, DelayMs: 500), new Gesture(1, Offset: Duration.Eighth)), "MUS1402");
    }
}

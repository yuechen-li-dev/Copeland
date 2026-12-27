using static Aurelian.Musica.Duration;
using Xunit;

namespace Aurelian.Musica.Tests;

public sealed class TheoryTests
{
    [Fact]
    public void TripletsAndDottedValuesComposeWithoutRounding()
    {
        Assert.Equal(new Duration(0, 17), default);
        Assert.Equal(Quarter, Eighth.Triplet() * 3);
        Assert.Equal(Quarter, Eighth.Dotted() + Sixteenth);
        Assert.Equal(Duration.Half.Dotted(), Meter.ThreeFour.BarLength);
        Assert.Equal(new Duration(7, 2), new Meter(7, 8).BarLength);
        Assert.Equal(new Duration(19, 3), new Position(3, Eighth.Triplet()).FromStart(Meter.ThreeFour));
        Assert.True(new Duration(long.MaxValue, 2) > new Duration(long.MaxValue, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Duration(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Duration(-1));
    }

    [Fact]
    public void DegreeResolutionSpansOctavesAndBuildsDiatonicTriads()
    {
        var c = new Pitch(PitchClass.C, 4);
        Assert.Equal(60, c.Midi);
        Assert.Equal(c, new Pitch(PitchClass.C, 5) - Interval.Octave);
        Assert.Equal(Interval.PerfectFifth, new Pitch(PitchClass.G, 4) - c);
        Assert.Equal(Chord.Major(new Pitch(62)), Key.DMajor.Triad(1));
        Assert.Equal(Chord.Minor(new Pitch(71)), Key.DMajor.Triad(6));
        Assert.Equal(new Chord(new Pitch(73), new Pitch(76), new Pitch(79)), Key.DMajor.Triad(7));
        var minor = new Key(PitchClass.A, Mode.NaturalMinor);
        Assert.Equal(Chord.Minor(new Pitch(57)), minor.Triad(1, 3));
        Assert.Equal(new Pitch(84), minor.Resolve(new Degree(10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => minor.Resolve(new Degree(0)));
    }
}

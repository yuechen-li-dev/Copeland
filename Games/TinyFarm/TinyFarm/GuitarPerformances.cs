using Aurelian.Musica;

namespace TinyFarm;

/// <summary>Interpret the two existing scores without editing their written notes or rerunning any pitch choices.</summary>
internal static class GuitarPerformances
{
    public static PerformancePlan Rooks()
    {
        var reed = new Feel(DelayMs: -6, TimingMs: 9, Dynamics: .065f, Accent: .115f,
            Swing: .534f, Gate: .94f, Guitar: new GuitarStyle(.62f, 7, .54f, .45f));
        var rook = new Feel(DelayMs: 14, TimingMs: 12, Dynamics: .07f, Accent: .065f,
            Swing: .516f, Gate: 1.055f, Guitar: new GuitarStyle(.29f, 14, .86f, .64f));

        return new PerformancePlan(210, Gain: .905f, VelocityKnee: .84f)
            .Conduct(
                // Move forward, then take a breath as the answering player comes in.
                new(1, .84f), new(3, 1.08f, -63), new(5, .96f, 32), new(7, 1.11f, -65),
                new(8, .89f, 20), new(8, .73f, 174, .78f, Offset: 3),
                new(9, 1.04f, 146), new(12, 1.09f, -72), new(13, .93f, 8),
                new(15, 1.11f, -93), new(16, .98f, -35), new(17, .79f, 137),
                // In the exposed duet, wait for the other player at the end of each question.
                new(19, 1.04f, -46), new(20, .92f, 14), new(21, .84f, 145),
                new(23, 1.06f, -89), new(24, .94f, 0), new(24, .71f, 163, .77f, Offset: 3),
                new(25, 1.1f, 105), new(28, .94f, -96), new(29, 1.05f, -18),
                new(31, 1.16f, -167), new(32, 1.08f, -106), new(33, .84f, 174),
                new(35, 1.02f, -78), new(37, .9f, -137), new(38, .98f, -65),
                new(39, .73f, 324))
            .ForPart("Reed", reed, new(1, 1.14f), new(8, 1), new(9, .86f, 8, .91f),
                new(16, .9f), new(17, 1.14f, -8, 1.07f), new(21, .88f, 7), new(25, 1.02f),
                new(33, 1.07f), new(39, .88f))
            .ForPart("Rook", rook, new(1, 1.01f), new(8, 1.02f, 17), new(9, 1.05f, -13, .93f),
                new(16, 1.04f), new(17, .93f, 11), new(21, 1.11f, -8), new(25, 1.03f),
                new(32, 1.03f), new(33, .97f, 15), new(37, 1.08f), new(39, .92f, 27))
            .ForPart("Ground", new Feel(DelayMs: -10, TimingMs: 4, Dynamics: .04f, Gate: .91f))
            .ForPart("Lattice", new Feel(DelayMs: 5, TimingMs: 7, Dynamics: .08f, Accent: .1f,
                Swing: .526f, StrumMs: 45, Gate: .93f, Guitar: new GuitarStyle(.76f, 4, .25f, 0)));
    }

    public static PerformancePlan Ash()
    {
        var west = new Feel(DelayMs: -4, TimingMs: 8, Dynamics: .085f, Accent: .07f,
            Swing: .514f, StrumMs: 21, Guitar: new GuitarStyle(.53f, 6, .38f, .38f));
        var east = new Feel(DelayMs: 15, TimingMs: 11, Dynamics: .065f, Accent: .05f,
            StrumMs: 29, Gate: 1.035f, Guitar: new GuitarStyle(.4f, 16, .82f, .67f));

        return new PerformancePlan(941, Gain: .878f)
            .Conduct(
                new(1, .86f), new(3, 1.07f, -75), new(4, .96f, 12),
                new(5, 1.02f, 117), new(7, 1.06f, -110), new(8, .94f, -59),
                new(9, 1, 87), new(11, 1.13f, -98), new(13, .84f, 104),
                new(15, 1.07f, -77), new(16, .91f, -22), new(17, .87f, 195),
                // Leave the imitation exposed, then lean into the syncopation.
                new(19, 1.07f, -45), new(21, .91f, 70), new(23, 1.08f, -143),
                new(24, .96f, -74), new(25, .84f, 185), new(27, 1.02f, 67),
                new(29, 1.13f, -119), new(30, 1, -44), new(31, .95f, -81),
                new(32, .86f, 24), new(32, .7f, 212, .86f, Offset: 3),
                // Drive the thumb figures, pull back hard before the half-time return.
                new(33, 1.04f, 159), new(36, 1.12f, -148), new(37, .99f, -37),
                new(39, 1.13f, -204), new(40, 1.05f, -141), new(41, .75f, 278),
                new(43, 1.04f, -76), new(44, 1, -126), new(45, .85f, 90),
                new(46, 1.04f, -96), new(47, .95f, 47), new(48, .64f, 398))
            .ForPart("I - West bank", west, new(1, 1.05f), new(4, .93f), new(5, 1.12f, 14),
                new(9, .96f), new(17, .85f, -8), new(18, 1.18f, 18), new(20, .99f),
                new(25, 1.12f), new(29, .91f), new(33, 1, -9), new(37, 1.05f),
                new(40, .97f), new(41, 1.1f, 12), new(46, .94f), new(48, .78f, 36))
            .ForPart("II - East bank", east, new(1, 1.07f), new(4, 1.14f, 8),
                new(5, .92f, -19, .94f), new(9, 1.08f), new(13, .96f),
                new(17, 1.13f, -11), new(19, .89f, 15), new(21, 1.1f, 4),
                new(25, .96f, 26), new(29, 1.13f, -17, .93f), new(32, .92f, 9),
                new(33, 1.04f, 11), new(38, 1.04f), new(41, 1, 27), new(45, 1.09f),
                new(47, .89f, 37), new(48, .79f));
    }
}

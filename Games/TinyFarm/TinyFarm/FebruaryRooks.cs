using System.Collections.Immutable;
using Aurelian.Audio;
using Aurelian.Musica;
using Aurelian.Musica.Counterpoint;

namespace TinyFarm;

/// <summary>Two steel strings over a changing ground. Negative eighth counts are breaths.</summary>
internal static class FebruaryRooks
{
    public const string Title = "The Rooks of February";
    private const string Reed = "Reed";
    private const string Rook = "Rook";

    public static (CompiledScore Music, ImmutableArray<Decision> Trace) Compose(Strategy strategy)
    {
        var score = new Score(Title, new Key(PitchClass.E, Mode.NaturalMinor), Meter.FourFour, 100, 40);
        var frost = score.Section("Hoarfrost", 8);
        var flight = score.Section("Black wings", 8);
        var thaw = score.Section("Open water", 8);
        var gale = score.Section("The squall", 8);
        var home = score.Section("A single branch", 8);

        Change dominant = new(5, Quality: ChordQuality.Major);
        Change neapolitan = new(2, Quality: ChordQuality.Major, Alteration: -1);
        score.SetHarmony(
            1, 6, 3, 7, 4, 6, new Change(5, Quality: ChordQuality.Sus4), dominant,
            1, 7, 6, 4, 3, 7, new Change(4, 2), new Change(6, 2), dominant,
            3, new Change(7, Inversion: 1), 1, 6, 4, 1, neapolitan, dominant,
            1, neapolitan, new Change(1, 2), new Change(7, 2), 6, 4, new Change(2, 2),
            new Change(5, 2, ChordQuality.Major), 6, dominant,
            1, 6, 3, 7, 4, new Change(6, 2), new Change(5, 2, ChordQuality.Major), new Change(1, 8));

        var low = new Contour(Reed, 47, 64);
        var high = new Contour(Rook, 65, 83);
        // The reeds bow in threes. A call hangs over the first pair of changes.
        Bend(low, 1);
        high.Arc(2, 79, 71, 76, -1, 4, 1, 2, 3, 1, 4);
        high.Arc(4, 74, 81, 69, 2, 1, 1, 3, 1, 5, 2, -1);
        high.Arc(6, 67, 78, 71, -3, 2, 1, 2, 6, 1, 1, 3, 1, 3, -1);

        // Handoff. The low player starts answering across the beat.
        low.Arc(9, 52, 61, 54, 5, 1, 2, -1, 2, 1, 2, 2);
        low.Arc(11, 60, 50, 59, 3, 1, 4, -2, 1, 2, 3);
        low.Arc(13, 55, 64, 48, 4, 1, 3, 4, 2, 2);
        low.Arc(15, 57, 51, 59, 2, 2, 1, 1, 2, 3, -1, 4);
        for (int bar = 9; bar < 17; bar += 4)
        {
            high.Arc(bar, 76, 67, 79, -1, 1, 2, 1, 1, 2, 1, 1, 1, 2, 1, 2);
            high.Arc(bar + 2, 81, 71, 74, 3, 1, 1, 1, 2, 2, 1, 1, 3, -1);
        }

        // The bass and the third guitar drop out. The players finally share downbeats.
        low.Arc(17, 55, 63, 52, 2, 1, 1, 2, 2, 3, 1, 2, 2);
        low.Arc(19, 52, 60, 55, 4, 2, 1, 1, 3, 1, 4);
        low.Arc(21, 57, 48, 59, 3, 1, 2, 2, 2, 1, 1, 4);
        low.Arc(23, 53, 61, 51, 2, 2, 2, 2, 3, 1, 2, -2);
        high.Arc(17, 79, 69, 76, 4, 3, 1, 2, 2, 1, 1, 2);
        high.Arc(19, 79, 72, 81, 2, 1, 1, 4, 2, 2, 3, -1);
        high.Arc(21, 69, 78, 71, 2, 2, 3, 1, 4, 1, 1, 2);
        high.Arc(23, 77, 69, 75, 4, 1, 1, 2, 6, -2);

        // Two sixteen-eighth cycles, grouped 3+3+2 against 5+5+6.
        for (int bar = 25; bar < 33; bar += 2)
        {
            low.Arc(bar, 52, 62, 49, 2, 1, 2, 1, 2, 1, 2, 1, 2, 2);
            high.Arc(bar, 79, 66, 81, 3, 1, 1, 2, 1, 2, 3, 1, 2);
        }

        Bend(low, 33, endEarly: true);
        high.Arc(33, 79, 71, 76, -1, 4, 1, 2, 3, 1, 4);
        high.Arc(35, 74, 81, 69, 2, 1, 1, 3, 1, 5, 2, -1);
        high.Arc(37, 67, 78, 75, -3, 2, 1, 2, 4, 2, 2);
        low.Land(39, 52);
        high.Land(39, 76);

        var trace = Duet.Generate(score, low.Line(), high.Line(), strategy);
        var left = score.Part(Reed, MusicTone.SteelString);
        var right = score.Part(Rook, MusicTone.SteelString);
        foreach (var decision in trace)
        {
            bool lower = decision.Voice == Reed;
            Cue cue = decision.Cue;
            Part part = lower ? left : right;
            part.Bar(cue.At.Bar).At(cue.At.Offset, new Pitch(decision.Midi), cue.Gate,
                cue.Velocity * (lower ? .87f : 1.14f), lower ? -.63f : .63f);
        }

        var ground = new Pattern("Ground", 8, [new(0, Hit.Root, 6)]);
        var toll = new Pattern("Bell", 8, [new(0, 0, 5), new(3, 2, 3, .8f), new(6, 1, 2, .7f)]);
        var roll = new Pattern("Running water", 8,
            [new(0, 0, 4), new(1, 1, 2, .64f), new(2, 2, 3, .84f), new(3, 1, 2, .6f),
             new(4, 0, 4, .92f), new(5, 2, 3, .8f), new(6, 1, 2, .7f), new(7, 2, 1, .6f)]);
        score.Part("Ground", MusicTone.Bass).Accompany(
            new Accompaniment(ground, new Voicing(32, 54), .52f)
                .During(flight, Pattern.Bass).During(thaw, Pattern.Rest).During(gale, Pattern.Bass));
        score.Part("Lattice", MusicTone.SteelString).Accompany(
            new Accompaniment(Pattern.Arpeggio, new Voicing(43, 66).Pin(0, 47, 52, 55).Pin(score.Harmony.Length - 1, 52, 55, 59), .4f)
                .During(frost, toll).During(thaw, Pattern.Rest).During(gale, roll).During(home, Pattern.Block));
        return (MusicCompiler.Compile(score), trace);
    }

    private static void Bend(Contour line, int bar, bool endEarly = false)
    {
        line.Arc(bar, 52, 61, 48, 2, 1, 2, 1, 2, 2, 1, 2, 1, 2);
        line.Arc(bar + 2, 55, 63, 50, 2, 1, 2, 1, 2, 3, 1, 2, 2);
        line.Arc(bar + 4, 57, 49, 60, 2, 1, 2, 1, 2, 2, 1, 1, 4);
        if (!endEarly)
        {
            line.Arc(bar + 6, 59, 50, 55, 3, 1, 2, 1, 1, 4, 2, -2);
        }
    }

    private sealed class Contour(string name, int low, int high)
    {
        private readonly List<Cue> cues = [];

        public Line Line() => new(name, low, high, [.. cues]);

        public void Land(int bar, int target) =>
            cues.Add(new Cue(new Position(bar, 0), 7, target, .75f, CadenceMember: 0));

        public void Arc(int bar, int start, int turn, int finish, params int[] eighths)
        {
            int span = eighths.Sum(Math.Abs);
            if (span % 8 != 0)
            {
                throw new InvalidOperationException($"Unfinished bar in {name} at {bar}.");
            }
            int tick = 0;
            foreach (int count in eighths)
            {
                if (count > 0)
                {
                    double phase = 2.0 * tick / span;
                    double target = phase < 1 ? start + phase * (turn - start) : turn + (phase - 1) * (finish - turn);
                    var at = new Position(bar + tick / 8, new Duration(tick % 8, 2));
                    float velocity = count == 1 ? .61f : .78f;
                    if (tick % 8 == 0)
                    {
                        velocity += .09f;
                    }
                    cues.Add(new Cue(at, new Duration(count, 2), (int)Math.Round(target),
                        velocity, Ornament: count == 1 && tick % 4 != 0));
                }
                tick += Math.Abs(count);
            }
        }
    }
}

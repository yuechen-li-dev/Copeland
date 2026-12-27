using Aurelian.Audio;
using Aurelian.Musica;
using Aurelian.Musica.Counterpoint;

namespace TinyFarm;

/// <summary>Write both neighbours into the seasonal chart. Either part can stand alone.</summary>
internal static class EastLaneDuet
{
    public const string Orchard = "Iona";
    public const string Harbour = "Corin";

    public static void AddTo(Score score)
    {
        int home = score.Key.Resolve(new Degree(1, 3)).Midi;
        int high = home + 24;
        int eighths = score.Meter.Count * 8 / score.Meter.Unit;
        int half = eighths / 2;
        var seeds = new List<Cue>();
        var oars = new List<Cue>();

        // Count in eighths. A member pins one of the signature intervals. Elsewhere
        // the target only suggests a register and the two players listen to each other.
        void Seed(int bar, int offset, int length, int target, int? member = null)
        {
            var at = new Position(bar, new Duration(offset, 2));
            seeds.Add(new Cue(at, new Duration(length, 2), high + target,
                length == 1 ? .48f : .59f, Ornament: length == 1, CadenceMember: member));
        }

        void Oar(int bar, int offset, int length, int target, int? member = null)
        {
            var at = new Position(bar, new Duration(offset, 2));
            oars.Add(new Cue(at, new Duration(length, 2), home + target,
                length == 1 ? .42f : .56f, Ornament: length == 1, CadenceMember: member));
        }

        void Bud(int bar)
        {
            // Two quick steps up, a held fifth and a falling third.
            Seed(bar, half - 2, 1, 0, 0);
            Seed(bar, half - 1, 1, 4, 1);
            Seed(bar, half, half - 1, 7, 2);
            Seed(bar, eighths - 1, 1, 4, 1);
        }

        void Crossing(int bar)
        {
            // The long downstroke falls a fifth. The last short bow lifts into the next bar.
            Oar(bar, 0, half - 1, 7, 2);
            Oar(bar, half - 1, half, 0, 0);
            Oar(bar, eighths - 1, 1, 4, 1);
        }

        // First statement. The shipwright keeps rowing while the seed keeper takes a breath.
        Crossing(1);
        Bud(1);
        Oar(2, 0, half, -1);
        Oar(2, half, half, 4);
        Seed(2, half - 1, 2, 0);
        Seed(2, eighths - 2, 1, -3);
        Seed(3, 0, half, 5);
        Seed(3, half, 1, 2);
        Seed(3, half + 1, 1, 0);
        Oar(3, 1, eighths - 2, 0);
        Oar(4, 0, half, -1);
        Oar(4, half, 2, 2);
        Seed(4, eighths - 2, 1, 2);
        Seed(4, eighths - 1, 1, 4);
        Seed(5, 0, half, 7);
        Seed(5, half + 1, 2, 4);
        Oar(5, half - 1, half + 1, 4);
        Oar(6, 0, half, 0);
        Oar(6, half, half - 1, -3);
        Seed(6, half, 1, 0);
        Seed(6, half + 1, 1, 2);
        Seed(7, 0, half, 5);
        Oar(7, 1, 2, 2);
        Oar(7, 3, eighths - 3, 5);
        Seed(7, eighths - 2, 1, 4);
        Seed(7, eighths - 1, 1, 2);
        Seed(8, 0, half, -1);
        Oar(8, 0, eighths - 2, 2);

        // The session recording rests here. Trade the initiative in two-bar phrases.
        for (int bar = 9; bar <= 13; bar += 4)
        {
            Seed(bar, 0, 1, -3);
            Seed(bar, 1, 1, 0);
            Seed(bar, 2, half, 5);
            Oar(bar, half, half, 0);
            Oar(bar + 1, 0, 2, 4);
            Oar(bar + 1, 2, 2, 2);
            Oar(bar + 1, 4, eighths - 4, -2);
            Seed(bar + 1, half + 1, 2, 1);
            Oar(bar + 2, 0, half, 2);
            Oar(bar + 2, half, half - 1, 5);
            Seed(bar + 2, 1, 2, 7);
            Seed(bar + 2, half, 1, 4);
            Seed(bar + 2, half + 1, 1, 2);
            Seed(bar + 3, 0, half, 0);
            Oar(bar + 3, 0, eighths - 2, -1);
        }

        // The fair enters directly at 17. Restate both signatures here.
        Crossing(17);
        Bud(17);
        Oar(18, 0, half, 0);
        Seed(18, half, half - 1, 0);
        Seed(19, half - 2, 1, -1);
        Seed(19, half - 1, 1, 2);
        Seed(19, half, half, 5);
        Oar(19, 0, eighths - 1, 4);
        Oar(20, 0, half, 7);
        Oar(20, half, half, 2);
        Seed(20, 1, half, 2);
        Seed(21, half, 1, 4);
        Seed(21, half + 1, 1, 2);
        Oar(21, half - 1, half + 1, -1);
        Seed(22, 0, half, 0);
        Seed(22, half, 2, 5);
        Oar(22, 0, half, 4);
        Oar(22, half, half, 0);
        // Summer changes harmony halfway through bar 23.
        Oar(23, 0, half, 2);
        Oar(23, half, half, -1);
        Seed(23, 0, 2, 7);
        Seed(23, half, 2, 2);
        Seed(24, 0, half, 4, 1);
        Oar(24, 0, eighths - 1, 0, 0);

        var lower = new Line(Harbour, home - 4, home + 7, [.. oars]);
        var upper = new Line(Orchard, high - 4, high + 7, [.. seeds]);
        var trace = Duet.Generate(score, lower, upper, Strategy.Dominatus);
        var iona = score.Part(Orchard, MusicTone.Mallet);
        var corin = score.Part(Harbour, MusicTone.Bass);
        foreach (var note in trace)
        {
            var cue = note.Cue;
            bool seed = note.Voice == Orchard;
            var part = seed ? iona : corin;
            part.Bar(cue.At.Bar).At(cue.At.Offset, new Pitch(note.Midi), cue.Gate, cue.Velocity,
                seed ? -.42f : .32f);
        }
    }
}

using Aurelian.Audio;
using Aurelian.Musica;
using static Aurelian.Musica.Duration;

namespace TinyFarm;

internal static class FirstFerryComposition
{
    public static CompiledScore Compile()
    {
        var score = new Score("First Ferry", Key.DMajor, Meter.ThreeFour, bpm: 90, bars: 12);
        Accompaniment(score.Part("Strings", MusicTone.Pluck), score.Key);
        Melody(score.Part("Tune", MusicTone.Pipe));
        Answer(score.Part("Response", MusicTone.Mallet));
        return MusicCompiler.Compile(score);
    }

    private static Duration Hundredths(int count) => new(count, 100);

    private static void Accompaniment(Part strings, Key key)
    {
        int[] harmony = [1, 4, 6, 5, 1, 4, 5, 1, 1, 4, 5, 1];
        for (int i = 0; i < harmony.Length; i++)
        {
            int degree = harmony[i];
            var chord = key.Triad(degree, degree == 1 ? 4 : 3);
            // Keep the upper three strings close. Only IV uses root position.
            var (bass, low, mid, high) = degree == 4
                ? (chord.Root - Interval.Octave, chord.Root, chord.Third, chord.Fifth)
                : (chord.Root - new Interval(24), chord.Fifth - Interval.Octave, chord.Root, chord.Third);

            Bar bar = strings.Bar(i + 1);
            bar.At(0, bass, Hundredths(165), .87f, tone: MusicTone.Bass);
            bar.At(Hundredths(2), low, Hundredths(140), .44f, -.4f);
            bar.At(Hundredths(52), mid, Hundredths(120), .36f, -.35f);
            bar.At(1, high, Quarter.Dotted(), .54f, -.28f);
            bar.At(Hundredths(103), low, Quarter, .32f, -.4f);
            bar.At(2, mid, Hundredths(135), .43f, -.3f);
            if (i % 4 != 3)
            {
                bar.At(Hundredths(251), high, Hundredths(90), .28f, -.2f);
            }
        }
    }

    private static void Melody(Part tune)
    {
        // Scale steps relative to the home D. Zero is the leading tone just below it.
        Duration dotted = Quarter.Dotted();
        Measure(1, (3, dotted, 142), (5, Eighth, 49), (6, Eighth, 53), (5, Eighth, 55));
        Measure(2, (4, Duration.Half, 172), (1, Quarter, 87));
        Measure(3, (3, dotted, 145), (2, Eighth, 48), (1, Quarter, 95));
        Measure(4, (0, Duration.Half, 170), (2, Quarter, 93));

        Measure(5, (3, dotted, 145), (5, Eighth, 48), (8, Quarter, 96));
        Measure(6, (6, Duration.Half, 178), (4, Eighth, 53), (3, Eighth, 50));
        Measure(7, (2, dotted, 145), (0, Eighth, 48), (-2, Quarter, 92));
        Measure(8, (1, Duration.Half.Dotted(), 223));

        Measure(9, (5, Quarter, 95), (3, Eighth, 48), (2, Eighth, 48), (1, Quarter, 94));
        Measure(10, (-1, dotted, 148), (1, Eighth, 50), (4, Quarter, 96));
        Measure(11, (2, Quarter, 97), (0, Quarter, 93), (2, Quarter, 91));
        Measure(12, (1, Duration.Half.Dotted(), 245));

        void Measure(int number, params (int Step, Duration Value, int Gate)[] notes)
        {
            Bar bar = tune.Bar(number);
            float accent = .78f;
            foreach (var (step, value, gate) in notes)
            {
                Degree degree = step > 0 ? new Degree(step) : new Degree(7 + step, 3);
                bar.Play(degree, value, accent, .12f, gate: Hundredths(gate));
                accent = .63f;
            }
        }
    }

    private static void Answer(Part bells)
    {
        // Count eighths from the start of each four-bar phrase, leaving space for the recorded flute.
        Response(1, (9, 6), (10, 8), (11, 11), (12, 10), (15, 8), (16, 6), (18, 5), (20, 7), (21, 9));
        Response(5, (9, 11), (10, 8), (11, 6), (12, 5), (14, 7), (16, 9), (18, 10), (20, 9), (21, 8), (23, 5));
        Response(9, (9, 6), (10, 8), (11, 11), (12, 12), (14, 9), (16, 7), (18, 8), (20, 5), (21, 3), (22, 1));

        void Response(int firstBar, params (int Eighths, int Step)[] notes)
        {
            foreach (var (eighths, step) in notes)
            {
                Bar bar = bells.Bar(firstBar + eighths / 6);
                Duration offset = Eighth * (eighths % 6);
                float accent = eighths % 2 == 0 ? .48f : .33f;
                bar.At(offset, new Degree(step), Hundredths(185), accent, .48f);
                bar.At(offset + Hundredths(37), new Degree(step), Hundredths(140), accent * .22f, -.55f);
            }
        }
    }
}

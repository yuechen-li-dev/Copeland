using Aurelian.Audio;
using Aurelian.Musica;
using static TinyFarm.GuitarNote;
using static Aurelian.Musica.PhraseStep;
using static Aurelian.Musica.Duration;

namespace TinyFarm;

internal enum GuitarNote
{
    D2 = 38, Eb2, E2, F2, Fs2, G2, Ab2, A2, Bb2, B2,
    C3, Cs3, D3, Eb3, E3, F3, Fs3, G3, Ab3, A3, Bb3, B3,
    C4, Cs4, D4, Eb4, E4, F4, Fs4, G4, Ab4, A4, Bb4, B4,
    C5, Cs5, D5, Eb5, E5
}

/// <summary>The Ash Beneath the Mere. Two fingerpicked steel-string guitars in drop D.</summary>
internal static class AshDuet
{
    public static CompiledScore Compile()
    {
        var score = new Score("The Ash Beneath the Mere", new Key(PitchClass.D, Mode.NaturalMinor),
            Meter.FourFour, bpm: 100, bars: 48);
        var west = score.Part("I - West bank", MusicTone.SteelString);
        var east = score.Part("II - East bank", MusicTone.SteelString);
        const float left = -.72f;
        const float right = .72f;

        // I. The second player enters on the far side of the first bar line.
        var rain = score.Section("Rain on slate", 8);
        var pool = Roll("Pool", D2, A2, E3, A3, D4, F4, E4, A3);
        var bough = Roll("Bough", Bb2, F3, A3, C4, D4, A3, F3, E3);
        var bank = Roll("Bank", G2, D3, G3, Bb3, E4, D4, Bb3, G3);
        var thorn = Roll("Thorn", A2, E3, A3, Bb3, Cs4, E4, D4, Cs4);
        var lament = new Phrase("Lament",
            Pick(A4, 5), Pick(Bb4, 1, .55f), Pick(A4, 2), Pick(F4, 3), Pick(E4, 1), Pick(D4, 4),
            Pick(E4, 3), Pick(F4, 1, .59f), Pick(G4, 4), Pick(A4, 6), Rest(new Duration(1, 2)));
        var fall = new Phrase("Falling fourths",
            Pick(F4, 4), Pick(D4, 2), Pick(A3, 2), Pick(C4, 3), Pick(Bb3, 1), Pick(A3, 4),
            Pick(A3, 3), Pick(B3, 1), Pick(Cs4, 2), Pick(D4, 2), Pick(E4, 5), Pick(G4, 3));

        west.Play(rain, pool with { Pan = left, Gain = .88f });
        west.Play(rain, bough with { Pan = left }, 2);
        west.Play(rain, bank with { Pan = left }, 3);
        west.Play(rain, thorn with { Pan = left }, 4);
        east.Play(rain, lament with { Pan = right }, 2);
        east.Play(rain, new Phrase("Leading tone", Pick(G4, 3), Pick(F4, 1), Pick(E4, 4),
            Pick(Cs4, 4), Pick(A3, 3), Pick(Cs4, 1)) { Pan = right }, 4);

        // Exchange registers. A moving chromatic bass runs beneath the two top strings.
        east.Play(rain, Roll("Crossing", D3, A3, E4, F4, A4, G4, F4, E4) with { Pan = right }, 5);
        east.Play(rain, Roll("Mirror", Cs3, A3, E4, A4, G4, E4, Cs4, A3) with { Pan = right }, 6);
        east.Play(rain, Roll("Silt", C3, G3, D4, F4, E4, C4, G3, D4) with { Pan = right }, 7);
        east.Play(rain, Roll("Moss", B2, F3, A3, D4, Bb2, F3, A3, C4) with { Pan = right }, 8);
        west.Play(rain, fall with { Pan = left, Gain = .93f }, 5);
        west.Play(rain, new Phrase("Window", Pick(G4, 3), Pick(A4, 1), Pick(C5, 4), Pick(G4, 6), Pick(E4, 2),
            Pick(F4, 6), Pick(E4, 2), Pick(D4, 5), Rest(new Duration(3, 4))) { Pan = left }, 7);

        // II. Seven eighths against nine. The upper voice arches across the early downbeat.
        var cleft = score.Section("Cleft stone", 8);
        var seven = Roll("Seven", D2, A2, D3, F3, E3, A3, D3);
        var nine = Roll("Nine", Eb2, Bb2, D3, G3, Bb3, D4, A3, F3, A2);
        var arch = new Phrase("Arch",
            Pick(F4, 3), Pick(A4, 3), Pick(D5, 2), Pick(C5, 3), Pick(A4, 1), Pick(F4, 4),
            Pick(G4, 4), Pick(F4, 2), Pick(Eb4, 3), Pick(D4, 3), Pick(A3, 2), Pick(Cs4, 2));
        for (int pass = 0; pass < 2; pass++)
        {
            int bar = 1 + 4 * pass;
            west.Play(cleft, seven with { Pan = left }, bar);
            west.Play(cleft, nine with { Pan = left }, bar, offset: new Duration(7, 2));
            west.Play(cleft, seven with { Pan = left, Transpose = Interval.PerfectFifth }, bar + 2);
            west.Play(cleft, Roll("Return", Bb2, F3, A3, C4, A2, E3, G3, Bb3, Cs4) with { Pan = left },
                bar + 2, offset: new Duration(7, 2));
        }
        east.Play(cleft, arch with { Pan = right });
        east.Play(cleft, new Phrase("Contrary", Pick(E4, 2), Pick(C4, 2), Pick(B3, 2), Pick(A3, 4),
            Pick(E4, 2), Pick(D4, 2), Pick(F4, 4), Pick(G4, 2), Pick(A4, 2), Pick(Bb4, 4), Pick(A4, 2), Pick(E4, 4))
            { Pan = right }, 3);
        east.Play(cleft, arch with { Pan = right, Gain = .9f, Transpose = new Interval(-12) }, 5);
        east.Play(cleft, new Phrase("Suspension", Pick(C5, 6), Pick(B4, 2), Pick(A4, 3), Pick(E4, 1), Pick(G4, 2),
            Pick(F4, 6), Pick(E4, 2), Pick(Cs4, 4), Pick(E4, 2), Rest(1)) { Pan = right }, 7);

        // III. Two-bar subject, one bar of delay. The answer enters a fifth down.
        var shadows = score.Section("Two shadows", 8);
        var subject = new Phrase("Subject",
            Pick(D4, 3), Pick(E4, 1, .56f), Pick(F4, 2), Pick(A4, 2), Pick(G4, 3), Pick(F4, 1), Pick(E4, 4),
            Pick(F4, 3), Pick(G4, 1), Pick(A4, 2), Pick(C5, 2), Pick(Bb4, 3), Pick(A4, 1), Pick(G4, 4));
        var answer = subject with { Variation = "Answer", Transpose = new Interval(-7), Gain = .9f };
        var countersubject = new Phrase("Vespers",
            Pick(A4, 4), Pick(G4, 4), Pick(F4, 2), Pick(E4, 2), Pick(D4, 2), Pick(C4, 2),
            Pick(Bb3, 4), Pick(D4, 2), Pick(E4, 2), Pick(F4, 4), Pick(E4, 4));
        east.Play(shadows, subject with { Pan = right });
        west.Play(shadows, answer with { Pan = left }, 2);
        east.Play(shadows, countersubject with { Pan = right }, 3);
        var ground = new Phrase("Ground", Pick(D2, 8, .7f), Pick(A2, 8, .53f), Pick(Bb2, 8, .68f), Pick(F2, 8, .5f),
            Pick(G2, 8, .72f), Pick(D3, 8, .47f), Pick(Bb2, 8, .65f), Pick(A2, 8, .69f));
        west.Play(shadows, ground with { Pan = left });
        // The imitation dissolves. Keep the bass on the left and displace the top line.
        var sway = new Phrase("Sway", Pick(D2, 3, .83f, 8), Pick(A2, 3, .58f, 5), Pick(D3, 2, .65f),
            Pick(F3, 3, .7f), Pick(E3, 3, .62f), Pick(A2, 2, .5f));
        west.Play(shadows, sway with { Pan = left }, 5);
        west.Play(shadows, sway with { Pan = left, Transpose = new Interval(5) }, 6);
        west.Play(shadows, Roll("Birch", Bb2, F3, A3, D4, C3, G3, Bb3, E4) with { Pan = left }, 7);
        west.Play(shadows, thorn with { Pan = left, Gain = .82f }, 8);
        east.Play(shadows, new Phrase("Aloft", Rest(Sixteenth), Pick(A4, 6), Pick(C5, 2), Pick(D5, 7),
            Pick(Bb4, 4), Pick(A4, 2), Pick(G4, 5), Pick(F4, 3), Pick(D4, 2),
            Pick(F4, 6), Pick(D4, 3), Pick(E4, 4), Pick(G4, 3),
            Pick(E4, 4), Pick(Cs4, 4), Pick(A3, 6), Rest(Eighth)) { Pan = right }, 5);

        // IV. The west hand walks down in semitones. The east hand climbs in minor thirds,
        // then leaves its top note hanging over an empty beat.
        var black = score.Section("Under the weir", 8);
        var root = new Phrase("Lead weight", Pick(D3, 6, .86f, 15), Pick(A3, 2, .57f, 7), Pick(F4, 4, .75f),
            Pick(E4, 2, .66f), Pick(A3, 2, .48f));
        for (int i = 0; i < 4; i++)
        {
            west.Play(black, root with { Pan = left, Transpose = new Interval(-i) }, i + 1);
        }
        east.Play(black, new Phrase("Thorns", Rest(Eighth), Pick(A3, 6), Pick(D4, 4), Pick(F4, 4),
            Pick(Ab4, 7), Pick(G4, 1), Pick(E4, 4), Pick(Cs4, 4),
            Pick(Eb4, 4), Pick(G4, 3), Pick(Bb4, 1), Pick(C5, 8),
            Pick(D5, 8), Pick(B4, 4), Rest(1)) { Pan = right, Gain = .88f });
        var iron = Roll("Iron", Bb2, F3, Bb3, D4, F4, D4, C4, A3);
        west.Play(black, iron with { Pan = left }, 5);
        west.Play(black, iron with { Pan = left, Transpose = new Interval(-3) }, 6);
        west.Play(black, new Phrase("Undertow", Pick(E2, 6), Pick(Bb2, 2), Pick(D3, 4), Pick(G3, 2), Pick(Bb3, 2),
            Pick(A2, 4), Pick(E3, 3), Pick(G3, 1), Pick(Cs4, 5), Rest(new Duration(3, 4))) { Pan = left }, 7);
        var triplets = new Phrase("Falling glass",
            Triplet(A4), Triplet(F4), Triplet(D4), Triplet(C4), Triplet(D4), Triplet(F4),
            Pick(E4, 3), Pick(D4, 1), Pick(C4, 4));
        east.Play(black, triplets with { Pan = right }, 5);
        east.Play(black, triplets with { Pan = right, Transpose = new Interval(-3) }, 6);
        east.Play(black, new Phrase("Breath", Pick(G4, 6), Pick(F4, 2), Pick(E4, 4), Pick(D4, 4),
            Pick(Cs4, 2), Pick(D4, 2), Pick(E4, 4), Pick(Bb4, 5), Rest(new Duration(3, 4))) { Pan = right }, 7);

        // V. Fast alternating thumb figures in 5+5+6 sixteenths. The long line above
        // phrases in dotted beats, with a high point a full bar after the bass turns.
        var flood = score.Section("Flood mark", 8);
        var mill = Cascade("Wheel", D2, A3, D3, F4, E4, D2, A3, D3, D4, A3, D2, F3, A3, E4, D4, A3);
        var snare = Cascade("Snare", Bb2, F3, D4, F4, C4, Bb2, F3, A3, D4, C4, Bb2, F3, A3, C4, D4, F3);
        var current = Cascade("Current", G2, D3, Bb3, D4, A3, G2, D3, G3, Bb3, G3, G2, D3, G3, A3, Bb3, D4);
        var teeth = Cascade("Teeth", A2, E3, G3, E4, Cs4, A2, E3, Bb3, E4, D4, A2, E3, G3, Bb3, Cs4, E4);
        west.Play(flood, mill with { Pan = left });
        west.Play(flood, snare with { Pan = left }, 2);
        west.Play(flood, current with { Pan = left }, 3);
        west.Play(flood, teeth with { Pan = left }, 4);
        west.Play(flood, mill with { Pan = left, Gain = 1.08f }, 5);
        west.Play(flood, snare with { Pan = left, Gain = 1.09f }, 6);
        west.Play(flood, current with { Pan = left, Gain = 1.07f }, 7);
        west.Play(flood, new Phrase("Severed", Pick(A2, 3), Pick(E3, 1), Pick(A3, 2), Pick(Cs4, 2),
            Pick(E4, 4), Rest(1)) { Pan = left }, 8);

        var crest = new Phrase("Crest", Pick(A4, 6, .97f), Pick(G4, 3), Pick(F4, 1), Pick(E4, 3), Pick(D4, 3),
            Pick(F4, 5), Pick(G4, 1), Pick(A4, 4), Pick(C5, 6, .91f),
            Pick(Bb4, 6), Pick(A4, 4), Pick(G4, 3), Pick(D4, 3),
            Pick(E4, 6), Pick(F4, 2), Pick(E4, 3), Pick(D4, 1), Pick(Cs4, 4));
        east.Play(flood, crest with { Pan = right, Gain = 1.02f });
        east.Play(flood, new Phrase("White water", Pick(D5, 7, .96f), Pick(C5, 1), Pick(A4, 4), Pick(F4, 4),
            Pick(D4, 3), Pick(F4, 3), Pick(A4, 2), Pick(Bb4, 4), Pick(C5, 4),
            Pick(D5, 4), Pick(E5, 2), Pick(D5, 2), Pick(Bb4, 5), Pick(A4, 3),
            Pick(G4, 3), Pick(F4, 1), Pick(E4, 3), Pick(Cs4, 1), Pick(A3, 4), Rest(1)) { Pan = right }, 5);
        var toll = new Phrase("Toll", Pick(D3, 10, .53f), Rest(new Duration(3, 2)),
            Pick(Bb2, 10, .55f), Rest(new Duration(3, 2)), Pick(G2, 10, .58f), Rest(new Duration(3, 2)),
            Pick(A2, 10, .62f), Rest(new Duration(3, 2)));
        east.Play(flood, toll with { Pan = right, Gain = .78f }, repeat: 2);

        // VI. The arpeggio slows to half speed. The open E hangs over the returning low D.
        var trace = score.Section("What the water kept", 8);
        west.Play(trace, pool with { Pan = left, Stretch = 2, Gain = .77f });
        west.Play(trace, bough with { Pan = left, Stretch = 2, Gain = .75f }, 3);
        east.Play(trace, lament with { Pan = right, Gain = .77f });
        east.Play(trace, subject.Fragment(0, 7) with { Pan = right, Retrograde = true, Gain = .68f }, 3);
        east.Play(trace, new Phrase("Sinking", Pick(D4, 6), Pick(C4, 2), Pick(A3, 6), Pick(F3, 2))
            { Pan = right, Gain = .73f }, 4);
        west.Play(trace, bank with { Pan = left, Gain = .68f }, 5);
        west.Play(trace, thorn.Fragment(0, 5) with { Pan = left, Gain = .65f }, 6);
        east.Play(trace, new Phrase("Unanswered", Pick(Bb3, 3), Pick(D4, 3), Pick(F4, 2), Pick(G4, 6), Pick(F4, 2),
            Pick(E4, 4), Pick(Cs4, 6), Pick(E4, 12), Pick(D4, 8)) { Pan = right, Gain = .69f }, 5);
        west.Play(trace, new Phrase("Open strings", Pick(D2, 2, .71f, 28), Pick(A2, 2, .53f, 26),
            Pick(D3, 2, .43f, 24), Pick(A3, 2, .52f, 20), Pick(F4, 2, .48f, 12), Pick(E4, 16, .49f))
            { Pan = left }, 7);
        return MusicCompiler.Compile(score);
    }

    // Durations below count sixteenths. The sounding gate is independent of the next attack.
    private static PhraseStep Pick(GuitarNote pitch, int units, float velocity = .8f, int? ring = null)
    {
        // A finger lifts just after the following string speaks on the lyrical line.
        var gate = new Duration((ring ?? units) * 25 + 6, 100);
        return new PhraseStep(new Pitch((int)pitch), Sixteenth * units, velocity, gate);
    }

    private static PhraseStep Triplet(GuitarNote pitch) =>
        new(new Pitch((int)pitch), Eighth.Triplet(), .68f);

    private static Phrase Roll(string name, params GuitarNote[] notes)
    {
        var steps = new PhraseStep[notes.Length];
        for (int i = 0; i < notes.Length; i++)
        {
            // Let the thumb sustain, with a small delay before each pair's second finger.
            int gate = i == 0 ? 13 : 5;
            float velocity = i % 2 == 0 ? .68f : .53f;
            if (i == 0)
            {
                velocity = .81f;
            }
            Duration value = Eighth;
            if (i % 2 == 1)
            {
                value = new Duration(49, 100);
            }
            else if (i + 1 < notes.Length)
            {
                value = new Duration(51, 100);
            }
            steps[i] = Pick(notes[i], 2, velocity, gate) with { Value = value };
        }
        return new Phrase(name, steps);
    }

    private static Phrase Cascade(string name, params GuitarNote[] notes)
    {
        var steps = new PhraseStep[notes.Length];
        for (int i = 0; i < notes.Length; i++)
        {
            bool thumb = i is 0 or 5 or 10;
            float velocity = i % 2 == 0 ? .42f : .48f;
            steps[i] = thumb ? Pick(notes[i], 1, .69f, 5) : Pick(notes[i], 1, velocity, 2);
        }
        return new Phrase(name, steps);
    }
}

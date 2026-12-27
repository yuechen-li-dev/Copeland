using Aurelian.Audio;
using Aurelian.Musica;
using static Aurelian.Musica.Duration;
using static Aurelian.Musica.PhraseStep;

namespace TinyFarm;

/// <summary>Where the Willow Bends. A two-bar ferry call travels through eight scenes in 6/8.</summary>
internal static class WillowOverture
{
    private static readonly Duration Pulse = Quarter.Dotted();

    // The opening F# A B A recalls First Ferry. Give each tap a little breathing room.
    private static readonly Phrase Crossing = new Phrase("Crossing",
        Note(3, Quarter, .86f, new(9, 10)), Note(5, Eighth, .7f),
        Note(6, Eighth, .88f), Note(5, Eighth, .71f), Note(3, Eighth, .61f),
        Note(4, Pulse, .83f, new(7, 5)), Note(3, Eighth, .65f), Note(2, Eighth, .6f), Note(1, Eighth, .56f))
    {
        Pan = -.09f
    };

    private static readonly Phrase Lantern = new Phrase("Lantern",
        Note(6, Quarter, .79f), Note(8, Eighth, .65f), Note(10, Quarter, .82f), Note(9, Eighth, .63f),
        Note(8, Pulse, .77f), Note(6, Quarter, .66f), Note(4, Eighth, .54f))
    {
        Pan = .16f
    };

    private static readonly Phrase Landing = new Phrase("Landing",
        Note(2, Eighth, .7f), Note(3, Eighth, .62f), Note(4, Eighth, .66f),
        Note(5, Quarter, .85f), Note(7, Eighth, .62f),
        Note(8, Pulse, .81f), Rest(Pulse))
    {
        Pan = -.09f
    };

    public static CompiledScore Compile()
    {
        var score = new Score("Where the Willow Bends", Key.DMajor, new Meter(6, 8), bpm: 100, bars: 64);
        var flute = score.Part("Whistle", MusicTone.Pipe);
        var lute = score.Part("Lute", MusicTone.Pluck);
        var bells = score.Part("Bells", MusicTone.Mallet);
        var reed = score.Part("Low reed", MusicTone.Pipe);
        var harp = score.Part("Harp", MusicTone.Pluck);
        var bass = score.Part("Bass", MusicTone.Bass);

        var call = Crossing.Fragment(0, 5);
        var fall = Crossing.Fragment(5, 4);
        var reflection = Crossing with { Variation = "Reflection", InvertAround = new Degree(5) };
        var ripples = Crossing with { Variation = "Ripples", Stretch = Eighth, Pan = .42f };
        var home = Crossing with { Variation = "Home", DiatonicSteps = -2 };
        var longCall = Crossing with { Variation = "Long call", Stretch = 2 };

        var dawn = score.Section("First light", 8);
        Backing(dawn, [1, 4, 6, 5, 1, 4, 2, 5], .54f, Tide, Anchor);
        bells.Play(dawn, call with { Gain = .65f, Pan = .25f });
        lute.Play(dawn, fall with { Gain = .5f, Pan = -.36f }, bar: 2);
        bells.Play(dawn, call with { DiatonicSteps = -2, Gain = .53f }, bar: 3);
        flute.Play(dawn, Crossing with { Gain = .68f }, bar: 5);
        flute.Play(dawn, new Phrase("Upstream", Note(2, Pulse, .54f), Note(4, Pulse, .56f),
            Note(5, Duration.Half, .61f), Rest(Quarter)), bar: 7);
        bells.Play(dawn, fall with { Retrograde = true, Gain = .47f, Pan = .47f }, bar: 8);

        var ferry = score.Section("Ferry steps", 8);
        Backing(ferry, [1, 4, 6, 5, 1, 4, 5, 1], .83f, Weave, Stride);
        flute.Play(ferry, Crossing);
        flute.Play(ferry, home, bar: 3);
        flute.Play(ferry, Crossing, bar: 5);
        flute.Play(ferry, Landing, bar: 7);
        bells.Play(ferry, ripples with { Gain = .46f }, bar: 2);
        bells.Play(ferry, ripples with { Gain = .43f, DiatonicSteps = -2 }, bar: 4);
        reed.Play(ferry, fall with { DiatonicSteps = -2, Gain = .47f, Pan = .24f }, bar: 6);
        lute.Play(ferry, fall with { Retrograde = true, Gain = .56f }, bar: 8);

        var mill = score.Section("Waterwheels", 8);
        Backing(mill, [5, 6, 4, 1, 5, 6, 2, 5], .77f, Skipping, Stride);
        flute.Play(mill, reflection with { Gain = .86f });
        flute.Play(mill, reflection with { Gain = .8f, DiatonicSteps = -1 }, bar: 3);
        lute.Play(mill, ripples with { Gain = .57f, DiatonicSteps = 2 });
        lute.Play(mill, ripples with { Gain = .53f, DiatonicSteps = -2 }, bar: 2);
        lute.Play(mill, ripples with { Gain = .58f, Retrograde = true }, bar: 3, repeat: 2);
        bells.Play(mill, reflection with { Gain = .87f, Pan = .32f }, bar: 5);
        reed.Play(mill, reflection with { DiatonicSteps = -5, Gain = .62f }, bar: 5);
        flute.Play(mill, new Phrase("Turn", Rest(Eighth), Note(4, Eighth, .6f), Note(6, Eighth, .7f),
            Note(9, Quarter, .72f), Note(8, Eighth, .6f), Note(7, Pulse, .73f), Rest(Pulse)), bar: 7);

        var dusk = score.Section("Lantern song", 8);
        Backing(dusk, [6, 4, 1, 5, 6, 4, 2, 5], .68f, Tide, Anchor);
        reed.Play(dusk, Lantern with { Transpose = new Interval(-12), Gain = .92f });
        reed.Play(dusk, Lantern with { DiatonicSteps = -1, Transpose = new Interval(-12), Gain = .88f }, bar: 3);
        bells.Play(dusk, Lantern with { DiatonicSteps = -3, Gain = .55f, Pan = .4f }, bar: 3);
        flute.Play(dusk, Lantern with { Gain = .76f }, bar: 5);
        lute.Play(dusk, Lantern with { Retrograde = true, Gain = .44f, Pan = -.38f }, bar: 5);
        flute.Play(dusk, new Phrase("Lantern descent", Note(9, Quarter, .64f), Note(8, Eighth, .58f),
            Note(6, Pulse, .61f), Note(5, Duration.Half, .59f), Rest(Quarter)), bar: 7);

        var bridge = score.Section("Under the bridge", 8);
        Backing(bridge, [1, 1, 4, 4, 6, 6, 5, 5], .54f, Tide, Anchor);
        reed.Play(bridge, longCall with { Transpose = new Interval(-12), Gain = .78f });
        flute.Play(bridge, longCall with { DiatonicSteps = -2, Gain = .73f }, bar: 5);
        bells.Play(bridge, Crossing with { Retrograde = true, Gain = .39f, Pan = .41f }, bar: 3);
        lute.Play(bridge, fall with { Retrograde = true, Gain = .52f }, bar: 7, repeat: 2);

        var square = score.Section("Market round", 8);
        Backing(square, [1, 1, 4, 4, 6, 6, 5, 5], .93f, Skipping, Stride);
        int[] sequence = [0, 3, -2, 4];
        for (int i = 0; i < sequence.Length; i++)
        {
            var subject = call with { Variation = "Round", DiatonicSteps = sequence[i] };
            int bar = 1 + 2 * i;
            flute.Play(square, subject with { Gain = .85f }, bar);
            bells.Play(square, subject with { Pan = .36f, Gain = .78f }, bar + 1);
            lute.Play(square, subject with { Pan = -.4f, Stretch = Eighth, Gain = .61f }, bar, repeat: 2);
            reed.Play(square, subject with { Transpose = new Interval(-12), Gain = .62f }, bar + 1);
        }

        var returnHome = score.Section("Homecoming", 8);
        Backing(returnHome, [1, 4, 6, 5, 1, 4, 5, 1], 1, Weave, Stride);
        flute.Play(returnHome, Crossing);
        flute.Play(returnHome, home, bar: 3);
        flute.Play(returnHome, Crossing with { DiatonicSteps = 2 }, bar: 5);
        flute.Play(returnHome, Landing, bar: 7);
        reed.Play(returnHome, home with { Gain = .57f, Pan = .25f });
        reed.Play(returnHome, home with { DiatonicSteps = -4, Gain = .56f }, bar: 3);
        bells.Play(returnHome, Crossing with { Gain = .5f, Pan = .38f }, bar: 3);
        bells.Play(returnHome, Crossing with { Gain = .67f }, bar: 5);
        reed.Play(returnHome, Landing with { Transpose = new Interval(-12), Gain = .65f }, bar: 7);
        lute.Play(returnHome, ripples with { Gain = .47f, Transpose = new Interval(-12) }, bar: 5, repeat: 2);

        var bank = score.Section("At the willow", 8);
        Backing(bank, [6, 4, 1, 5, 4, 5, 1], .48f, Tide, Anchor);
        lute.Play(bank, Lantern with { Gain = .68f, Pan = -.28f });
        bells.Play(bank, call with { Gain = .53f }, bar: 3);
        reed.Play(bank, fall with { Gain = .57f, DiatonicSteps = -2 }, bar: 4);
        flute.Play(bank, fall with { Gain = .74f }, bar: 5);
        flute.Play(bank, Landing with { DiatonicSteps = -7, Gain = .66f }, bar: 6);
        bells.Play(bank, new Phrase("Last light", Note(3, Eighth, .36f), Note(5, Eighth, .33f),
            Note(8, Duration.Half, .48f, 4)), bar: 7);
        return MusicCompiler.Compile(score);

        void Backing(Section section, int[] roots, float gain, Phrase pattern, Phrase pulse)
        {
            for (int i = 0; i < roots.Length; i++)
            {
                int shift = roots[i] - 1;
                float level = gain;
                if (section == dawn && i < 4)
                {
                    level *= .66f;
                }
                harp.Play(section, pattern with { DiatonicSteps = shift, Gain = level }, i + 1);
                bass.Play(section, pulse with { DiatonicSteps = shift, Gain = level }, i + 1);
            }
        }
    }

    private static readonly Phrase Tide = new Phrase("Tide",
        Note(1, Eighth, .77f, 2), Note(5, Eighth, .51f, 1), Note(10, Eighth, .48f, 1),
        Note(8, Pulse, .56f))
    {
        Transpose = new Interval(-12), Pan = -.36f
    };

    private static readonly Phrase Weave = new Phrase("Weave",
        Note(1, Eighth, .69f, 1), Note(5, Eighth, .52f, 1), Note(8, Eighth, .46f, 1),
        Note(10, Eighth, .6f, 1), Note(8, Eighth, .48f, 1), Note(5, Eighth, .41f, 1))
    {
        Transpose = new Interval(-12), Pan = -.38f
    };

    private static readonly Phrase Anchor = new Phrase("Anchor", Note(1, 3, .93f, 2))
    {
        Transpose = new Interval(-24)
    };

    private static readonly Phrase Skipping = new Phrase("Skipping",
        Rest(Eighth), Note(5, Eighth, .59f), Note(10, Eighth, .49f),
        Rest(Eighth), Note(8, Eighth, .66f), Note(5, Eighth, .42f))
    {
        Transpose = new Interval(-12), Pan = -.38f
    };

    private static readonly Phrase Stride = new Phrase("Stride", Note(1, Pulse, .91f), Note(5, Pulse, .62f, 1))
    {
        Transpose = new Interval(-24)
    };
}

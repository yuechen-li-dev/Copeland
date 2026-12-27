using System.Collections.Immutable;
using Aurelian.Audio;
using Aurelian.Musica;
using Aurelian.Musica.Counterpoint;

namespace TinyFarm;

/// <summary>A Year in Four Movements. All four leads quote the same six eighths.</summary>
internal static class WillowmereSuite
{
    public const string SpringTitle = "Rain on the Footbridge";
    public const string SummerTitle = "Market Day Reel";
    public const string AutumnTitle = "Orchard at Dusk";
    public const string WinterTitle = "Snow in the Bell Tower";

    private static readonly Phrase Willow = Line("Willowmere", (3, 1), (5, 1), (6, 2), (5, 1), (3, 1));
    private static readonly Change Dominant = new(5, Quality: ChordQuality.Major);
    private static readonly Pattern River = new("Millstream", 6, [
        new(0, 0, 4), new(1, 1, 2, .72f), new(2, 2, 3, .88f),
        new(3, 1, 3, .7f), new(4, 2, 2, .82f), new(5, 1, 1, .57f)]);
    private static readonly Pattern Ground = new("Long roots", 1, [new(0, Hit.Root, 1)]);

    public static InstrumentBank Load() => InstrumentBank.Load(
        Path.Combine(AppContext.BaseDirectory, "Assets", "Music", "Village", "Village.json"));

    // Durations in local eighths. Zero is a breath.
    private static Phrase Line(string title, params (int Degree, int Length)[] notes)
    {
        var steps = new List<PhraseStep>();
        foreach (var (degree, length) in notes)
        {
            Duration time = new(length, 2);
            steps.Add(degree == 0 ? PhraseStep.Rest(time) :
                PhraseStep.Note(degree, time, length == 1 ? .68f : .8f));
        }
        return new Phrase(title, [.. steps]);
    }

    public static CompiledScore Spring(InstrumentBank bank, bool adaptive = false) =>
        Perform(SpringScore(), bank, 31, .95f, adaptive);

    public static (CompiledScore Music, ImmutableArray<Decision> Trace) SpringCounterpoint(InstrumentBank bank)
    {
        var score = SpringScore();
        var trace = Duet.Answer(score, SpringCello(), note =>
            note.Position.Bar is >= 9 and <= 12 ? note.Part == "Clarinet" : note.Part == "Flute");
        var cello = score.Part("Cello", MusicTone.Bass);
        foreach (var choice in trace)
        {
            var cue = choice.Cue;
            cello.Bar(cue.At.Bar).At(cue.At.Offset, new Pitch(choice.Midi), cue.Gate, cue.Velocity * .81f, .30f);
        }
        return (Perform(score, bank, 31, .95f, adaptive: false), trace);
    }

    // The cellist gets a rhythm and a register contour. Dominatus chooses each sounding pitch.
    private static Line SpringCello()
    {
        var cues = new List<Cue>();
        void Bow(int bar, int eighth, int length, int target, float strength = .61f, int? land = null)
        {
            var at = new Position(bar, new Duration(eighth, 2));
            cues.Add(new Cue(at, new Duration(length, 2), target, strength,
                Ornament: length == 1, CadenceMember: land));
        }

        // Wait for the flute's high B, then rise underneath it. Answer its rests across the bar line.
        Bow(1, 2, 3, 50);
        Bow(1, 5, 1, 54, .46f);
        Bow(2, 0, 2, 59, land: 0);
        Bow(2, 2, 2, 54);
        Bow(2, 4, 3, 59, .64f, land: 0);
        Bow(3, 1, 2, 55);
        Bow(3, 3, 2, 59);
        Bow(4, 1, 3, 49);
        Bow(4, 4, 1, 54, .45f);
        Bow(4, 5, 1, 55, .48f);
        Bow(5, 0, 4, 57, .7f);
        Bow(5, 4, 2, 54);
        Bow(6, 0, 3, 50);
        Bow(6, 3, 2, 54);
        Bow(7, 1, 2, 52);
        Bow(7, 3, 2, 59);
        Bow(7, 5, 1, 55, .5f);
        Bow(8, 0, 3, 49, .58f);
        Bow(8, 4, 2, 52, .5f);

        // Three even bows against each pair of dotted beats. The clarinet takes the lead.
        Bow(9, 0, 2, 59);
        Bow(9, 2, 2, 55);
        Bow(9, 4, 2, 59);
        Bow(10, 0, 3, 57);
        Bow(10, 3, 1, 59, .47f);
        Bow(10, 4, 2, 62);
        Bow(11, 0, 2, 59);
        Bow(11, 2, 2, 55);
        Bow(11, 4, 2, 52);
        Bow(12, 0, 4, 50);
        Bow(12, 4, 1, 55, .51f);
        Bow(12, 5, 1, 57, .54f);
        Bow(13, 0, 3, 59, .7f);
        Bow(13, 3, 2, 55);
        Bow(13, 5, 1, 52, .46f);
        Bow(14, 0, 3, 49);
        Bow(14, 3, 3, 57);
        Bow(15, 0, 2, 55);
        Bow(15, 2, 2, 59);
        Bow(15, 4, 2, 55);
        Bow(16, 0, 3, 57, .6f, land: 0);
        Bow(16, 4, 2, 49, .48f, land: 1);

        // Leave room for the harmonised winds, then climb out of their last breath.
        Bow(17, 2, 3, 50, .55f);
        Bow(17, 5, 1, 54, .43f);
        Bow(18, 0, 4, 59, .53f, land: 0);
        Bow(20, 5, 1, 52, .49f);
        Bow(21, 0, 3, 54);
        Bow(21, 3, 2, 57);
        Bow(21, 5, 1, 59, .49f);
        Bow(22, 0, 2, 62, .69f);
        Bow(22, 2, 2, 59);
        Bow(22, 4, 2, 55);
        Bow(23, 0, 3, 52);
        Bow(23, 3, 2, 49, .62f, land: 1);
        Bow(24, 0, 5, 50, .66f, land: 0);
        return new Line("Cello", 48, 62, [.. cues]);
    }

    private static Score SpringScore()
    {
        var score = new Score(SpringTitle, Key.DMajor, new Meter(6, 8), 99, 24);
        var brook = score.Section("First rain", 8);
        var bridge = score.Section("Footbridge", 8);
        var clear = score.Section("Sunbreak", 8);
        score.SetHarmony(1, 6, 4, 5, 3, 6, 2, 5,
            4, 1, 2, 6, 4, 3, 2, 5,
            1, 6, 4, 5, 3, 4, 5, 1);
        var flute = score.Part("Flute", MusicTone.Pipe);
        var rain = Line("Through the leaves",
            (2, 2), (3, 1), (1, 2), (0, 1),
            (4, 1), (6, 1), (8, 2), (7, 1), (6, 1),
            (5, 3), (2, 2), (0, 1),
            (3, 2), (5, 1), (7, 2), (8, 1));
        flute.Play(brook, Willow);
        flute.Play(brook, rain, 2);
        flute.Play(brook, Line("Drips", (6, 3), (5, 1), (3, 2), (4, 2), (2, 1), (1, 2), (2, 1),
            (2, 4), (0, 2)), 6);
        flute.Play(bridge, Line("Swallows", (8, 3), (9, 2), (8, 1), (7, 1), (5, 2), (3, 3),
            (4, 2), (6, 1), (5, 2), (4, 1), (3, 4), (0, 2)), 5);
        flute.Play(clear, Willow with { Variation = "Back in sunlight", Gain = 1.12f });
        flute.Play(clear, rain, 2);
        flute.Play(clear, Line("Home", (8, 2), (6, 1), (4, 2), (6, 1), (5, 2), (7, 1),
            (9, 2), (7, 1), (8, 5), (0, 1)), 6);

        var answer = score.Part("Clarinet", MusicTone.Pipe);
        answer.Play(bridge, Willow with { Variation = "Under the bridge", DiatonicSteps = -2 });
        answer.Play(bridge, Line("Round stones", (3, 3), (2, 1), (1, 2), (2, 2), (4, 1), (6, 2), (5, 1),
            (3, 5), (0, 1)), 2);
        answer.Play(clear, rain with { Variation = "Third below", DiatonicSteps = -2, Gain = .55f }, 2);
        score.Part("Piano", MusicTone.Mallet).Accompany(
            new Accompaniment(River, new Voicing(50, 72), .48f, -.33f).During(bridge, Pattern.Waltz));
        score.Part("Pizzicato", MusicTone.Bass).Accompany(new(Pattern.Bass, new Voicing(36, 56), .72f, .08f));
        score.Part("Violas", MusicTone.Pipe).Accompany(
            new Accompaniment(Pattern.Rest, new Voicing(50, 71), .21f, .38f).During(clear, Pattern.Block));
        return score;
    }

    public static CompiledScore Summer(InstrumentBank bank, bool adaptive = false)
    {
        var score = new Score(SummerTitle, new Key(PitchClass.G, Mode.Major), Meter.FourFour, 138, 24);
        var stalls = score.Section("Market day", 8);
        var dance = score.Section("Round dance", 8);
        var flags = score.Section("Flying flags", 8);
        score.SetHarmony(1, 4, 1, 5, 6, 4, 5, 1,
            6, 3, 4, 1, 2, 6, 4, 5,
            1, 4, 1, 5, 6, 4, new Change(5, 2), new Change(1, 2), 1);
        var fiddle = score.Part("Fiddle", MusicTone.Pipe);
        var turn = Line("Ribbon turn",
            (2, 1), (3, 1),
            (4, 2), (6, 1), (5, 1), (4, 2), (1, 1), (2, 1),
            (3, 1), (5, 2), (8, 1), (7, 1), (6, 1), (5, 2),
            (2, 2), (5, 1), (7, 2), (5, 1), (0, 2));
        foreach (var section in new[] { stalls, flags })
        {
            fiddle.Play(section, Willow with { Variation = "Heel and toe", Gain = 1.06f });
            fiddle.Play(section, turn, offset: 3);
            fiddle.Play(section, Line("Kite string",
                (6, 1), (8, 1), (10, 2), (9, 1), (8, 1), (6, 2),
                (4, 2), (8, 1), (6, 2), (4, 1), (3, 1), (4, 1),
                (5, 2), (2, 1), (7, 1), (8, 2), (7, 1), (8, 1),
                (8, 3), (5, 1), (3, 2), (0, 2)), 5);
        }
        var flute = score.Part("Flute", MusicTone.Pipe);
        flute.Play(dance, Line("Hands across",
            (8, 3), (6, 1), (3, 2), (5, 2), (7, 3), (5, 1), (3, 2), (0, 2),
            (6, 1), (8, 2), (6, 1), (4, 2), (3, 1), (4, 1), (5, 5), (0, 3),
            (4, 3), (6, 1), (9, 2), (8, 2), (6, 3), (3, 1), (1, 2), (0, 2),
            (6, 2), (4, 1), (6, 1), (8, 2), (6, 2), (7, 3), (5, 2), (0, 3)));
        flute.Play(flags, Willow with { Variation = "Pennants", DiatonicSteps = 2, Gain = .62f });
        flute.Play(flags, Line("Gliding", (8, 4), (6, 4), (5, 4), (3, 4), (2, 6), (0, 2)), 2);
        flute.Play(flags, Line("Final bow", (3, 4), (5, 4), (6, 6), (0, 2), (7, 4), (8, 4), (8, 4)), 5);

        var lift = new Pattern("Offbeat", 8, [new(2, Hit.All, 1), new(6, Hit.All, 1, .84f)]);
        score.Part("Accordion", MusicTone.Pipe).Accompany(
            new Accompaniment(lift, new Voicing(55, 73), .33f, -.4f).During(dance, Pattern.Alberti));
        score.Part("Pizzicato", MusicTone.Bass).Accompany(new(Pattern.Bass, new Voicing(36, 56), .78f));
        var kit = score.Part("Drums", MusicTone.Percussion);
        for (int bar = 1; bar <= 24; bar++)
        {
            var drum = kit.Bar(bar);
            void Beat(int eighth, int key, float velocity) =>
                drum.At(new Duration(eighth, 2), new Pitch(key), new Duration(2, 5), velocity, .16f);

            Beat(0, 36, .68f);
            if (bar == 24)
            {
                Beat(0, 54, .23f);
                continue;
            }
            Beat(2, 54, .15f);
            Beat(4, 61, .4f);
            Beat(6, 54, .21f);
            Beat(7, 60, .22f);
            if (bar % 4 == 0)
            {
                Beat(3, 60, .47f);
                Beat(5, 61, .63f);
            }
            if (bar > 8)
            {
                for (int i = 1; i < 8; i += 2)
                {
                    Beat(i, 82, .13f);
                }
            }
        }
        return Perform(score, bank, 62, .87f, adaptive);
    }

    public static CompiledScore Autumn(InstrumentBank bank, bool adaptive = false)
    {
        var score = new Score(AutumnTitle, new Key(PitchClass.D, Mode.NaturalMinor), new Meter(3, 4), 86, 24);
        var trees = score.Section("Last pears", 8);
        var lamps = score.Section("Lanterns", 8);
        var dusk = score.Section("Dusk", 8);
        score.SetHarmony(1, 6, 3, 7, 4, 1, 6, Dominant,
            3, 7, 1, 6, 4, 1, 4, Dominant,
            1, 6, 3, 7, 4, 6, Dominant, 1);
        var reed = score.Part("Clarinet", MusicTone.Pipe);
        var path = Line("Long shadows", (1, 3), (3, 1), (4, 2), (5, 4), (7, 2), (6, 1), (5, 1), (4, 2), (2, 2),
            (4, 3), (6, 2), (4, 1));
        reed.Play(trees, Willow with { Variation = "Falling leaves" });
        reed.Play(trees, path, 2);
        reed.Play(trees, Line("Turning", (3, 4), (2, 2), (1, 2), (3, 1), (6, 2), (5, 1), (5, 4), (0, 2)), 6);
        var song = Line("Lamplighter", (5, 4), (3, 2), (2, 2), (4, 2), (2, 2),
            (1, 3), (2, 1), (3, 2), (1, 5), (0, 1));
        var cello = score.Part("Cello", MusicTone.Bass);
        cello.Play(lamps, song with { Variation = "Down the lane", DiatonicSteps = -7 });
        cello.Play(lamps, path with { Variation = "From the hill", DiatonicSteps = -7, Gain = .68f }, 5);
        reed.Play(lamps, Line("First star", (6, 4), (8, 2), (10, 3), (9, 1), (8, 2),
            (6, 3), (4, 1), (6, 2), (5, 4), (0, 2)), 5);
        reed.Play(dusk, Willow with { Variation = "Last leaves", Gain = .82f });
        reed.Play(dusk, path, 2);
        reed.Play(dusk, Line("Gate latch", (8, 3), (6, 1), (3, 2), (2, 4), (5, 2), (1, 5), (0, 1)), 6);
        cello.Play(dusk, song with { DiatonicSteps = -7, Gain = .48f, Variation = "Far away" }, 2);
        score.Part("Piano", MusicTone.Mallet).Accompany(
            new Accompaniment(Pattern.Waltz, new Voicing(45, 67), .58f, -.26f).During(dusk, River));
        score.Part("Violas", MusicTone.Pipe).Accompany(
            new Accompaniment(Pattern.Block, new Voicing(51, 70), .2f, .32f).During(trees, Pattern.Rest));
        score.Part("Pizzicato", MusicTone.Bass).Accompany(
            new Accompaniment(Ground, new Voicing(36, 56), .55f).During(lamps, Pattern.Rest));
        return Perform(score, bank, 93, 1.01f, adaptive);
    }

    public static CompiledScore Winter(InstrumentBank bank, bool adaptive = false)
    {
        var score = new Score(WinterTitle, new Key(PitchClass.D, Mode.NaturalMinor), Meter.FourFour, 78, 24);
        var snow = score.Section("Snowfall", 8);
        var vigil = score.Section("Night watch", 8);
        var light = score.Section("Candlelight", 8);
        score.SetHarmony(1, 6, 3, 7, 4, 6, 7, Dominant,
            6, 3, 7, 1, 4, 6, 7, Dominant,
            1, 6, 3, 7, 4, 6, Dominant, new Change(1, Quality: ChordQuality.Major));
        var celesta = score.Part("Celesta", MusicTone.Mallet);
        var ice = Willow with { Variation = "Through the ice", Stretch = 2, DiatonicSteps = 7 };
        celesta.Play(snow, ice);
        celesta.Play(snow, Line("Frost", (8, 5), (0, 3), (9, 3), (11, 1), (9, 2), (0, 2),
            (11, 6), (0, 2), (13, 4), (11, 2), (8, 2), (9, 6), (0, 2), (12, 4), (0, 4)), 3);
        celesta.Play(vigil, ice with { Variation = "Reflection", Retrograde = true, Gain = .57f }, 5);
        celesta.Play(light, ice with { Variation = "Thaw", Gain = .86f });
        celesta.Play(light, Line("White roofs", (10, 4), (12, 4), (11, 3), (9, 1), (7, 4),
            (6, 6), (0, 2), (8, 3), (10, 1), (13, 4), (12, 4), (9, 4), (8, 6)), 3);
        var clarinet = score.Part("Clarinet", MusicTone.Pipe);
        clarinet.Play(vigil, Line("Watchman", (6, 6), (8, 2), (7, 2), (5, 4), (3, 2),
            (4, 6), (2, 2), (3, 5), (0, 3), (4, 6), (6, 2), (8, 5), (6, 3),
            (7, 2), (4, 2), (2, 4), (2, 5), (0, 3)) with { Gain = .72f });
        var bells = score.Part("Bells", MusicTone.Mallet);
        foreach (int bar in new[] { 1, 5, 9, 17, 21, 24 })
        {
            bells.Bar(bar).At(0, new Degree(8), 3, .29f, .46f);
        }
        score.Part("Cello", MusicTone.Bass).Accompany(new(Ground, new Voicing(38, 58), .45f, -.1f));
        score.Part("Violas", MusicTone.Pipe).Accompany(
            new Accompaniment(Pattern.Block, new Voicing(51, 69), .24f, .28f).During(snow, Pattern.Rest));
        var sparks = new Pattern("Falling snow", 8, [new(1, 0, 5), new(3, 2, 4), new(6, 1, 2, .65f)]);
        score.Part("Piano", MusicTone.Mallet).Accompany(
            new Accompaniment(sparks, new Voicing(54, 74), .37f, -.36f).During(vigil, Pattern.Rest));
        return Perform(score, bank, 124, .99f, adaptive);
    }

    // Follow the actual harmonic slots, including Summer's two half-bar changes.
    // The high line falls across the beat. The lower one answers on the offbeats.
    private static void AddVillageParts(Score score)
    {
        var rain = new Pattern("On the eaves", 12, [
            new(1, 2, 4), new(5, 1, 3, .56f), new(8, 0, 4, .75f), new(10, 1, 2, .42f)]);
        var triple = new Pattern("Lantern waltz", 6, [
            new(0, Hit.Root, 2), new(2, Hit.All, 1, .68f), new(4, Hit.All, 1, .84f)]);
        var dance = new Pattern("Skipping ropes", 8, [
            new(0, Hit.Root, 2), new(1, 2, 1, .74f), new(3, Hit.All, 1, .8f),
            new(4, Hit.Fifth, 2), new(6, Hit.All, 1, .85f)]);
        score.Part("Droplets", MusicTone.Mallet).Accompany(new(rain, new Voicing(69, 88), .32f, .42f));
        score.Part("Bunting", MusicTone.Pipe).Accompany(new(
            score.Meter.BarLength == 3 ? triple : dance, new Voicing(53, 73), .32f, -.34f));
    }

    private static CompiledScore Perform(Score score, InstrumentBank bank, int seed, float gain, bool adaptive)
    {
        if (adaptive)
        {
            AddVillageParts(score);
            EastLaneDuet.AddTo(score);
        }
        var plan = new PerformancePlan(seed, Gain: gain, VelocityKnee: .9f).Conduct(
            new Gesture(1, .89f), new Gesture(5, 1.05f, -23), new Gesture(8, .83f, 22),
            new Gesture(10, 1), new Gesture(15, 1.1f, -28), new Gesture(16, .9f, 28),
            new Gesture(18, 1.07f), new Gesture(22, 1.14f, -20), new Gesture(24, .81f, 50));
        var music = MusicCompiler.Compile(score);
        var routes = new List<InstrumentBinding>();
        foreach (var part in music.Score.Parts)
        {
            Feel feel = part.Name switch
            {
                "Flute" or "Clarinet" => new(TimingMs: 10, Dynamics: .06f, Gate: .94f),
                "Fiddle" => new(TimingMs: 6, Dynamics: .08f, Gate: .89f, Accent: .09f),
                "Violas" or "Cello" or EastLaneDuet.Harbour => new(DelayMs: -15, TimingMs: 6, Gate: 1.03f),
                "Drums" => new(TimingMs: 4, Dynamics: .08f, Accent: .08f),
                _ => new(TimingMs: 8, Dynamics: .065f, Accent: .06f)
            };
            plan = plan.ForPart(part.Name, feel);
            float level = part.Name switch
            {
                EastLaneDuet.Orchard => .74f,
                EastLaneDuet.Harbour => .72f,
                "Violas" => .7f,
                "Cello" => .78f,
                "Piano" => 1.24f,
                "Fiddle" => 1.1f,
                "Celesta" => .88f,
                _ => 1f
            };
            string patch = part.Name switch
            {
                "Droplets" or EastLaneDuet.Orchard => "Celesta",
                EastLaneDuet.Harbour => "Cello",
                "Bunting" => "Accordion",
                _ => part.Name
            };
            routes.Add(new InstrumentBinding(part.Tone, patch, part.Name, level));
        }
        return music.Perform(plan).WithInstruments(bank, [.. routes]);
    }
}

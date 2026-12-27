using Aurelian.Audio;
using Aurelian.Musica;
using TinyFarm.Core;

namespace TinyFarm;

/// <summary>The six original neighbours each have a short call and a second, answering instrument.</summary>
internal sealed record Neighbour(ActorId Actor, string Name, string Instrument, string Answer,
    int Octave, float Gain, float AnswerGain)
{
    public string Reply { get; } = Name + " reply";
}

internal static class WillowmereNeighbours
{
    public static readonly Neighbour Ada = new(TinyFarmVillageLife.Ada, "Ada", "Pizzicato", "Piano", 4, 1.05f, 1.2f);
    public static readonly Neighbour Bram = new(TinyFarmVillageLife.Bram, "Bram", "Accordion", "Clarinet", 4, .85f, .73f);
    public static readonly Neighbour Nell = new(TinyFarmVillageLife.Nell, "Nell", "Bells", "Flute", 5, .58f, .78f);
    public static readonly Neighbour Elias = new(TinyFarmIds.Elias, "Elias", "Clarinet", "Piano", 4, .94f, 1.18f);
    public static readonly Neighbour Mara = new(TinyFarmIds.Mara, "Mara", "Flute", "Fiddle", 5, .92f, .41f);
    public static readonly Neighbour Sela = new(TinyFarmIds.Sela, "Sela", "Fiddle", "Pizzicato", 4, .61f, .86f);
    public static readonly IReadOnlyList<Neighbour> All = [Ada, Bram, Nell, Elias, Mara, Sela];

    public static CompiledScore Arrange(ScoreMir movement, InstrumentBank bank)
    {
        var score = new Score(movement.Title + " · Neighbours", movement.Key, movement.Meter, movement.Bpm, movement.Bars);
        var chart = movement.Harmony!.Value;
        score.SetHarmony([.. chart.Select(slot => slot.Symbol)]);
        var plan = new PerformancePlan(143, VelocityKnee: .92f);
        var routes = new List<InstrumentBinding>();
        foreach (var person in All)
        {
            var call = score.Part(person.Name, Tone(person.Instrument));
            var reply = score.Part(person.Reply, Tone(person.Answer));
            Write(score, person, call, reply, movement.Bars);
            plan = plan.ForPart(person.Name, new Feel(TimingMs: 6, Dynamics: .06f, Gate: .9f))
                .ForPart(person.Reply, new Feel(DelayMs: 8, TimingMs: 5, Dynamics: .05f, Gate: .93f));
            routes.Add(new InstrumentBinding(Tone(person.Instrument), person.Instrument, person.Name, person.Gain));
            routes.Add(new InstrumentBinding(Tone(person.Answer), person.Answer, person.Reply, person.AnswerGain));
        }
        return MusicCompiler.Compile(score).Perform(plan).WithInstruments(bank, [.. routes]);
    }

    private static MusicTone Tone(string instrument) => instrument switch
    {
        "Piano" or "Bells" => MusicTone.Mallet,
        "Pizzicato" => MusicTone.Pluck,
        _ => MusicTone.Pipe
    };

    private static void Write(Score score, Neighbour person, Part call, Part reply, int bars)
    {
        int half = (int)score.Meter.BarLength.ToBeats();
        int end = half * 2;
        int home = score.Key.Resolve(new Degree(1, person.Octave)).Midi;
        for (int bar = 1; bar <= bars; bar++)
        {
            // Offsets are eighths. Resolve each attack against the actual slot, including
            // summer's split cadence and the major third at the end of winter.
            void Play(Part part, int at, int degree, int length, int octave = 0)
            {
                var position = new Position(bar, new Duration(at, 2));
                var time = position.FromStart(score.Meter);
                var chord = score.Harmony.Last(slot => slot.Start <= time);
                int root = score.Key.Resolve(new Degree(chord.Symbol.Degree, person.Octave)).Midi + chord.Symbol.Alteration;
                if (root > home + 5)
                {
                    root -= 12;
                }
                int interval = degree switch
                {
                    1 => 0,
                    2 => 2,
                    3 => (chord.PitchClasses[1] - chord.PitchClasses[0] + 12) % 12,
                    4 => 5,
                    5 => (chord.PitchClasses[2] - chord.PitchClasses[0] + 12) % 12,
                    8 => 12,
                    _ => throw new ArgumentOutOfRangeException(nameof(degree))
                };
                float velocity = length == 1 ? .58f : .68f;
                var pitch = new Pitch(root + interval + octave * 12);
                part.Bar(bar).At(position.Offset, pitch, new Duration(length, 2), velocity,
                    part == call ? -.24f : .28f);
            }

            void Sing(int at, int degree, int length) => Play(call, at, degree, length);
            void Echo(int at, int degree, int length, int octave = 0) => Play(reply, at, degree, length, octave);

            if (bar == bars)
            {
                Sing(0, 1, half);
                Echo(1, 3, end - 2, person.Octave == 5 ? -1 : 0);
                continue;
            }

            bool question = bar % 2 == 1;
            if (person == Ada)
            {
                // Wheel teeth alternate between the rim and the hub.
                if (question)
                {
                    Sing(0, 1, 1);
                    Sing(1, 5, 1);
                    Sing(half, 3, 1);
                    Sing(end - 1, 5, 1);
                    Echo(2, 1, 2, 1);
                }
                else
                {
                    Sing(1, 3, 1);
                    Sing(half, 1, 1);
                    Echo(0, 5, 2);
                    Echo(half + 1, 3, 1);
                    Echo(end - 1, 1, 1);
                }
            }
            else if (person == Bram)
            {
                // A low pickup and a long, warm downbeat, like a tavern chorus.
                if (question)
                {
                    Play(call, 0, 5, 2, -1);
                    Sing(half - 1, 1, 1);
                    Sing(half, 3, half);
                    Echo(half, 5, 2);
                }
                else
                {
                    Sing(0, 1, half);
                    Echo(1, 3, 2);
                    Echo(half, 2, 1);
                    Echo(half + 1, 1, half - 1);
                }
            }
            else if (person == Nell)
            {
                // The old ferry signal, two strikes and the distant third.
                if (question)
                {
                    Sing(0, 5, 2);
                    Sing(half, 3, 2);
                    Echo(half - 1, 1, half, -1);
                }
                else
                {
                    Sing(0, 1, half);
                    Echo(1, 5, half - 1, -1);
                    Echo(half, 3, half, -1);
                }
            }
            else if (person == Elias)
            {
                // The river runs down the scale. Piano ripples move upstream.
                if (question)
                {
                    Sing(0, 5, half - 1);
                    Sing(half - 1, 4, 1);
                    Sing(half, 3, half);
                    Echo(1, 1, 2);
                    Echo(half + 1, 5, 1);
                }
                else
                {
                    Sing(0, 2, 1);
                    Sing(1, 1, half);
                    Echo(half - 1, 3, 1);
                    Echo(half, 5, 1);
                    Echo(end - 1, 8, 1);
                }
            }
            else if (person == Mara)
            {
                // A little turn around the third opens into a long stem.
                if (question)
                {
                    Sing(0, 3, 1);
                    Sing(1, 2, 1);
                    Sing(2, 3, 1);
                    Sing(half, 5, half - 1);
                    Echo(half - 1, 1, half, -1);
                }
                else
                {
                    Sing(1, 3, 2);
                    Echo(0, 5, half, -1);
                    Echo(half, 3, 1, -1);
                    Echo(half + 1, 1, half - 1, -1);
                }
            }
            else if (person == Sela)
            {
                // Two quick calls from the market stall and a leap on the offbeat.
                if (question)
                {
                    Sing(1, 1, 1);
                    Sing(2, 1, 1);
                    Sing(half + 1, 5, half - 1);
                    Echo(0, 1, 1, -1);
                    Echo(half, 3, 1);
                }
                else
                {
                    Sing(0, 3, 1);
                    Sing(1, 5, 2);
                    Echo(half - 1, 1, 1);
                    Echo(half, 3, 1);
                    Echo(end - 1, 5, 1);
                }
            }
        }
    }
}

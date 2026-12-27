using System.Collections.Immutable;

namespace Aurelian.Musica.Counterpoint;

public enum Strategy { NearestChordTone, DominatusSolo, Dominatus }

/// <summary>Target is the desired register at this attack. Only a cadence requests a particular chord member.</summary>
public readonly record struct Cue(Position At, Duration Gate, int Target, float Velocity,
    bool Ornament = false, int? CadenceMember = null);

public sealed record Line(string Name, int Low, int High, ImmutableArray<Cue> Cues);
public sealed record Candidate(int Midi, float Utility);
public sealed record Decision(string Voice, Cue Cue, int Slot, int? Partner, int Midi,
    ImmutableArray<Candidate> Candidates);

/// <summary>Offline duet. Both players read the same resolved score, each with a private melodic history.</summary>
public static class Duet
{
    public static ImmutableArray<Decision> Generate(Score score, Line lower, Line upper, Strategy strategy)
    {
        if (score.Bpm is < 4 or > 1000 || score.Harmony.IsDefaultOrEmpty || lower.High >= upper.Low || lower.Name == upper.Name
            || !Enum.IsDefined(strategy))
        {
            throw new ArgumentException("Expected harmony, distinct players in separate registers and a valid strategy.");
        }
        var scale = Scale(score);
        var bass = new Player(lower);
        var treble = new Player(upper);
        var schedule = Prepare(score, bass).Concat(Prepare(score, treble))
            .OrderBy(attack => attack.Start).ToArray();
        var result = ImmutableArray.CreateBuilder<Decision>();
        // Stable sort gives the lower player the initiative on simultaneous attacks.
        foreach (Attack attack in schedule)
        {
            Player player = attack.Player;
            Player other = player == bass ? treble : bass;
            int? partner = strategy == Strategy.Dominatus && other.Release > attack.Start ? other.Last : null;
            var decision = Choose(attack, scale, strategy, score.Bpm, partner);
            result.Add(decision);
            if (strategy == Strategy.Dominatus && other.LastStart == attack.Start && other.Last.HasValue)
            {
                other.Heard = decision.Midi;
            }
        }
        return result.ToImmutable();
    }

    /// <summary>Write one answer to a monophonic selection of the score, before performance timing.
    /// The original pitches, including non-chord tones, take priority on simultaneous attacks.</summary>
    public static ImmutableArray<Decision> Answer(Score score, Line answer, Func<PerformedNote, bool> melody)
    {
        ArgumentNullException.ThrowIfNull(melody);
        if (score.Harmony.IsDefaultOrEmpty)
        {
            throw new ArgumentException("An answer needs a harmonic chart.", nameof(score));
        }
        var written = MusicCompiler.Compile(score);
        var lead = written.Performance.Where(melody).OrderBy(note => note.Start).ToArray();
        if (lead.Length == 0 || written.Score.Parts.Any(part => part.Name == answer.Name))
        {
            throw new ArgumentException("Select a melody and give its answer a distinct name.");
        }
        for (int i = 1; i < lead.Length; i++)
        {
            if (lead[i - 1].Start + lead[i - 1].Gate > lead[i].Start)
            {
                throw new ArgumentException($"Overlapping melody notes at {lead[i].Position}.", nameof(melody));
            }
        }

        var player = new Player(answer);
        var scale = Scale(score);
        int cursor = 0;
        var result = ImmutableArray.CreateBuilder<Decision>();
        foreach (var attack in Prepare(score, player))
        {
            while (cursor < lead.Length && lead[cursor].Start + lead[cursor].Gate <= attack.Start)
            {
                cursor++;
            }
            int? partner = cursor < lead.Length && lead[cursor].Start <= attack.Start
                ? lead[cursor].Pitch.Midi : null;
            result.Add(Choose(attack, scale, Strategy.Dominatus, score.Bpm, partner));
        }
        return result.ToImmutable();
    }

    private static HashSet<int> Scale(Score score) =>
        Enumerable.Range(1, 7).Select(i => score.Key.Resolve(new Degree(i)).Midi % 12).ToHashSet();

    private static Decision Choose(Attack attack, HashSet<int> scale, Strategy strategy, int bpm, int? partner)
    {
        var player = attack.Player;
        int[] pitches = Choices(attack, scale, strategy);
        var observation = new Observation(pitches, attack.Chord, attack.Cue.Target,
            player.Last, player.Move, partner, player.Heard);
        int index = 0;
        ImmutableArray<Candidate> candidates = [];
        if (strategy != Strategy.NearestChordTone)
        {
            Duration elapsed = player.Last.HasValue ? attack.Start - player.LastStart : attack.Cue.Gate;
            float seconds = (float)(elapsed.ToBeats() * 60 / bpm);
            Choice choice = player.Brain.Think(observation, seconds);
            index = (int)choice;
            candidates = [.. pitches.Select((midi, i) => new Candidate(midi, player.Brain.Score((Choice)i)))];
        }
        int pitch = pitches[index];
        var decision = new Decision(player.Line.Name, attack.Cue, attack.Chord.Index, partner, pitch, candidates);
        player.Move = pitch - (player.Last ?? pitch);
        player.Last = pitch;
        player.LastStart = attack.Start;
        player.Release = attack.Start + attack.Cue.Gate;
        player.Resolve = !attack.Chord.PitchClasses.Contains(pitch % 12);
        player.Heard = partner;
        return decision;
    }

    private sealed class Player(Line line)
    {
        public Line Line { get; } = line;
        public VoiceBrain Brain { get; } = new();
        public int? Last, Heard;
        public int Move;
        public Duration LastStart, Release;
        public bool Resolve;
    }

    private sealed record Attack(Player Player, Cue Cue, Duration Start,
        HarmonicSlot Chord, ImmutableArray<int> Notes, ImmutableArray<int> Resolution);

    private static IEnumerable<Attack> Prepare(Score score, Player player)
    {
        Line line = player.Line;
        if (line.Low < 0 || line.High > 127 || line.Low > line.High || line.Cues.IsDefault)
        {
            throw new ArgumentException($"Invalid line {line.Name}.");
        }
        Duration release = default;
        int slot = 0;
        Attack? previous = null;
        foreach (Cue cue in line.Cues)
        {
            if (cue.At.Bar < 1 || cue.At.Offset >= score.Meter.BarLength || cue.Gate == default
                || cue.Target < line.Low || cue.Target > line.High || !float.IsFinite(cue.Velocity)
                || cue.Velocity is <= 0 or > 1)
            {
                throw new ArgumentException($"Invalid cue for {line.Name} at {cue.At}.");
            }
            Duration start = cue.At.FromStart(score.Meter);
            if (start < release || start + cue.Gate > score.Harmony[^1].Start + score.Harmony[^1].Length)
            {
                throw new ArgumentException($"Overlapping or out-of-range cue in {line.Name} at {cue.At}.");
            }
            while (slot + 1 < score.Harmony.Length && score.Harmony[slot + 1].Start <= start)
            {
                slot++;
            }
            var chord = score.Harmony[slot];
            var notes = ImmutableArray.CreateBuilder<int>();
            for (int midi = line.Low; midi <= line.High; midi++)
            {
                int member = chord.PitchClasses.IndexOf(midi % 12);
                if (member >= 0 && (cue.CadenceMember is null || cue.CadenceMember == member))
                {
                    notes.Add(midi);
                }
            }
            if (notes.Count == 0)
            {
                throw new ArgumentException($"No chord tone in {line.Name} at {cue.At}.");
            }
            var current = new Attack(player, cue, start, chord, notes.ToImmutable(), []);
            if (previous != null)
            {
                yield return previous with { Resolution = start == release ? current.Notes : [] };
            }
            previous = current;
            release = start + cue.Gate;
        }
        if (previous != null)
        {
            yield return previous;
        }
    }

    private static int[] Choices(Attack attack, HashSet<int> scale, Strategy strategy)
    {
        var player = attack.Player;
        var pitches = attack.Notes.ToList();
        if (strategy != Strategy.NearestChordTone && player.Last is int last)
        {
            if (player.Resolve)
            {
                pitches.RemoveAll(midi => !Step(midi, last));
            }
            else if (attack.Cue.Ornament && attack.Cue.CadenceMember is null && player.Release == attack.Start)
            {
                for (int midi = Math.Max(last - 2, player.Line.Low); midi <= Math.Min(last + 2, player.Line.High); midi++)
                {
                    if (midi != last && scale.Contains(midi % 12) && !pitches.Contains(midi)
                        && attack.Resolution.Any(next => Step(next, midi)))
                    {
                        pitches.Add(midi);
                    }
                }
            }
        }
        return pitches.OrderBy(midi => Math.Abs(midi - attack.Cue.Target)).ThenBy(midi => midi).Take(8).ToArray();
    }

    private static bool Step(int a, int b) => Math.Abs(a - b) is 1 or 2;
}

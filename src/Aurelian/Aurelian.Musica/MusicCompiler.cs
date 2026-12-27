using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aurelian.Audio;

namespace Aurelian.Musica;

public sealed class MusicDiagnosticException(string code, string detail, string? part = null, int? bar = null)
    : Exception($"{code} {part} {bar} {detail}")
{
    public string Code => code;
    public string? Part => part;
    public int? Bar => bar;
}

public sealed record PerformedNote(int Id, string Part, Position Position, Duration Start,
    Duration Gate, Pitch Pitch, MusicTone Tone, float Velocity, float Pan, PhraseOrigin? Origin = null,
    HarmonyOrigin? Harmony = null, NoteExpression? Expression = null, SampleVoice? Instrument = null);

public enum NoteAction { Off, On }
public sealed record NoteEvent(Duration Time, NoteAction Action, int NoteId);

public sealed class CompiledScore
{
    public int FrameAt(Duration time, int sampleRate) =>
        checked((int)Math.Round(time.ToBeats() * 60 * sampleRate / Score.Bpm));

    internal CompiledScore(ScoreMir score, ImmutableArray<PerformedNote> notes, ImmutableArray<NoteEvent> events,
        PerformancePlan? plan, Instrumentation? instruments = null)
    {
        Score = score;
        Performance = notes;
        Events = events;
        Plan = plan;
        this.instruments = instruments;
    }

    public PerformancePlan? Plan { get; }

    private readonly Instrumentation? instruments;

    public CompiledScore Perform(PerformancePlan plan)
    {
        var take = ExpressionPass.Apply(this, plan);
        return instruments?.Apply(take) ?? take;
    }

    public CompiledScore WithInstruments(InstrumentBank bank, params InstrumentBinding[] bindings)
    {
        ArgumentNullException.ThrowIfNull(bank);
        ArgumentNullException.ThrowIfNull(bindings);
        return new Instrumentation(bank, [.. bindings]).Apply(this);
    }

    public ScoreMir Score { get; }
    public ImmutableArray<PerformedNote> Performance { get; }
    public ImmutableArray<NoteEvent> Events { get; }
    public Duration Length => Score.Meter.BarLength * Score.Bars;

    public string Inspect() => JsonSerializer.Serialize(this, JsonOptions);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public byte[] ToMidi() => MidiWriter.Write(this);

    public AudioClipResource PreparePart(string name, AudioAssetId asset, int sampleRateHz = 48_000,
        CancellationToken cancellationToken = default)
    {
        if (!Score.Parts.Any(part => part.Name == name))
        {
            throw new KeyNotFoundException($"Unknown part '{name}'.");
        }

        var renderer = new MusicScore(Score.Bpm, Length.ToBeats(), sampleRateHz);
        var notes = new List<MusicNote>();
        foreach (PerformedNote note in Performance)
        {
            if (note.Part == name)
            {
                notes.Add(new MusicNote(note.Start.ToBeats(), note.Gate.ToBeats(), note.Pitch.Midi,
                    note.Tone, note.Velocity, note.Pan)
                {
                    Touch = note.Expression?.Touch,
                    Instrument = note.Instrument
                });
            }
        }
        return renderer.Prepare(asset, notes, cancellationToken);
    }
}

public static class MusicCompiler
{
    public static CompiledScore Compile(Score source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ScoreMir score = source.Snapshot();
        if (string.IsNullOrWhiteSpace(score.Title) || score.Parts.IsEmpty || score.Bars < 1
            || !score.Meter.IsValid || score.Bpm is < 4 or > 1000
            || !Enum.IsDefined(score.Key.Tonic) || !Enum.IsDefined(score.Key.Mode))
        {
            throw new MusicDiagnosticException("MUS1000", "Invalid score header or missing parts.");
        }

        PhraseExpansion.ValidateSections(score);
        score = AccompanimentPass.Plan(score);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var performance = ImmutableArray.CreateBuilder<PerformedNote>();
        foreach (PartMir part in score.Parts)
        {
            if (string.IsNullOrWhiteSpace(part.Name) || !names.Add(part.Name) || !Enum.IsDefined(part.Tone))
            {
                throw new MusicDiagnosticException("MUS1001", "Expected a unique named part and a valid tone.", part.Name);
            }
            foreach (BarMir bar in PhraseExpansion.Expand(score, part))
            {
                LowerBar(score, part, bar, performance);
            }
        }

        return Finish(score, performance.ToImmutable());
    }

    internal static CompiledScore Finish(ScoreMir score, ImmutableArray<PerformedNote> performance,
        PerformancePlan? plan = null)
    {
        var events = new List<NoteEvent>();
        foreach (PerformedNote note in performance)
        {
            events.Add(new(note.Start, NoteAction.On, note.Id));
            events.Add(new(note.Start + note.Gate, NoteAction.Off, note.Id));
        }
        // At a repeated pitch, release the previous attack before playing the next.
        var ordered = events.OrderBy(item => item.Time).ThenBy(item => item.Action).ThenBy(item => item.NoteId);
        return new CompiledScore(score, performance, [.. ordered], plan);
    }

    private static void LowerBar(ScoreMir score, PartMir part, BarMir bar,
        ImmutableArray<PerformedNote>.Builder performance)
    {
        [DoesNotReturn]
        void Error(string code, string message) =>
            throw new MusicDiagnosticException(code, message, part.Name, bar.Number);

        Duration length = score.Meter.BarLength;
        if (bar.Number < 1 || bar.Number > score.Bars)
        {
            Error("MUS1100", $"Bar is outside 1..{score.Bars}.");
        }
        if (bar.WrittenLength is { } written && written != length)
        {
            Error("MUS1101", $"Expected {length} quarter beats in {score.Meter}, found {written}.");
        }
        foreach (WrittenNote note in bar.Notes)
        {
            if (note.Offset >= length || note.Value == default(Duration)
                || note.Gate == default || note.Gate > length * score.Bars)
            {
                Error("MUS1102", $"Invalid onset, value or gate at offset {note.Offset}.");
            }
            if (!float.IsFinite(note.Velocity) || note.Velocity is <= 0 or > 1
                || !float.IsFinite(note.Pan) || note.Pan is < -1 or > 1 || !Enum.IsDefined(note.Tone ?? part.Tone))
            {
                Error("MUS1103", $"Invalid tone, velocity or pan at offset {note.Offset}.");
            }

            Pitch pitch;
            if (note.Pitch is { Absolute: { } absolute, Relative: null })
            {
                pitch = absolute;
            }
            else if (note.Pitch is { Absolute: null, Relative: { Number: > 0 } degree })
            {
                try
                {
                    pitch = score.Key.Resolve(degree);
                }
                catch (OverflowException)
                {
                    throw new MusicDiagnosticException("MUS1104", "Degree exceeds pitch range.", part.Name, bar.Number);
                }
            }
            else
            {
                throw new MusicDiagnosticException("MUS1104", "Expected a pitch or positive degree.", part.Name, bar.Number);
            }
            if (pitch.Midi is < 0 or > 127)
            {
                Error("MUS1104", $"Pitch {pitch.Midi} is outside MIDI 0..127.");
            }

            var position = new Position(bar.Number, note.Offset);
            performance.Add(new(performance.Count, part.Name, position, position.FromStart(score.Meter),
                note.Gate, pitch, note.Tone ?? part.Tone, note.Velocity, note.Pan, note.Origin, note.Harmony));
        }
    }
}

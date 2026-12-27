using System.Collections.Immutable;
using Aurelian.Audio;

namespace Aurelian.Musica;

/// <summary>Interpret the immutable written performance, then rebuild the shared MIDI and PCM event stream.</summary>
internal static class ExpressionPass
{
    private const long Units = 96_000;

    public static CompiledScore Apply(CompiledScore source, PerformancePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Gain is not (> 0 and <= 4) || plan.VelocityKnee is not (> 0 and <= 1) || plan.Players.IsDefault)
        {
            throw new MusicDiagnosticException("MUS1400", "Invalid gain, velocity knee or player list.");
        }
        ScoreMir score = source.Score;
        var conductor = new PerformanceCurve(score, plan.Ensemble);
        var players = new Dictionary<string, PartPerformance>(StringComparer.Ordinal);
        foreach (PartPerformance player in plan.Players)
        {
            if (!score.Parts.Any(part => part.Name == player.Part) || !players.TryAdd(player.Part, player))
            {
                throw new MusicDiagnosticException("MUS1400", "Unknown or duplicate player.", player.Part);
            }
            Validate(player);
        }

        var result = source.Performance.Select(Written).ToArray();
        foreach (var part in score.Parts)
        {
            players.TryGetValue(part.Name, out var player);
            var line = new PerformanceCurve(score, player?.Curve ?? [], part.Name);
            if (player == null && plan.Ensemble.IsEmpty && plan.Gain == 1 && plan.VelocityKnee == 1)
            {
                continue;
            }
            var attacks = result.Where(note => note.Part == part.Name)
                .GroupBy(note => note.Start).OrderBy(group => group.Key)
                .Select(group => group.OrderBy(note => note.Pitch.Midi).ToArray()).ToArray();
            Play(attacks, result, score, conductor, line, player?.Feel ?? new Feel(), plan);
        }
        return MusicCompiler.Finish(score, [.. result], plan);

        PerformedNote Written(PerformedNote note)
        {
            if (note.Expression is not { } expression)
            {
                return note;
            }
            return note with
            {
                Start = note.Position.FromStart(score.Meter),
                Gate = expression.WrittenGate,
                Velocity = expression.WrittenVelocity,
                Expression = null
            };
        }
    }

    private static void Validate(PartPerformance player)
    {
        Feel feel = player.Feel;
        if (feel.DelayMs is not (>= -250 and <= 250) || feel.TimingMs is not (>= 0 and <= 100)
            || feel.Dynamics is not (>= 0 and < 1) || feel.Accent is not (>= 0 and <= .5f)
            || feel.Swing is not (>= .25f and <= .75f) || feel.StrumMs is not (>= -250 and <= 250)
            || feel.Gate is not (>= .05f and <= 3)
            || feel.Guitar is { } guitar && (guitar.Warmth is not (>= 0 and <= 1)
                || guitar.Legato is not (>= 0 and <= 1) || guitar.Shift is not (>= 0 and <= 1)
                || guitar.VibratoCents is not (>= 0 and <= 30)))
        {
            throw new MusicDiagnosticException("MUS1400", "Invalid player timing, dynamics or touch.", player.Part);
        }
    }

    private static void Play(PerformedNote[][] attacks, PerformedNote[] result, ScoreMir score,
        PerformanceCurve conductor, PerformanceCurve line, Feel feel, PerformancePlan plan)
    {
        if (attacks.Length == 0)
        {
            return;
        }
        double length = (score.Meter.BarLength * score.Bars).ToBeats();
        double ms = score.Bpm / 60_000d;
        var noise = new Variation(plan.Seed, attacks[0][0].Part);
        double[] pulse = attacks.Select(chord => Warp(chord[0].Start.ToBeats())).ToArray();
        for (int i = 0; i < pulse.Length; i++)
        {
            if (pulse[i] >= length || i > 0 && pulse[i] <= pulse[i - 1])
            {
                var note = attacks[i][0];
                throw new MusicDiagnosticException("MUS1402", "Gesture moves an attack past its neighbor or the end.",
                    note.Part, note.Position.Bar);
            }
        }

        for (int i = 0; i < attacks.Length; i++)
        {
            var chord = attacks[i];
            var first = chord[0];
            double beat = first.Start.ToBeats();
            var shape = conductor.At(beat);
            var personal = line.At(beat);
            // Keep the hand together. Limit movement in dense passages so rolls never overtake the next chord.
            double earliest = i == 0 ? 0 : pulse[i] - .45 * (pulse[i] - pulse[i - 1]);
            double next = i + 1 < attacks.Length ? pulse[i + 1] : length;
            double latest = pulse[i] + .45 * (next - pulse[i]);
            double delay = (feel.DelayMs + feel.TimingMs * noise.Next()) * ms;
            double spread = chord.Length > 1 ? Math.Min(Math.Abs(feel.StrumMs) * ms, latest - earliest) : 0;
            double onset = Math.Clamp(pulse[i] + delay, earliest, Math.Max(earliest, latest - spread));
            float accent = Accent(first.Position.Offset, feel.Accent);
            for (int j = 0; j < chord.Length; j++)
            {
                var note = chord[j];
                int order = feel.StrumMs >= 0 ? j : chord.Length - 1 - j;
                double start = onset + spread * order / Math.Max(1, chord.Length - 1);
                double end = beat + note.Gate.ToBeats();
                double gate = (Warp(end) - pulse[i]) * shape.Gate * personal.Gate * feel.Gate;
                // Preserve intentionally written loop tails, but do not create new ones.
                gate = Math.Min(gate, end <= length ? length - start : length);
                float gain = plan.Gain * shape.Gain * personal.Gain * accent * (1 + feel.Dynamics * noise.Next());
                float velocity = Velocity(note.Velocity * gain, plan.VelocityKnee);
                var touch = Articulate(feel.Guitar, note, i > 0 ? attacks[i - 1] : null, chord.Length, velocity);
                if (gate < 1d / Units || start > length - 1d / Units)
                {
                    throw new MusicDiagnosticException("MUS1402", "Gesture collapses a note.", note.Part, note.Position.Bar);
                }
                result[note.Id] = note with
                {
                    Start = Time(start, note.Start),
                    Gate = Time(gate, note.Gate),
                    Velocity = velocity,
                    Expression = new NoteExpression(note.Gate, note.Velocity, touch)
                };
            }
        }

        double Warp(double beat)
        {
            if (beat >= length)
            {
                return beat;
            }
            double fraction = beat - Math.Floor(beat);
            double swing = (feel.Swing - .5) * 2 * Math.Min(fraction, 1 - fraction);
            double delay = conductor.At(beat).DelayMs + line.At(beat).DelayMs;
            return Math.Max(0, beat + swing + ms * delay);
        }
    }

    private static float Velocity(float value, float knee)
    {
        if (value <= knee || knee == 1)
        {
            return Math.Clamp(value, float.Epsilon, 1);
        }
        // Unit slope at the knee. Preserve differences between otherwise clipped accents.
        float headroom = 1 - knee;
        return 1 - headroom * MathF.Exp(-(value - knee) / headroom);
    }

    private static Duration Time(double beats, Duration written)
    {
        return Math.Abs(beats - written.ToBeats()) < 1e-12
            ? written
            : new Duration(checked((long)Math.Round(beats * Units)), Units);
    }

    private static float Accent(Duration offset, float amount)
    {
        if (offset == default)
        {
            return 1 + amount;
        }
        return offset.Denominator == 1 ? 1 + amount * .35f : 1 - amount * .6f;
    }

    private static SteelStringTouch? Articulate(GuitarStyle? style, PerformedNote note,
        PerformedNote[]? previous, int voices, float velocity)
    {
        if (style == null || note.Tone != MusicTone.SteelString)
        {
            return null;
        }
        float slur = 0;
        float shift = 0;
        if (previous is [var prior] && voices == 1 && prior.Tone == MusicTone.SteelString)
        {
            int interval = Math.Abs(note.Pitch.Midi - prior.Pitch.Midi);
            double gap = (note.Start - prior.Start).ToBeats();
            if (interval is 1 or 2 && gap <= 1 && prior.Gate.ToBeats() >= gap && note.Position.Offset != default)
            {
                slur = style.Legato;
            }
            if (interval >= 5 && gap >= 1 && prior.Gate.ToBeats() <= gap + .1)
            {
                shift = style.Shift;
            }
        }
        float warmth = Math.Clamp(style.Warmth + (.65f - velocity) * .55f, 0, 1);
        float vibrato = note.Pitch.Midi >= 55 && note.Gate >= 1 ? style.VibratoCents : 0;
        return new SteelStringTouch(warmth, vibrato, slur, shift);
    }

    // Local, repeatable variation. Adding or reordering other players cannot perturb this stream.
    private struct Variation
    {
        private uint state;

        public Variation(int seed, string name)
        {
            state = unchecked((uint)seed);
            foreach (char c in name)
            {
                state = unchecked((state ^ c) * 16777619u);
            }
        }

        public float Next()
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (state >> 8) / 8388608f - 1;
        }
    }
}

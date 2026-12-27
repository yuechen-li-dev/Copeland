using System.Collections.Immutable;
using Aurelian.Audio;

namespace Aurelian.Musica;

/// <summary>Control point on the written timeline. Delay is relative to the nominal beat, in milliseconds.</summary>
public readonly record struct Gesture(int Bar, float Gain = 1, float DelayMs = 0, float Gate = 1,
    Duration Offset = default);

/// <summary>Swing places the offbeat within a quarter. Negative strum rolls from high to low.</summary>
public sealed record Feel(float DelayMs = 0, float TimingMs = 0, float Dynamics = 0, float Accent = 0,
    float Swing = .5f, float StrumMs = 0, float Gate = 1, GuitarStyle? Guitar = null);

/// <summary>Legato and shift are maximum amounts. The player applies them according to the line.</summary>
public sealed record GuitarStyle(float Warmth = .5f, float VibratoCents = 8, float Legato = .7f, float Shift = .4f);

public sealed record PartPerformance(string Part, Feel Feel, ImmutableArray<Gesture> Curve);

public sealed record PerformancePlan(int Seed = 0, float Gain = 1, float VelocityKnee = 1)
{
    public ImmutableArray<Gesture> Ensemble { get; init; } = [];
    public ImmutableArray<PartPerformance> Players { get; init; } = [];

    public PerformancePlan Conduct(params Gesture[] points) => this with { Ensemble = [.. points] };

    public PerformancePlan ForPart(string name, Feel feel, params Gesture[] points) =>
        this with { Players = Players.Add(new PartPerformance(name, feel, [.. points])) };
}

public sealed record NoteExpression(Duration WrittenGate, float WrittenVelocity, SteelStringTouch? Touch);

internal sealed class PerformanceCurve
{
    private readonly (double Beat, Gesture Point)[] points;

    public PerformanceCurve(ScoreMir score, ImmutableArray<Gesture> curve, string? part = null)
    {
        if (curve.IsDefault)
        {
            throw new MusicDiagnosticException("MUS1401", "Missing gesture array.", part);
        }
        points = new (double, Gesture)[curve.Length];
        double previous = -1;
        for (int i = 0; i < curve.Length; i++)
        {
            Gesture point = curve[i];
            if (point.Bar < 1 || point.Bar > score.Bars || point.Offset >= score.Meter.BarLength
                || point.Gain is not (> 0 and <= 4) || point.DelayMs is not (>= -1000 and <= 1000)
                || point.Gate is not (>= .05f and <= 3))
            {
                throw new MusicDiagnosticException("MUS1401", "Invalid gesture position, gain, delay or gate.", part, point.Bar);
            }
            double beat = new Position(point.Bar, point.Offset).FromStart(score.Meter).ToBeats();
            if (beat <= previous)
            {
                throw new MusicDiagnosticException("MUS1401", "Gestures must be strictly ordered.", part, point.Bar);
            }
            points[i] = (beat, point);
            previous = beat;
        }
    }

    public Gesture At(double beat)
    {
        if (points.Length == 0)
        {
            return new Gesture(1);
        }
        if (beat <= points[0].Beat)
        {
            return points[0].Point;
        }
        for (int i = 1; i < points.Length; i++)
        {
            if (beat <= points[i].Beat)
            {
                var (start, a) = points[i - 1];
                var (end, b) = points[i];
                double t = (beat - start) / (end - start);
                float blend = (float)(t * t * (3 - 2 * t));
                return new Gesture(a.Bar,
                    a.Gain + blend * (b.Gain - a.Gain),
                    a.DelayMs + blend * (b.DelayMs - a.DelayMs),
                    a.Gate + blend * (b.Gate - a.Gate));
            }
        }
        return points[^1].Point;
    }
}

using System.Numerics;

namespace Aurelian.NativeComposition;

public readonly record struct RoadSample3D(Vector3 Center, Vector3 Forward, float Station, float Distance);

/// <summary>Closed Y-up Catmull-Rom road. Stations are horizontal metres along the sampled centerline.</summary>
public sealed class RoadLoop3D(IReadOnlyList<Vector3> knots, float width, int subdivisions = 24)
    : RoadPath3D(knots, width, subdivisions, closed: true);

/// <summary>Y-up Catmull-Rom road with clamped ends by default. Stations measure horizontal distance.</summary>
public class RoadPath3D
{
    private readonly Vector3[] points;
    private readonly float[] stations;
    private readonly SegmentRange segments;
    public float Width { get; }
    public float Length => stations[^1];

    public bool Closed { get; }

    public RoadPath3D(IReadOnlyList<Vector3> knots, float width, int subdivisions = 24, bool closed = false)
    {
        if (knots.Count < 4 || !float.IsFinite(width) || width <= 0 || subdivisions < 2)
            throw new ArgumentException("A road requires four knots, positive width and at least two samples per span.");
        Closed = closed;
        Width = width;
        int spans = closed ? knots.Count : knots.Count - 1;
        points = new Vector3[checked(spans * subdivisions + 1)];
        stations = new float[points.Length];
        for (int i = 0; i < spans; i++)
        {
            var b = knots[i];
            var c = knots[(i + 1) % knots.Count];
            var a = !closed && i == 0 ? 2 * b - c : knots[(i + knots.Count - 1) % knots.Count];
            var d = !closed && i == spans - 1 ? 2 * c - b : knots[(i + 2) % knots.Count];
            for (int j = 0; j < subdivisions; j++)
            {
                float t = (float)j / subdivisions;
                points[i * subdivisions + j] = b + .5f * t * (c - a
                    + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));
            }
        }
        points[^1] = closed ? points[0] : knots[^1];
        for (int i = 1; i < points.Length; i++)
        {
            float span = Vector2.Distance(Xz(points[i]), Xz(points[i - 1]));
            if (!float.IsFinite(points[i].Y) || !float.IsFinite(span) || span < .0001f)
                throw new ArgumentException("Road knots must produce distinct finite XZ samples.");
            stations[i] = stations[i - 1] + span;
        }
        segments = new SegmentRange(points, 0, points.Length - 1);
    }

    private static Vector2 Xz(Vector3 v) => new(v.X, v.Z);

    private RoadSample3D Sample(int index, float t, float distance)
    {
        var a = points[index];
        var b = points[index + 1];
        return new(Vector3.Lerp(a, b, t), Vector3.Normalize(b - a),
            float.Lerp(stations[index], stations[index + 1], t), distance);
    }

    public RoadSample3D At(float station)
    {
        if (!float.IsFinite(station)) throw new ArgumentOutOfRangeException(nameof(station));
        if (Closed)
        {
            station %= Length;
            if (station < 0) station += Length;
        }
        else
        {
            if (station <= 0) return Sample(0, 0, 0);
            if (station >= Length) return Sample(points.Length - 2, 1, 0);
        }
        int index = Array.BinarySearch(stations, station);
        if (index < 0) index = ~index - 1;
        if (index == points.Length - 1) return Sample(0, 0, 0);
        return Sample(index, (station - stations[index]) / (stations[index + 1] - stations[index]), 0);
    }

    // Consecutive spans of the sampled spline are spatially coherent. Keep the
    // hierarchy immutable so tire queries and terrain generation can share it.
    private sealed class SegmentRange
    {
        public readonly int Start;
        public readonly int End;
        public readonly SegmentRange? Left;
        public readonly SegmentRange? Right;
        private readonly Vector2 min;
        private readonly Vector2 max;

        public SegmentRange(Vector3[] points, int start, int end)
        {
            Start = start;
            End = end;
            if (end - start > 12)
            {
                int middle = start + (end - start) / 2;
                Left = new SegmentRange(points, start, middle);
                Right = new SegmentRange(points, middle, end);
                min = Vector2.Min(Left.min, Right.min);
                max = Vector2.Max(Left.max, Right.max);
                return;
            }

            min = max = Xz(points[start]);
            for (int i = start; i < end; i++)
            {
                var a = Xz(points[i]);
                // Bound the same rounded endpoint used by the projection at t=1.
                var b = a + (Xz(points[i + 1]) - a);
                min = Vector2.Min(min, Vector2.Min(a, b));
                max = Vector2.Max(max, Vector2.Max(a, b));
            }
        }

        public float DistanceSquared(Vector2 query)
        {
            return Vector2.DistanceSquared(query, Vector2.Clamp(query, min, max));
        }
    }

    public RoadSample3D Nearest(float x, float z)
    {
        Vector2 query = new(x, z);
        float bestSquared = float.PositiveInfinity;
        float fraction = 0;
        int nearest = 0;
        Search(segments);
        return Sample(nearest, fraction, MathF.Sqrt(bestSquared));

        void Search(SegmentRange range)
        {
            if (range.Left is { } left && range.Right is { } right)
            {
                float a = left.DistanceSquared(query);
                float b = right.DistanceSquared(query);
                if (a <= b)
                {
                    if (a <= bestSquared) Search(left);
                    if (b <= bestSquared) Search(right);
                }
                else
                {
                    if (b <= bestSquared) Search(right);
                    if (a <= bestSquared) Search(left);
                }
                return;
            }

            for (int i = range.Start; i < range.End; i++)
            {
                var a = Xz(points[i]);
                var span = Xz(points[i + 1]) - a;
                float t = Math.Clamp(Vector2.Dot(query - a, span) / span.LengthSquared(), 0, 1);
                float squared = Vector2.DistanceSquared(query, a + t * span);
                // Shared endpoints and crossings must keep the original first match.
                if (squared > bestSquared || (squared == bestSquared && i >= nearest)) continue;
                bestSquared = squared;
                nearest = i;
                fraction = t;
            }
        }
    }

    /// <summary>Grade the existing field, feather layer zero into the shoulder and suppress ground cover.</summary>
    public TerrainSample3D Grade(TerrainSample3D original, RoadSample3D road, float shoulder = 1, float earthwork = 4)
    {
        if (!(shoulder > 0 && earthwork >= shoulder)) throw new ArgumentOutOfRangeException(nameof(shoulder));
        float edge = road.Distance - Width * .5f;
        if (edge >= earthwork) return original;
        static float Smooth(float t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }
        float crowned = road.Center.Y - .018f * Math.Min(road.Distance, Width * .5f);
        float transition = Smooth(edge / shoulder);
        return new(float.Lerp(crowned, original.Height, Smooth(edge / earthwork)),
            original.Blend * transition, original.Density * transition);
    }
}

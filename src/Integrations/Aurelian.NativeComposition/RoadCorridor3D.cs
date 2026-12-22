using System.Numerics;
using Aurelian.Graphics.Vulkan.Native3D;

namespace Aurelian.NativeComposition;

/// <summary>Sweep one-metre rows along a road. Adjacent sections share positions, UVs and normals.
/// Positive offsets are to the driver's right. Keep the verge inside the local bend radius.</summary>
public sealed class RoadCorridor3D
{
    private readonly RoadPath3D road;
    private readonly float[] offsets;
    private readonly Func<float, float, float> rise;

    public RoadCorridor3D(RoadPath3D road, IEnumerable<float> offsets, Func<float, float, float> rise)
    {
        this.road = road;
        this.offsets = offsets.ToArray();
        this.rise = rise;
        if (this.offsets.Length < 2 || !float.IsFinite(this.offsets[0]))
            throw new ArgumentException("Provide at least two lateral offsets.");
        for (int i = 1; i < this.offsets.Length; i++)
        {
            if (!float.IsFinite(this.offsets[i]) || this.offsets[i] <= this.offsets[i - 1])
                throw new ArgumentException("Lateral offsets must increase from left to right.");
        }
    }

    // Continue the end tangents through the staging area and braking runout.
    private Vector3 Center(float station)
    {
        var sample = road.At(station);
        if (road.Closed) return sample.Center;
        var horizontal = new Vector2(sample.Forward.X, sample.Forward.Z);
        return sample.Center + sample.Forward * ((station - sample.Station) / horizontal.Length());
    }

    private Vector3[] Row(int station)
    {
        var center = Center(station);
        var right = Vector3.Normalize(Vector3.Cross(Center(station + 1) - Center(station - 1), Vector3.UnitY));
        var row = new Vector3[offsets.Length];
        for (int i = 0; i < row.Length; i++)
        {
            row[i] = center + right * offsets[i] + Vector3.UnitY * rise(station, offsets[i]);
        }
        return row;
    }

    public NativeMesh3D Mesh(string identity, int start, int metres, float tileSize,
        Func<float, float, Vector4> color)
    {
        if (metres <= 0 || !float.IsFinite(tileSize) || tileSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(metres));
        int columns = offsets.Length;
        var vertices = new NativeModel3DVertex[checked((metres + 1) * columns)];
        var indices = new List<uint>(metres * (columns - 1) * 6);
        var previous = Row(start - 1);
        var row = Row(start);
        for (int j = 0; j <= metres; j++)
        {
            int station = start + j;
            var next = Row(station + 1);
            for (int i = 0; i < columns; i++)
            {
                int index = j * columns + i;
                var across = row[Math.Min(i + 1, columns - 1)] - row[Math.Max(i - 1, 0)];
                var normal = Vector3.Normalize(Vector3.Cross(across, next[i] - previous[i]));
                if (normal.Y <= 0)
                    throw new InvalidDataException($"Road folds at {station} m, offset {offsets[i]}. Reduce width or ease the bend.");
                var uv = new Vector2(offsets[i], -station) / tileSize;
                vertices[index] = new(row[i], normal, color(station, offsets[i]), uv, new(Vector3.Normalize(across), -1));
                if (j == metres || i == columns - 1) continue;
                uint a = (uint)index;
                uint b = a + (uint)columns;
                indices.AddRange([a, a + 1, b, b, a + 1, b + 1]);
            }
            previous = row;
            row = next;
        }
        return new(identity, vertices, indices);
    }

    /// <summary>Anchor a placement on the same triangle as rendering and collision.</summary>
    public Vector3 Point(NativeMesh3D section, float localStation, float offset)
    {
        int columns = offsets.Length;
        int metres = section.Vertices.Length / columns - 1;
        if (!(localStation >= 0 && localStation <= metres)) throw new ArgumentOutOfRangeException(nameof(localStation));
        if (!(offset >= offsets[0] && offset <= offsets[^1])) throw new ArgumentOutOfRangeException(nameof(offset));
        int row = Math.Min((int)localStation, metres - 1);
        int col = Array.BinarySearch(offsets, offset);
        if (col < 0) col = ~col - 1;
        col = Math.Min(col, columns - 2);
        float u = (offset - offsets[col]) / (offsets[col + 1] - offsets[col]);
        float v = localStation - row;
        int index = row * columns + col;
        var vertices = section.Vertices;
        var right = vertices[index + 1].Position;
        var ahead = vertices[index + columns].Position;
        if (u + v <= 1)
            return vertices[index].Position * (1 - u - v) + right * u + ahead * v;
        return vertices[index + columns + 1].Position * (u + v - 1) + right * (1 - v) + ahead * (1 - u);
    }
}

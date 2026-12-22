using System.Numerics;
using Aurelian.Graphics.Vulkan.Native3D;

namespace Aurelian.NativeComposition;

/// <summary>Height in metres, secondary ground layer and planting allowance at a grid point.</summary>
public readonly record struct TerrainSample3D(float Height, float Blend = 0, float Density = 1);

/// <summary>Radial stamp. Grade toward a target height, then add relief. Unspecified masks stay intact.</summary>
public sealed record TerrainBrush3D(float X, float Z, float Radius, float Raise = 0,
    float? Grade = null, float? Blend = null, float? Density = null, float Strength = 1, float Hardness = .25f);

/// <summary>Y-up terrain authoring grid. Queries use the exact diagonal and interpolation of the rendered triangles.</summary>
public sealed class TerrainField3D
{
    private readonly TerrainSample3D[] samples;
    public Vector2 Origin { get; }
    public int Columns { get; }
    public int Rows { get; }
    public float Spacing { get; }

    public TerrainField3D(Vector2 origin, int columns, int rows, float spacing,
        Func<float, float, TerrainSample3D> generate)
    {
        if (columns < 1 || rows < 1 || !float.IsFinite(spacing) || spacing <= 0
            || !float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
        {
            throw new ArgumentException("Terrain requires a finite origin, positive spacing and at least one cell.");
        }
        Origin = origin;
        Columns = columns;
        Rows = rows;
        Spacing = spacing;
        samples = new TerrainSample3D[checked((columns + 1) * (rows + 1))];
        for (int row = 0; row <= rows; row++)
        {
            for (int col = 0; col <= columns; col++)
            {
                var point = Point(col, row);
                var value = generate(point.X, point.Y);
                if (!float.IsFinite(value.Height) || !Unit(value.Blend) || !Unit(value.Density))
                {
                    throw new ArgumentException($"Invalid height or mask at ({col}, {row}).");
                }
                samples[Index(col, row)] = value;
            }
        }
    }

    private static bool Unit(float value) => value is >= 0 and <= 1;
    private int Index(int col, int row) => row * (Columns + 1) + col;
    private Vector2 Point(int col, int row) => Origin + new Vector2(col, row) * Spacing;

    public void Stamp(TerrainBrush3D brush)
    {
        if (!float.IsFinite(brush.X) || !float.IsFinite(brush.Z)
            || !float.IsFinite(brush.Radius) || brush.Radius <= 0
            || !float.IsFinite(brush.Raise) || !float.IsFinite(brush.Grade ?? 0)
            || !Unit(brush.Strength) || !Unit(brush.Hardness) || !Unit(brush.Blend ?? 0) || !Unit(brush.Density ?? 0))
        {
            throw new ArgumentOutOfRangeException(nameof(brush), "Use a positive radius, finite heights and masks in [0,1].");
        }
        var center = new Vector2(brush.X, brush.Z);
        var grid = (center - Origin) / Spacing;
        float radius = brush.Radius / Spacing;
        int firstRow = (int)Math.Clamp(MathF.Floor(grid.Y - radius), 0, Rows);
        int firstCol = (int)Math.Clamp(MathF.Floor(grid.X - radius), 0, Columns);
        for (int row = firstRow; row <= Math.Min(Rows, grid.Y + radius); row++)
        {
            for (int col = firstCol; col <= Math.Min(Columns, grid.X + radius); col++)
            {
                float distance = Vector2.Distance(Point(col, row), center) / brush.Radius;
                if (distance >= 1) continue;
                float t = distance <= brush.Hardness ? 1 : (1 - distance) / (1 - brush.Hardness);
                float weight = brush.Strength * t * t * (3 - 2 * t);
                int index = Index(col, row);
                var old = samples[index];
                samples[index] = new(
                    float.Lerp(old.Height, (brush.Grade ?? old.Height) + brush.Raise, weight),
                    float.Lerp(old.Blend, brush.Blend ?? old.Blend, weight),
                    float.Lerp(old.Density, brush.Density ?? old.Density, weight));
            }
        }
    }

    public float Height(float x, float z) => Sample(x, z).Height;

    /// <summary>Clamp off-grid queries to the nearest point on the boundary.</summary>
    public TerrainSample3D Sample(float x, float z)
    {
        float u = Math.Clamp((x - Origin.X) / Spacing, 0, Columns);
        float v = Math.Clamp((z - Origin.Y) / Spacing, 0, Rows);
        int col = Math.Min((int)u, Columns - 1);
        int row = Math.Min((int)v, Rows - 1);
        u -= col;
        v -= row;
        var right = samples[Index(col + 1, row)];
        var down = samples[Index(col, row + 1)];
        var corner = samples[Index(col, row)];
        if (u + v > 1)
        {
            corner = samples[Index(col + 1, row + 1)];
            (u, v) = (1 - v, 1 - u);
        }
        float Interpolate(float a, float b, float c) => a + u * (b - a) + v * (c - a);
        return new(Interpolate(corner.Height, right.Height, down.Height),
            Interpolate(corner.Blend, right.Blend, down.Blend),
            Interpolate(corner.Density, right.Density, down.Density));
    }

    private Vector3 Position(int col, int row)
    {
        var point = Point(col, row);
        return new(point.X, samples[Index(col, row)].Height, point.Y);
    }

    /// <summary>Bake world-space positions, shared edge normals, tiling UVs and layer weight in vertex alpha.</summary>
    public NativeMesh3D Mesh(string name, float tileSize, Func<TerrainSample3D, Vector3, Vector3>? tint = null,
        Func<Vector2, float>? modulation = null)
    {
        if (!float.IsFinite(tileSize) || tileSize <= 0) throw new ArgumentOutOfRangeException(nameof(tileSize));
        var vertices = new NativeModel3DVertex[samples.Length];
        var indices = new List<uint>(Columns * Rows * 6);
        for (int row = 0; row <= Rows; row++)
        {
            for (int col = 0; col <= Columns; col++)
            {
                int index = Index(col, row);
                Vector3 dx = Position(Math.Min(col + 1, Columns), row) - Position(Math.Max(col - 1, 0), row);
                Vector3 dz = Position(col, Math.Min(row + 1, Rows)) - Position(col, Math.Max(row - 1, 0));
                var normal = Vector3.Normalize(Vector3.Cross(dz, dx));
                var sample = samples[index];
                var color = tint?.Invoke(sample, normal) ?? Vector3.One;
                if (modulation is not null) color *= modulation(Point(col, row));
                vertices[index] = new(Position(col, row), normal, new(color, sample.Blend),
                    Point(col, row) / tileSize, new(Vector3.Normalize(dx), -1));
                if (col == Columns || row == Rows) continue;
                uint a = (uint)index;
                uint b = a + (uint)Columns + 1;
                indices.AddRange([a, b, a + 1, b, b + 1, a + 1]);
            }
        }
        return new(name, vertices, indices);
    }
}

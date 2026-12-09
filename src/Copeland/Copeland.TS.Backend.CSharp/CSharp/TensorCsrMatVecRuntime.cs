namespace Copeland.TS.Backend.CSharp;

internal static class TensorCsrMatVecRuntime
{
    internal static void Emit(CSharpTextWriter writer)
    {
        const string source = """
internal static double[] __cope_native_TensorCsrMatVec(int[] rowOffsets, int[] columnIndices, double[] values, double[] vectors, int columns, int vectorCount)
    => __CopeCsrMatVec.Multiply(rowOffsets, columnIndices, values, vectors, columns, vectorCount);

private static class __CopeCsrMatVec
{
    private readonly record struct Bounds(int Rows, int Length, int Tile, int[] RowOffsets, int[] ColumnIndices);

    internal static double[] Multiply(int[] rowOffsets, int[] columnIndices, double[] values, double[] vectors, int columns, int vectorCount)
    {
        var verdict = ProveBounds(rowOffsets, columnIndices, values.Length, vectors.Length, columns, vectorCount);
        if (!verdict.TryGetEvidence(out var bounds))
        {
            if (!verdict.TryGetRefutation(out var error))
            {
                throw new global::System.InvalidOperationException("Missing Tensor.CsrMatVec bounds verdict.");
            }
            throw new global::System.ArgumentException(error);
        }

        var result = new double[bounds.Length];
        if (bounds.Length == 0 || bounds.ColumnIndices.Length == 0)
        {
            return result;
        }

        int firstScalar = vectorCount - vectorCount % bounds.Tile;
        if (bounds.Tile == 8)
        {
            Multiply512(bounds, values, vectors, columns, firstScalar, result);
        }
        else if (bounds.Tile == 4)
        {
            Multiply256(bounds, values, vectors, columns, firstScalar, result);
        }
        else
        {
            firstScalar = 0;
        }

        int output = firstScalar * bounds.Rows;
        for (int vector = firstScalar; vector < vectorCount; vector++)
        {
            int vectorBase = vector * columns;
            for (int row = 0; row < bounds.Rows; row++)
            {
                int end = bounds.RowOffsets[row + 1];
                double sum = 0;
                for (int entry = bounds.RowOffsets[row]; entry < end; entry++)
                {
                    sum += values[entry] * vectors[vectorBase + bounds.ColumnIndices[entry]];
                }
                result[output++] = sum;
            }
        }
        return result;
    }

    private static Verdict<Bounds, string> ProveBounds(int[] rowOffsets, int[] columnIndices, int valueLength, int inputLength, int columns, int vectorCount)
    {
        int rows = rowOffsets.Length - 1;
        int entries = columnIndices.Length;
        long length = (long)rows * vectorCount;
        long vectorLength = (long)columns * vectorCount;
        if (rows < 0 || columns < 0 || vectorCount < 0 || length > int.MaxValue || vectorLength > int.MaxValue
            || valueLength != entries || inputLength != vectorLength)
        {
            return Verdict<Bounds, string>.Disproven("Tensor.CsrMatVec received invalid dimensions or storage lengths.");
        }

        int tile = length == 0 || entries == 0 ? 1 : ChooseTile(rows, columns, entries, vectorCount);
        if (tile > 1)
        {
            // Unchecked SIMD loads need stable metadata even when a host retains these arrays.
            // Validate the private snapshots before consuming them.
            rowOffsets = (int[])rowOffsets.Clone();
            columnIndices = (int[])columnIndices.Clone();
        }
        if (rowOffsets[0] != 0 || rowOffsets[rows] != entries)
        {
            return Verdict<Bounds, string>.Disproven("Tensor.CsrMatVec row offsets must span the stored entries.");
        }
        int previous = 0;
        for (int row = 1; row < rows; row++)
        {
            int end = rowOffsets[row];
            if (end < previous || end > entries)
            {
                return Verdict<Bounds, string>.Disproven("Tensor.CsrMatVec row offsets must be nondecreasing.");
            }
            previous = end;
        }
        for (int entry = 0; entry < entries; entry++)
        {
            if ((uint)columnIndices[entry] >= (uint)columns)
            {
                return Verdict<Bounds, string>.Disproven("Tensor.CsrMatVec column index is out of range.");
            }
        }

        return Verdict<Bounds, string>.Proven(new Bounds(rows, (int)length, tile, rowOffsets, columnIndices));
    }

    private static int ChooseTile(int rows, int columns, int entries, int vectors)
    {
        // Argmax of savings over scalar. Charge for packing the input, scattering output,
        // and snapshotting sparse metadata. Scalar handles every leftover RHS.
        int tile = 1;
        double best = 0;
        if (vectors >= 4 && global::System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated)
        {
            double score = Savings(rows, columns, entries, vectors, 4);
            if (score > best)
            {
                tile = 4;
                best = score;
            }
        }
        if (vectors >= 8 && global::System.Runtime.Intrinsics.Vector512.IsHardwareAccelerated)
        {
            double score = Savings(rows, columns, entries, vectors, 8);
            if (score > best)
            {
                tile = 8;
            }
        }
        return tile;
    }

    private static double Savings(int rows, int columns, int entries, int vectors, int width)
    {
        double sharedWork = (width * 3.0 - 5) * entries;
        double packingAndScatter = width * (double)columns + rows;
        double setup = (double)rows + entries + 32;
        return (vectors / width) * (sharedWork - packingAndScatter) - setup;
    }

    private static double[] Pack(double[] vectors, int columns, int fullVectors, int width)
    {
        var packed = new double[fullVectors * columns];
        for (int first = 0; first < fullVectors; first += width)
        {
            int start = first * columns;
            for (int column = 0; column < columns; column++)
            {
                for (int lane = 0; lane < width; lane++)
                {
                    packed[start + column * width + lane] = vectors[start + lane * columns + column];
                }
            }
        }
        return packed;
    }
""";
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }

        EmitVectorKernel(writer, 256, 4);
        EmitVectorKernel(writer, 512, 8);
        EmitVerdict(writer);
        writer.WriteLine("}");
    }

    private static void EmitVectorKernel(CSharpTextWriter writer, int bits, int width)
    {
        string vector = $"global::System.Runtime.Intrinsics.Vector{bits}";
        string source = $$"""
    private static void Multiply{{bits}}(Bounds bounds, double[] values, double[] vectors, int columns, int fullVectors, double[] output)
    {
        const int width = {{width}};
        var packed = Pack(vectors, columns, fullVectors, width);
        ref double input = ref global::System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference(packed);
        for (int first = 0; first < fullVectors; first += width)
        {
            int inputBase = first * columns;
            int outputBase = first * bounds.Rows;
            for (int row = 0; row < bounds.Rows; row++)
            {
                var sum = {{vector}}<double>.Zero;
                int end = bounds.RowOffsets[row + 1];
                for (int entry = bounds.RowOffsets[row]; entry < end; entry++)
                {
                    // ProveBounds certified the private column indices and total vector length.
                    // A full tile is contiguous and fits after the offset for any valid column.
                    int offset = inputBase + bounds.ColumnIndices[entry] * width;
                    var rhs = {{vector}}.LoadUnsafe(ref input, (nuint)offset);
                    var product = {{vector}}.Multiply({{vector}}.Create(values[entry]), rhs);
                    sum = {{vector}}.Add(sum, product);
                }
""";
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
        for (int lane = 0; lane < width; lane++)
        {
            writer.WriteLine($"                output[outputBase + {lane} * bounds.Rows + row] = {vector}.GetElement(sum, {lane});");
        }
        writer.WriteLine("            }");
        writer.WriteLine("        }");
        writer.WriteLine("    }");
    }

    private static void EmitVerdict(CSharpTextWriter writer)
    {
        using Stream source = typeof(TensorCsrMatVecRuntime).Assembly.GetManifestResourceStream("Copeland.Mir.Verdict.cs")
            ?? throw new InvalidOperationException("Missing the shared Verdict source.");
        using var reader = new StreamReader(source);
        if (reader.ReadLine() != "namespace Copeland.TS.Mir;")
        {
            throw new InvalidOperationException("The shared Verdict source must begin with its file-scoped namespace.");
        }
        while (reader.ReadLine() is { } line)
        {
            writer.WriteLine(line.Length == 0 ? line : "    " + line);
        }
    }
}

namespace Copeland.TS.Backend.CSharp;

internal static class CsrBatchRuntime
{
    internal static void Emit(CSharpTextWriter writer)
    {
        const string source = """
public sealed class __CopeCsrBatch
{
    private readonly int[] _offsets;
    private readonly int[] _indices;
    private readonly double[] _weights;
    private readonly double[] _vectors;
    private readonly int _rows;
    private readonly int _columns;
    private readonly int _count;
    private int _started;
    private int _entries;
    private int _denseWritten;
    private bool _sealed;

    internal __CopeCsrBatch(int rows, int columns, int entries, int count)
    {
        if (rows < 0 || rows == int.MaxValue || columns < 0 || entries < 0 || count < 0
            || (long)rows * count > int.MaxValue || (long)columns * count > int.MaxValue)
        {
            throw new global::System.ArgumentException("Invalid CSR batch dimensions.");
        }
        _rows = rows;
        _columns = columns;
        _count = count;
        _offsets = new int[rows + 1];
        _indices = new int[entries];
        _weights = new double[entries];
        _vectors = new double[columns * count];
    }

    private void RequireBuilding()
    {
        if (_sealed) throw new global::System.InvalidOperationException("CSR batch is sealed.");
    }

    private void RequireSealed()
    {
        if (!_sealed) throw new global::System.InvalidOperationException("CSR batch is not sealed.");
    }

    internal void StartRow()
    {
        RequireBuilding();
        if (_started >= _rows) throw new global::System.ArgumentOutOfRangeException("row");
        _offsets[_started++] = _entries;
    }

    internal bool Append(int column, double weight)
    {
        RequireBuilding();
        if (_started == 0 || _entries == _indices.Length || (uint)column >= (uint)_columns)
        {
            return false;
        }
        _indices[_entries] = column;
        _weights[_entries++] = weight;
        return true;
    }

    internal void AppendVector(double value)
    {
        RequireBuilding();
        if (_denseWritten == _vectors.Length) throw new global::System.ArgumentOutOfRangeException(nameof(value));
        _vectors[_denseWritten++] = value;
    }

    internal void AppendScaledInts(int[] input, int start, int count, int zeroPoint, double scale)
    {
        RequireBuilding();
        int destination = _denseWritten;
        if (start < 0 || count < 0 || count > input.Length - start || count > _vectors.Length - destination)
        {
            throw new global::System.ArgumentOutOfRangeException(nameof(count), "CSR scaled integer range is out of bounds.");
        }

        int end = start + count;
        for (int index = start; index < end; index++)
        {
            _vectors[destination++] = unchecked(input[index] - zeroPoint) * scale;
        }
        _denseWritten = destination;
    }

    internal bool Seal()
    {
        RequireBuilding();
        if (_started != _rows || _entries != _indices.Length || _denseWritten != _vectors.Length) return false;
        _offsets[_rows] = _entries;
        _sealed = true;
        return true;
    }

    internal bool Valid => _sealed;

    internal int Rows()
    {
        RequireSealed();
        return _rows;
    }

    internal int VectorCount()
    {
        RequireSealed();
        return _count;
    }

    internal int RowOffset(int row, int next)
    {
        RequireSealed();
        if ((uint)row >= (uint)_rows) throw new global::System.ArgumentOutOfRangeException(nameof(row));
        return _offsets[row + next];
    }

    private void CheckEntry(int entry)
    {
        RequireSealed();
        if ((uint)entry >= (uint)_entries) throw new global::System.ArgumentOutOfRangeException(nameof(entry));
    }

    internal double Weight(int entry)
    {
        CheckEntry(entry);
        return WeightProven(entry);
    }

    internal int VectorBase(int vector)
    {
        RequireSealed();
        if ((uint)vector >= (uint)_count) throw new global::System.ArgumentOutOfRangeException(nameof(vector));
        return vector * _columns;
    }

    internal double Value(int start, int entry)
    {
        CheckEntry(entry);
        if (start < 0 || start > _vectors.Length - _columns || start % _columns != 0)
        {
            throw new global::System.ArgumentOutOfRangeException(nameof(start));
        }
        return ValueProven(start, entry);
    }

    internal double WeightProven(int entry) => _weights[entry];
    internal double ValueProven(int start, int entry) => _vectors[start + _indices[entry]];
}

internal static __CopeCsrBatch __cope_native_CsrCreate(int rows, int columns, int entries, int vectorCount)
    => new __CopeCsrBatch(rows, columns, entries, vectorCount);
internal static void __cope_native_CsrStartRow(__CopeCsrBatch batch) => batch.StartRow();
internal static bool __cope_native_CsrAppend(__CopeCsrBatch batch, int column, double weight) => batch.Append(column, weight);
internal static void __cope_native_CsrAppendVector(__CopeCsrBatch batch, double value) => batch.AppendVector(value);
internal static void __cope_native_CsrAppendScaledInts(__CopeCsrBatch batch, int[] input, int start, int count, int zeroPoint, double scale)
    => batch.AppendScaledInts(input, start, count, zeroPoint, scale);
internal static bool __cope_native_CsrSeal(__CopeCsrBatch batch) => batch.Seal();
internal static bool __cope_native_CsrValid(__CopeCsrBatch batch) => batch.Valid;
internal static int __cope_native_CsrRows(__CopeCsrBatch batch) => batch.Rows();
internal static int __cope_native_CsrVectorCount(__CopeCsrBatch batch) => batch.VectorCount();
internal static int __cope_native_CsrRowStart(__CopeCsrBatch batch, int row) => batch.RowOffset(row, 0);
internal static int __cope_native_CsrRowEnd(__CopeCsrBatch batch, int row) => batch.RowOffset(row, 1);
internal static double __cope_native_CsrWeight(__CopeCsrBatch batch, int entry) => batch.Weight(entry);
internal static int __cope_native_CsrVectorBase(__CopeCsrBatch batch, int vector) => batch.VectorBase(vector);
internal static double __cope_native_CsrValue(__CopeCsrBatch batch, int start, int entry) => batch.Value(start, entry);
""";
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
    }
}

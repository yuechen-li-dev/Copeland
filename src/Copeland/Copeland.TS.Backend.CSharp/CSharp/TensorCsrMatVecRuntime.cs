namespace Copeland.TS.Backend.CSharp;

internal static class TensorCsrMatVecRuntime
{
    internal static void Emit(CSharpTextWriter writer)
    {
        const string source = """
internal static double[] __cope_native_TensorCsrMatVec(int[] rowOffsets, int[] columnIndices, double[] values, double[] vectors, int columns, int vectorCount)
{
    int rows = rowOffsets.Length - 1;
    int entries = columnIndices.Length;
    long length = (long)rows * vectorCount;
    long vectorLength = (long)columns * vectorCount;
    if (rows < 0 || columns < 0 || vectorCount < 0 || length > int.MaxValue || vectorLength > int.MaxValue
        || values.Length != entries || vectors.Length != vectorLength)
    {
        throw new global::System.ArgumentException("Tensor.CsrMatVec received invalid dimensions or storage lengths.");
    }
    if (rowOffsets[0] != 0 || rowOffsets[rows] != entries)
    {
        throw new global::System.ArgumentException("Tensor.CsrMatVec row offsets must span the stored entries.");
    }
    int previous = 0;
    for (int row = 1; row < rows; row++)
    {
        int end = rowOffsets[row];
        if (end < previous || end > entries)
        {
            throw new global::System.ArgumentException("Tensor.CsrMatVec row offsets must be nondecreasing.");
        }
        previous = end;
    }
    for (int entry = 0; entry < entries; entry++)
    {
        if ((uint)columnIndices[entry] >= (uint)columns)
        {
            throw new global::System.ArgumentException("Tensor.CsrMatVec column index is out of range.");
        }
    }

    var result = new double[(int)length];
    if (length == 0 || entries == 0)
    {
        return result;
    }
    int output = 0;
    for (int vector = 0; vector < vectorCount; vector++)
    {
        int vectorBase = vector * columns;
        for (int row = 0; row < rows; row++)
        {
            int end = rowOffsets[row + 1];
            double sum = 0;
            for (int entry = rowOffsets[row]; entry < end; entry++)
            {
                sum += values[entry] * vectors[vectorBase + columnIndices[entry]];
            }
            result[output++] = sum;
        }
    }
    return result;
}
""";
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
    }
}

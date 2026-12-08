namespace Copeland.TS.Backend.CSharp;

internal static class TensorMatMulRuntime
{
    internal static void Emit(CSharpTextWriter writer)
    {
        const string source = """
internal static int[] __cope_native_TensorMatMul(int[] left, int[] right, int rows, int inner, int columns)
{
    long length = (long)rows * columns;
    if (rows < 0 || inner < 0 || columns < 0 || length > int.MaxValue
        || left.Length != (long)rows * inner || right.Length != (long)inner * columns)
    {
        throw new global::System.ArgumentException("Tensor.MatMul received invalid dimensions or storage lengths.");
    }

    var result = new int[(int)length];
    if (length == 0 || inner == 0)
    {
        return result;
    }

    // Pack each right-hand column so both operands of the dot product are contiguous.
    var transposed = new int[right.Length];
    for (int column = 0; column < columns; column++)
    {
        int offset = column * inner;
        for (int k = 0; k < inner; k++)
        {
            transposed[offset + k] = right[k * columns + column];
        }
    }

    int output = 0;
    for (int row = 0; row < rows; row++)
    {
        var leftRow = new global::System.ReadOnlySpan<int>(left, row * inner, inner);
        for (int column = 0; column < columns; column++)
        {
            var rightColumn = new global::System.ReadOnlySpan<int>(transposed, column * inner, inner);
            result[output++] = __cope_tensor_DotInt32(leftRow, rightColumn);
        }
    }
    return result;
}

private static int __cope_tensor_DotInt32(global::System.ReadOnlySpan<int> left, global::System.ReadOnlySpan<int> right)
{
    int sum = 0;
    int k = 0;
    if (global::System.Numerics.Vector.IsHardwareAccelerated)
    {
        var leftVectors = global::System.Runtime.InteropServices.MemoryMarshal.Cast<int, global::System.Numerics.Vector<int>>(left);
        var rightVectors = global::System.Runtime.InteropServices.MemoryMarshal.Cast<int, global::System.Numerics.Vector<int>>(right);
        var accumulator = global::System.Numerics.Vector<int>.Zero;
        for (int vector = 0; vector < leftVectors.Length; vector++)
        {
            accumulator += leftVectors[vector] * rightVectors[vector];
        }
        sum = global::System.Numerics.Vector.Sum(accumulator);
        k = leftVectors.Length * global::System.Numerics.Vector<int>.Count;
    }
    for (; k < left.Length; k++)
    {
        sum = unchecked(sum + left[k] * right[k]);
    }
    return sum;
}
""";
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
    }
}

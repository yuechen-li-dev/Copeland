namespace Copeland.TS.Backend.CSharp;

internal static class ArrayRangeRuntime
{
    internal static void Emit(CSharpTextWriter writer)
    {
        const string source = """
            [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            internal static int __cope_native_ArrayRangeLength(int length, int start, int end)
            {
                if (unchecked((uint)end) > (uint)length || unchecked((uint)start) > (uint)end)
                {
                    throw new global::System.ArgumentOutOfRangeException(nameof(start), "Copeland array range is out of bounds.");
                }
                return end - start;
            }

            [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            internal static int __cope_native_ArrayRangeIndex(int start, int length, int index)
            {
                if (unchecked((uint)index) >= (uint)length)
                {
                    throw new global::System.IndexOutOfRangeException("Copeland array range index is out of bounds.");
                }
                return start + index;
            }
            """;
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
    }
}

namespace Copeland.TS.Backend.JavaScript;

internal static class ArrayRangeRuntime
{
    internal static void Emit(JavaScriptTextWriter writer)
    {
        const string source = """
            function __cope_native_ArrayRangeLength(length, start, end) {
                if ((start | 0) !== start || (end | 0) !== end || start < 0 || end < start || end > length) {
                    throw new RangeError("Copeland array range is out of bounds.");
                }
                return end - start;
            }

            function __cope_native_ArrayRangeIndex(start, length, index) {
                if ((index | 0) !== index || index < 0 || index >= length) {
                    throw new RangeError("Copeland array range index is out of bounds.");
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

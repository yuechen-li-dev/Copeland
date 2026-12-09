namespace Copeland.TS.Backend.JavaScript;

internal static class TensorCsrMatVecRuntime
{
    internal static void Emit(JavaScriptTextWriter writer)
    {
        const string source = """
function __cope_native_TensorCsrMatVec(rowOffsets, columnIndices, values, vectors, columns, vectorCount) {
    const rows = rowOffsets.length - 1;
    const entries = columnIndices.length;
    const length = rows * vectorCount;
    if (rows < 0 || rows >= 2147483647 || entries > 2147483647
        || !Number.isInteger(columns) || columns < 0 || columns > 2147483647
        || !Number.isInteger(vectorCount) || vectorCount < 0 || vectorCount > 2147483647
        || length > 2147483647 || columns * vectorCount > 2147483647
        || values.length !== entries || vectors.length !== columns * vectorCount) {
        throw new RangeError("Tensor.CsrMatVec received invalid dimensions or storage lengths.");
    }
    if (rowOffsets[0] !== 0 || rowOffsets[rows] !== entries) {
        throw new RangeError("Tensor.CsrMatVec row offsets must span the stored entries.");
    }
    let previous = 0;
    for (let row = 1; row < rows; row++) {
        const end = rowOffsets[row];
        if (!Number.isInteger(end) || end < previous || end > entries) {
            throw new RangeError("Tensor.CsrMatVec row offsets must be nondecreasing.");
        }
        previous = end;
    }
    for (let entry = 0; entry < entries; entry++) {
        const column = columnIndices[entry];
        if (!Number.isInteger(column) || column < 0 || column >= columns) {
            throw new RangeError("Tensor.CsrMatVec column index is out of range.");
        }
    }

    const result = new Array(length);
    if (length === 0 || entries === 0) {
        return result.fill(0);
    }
    let output = 0;
    for (let vector = 0; vector < vectorCount; vector++) {
        const base = vector * columns;
        for (let row = 0; row < rows; row++) {
            const end = rowOffsets[row + 1];
            let sum = 0;
            for (let entry = rowOffsets[row]; entry < end; entry++) {
                sum += values[entry] * vectors[base + columnIndices[entry]];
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

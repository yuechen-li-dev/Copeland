namespace Copeland.TS.Backend.JavaScript;

internal static class TensorCsrMatVecRuntime
{
    internal static void Emit(JavaScriptTextWriter writer)
    {
        const string source = """
function __cope_native_TensorCsrMatVec(rowOffsets, columnIndices, values, vectors, columns, vectorCount) {
    const rows = rowOffsets.length - 1;
    const entries = columnIndices.length;
    const length = __cope_native_csrBounds(rowOffsets, columnIndices, values.length, vectors.length, columns, vectorCount);
    if (length < 0) {
        switch (length) {
            case -1: throw new RangeError("Tensor.CsrMatVec received invalid dimensions or storage lengths.");
            case -2: throw new RangeError("Tensor.CsrMatVec row offsets must span the stored entries.");
            case -3: throw new RangeError("Tensor.CsrMatVec row offsets must be nondecreasing.");
            default: throw new RangeError("Tensor.CsrMatVec column index is out of range.");
        }
    }

    const result = new Array(length);
    if (length === 0 || entries === 0) {
        return result.fill(0);
    }

    // Argmax of the estimated savings over scalar. Keep scalar for tiny loops.
    const tile = __cope_native_csrTile(rows, entries, vectorCount);
    const fullVectors = vectorCount - vectorCount % tile;
    if (tile === 8) {
        __cope_native_csrTile8(rowOffsets, columnIndices, values, vectors, columns, rows, fullVectors, result);
    } else if (tile === 4) {
        __cope_native_csrTile4(rowOffsets, columnIndices, values, vectors, columns, rows, fullVectors, result);
    }
    const firstScalar = tile === 1 ? 0 : fullVectors;
    let output = firstScalar * rows;
    for (let vector = firstScalar; vector < vectorCount; vector++) {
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

// The emitted Verdict packs proven output length and negative refutations into one number.
function __cope_native_csrBounds(rowOffsets, columnIndices, valueLength, vectorLength, columns, vectorCount) {
    const rows = rowOffsets.length - 1;
    const entries = columnIndices.length;
    const length = rows * vectorCount;
    if (rows < 0 || rows >= 2147483647 || entries > 2147483647
        || !Number.isInteger(columns) || columns < 0 || columns > 2147483647
        || !Number.isInteger(vectorCount) || vectorCount < 0 || vectorCount > 2147483647
        || length > 2147483647 || columns * vectorCount > 2147483647
        || valueLength !== entries || vectorLength !== columns * vectorCount) {
        return -1;
    }
    if (rowOffsets[0] !== 0 || rowOffsets[rows] !== entries) {
        return -2;
    }
    let previous = 0;
    for (let row = 1; row < rows; row++) {
        const end = rowOffsets[row];
        if (!Number.isInteger(end) || end < previous || end > entries) {
            return -3;
        }
        previous = end;
    }
    for (let entry = 0; entry < entries; entry++) {
        const column = columnIndices[entry];
        if (!Number.isInteger(column) || column < 0 || column >= columns) {
            return -4;
        }
    }
    return length;
}

function __cope_native_csrTile(rows, entries, vectors) {
    // Each tile shares one row traversal and sparse lookup. Larger bodies need more setup.
    const traversal = rows + entries;
    const groups4 = Math.floor(vectors / 4);
    const groups8 = Math.floor(vectors / 8);
    const score4 = groups4 === 0 ? 0 : groups4 * 3 * traversal - 32;
    const score8 = groups8 === 0 ? 0 : groups8 * 7 * traversal - 96;
    if (score8 > score4 && score8 > 0) {
        return 8;
    }
    return score4 > 0 ? 4 : 1;
}
""";
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
        EmitTile(writer, 4);
        EmitTile(writer, 8);
    }

    private static void EmitTile(JavaScriptTextWriter writer, int width)
    {
        writer.WriteLine($"function __cope_native_csrTile{width}(rowOffsets, columnIndices, values, vectors, columns, rows, fullVectors, result) {{");
        writer.WriteLine($"    for (let first = 0; first < fullVectors; first += {width}) {{");
        for (int lane = 0; lane < width; lane++)
        {
            writer.WriteLine($"        const input{lane} = (first + {lane}) * columns;");
            writer.WriteLine($"        const output{lane} = (first + {lane}) * rows;");
        }
        writer.WriteLine("        for (let row = 0; row < rows; row++) {");
        for (int lane = 0; lane < width; lane++)
        {
            writer.WriteLine($"            let sum{lane} = 0;");
        }
        writer.WriteLine("            const end = rowOffsets[row + 1];");
        writer.WriteLine("            for (let entry = rowOffsets[row]; entry < end; entry++) {");
        writer.WriteLine("                const weight = values[entry];");
        writer.WriteLine("                const column = columnIndices[entry];");
        for (int lane = 0; lane < width; lane++)
        {
            writer.WriteLine($"                sum{lane} += weight * vectors[input{lane} + column];");
        }
        writer.WriteLine("            }");
        for (int lane = 0; lane < width; lane++)
        {
            writer.WriteLine($"            result[output{lane} + row] = sum{lane};");
        }
        writer.WriteLine("        }");
        writer.WriteLine("    }");
        writer.WriteLine("}");
    }
}

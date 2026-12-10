namespace Copeland.TS.Backend.JavaScript;

internal static class TensorCsrMatVecRuntime
{
    internal static void Emit(JavaScriptTextWriter writer, bool emitBuiltin, bool emitProven)
    {
        const string builtin = """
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

    const tile = __cope_native_csrTile(rows, entries, vectorCount);
    __cope_native_csrAccumulate(rowOffsets, columnIndices, values, vectors, columns, rows, vectorCount, result, 0, tile);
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

""";

        const string kernels = """
function __cope_native_csrAccumulate(rowOffsets, columnIndices, values, vectors, columns, rows, vectorCount, result, outputStart, tile) {
    const fullVectors = vectorCount - vectorCount % tile;
    if (tile === 8) {
        __cope_native_csrTile8(rowOffsets, columnIndices, values, vectors, columns, rows, fullVectors, result, outputStart);
    } else if (tile === 4) {
        __cope_native_csrTile4(rowOffsets, columnIndices, values, vectors, columns, rows, fullVectors, result, outputStart);
    }
    const firstScalar = tile === 1 ? 0 : fullVectors;
    let output = outputStart + firstScalar * rows;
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
        if (emitBuiltin) WriteSource(writer, builtin);
        WriteSource(writer, kernels);
        if (emitProven) WriteSource(writer, Proven);
        EmitTile(writer, 4);
        EmitTile(writer, 8);
    }

    private static void WriteSource(JavaScriptTextWriter writer, string source)
    {
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
    }

    private const string Proven = """
function __cope_native_csrProvenMultiply(rowOffsets, columnIndices, values, vectors, columns, rows, vectorCount, result) {
    const entries = columnIndices.length;
    if (rows === 0 || vectorCount === 0 || entries === 0) return;

    let width = __cope_native_csrTile(rows, entries, vectorCount);
    const clock = globalThis.performance;
    let sample = null;
    if (width > 1 && vectorCount >= 8 && entries * vectorCount >= 131072 && typeof clock?.now === "function") {
        // One set of observations per shape, with a bound on retained shapes.
        // Each observation is a live call, so calibration never repeats a multiply.
        const plans = __cope_native_csrProvenMultiply.plans ??= new Map();
        const key = rows + ":" + columns + ":" + entries + ":" + vectorCount;
        let plan = plans.get(key);
        if (plan === undefined) {
            if (plans.size === 8) plans.delete(plans.keys().next().value);
            plan = { calls: 0, width: 0, times4: [], times8: [] };
            plans.set(key, plan);
        }
        if (plan.width !== 0) {
            width = plan.width;
        } else {
            const call = plan.calls++;
            width = call % 4 === 0 || call % 4 === 3 ? 4 : 8;
            if (call >= 2) sample = plan;
        }
    }

    const started = sample === null ? 0 : clock.now();
    __cope_native_csrAccumulate(rowOffsets, columnIndices, values, vectors, columns, rows, vectorCount, result, 1, width);
    if (sample !== null) {
        const elapsed = clock.now() - started;
        (width === 4 ? sample.times4 : sample.times8).push(elapsed);
        if (sample.calls === 8) {
            // Skip the first call at each width. Argmax of negative median
            // cost, breaking ties in favor of the smaller tile.
            const score4 = -__cope_native_csrMedian3(sample.times4);
            const score8 = -__cope_native_csrMedian3(sample.times8);
            sample.width = score8 > score4 ? 8 : 4;
        }
    }
}

function __cope_native_csrMedian3([first, second, third]) {
    return Math.max(Math.min(first, second), Math.min(Math.max(first, second), third));
}
""";

    private static void EmitTile(JavaScriptTextWriter writer, int width)
    {
        writer.WriteLine($"function __cope_native_csrTile{width}(rowOffsets, columnIndices, values, vectors, columns, rows, fullVectors, result, outputStart) {{");
        writer.WriteLine($"    for (let first = 0; first < fullVectors; first += {width}) {{");
        for (int lane = 0; lane < width; lane++)
        {
            writer.WriteLine($"        const input{lane} = (first + {lane}) * columns;");
            writer.WriteLine($"        const output{lane} = outputStart + (first + {lane}) * rows;");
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

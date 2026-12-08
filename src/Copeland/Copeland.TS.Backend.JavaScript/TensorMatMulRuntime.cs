namespace Copeland.TS.Backend.JavaScript;

internal static class TensorMatMulRuntime
{
    internal static void Emit(JavaScriptTextWriter writer)
    {
        const string source = """
function __cope_native_TensorMatMul(left, right, rows, inner, columns) {
    const length = rows * columns;
    if (rows < 0 || inner < 0 || columns < 0 || length > 2147483647
        || left.length !== rows * inner || right.length !== inner * columns) {
        throw new RangeError("Tensor.MatMul received invalid dimensions or storage lengths.");
    }

    const result = new Array(length);
    if (length === 0 || inner === 0) {
        return result.fill(0);
    }

    const transposed = new Int32Array(right.length);
    for (let column = 0; column < columns; column++) {
        const offset = column * inner;
        for (let k = 0; k < inner; k++) {
            transposed[offset + k] = right[k * columns + column];
        }
    }

    let output = 0;
    for (let row = 0; row < rows; row++) {
        const leftOffset = row * inner;
        for (let column = 0; column < columns; column++) {
            const rightOffset = column * inner;
            let sum = 0;
            for (let k = 0; k < inner; k++) {
                sum = (sum + Math.imul(left[leftOffset + k], transposed[rightOffset + k])) | 0;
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

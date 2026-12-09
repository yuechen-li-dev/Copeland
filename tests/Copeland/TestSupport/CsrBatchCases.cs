namespace Copeland.TS.Tests.TestSupport;

internal static class CsrBatchCases
{
    internal const string Source = """
        function make(): CsrBatch {
            const batch: CsrBatch = Tensor.CsrCreate(2, 3, 2, 2);
            Tensor.CsrStartRow(batch);
            Tensor.CsrAppend(batch, 2, 2.0);
            Tensor.CsrAppend(batch, 0, 3.0);
            Tensor.CsrStartRow(batch);
            for (let value: int = 1; value <= 6; value = value + 1) {
                Tensor.CsrAppendVector(batch, Float.From(value));
            }
            Tensor.CsrSeal(batch);
            return batch;
        }

        function tiny(): CsrBatch {
            const batch: CsrBatch = Tensor.CsrCreate(1, 1, 1, 1);
            Tensor.CsrStartRow(batch);
            Tensor.CsrAppend(batch, 0, 1.0);
            Tensor.CsrAppendVector(batch, 1.0);
            Tensor.CsrSeal(batch);
            return batch;
        }

        function sum(batch: CsrBatch): float {
            const count: int = Tensor.CsrVectorCount(batch);
            const rows: int = Tensor.CsrRows(batch);
            let result: float = 0.0;
            for (let vector: int = 0; vector < count; vector = vector + 1) {
                const start: int = Tensor.CsrVectorBase(batch, vector);
                for (let row: int = 0; row < rows; row = row + 1) {
                    const end: int = Tensor.CsrRowEnd(batch, row);
                    for (let entry: int = Tensor.CsrRowStart(batch, row); entry < end; entry = entry + 1) {
                        result = result + Tensor.CsrWeight(batch, entry) * Tensor.CsrValue(batch, start, entry);
                    }
                }
            }
            return result;
        }

        function mismatched(batch: CsrBatch, other: CsrBatch): float {
            const end: int = Tensor.CsrRowEnd(batch, 0);
            let result: float = 0.0;
            for (let entry: int = Tensor.CsrRowStart(batch, 0); entry < end; entry = entry + 1) {
                result = result + Tensor.CsrWeight(other, entry);
            }
            return result;
        }

        function mismatchedBase(batch: CsrBatch, other: CsrBatch): float {
            const start: int = Tensor.CsrVectorBase(batch, 1);
            const end: int = Tensor.CsrRowEnd(other, 0);
            let result: float = 0.0;
            for (let entry: int = Tensor.CsrRowStart(other, 0); entry < end; entry = entry + 1) {
                result = result + Tensor.CsrValue(other, start, entry);
            }
            return result;
        }

        function appendAgain(batch: CsrBatch): boolean {
            return Tensor.CsrAppend(batch, 0, 1.0);
        }

        function bulkTarget(): CsrBatch {
            const batch: CsrBatch = Tensor.CsrCreate(1, 1, 1, 2);
            Tensor.CsrStartRow(batch);
            Tensor.CsrAppend(batch, 0, 2.0);
            return batch;
        }

        function loadScaled(batch: CsrBatch, input: int[], start: int, count: int): void {
            Tensor.CsrAppendScaledInts(batch, input, start, count, 1, 0.5);
        }

        function finishBulk(batch: CsrBatch): boolean {
            Tensor.CsrAppendVector(batch, 3.0);
            return Tensor.CsrSeal(batch);
        }

        function missVector(): boolean {
            return Tensor.CsrSeal(Tensor.CsrCreate(0, 1, 0, 1));
        }

        function invalidColumn(): boolean {
            const batch: CsrBatch = Tensor.CsrCreate(1, 1, 1, 0);
            Tensor.CsrStartRow(batch);
            return Tensor.CsrAppend(batch, 1, 1.0);
        }
        """;
}

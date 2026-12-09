namespace Copeland.TS.Backend.JavaScript;

internal static class CsrBatchRuntime
{
    internal static void Emit(JavaScriptTextWriter writer)
    {
        const string source = """
function __cope_native_CsrCreate(rows, columns, entries, vectorCount) {
    if (__cope_native_CsrCreate.Batch === undefined) {
        __cope_native_CsrCreate.Batch = class {
            #offsets;
            #indices;
            #weights;
            #vectors;
            #rows;
            #columns;
            #entries;
            #count;
            #started = 0;
            #written = 0;
            #denseWritten = 0;
            #sealed = false;

            constructor(rows, columns, entries, count) {
                if (![rows, columns, entries, count].every(value =>
                    Number.isInteger(value) && value >= 0 && value <= 2147483647)
                    || rows === 2147483647 || rows * count > 2147483647 || columns * count > 2147483647) {
                    throw new RangeError("Invalid CSR batch dimensions.");
                }
                this.#rows = rows;
                this.#columns = columns;
                this.#entries = entries;
                this.#count = count;
                this.#offsets = new Array(rows + 1).fill(0);
                this.#indices = new Array(entries).fill(0);
                // Fractional initialization keeps V8 in packed double storage from
                // the first write. Every slot is overwritten before sealing.
                this.#weights = new Array(entries).fill(0.5);
                this.#vectors = new Array(columns * count).fill(0.5);
                Object.freeze(this);
            }

            static {
                __cope_native_CsrCreate.borrow = instance => ({
                    offsets: instance.#offsets, indices: instance.#indices,
                    weights: instance.#weights, vectors: instance.#vectors, columns: instance.#columns
                });
            }

            #requireBuilding() {
                if (this.#sealed) throw new RangeError("CSR batch is sealed.");
            }

            #requireSealed() {
                if (!this.#sealed) throw new RangeError("CSR batch is not sealed.");
            }

            startRow() {
                this.#requireBuilding();
                if (this.#started >= this.#rows) throw new RangeError("Too many CSR rows.");
                this.#offsets[this.#started++] = this.#written;
            }

            append(column, weight) {
                this.#requireBuilding();
                if (this.#started === 0 || this.#written === this.#entries
                    || !Number.isInteger(column) || column < 0 || column >= this.#columns) {
                    return false;
                }
                this.#indices[this.#written] = column;
                this.#weights[this.#written++] = weight;
                return true;
            }

            appendVector(value) {
                this.#requireBuilding();
                if (this.#denseWritten === this.#vectors.length) {
                    throw new RangeError("CSR vector storage is full.");
                }
                this.#vectors[this.#denseWritten++] = value;
            }

            appendScaledInts(input, start, count, zeroPoint, scale) {
                this.#requireBuilding();
                const vectors = this.#vectors;
                let destination = this.#denseWritten;
                if (!Number.isInteger(start) || !Number.isInteger(count) || start < 0 || count < 0
                    || count > input.length - start || count > vectors.length - destination) {
                    throw new RangeError("CSR scaled integer range is out of bounds.");
                }
                const end = start + count;
                for (let index = start; index < end; index++) {
                    vectors[destination++] = ((input[index] - zeroPoint) | 0) * scale;
                }
                this.#denseWritten = destination;
            }

            seal() {
                this.#requireBuilding();
                if (this.#started !== this.#rows || this.#written !== this.#entries
                    || this.#denseWritten !== this.#vectors.length) return false;
                this.#offsets[this.#rows] = this.#entries;
                this.#sealed = true;
                return true;
            }

            valid() {
                return this.#sealed;
            }

            rows() {
                this.#requireSealed();
                return this.#rows;
            }

            vectorCount() {
                this.#requireSealed();
                return this.#count;
            }

            rowOffset(row, next) {
                this.#requireSealed();
                if (!Number.isInteger(row) || row < 0 || row >= this.#rows) {
                    throw new RangeError("CSR row is out of bounds.");
                }
                return this.#offsets[row + next];
            }

            #checkEntry(entry) {
                this.#requireSealed();
                if (!Number.isInteger(entry) || entry < 0 || entry >= this.#entries) {
                    throw new RangeError("CSR entry is out of bounds.");
                }
            }

            weight(entry) {
                this.#checkEntry(entry);
                return this.weightProven(entry);
            }

            vectorBase(vector) {
                this.#requireSealed();
                if (!Number.isInteger(vector) || vector < 0 || vector >= this.#count) {
                    throw new RangeError("CSR vector is out of bounds.");
                }
                return vector * this.#columns;
            }

            value(base, entry) {
                this.#checkEntry(entry);
                if (!Number.isInteger(base) || base < 0 || base % this.#columns !== 0
                    || base > this.#vectors.length - this.#columns) {
                    throw new RangeError("CSR vector base is out of bounds.");
                }
                return this.valueProven(base, entry);
            }

            weightProven(entry) {
                return this.#weights[entry];
            }

            valueProven(base, entry) {
                return this.#vectors[base + this.#indices[entry]];
            }
        };
        Object.freeze(__cope_native_CsrCreate.Batch.prototype);
    }
    return new __cope_native_CsrCreate.Batch(rows, columns, entries, vectorCount);
}

function __cope_native_CsrStartRow(batch) { batch.startRow(); }
function __cope_native_CsrAppend(batch, column, weight) { return batch.append(column, weight); }
function __cope_native_CsrAppendVector(batch, value) { batch.appendVector(value); }
function __cope_native_CsrAppendScaledInts(batch, input, start, count, zeroPoint, scale) {
    batch.appendScaledInts(input, start, count, zeroPoint, scale);
}
function __cope_native_CsrSeal(batch) { return batch.seal(); }
function __cope_native_CsrValid(batch) { return batch.valid(); }
function __cope_native_CsrRows(batch) { return __cope_native_CsrCreate.Batch.prototype.rows.call(batch); }
function __cope_native_CsrVectorCount(batch) { return __cope_native_CsrCreate.Batch.prototype.vectorCount.call(batch); }
function __cope_native_CsrRowStart(batch, row) { return __cope_native_CsrCreate.Batch.prototype.rowOffset.call(batch, row, 0); }
function __cope_native_CsrRowEnd(batch, row) { return __cope_native_CsrCreate.Batch.prototype.rowOffset.call(batch, row, 1); }
function __cope_native_CsrVectorBase(batch, vector) { return __cope_native_CsrCreate.Batch.prototype.vectorBase.call(batch, vector); }
function __cope_native_CsrWeight(batch, entry) { return batch.weight(entry); }
function __cope_native_CsrValue(batch, base, entry) { return batch.value(base, entry); }
""";
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
    }
}

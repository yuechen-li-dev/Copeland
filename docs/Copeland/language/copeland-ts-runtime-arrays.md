# Runtime arrays

Copeland arrays use familiar TypeScript shapes with an explicit mutation boundary.

```ts
const values: int[] = [10, 20, 30];
const middle: int = values[1];
const count: int = values.length;
```

`T[]` is immutable from Copeland source. It is dense and homogeneous; indexed
reads are checked and never return `undefined`.

## Repeated initializers

Postfix `value ... N` produces exactly `N` elements:

```ts
const zeros: int[] = [0 ... 6];
const mixed: int[] = [1 ... 2, 2 ... 3, 9];
const nested: int[][] = [[7 ... 3] ... 2];
```

Counts are nonnegative compile-time `int` arithmetic or closed static parameters.
Zero produces no elements and performs no value evaluation, while still checking
the value's type and legality. Each occurrence evaluates the value independently,
including function calls, nested constructors, failures, and awaits. Repeating an
existing reference follows ordinary aliasing rules; it does not clone that value.
Initializers using repetition admit at most 65,536 logical elements per literal.

A final `value ...` fills an authored table column or table `with` replacement
whose extent is fixed. For ordinary `T[]`, write a count: the type carries no
length. This is initializer repetition; prefix spread, rest parameters, runtime
counts, and dependent table template initialization remain unsupported.
See [the implementation qualification](../reviews/tablescript-ellipsis-implementation.md)
for table examples, diagnostics, and limits.

Use `MutableArray<T>` for fixed-length computational storage:

```ts
function squares(count: int): int[] {
    const buffer: MutableArray<int> = MutableArray<int>(count);
    let index: int = 0;
    while (index < buffer.length) {
        buffer[index] = index * index;
        index = index + 1;
    }
    return buffer.freeze();
}
```

`freeze()` copies the current contents into an immutable array. The mutable buffer
has no sparse-array or JavaScript prototype operations. Both mutable and immutable
arrays support `for...of`.

M0 fixed-length mutable storage supports Copeland's existing `int`,
`float`/`number`, and `boolean` types, which have deterministic null-less default
values. Strings, records, and enums require a future initializer-taking
constructor rather than hidden host defaults. Narrow numeric and byte types are
not yet part of the language and are not simulated.

## Half-open ranges

`for (const index of start .. end)` evaluates its `int` endpoints once, from
left to right. It visits the integers from `start` up to but excluding `end`.
An equal or descending pair produces zero iterations.

```ts
function sumWindow(values: int[], start: int, end: int): int {
    const window = values[start .. end];
    let total: int = 0;
    for (const index of 0 .. window.length) {
        total = total + window[index];
    }
    return total;
}
```

An array range evaluates the receiver and endpoints in source order, then checks
`0 <= start <= end <= values.length`. It creates a local view that uses the
backing storage directly. Indexes are relative to `start`. A range over a fixed
`MutableArray<T>` also supports indexed assignment through the view. An invalid
assignment index traps before evaluating the value.

Declare a view as an inferred `const` in a synchronous function. Read its
`.length` or access its elements inside that function. Empty views are valid.
The compiler can eliminate relative bounds checks for a loop over
`0 .. window.length` and for proven offsets within a fixed-width view.

## Loop versioning

Some loops index arrays in ways the compiler cannot prove safe in advance, but can check once at
loop entry. The production JavaScript profile then emits the loop twice. When the guard holds, a
copy without those bounds checks runs; otherwise the original checked loop runs, so errors and
partial effects are unchanged. Two guard shapes are recognized, for arrays and operands that
stay fixed for the whole loop:

- `values[v + c]` for the loop variable `v` of `for (let v = start; v < end; v = v + 1)`, with
  `c` a literal (often 0): guarded by `start + c >= 0 && end + c <= values.length`.
- `values[i * m + j]` with `i < n` and `j < m` from enclosing loops that start at zero or
  above: guarded by `n * m <= values.length` on the outermost loop where `n`, `m` and `values` are
  fixed.

Guards are evaluated in binary64, so neither the sum nor the product can wrap. An index that
depends on array contents, such as `vectors[base + columns[entry]]`, keeps its check. Loops with
more than 200 statements are not duplicated. On TypeScriptBench this moved matrix-multiply from
0.56x to 0.73x of TS7 and csr-matvec from 0.57x to 0.79x. The .NET backend does not version
loops, because the runtime checks every array access anyway.

## Dense integer matrix multiplication

`Tensor.MatMul(left, right, rows, inner, columns)` contracts a row-major
`rows × inner` matrix with a row-major `inner × columns` matrix. Each operand
can be an `int[]` or a fixed `MutableArray<int>`. The result is a fresh,
row-major `int[]` with `rows × columns` elements.

```ts
const product: int[] = Tensor.MatMul([1, 2, 3, 4, 5, 6], [7, 8, 9, 10, 11, 12], 2, 3, 2);
const embedded: int[] = static Tensor.MatMul([1, 2], [3, 4], 1, 2, 1);
```

Dimensions are nonnegative and the two input lengths must match their shapes
exactly. Copeland reports violations it can prove from literals during binding
and guards dynamic shapes before running the contraction. A zero inner extent
produces a zero-filled result. Products and sums use wrapping `int` arithmetic.
Explicit `static` uses the ordinary compile-time evaluation budget.

Both backends transpose the right operand to read contiguous values in the
dot products. The .NET backend uses hardware SIMD where available, with scalar
code for any remainder and for platforms without acceleration.

## Sparse floating-point matrix–vector multiplication

`Tensor.CsrMatVec(rowOffsets, columnIndices, values, vectors, columns, vectorCount)`
multiplies a compressed sparse row matrix by a batch of dense vectors. The
matrix has `rowOffsets.length - 1` rows and `columns` columns. Offsets and
indices accept `int[]` or fixed `MutableArray<int>`. Values and vectors accept
`float[]` or fixed `MutableArray<float>`.

```ts
const product: float[] = Tensor.CsrMatVec([0, 2, 3], [0, 2, 1],
    [2.0, -1.0, 4.0], [1.0, 2.0, 3.0, 7.0, 11.0, 13.0], 3, 2);
// [-1.0, 8.0, 1.0, 44.0]
```

Each input vector occupies `columns` consecutive elements. The fresh result
stores `rows` elements per vector in the same order. Each dot product accumulates
in stored entry order using double precision. Empty rows produce zero. Unsorted
and repeated columns contribute in the order supplied.

The runtime validates dimensions and buffer lengths, checks that offsets
start at zero and increase monotonically to the number of entries, and checks
every column against the matrix width once before multiplying the vectors.

### Decoder-owned CSR batches

Use `CsrBatch` when the decoder supplies CSR storage but the kernel owns the
loop. The builder owns its buffers. It writes offsets through
`Tensor.CsrStartRow(batch)`, appends sparse entries through
`Tensor.CsrAppend(batch, column, weight)`, and appends dense values through
`Tensor.CsrAppendVector(batch, value)`. Dense values are appended in vector-major
order. The builder takes the row count, column count, nonzero count, and number
of vectors through `Tensor.CsrCreate(rows, columns, entries, vectorCount)`.

`Tensor.CsrAppendScaledInts(batch, input, start, count, zeroPoint, scale)`
appends a range of an `int[]` directly to the builder's dense storage. It
checks the source range and remaining capacity before writing. Each value
uses wrapping `int` subtraction of `zeroPoint`, then binary64
multiplication by `scale`. The source array remains independent of the
builder, and a rejected range leaves the write position unchanged.

`CsrAppend` returns false and leaves storage unchanged if the entry cannot fit
or its column is outside the matrix. `Tensor.CsrSeal(batch)` checks that all
declared rows and entries were written and the dense storage is full. It
finalizes the terminal offset without scanning the buffers. A sealed batch
rejects further writes. Build the batch with a single writer, then share the
sealed value with the compute phase. `Tensor.CsrValid(batch)` indicates whether
the batch was sealed.

For a sealed batch, use `Tensor.CsrRows` and `Tensor.CsrVectorCount` as the
outer bounds. `Tensor.CsrVectorBase(batch, vector)` computes a vector's
base once. Use `Tensor.CsrRowStart(batch, row)` and `Tensor.CsrRowEnd(batch, row)`
for the half-open sparse interval. `Tensor.CsrWeight(batch, entry)` reads the
weight, and `Tensor.CsrValue(batch, vectorBase, entry)` reads the corresponding
dense value from that vector. The compiler can erase the per-entry checks
where the row interval, vector base, and entry are proven for the same stable
batch. Other calls use the checked accessors.

The production JavaScript backend can tile a handwritten, side-effect-free CSR
dot loop that uses the same sealed batch for its row bounds and vector bases,
and writes to a fresh vector-major result. The scalar tail uses the same
ordered reduction. Small products use a shape-based cost estimate. For
larger repeated shapes where both four and eight vectors fit, the backend
samples both widths on the first eight actual multiplies and reuses the
width with the lowest median cost. Browsers or hosts without a high-resolution
clock use the shape estimate.

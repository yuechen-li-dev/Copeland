# GPU compute math foundation

For standalone model execution, shared weight bindings and Dominatus scheduling,
use the [inference foundation](inference-runtime.md). Games and inference share
the same compute shader cache and Vulkan resource owner.

The built-in ComputeMath family ports the useful core of Oct Prometheus into
real Visual TypeScript sources. The current pack has two deliberately distinct
matrix paths: portable tiled **FP32 SGEMM** and optional hardware **FP16-input,
FP32-accumulator cooperative matmul**. The latter is explicit because it changes
input precision. No model weights or external inference runtime are embedded.

| Operation | Contract |
| --- | --- |
| `Multiply` | Row-major A[M,K] × B[K,N], optional transposed B[N,K], alpha/beta, masked tails; K ≤ 8192. Explicit `MatrixKernel.Resident64` selects a 64×64 register tile and one full-K dispatch. |
| `MultiplyCooperative` | KHR subgroup 16×16×16 tuple; packed FP16 A/B, FP32 C; M/N/K multiples of 16; K ≤ 4096 |
| `ReduceRows` | FP32 sum, maximum and max-subtracted stable softmax; width ≤ 8192 |
| `Normalize` | RMSNorm or two-pass centered LayerNorm, gamma/beta and positive epsilon; width ≤ 8192 |
| `Activate` | Stable SiLU, tanh-approximate GELU, SiLU gate, residual addition and channel bias |
| `Activate(..., TensorActivation.BiasSilu, bias)` | One dispatch for channel bias and stable SiLU; 256 lanes process four contiguous passes, including masked tails. |
| `RotatePositions` | Half-split or interleaved RoPE with explicit position offset and theta |
| `Fft` | Batched complex32 radix-2; power-of-two lengths 1–65536; forward unnormalized, inverse normalized once |
| `Convolve` | Single-image NHWC cross-correlation, symmetric zero padding and stride; explicit im2col scratch then SGEMM |
| `Attention` | QKᵀ/√D, optional causal mask, stable softmax and PV; ≤ 1024 keys, explicit score/probability scratch |
| `AttentionTiled` | Noncausal 128-wide interleaved heads, ≤4096 keys, exact query tiles of 1–64 rows; FP32 scores/probabilities and BF16-rounded output |
| `LinearStreamed` | Selected output-row weight tiles with bias; input width ≤8192, one weight tile ≤1,048,576 values |
| `RoundBFloat16` / `AddBFloat16` | Explicit round-to-nearest-even BF16 represented in FP32 buffers; rounded addition |
| `Gather` / `ScatterRounded` | Checked rectangular copies; scatter rounds to BF16 and preserves unselected destination regions |
| `NormalizeHeadsBFloat16` | 128-wide L2 head normalization, length clamped at 1e-12, per-channel gamma, BF16 result; ≤65535 heads per dispatch |
| `Rope3D` | 128-wide heads, explicit lattice resolution/first token, XYZ frequencies and identity padding; BF16 result |
| `ModulateBFloat16` / `AppendGate` / `GatedResidualBFloat16` | Explicit shift/scale modulation and packed branch-plus-gate residual with BF16 tensor boundaries |

Convolution uses the conventional ML cross-correlation ordering, without
flipping the kernel. Weights are [kernelY*kernelX*inputChannels,outputChannels];
output is [outputHeight*outputWidth,outputChannels]. This establishes reusable
filtering and neural-network arithmetic before more advanced fire/smoke work.
It is not yet a fluid solver, spectral effects graph or pretrained inference API.

## Ordinary C# workflow

```csharp
using Aurelian.Graphics.Vulkan.ComputeMath;

var assets = new Aurelian.Games.GameAssets();
using var math = new VulkanComputeMath(plant, assets.ComputeShader);
using var input = math.CreateTensor(tokens, channels);
using var weights = math.CreateTensor(channels, hiddenChannels);
using var projected = math.CreateTensor(tokens, hiddenChannels);
using var activated = math.CreateTensor(tokens, hiddenChannels);

math.Upload(input, inputValues);
math.Upload(weights, weightValues);
var batch = math.CreateBatch();
batch.Multiply(input, weights, projected);
batch.Activate(projected, activated, TensorActivation.Silu);
var measurement = math.Execute(batch); // one command list, one submission/wait
var result = math.Read(activated);      // explicit optional readback
```

All tensors use device-local buffers. Upload uses the existing staging uploader;
readback is a separate explicit copy. No operation downloads intermediates or
constructs a CPU replacement result. Caller-owned tensors can be reused in
many batches. The owner caches pipelines, descriptor sets and 64-byte parameter
buffers up to the declared dispatch budget (default/max 512). K tiles, FFT
stages, reductions and transformer operations form one bounded plan submitted
on the existing plant queue. Compute barriers connect stages. GPU timing reuses
the engine timestamp mechanism and excludes upload, compilation, submission
overhead and readback. The owner is synchronous and used from one application
thread; it does not add a policy scheduler, queue, thread or background service.

Tensors permit 1–4096 rows, 1–65536 columns and by default at most 1,048,576 logical
elements. A caller may explicitly raise `maximumTensorElements` on the owner up
to 67,108,864; each allocation also checks the device's storage-buffer range.
The larger budget alone does not qualify arbitrary shapes for every kernel.
Activation and tensor-map dispatches use two dimensions beyond 65535 workgroups.
Each operation applies tighter shape and aliasing checks. FFT stores
interleaved real/imaginary FP32 words and uses two distinct output/scratch
allocations. Readonly inputs must be uploaded or produced before execution;
allocations are not implicitly initialized. SGEMM beta=0 avoids reading a
previous output; beta≠0 requires an initialized C. Batch operations reject
invalid shapes, ownership, disposed tensors and budget overflow with
`AUR-COMPUTE-MATH-001`. Failed operation admission does not append partial
dispatches. Vulkan/resource failures use `002`.

## Prepared resident replay

`using var prepared = math.Prepare(batch)` snapshots the dispatch plan, owns
independent descriptors/parameters and records one reusable command buffer.
`prepared.Execute()` submits through the existing timeline-fence owner and
waits for completion. Input contents may change between replays; all referenced
tensors and their buffers must remain live. Appending to the original batch
does not change the snapshot. Disposing the math owner disposes its prepared
batches before pipelines or layouts. Replay rejects disposed resources and
overlap with a queued scope.

Prepared parameters default to device-local storage. The immutable 64-byte
blocks are uploaded once during preparation through the existing uploader;
replay performs no parameter transfer. `new PreparedComputeOptions(
DeviceLocalParameters: false)` retains host-visible parameter blocks for
profiling controls. Preparation therefore has additional upload work, outside
the replay timing boundary.

`new PreparedComputeOptions(ElideIndependentBarriers: true)` omits interior
compute barriers only for a batch whose dispatch allocations are independent.
Preparation rejects read/write and write/write hazards between dispatches;
initial and final dependencies remain. This is explicit admission, with the
previous conservative policy as the default. See the
[independent-dispatch experiment](scheduling-and-subgroup-experiment.md#independent-dispatch-barriers)
for the measured throughput boundary.

`math.Prepare(batch, enableGpuTimings: false)` omits timestamp reset/write/read
operations; its execution result has a null `GpuMilliseconds`. For CPU phase
diagnostics, `prepared.ExecuteProfiled()` reports tensor validation, submission
preparation, `vkQueueSubmit`, completion wait, and timestamp read durations.
This instrumentation is opt-in and includes its own measurement overhead.
Use ordinary `Execute()` when measuring wall latency.

The default wait blocks. `prepared.Execute(spinWaitNanoseconds: 100_000)` opts
into up to 100 microseconds of polling before blocking, trading CPU work for
wait latency. Polling is capped at 1 ms and counts against the total timeout.
Retained command submission requires reusable recording and synchronous
completion; ordinary one-time command retirement keeps its existing behavior.

The [kernel comparison](../../tools/kernel-comparison/README.md) measures
immediate recording, prepared blocking replay and explicit polling separately.
The [Vulkan profiling controls](../../tools/kernel-comparison/PROFILING.md)
separate compiler choice, parameter placement, instrumentation, power state
and submission/completion costs.

## Hardware cooperative path

Request negotiation when creating the plant:

```csharp
var created = VulkanPlantInitializer.CreatePlant(PlantId.Zero,
    new VulkanPlantOptions(EnableCooperativeMatrices: true));
// Inspect created.Plant.Facts.CooperativeMatrixEnabled / Diagnostic.
// Unsupported capability preserves ordinary device creation and FP32 kernels.
```

Admission requires Vulkan 1.3, `VK_KHR_cooperative_matrix`, the exact subgroup
16×16×16 FP16/FP32 non-saturating tuple, shaderFloat16, Vulkan memory model,
computeFullSubgroups and a default 32-lane compute subgroup. The pipeline
requires full subgroups. Merely having an NVIDIA GPU is not admission evidence.
`CreateTensor(..., GpuTensorFormat.PackedFloat16)` plus `Upload` explicitly rounds
to half precision and packs low lane first. Values exceeding finite half range
are rejected. `MultiplyCooperative` rejects unsupported plants and tails;
there is no silent fallback or precision conversion inside `Multiply`.

The compiler-owned `CooperativeMatMul` intrinsic lowers the audited opaque
SPIR-V matrix operations through a real HLSL intrinsic source. It requires actual
groupId/groupIndex builtins and workgroup-uniform dimensions. Its backend uses
the same DXC/SPIR-V validation path, with Vulkan memory model and 16-bit types.
The default game host does not request this optional feature; an application
that wants this path must configure its plant explicitly.

`ProjectCooperativeTiles` reads packed binary16 matrix operands directly and
accumulates into FP32. With `reuseTiles: false` it produces a 16 × 16 output
tile per subgroup. With `reuseTiles: true` it produces 32 × 32, loading each
left and right fragment once for two products per reduction step. Both paths
require complete output tiles. The existing staged `MultiplyCooperative` path
remains available.

The shared-memory overload `CooperativeMatMul(a, b, output, transposeB)`
supports two closed tile shapes. Both store packed binary16 operands in
workgroup arrays of u32 words, and write FP32 outputs. With literal `true`,
A and B each hold 16 × 64 values and the product A × Bᵀ is 16 × 16. With
literal `false`, A holds 16 × 16, B holds 16 × 64 and the output is 16 × 64.
Issue the command on the uniform entry spine or inside a uniform bounded loop,
with a workgroup barrier after writing the input tiles and before consuming the
output. The compiler requires one 32-lane subgroup. The 64-channel encoder
attention implementation exercises both products on partial query and key
tiles. [Whisper encoder measurements](whisper-vulkan-baseline.md#tiled-cooperative-encoder-attention-and-projections)

`CooperativeMatMul(window, weights, output, weightWordOffset)` also accepts a
16 × 32 row-major FP16 window in `WorkgroupArray<u32, 256>`, a readonly
`StorageBuffer<u32>` containing 32 × 16 row-major FP16 weights, and a
`WorkgroupArray<f32, 256>` output. Each packed word holds two half values,
with the first value in the low 16 bits. The host must supply 256 weight words
starting at the aligned, workgroup-uniform word offset. The same one-subgroup
launch and before/after barriers apply. The HLSL lowering loads weights directly
from storage and accumulates two K tiles into one FP32 result tile.
[HDR bloom comparison](low-precision-bloom.md#visual-typescript-and-glsl)

The sampled-tile overload `CooperativeMatMul(source, weights, result, lane, wordOffset, weightBits)`
takes two 256-element FP32 workgroup arrays and readonly packed weights.
`weightBits` is a compile-time constant. The default of 16 loads a 16 × 16
row-major tile of binary16 weights from 128 words. A width of 8 loads one
FP32 scale word followed by 64 words with four signed finite E4M3 weights
per word, low byte first. The shader expands the scaled weights to FP16
before the same FP16/FP32 cooperative MMA. Host code supplies the full
weight tile and a uniform word offset.
[Neural material measurements](rendering-r8-materials.md#fp8-neural-material-weights)

For a 32- or 64-key tile the five-argument packed shared overload also takes
the subgroup-uniform key width. Left, right and result use 512 u32, 2,048 u32
and 1,024 f32 entries. The transpose product uses 16 × 64 queries and
`keyWidth` × 64 keys. The row-major product uses 16 × `keyWidth` weights and
`keyWidth` × 64 values. The host admits widths 32 and 64 and selects the
matching Visual TypeScript tile specialization.

`MultiplyVector` also accepts row-major `PackedFloat16` weights with FP32
input and output. Packed words span logical row boundaries when the input
width is odd. `Im2Col1D` exposes the same im2col dispatch used by
`Convolve1D` for callers that supply their own matrix multiply, including
packed cooperative projections. [Whisper A/Bs](whisper-vulkan-baseline.md#wider-attention-packed-vocabulary-and-cooperative-convolution)

## Visual TypeScript workgroups

```typescript
@compute
@numthreads(64, 1, 1)
function Main(@builtin(groupId) group: uint3,
    @builtin(groupIndex) lane: u32,
    @workgroup readwrite Shared: WorkgroupArray<f32, 64>,
    @binding(0) readwrite Output: StorageBuffer<f32>): void {
    Shared[lane] = Convert<f32>(lane);
    WorkgroupBarrier();
    if (lane == 0) {
        Output[group.x] = Shared[63];
    }
}
```

Shared storage is neither an inline value array nor a descriptor buffer.
It admits f32/u32 words, fixed extents and a portable 16 KiB total budget.
Builtins now include groupId/groupThreadId:uint3 and groupIndex:u32.
`WorkgroupBarrier()` is statement-only. The conservative synchronization
profile admits waits on the entry's straight-line spine, including statically
expanded blocks and certified uniform bounded loops. A wait inside a helper, runtime branch/match/flow, or after an
earlier conditional return is rejected. Mask tail work around unconditional
waits; the compiler does not guess uniformity for arbitrary control flow.
Dynamic shared indices remain the author's responsibility; literal bounds are
checked. `Exp`, `Sin`, `Cos` and `Pow` now have typed compute intrinsic lowering.
No while loops or dynamic nested flows were added.

`for (let tile of BoundedIndices<512>(count))` emits a runtime loop whose
iteration count is `min(count, 512)`. The literal maximum must be 1..512;
count must be an immutable workgroup-uniform u32 literal or readonly parameter.
The loop index is immutable. Returning from the invocation, breaking/continuing,
and cooperative-matrix commands inside these loops remain rejected. Barriers
must still be unconditional on the entry's certified spine. The maximum is a
typed VD-MIR fact, not an emitter inference. Resident GEMM host admission proves
K <= 8192, so its 16-wide K tiles never truncate at the 512-iteration ceiling.
General `for`/`while` loops remain deferred.

## Provenance and reproduction

See [the source hash ledger](compute-math-provenance.json) and
`Assets/Licenses/Prometheus-NOTICE.txt`. The port reads Oct but has no Oct build
dependency. No other repository's source was edited. The compiler intrinsic stays
in the GPL compiler boundary; the existing built-in bundle remains AGPL.

```powershell
$env:AURELIAN_NAGA = (Resolve-Path artifacts/aurelian-beacon3d/toolchain/bin/naga.exe).Path
dotnet build Aurelian.slnx -c Release -m:1
dotnet test Aurelian.slnx -c Release --no-build -m:1
dotnet test tests/Copeland/Copeland.TS.Tests -c Release -m:1
dotnet run --project tools/Aurelian.GraphicsProof -c Release --no-build -- --compute-math --output artifacts/local/compute-math
dotnet run --project tools/Aurelian.GraphicsProof -c Release --no-build -- --compute-math --disable-cooperative --output artifacts/local/compute-math/ordinary-device
```

The native specimen compares GPU outputs with independent CPU references:
SGEMM tails and alpha/beta, short/odd/1024-wide rows and large logits, centered
normalization, extreme activations, both RoPE layouts, batched FFT versus DFT,
65536-point round trips, padded/strided convolution, causal/unmasked attention,
and a random-weight transformer-style chain. It checks no intermediate readback,
feature-disabled device creation and named rejected ownership/shape/budget cases.
The transformer specimen is a numerical composition witness, not a loaded model.
Native qualification is on the local RTX 3070; other GPUs and browser execution
are not qualified by this pass. Numerical contracts assume finite, well-conditioned
operands; FP32 overflow and precision limits still apply to chains.

Local qualification on 2026-10-11: the Release solution build passed with no
warnings or errors on the final incremental build. All 1,309 Aurelian tests and
1,504 Copeland TS tests passed without skips, including 23 new workgroup/math
compiler cases. The native pack passed 54 numerical specimens on an RTX 3070;
the feature-disabled route and existing GPU particle proof also passed. Both
NuGet packages retained their new source/notice boundaries: all 11 ComputeMath
sources matched, and the compiler supplied its exact cooperative intrinsic
source and provenance without embedding built-in Visual TypeScript.

The 65536-point FFT round trip had maximum absolute error 2.09e-6. The
256×256×256 cooperative matmul had maximum absolute error 1.91e-5 against a CPU
reference using the same half-rounded inputs and measured 0.030 ms GPU in its
qualified dispatch. The separate FP32 256³ specimen averaged 0.108 ms over ten
warm runs, with maximum reference error 3.82e-6 in its checked run. The 15-step
resident transformer-style chain matched its FP32 CPU reference and measured
0.055 ms GPU. These small local measurements exclude compilation, transfers,
submission and readback; the FP16 and FP32 paths have different precision
contracts, and no full-model throughput claim follows from them. Warm timing
records carry a null reference-error field because they do not reread results.

The [TRELLIS.2 learned-module experiment](trellis2-vulkan-experiment.md) adds
bounded safetensors row ingress, `StreamingLinearPlan`, `LinearStreamed` and a
twelfth ComputeMath source, `StreamingLinear.v.ts`. It qualifies real checkpoint
timestep/shared-conditioning modules with explicit output-row weight reuse.
The subsequent block experiment adds BF16 rounding, wide reductions, 3D RoPE,
head normalization and query-tiled attention. It materializes scores for one
query tile/head, rather than using an online softmax over key tiles. Full-model
inference remains unqualified. The [complete DINO image encoder experiment](trellis2-image-encoder-experiment.md)
adds FP32/64-wide attention with query tails, prefix-aware 2D RoPE, FP32 scaled
residuals and erf GELU. Image encoding and a full-lattice single block now run;
the complete flow/sampler and dense Conv3D decoder remain. FFT-based field filters or Gaussian density
filtering can use this pack; integrating them into a fire solver is separate work.

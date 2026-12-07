# R8 layered materials, decals and texture experiments

## OpenPBR layers and reference coverage

The R3a integrator already accepts clearcoat, sheen and anisotropy on constant
materials. It evaluates the shared VTS BRDF, samples the supported lobes and
uses their corresponding PDFs. The furnace proofs compare with independent
CPU controls and the neutral Vulkan rig checks the real-time raster paths.
The original R3a report describes its initial diffuse-only qualification.
Full reference texture, coverage and normal-map reconstruction is still
outside these material witnesses.

| Layer | Saved RTX 3070 evidence |
| --- | --- |
| Clearcoat | 88 furnace cases at 1,024 samples, peak energy 1.0000, worst GPU error .0094. The additive control peaks at 1.762. The neutral rig compares bindless and visibility resolve. |
| Sheen | 125 cases at 3,072 samples, peak 1.0006, worst GPU error .0087. The additive control peaks at 1.736. The neutral rig separates interior precision from silhouette edges. |
| Anisotropy | The review rerun covered 240 furnace cases, peak 1.0037 and independent error .0100. The neutral rig measures highlight rotation with coat and sheen. The proof also checks authored glTF factors. |

Run `Aurelian.GraphicsProof` with `--rendering-r8-coat`,
`--rendering-r8-sheen` or `--rendering-r8-anisotropy`. The saved historical
coat and sheen comparisons reside in `artifacts/local/rendering-r8-coat/prototype-2`
and `artifacts/local/rendering-r8-sheen/prototype-2`. The review rerun
is under `artifacts/local/rendering-review/r8-anisotropy`.

## Decals

The decal proof uses projected retained receivers on the ordinary and
visibility-buffer material paths. It checks clean receivers, wet and dry
material changes, sharp reflection hits and reflected diffuse light. Run
`--rendering-r8-decals` to inspect the current captures. See the
[composition constraints](rendering-composition.md) for receiver admission.

The review rerun reports HDR RMSE .000778 on the marked primary receiver,
.000021 through sharp reflection and .000026 in the diffuse-bounce witness.
The dry-material control errors are .394554, .375165 and .004744 respectively.
At 1280×768, the dry resolve had a .557 ms GPU median, the two-projector
resolve .606 ms, and the repeated dry control .557 ms. The raw evidence is in
`artifacts/local/rendering-review/r8-decals`.

## Neural texture sampling

The Vulkan qualification compares cooperative-matrix VTS sampling against
both BC7 and BC7+BC5 at mip zero. The strongest BC control is the quality
gate. Matching dense aligned, sparse oblique and shaded workloads use actual
Vulkan texture samplers and the same shading output. Input memory uses Vulkan
allocation requirements, including alignment. The common output is excluded
from the comparison.

| 1024×1024 material | Selected encoding | Allocated input, control → candidate | Shaded PSNR, strongest control → candidate | Dense GPU ms, BC7+BC5 → candidate | Sparse GPU ms, BC7+BC5 → candidate |
| --- | --- | ---: | ---: | ---: | ---: |
| Brick wall | `splitfit2` | 2,097,152 → 1,836,032 B | 46.77 → 46.44 dB | .0581 → .5509 | .0059 → .0253 |
| Dirt wood planks | `splitfit2` | 2,097,152 → 1,836,032 B | 46.54 → 45.57 dB | .0565 → .5507 | .0060 → .0251 |
| Oak wood planks | BC | 2,097,152 B | 47.62 dB control | — | — |
| Cracked boulder | BC | 2,097,152 B | 45.67 dB control | — | — |

Two of four materials pass the combined memory and quality gate. The
selected neural inputs save 12.45% allocation for those two materials.
Dense decode costs roughly 9–10× as much GPU time as the BC7+BC5 controls.
This is a material sampling experiment. BC remains the shipping baseline.
Artists would need mip and streaming comparisons before deployment.

Run `--rendering-neural-textures --codec-fixtures artifacts/local/rendering-r8-neural-textures/fp16-fitted`
through `Aurelian.GraphicsProof` to test the fitted weights used above.
The saved combined run and fitted inputs are under
`artifacts/local/rendering-r8-neural-textures`. The evidence lists
each candidate's failure reasons, timings and all three channel errors.
The [fixture and fitting recipe](../../tools/aurelian-rendering-reference/neural-texture-qualification.md)
lists the source maps, decoder tooling and offline inputs.

The review reran the saved FP16-fitted weights and reproduced both winners
and their shaded PSNR. The earlier fit directories achieved zero or one
winner with the same cooperative SPIR-V. The review ledgers are under
`artifacts/local/rendering-review/neural-fp16`, `neural-textures`,
`neural-refined` and `neural-corpus`.

## FP8 neural material weights

The weight-only experiment reuses the `splitfit2` brick and weathered wood
models above. One VTS shader samples the same latents and applies the same two
matrix layers in both precision variants. The E4M3 variant stores each signed
16 × 16 tile in 256 bytes with a four-byte power-of-two scale. It expands
the tile on the GPU to the same FP16 inputs and FP32 accumulation used by the
reference decoder. A CPU-expanded control feeds the identical rounded
weights to the FP16 shader. Its captured texels and shaded images matched
the GPU expansion exactly on both materials.

```powershell
dotnet run -c Release --project tools/Aurelian.LowPrecisionRender -- neural-material artifacts/local/neural-material-fp8/run artifacts/local/rendering-r8-neural-textures/fp16-fitted
```

The RTX 3070 measurements below are medians from the second run. The shaded pass
includes sample, decode, lighting, and output writes for a 960 × 540 oblique
view at mip zero. Each lane uses 31 timestamped batches of 16 synchronized
dispatches. The shader-only timings omit uploads and readback.

| Material | BC7 + BC5 | FP16 | FP8 expanded on CPU | Packed FP8 expanded on GPU | Shaded PSNR, FP16 → FP8 |
|---|---:|---:|---:|---:|---:|
| Brick wall | 0.0230 ms | 0.1278 ms | 0.1148 ms | 0.1339 ms | 46.44 → 35.71 dB |
| Weathered wood | 0.0220 ms | 0.1147 ms | 0.1141 ms | 0.1328 ms | 45.57 → 39.14 dB |

The expanded control isolates about 0.019 ms per shaded dispatch for decoding
packed weights, about 17%. Dense and sparse results and their P95 timings are
in `evidence.json`. The measured allocation saving was 496 bytes out of
1,836,032 bytes per neural material, or 0.027%, because texture allocations
dominate. Packed weights occupied 520 payload bytes compared with 1,024.

A 24-step moving-light check used a fixed camera at 480 × 270. The largest
shaded PSNR loss was 10.99 dB for brick and 6.42 dB for wood. The FP16 and
FP8 lanes had identical decoded normal channels. The visible error was
mostly a color shift that persisted as the light moved. The largest adjacent
frame change in the FP8-versus-FP16 image residual was 0.59 sRGB code RMS for
brick and 0.48 for wood. The results directory includes PNG frames for both
neural paths and the BC control.

The local result favors the existing FP16 weights for this model and BC7 +
BC5 for per-sample speed. The experiment measures post-training weight
rounding and the software conversion required before the FP16 matrix
instructions on Ampere. Native FP8 throughput remains a separate hardware
measurement. [NVIDIA datatype and hardware support](https://nvidia.github.io/TransformerEngine/support_matrix.html)

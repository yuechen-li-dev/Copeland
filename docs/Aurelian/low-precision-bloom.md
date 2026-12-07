# Low-precision HDR bloom experiment

On the RTX 3070, the best quality and time tradeoff in this experiment was packed E4M3 bloom storage with FP16 cooperative-matrix arithmetic. At 1920 × 1088 it used 12.0 MiB for the two bloom intermediates, compared with 23.9 MiB for FP16. It shaved 0.010 ms off the FP16 matrix path in the measured run. Their timing distributions overlap, so the storage savings are a stronger result than the speed difference.

## Reproduce

Run from the Copeland root with .NET 10, a Vulkan 1.3 driver, and Vulkan SDK `glslang` on PATH or under `VULKAN_SDK`.

```powershell
dotnet run -c Release --project tools/Aurelian.LowPrecisionRender -- artifacts/local/aurelian-low-precision-render/1920x1088 1920 1088 80
dotnet run -c Release --project tools/Aurelian.LowPrecisionRender -- artifacts/local/aurelian-low-precision-render/validation 320 192 4 --validation
```

The tool writes an sRGB PNG per variant, the generated SPIR-V, and a JSON report with adapter properties, pass timings, buffer sizes, and error metrics. It creates its device, memory, command buffers, submissions, and timestamp queries through Aurelian's Vulkan infrastructure. It admits the cooperative-matrix kernels through Aurelian's existing tuple gate and admits the NVIDIA vector kernels when the optional compute feature and operand types are available.

## Workload

The scene shader draws a lit planet, emissive rings, and a brightness ramp. A bright-pass shader subtracts 0.5 from each linear RGB channel and packs the nonnegative result. Two 17-tap separable Gaussian passes with clamped edges filter it. The resolve shader blends the bloom into the original linear scene and tone maps to sRGB. The CPU independently recomputes both FP32 convolutions using the GPU scene readback.

The scalar control evaluates 17 multiply-adds per output and direction. The KHR matrix shader filters sixteen scanlines at a time. Two 16 × 16 × 16 multiplies map each 32-sample window to sixteen outputs. E4M3 and E2M1 intermediates are decoded to FP16 before the matrix multiplication. The NV vector shader uses the same filter as a 16 × 32 matrix in the driver's inferencing-optimal layout. Its FP8 variant uses E4M3 for operands with FP16 vector input and output types. The FP8 coefficient matrix is scaled by 16 before conversion, and the shader divides the output by the same factor.

The fixed E2M1 variant uses one scale for the whole image. A value at or below 0.5 becomes zero with that scale, cutting off weak halos in the intermediate blur. The block-scaled variant stores eight E2M1 values and a 32-bit scale for their peak in each block. Including metadata, it requires eight bits per sample. Scaling improves the image and adds work to both packing and decoding.

## Measurements

GeForce RTX 3070, NVIDIA driver 610.88, Vulkan SDK 1.4.350.0. Each resolution ran eight warmup rounds and 80 measured samples per variant, rotating the first variant each round. Bloom time is the GPU timestamp sum of extraction and both blur passes. Frame time includes scene and resolve GPU work. Shader compilation, CPU work, and readback are outside the GPU timings.

| Variant | Bloom at 1024 × 576 | Bloom at 1920 × 1088 | Frame at 1920 × 1088 | Relative HDR bloom RMSE | Peak sRGB error |
|---|---:|---:|---:|---:|---:|
| FP32 scalar | 0.144 ms | 0.445 ms | 0.641 ms | 0% | 0 |
| FP16 scalar | 0.134 ms | 0.418 ms | 0.613 ms | 0.046% | 1 |
| FP16 cooperative matrix | 0.114 ms | 0.353 ms | 0.549 ms | 0.014% | 1 |
| FP16 cooperative vector | 0.129 ms | 0.435 ms | 0.630 ms | 0.032% | 1 |
| E4M3 packed, FP16 matrix | 0.102 ms | 0.343 ms | 0.538 ms | 1.954% | 3 |
| E4M3 packed, FP32 scalar | 0.177 ms | 0.549 ms | 0.743 ms | 1.955% | 3 |
| E4M3 cooperative vector | 0.102 ms | 0.352 ms | 0.546 ms | 2.890% | 4 |
| E2M1 packed, FP16 matrix | 0.092 ms | 0.332 ms | 0.526 ms | 11.630% | 124 |
| E2M1 packed, FP32 scalar | 0.113 ms | 0.345 ms | 0.540 ms | 11.630% | 124 |
| E2M1 block-scaled, FP16 matrix | 0.121 ms | 0.402 ms | 0.598 ms | 5.027% | 39 |
| E2M1 block-scaled, FP32 scalar | 0.129 ms | 0.398 ms | 0.594 ms | 5.031% | 39 |

Quality columns are for 1920 × 1088. Relative HDR bloom RMSE is the square root of error energy divided by FP32 bloom energy, before compositing or tone mapping. Peak sRGB error is the largest absolute channel difference in the resolved image, in 8-bit code values. The FP32 GPU bloom matched the CPU reference exactly at all three tested sizes.

A second 80-sample run at 1920 × 1088 reproduced identical PNG hashes for all eleven variants. FP16 scalar, FP16 matrix, and packed E4M3 matrix medians were 0.420, 0.354, and 0.345 ms. All 1,479 tests in `Aurelian.Core.slnx` passed.

Every emitted shader passed `spirv-val`. Vulkan validation reported two instances of `VUID-VkConvertCooperativeVectorMatrixInfoNV-dstComponentType-parameter` during the E4M3 vector weight conversion. The layer attributed the E4M3 enum to `VK_EXT_shader_float8`. The Vulkan registry also exposes that enum value via the enabled `VK_NV_cooperative_vector` extension, and the driver advertised and executed the E4M3 tuple. The diagnostic was reproduced with Vulkan SDK 1.4.341.1 and 1.4.350.0. [Vulkan 1.4.349 cooperative-vector specification](https://registry.khronos.org/vulkan/specs/latest/pdf/vkspec.pdf#page=894)

## Applicability

The 1920 × 1088 FP16 matrix path reduced bloom time by about 15% versus the direct FP16 scalar shader. FP8 storage kept sRGB changes within three codes on this scene. Fixed-scale FP4 removed weak halos and shifted their color. The block-scaled variant recovered much of the halo but took more GPU time than FP16 matrices while using the same intermediate bytes per value as FP8.

The RTX 3070 has no native FP8 or FP4 Tensor Core arithmetic. The E4M3 cooperative-vector measurement covers the NVIDIA driver's Ampere implementation. Measuring low-precision hardware throughput requires a GPU with native FP8 or FP4 instructions. The scalar comparison covers a storage-buffer convolution, so the result gives no timing comparison against a production bilinear-sampled bloom or raster pipeline. [NVIDIA hardware datatype support](https://nvidia.github.io/TransformerEngine/support_matrix.html)

## Visual TypeScript and GLSL

Visual TypeScript's Vulkan compute backend emits HLSL and uses DXC to produce SPIR-V. The original bloom experiment used handwritten GLSL and glslang, with the CPU FP32 convolution as the numerical reference. The comparison substitutes a VTS blur shader for the GLSL blur while sharing the scene, bright-pass, composite, GPU buffers, coefficients, and one-subgroup workgroup shape. Both blur shaders use the same FP16 cooperative-matrix tuple. E4M3 and E2M1 in these pairs describe intermediate storage.

```powershell
dotnet run -c Release --project tools/Aurelian.LowPrecisionRender -- artifacts/local/aurelian-low-precision-render/vts-1920x1088 1920 1088 100 --compare-vts
dotnet run -c Release --project tools/Aurelian.LowPrecisionRender -- artifacts/local/aurelian-low-precision-render/vts-validation 320 192 8 --compare-vts --validation
```

The runner saves all PNGs and SPIR-V modules, plus generated HLSL and disassembly for the VTS variants. These runs used glslang 16.3.0 and DXC 1.9.0.5347 from Vulkan SDK 1.4.350.0. The comparisons use the sum of horizontal and vertical GPU timestamps per sample. Each timing run rotated both implementations over 100 measured rounds after eight warmup rounds. The table gives first-run medians in milliseconds, with a separate repeat at the larger size.

| Blur storage | GLSL at 1024 × 576 | VTS at 1024 × 576 | GLSL at 1920 × 1088 | VTS at 1920 × 1088 | GLSL / VTS repeat |
|---|---:|---:|---:|---:|---:|
| FP16 | 0.0809 | 0.0758 | 0.2652 | 0.2458 | 0.2652 / 0.2468 |
| E4M3 FP8 | 0.0737 | 0.0696 | 0.2703 | 0.2550 | 0.2696 / 0.2550 |
| E2M1 FP4, fixed scale | 0.0655 | 0.0737 | 0.2632 | 0.2980 | 0.2632 / 0.2990 |
| E2M1 FP4, block scaled | 0.0901 | 0.0957 | 0.3287 | 0.3512 | 0.3297 / 0.3523 |

All four pairs produced zero maximum HDR difference and identical PNG hashes at both benchmark sizes and in the Vulkan validation run. All emitted SPIR-V passed validation. The NVIDIA cooperative-vector variants remain in the original benchmark, since this comparison exercises the same KHR matrix operation in both frontends.

VTS → HLSL is suitable for this effect. It reduced blur time by about 7% with FP16 storage and 6% with E4M3 storage at the larger size. GLSL won both FP4 cases, where the precision and scaling tradeoffs were the same in both implementations. The timings reflect the combination of compiler frontend and source expression shape on this GPU. A GLSL backend would need separate evidence from missing Vulkan capability coverage or a reproducible bottleneck in VTS lowering.

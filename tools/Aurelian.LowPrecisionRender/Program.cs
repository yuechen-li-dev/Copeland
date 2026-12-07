using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Aurelian.Graphics.Plants;
using Aurelian.Graphics.Vulkan.Commanding;
using Aurelian.Graphics.Vulkan.Commanding.Submit;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Graphics.Vulkan.Resources.Allocation;
using Aurelian.Graphics.Vulkan.Resources.Buffers;
using Aurelian.Graphics.Vulkan.Sync;
using Aurelian.LowPrecisionRender;
using Aurelian.NativeGraphicsM19;

if (args.Length > 0 && args[0] == "neural-material")
{
    if (args.Length is < 3 or > 4)
    {
        Console.WriteLine("Usage: Aurelian.LowPrecisionRender neural-material <output-directory> <fixture-directory> [material]");
        return 2;
    }
    RenderingNeuralTextureProof.RunLowPrecision(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]),
        args.Length == 4 ? args[3] : null);
    return 0;
}

if (args.Length == 0 || args[0] == "--help")
{
    Console.WriteLine("Usage: Aurelian.LowPrecisionRender <output-directory> [width] [height] [samples] [--validation] [--compare-vts]");
    Console.WriteLine("       Aurelian.LowPrecisionRender neural-material <output-directory> <fixture-directory> [material]");
    return args.Length == 1 && args[0] == "--help" ? 0 : 2;
}

string outputDirectory = Path.GetFullPath(args[0]);
string[] flags = args.Skip(1).Where(value => value.StartsWith("--", StringComparison.Ordinal)).ToArray();
bool validation = flags.Contains("--validation");
bool compareVts = flags.Contains("--compare-vts");
if (flags.Any(flag => flag is not ("--validation" or "--compare-vts")))
{
    throw new ArgumentException("Supported options are --validation and --compare-vts.");
}
string[] numericArgs = args.Skip(1).Where(value => !value.StartsWith("--", StringComparison.Ordinal)).ToArray();
if (numericArgs.Length > 3 || numericArgs.Any(value => !uint.TryParse(value, out _)))
{
    throw new ArgumentException("Width, height and sample count must be unsigned integers.");
}
uint width = numericArgs.Length > 0 ? uint.Parse(numericArgs[0]) : 1024;
uint height = numericArgs.Length > 1 ? uint.Parse(numericArgs[1]) : 576;
uint samples = numericArgs.Length > 2 ? uint.Parse(numericArgs[2]) : 40;
if (width is < 16 or > 4096 || height is < 16 or > 4096 || width % 16 != 0 || height % 16 != 0 ||
    (ulong)width * height > 4_194_304 || samples is < 1 or > 500)
{
    throw new ArgumentException("Use dimensions divisible by 16 and at most 4,194,304 pixels, with 1–500 samples.");
}

Directory.CreateDirectory(outputDirectory);
string shaderOutput = Directory.CreateDirectory(Path.Combine(outputDirectory, "spirv")).FullName;
var initialized = VulkanPlantInitializer.CreatePlant(new PlantId(1),
    new(EnableValidation: validation, ApplicationName: "Aurelian HDR Bloom Precision", EnableCooperativeMatrices: true)
    {
        EnableCooperativeVectorsNv = !compareVts,
    });
using var plant = initialized.Plant ?? throw new InvalidOperationException(
    string.Join(Environment.NewLine, initialized.Diagnostics.Select(item => item.Message)));
if (validation && !plant.Facts.EnabledValidationLayers.Contains("VK_LAYER_KHRONOS_validation"))
{
    throw new InvalidOperationException("Vulkan validation was requested but the Khronos layer is unavailable.");
}
var hardware = PrecisionCapabilities.Query(plant);
Console.WriteLine($"{plant.Facts.PhysicalDeviceName} | {width} × {height} | {samples} samples per variant");
Console.WriteLine($"Cooperative matrix: {plant.Facts.CooperativeMatrixDiagnostic}. Device types: {hardware}");

Mode[] candidates =
[
    new("fp32-scalar", 32, KernelKind.Scalar),
    new("fp16-scalar", 16, KernelKind.Scalar),
    new("fp16-matrix", 16, KernelKind.Matrix),
    new("fp16-vector", 16, KernelKind.Vector),
    new("fp8-packed-matrix", 8, KernelKind.Matrix),
    new("fp8-packed-scalar", 8, KernelKind.Scalar),
    new("fp8-vector", 8, KernelKind.Vector),
    new("fp4-packed-matrix", 4, KernelKind.Matrix),
    new("fp4-packed-scalar", 4, KernelKind.Scalar),
    new("fp4-scaled-matrix", 4, KernelKind.Matrix, Scaled: true),
    new("fp4-scaled-scalar", 4, KernelKind.Scalar, Scaled: true),
];
bool vectorsEnabled = plant.Facts.EnabledDeviceExtensions.Contains("VK_NV_cooperative_vector");
Mode[] modes = candidates.Where(mode => mode.Kind switch
{
    KernelKind.Vector => vectorsEnabled && (mode.Bits == 16 || hardware.CooperativeVectorNvFp8Tuple),
    KernelKind.Matrix => plant.Facts.CooperativeMatrixEnabled,
    _ => mode.Bits != 16 || plant.Facts.CooperativeMatrixEnabled || vectorsEnabled,
}).ToArray();

if (compareVts)
{
    GpuExperiment.Require(plant.Facts.CooperativeMatrixEnabled,
        $"The VTS comparison requires the FP16/FP32 cooperative-matrix tuple: {plant.Facts.CooperativeMatrixDiagnostic}.");
    modes = [candidates[0], .. modes.Where(mode => mode.Kind == KernelKind.Matrix)
        .SelectMany(mode => new[] { mode, mode with { Name = mode.Name + "-vts", Vts = true } })];
}

using var allocator = new RawVulkanMemoryAllocator(plant);
using var fences = VulkanFenceBundle.Create(plant);
using var commands = VulkanCommandBufferPool.Create(plant);
using var submitter = new VulkanCommandSubmitter(plant, commands, fences);
using var timings = GpuExperiment.CreateTimings(plant);
var frames = new VulkanFrameInFlightSet(fences.CommandListFence);

float[] taps = BloomQuality.GaussianTaps();
uint[] kernelWords = BloomQuality.BuildKernel(taps);
ulong imageBytes = (ulong)width * height * sizeof(uint);
ulong linearBytes = imageBytes * 3;
using var scene = CreateBuffer(linearBytes, "HDR scene");
using var bloom = CreateBuffer(linearBytes, "linear bloom");
using var image = CreateBuffer(imageBytes, "sRGB image");
using var kernel = CreateBuffer((ulong)kernelWords.Length * sizeof(uint), "blur weights", VulkanMemoryUsage.CpuToGpu);
GpuExperiment.Require(kernel.Write(MemoryMarshal.AsBytes(kernelWords.AsSpan())).Success, "Kernel upload failed.");
using var intermediates = new IntermediateBuffers();
using var gpu = new GpuExperiment(plant, width, height);
gpu.Initialize(2 + modes.Length * 3);

var scenePipeline = gpu.CreatePipeline(Compile("scene", "scene"));
var resolvePipeline = gpu.CreatePipeline(Compile("resolve", "resolve"));
var scenePass = gpu.CreateDispatch(scenePipeline, width / 16, height / 8, 1, 0, kernel, scene, kernel);
var resolvePass = gpu.CreateDispatch(resolvePipeline, width / 16, height / 8, 1, 0, scene, image, bloom);
var cases = new List<Case>();
foreach (var group in modes.GroupBy(mode => (mode.Bits, mode.Scaled)))
{
    (int bits, bool scaled) = group.Key;
    uint pack = 32u / (uint)bits;
    string formatName = scaled ? $"{bits}-scaled" : bits.ToString();
    ulong intermediateSize = linearBytes / pack * (scaled ? 2u : 1u);
    var seed = intermediates.Add(CreateBuffer(intermediateSize, $"extract-{formatName}"));
    var scratch = intermediates.Add(CreateBuffer(intermediateSize, $"horizontal-{formatName}"));
    var extractPipeline = gpu.CreatePipeline(Compile("extract", $"extract-{formatName}", bits, scaled: scaled));
    var extract = gpu.CreateDispatch(extractPipeline, (width / pack + 15) / 16, height / 8, 3, 0, scene, seed, kernel);
    foreach (Mode mode in group)
    {
        bool matrix = mode.Kind == KernelKind.Matrix;
        bool vector = mode.Kind == KernelKind.Vector;
        byte[] spirv = mode.Vts
            ? VtsBloomCompiler.Compile(shaderOutput, mode)
            : Compile(vector ? "blur-vector" : "blur", mode.Name, bits, matrix, scaled);
        var pipe = gpu.CreatePipeline(spirv, matrix);
        AurelianVulkanBuffer weights = kernel;
        if (vector)
        {
            byte[] vectorKernel = BloomQuality.BuildVectorKernel(plant, taps, bits);
            weights = intermediates.Add(CreateBuffer((ulong)vectorKernel.Length, mode.Name + "-kernel", VulkanMemoryUsage.CpuToGpu));
            GpuExperiment.Require(weights.Write(vectorKernel).Success, "Vector kernel upload failed.");
        }
        uint horizontalX = mode.Kind switch
        {
            KernelKind.Matrix => width / 16,
            KernelKind.Vector => (width / 16 + 7) / 8,
            _ => (width / pack + 15) / 16,
        };
        uint horizontalY = mode.Kind switch
        {
            KernelKind.Matrix => height / 16,
            KernelKind.Vector => height / 4,
            _ => height / 8,
        };
        uint verticalX = vector ? (height / 16 + 7) / 8 : width / 16;
        uint verticalY = vector ? width / 4 : horizontalY;
        var horizontal = gpu.CreateDispatch(pipe, horizontalX, horizontalY, 3, 0, seed, scratch, weights);
        var vertical = gpu.CreateDispatch(pipe, verticalX, verticalY, 3, 1, scratch, bloom, weights);
        cases.Add(new(mode, [scenePass, extract, horizontal, vertical, resolvePass], []));
    }
}

int sequence = 0;
for (int round = -8; round < samples; ++round)
{
    // Rotate the first variant each round to reduce clock and ordering bias.
    for (int offset = 0; offset < cases.Count; ++offset)
    {
        Case item = cases[(offset + round + 8) % cases.Count];
        double[] times = gpu.Execute(commands, submitter, timings, item.Dispatches, sequence++);
        if (round >= 0)
        {
            item.Samples.Add(times);
        }
    }
}

gpu.Execute(commands, submitter, timings, cases[0].Dispatches, sequence++);
float[] hdr = Vulkan3DQualificationReadback.ReadBuffer(plant, frames, scene);
float[] reference = Vulkan3DQualificationReadback.ReadBuffer(plant, frames, bloom);
byte[] referenceImage = Vulkan3DQualificationReadback.ReadBuffer<byte>(plant, frames, image);
double cpuCheck = BloomQuality.CheckReference(hdr, reference, taps, (int)width, (int)height);
Console.WriteLine($"FP32 GPU vs CPU reference maximum HDR error: {cpuCheck:G5}");

var results = new List<object>();
(Case Case, float[] Bloom, byte[] Image)? glslControl = null;
foreach (Case item in cases)
{
    gpu.Execute(commands, submitter, timings, item.Dispatches, sequence++);
    float[] output = Vulkan3DQualificationReadback.ReadBuffer(plant, frames, bloom);
    byte[] rgba = Vulkan3DQualificationReadback.ReadBuffer<byte>(plant, frames, image);
    var quality = BloomQuality.Measure(reference, output, referenceImage, rgba);
    BloomQuality.Metrics? deltaFromGlsl = null;
    double? medianBlurDeltaFromGlsl = null;
    double[] blurTimes = item.Samples.Select(times => times[2] + times[3]).ToArray();
    if (item.Mode.Vts)
    {
        var control = glslControl ?? throw new InvalidOperationException($"Missing GLSL control for {item.Mode.Name}.");
        GpuExperiment.Require(control.Case.Mode.Name + "-vts" == item.Mode.Name,
            $"Unexpected GLSL control {control.Case.Mode.Name} for {item.Mode.Name}.");
        deltaFromGlsl = BloomQuality.Measure(control.Bloom, output, control.Image, rgba);
        medianBlurDeltaFromGlsl = Percentile(blurTimes.Zip(control.Case.Samples,
            (vtsTime, glslTimes) => vtsTime - glslTimes[2] - glslTimes[3]), 0.50);
        GpuExperiment.Require(deltaFromGlsl.RelativeHdrRmse <= 0.00001 && deltaFromGlsl.MaxSrgbCodeError <= 1,
            $"{item.Mode.Name} diverged from GLSL: {deltaFromGlsl}.");
        Console.WriteLine($"{item.Mode.Name} vs GLSL | max HDR delta {deltaFromGlsl.MaxHdrError:G5} | " +
            $"max sRGB delta {deltaFromGlsl.MaxSrgbCodeError}");
        glslControl = null;
    }
    else if (compareVts && item.Mode.Kind == KernelKind.Matrix)
    {
        glslControl = (item, output, rgba);
    }
    if (item.Mode.Bits >= 16)
    {
        GpuExperiment.Require(quality.RelativeHdrRmse < 0.005, $"{item.Mode.Name} diverged from the FP32 reference.");
    }
    PngWriter.Write(Path.Combine(outputDirectory, item.Mode.Name + ".png"), (int)width, (int)height, rgba);
    double[] bloomTimes = item.Samples.Select(times => times[1] + times[2] + times[3]).ToArray();
    double[] frameTimes = item.Samples.Select(times => times[5]).ToArray();
    double bloomMedian = Percentile(bloomTimes, 0.50);
    Console.WriteLine($"{item.Mode.Name,-19} {bloomMedian,6:F3} ms bloom | " +
        $"{quality.RelativeHdrRmse,8:P2} relative HDR RMSE | max sRGB error {quality.MaxSrgbCodeError}");
    results.Add(new
    {
        item.Mode.Name,
        ShaderPath = item.Mode.Vts ? "VTS -> HLSL -> DXC SPIR-V" : "GLSL -> glslang SPIR-V",
        SampleFormatBits = item.Mode.Bits,
        StoredBitsPerSample = item.Mode.Bits * (item.Mode.Scaled ? 2 : 1),
        Arithmetic = item.Mode.Kind switch
        {
            KernelKind.Matrix => "FP16 cooperative matrix / FP32 accumulation",
            KernelKind.Vector => $"NV cooperative vector FP{item.Mode.Bits} operands / FP16 result",
            _ => item.Mode.Bits == 16 ? "FP16 scalar FMA" : "FP32 scalar FMA",
        },
        IntermediateBytes = 2 * linearBytes * (uint)item.Mode.Bits / 32 * (item.Mode.Scaled ? 2u : 1u),
        MedianStageMs = new
        {
            Scene = MedianStage(0),
            Extract = MedianStage(1),
            Horizontal = MedianStage(2),
            Vertical = MedianStage(3),
            Resolve = MedianStage(4),
        },
        MedianBloomMs = bloomMedian,
        MedianBlurMs = Percentile(blurTimes, 0.50),
        MedianPairedBlurDeltaFromGlslMs = medianBlurDeltaFromGlsl,
        P10BloomMs = Percentile(bloomTimes, 0.10),
        P90BloomMs = Percentile(bloomTimes, 0.90),
        MedianFrameMs = Percentile(frameTimes, 0.50),
        Quality = quality,
        DeltaFromGlsl = deltaFromGlsl,
    });

    double MedianStage(int stage) => Percentile(item.Samples.Select(times => times[stage]), 0.50);
}

File.WriteAllText(Path.Combine(outputDirectory, "report.json"), JsonSerializer.Serialize(new
{
    Device = plant.Facts.PhysicalDeviceName,
    plant.Facts.ApiVersion,
    plant.Facts.DriverVersion,
    plant.Facts.CooperativeMatrixDiagnostic,
    plant.Facts.EnabledValidationLayers,
    plant.Facts.EnabledDeviceExtensions,
    Hardware = hardware,
    Width = width,
    Height = height,
    Samples = samples,
    WarmupRounds = 8,
    CpuReferenceMaxHdrError = cpuCheck,
    Results = results,
}, new JsonSerializerOptions { WriteIndented = true }));
return 0;

AurelianVulkanBuffer CreateBuffer(ulong bytes, string name, VulkanMemoryUsage memory = VulkanMemoryUsage.GpuOnly)
{
    var result = VulkanBufferFactory.Create(plant, allocator, new(plant.Context.Id, bytes,
        VulkanBufferUsage.Storage | VulkanBufferUsage.TransferSource, memory, name,
        MapOnCreate: memory == VulkanMemoryUsage.CpuToGpu));
    return result.Buffer ?? throw new InvalidOperationException(string.Join(Environment.NewLine,
        result.Diagnostics.Select(item => item.Message)));
}

byte[] Compile(string source, string name, int bits = 32, bool tensor = false, bool scaled = false)
{
    string shaderDirectory = Path.Combine(AppContext.BaseDirectory, "Shaders");
    string filename = Path.Combine(shaderOutput, name + ".spv");
    string? sdk = Environment.GetEnvironmentVariable("VULKAN_SDK");
    string compilerName = OperatingSystem.IsWindows() ? "glslang.exe" : "glslang";
    string compiler = sdk is null ? compilerName : Path.Combine(sdk, "Bin", compilerName);
    if (!File.Exists(compiler))
    {
        compiler = compilerName;
    }
    var start = new ProcessStartInfo(compiler) { UseShellExecute = false };
    foreach (string argument in new[] { "-V", "--target-env", "vulkan1.3", $"-I{shaderDirectory}", $"-DFORMAT={bits}" })
    {
        start.ArgumentList.Add(argument);
    }
    if (tensor)
    {
        start.ArgumentList.Add("-DTENSOR");
    }
    if (scaled)
    {
        start.ArgumentList.Add("-DBLOCK_SCALE");
    }
    start.ArgumentList.Add(Path.Combine(shaderDirectory, source + ".comp"));
    start.ArgumentList.Add("-o");
    start.ArgumentList.Add(filename);
    using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start glslang.");
    process.WaitForExit();
    GpuExperiment.Require(process.ExitCode == 0, $"Shader compilation failed for {name}.");
    return File.ReadAllBytes(filename);
}

static double Percentile(IEnumerable<double> values, double fraction)
{
    double[] ordered = values.Order().ToArray();
    double position = fraction * (ordered.Length - 1);
    int lower = (int)position;
    int upper = (int)Math.Ceiling(position);
    return ordered[lower] + (position - lower) * (ordered[upper] - ordered[lower]);
}

internal enum KernelKind { Scalar, Matrix, Vector }
internal sealed record Mode(string Name, int Bits, KernelKind Kind, bool Scaled = false, bool Vts = false);
internal sealed record Case(Mode Mode, GpuExperiment.Dispatch[] Dispatches, List<double[]> Samples);

internal sealed class IntermediateBuffers : IDisposable
{
    private readonly List<AurelianVulkanBuffer> buffers = [];

    public AurelianVulkanBuffer Add(AurelianVulkanBuffer buffer)
    {
        buffers.Add(buffer);
        return buffer;
    }

    public void Dispose()
    {
        foreach (var buffer in buffers)
        {
            buffer.Dispose();
        }
    }
}

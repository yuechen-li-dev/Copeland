namespace Aurelian.Graphics.Vulkan.Device;

public sealed record VulkanPlantOptions(
    bool EnableValidation = true,
    bool RequireTimelineSemaphores = true,
    string ApplicationName = "Aurelian",
    string EngineName = "Aurelian",
    bool EnablePresentation = false,
    IReadOnlyList<string>? RequiredPresentationInstanceExtensions = null,
    bool EnableRayQueries = false,
    bool EnableCooperativeMatrices = false,
    bool EnableCalibratedTimestamps = false)
{
    public Action<string, double>? StartupPhaseCompleted { get; init; }
    public bool EnableCooperativeVectorsNv { get; init; }
}

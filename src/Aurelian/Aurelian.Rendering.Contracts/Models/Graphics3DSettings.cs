using System.Numerics;

namespace Aurelian.Rendering.Contracts.Models;

/// <summary>Scene lighting and output policy. Colors and intensities are linear; exposure is a multiplier.</summary>
public enum AntiAliasing3D
{
    None,
    Temporal,
}

/// <summary>Fixed internal raster resolution relative to the display target.</summary>
public enum RenderScale3D
{
    Native,
    TwoThirds,
    Half,
}

public enum SurfaceDebugView3D
{
    Shaded,
    AmbientOcclusion,
}

public enum GlossyReflectionMode3D
{
    Off,
    /// <summary>One unfiltered GGX sample per glossy pixel.</summary>
    Raw,
    /// <summary>Reconstruct one GGX sample per glossy pixel each frame.</summary>
    FullResolution,
    /// <summary>Rotate one GGX sample through each 2x2 group and reconstruct at display resolution.</summary>
    HalfResolution,
}

/// <summary>Experimental direct-light diffuse lobes. Indirect irradiance retains its existing model.</summary>
public enum DirectDiffuseModel3D
{
    Lambert,
    Burley,
    Frostbite,
    Eon,
    /// <summary>Experimental colored path closure; base color means single-bounce reflectance.</summary>
    PathDiffuse,
}

public sealed record Graphics3DSettings
{
    public static Graphics3DSettings Default { get; } = new();
    public static Graphics3DSettings Basic { get; } = new()
    {
        SolidPbr = false,
        Shadows = false,
        ToneMapping = false,
        AntiAliasing = AntiAliasing3D.None,
        BloomIntensity = 0,
        DirectDiffuseModel = DirectDiffuseModel3D.Lambert,
    };

    public AntiAliasing3D AntiAliasing { get; init; } = AntiAliasing3D.Temporal;
    public float TemporalHistoryWeight { get; init; } = .875f;
    /// <summary>Integrate subpixel silhouettes over a static resident background at native resolution.
    /// Additional opaque model batches require stable temporal identities and vertex correspondence.
    /// Reset temporal history when changing lighting or other inputs outside these settings.</summary>
    public bool StabilizeStaticCoverage { get; init; }
    public float BloomIntensity { get; init; } = .08f;
    public float BloomThreshold { get; init; } = 1;
    public float BloomKnee { get; init; } = .5f;
    /// <summary>When set, use ocular scattering for the HDR optical pass.</summary>
    public OcularGlare3D? OcularGlare { get; init; }
    public float AmbientOcclusionStrength { get; init; }
    public float AmbientOcclusionRadius { get; init; } = .8f;
    public SurfaceDebugView3D SurfaceDebugView { get; init; }
    public DirectDiffuseModel3D DirectDiffuseModel { get; init; } = DirectDiffuseModel3D.PathDiffuse;
    public float EnvironmentIntensity { get; init; } = 1;
    /// <summary>Trace the sharp specular lobe of opaque resident surfaces on a ray-query device.</summary>
    public bool SharpReflections { get; init; }
    /// <summary>Sample glossy GGX reflections on the retained ray-query path. Raw exposes one sample for qualification.</summary>
    public GlossyReflectionMode3D GlossyReflections { get; init; }
    /// <summary>Use fresh runtime diffuse probe observations to guide GGX sampling toward bright emissive geometry.</summary>
    public bool GuideGlossyReflectionsWithProbes { get; init; }
    /// <summary>Use current visibility to shorten hardware reflection rays. Useful when reflections see deep geometry layers.</summary>
    public bool ScreenSpaceReflectionBounds { get; init; }
    public bool LocalLightCulling { get; init; } = true;
    public int LocalShadowBudget { get; init; } = 2;
    public bool SolidPbr { get; init; } = true;
    public bool Shadows { get; init; } = true;
    public bool ToneMapping { get; init; } = true;
    /// <summary>Experimental blend toward luminance-based filmic mapping. Zero retains the existing curve.</summary>
    public float ToneMapColorRetention { get; init; }
    /// <summary>Opt-in soft compression toward neutral before display encoding, reducing hard channel clipping.</summary>
    public bool ToneMapGamutCompression { get; init; }
    public Vector3 SunDirection { get; init; } = Vector3.Normalize(new Vector3(.65f, .75f, -.45f));
    public Vector3 SunColor { get; init; } = new(1, .91f, .78f);
    public float SunIntensity { get; init; } = 3.5f;
    public Vector3 SkyAmbient { get; init; } = new(.22f, .30f, .43f);
    public Vector3 GroundAmbient { get; init; } = new(.07f, .055f, .04f);
    public float Exposure { get; init; } = 1;
    /// <summary>Optional adaptive gain before display mapping. Exposure remains the manual gain when this is null.</summary>
    public EyeExposure3D? EyeExposure { get; init; }
    public float SolidRoughness { get; init; } = .65f;
    public float SolidMetallic { get; init; }
    public float ShadowRadius { get; init; } = 24;
    public float ShadowBias { get; init; } = .0008f;
    public float ShadowDistance { get; init; } = 100;
    /// <summary>Minimum vertical field of view in radians for perspective cascade fits.
    /// Set to the widest lens of a moving camera to keep shadow texels stable during zoom.</summary>
    public float ShadowFitVerticalFov { get; init; }
    public float ShadowCasterPadding { get; init; } = 30;
    public float ShadowWorldBias { get; init; } = .015f;
    public HeightFog3D Fog { get; init; } = new();
    public VolumetricLighting3D Volumetrics { get; init; } = new();
    public float RefractionTraceDistance { get; init; } = 64;

    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Fog);
        Fog.Validate();
        ArgumentNullException.ThrowIfNull(Volumetrics);
        Volumetrics.Validate();
        EyeExposure?.Validate();
        OcularGlare?.Validate();
        if (!Enum.IsDefined(AntiAliasing) || !Enum.IsDefined(SurfaceDebugView) || !Enum.IsDefined(DirectDiffuseModel)
            || !Enum.IsDefined(GlossyReflections)
            || !Range(TemporalHistoryWeight, 0, .95f) || !Range(BloomIntensity, 0, 1)
            || !Range(AmbientOcclusionStrength, 0, 2) || !Range(AmbientOcclusionRadius, .01f, 10)
            || !Range(EnvironmentIntensity, 0, 100)
            || !Range(RefractionTraceDistance, 1, 1000)
            || LocalShadowBudget is < 0 or > 256
            || !Range(BloomThreshold, 0, 10000) || !Range(BloomKnee, 0, 10000)
            || !Finite(SunDirection) || !float.IsFinite(SunDirection.LengthSquared()) || SunDirection.LengthSquared() < .000001f
            || !Color(SunColor) || !Color(SkyAmbient) || !Color(GroundAmbient)
            || !Range(SunIntensity, 0, 100_000) || !Range(Exposure, .001f, 1_000)
            || !Range(ToneMapColorRetention, 0, 1)
            || !Range(SolidRoughness, .045f, 1) || !Range(SolidMetallic, 0, 1)
            || !Range(ShadowDistance, 1, 10000) || !Range(ShadowCasterPadding, 1, 1000)
            || !Range(ShadowFitVerticalFov, 0, MathF.PI - .01f)
            || !Range(ShadowWorldBias, 0, 1) || !Range(ShadowRadius, 1, 1_000) || !Range(ShadowBias, 0, .05f))
        {
            throw new ArgumentOutOfRangeException(nameof(Graphics3DSettings), "Lighting, exposure and shadow settings must be finite and within their supported ranges.");
        }
    }

    private static bool Range(float value, float minimum, float maximum) => float.IsFinite(value) && value >= minimum && value <= maximum;
    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    private static bool Color(Vector3 value) => Finite(value) && value.X >= 0 && value.Y >= 0 && value.Z >= 0;
}

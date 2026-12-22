import { PackAnisotropy } from "./OpenPbrAnisotropy3D";
import { SurfaceMaterial, SurfaceData, EvaluateSurfaceMaterial, EvaluateSurfaceSamples } from "./SurfaceMaterial3D";
import { TemporalProjection } from "./TemporalGeometry";
import { Unit, Sub3, ShadowVisibility, Dot3, Scale3, Mul3, DirectLight, HemisphereLight, Add3, Cross3, LimitRadiance } from "./Lighting3D";

@space(world.position)
type WorldPosition3 = float3;
@space(clip.position)
type ClipPosition4 = float4;

@material
@binding(0)
record StaticModelMaterial {
    clipX: float4;
    clipY: float4;
    clipZ: float4;
    clipW: float4;
    eye: float4;
    baseColor: float4;
    factors: float4;
    emissiveAlpha: float4;
    flags: float4;
    wind: float4;
    previousWind: float4;
    landscape: float4;
    // RGB diffusion weight, world-space support radius. Shared lighting owns ambient radiance.
    subsurfaceProfile: float4;
    shadowX: float4;
    shadowY: float4;
    shadowZ: float4;
    shadowW: float4;
    shadowParameters: float4;
    previousX: float4;
    previousY: float4;
    previousZ: float4;
    previousW: float4;
    sheen: float4;
    anisotropy: float4;
}

stream VertexInput {
    @location(5) previousPosition: WorldPosition3;
    @location(0) position: WorldPosition3;
    @location(1) normal: float3;
    @location(2) color: float4;
    @location(3) uv: float2;
    @location(4) tangent: float4;
}

stream MaterialResources {
    @binding(0) material: StaticModelMaterial;
}
stream ModelResources {
    @binding(1) baseMap: Texture2D<float4>;
    @binding(2) baseSampler: Sampler;
    @binding(3) metalMap: Texture2D<float4>;
    @binding(4) metalSampler: Sampler;
    @binding(5) normalMap: Texture2D<float4>;
    @binding(6) normalSampler: Sampler;
    @binding(7) occlusionMap: Texture2D<float4>;
    @binding(8) occlusionSampler: Sampler;
    @binding(9) emissiveMap: Texture2D<float4>;
    @binding(10) emissiveSampler: Sampler;
}

stream ModelVaryings {
    @builtin(position) position: ClipPosition4;
    @location(0) world: float3;
    @location(1) normal: float3;
    @location(2) color: float4;
    @location(3) uv: float2;
    @location(4) tangent: float4;
    @location(5) currentClip: float4;
    @location(6) previousClip: float4;
}
stream PixelBuiltins { @builtin(front_face) frontFace: bool; }
stream ModelOutput {
    @target(0) color: float4;
    @target(1) motion: float4;
    @target(2) normal: float4;
    @target(3) emission: float4;
    @target(4) subsurface: float4;
    @target(5) sheen: float4;
    @target(6) anisotropy: u32;
}

function Row(row: float4, p: WorldPosition3): f32 {
    return row.x * p.x + row.y * p.y + row.z * p.z + row.w;
}
@vertex
function VertexMain(input: VertexInput, uniforms: MaterialResources): ModelVaryings {
    return {
        position: float4(Row(uniforms.material.clipX, input.position), Row(uniforms.material.clipY, input.position),
            Row(uniforms.material.clipZ, input.position), Row(uniforms.material.clipW, input.position)),
        currentClip: float4(Row(uniforms.material.clipX, input.position), Row(uniforms.material.clipY, input.position),
            Row(uniforms.material.clipZ, input.position), Row(uniforms.material.clipW, input.position)),
        previousClip: float4(Row(uniforms.material.previousX, input.previousPosition), Row(uniforms.material.previousY, input.previousPosition),
            Row(uniforms.material.previousZ, input.previousPosition), Row(uniforms.material.previousW, input.previousPosition)),
        world: float3(input.position.x, input.position.y, input.position.z),
        normal: input.normal,
        color: input.color,
        uv: input.uv,
        tangent: input.tangent,
    };
}

function BlendMap(first: float4, second: float4, t: f32): float4 {
    return float4(first.x + (second.x - first.x) * t, first.y + (second.y - first.y) * t,
        first.z + (second.z - first.z) * t, first.w + (second.w - first.w) * t);
}

// Both albedos are sampled through sRGB views. Blend normals in the same
// tangent basis and let the surface evaluator normalize the filtered result.
function TerrainSurface(input: ModelVaryings, material: SurfaceMaterial, maps: ModelResources, front: bool): SurfaceData {
    if (!front && material.flags.z < 0.5) { Discard(); }
    let cover: f32 = Clamp(input.color.w, 0.0, 1.0);
    let ground: float4 = Sample(maps.baseMap, maps.baseSampler, input.uv);
    let leaves: float4 = Sample(maps.emissiveMap, maps.emissiveSampler, input.uv);
    let color: float4 = BlendMap(ground, leaves, cover) * input.color * material.baseColor;
    let normal: float4 = BlendMap(Sample(maps.normalMap, maps.normalSampler, input.uv),
        Sample(maps.occlusionMap, maps.occlusionSampler, input.uv), cover);
    let pairs: float4 = Sample(maps.metalMap, maps.metalSampler, input.uv);
    let rough: f32 = pairs.y + (pairs.w - pairs.y) * cover;
    let ao: f32 = pairs.x + (pairs.z - pairs.x) * cover;
    return EvaluateSurfaceSamples(input.normal, input.tangent, front, material,
        float4(color.x, color.y, color.z, 1.0), float4(0.0, 0.0, 0.0, 0.0), normal,
        float4(0.0, rough, 0.0, 1.0), float4(ao, ao, ao, 1.0));
}

function ModelSurface(input: ModelVaryings, uniforms: MaterialResources, resources: ModelResources, front: bool): SurfaceData {
    let material: SurfaceMaterial = { baseColor: uniforms.material.baseColor, factors: uniforms.material.factors,
        emissiveAlpha: uniforms.material.emissiveAlpha, flags: uniforms.material.flags,
        subsurfaceProfile: uniforms.material.subsurfaceProfile };
    if (uniforms.material.landscape.y > 0.5) {
        return TerrainSurface(input, material, resources, front);
    }
    return EvaluateSurfaceMaterial(input.normal, input.color, input.uv, input.tangent, front, material,
        resources.baseMap, resources.baseSampler, resources.metalMap, resources.metalSampler,
        resources.normalMap, resources.normalSampler, resources.occlusionMap, resources.occlusionSampler,
        resources.emissiveMap, resources.emissiveSampler);
}

@pixel
function PixelMain(input: ModelVaryings, uniforms: MaterialResources, resources: ModelResources, builtins: PixelBuiltins): ModelOutput {
    let surface: SurfaceData = ModelSurface(input, uniforms, resources, builtins.frontFace);
    return { color: surface.color, motion: TemporalProjection(input.currentClip, input.previousClip),
        normal: surface.normal, emission: surface.emission, subsurface: surface.subsurface, sheen: uniforms.material.sheen,
        anisotropy: PackAnisotropy(surface.normal, input.tangent, uniforms.material.anisotropy) };
}

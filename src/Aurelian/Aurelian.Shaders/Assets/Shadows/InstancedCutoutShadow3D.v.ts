import { BendFoliage } from "./FoliageWind3D";

@space(clip.position)
type ClipPosition4 = float4;

@material
@binding(0)
record CutoutMaterial {
    clipX: float4;
    clipY: float4;
    clipZ: float4;
    clipW: float4;
    coverage: float4;
    wind: float4;
}
stream Uniforms { @binding(0) shadow: CutoutMaterial; }
stream Maps {
    @binding(1) baseMap: Texture2D<float4>;
    @binding(2) baseSampler: Sampler;
}
stream ShadowInput {
    @location(0) position: float3;
    @location(2) color: float4;
    @location(3) uv: float2;
    @location(5) worldX: float4;
    @location(6) worldY: float4;
    @location(7) worldZ: float4;
}
stream ShadowVaryings {
    @builtin(position) position: ClipPosition4;
    @location(0) uv: float2;
    @location(1) alpha: f32;
}
stream PixelBuiltins { @builtin(front_face) frontFace: bool; }
stream ShadowOutput { @target(0) color: float4; }

function ShadowRow(row: float4, p: float3): f32 {
    return row.x * p.x + row.y * p.y + row.z * p.z + row.w;
}

@vertex
function VertexMain(input: ShadowInput, uniforms: Uniforms): ShadowVaryings {
    let rest: float3 = float3(ShadowRow(input.worldX, input.position),
        ShadowRow(input.worldY, input.position), ShadowRow(input.worldZ, input.position));
    let world: float3 = BendFoliage(rest, input.worldY.w, uniforms.shadow.wind, uniforms.shadow.coverage.w);
    return {
        position: float4(ShadowRow(uniforms.shadow.clipX, world), ShadowRow(uniforms.shadow.clipY, world),
            ShadowRow(uniforms.shadow.clipZ, world), ShadowRow(uniforms.shadow.clipW, world)),
        uv: input.uv,
        alpha: input.color.w
    };
}

@pixel
function PixelMain(input: ShadowVaryings, uniforms: Uniforms, maps: Maps, builtins: PixelBuiltins): ShadowOutput {
    let sample: float4 = Sample(maps.baseMap, maps.baseSampler, input.uv);
    let coverage: float4 = uniforms.shadow.coverage;
    if (!builtins.frontFace && coverage.z < 0.5) { Discard(); }
    if (sample.w * coverage.x * input.alpha < coverage.y) { Discard(); }
    return { color: float4(input.position.z, input.position.z, input.position.z, 1.0) };
}

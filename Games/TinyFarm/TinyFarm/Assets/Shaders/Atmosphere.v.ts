@material
@binding(2)
record SurfaceMaterial {
    tint: float4;
    roughness: f32;
}

stream VertexInput {
    @location(0)
    position: float3;
    @location(1)
    uv: float2;
}

stream FieldVaryings {
    @builtin(position)
    position: float4;
    @location(0)
    uv: float2;
}

stream FieldPixelInput {
    @location(0)
    uv: float2;
}

stream FieldOutput {
    @target(0)
    color: float4;
}

stream FieldResources {
    @binding(0)
    sourceTexture: Texture2D<float4>;
    @binding(1)
    linearSampler: Sampler;
    @binding(2)
    material: SurfaceMaterial;
}

@vertex
function VertexMain(input: VertexInput): FieldVaryings {
    return {
        position: float4(input.position, 1.0),
        uv: input.uv,
    };
}

@pixel
function PixelMain(input: FieldPixelInput, resources: FieldResources): FieldOutput {
    // Procedural brush atlas, one unit of UV per brush with a gutter between.
    // Geometry moves in world space. Material colors remain reusable across frames.
    let ink: float4 = Sample(resources.sourceTexture, resources.linearSampler, float2(0.5, 0.5)) * resources.material.tint;
    let u: f32 = input.uv.x;
    let v: f32 = input.uv.y;
    let y: f32 = v * 2.0 - 1.0;
    if (u > 9.0) {
        let leafX: f32 = (u - 10.5) * 2.0;
        let leafY: f32 = y + leafX * 0.47;
        let leaf: f32 = Clamp(4.0 - leafX * leafX * 4.2 - leafY * leafY * 6.8, 0.0, 1.0);
        return { color: float4(ink.x, ink.y, ink.z, ink.w * leaf) };
    }
    if (u > 7.0) {
        let drift: f32 = u - 8.0;
        let broad: f32 = Sin(drift * 17.0 + v * 7.0 + Sin(v * 21.0) * 1.1)
            * Sin(v * 29.0 - drift * 9.0 + Sin(drift * 21.0));
        let dapple: f32 = Sin(drift * 103.0 + Sin(v * 87.0) * 1.9)
            * Sin(v * 93.0 + Sin(drift * 166.0) * 2.1);
        let shade: f32 = Clamp(broad * 1.6 + dapple * 0.27 - 0.17, 0.0, 1.0);
        return { color: float4(ink.x, ink.y, ink.z, ink.w * shade) };
    }
    if (u > 5.0) {
        let rain: f32 = (u - 6.5 + y * 0.29) * 6.2;
        let streak: f32 = Clamp(1.0 - rain * rain - y * y, 0.0, 1.0);
        return { color: float4(ink.x, ink.y, ink.z, ink.w * streak) };
    }
    if (u > 3.0) {
        let beam: f32 = u - 4.0 - v * 0.40;
        let band: f32 = Clamp(1.0 - (beam - 0.3) * (beam - 0.3) * 12.0, 0.0, 1.0);
        let dust: f32 = 0.56 + 0.22 * Sin(beam * 53.0) + 0.14 * Sin(beam * 128.0) + 0.08 * Sin(beam * 233.0);
        return { color: float4(ink.x, ink.y, ink.z, ink.w * band * band * dust * (1.0 - v)) };
    }
    if (u > 1.0) {
        let x: f32 = (u - 2.5) * 2.0;
        let rim: f32 = Clamp((x * x + y * y) * 0.65, 0.0, 1.0);
        return { color: float4(ink.x, ink.y, ink.z, ink.w * rim * rim) };
    }
    let x: f32 = u * 2.0 - 1.0;
    let radius: f32 = Clamp(1.0 - x * x - y * y, 0.0, 1.0);
    return { color: float4(ink.x, ink.y, ink.z, ink.w * radius * radius * radius) };
}

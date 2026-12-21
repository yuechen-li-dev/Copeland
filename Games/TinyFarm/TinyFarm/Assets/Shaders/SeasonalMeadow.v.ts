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
    // Each channel selects a season. Reuse the brush detail and original road
    // footprint of the terrain bake. Dirt is redder than the yellow-green turf.
    let season: float4 = resources.material.tint;
    // The second UV band carries the square over the grass, with irregular mossy margins.
    if (input.uv.x > 1.5) {
        let u: f32 = input.uv.x - 2.0;
        let v: f32 = input.uv.y;
        let stone: float4 = Sample(resources.sourceTexture, resources.linearSampler, float2(u, v));
        let moss: f32 = Sin(u * 86.0 + v * 42.0) * Sin(v * 81.0 - u * 32.0);
        let edgeX: f32 = Clamp(u * (1.0 - u) * 14.0 + moss * 0.13 - 0.12, 0.0, 1.0);
        let edgeY: f32 = Clamp(v * (1.0 - v) * 8.4 + moss * 0.13 - 0.12, 0.0, 1.0);
        let bare: f32 = 1.0 - season.w * 0.52;
        let tone: f32 = stone.y * 0.12;
        return {
            color: float4((stone.x * 0.71 + tone) * bare + season.w * 0.28,
                (stone.y * 0.69 + tone) * bare + season.w * 0.32,
                (stone.z * 0.83 + tone) * bare + season.w * 0.41,
                edgeX * edgeY * 0.95),
        };
    }
    let source: float4 = Sample(resources.sourceTexture, resources.linearSampler, input.uv);
    let turf: f32 = Clamp((source.y - source.x + 0.068) * 10.0, 0.0, 1.0);
    let slope: f32 = Sin(input.uv.x * 31.0 + Sin(input.uv.y * 19.0) * 2.4)
        * Sin(input.uv.y * 43.0 + input.uv.x * 16.0);
    let grain: f32 = Sin(input.uv.x * 943.0 + Sin(input.uv.y * 720.0) * 5.0)
        * Sin(input.uv.y * 1121.0 + Sin(input.uv.x * 657.0) * 4.0);
    let value: f32 = source.y * 0.78 + source.x * 0.22;
    let sun: f32 = Clamp((value - 0.105) * 2.4 + slope * 0.12 + grain * 0.023, 0.0, 1.0);
    let red: f32 = season.x * (0.041 + 0.43 * sun + 0.038 * slope)
        + season.y * (0.012 + 0.27 * sun + 0.026 * slope)
        + season.z * (0.205 + 0.60 * sun + 0.075 * slope)
        + season.w * (0.47 + 0.46 * sun + 0.052 * slope);
    let green: f32 = season.x * (0.194 + 0.51 * sun + 0.028 * slope)
        + season.y * (0.112 + 0.49 * sun + 0.048 * slope)
        + season.z * (0.071 + 0.37 * sun + 0.036 * slope)
        + season.w * (0.57 + 0.39 * sun + 0.042 * slope);
    let blue: f32 = season.x * (0.076 + 0.026 * sun)
        + season.y * (0.068 + 0.025 * sun + 0.008 * slope)
        + season.z * (0.043 + 0.032 * sun)
        + season.w * (0.77 + 0.25 * sun + 0.02 * slope);
    let earth: f32 = (1.0 - turf) * (1.0 - season.w * 0.55);
    let frost: f32 = (1.0 - turf) * season.w;
    return {
        color: float4(source.x * 1.18 * earth + frost * 0.26 + red * turf,
            source.y * 1.03 * earth + frost * 0.27 + green * turf,
            source.z * 1.26 * earth + frost * 0.34 + blue * turf, source.w),
    };
}

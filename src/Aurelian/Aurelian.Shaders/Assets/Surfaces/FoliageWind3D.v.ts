// Same world-space gust field in the camera, previous pose and shadow passes.
// Wind.xy is a direction scaled by strength, z is time, w is bend per metre.
export function BendFoliage(point: float3, rootY: f32, wind: float4, limit: f32): float3 {
    if (wind.w <= 0.0) { return point; }
    let height: f32 = Max(point.y - rootY, 0.0);
    let along: f32 = point.x * wind.x + point.z * wind.y;
    let gust: f32 = Sin(along * 1.31 - wind.z * 2.3 + point.z * 0.51);
    let ripple: f32 = Sin(along * 4.6 - wind.z * 4.9 + point.y * 1.7);
    let bend: f32 = Min(height * wind.w, limit) * (0.35 + 0.48 * gust + 0.17 * ripple);
    return float3(point.x + bend * wind.x, point.y, point.z + bend * wind.y);
}

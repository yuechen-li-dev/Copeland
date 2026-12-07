import { Bits, WordSamples, BlockScaled } from "./BloomFormat";

function EncodeE4M3(value: f32): u32 {
    let clamped = Clamp(value, 0.0, 448.0);
    if (clamped < 0.015625) {
        return U32(RoundEven(clamped * 512.0));
    }
    let exponent = Floor(Log2(clamped)) + 7.0;
    let significand = RoundEven(clamped * Exp2(10.0 - exponent));
    return U32(exponent) * 8 + U32(significand) - 8;
}

function DecodeE4M3(code: u32): f32 {
    let exponent = code >> 3;
    let mantissa = code & 7;
    if (exponent == 0) {
        return Convert<f32>(mantissa) * 0.001953125;
    }
    return Convert<f32>(mantissa + 8) * Exp2(Convert<f32>(exponent) - 10.0);
}

function EncodeE2M1(value: f32): u32 {
    if (value <= 0.25) { return 0; }
    if (value < 0.75) { return 1; }
    if (value <= 1.25) { return 2; }
    if (value < 1.75) { return 3; }
    if (value <= 2.5) { return 4; }
    if (value < 3.5) { return 5; }
    if (value <= 5.0) { return 6; }
    return 7;
}

function DecodeE2M1(code: u32): f32 {
    let values: Array<f32, 8> = [0.0, 0.5, 1.0, 1.5, 2.0, 3.0, 4.0, 6.0];
    return values[code];
}

export function ReadBloomSample(readonly data: StorageBuffer<u32>, index: u32): f32 {
    let wordIndex = index / WordSamples;
    let shift = (index % WordSamples) * Bits;
    if (Bits == 16) {
        return UnpackFloat16((data[wordIndex] >> shift) & 65535);
    }
    if (Bits == 8) {
        return DecodeE4M3((data[wordIndex] >> shift) & 127);
    }
    if (BlockScaled) {
        let scale = Bitcast<f32>(data[2 * wordIndex + 1]);
        return DecodeE2M1((data[2 * wordIndex] >> shift) & 7) * scale;
    }
    return DecodeE2M1((data[wordIndex] >> shift) & 7) * 2.0;
}

export function EncodeBloomSample(value: f32, scale: f32, slot: u32): u32 {
    if (Bits == 8) {
        return EncodeE4M3(value) << (slot * 8);
    }
    return EncodeE2M1(value / scale) << (slot * 4);
}

import { Bits, WordSamples, WordsPerLane, BlockScaled } from "./BloomFormat";
import { ReadBloomSample, EncodeBloomSample } from "./BloomPacking";

record BloomDispatch {
    width: u32;
    height: u32;
    axis: u32;
    reserved: u32;
}

function ClampHalo(start: u32, sample: u32, extent: u32): u32 {
    let biased = start + sample;
    if (biased < 8) {
        return 0;
    }
    let index = biased - 8;
    if (index >= extent) {
        return extent - 1;
    }
    return index;
}

@compute
@numthreads(32, 1, 1)
function main(@builtin(groupId) group: uint3, @builtin(groupIndex) lane: u32,
    @workgroup readwrite Window: WorkgroupArray<u32, 256>,
    @workgroup readwrite Filtered: WorkgroupArray<f32, 256>,
    @binding(0) readonly Input: StorageBuffer<u32>,
    @binding(1) readwrite Output: StorageBuffer<u32>,
    @binding(2) readonly Weights: StorageBuffer<u32>,
    @binding(3) readonly Dispatch: StorageBuffer<BloomDispatch>): void {
    let p = Dispatch[0];
    let left = group.x * 16;
    let top = group.y * 16;
    let plane = group.z * p.width * p.height;

    static for (let i of Indices<8>()) {
        let word = lane + i * 32;
        let row = word / 16;
        let sample = (word % 16) * 2;
        var first: u32 = 0;
        var second: u32 = 0;
        if (p.axis == 0) {
            let scanline = plane + (top + row) * p.width;
            first = scanline + ClampHalo(left, sample, p.width);
            second = scanline + ClampHalo(left, sample + 1, p.width);
        } else {
            let scanline = plane + left + row;
            first = scanline + ClampHalo(top, sample, p.height) * p.width;
            second = scanline + ClampHalo(top, sample + 1, p.height) * p.width;
        }
        Window[word] = PackFloat16Pair(ReadBloomSample(Input, first), ReadBloomSample(Input, second));
    }
    WorkgroupBarrier();
    CooperativeMatMul(Window, Weights, Filtered, 32);
    WorkgroupBarrier();

    if (p.axis == 0) {
        for (let word of BoundedIndices<4>(WordsPerLane)) {
            let first = (lane + word * 32) * WordSamples;
            let pixel = plane + (top + first / 16) * p.width + left + first % 16;
            if (Bits == 16) {
                Output[pixel / 2] = PackFloat16Pair(Filtered[first], Filtered[first + 1]);
            } else {
                var scale: f32 = 2.0;
                if (BlockScaled) {
                    var peak: f32 = 0.0;
                    for (let slot of BoundedIndices<8>(WordSamples)) {
                        peak = Max(peak, Filtered[first + slot]);
                    }
                    scale = Max(peak / 6.0, 0.00000001);
                }
                var packed: u32 = 0;
                for (let slot of BoundedIndices<8>(WordSamples)) {
                    packed = packed | EncodeBloomSample(Filtered[first + slot], scale, slot);
                }
                let address = pixel / WordSamples;
                if (BlockScaled) {
                    Output[2 * address] = packed;
                    Output[2 * address + 1] = Bitcast<u32>(scale);
                } else {
                    Output[address] = packed;
                }
            }
        }
    } else {
        static for (let i of Indices<8>()) {
            let offset = lane + i * 32;
            let row = offset / 16;
            let tileX = offset % 16;
            let pixel = plane + (top + row) * p.width + left + tileX;
            Output[pixel] = Bitcast<u32>(Filtered[tileX * 16 + row]);
        }
    }
}

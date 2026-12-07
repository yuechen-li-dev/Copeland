// Bloom samples are nonnegative. The sign bits of E4M3 and E2M1 stay zero.
#if FORMAT == 32
const uint samplesPerWord = 1;
#elif FORMAT == 16
const uint samplesPerWord = 2;
#elif FORMAT == 8
const uint samplesPerWord = 4;
#else
const uint samplesPerWord = 8;
#endif

#if FORMAT == 8
uint encodeE4M3(float value) {
    value = clamp(value, 0.0, 448.0);
    if (value < exp2(-6.0)) {
        return uint(roundEven(value * 512.0));
    }
    int exponent = int(floor(log2(value)));
    uint significand = uint(roundEven(value * exp2(float(3 - exponent))));
    return uint((exponent + 7) * 8) + significand - 8;
}
#endif

#if FORMAT == 4
const float e2m1Values[8] = float[8](0.0, 0.5, 1.0, 1.5, 2.0, 3.0, 4.0, 6.0);
uint encodeE2M1(float value) {
    if (value <= 1.75) {
        if (value <= 0.25) return 0;
        if (value < 0.75) return 1;
        if (value <= 1.25) return 2;
        if (value < 1.75) return 3;
        return 4;
    }
    if (value <= 2.5) return 4;
    if (value < 3.5) return 5;
    return value <= 5.0 ? 6 : 7;
}
#endif

uint encodeSample(float value, uint slot, float scale) {
#if FORMAT == 32
    return floatBitsToUint(value);
#elif FORMAT == 16
    return (packHalf2x16(vec2(value, 0.0)) & 0xffffu) << (slot * 16);
#elif FORMAT == 8
    return encodeE4M3(value) << (slot * 8);
#else
    return encodeE2M1(value / scale) << (slot * 4);
#endif
}

void storeSamples(uint firstIndex, float samples[samplesPerWord]) {
    uint wordIndex = firstIndex / samplesPerWord;
#ifdef BLOCK_SCALE
    float peak = 0.0;
    for (uint slot = 0; slot < samplesPerWord; ++slot) {
        peak = max(peak, samples[slot]);
    }
    float scale = max(peak / 6.0, 0.00000001);
    wordIndex *= 2;
    destinationImage.values[wordIndex + 1] = floatBitsToUint(scale);
#else
    // The fixed E2M1 variant has a maximum decoded value of 12.
    const float scale = 2.0;
#endif
    uint packed = 0;
    for (uint slot = 0; slot < samplesPerWord; ++slot) {
        packed |= encodeSample(samples[slot], slot, scale);
    }
    destinationImage.values[wordIndex] = packed;
}

float readSample(uint index) {
    uint wordIndex = index / samplesPerWord;
#ifdef BLOCK_SCALE
    wordIndex *= 2;
    float scale = uintBitsToFloat(sourceImage.values[wordIndex + 1]);
#else
    const float scale = 2.0;
#endif
    uint word = sourceImage.values[wordIndex];
    uint slot = index % samplesPerWord;
#if FORMAT == 32
    return uintBitsToFloat(word);
#elif FORMAT == 16
    return unpackHalf2x16(word)[slot];
#elif FORMAT == 8
    uint code = (word >> (slot * 8)) & 0x7fu;
    int exponent = int(code >> 3);
    uint significand = (code & 7u) + (exponent > 0 ? 8u : 0u);
    return float(significand) * exp2(float(max(exponent, 1) - 10));
#else
    return e2m1Values[(word >> (slot * 4)) & 7u] * scale;
#endif
}

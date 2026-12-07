layout(push_constant) uniform Dispatch {
    uint width;
    uint height;
    uint axis;
    uint reserved;
} frame;
layout(std430, binding = 0) readonly buffer Source { uint values[]; } sourceImage;
layout(std430, binding = 1) writeonly buffer Destination { uint values[]; } destinationImage;

uint planeSize() {
    return frame.width * frame.height;
}

uint pixelIndex(uvec2 pixel) {
    return pixel.y * frame.width + pixel.x;
}

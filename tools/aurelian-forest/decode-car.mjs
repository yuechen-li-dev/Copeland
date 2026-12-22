// Expand EXT_meshopt_compression using the pinned npm decoder in the local cache.
import { readFileSync, writeFileSync } from "node:fs";
import { pathToFileURL } from "node:url";

const { MeshoptDecoder } = await import(pathToFileURL(process.argv[2]));
await MeshoptDecoder.ready;
const glb = readFileSync("rally-lod1.glb");
const end = 20 + glb.readUInt32LE(12);
const model = JSON.parse(glb.subarray(20, end).toString());
const binary = glb.subarray(end + 8);
const output = Buffer.alloc(model.buffers[1].byteLength);
for (const view of model.bufferViews) {
    const encoded = view.extensions?.EXT_meshopt_compression;
    if (!encoded) continue;
    const offset = view.byteOffset ?? 0;
    const start = encoded.byteOffset ?? 0;
    MeshoptDecoder.decodeGltfBuffer(
        output.subarray(offset, offset + view.byteLength),
        encoded.count, encoded.byteStride, binary.subarray(start, start + encoded.byteLength),
        encoded.mode, encoded.filter);
}
writeFileSync("rally-geometry.bin", output);

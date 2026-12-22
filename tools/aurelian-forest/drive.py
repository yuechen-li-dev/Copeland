"""Cook the CC0 rally car and road texture set into the existing forest delivery."""
import json
import struct
import subprocess
import tarfile
import numpy as np
from sources import HERE, WORK, download
from prepare import OUT, append_view, save, unit

SOURCE = WORK / "source"


def cook():
    for item in json.loads((HERE / "drive.json").read_text()).items():
        download(item)
    OUT.mkdir(exist_ok=True, parents=True)
    decoder = SOURCE / "meshopt_decoder.mjs"
    with tarfile.open(SOURCE / "meshoptimizer.tgz") as archive:
        decoder.write_bytes(archive.extractfile("package/meshopt_decoder.module.js").read())
        (SOURCE / "meshoptimizer-LICENSE.md").write_bytes(archive.extractfile("package/LICENSE.md").read())
    subprocess.run(["node", HERE / "decode-car.mjs", decoder], cwd=SOURCE, check=True)
    data = (SOURCE / "rally-lod1.glb").read_bytes()
    doc = json.loads(data[20:20 + struct.unpack_from("<I", data, 12)[0]])
    decoded = (SOURCE / "rally-geometry.bin").read_bytes()
    old_views = doc["bufferViews"]
    old_accessors = doc["accessors"]
    doc["bufferViews"] = []
    doc["accessors"] = []
    binary = bytearray()

    def convert(index, semantic):
        accessor = old_accessors[index]
        view = old_views[accessor["bufferView"]]
        offset = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        dtype = np.dtype({5120: "i1", 5122: "<i2", 5123: "<u2"}[accessor["componentType"]])
        count = accessor["count"]
        width = 1 if semantic == "indices" else 3
        stride = view.get("byteStride", width * dtype.itemsize)
        values = np.ndarray((count, width), dtype, decoded, offset, (stride, dtype.itemsize))
        result = dict(count=count, type=accessor["type"], componentType=5123)
        if semantic != "indices":
            values = values.astype(float) / np.iinfo(dtype).max
            if semantic == "NORMAL":
                values = unit(values)
            values = values.astype("<f4")
            result["componentType"] = 5126
            if semantic == "POSITION":
                result.update(min=values.min(axis=0).tolist(), max=values.max(axis=0).tolist())
        result["bufferView"] = append_view(doc, binary, values.tobytes())
        doc["accessors"].append(result)
        return len(doc["accessors"]) - 1

    # Preserve the rig, paint, mud and lamp geometry. The static import uses
    # opaque tinted windows and omits the optional KTX2 tire normal and body AO.
    for key in ["extensionsRequired", "extensionsUsed", "textures", "images", "samplers"]:
        doc.pop(key, None)
    for material in doc["materials"]:
        for key in ["extensions", "normalTexture", "occlusionTexture"]:
            material.pop(key, None)
        if material["name"] == "glass":
            material["pbrMetallicRoughness"].update(baseColorFactor=[.023, .045, .061, 1], roughnessFactor=.14)
    for mesh in doc["meshes"]:
        for part in mesh["primitives"]:
            part["indices"] = convert(part["indices"], "indices")
            part["attributes"] = {key: convert(part["attributes"][key], key) for key in ["POSITION", "NORMAL"]}
    save("rally", doc, binary)
    for name in ["gravel_Diffuse.jpg", "gravel_nor_gl.jpg", "gravel_arm.jpg"]:
        (OUT / name).write_bytes((SOURCE / name).read_bytes())
    (OUT / "drive.toml").write_text('[[models]]\nid = "rally"\npath = "rally.glb"\n')


if __name__ == "__main__":
    cook()

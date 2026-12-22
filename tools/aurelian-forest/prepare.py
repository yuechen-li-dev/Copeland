"""Cook the pinned forest sources into static.v1 GLBs, offline."""
import json
import struct
import subprocess
import hashlib
import sys
import zipfile
import numpy as np
from sources import WORK, MODELS, FLOOR, fetch, request

REVISION = "3ab64db944aac64a714604553723503cb28ec0ec"
ARCHIVE_SHA256 = "70b3417674b2d3fd268a9e832d966f4c45be34f575147804ae4fc896c8a1504a"
OUT = WORK / "assets"
TREES = {
    "fir": ("pnw_douglas_fir", 81, 0),
    "fir_far": ("pnw_douglas_fir", 124, 1),
    "cedar": ("pnw_western_red_cedar", 17, 1),
    "maple": ("pnw_bigleaf_maple", 34, 0),
    "pine": ("pine", 52, 1),
}


def generator():
    archive = WORK / "midori.zip"
    if not archive.exists():
        archive.write_bytes(request("https://codeload.github.com/splatterfacegames/midori/zip/" + REVISION))
    if hashlib.sha256(archive.read_bytes()).hexdigest() != ARCHIVE_SHA256:
        raise ValueError("Unexpected Midori archive")
    root = WORK / ("midori-" + REVISION)
    with zipfile.ZipFile(archive) as files:
        for item in files.infolist():
            path = WORK / item.filename
            if item.is_dir():
                continue
            if not path.exists() or path.read_bytes() != files.read(item):
                files.extract(item, WORK)
    subprocess.run(["cargo", "build", "--locked", "--release", "-p", "midori-cli"], cwd=root, check=True)
    return root


def pad(data, fill=b"\0"):
    return data + fill * (-len(data) % 4)


def append_view(doc, binary, data):
    view = dict(buffer=0, byteOffset=len(binary), byteLength=len(data))
    doc["bufferViews"].append(view)
    binary.extend(pad(data))
    return len(doc["bufferViews"]) - 1


def save(name, doc, binary):
    doc["buffers"] = [dict(byteLength=len(binary))]
    header = pad(json.dumps(doc, separators=(",", ":"), allow_nan=False).encode(), b" ")
    with (OUT / (name + ".glb")).open("wb") as stream:
        stream.write(struct.pack("<4sIIII", b"glTF", 2, 28 + len(header) + len(binary), len(header), 0x4E4F534A))
        stream.write(header)
        stream.write(struct.pack("<I4s", len(binary), b"BIN\0"))
        stream.write(binary)


def read_array(doc, binary, index):
    accessor = doc["accessors"][index]
    view = doc["bufferViews"][accessor["bufferView"]]
    offset = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
    width = {"VEC3": 3, "VEC2": 2, "VEC4": 4, "SCALAR": 1}[accessor["type"]]
    dtype = {5123: "<u2", 5125: "<u4", 5126: "<f4"}[accessor["componentType"]]
    if "byteStride" in view:
        raise ValueError("Expected packed source arrays")
    return np.frombuffer(binary, dtype, width * accessor["count"], offset).reshape(-1, width).copy()


def unit(vectors):
    return vectors / np.maximum(np.linalg.norm(vectors, axis=1, keepdims=True), 1e-15)


def tangent_frame(doc, binary, primitive):
    # Accumulate UV derivatives, then orthogonalize even at degenerate UVs.
    attrs = primitive["attributes"]
    pos, uv, normal = [read_array(doc, binary, attrs[key]).astype(float)
                       for key in ("POSITION", "TEXCOORD_0", "NORMAL")]
    triangles = read_array(doc, binary, primitive["indices"]).reshape(-1, 3)
    a, b, c = triangles.T
    e1, e2 = pos[b] - pos[a], pos[c] - pos[a]
    s, t = uv[b] - uv[a], uv[c] - uv[a]
    det = s[:, 0] * t[:, 1] - s[:, 1] * t[:, 0]
    inv = np.divide(1, det, out=np.zeros_like(det), where=abs(det) > 1e-10)[:, None]
    du = (e1 * t[:, 1:] - e2 * s[:, 1:]) * inv
    dv = (e2 * s[:, :1] - e1 * t[:, :1]) * inv
    tangent = np.zeros_like(pos)
    bitangent = np.zeros_like(pos)
    for indices in (a, b, c):
        np.add.at(tangent, indices, du)
        np.add.at(bitangent, indices, dv)
    normal = unit(normal)
    tangent -= normal * (normal * tangent).sum(axis=1, keepdims=True)
    missing = np.linalg.norm(tangent, axis=1) < 1e-7
    axis = np.eye(3)[np.argmin(abs(normal[missing]), axis=1)]
    tangent[missing] = np.cross(normal[missing], axis)
    tangent = unit(tangent)
    sign = np.where((np.cross(normal, tangent) * bitangent).sum(axis=1) < 0, -1, 1)
    data = np.column_stack((tangent, sign)).astype("<f4").tobytes()
    attrs["TANGENT"] = len(doc["accessors"])
    doc["accessors"].append(dict(bufferView=append_view(doc, binary, data),
                                 componentType=5126, count=len(pos), type="VEC4"))


def scan(name):
    root = WORK / "source" / name
    filename = "4k.gltf" if name == "rock_moss_set_01" else "model.gltf"
    doc = json.loads((root / filename).read_text())
    binary = bytearray(pad((root / doc["buffers"][0]["uri"]).read_bytes()))
    for mesh in doc["meshes"]:
        for primitive in mesh["primitives"]:
            tangent_frame(doc, binary, primitive)
    for material in doc["materials"]:
        if material.get("alphaMode") in ("MASK", "BLEND"):
            material["alphaMode"] = "MASK"
            material["alphaCutoff"] = 0.42
            index = material["pbrMetallicRoughness"]["baseColorTexture"]["index"]
            doc["images"][doc["textures"][index]["source"]]["uri"] = "rgba.png"
    for image in doc["images"]:
        path = root / image.pop("uri")
        image["mimeType"] = "image/png" if path.suffix == ".png" else "image/jpeg"
        image["bufferView"] = append_view(doc, binary, path.read_bytes())
    save(name, doc, binary)


def fit_boughs(doc, binary, foliage):
    # Midori's domes are six triangles around one centre. Their irregular
    # perimeter cuts through the needle spray. Extend both geometry and UV
    # coverage so the transparent border, not the hexagon, ends each branch.
    indices = read_array(doc, binary, foliage["indices"]).reshape(-1, 6, 3)
    centers = indices[:, 0, 0]
    ring = indices[:, :, 1]
    if not (np.all(indices[:, :, 0] == centers[:, None])
            and np.array_equal(indices[:, :, 2], np.roll(ring, -1, axis=1))):
        raise ValueError("Unexpected fir bough topology")
    uv = read_array(doc, binary, foliage["attributes"]["TEXCOORD_0"])
    radius = np.linalg.norm(uv[ring] - uv[centers, None, :], axis=2, keepdims=True)
    # The hexagon inradius is sqrt(3)/2 of its circumradius. Allow the
    # generator's +/-0.04 UV jitter around the centre of the needle atlas.
    extent = np.maximum(1, .66 / radius)
    for key, scale in [("POSITION", .88 * extent), ("TEXCOORD_0", extent)]:
        index = foliage["attributes"][key]
        values = read_array(doc, binary, index)
        center = values[centers, None, :]
        values[ring] = center + (values[ring] - center) * scale
        accessor = doc["accessors"][index]
        view = doc["bufferViews"][accessor["bufferView"]]
        offset = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        binary[offset:offset + values.nbytes] = values.tobytes()
        if key == "POSITION":
            accessor["min"] = values.min(axis=0).tolist()
            accessor["max"] = values.max(axis=0).tolist()


def tree(root, name, species, seed, lod):
    source = WORK / (name + ".glb")
    subprocess.run([root / "target/release/midori.exe", "generate", "--textures", "--quiet",
                    "-s", root / f"presets/species/{species}.toml", "--seed", str(seed),
                    "--lod", str(lod), "-o", source], check=True)
    data = source.read_bytes()
    end = 20 + struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:end])
    binary = bytearray(data[end + 8:])
    if any(material["name"] == "impostor" for material in doc["materials"]):
        raise ValueError(f"{species} LOD {lod} needs a baked impostor atlas. Choose a mesh level.")
    # The single-level static export omits wind UVs and diffuse transmission.
    if "KHR_materials_diffuse_transmission" in doc.get("extensionsUsed", []):
        doc["extensionsUsed"].remove("KHR_materials_diffuse_transmission")
        if not doc["extensionsUsed"]:
            del doc["extensionsUsed"]
        for material in doc["materials"]:
            if "extensions" in material:
                material["extensions"].pop("KHR_materials_diffuse_transmission", None)
                if not material["extensions"]:
                    del material["extensions"]
    for mesh in doc["meshes"]:
        for primitive in mesh["primitives"]:
            primitive["attributes"].pop("TEXCOORD_1", None)
            material = doc["materials"][primitive["material"]]
            if species == "pnw_douglas_fir" and material["name"] == "leaves" and lod == 0:
                fit_boughs(doc, binary, primitive)
            tangent_frame(doc, binary, primitive)
    save(name, doc, binary)


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True, parents=True)
    fetch()
    subprocess.run(["dotnet", sys.argv[1], "--forest-pack", WORK / "source"], check=True)
    for model in MODELS:
        scan(model)
    midori = generator()
    for key, recipe in TREES.items():
        tree(midori, key, *recipe)
    for channel in ["Diffuse", "nor_gl", "arm"]:
        (OUT / (channel + ".jpg")).write_bytes((WORK / "source" / FLOOR / (channel + ".jpg")).read_bytes())
        leaves = WORK / "source" / "forest_leaves_02" / (channel + ".jpg")
        (OUT / ("leaves_" + channel + ".jpg")).write_bytes(leaves.read_bytes())
    manifest = "".join(f'[[models]]\nid = "{key}"\npath = "{key}.glb"\n\n' for key in [*TREES, *MODELS])
    (OUT / "assets.toml").write_text(manifest)

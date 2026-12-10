"""
Tai 8 mo hinh noi that 3D that (giay phep CC0 1.0 - Public Domain) tu Poly Haven API
(6 mau phong khach/an + 2 mau phong ngu), giai ma cau truc glTF 2.0 (ap dung day du ma tran node),
luu .obj (kem UV) va anh texture PBR (diffuse + normal) vao 5. Data/raw_models/ de dua vao quy trinh QEM.
"""

import json
import math
import os
import struct
import urllib.request
import numpy as np
from PIL import Image


USER_AGENT = "ARFurnitureAcademicProject/2.0"

MODEL_SPECS = [
    {
        "id": "sofa_3seat",
        "polyhaven_id": "sofa_03",
        "name": "Sofa 3 chỗ",
        "category": "sofa",
        "target_dimensions_m": [2.15, 0.88, 0.88],
        "allowed_support_types": ["HorizontalUp"],
        "is_support_surface": False,
        "against_wall": True,
        "clearance_m": {"front": 0.80, "back": 0.05, "left": 0.25, "right": 0.25},
        "density_kg_m3": 42.0,
        "base_color_rgba": [0.36, 0.42, 0.50, 1.0],
        "max_qem_err_mm": 2.5,
    },
    {
        "id": "coffee_table",
        "polyhaven_id": "CoffeeTable_01",
        "name": "Bàn trà",
        "category": "table",
        "target_dimensions_m": [1.20, 0.44, 0.68],
        "allowed_support_types": ["HorizontalUp"],
        "is_support_surface": True,
        "against_wall": False,
        "clearance_m": {"front": 0.45, "back": 0.45, "left": 0.40, "right": 0.40},
        "density_kg_m3": 55.0,
        "base_color_rgba": [0.56, 0.39, 0.25, 1.0],
        "max_qem_err_mm": 2.5,
    },
    {
        "id": "armchair",
        "polyhaven_id": "ArmChair_01",
        "name": "Ghế đơn",
        "category": "chair",
        "target_dimensions_m": [0.82, 0.96, 0.78],
        "allowed_support_types": ["HorizontalUp"],
        "is_support_surface": False,
        "against_wall": False,
        "clearance_m": {"front": 0.60, "back": 0.10, "left": 0.25, "right": 0.25},
        "density_kg_m3": 38.0,
        "base_color_rgba": [0.52, 0.38, 0.28, 1.0],
        "max_qem_err_mm": 2.5,
    },
    {
        "id": "tv_cabinet",
        "polyhaven_id": "ClassicConsole_01",
        "name": "Kệ TV",
        "category": "cabinet",
        "target_dimensions_m": [1.55, 0.62, 0.46],
        "allowed_support_types": ["HorizontalUp"],
        "is_support_surface": True,
        "against_wall": True,
        "clearance_m": {"front": 0.65, "back": 0.02, "left": 0.15, "right": 0.15},
        "density_kg_m3": 68.0,
        "base_color_rgba": [0.42, 0.30, 0.21, 1.0],
        "max_qem_err_mm": 2.5,
    },
    {
        "id": "dining_table",
        "polyhaven_id": "round_wooden_table_01",
        "name": "Bàn ăn",
        "category": "table",
        "target_dimensions_m": [1.20, 0.76, 1.20],
        "allowed_support_types": ["HorizontalUp"],
        "is_support_surface": True,
        "against_wall": False,
        "clearance_m": {"front": 0.75, "back": 0.75, "left": 0.75, "right": 0.75},
        "density_kg_m3": 48.0,
        "base_color_rgba": [0.58, 0.43, 0.28, 1.0],
        "max_qem_err_mm": 2.5,
    },
    {
        "id": "bookshelf",
        "polyhaven_id": "wooden_bookshelf_worn",
        "name": "Kệ sách",
        "category": "shelf",
        "target_dimensions_m": [0.95, 1.80, 0.38],
        "allowed_support_types": ["HorizontalUp"],
        "is_support_surface": False,
        "against_wall": True,
        "clearance_m": {"front": 0.65, "back": 0.02, "left": 0.15, "right": 0.15},
        "density_kg_m3": 62.0,
        "base_color_rgba": [0.48, 0.36, 0.24, 1.0],
        "max_qem_err_mm": 2.5,
    },
    {
        "id": "bed_double",
        "polyhaven_id": "GothicBed_01",
        "name": "Giường ngủ",
        "category": "bed",
        "target_dimensions_m": [1.53, 1.58, 2.10],
        "allowed_support_types": ["HorizontalUp"],
        "is_support_surface": False,
        "against_wall": True,
        "clearance_m": {"front": 0.75, "back": 0.02, "left": 0.55, "right": 0.55},
        "density_kg_m3": 36.0,
        "base_color_rgba": [0.46, 0.35, 0.27, 1.0],
        "max_qem_err_mm": 6.5,
    },
    {
        "id": "nightstand",
        "polyhaven_id": "ClassicNightstand_01",
        "name": "Tủ đầu giường",
        "category": "cabinet",
        "target_dimensions_m": [0.57, 0.70, 0.42],
        "allowed_support_types": ["HorizontalUp"],
        "is_support_surface": True,
        "against_wall": True,
        "clearance_m": {"front": 0.55, "back": 0.02, "left": 0.15, "right": 0.15},
        "density_kg_m3": 60.0,
        "base_color_rgba": [0.48, 0.34, 0.24, 1.0],
        "max_qem_err_mm": 2.5,
    },
]


def http_get_bytes(url):
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    with urllib.request.urlopen(req, timeout=45) as resp:
        return resp.read()


def quat_to_mat4(q):
    x, y, z, w = q
    xx, yy, zz = x * x, y * y, z * z
    xy, xz, yz = x * y, x * z, y * z
    wx, wy, wz = w * x, w * y, w * z
    return np.array([
        [1.0 - 2.0 * (yy + zz), 2.0 * (xy - wz), 2.0 * (xz + wy), 0.0],
        [2.0 * (xy + wz), 1.0 - 2.0 * (xx + zz), 2.0 * (yz - wx), 0.0],
        [2.0 * (xz - wy), 2.0 * (yz + wx), 1.0 - 2.0 * (xx + yy), 0.0],
        [0.0, 0.0, 0.0, 1.0],
    ], dtype=np.float64)


def node_local_matrix(node):
    if "matrix" in node:
        return np.array(node["matrix"], dtype=np.float64).reshape((4, 4), order="F")
    t = node.get("translation", [0.0, 0.0, 0.0])
    r = node.get("rotation", [0.0, 0.0, 0.0, 1.0])
    s = node.get("scale", [1.0, 1.0, 1.0])
    mt = np.eye(4, dtype=np.float64)
    mt[0, 3], mt[1, 3], mt[2, 3] = t
    mr = quat_to_mat4(r)
    ms = np.diag([s[0], s[1], s[2], 1.0])
    return mt @ mr @ ms


COMP_DTYPE = {
    5120: np.int8,
    5121: np.uint8,
    5122: np.int16,
    5123: np.uint16,
    5125: np.uint32,
    5126: np.float32,
}
TYPE_NCOMP = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


def read_accessor(gltf, bin_data, acc_idx):
    acc = gltf["accessors"][acc_idx]
    bv = gltf["bufferViews"][acc["bufferView"]]
    dtype = np.dtype(COMP_DTYPE[acc["componentType"]])
    ncomp = TYPE_NCOMP[acc["type"]]
    count = acc["count"]
    offset = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
    stride = bv.get("byteStride", 0)
    elem_bytes = dtype.itemsize * ncomp

    if stride == 0 or stride == elem_bytes:
        arr = np.frombuffer(bin_data, dtype=dtype, count=count * ncomp, offset=offset)
        return arr.reshape((count, ncomp)) if ncomp > 1 else arr.copy()

    out = np.empty((count, ncomp), dtype=dtype)
    for i in range(count):
        off = offset + i * stride
        out[i] = np.frombuffer(bin_data, dtype=dtype, count=ncomp, offset=off)
    return out if ncomp > 1 else out.reshape((count,))


def extract_gltf_mesh(gltf, bin_data):
    """Doc toan bo mesh trong scene glTF va ap dung ma tran bien doi node."""
    nodes = gltf.get("nodes", [])
    meshes = gltf.get("meshes", [])
    scenes = gltf.get("scenes", [])
    root_nodes = scenes[gltf.get("scene", 0)].get("nodes", []) if scenes else list(range(len(nodes)))

    all_pos = []
    all_uv = []
    all_faces = []
    vert_offset = 0

    def walk(node_idx, parent_mat):
        nonlocal vert_offset
        node = nodes[node_idx]
        world_mat = parent_mat @ node_local_matrix(node)
        if "mesh" in node:
            mesh = meshes[node["mesh"]]
            for prim in mesh.get("primitives", []):
                attrs = prim.get("attributes", {})
                if "POSITION" not in attrs:
                    continue
                pos = read_accessor(gltf, bin_data, attrs["POSITION"]).astype(np.float64)
                ones = np.ones((len(pos), 1), dtype=np.float64)
                pos_w = (np.hstack([pos, ones]) @ world_mat.T)[:, :3]

                if "TEXCOORD_0" in attrs:
                    uv = read_accessor(gltf, bin_data, attrs["TEXCOORD_0"]).astype(np.float64)
                    # glTF UV v=0 o top, OBJ/Unity UV v=0 o bottom -> lat truc V
                    uv_obj = np.stack([uv[:, 0], 1.0 - uv[:, 1]], axis=1)
                else:
                    uv_obj = np.zeros((len(pos), 2), dtype=np.float64)

                if "indices" in prim:
                    idx = read_accessor(gltf, bin_data, prim["indices"]).astype(np.int32).reshape(-1)
                else:
                    idx = np.arange(len(pos), dtype=np.int32)

                tris = idx[: (len(idx) // 3) * 3].reshape((-1, 3)) + vert_offset
                # Neu dinh thuc ma tran am (phan chieu), dao chieu tam giac de giu phap tuyen ngoai
                if np.linalg.det(world_mat[:3, :3]) < 0.0:
                    tris = tris[:, [0, 2, 1]]

                all_pos.append(pos_w)
                all_uv.append(uv_obj)
                all_faces.append(tris)
                vert_offset += len(pos_w)

        for ch in node.get("children", []):
            walk(ch, world_mat)

    for rn in root_nodes:
        walk(rn, np.eye(4, dtype=np.float64))

    verts = np.vstack(all_pos)
    uvs = np.vstack(all_uv)
    faces = np.vstack(all_faces)
    return verts, uvs, faces


def save_raw_obj_with_uv(path, verts, uvs, faces, comment):
    with open(path, "w", encoding="utf-8") as f:
        f.write(f"# {comment}\n")
        for v in verts:
            f.write(f"v {v[0]:.6f} {v[1]:.6f} {v[2]:.6f}\n")
        for t in uvs:
            f.write(f"vt {t[0]:.6f} {t[1]:.6f}\n")
        for tri in faces:
            a, b, c = int(tri[0]) + 1, int(tri[1]) + 1, int(tri[2]) + 1
            f.write(f"f {a}/{a} {b}/{b} {c}/{c}\n")


def resize_and_save_jpg(raw_bytes, out_path, max_size=512, quality=85):
    from io import BytesIO
    im = Image.open(BytesIO(raw_bytes)).convert("RGB")
    if max(im.size) > max_size:
        im.thumbnail((max_size, max_size), Image.Resampling.LANCZOS)
    im.save(out_path, format="JPEG", quality=quality, optimize=True)


def main():
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    raw_dir = os.path.join(root, "5. Data", "raw_models")
    tex_dir = os.path.join(root, "5. Data", "textures")
    os.makedirs(raw_dir, exist_ok=True)
    os.makedirs(tex_dir, exist_ok=True)

    manifest = []
    for spec in MODEL_SPECS:
        ph_id = spec["polyhaven_id"]
        print(f"Downloading Poly Haven CC0 asset: {ph_id} -> {spec['id']} ...")
        meta_bytes = http_get_bytes(f"https://api.polyhaven.com/files/{ph_id}")
        files_info = json.loads(meta_bytes.decode("utf-8"))
        gltf_entry = files_info["gltf"]["1k"]["gltf"]
        gltf_url = gltf_entry["url"]
        inc = gltf_entry.get("include", {})

        gltf_json = json.loads(http_get_bytes(gltf_url).decode("utf-8"))
        bin_rel = next(k for k in inc.keys() if k.endswith(".bin"))
        bin_data = http_get_bytes(inc[bin_rel]["url"])

        verts, uvs, faces = extract_gltf_mesh(gltf_json, bin_data)
        raw_file = f"{spec['id']}.obj"
        raw_obj_path = os.path.join(raw_dir, raw_file)
        save_raw_obj_with_uv(
            raw_obj_path,
            verts,
            uvs,
            faces,
            f"Poly Haven CC0 model {ph_id} (https://polyhaven.com/a/{ph_id})",
        )

        # Tai va nen texture 512x512 (diffuse + normal map) cho ung dung mobile AR
        diff_rel = next((k for k in inc.keys() if "diff" in k.lower()), None)
        norm_rel = next((k for k in inc.keys() if "nor_gl" in k.lower() or "nor_dx" in k.lower()), None)

        diff_out_rel = ""
        norm_out_rel = ""
        if diff_rel:
            diff_name = f"{spec['id']}_diff.jpg"
            resize_and_save_jpg(http_get_bytes(inc[diff_rel]["url"]), os.path.join(tex_dir, diff_name), max_size=512, quality=85)
            diff_out_rel = f"textures/{diff_name}"
        if norm_rel:
            norm_name = f"{spec['id']}_nor.jpg"
            resize_and_save_jpg(http_get_bytes(inc[norm_rel]["url"]), os.path.join(tex_dir, norm_name), max_size=512, quality=85)
            norm_out_rel = f"textures/{norm_name}"

        vmin, vmax = verts.min(axis=0), verts.max(axis=0)
        raw_dims = (vmax - vmin).tolist()
        w, h, l = spec["target_dimensions_m"]
        mass_kg = round(spec["density_kg_m3"] * w * h * l, 2)

        entry = {
            "id": spec["id"],
            "name": spec["name"],
            "category": spec["category"],
            "polyhaven_id": ph_id,
            "source_url": f"https://polyhaven.com/a/{ph_id}",
            "license": "CC0 1.0 Universal (Public Domain)",
            "raw_file": raw_file,
            "source_axis": "Y_UP",
            "unit_scale": 1.0,
            "raw_dimensions_m": [round(float(x), 4) for x in raw_dims],
            "target_dimensions_m": spec["target_dimensions_m"],
            "raw_vertices": int(len(verts)),
            "raw_triangles": int(len(faces)),
            "max_qem_err_mm": spec["max_qem_err_mm"],
            "allowed_support_types": spec["allowed_support_types"],
            "is_support_surface": spec["is_support_surface"],
            "against_wall": spec["against_wall"],
            "clearance_m": spec["clearance_m"],
            "clearance_front_m": spec["clearance_m"]["front"],
            "mass_kg": mass_kg,
            "textures": {
                "diffuse": diff_out_rel,
                "normal": norm_out_rel,
            },
            "base_color_rgba": spec["base_color_rgba"],
        }
        manifest.append(entry)
        print(
            f"  [OK] {spec['id']:14s} | raw_verts={len(verts):6d} | raw_tris={len(faces):6d} "
            f"| raw_dims={[round(x,2) for x in raw_dims]} -> target={spec['target_dimensions_m']} | diff={bool(diff_out_rel)}"
        )

    manifest_path = os.path.join(raw_dir, "raw_manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
    print(f"\nDa tai xong {len(manifest)} mo hinh 3D that (CC0) va luu manifest tai: {manifest_path}")


if __name__ == "__main__":
    main()

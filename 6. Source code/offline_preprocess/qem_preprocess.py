"""
Quy trinh tien xu ly Offline cho kho mo hinh noi that 3D (Chuong 3 - Muc 3.2):
1. Chuan hoa he truc (Z-up -> Unity Y-up), ty le thuc 1:1 (met) va diem neo day (Pivot).
2. Rut gon luoi da giac theo Thuat toan 3.1: Quadric Error Metrics (Garland & Heckbert, 1997).
3. Trich xuat hop bao dinh huong (OBB), xuat tep .obj, .glb (glTF 2.0 cho Unity glTFast)
   va sinh sieu du lieu Metadata JSON + bao cao thong ke CSV.
"""

import csv
import heapq
import json
import math
import os
import struct
import time
import numpy as np


def load_obj(path):
    verts = []
    faces = []
    with open(path, "r", encoding="utf-8") as f:
        for line in f:
            if line.startswith("v "):
                parts = line.split()
                verts.append([float(parts[1]), float(parts[2]), float(parts[3])])
            elif line.startswith("f "):
                parts = line.split()[1:]
                idx = [int(p.split("/")[0]) - 1 for p in parts]
                for k in range(1, len(idx) - 1):
                    faces.append([idx[0], idx[k], idx[k + 1]])
    return np.array(verts, dtype=np.float64), np.array(faces, dtype=np.int32)


def save_obj(path, verts, faces):
    with open(path, "w", encoding="utf-8") as f:
        f.write("# Normalized & QEM-decimated mesh (Unity Y-up, meters, bottom-center pivot)\n")
        for v in verts:
            f.write(f"v {v[0]:.6f} {v[1]:.6f} {v[2]:.6f}\n")
        for tri in faces:
            f.write(f"f {tri[0]+1} {tri[1]+1} {tri[2]+1}\n")


def compute_vertex_normals(verts, faces):
    v0 = verts[faces[:, 0]]
    v1 = verts[faces[:, 1]]
    v2 = verts[faces[:, 2]]
    fn = np.cross(v1 - v0, v2 - v0)
    normals = np.zeros_like(verts)
    np.add.at(normals, faces[:, 0], fn)
    np.add.at(normals, faces[:, 1], fn)
    np.add.at(normals, faces[:, 2], fn)
    lens = np.linalg.norm(normals, axis=1, keepdims=True)
    lens = np.where(lens < 1e-12, 1.0, lens)
    return normals / lens


def save_glb(path, verts, faces, base_color_rgba=(0.6, 0.5, 0.4, 1.0), name="furniture"):
    """Xuat tep nhi phan glTF 2.0 (.glb) tuong thich truc tiep voi Unity glTFast."""
    positions = verts.astype(np.float32)
    normals = compute_vertex_normals(verts, faces).astype(np.float32)
    indices = faces.astype(np.uint32).reshape(-1)

    pos_bytes = positions.tobytes()
    nrm_bytes = normals.tobytes()
    idx_bytes = indices.tobytes()

    def pad4(b):
        rem = len(b) % 4
        return b if rem == 0 else b + b"\x00" * (4 - rem)

    pos_off = 0
    nrm_off = len(pos_bytes)
    idx_off = nrm_off + len(nrm_bytes)
    bin_blob = pad4(pos_bytes + nrm_bytes + idx_bytes)

    vmin = positions.min(axis=0).tolist()
    vmax = positions.max(axis=0).tolist()

    gltf = {
        "asset": {"version": "2.0", "generator": "ARFurniture-Offline-QEM"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"mesh": 0, "name": name}],
        "materials": [{
            "name": f"{name}_mat",
            "pbrMetallicRoughness": {
                "baseColorFactor": [float(c) for c in base_color_rgba],
                "metallicFactor": 0.05,
                "roughnessFactor": 0.72,
            },
        }],
        "meshes": [{
            "name": name,
            "primitives": [{
                "attributes": {"POSITION": 0, "NORMAL": 1},
                "indices": 2,
                "material": 0,
            }],
        }],
        "buffers": [{"byteLength": len(bin_blob)}],
        "bufferViews": [
            {"buffer": 0, "byteOffset": pos_off, "byteLength": len(pos_bytes), "target": 34962},
            {"buffer": 0, "byteOffset": nrm_off, "byteLength": len(nrm_bytes), "target": 34962},
            {"buffer": 0, "byteOffset": idx_off, "byteLength": len(idx_bytes), "target": 34963},
        ],
        "accessors": [
            {
                "bufferView": 0,
                "componentType": 5126,
                "count": int(len(positions)),
                "type": "VEC3",
                "min": vmin,
                "max": vmax,
            },
            {
                "bufferView": 1,
                "componentType": 5126,
                "count": int(len(normals)),
                "type": "VEC3",
            },
            {
                "bufferView": 2,
                "componentType": 5125,
                "count": int(len(indices)),
                "type": "SCALAR",
            },
        ],
    }

    json_bytes = json.dumps(gltf, separators=(",", ":")).encode("utf-8")
    rem = len(json_bytes) % 4
    if rem != 0:
        json_bytes += b" " * (4 - rem)

    total_len = 12 + 8 + len(json_bytes) + 8 + len(bin_blob)
    with open(path, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, total_len))
        f.write(struct.pack("<II", len(json_bytes), 0x4E4F534A))
        f.write(json_bytes)
        f.write(struct.pack("<II", len(bin_blob), 0x004E4942))
        f.write(bin_blob)


def normalize_mesh(verts, source_axis="Z_UP", unit_scale=0.01):
    """
    Muc 3.2.1: Chuan hoa he truc sang Unity Y-up, ty le 1 unit = 1m,
    va dua diem neo day (Pivot) ve (0, 0, 0) voi y_min = 0.
    """
    v = verts.astype(np.float64) * unit_scale
    if source_axis == "Z_UP":
        # (x, y, z)_Zup -> (x, z, -y)_Yup
        v = np.stack([v[:, 0], v[:, 2], -v[:, 1]], axis=1)

    vmin = v.min(axis=0)
    vmax = v.max(axis=0)
    pivot = np.array([
        0.5 * (vmin[0] + vmax[0]),
        vmin[1],
        0.5 * (vmin[2] + vmax[2]),
    ])
    return v - pivot


def eval_quadric(q, x, y, z):
    """Tinh sai so toan phuong v^T Q v voi Q luu dang 10 phan tu doi xung."""
    return (
        q[0] * x * x + 2.0 * q[1] * x * y + 2.0 * q[2] * x * z + 2.0 * q[3] * x
        + q[4] * y * y + 2.0 * q[5] * y * z + 2.0 * q[6] * y
        + q[7] * z * z + 2.0 * q[8] * z
        + q[9]
    )


def optimal_collapse(q, p1, p2):
    """
    Tim dinh gom toi uu v_bar cho tong ma tran Q = Q1 + Q2:
    giai he tuyen tinh 3x3 theo Cramer; neu suy bien thi chon diem tot nhat
    trong {p1, p2, trung diem}.
    """
    a00, a01, a02, b0 = q[0], q[1], q[2], q[3]
    a11, a12, b1 = q[4], q[5], q[6]
    a22, b2 = q[7], q[8]

    # Dinh thuc ma tran 3x3 doi xung
    c00 = a11 * a22 - a12 * a12
    c01 = a02 * a12 - a01 * a22
    c02 = a01 * a12 - a02 * a11
    det = a00 * c00 + a01 * c01 + a02 * c02

    if abs(det) > 1e-10:
        inv_det = -1.0 / det
        c11 = a00 * a22 - a02 * a02
        c12 = a01 * a02 - a00 * a12
        c22 = a00 * a11 - a01 * a01
        vx = (c00 * b0 + c01 * b1 + c02 * b2) * inv_det
        vy = (c01 * b0 + c11 * b1 + c12 * b2) * inv_det
        vz = (c02 * b0 + c12 * b1 + c22 * b2) * inv_det
        # Tranh nghiem vuot xa doan canh do dieu kien so xau
        mx = 0.5 * (p1[0] + p2[0])
        my = 0.5 * (p1[1] + p2[1])
        mz = 0.5 * (p1[2] + p2[2])
        edge_len_sq = (p1[0] - p2[0]) ** 2 + (p1[1] - p2[1]) ** 2 + (p1[2] - p2[2]) ** 2
        dist_sq = (vx - mx) ** 2 + (vy - my) ** 2 + (vz - mz) ** 2
        if dist_sq <= max(edge_len_sq * 2.25, 1e-6):
            err = max(0.0, eval_quadric(q, vx, vy, vz))
            return err, (vx, vy, vz)

    # Phuong an du phong: chon diem nho nhat trong {v1, v2, trung diem}
    mid = (0.5 * (p1[0] + p2[0]), 0.5 * (p1[1] + p2[1]), 0.5 * (p1[2] + p2[2]))
    best_p = p1
    best_e = max(0.0, eval_quadric(q, p1[0], p1[1], p1[2]))
    for cand in (p2, mid):
        e = max(0.0, eval_quadric(q, cand[0], cand[1], cand[2]))
        if e < best_e:
            best_e = e
            best_p = cand
    return best_e, best_p


def qem_decimate(verts, faces, target_triangles):
    """
    Thuat toan 3.1: Rut gon luoi da giac theo Quadric Error Metrics (QEM).
    Tra ve (new_verts, new_faces, max_collapse_error).
    """
    n_verts = len(verts)
    n_faces = len(faces)
    if n_faces <= target_triangles:
        return verts.copy(), faces.copy(), 0.0

    # 1. Khoi tao ma tran quadric 10 phan tu cho tung dinh
    v0 = verts[faces[:, 0]]
    v1 = verts[faces[:, 1]]
    v2 = verts[faces[:, 2]]
    fn = np.cross(v1 - v0, v2 - v0)
    flens = np.linalg.norm(fn, axis=1)
    valid_f = flens > 1e-12
    fn = fn[valid_f] / flens[valid_f, None]
    d = -np.einsum("ij,ij->i", fn, v0[valid_f])

    a, b, c = fn[:, 0], fn[:, 1], fn[:, 2]
    kp = np.stack([a * a, a * b, a * c, a * d, b * b, b * c, b * d, c * c, c * d, d * d], axis=1)

    q_arr = np.zeros((n_verts, 10), dtype=np.float64)
    vf = faces[valid_f]
    np.add.at(q_arr, vf[:, 0], kp)
    np.add.at(q_arr, vf[:, 1], kp)
    np.add.at(q_arr, vf[:, 2], kp)

    # Danh sach dinh va ke
    pos = [tuple(p) for p in verts]
    q_list = [q_arr[i].tolist() for i in range(n_verts)]
    alive_v = [True] * n_verts
    ver_v = [0] * n_verts

    tri_verts = [list(t) for t in vf]
    alive_f = [True] * len(tri_verts)
    v_faces = [set() for _ in range(n_verts)]
    v_neighbors = [set() for _ in range(n_verts)]

    for fi, (i0, i1, i2) in enumerate(tri_verts):
        v_faces[i0].add(fi)
        v_faces[i1].add(fi)
        v_faces[i2].add(fi)
        v_neighbors[i0].update((i1, i2))
        v_neighbors[i1].update((i0, i2))
        v_neighbors[i2].update((i0, i1))

    # 2. Nap tat ca cac canh vao hang doi uu tien min-heap
    heap = []
    seen_edges = set()
    for u in range(n_verts):
        qu = q_list[u]
        pu = pos[u]
        for w in v_neighbors[u]:
            if u < w and (u, w) not in seen_edges:
                seen_edges.add((u, w))
                qw = q_list[w]
                qsum = [qu[k] + qw[k] for k in range(10)]
                err, vbar = optimal_collapse(qsum, pu, pos[w])
                heapq.heappush(heap, (err, u, w, 0, 0, vbar))

    def causes_normal_flip(u, w, new_p):
        """Kiem tra gom (u, w) -> new_p co lam lat phap tuyen tam giac lan can hay khong."""
        for fi in v_faces[u] | v_faces[w]:
            if not alive_f[fi]:
                continue
            t = tri_verts[fi]
            if (u in t) and (w in t):
                continue
            p0, p1, p2 = pos[t[0]], pos[t[1]], pos[t[2]]
            ox1, oy1, oz1 = p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]
            ox2, oy2, oz2 = p2[0] - p0[0], p2[1] - p0[1], p2[2] - p0[2]
            onx = oy1 * oz2 - oz1 * oy2
            ony = oz1 * ox2 - ox1 * oz2
            onz = ox1 * oy2 - oy1 * ox2

            np0 = new_p if (t[0] == u or t[0] == w) else p0
            np1 = new_p if (t[1] == u or t[1] == w) else p1
            np2 = new_p if (t[2] == u or t[2] == w) else p2
            nx1, ny1, nz1 = np1[0] - np0[0], np1[1] - np0[1], np1[2] - np0[2]
            nx2, ny2, nz2 = np2[0] - np0[0], np2[1] - np0[1], np2[2] - np0[2]
            nnx = ny1 * nz2 - nz1 * ny2
            nny = nz1 * nx2 - nx1 * nz2
            nnz = nx1 * ny2 - ny1 * nx2

            # Cho phep tam giac co dien tich gan 0, chi chan truong hop lat nguoc phap tuyen
            if (onx * nnx + ony * nny + onz * nnz) < -1e-12:
                return True
        return False

    # 3. Vong lap gom canh cho den khi dat target_triangles
    active_tris = len(tri_verts)
    max_err = 0.0

    while active_tris > target_triangles and heap:
        err, u, w, vu, vw, vbar = heapq.heappop(heap)
        if not alive_v[u] or not alive_v[w]:
            continue
        if ver_v[u] != vu or ver_v[w] != vw:
            continue
        if w not in v_neighbors[u]:
            continue
        if causes_normal_flip(u, w, vbar):
            continue

        # Gom dinh w vao dinh u
        max_err = max(max_err, err)
        pos[u] = vbar
        qu = q_list[u]
        qw = q_list[w]
        q_list[u] = [qu[k] + qw[k] for k in range(10)]
        ver_v[u] += 1
        alive_v[w] = False

        # Cap nhat cac tam giac chua w
        for fi in list(v_faces[w]):
            if not alive_f[fi]:
                continue
            t = tri_verts[fi]
            if u in t:
                alive_f[fi] = False
                active_tris -= 1
                for idx_v in t:
                    v_faces[idx_v].discard(fi)
            else:
                for k in range(3):
                    if t[k] == w:
                        t[k] = u
                v_faces[u].add(fi)
        v_faces[w].clear()

        # Cap nhat tap dinh ke
        for nb in list(v_neighbors[w]):
            v_neighbors[nb].discard(w)
            if nb != u and alive_v[nb]:
                v_neighbors[nb].add(u)
                v_neighbors[u].add(nb)
        v_neighbors[u].discard(w)
        v_neighbors[w].clear()

        # Tinh lai chi phi cho cac canh ke u va day vao heap
        qu_new = q_list[u]
        pu_new = pos[u]
        vu_new = ver_v[u]
        for nb in v_neighbors[u]:
            if not alive_v[nb]:
                continue
            qnb = q_list[nb]
            qsum = [qu_new[k] + qnb[k] for k in range(10)]
            e_new, vb_new = optimal_collapse(qsum, pu_new, pos[nb])
            a_id, b_id = (u, nb) if u < nb else (nb, u)
            va, vb = (vu_new, ver_v[nb]) if u < nb else (ver_v[nb], vu_new)
            heapq.heappush(heap, (e_new, a_id, b_id, va, vb, vb_new))

    # 4. Nen lai danh sach dinh va tam giac con song
    old_to_new = {}
    out_verts = []
    out_faces = []
    for fi, alive in enumerate(alive_f):
        if not alive:
            continue
        t = tri_verts[fi]
        if t[0] == t[1] or t[1] == t[2] or t[0] == t[2]:
            continue
        nt = []
        for idx_v in t:
            if idx_v not in old_to_new:
                old_to_new[idx_v] = len(out_verts)
                out_verts.append(pos[idx_v])
            nt.append(old_to_new[idx_v])
        out_faces.append(nt)

    return np.array(out_verts, dtype=np.float64), np.array(out_faces, dtype=np.int32), max_err


def extract_obb_metadata(item, verts, raw_tris, dec_tris, qem_time_ms, max_qem_err):
    """Muc 3.2.3: Trich xuat hop bao OBB (trong he cuc bo da chuan hoa) va Metadata JSON."""
    vmin = verts.min(axis=0)
    vmax = verts.max(axis=0)
    dims = vmax - vmin
    center = 0.5 * (vmin + vmax)
    extents = 0.5 * dims

    return {
        "id": item["id"],
        "name": item["name"],
        "category": item["category"],
        "model_glb": f"processed_models/{item['id']}.glb",
        "model_obj": f"processed_models/{item['id']}.obj",
        "real_dimensions_m": {
            "w": round(float(dims[0]), 4),
            "h": round(float(dims[1]), 4),
            "l": round(float(dims[2]), 4),
        },
        "obb_local": {
            "center": [round(float(center[0]), 4), round(float(center[1]), 4), round(float(center[2]), 4)],
            "half_extents": [round(float(extents[0]), 4), round(float(extents[1]), 4), round(float(extents[2]), 4)],
        },
        "allowed_support_types": item["allowed_support_types"],
        "clearance_front_m": float(item["clearance_front_m"]),
        "mesh_stats": {
            "raw_triangles": int(raw_tris),
            "decimated_triangles": int(dec_tris),
            "reduction_percent": round(100.0 * (1.0 - dec_tris / max(raw_tris, 1)), 2),
            "qem_time_ms": round(qem_time_ms, 2),
            "max_quadric_error": float(f"{max_qem_err:.3e}"),
        },
    }


def main():
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    data_dir = os.path.join(root, "5. Data")
    raw_dir = os.path.join(data_dir, "raw_models")
    proc_dir = os.path.join(data_dir, "processed_models")
    meta_dir = os.path.join(data_dir, "metadata")
    rep_dir = os.path.join(data_dir, "reports")
    for d in (proc_dir, meta_dir, rep_dir):
        os.makedirs(d, exist_ok=True)

    with open(os.path.join(raw_dir, "raw_manifest.json"), "r", encoding="utf-8") as f:
        manifest = json.load(f)

    catalog_items = []
    csv_rows = []

    for item in manifest:
        raw_obj = os.path.join(raw_dir, item["raw_file"])
        raw_verts, raw_faces = load_obj(raw_obj)
        norm_verts = normalize_mesh(raw_verts, item["source_axis"], item["source_unit_scale"])

        t0 = time.perf_counter()
        dec_verts, dec_faces, max_err = qem_decimate(norm_verts, raw_faces, item["target_triangles"])
        elapsed_ms = (time.perf_counter() - t0) * 1000.0

        # Luu .obj va .glb
        out_obj = os.path.join(proc_dir, f"{item['id']}.obj")
        out_glb = os.path.join(proc_dir, f"{item['id']}.glb")
        save_obj(out_obj, dec_verts, dec_faces)
        save_glb(out_glb, dec_verts, dec_faces, item["base_color_rgba"], name=item["id"])

        meta = extract_obb_metadata(item, dec_verts, len(raw_faces), len(dec_faces), elapsed_ms, max_err)
        catalog_items.append(meta)

        with open(os.path.join(meta_dir, f"{item['id']}.json"), "w", encoding="utf-8") as mf:
            json.dump(meta, mf, indent=2, ensure_ascii=False)

        dims_raw = norm_verts.max(axis=0) - norm_verts.min(axis=0)
        dims_dec = dec_verts.max(axis=0) - dec_verts.min(axis=0)
        dim_err_mm = float(np.max(np.abs(dims_raw - dims_dec)) * 1000.0)
        pivot_y_mm = float(abs(dec_verts[:, 1].min()) * 1000.0)

        csv_rows.append({
            "id": item["id"],
            "raw_verts": len(raw_verts),
            "raw_tris": len(raw_faces),
            "dec_verts": len(dec_verts),
            "dec_tris": len(dec_faces),
            "reduction_pct": meta["mesh_stats"]["reduction_percent"],
            "qem_time_ms": round(elapsed_ms, 2),
            "dim_error_mm": round(dim_err_mm, 4),
            "pivot_y_mm": round(pivot_y_mm, 4),
            "glb_kb": round(os.path.getsize(out_glb) / 1024.0, 2),
        })

        print(
            f"[QEM] {item['id']:14s} | tris {len(raw_faces):5d} -> {len(dec_faces):5d} "
            f"(-{meta['mesh_stats']['reduction_percent']:5.1f}%) | "
            f"t={elapsed_ms:6.1f} ms | dim_err={dim_err_mm:.3f} mm | glb={csv_rows[-1]['glb_kb']:.1f} KB"
        )

    catalog_path = os.path.join(meta_dir, "furniture_catalog.json")
    with open(catalog_path, "w", encoding="utf-8") as cf:
        json.dump({"version": "1.0", "items": catalog_items}, cf, indent=2, ensure_ascii=False)

    csv_path = os.path.join(rep_dir, "qem_decimation_report.csv")
    with open(csv_path, "w", newline="", encoding="utf-8") as rf:
        writer = csv.DictWriter(rf, fieldnames=list(csv_rows[0].keys()))
        writer.writeheader()
        writer.writerows(csv_rows)

    print(f"Saved catalog: {catalog_path}")
    print(f"Saved QEM report: {csv_path}")


if __name__ == "__main__":
    main()


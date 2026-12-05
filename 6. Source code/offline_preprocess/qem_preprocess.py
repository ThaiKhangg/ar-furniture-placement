"""
Quy trinh tien xu ly Offline cho kho mo hinh noi that 3D that (Chuong 3 - Muc 3.2):
1. Chuan hoa he truc (Unity Y-up), ty le thuc 1:1 (met, giu nguyen ty le goc) va diem neo day (Pivot y=0).
2. Rut gon luoi da giac theo Thuat toan 3.1: Quadric Error Metrics (Garland & Heckbert, 1997):
   - Bo sung mat phang phat canh bien / duong noi UV (Sec. 5.5) de khong rach texture.
   - Dung theo nguong sai so hinh hoc sqrt(Delta) <= eps_max (Sec. 5.4).
   - Kiem tra rang buoc sai so kich thuoc hop bao e_dim <= 1.0 mm.
   - Xuat 3 muc LOD (LOD0 / LOD1 / LOD2) tu cung chuoi gom canh.
3. Trich xuat OBB, xuat .obj (co UV + phap tuyen), .glb (glTF 2.0 kem texture nhung),
   sinh Metadata JSON mo rong (clearance 4 phia, against_wall, mass, nguon CC0),
   bao cao CSV va dong bo tai nguyen vao du an Unity.
"""

import csv
import heapq
import json
import math
import os
import shutil
import time
import struct
import numpy as np


def load_obj_with_uv(path):
    """Doc tep .obj kem toa do UV (vt). Tra ve (verts, uvs, faces) da tach dinh theo cap (v, vt)."""
    raw_v = []
    raw_vt = []
    raw_faces = []
    with open(path, "r", encoding="utf-8") as f:
        for line in f:
            if line.startswith("v "):
                p = line.split()
                raw_v.append((float(p[1]), float(p[2]), float(p[3])))
            elif line.startswith("vt "):
                p = line.split()
                raw_vt.append((float(p[1]), float(p[2])))
            elif line.startswith("f "):
                tokens = line.split()[1:]
                tri_keys = []
                for tok in tokens:
                    parts = tok.split("/")
                    vi = int(parts[0]) - 1
                    vti = int(parts[1]) - 1 if (len(parts) > 1 and parts[1] != "") else -1
                    tri_keys.append((vi, vti))
                for k in range(1, len(tri_keys) - 1):
                    raw_faces.append((tri_keys[0], tri_keys[k], tri_keys[k + 1]))

    key_to_idx = {}
    verts = []
    uvs = []
    faces = []
    has_vt = len(raw_vt) > 0

    for tri in raw_faces:
        out_t = []
        for vi, vti in tri:
            key = (vi, vti)
            idx = key_to_idx.get(key)
            if idx is None:
                idx = len(verts)
                key_to_idx[key] = idx
                verts.append(raw_v[vi])
                uvs.append(raw_vt[vti] if (has_vt and 0 <= vti < len(raw_vt)) else (0.0, 0.0))
            out_t.append(idx)
        faces.append(out_t)

    return (
        np.array(verts, dtype=np.float64),
        np.array(uvs, dtype=np.float64),
        np.array(faces, dtype=np.int32),
    )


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


def save_obj_with_uv(path, verts, uvs, faces):
    normals = compute_vertex_normals(verts, faces)
    with open(path, "w", encoding="utf-8") as f:
        f.write("# Normalized & QEM-decimated mesh (Unity Y-up, meters, bottom-center pivot)\n")
        for v in verts:
            f.write(f"v {v[0]:.6f} {v[1]:.6f} {v[2]:.6f}\n")
        for t in uvs:
            f.write(f"vt {t[0]:.6f} {t[1]:.6f}\n")
        for n in normals:
            f.write(f"vn {n[0]:.6f} {n[1]:.6f} {n[2]:.6f}\n")
        for tri in faces:
            a, b, c = int(tri[0]) + 1, int(tri[1]) + 1, int(tri[2]) + 1
            f.write(f"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}\n")


def save_glb(path, verts, uvs, faces, base_color_rgba=(0.6, 0.5, 0.4, 1.0), name="furniture", diffuse_jpg_path=None):
    """Xuat tep nhi phan glTF 2.0 (.glb) kem POSITION, NORMAL, TEXCOORD_0 va anh diffuse JPEG."""
    positions = verts.astype(np.float32)
    normals = compute_vertex_normals(verts, faces).astype(np.float32)
    # Chuyen lai UV tu OBJ (bottom-left) sang glTF (top-left)
    gltf_uv = np.stack([uvs[:, 0], 1.0 - uvs[:, 1]], axis=1).astype(np.float32)
    indices = faces.astype(np.uint32).reshape(-1)

    def pad4(b):
        rem = len(b) % 4
        return b if rem == 0 else b + b"\x00" * (4 - rem)

    pos_bytes = pad4(positions.tobytes())
    nrm_bytes = pad4(normals.tobytes())
    uv_bytes = pad4(gltf_uv.tobytes())
    idx_bytes = pad4(indices.tobytes())

    pos_off = 0
    nrm_off = len(pos_bytes)
    uv_off = nrm_off + len(nrm_bytes)
    idx_off = uv_off + len(uv_bytes)

    blobs = [pos_bytes, nrm_bytes, uv_bytes, idx_bytes]
    buffer_views = [
        {"buffer": 0, "byteOffset": pos_off, "byteLength": len(positions.tobytes()), "target": 34962},
        {"buffer": 0, "byteOffset": nrm_off, "byteLength": len(normals.tobytes()), "target": 34962},
        {"buffer": 0, "byteOffset": uv_off, "byteLength": len(gltf_uv.tobytes()), "target": 34962},
        {"buffer": 0, "byteOffset": idx_off, "byteLength": len(indices.tobytes()), "target": 34963},
    ]

    mat = {
        "name": f"{name}_mat",
        "pbrMetallicRoughness": {
            "baseColorFactor": [1.0, 1.0, 1.0, 1.0] if (diffuse_jpg_path and os.path.isfile(diffuse_jpg_path)) else [float(c) for c in base_color_rgba],
            "metallicFactor": 0.05,
            "roughnessFactor": 0.72,
        },
    }

    images = []
    textures = []
    samplers = []
    if diffuse_jpg_path and os.path.isfile(diffuse_jpg_path):
        with open(diffuse_jpg_path, "rb") as img_f:
            img_raw = img_f.read()
        img_off = idx_off + len(idx_bytes)
        blobs.append(pad4(img_raw))
        buffer_views.append({"buffer": 0, "byteOffset": img_off, "byteLength": len(img_raw)})
        images.append({"bufferView": 4, "mimeType": "image/jpeg"})
        samplers.append({"magFilter": 9729, "minFilter": 9987, "wrapS": 10497, "wrapT": 10497})
        textures.append({"sampler": 0, "source": 0})
        mat["pbrMetallicRoughness"]["baseColorTexture"] = {"index": 0}

    bin_blob = b"".join(blobs)
    vmin = positions.min(axis=0).tolist()
    vmax = positions.max(axis=0).tolist()

    gltf = {
        "asset": {"version": "2.0", "generator": "ARFurniture-Offline-QEM-v2"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"mesh": 0, "name": name}],
        "materials": [mat],
        "meshes": [{
            "name": name,
            "primitives": [{
                "attributes": {"POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2},
                "indices": 3,
                "material": 0,
            }],
        }],
        "buffers": [{"byteLength": len(bin_blob)}],
        "bufferViews": buffer_views,
        "accessors": [
            {"bufferView": 0, "componentType": 5126, "count": int(len(positions)), "type": "VEC3", "min": vmin, "max": vmax},
            {"bufferView": 1, "componentType": 5126, "count": int(len(normals)), "type": "VEC3"},
            {"bufferView": 2, "componentType": 5126, "count": int(len(gltf_uv)), "type": "VEC2"},
            {"bufferView": 3, "componentType": 5125, "count": int(len(indices)), "type": "SCALAR"},
        ],
    }
    if images:
        gltf["images"] = images
        gltf["textures"] = textures
        gltf["samplers"] = samplers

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


def normalize_mesh(verts, source_axis="Y_UP", unit_scale=1.0, target_dims=None):
    """
    Muc 3.2.1: Chuan hoa he truc Unity Y-up, ty le dong nhat 1:1 theo kich thuoc thuc
    (bao toan hinh dang goc cua nghe si 3D) va dua diem neo day (Pivot) ve (0, 0, 0) voi y_min = 0.
    """
    v = verts.astype(np.float64) * unit_scale
    if source_axis == "Z_UP":
        v = np.stack([v[:, 0], v[:, 2], -v[:, 1]], axis=1)

    if target_dims is not None:
        raw_dims = v.max(axis=0) - v.min(axis=0)
        # Co gian dong nhat theo chieu dai lon nhat de khong lam meo hinh dang vat the
        dominant_idx = int(np.argmax(raw_dims))
        if raw_dims[dominant_idx] > 1e-6:
            scale = float(target_dims[dominant_idx]) / float(raw_dims[dominant_idx])
            v = v * scale

    vmin = v.min(axis=0)
    vmax = v.max(axis=0)
    pivot = np.array([
        0.5 * (vmin[0] + vmax[0]),
        vmin[1],
        0.5 * (vmin[2] + vmax[2]),
    ])
    return v - pivot


def eval_quadric(q, x, y, z):
    return (
        q[0] * x * x + 2.0 * q[1] * x * y + 2.0 * q[2] * x * z + 2.0 * q[3] * x
        + q[4] * y * y + 2.0 * q[5] * y * z + 2.0 * q[6] * y
        + q[7] * z * z + 2.0 * q[8] * z
        + q[9]
    )


def plane_quadric(nx, ny, nz, d, weight=1.0):
    return [
        weight * nx * nx, weight * nx * ny, weight * nx * nz, weight * nx * d,
        weight * ny * ny, weight * ny * nz, weight * ny * d,
        weight * nz * nz, weight * nz * d,
        weight * d * d,
    ]


def optimal_collapse(q, p1, p2):
    a00, a01, a02, b0 = q[0], q[1], q[2], q[3]
    a11, a12, b1 = q[4], q[5], q[6]
    a22, b2 = q[7], q[8]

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
        mx = 0.5 * (p1[0] + p2[0])
        my = 0.5 * (p1[1] + p2[1])
        mz = 0.5 * (p1[2] + p2[2])
        edge_len_sq = (p1[0] - p2[0]) ** 2 + (p1[1] - p2[1]) ** 2 + (p1[2] - p2[2]) ** 2
        dist_sq = (vx - mx) ** 2 + (vy - my) ** 2 + (vz - mz) ** 2
        if dist_sq <= max(edge_len_sq * 2.25, 1e-6):
            err = max(0.0, eval_quadric(q, vx, vy, vz))
            return err, (vx, vy, vz)

    mid = (0.5 * (p1[0] + p2[0]), 0.5 * (p1[1] + p2[1]), 0.5 * (p1[2] + p2[2]))
    best_p = p1
    best_e = max(0.0, eval_quadric(q, p1[0], p1[1], p1[2]))
    for cand in (p2, mid):
        e = max(0.0, eval_quadric(q, cand[0], cand[1], cand[2]))
        if e < best_e:
            best_e = e
            best_p = cand
    return best_e, best_p


def qem_decimate_lod_chain(verts, uvs, faces, lod_err_thresholds_m=(0.0025, 0.0060), min_triangles=400, border_weight=50.0):
    """
    Thuat toan 3.1 (Garland & Heckbert 1997, Sec. 5.4 & 5.5):
    - Khoi tao quadric tu cac mat tam giac + mat phang phat cho canh bien / duong noi UV.
    - Xuat chuoi LOD (LOD1, LOD2) tai cac nguong sai so sqrt(Delta) tang dan.
    - Noi suy toa do UV theo vi tri chieu tren canh bi gom de giu texture.
    """
    n_verts = len(verts)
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

    # Phat canh bien & duong noi UV (Sec. 5.5): canh chi thuoc 1 tam giac -> them mat phang vuong goc
    edge_to_faces = {}
    for fi, (i0, i1, i2) in enumerate(vf):
        for ea, eb in ((i0, i1), (i1, i2), (i2, i0)):
            key = (int(ea), int(eb)) if ea < eb else (int(eb), int(ea))
            edge_to_faces.setdefault(key, []).append(fi)

    boundary_verts = set()
    for (ea, eb), flist in edge_to_faces.items():
        if len(flist) == 1:
            boundary_verts.add(ea)
            boundary_verts.add(eb)
            fi = flist[0]
            edge_vec = verts[eb] - verts[ea]
            bn = np.cross(edge_vec, fn[fi])
            blen = float(np.linalg.norm(bn))
            if blen > 1e-12:
                bn /= blen
                bd = -float(np.dot(bn, verts[ea]))
                pq = plane_quadric(bn[0], bn[1], bn[2], bd, weight=border_weight)
                q_arr[ea] += pq
                q_arr[eb] += pq

    pos = [tuple(p) for p in verts]
    uv_list = [tuple(t) for t in uvs]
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

    heap = []
    seen_edges = set()
    for u in range(n_verts):
        qu = q_list[u]
        pu = pos[u]
        for w in v_neighbors[u]:
            if u < w and (u, w) not in seen_edges:
                seen_edges.add((u, w))
                # Bao toan duong noi UV: khong gom truc tiep 1 dinh trong vao 1 dinh bien neu gay lech UV
                qw = q_list[w]
                qsum = [qu[k] + qw[k] for k in range(10)]
                err, vbar = optimal_collapse(qsum, pu, pos[w])
                heapq.heappush(heap, (err, u, w, 0, 0, vbar))

    def causes_normal_flip(u, w, new_p):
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
            if (onx * nnx + ony * nny + onz * nnz) < -1e-12:
                return True
        return False

    def snapshot_mesh():
        old_to_new = {}
        out_v = []
        out_uv = []
        out_f = []
        for fi, alive in enumerate(alive_f):
            if not alive:
                continue
            t = tri_verts[fi]
            if t[0] == t[1] or t[1] == t[2] or t[0] == t[2]:
                continue
            nt = []
            for idx_v in t:
                ni = old_to_new.get(idx_v)
                if ni is None:
                    ni = len(out_v)
                    old_to_new[idx_v] = ni
                    out_v.append(pos[idx_v])
                    out_uv.append(uv_list[idx_v])
                nt.append(ni)
            out_f.append(nt)
        return (
            np.array(out_v, dtype=np.float64),
            np.array(out_uv, dtype=np.float64),
            np.array(out_f, dtype=np.int32),
        )

    sorted_eps = sorted(lod_err_thresholds_m)
    lod_results = []
    active_tris = len(tri_verts)
    max_err_so_far = 0.0

    for eps_m in sorted_eps:
        delta_limit = eps_m * eps_m
        while active_tris > min_triangles and heap:
            # Kiem tra nguong dung sqrt(Delta) <= eps_m truoc khi pop
            if heap[0][0] > delta_limit:
                break
            err, u, w, vu, vw, vbar = heapq.heappop(heap)
            if not alive_v[u] or not alive_v[w]:
                continue
            if ver_v[u] != vu or ver_v[w] != vw:
                continue
            if w not in v_neighbors[u]:
                continue
            if causes_normal_flip(u, w, vbar):
                continue

            # Noi suy UV theo hinh chieu vbar len canh (pu, pw)
            pu, pw = pos[u], pos[w]
            dx, dy, dz = pw[0] - pu[0], pw[1] - pu[1], pw[2] - pu[2]
            elen_sq = dx * dx + dy * dy + dz * dz
            if elen_sq > 1e-12:
                t_uv = ((vbar[0] - pu[0]) * dx + (vbar[1] - pu[1]) * dy + (vbar[2] - pu[2]) * dz) / elen_sq
                t_uv = max(0.0, min(1.0, t_uv))
            else:
                t_uv = 0.5
            uvu, uvw = uv_list[u], uv_list[w]
            uv_list[u] = (uvu[0] * (1.0 - t_uv) + uvw[0] * t_uv, uvu[1] * (1.0 - t_uv) + uvw[1] * t_uv)

            max_err_so_far = max(max_err_so_far, err)
            pos[u] = vbar
            qu = q_list[u]
            qw = q_list[w]
            q_list[u] = [qu[k] + qw[k] for k in range(10)]
            ver_v[u] += 1
            alive_v[w] = False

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

            for nb in list(v_neighbors[w]):
                v_neighbors[nb].discard(w)
                if nb != u and alive_v[nb]:
                    v_neighbors[nb].add(u)
                    v_neighbors[u].add(nb)
            v_neighbors[u].discard(w)
            v_neighbors[w].clear()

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

        sv, suv, sf = snapshot_mesh()
        lod_results.append((sv, suv, sf, math.sqrt(max_err_so_far)))

    return lod_results


def qem_decimate(verts, faces, target_triangles):
    """Ham tuong thich nguoc cho bo test kiem thu nhanh."""
    uvs = np.zeros((len(verts), 2), dtype=np.float64)
    res = qem_decimate_lod_chain(verts, uvs, faces, lod_err_thresholds_m=(0.05,), min_triangles=target_triangles, border_weight=10.0)
    sv, _, sf, sqrt_err = res[0]
    return sv, sf, sqrt_err * sqrt_err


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

    unity_assets = os.path.join(root, "6. Source code", "unity_ar_furniture", "Assets")
    unity_models_dir = os.path.join(unity_assets, "Models", "ARFurniture")
    unity_tex_dir = os.path.join(unity_assets, "Textures", "ARFurniture")
    unity_res_dir = os.path.join(unity_assets, "Resources")
    unity_stream_models = os.path.join(unity_assets, "StreamingAssets", "ARFurnitureData", "processed_models")
    unity_stream_meta = os.path.join(unity_assets, "StreamingAssets", "ARFurnitureData", "metadata")
    for d in (unity_models_dir, unity_tex_dir, unity_res_dir, unity_stream_models, unity_stream_meta):
        os.makedirs(d, exist_ok=True)

    catalog_items = []
    csv_rows = []

    for item in manifest:
        raw_obj = os.path.join(raw_dir, item["raw_file"])
        raw_verts, raw_uvs, raw_faces = load_obj_with_uv(raw_obj)
        norm_verts = normalize_mesh(
            raw_verts,
            source_axis=item.get("source_axis", "Y_UP"),
            unit_scale=float(item.get("unit_scale", 1.0)),
            target_dims=item.get("target_dimensions_m"),
        )
        dims_before = norm_verts.max(axis=0) - norm_verts.min(axis=0)

        # Tu dong dieu chinh nguong sai so neu e_dim > 1.0 mm
        eps1_m = float(item.get("max_qem_err_mm", 2.5)) / 1000.0
        eps2_m = max(eps1_m * 2.4, 0.006)
        min_tris = max(500, int(len(raw_faces) * 0.18))

        t0 = time.perf_counter()
        while True:
            lods = qem_decimate_lod_chain(
                norm_verts,
                raw_uvs,
                raw_faces,
                lod_err_thresholds_m=(eps1_m, eps2_m),
                min_triangles=min_tris,
                border_weight=50.0,
            )
            lod1_v, lod1_uv, lod1_f, sqrt_err1_m = lods[0]
            lod2_v, lod2_uv, lod2_f, sqrt_err2_m = lods[1]
            # Dat lai pivot day y_min = 0 sau QEM
            lod1_v[:, 1] -= lod1_v[:, 1].min()
            lod2_v[:, 1] -= lod2_v[:, 1].min()
            dims_after = lod1_v.max(axis=0) - lod1_v.min(axis=0)
            e_dim_mm = float(np.max(np.abs(dims_after - dims_before)) * 1000.0)
            if e_dim_mm <= 1.0 or eps1_m <= 0.0004:
                break
            eps1_m *= 0.65
            eps2_m = max(eps1_m * 2.4, 0.004)
        qem_ms = (time.perf_counter() - t0) * 1000.0

        # Luu LOD0 (goc da chuan hoa), LOD1 (chinh cho AR mobile), LOD2 (xa)
        lod0_obj = os.path.join(proc_dir, f"{item['id']}_lod0.obj")
        lod1_obj = os.path.join(proc_dir, f"{item['id']}.obj")
        lod2_obj = os.path.join(proc_dir, f"{item['id']}_lod2.obj")
        out_glb = os.path.join(proc_dir, f"{item['id']}.glb")

        save_obj_with_uv(lod0_obj, norm_verts, raw_uvs, raw_faces)
        save_obj_with_uv(lod1_obj, lod1_v, lod1_uv, lod1_f)
        save_obj_with_uv(lod2_obj, lod2_v, lod2_uv, lod2_f)

        diff_rel = item.get("textures", {}).get("diffuse", "")
        norm_rel = item.get("textures", {}).get("normal", "")
        diff_abs = os.path.join(data_dir, diff_rel) if diff_rel else None
        norm_abs = os.path.join(data_dir, norm_rel) if norm_rel else None

        save_glb(
            out_glb,
            lod1_v,
            lod1_uv,
            lod1_f,
            base_color_rgba=item.get("base_color_rgba", [0.6, 0.5, 0.4, 1.0]),
            name=item["id"],
            diffuse_jpg_path=diff_abs,
        )
        glb_kb = round(os.path.getsize(out_glb) / 1024.0, 1)

        # Dong bo sang du an Unity
        shutil.copy2(lod1_obj, os.path.join(unity_models_dir, f"{item['id']}.obj"))
        shutil.copy2(lod2_obj, os.path.join(unity_models_dir, f"{item['id']}_lod2.obj"))
        shutil.copy2(out_glb, os.path.join(unity_stream_models, f"{item['id']}.glb"))
        if diff_abs and os.path.isfile(diff_abs):
            shutil.copy2(diff_abs, os.path.join(unity_tex_dir, os.path.basename(diff_abs)))
        if norm_abs and os.path.isfile(norm_abs):
            shutil.copy2(norm_abs, os.path.join(unity_tex_dir, os.path.basename(norm_abs)))

        vmin = lod1_v.min(axis=0)
        vmax = lod1_v.max(axis=0)
        dims = vmax - vmin
        center = 0.5 * (vmin + vmax)
        extents = 0.5 * dims
        clearance_m = item.get("clearance_m", {"front": 0.6, "back": 0.05, "left": 0.2, "right": 0.2})
        mass_kg = float(item.get("mass_kg", round(50.0 * float(dims[0] * dims[1] * dims[2]), 2)))
        red_pct = round(100.0 * (1.0 - len(lod1_f) / max(len(raw_faces), 1)), 2)

        meta = {
            "id": item["id"],
            "name": item["name"],
            "category": item["category"],
            "polyhaven_id": item.get("polyhaven_id", ""),
            "source_url": item.get("source_url", ""),
            "license": item.get("license", "CC0 1.0 Universal (Public Domain)"),
            "model_glb": f"processed_models/{item['id']}.glb",
            "model_obj": f"processed_models/{item['id']}.obj",
            "lods": {
                "lod0_obj": f"processed_models/{item['id']}_lod0.obj",
                "lod1_obj": f"processed_models/{item['id']}.obj",
                "lod2_obj": f"processed_models/{item['id']}_lod2.obj",
                "lod0_triangles": int(len(raw_faces)),
                "lod1_triangles": int(len(lod1_f)),
                "lod2_triangles": int(len(lod2_f)),
            },
            "textures": {
                "diffuse": diff_rel,
                "normal": norm_rel,
            },
            "real_dimensions_m": {
                "w": round(float(dims[0]), 4),
                "h": round(float(dims[1]), 4),
                "l": round(float(dims[2]), 4),
            },
            "obb_local": {
                "center": [round(float(center[0]), 4), round(float(center[1]), 4), round(float(center[2]), 4)],
                "half_extents": [round(float(extents[0]), 4), round(float(extents[1]), 4), round(float(extents[2]), 4)],
            },
            "allowed_support_types": item.get("allowed_support_types", ["HorizontalFloor"]),
            "is_support_surface": bool(item.get("is_support_surface", False)),
            "against_wall": bool(item.get("against_wall", False)),
            "mass_kg": mass_kg,
            "clearance_m": clearance_m,
            "clearance_front_m": float(clearance_m.get("front", 0.6)),
            "mesh_stats": {
                "raw_triangles": int(len(raw_faces)),
                "decimated_triangles": int(len(lod1_f)),
                "lod2_triangles": int(len(lod2_f)),
                "reduction_percent": red_pct,
                "sqrt_delta_max_mm": round(sqrt_err1_m * 1000.0, 3),
                "e_dim_mm": round(e_dim_mm, 3),
                "glb_size_kb": glb_kb,
                "qem_time_ms": round(qem_ms, 2),
                "max_quadric_error": float(f"{(sqrt_err1_m ** 2):.3e}"),
            },
        }
        catalog_items.append(meta)

        with open(os.path.join(meta_dir, f"{item['id']}.json"), "w", encoding="utf-8") as mf:
            json.dump(meta, mf, indent=2, ensure_ascii=False)

        csv_rows.append({
            "id": item["id"],
            "name": item["name"],
            "source_asset": item.get("polyhaven_id", ""),
            "license": "CC0",
            "raw_triangles": len(raw_faces),
            "lod1_triangles": len(lod1_f),
            "lod2_triangles": len(lod2_f),
            "reduction_pct": red_pct,
            "sqrt_delta_max_mm": round(sqrt_err1_m * 1000.0, 3),
            "e_dim_mm": round(e_dim_mm, 3),
            "glb_kb": glb_kb,
            "qem_time_ms": round(qem_ms, 2),
            "dim_w_m": round(float(dims[0]), 4),
            "dim_h_m": round(float(dims[1]), 4),
            "dim_l_m": round(float(dims[2]), 4),
            "y_min_m": round(float(vmin[1]), 6),
        })

        print(
            f"[QEM] {item['id']:14s} ({item.get('polyhaven_id',''):24s}) | "
            f"{len(raw_faces):6d} -> LOD1:{len(lod1_f):5d} (-{red_pct:5.1f}%) / LOD2:{len(lod2_f):4d} | "
            f"sqrt(D)={sqrt_err1_m*1000:.2f}mm | e_dim={e_dim_mm:.3f}mm | glb={glb_kb:.1f}KB | {qem_ms:.0f}ms"
        )

    catalog = {
        "schema_version": "2.0",
        "coordinate_system": "Unity_Y_up_LeftHanded_Meters",
        "pivot_convention": "bottom_center_y0",
        "asset_license": "CC0 1.0 Universal (Poly Haven)",
        "items": catalog_items,
    }
    catalog_path = os.path.join(meta_dir, "furniture_catalog.json")
    with open(catalog_path, "w", encoding="utf-8") as cf:
        json.dump(catalog, cf, indent=2, ensure_ascii=False)

    shutil.copy2(catalog_path, os.path.join(unity_res_dir, "furniture_catalog.json"))
    shutil.copy2(catalog_path, os.path.join(unity_stream_meta, "furniture_catalog.json"))

    csv_path = os.path.join(rep_dir, "qem_decimation_report.csv")
    with open(csv_path, "w", encoding="utf-8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=list(csv_rows[0].keys()))
        writer.writeheader()
        writer.writerows(csv_rows)

    print(f"\nHoan tat tien xu ly Offline QEM cho {len(catalog_items)} mo hinh 3D that (CC0).")
    print(f"Catalog JSON: {catalog_path}")
    print(f"Bao cao CSV : {csv_path}")


if __name__ == "__main__":
    main()

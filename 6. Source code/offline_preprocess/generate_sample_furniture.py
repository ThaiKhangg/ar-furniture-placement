"""
Sinh bộ 6 mô hình nội thất 3D lưới dày (high-poly) phục vụ kiểm thử quy trình
tiền xử lý Offline (chuẩn hóa trục/tỷ lệ/pivot, rút gọn lưới QEM và trích xuất OBB).

Mô hình đầu ra được lưu cố ý theo hệ trục Z-up, đơn vị cm và lệch gốc tọa độ
như các tệp tải thô từ kho 3D để bước tiền xử lý thực hiện chuẩn hóa đầy đủ.
"""

import json
import os
import numpy as np


def make_subdivided_box(cx, cy, cz, sx, sy, sz, nx, ny, nz):
    """Tạo một khối hộp có lưới chia mịn (nx, ny, nz) theo từng trục (đơn vị mét, Y-up)."""
    verts = []
    faces = []

    def add_grid(origin, u_vec, v_vec, nu, nv, flip=False):
        base = len(verts)
        for j in range(nv + 1):
            tv = j / nv
            for i in range(nu + 1):
                tu = i / nu
                p = origin + tu * u_vec + tv * v_vec
                verts.append(p)
        for j in range(nv):
            for i in range(nu):
                v00 = base + j * (nu + 1) + i
                v10 = v00 + 1
                v01 = v00 + (nu + 1)
                v11 = v01 + 1
                if not flip:
                    faces.append((v00, v10, v11))
                    faces.append((v00, v11, v01))
                else:
                    faces.append((v00, v11, v10))
                    faces.append((v00, v01, v11))

    x0, y0, z0 = cx - sx * 0.5, cy - sy * 0.5, cz - sz * 0.5
    vx = np.array([sx, 0.0, 0.0])
    vy = np.array([0.0, sy, 0.0])
    vz = np.array([0.0, 0.0, sz])

    # 6 mặt hộp hướng pháp tuyến ra ngoài
    add_grid(np.array([x0, y0, z0 + sz]), vx, vy, nx, ny, flip=False)        # +Z
    add_grid(np.array([x0, y0, z0]), vx, vy, nx, ny, flip=True)              # -Z
    add_grid(np.array([x0 + sx, y0, z0]), vz, vy, nz, ny, flip=True)         # +X
    add_grid(np.array([x0, y0, z0]), vz, vy, nz, ny, flip=False)             # -X
    add_grid(np.array([x0, y0 + sy, z0]), vx, vz, nx, nz, flip=True)         # +Y
    add_grid(np.array([x0, y0, z0]), vx, vz, nx, nz, flip=False)             # -Y

    return np.array(verts, dtype=np.float64), np.array(faces, dtype=np.int32)


def merge_parts(parts):
    """Gộp nhiều khối thành một lưới chung và hợp nhất các đỉnh trùng khít."""
    all_v = []
    all_f = []
    offset = 0
    for v, f in parts:
        all_v.append(v)
        all_f.append(f + offset)
        offset += len(v)
    verts = np.vstack(all_v)
    faces = np.vstack(all_f)

    # Gộp các đỉnh trùng nhau ở ranh giới mặt để QEM có liên kết cạnh đúng
    quant = np.round(verts * 1e5).astype(np.int64)
    _, unique_idx, inv_idx = np.unique(quant, axis=0, return_index=True, return_inverse=True)
    new_verts = verts[unique_idx]
    new_faces = inv_idx[faces]
    # Bỏ tam giác suy biến
    valid = (new_faces[:, 0] != new_faces[:, 1]) & (new_faces[:, 1] != new_faces[:, 2]) & (new_faces[:, 0] != new_faces[:, 2])
    return new_verts, new_faces[valid]


def build_sofa_3seat():
    """Sofa 3 chỗ: rộng 2.20m, cao 0.85m, sâu 0.90m."""
    parts = [
        # Đế nệm ngồi
        make_subdivided_box(0.0, 0.28, 0.05, 1.84, 0.28, 0.78, 38, 12, 22),
        # Tựa lưng
        make_subdivided_box(0.0, 0.56, -0.35, 1.84, 0.58, 0.20, 38, 20, 8),
        # Tay vịn trái/phải
        make_subdivided_box(-1.01, 0.39, 0.0, 0.18, 0.50, 0.90, 8, 16, 24),
        make_subdivided_box(1.01, 0.39, 0.0, 0.18, 0.50, 0.90, 8, 16, 24),
        # 4 chân ghế
        make_subdivided_box(-0.98, 0.07, 0.36, 0.08, 0.14, 0.08, 5, 6, 5),
        make_subdivided_box(0.98, 0.07, 0.36, 0.08, 0.14, 0.08, 5, 6, 5),
        make_subdivided_box(-0.98, 0.07, -0.36, 0.08, 0.14, 0.08, 5, 6, 5),
        make_subdivided_box(0.98, 0.07, -0.36, 0.08, 0.14, 0.08, 5, 6, 5),
    ]
    return merge_parts(parts)


def build_coffee_table():
    """Bàn trà: rộng 1.20m, cao 0.45m, sâu 0.65m."""
    parts = [
        # Mặt bàn trên
        make_subdivided_box(0.0, 0.425, 0.0, 1.20, 0.05, 0.65, 44, 6, 28),
        # Kệ đỡ dưới
        make_subdivided_box(0.0, 0.18, 0.0, 1.06, 0.03, 0.52, 34, 4, 22),
        # 4 chân bàn
        make_subdivided_box(-0.54, 0.20, 0.27, 0.06, 0.40, 0.06, 6, 20, 6),
        make_subdivided_box(0.54, 0.20, 0.27, 0.06, 0.40, 0.06, 6, 20, 6),
        make_subdivided_box(-0.54, 0.20, -0.27, 0.06, 0.40, 0.06, 6, 20, 6),
        make_subdivided_box(0.54, 0.20, -0.27, 0.06, 0.40, 0.06, 6, 20, 6),
    ]
    return merge_parts(parts)


def build_armchair():
    """Ghế đơn phòng khách: rộng 0.88m, cao 0.82m, sâu 0.84m."""
    parts = [
        make_subdivided_box(0.0, 0.28, 0.04, 0.60, 0.26, 0.72, 28, 12, 26),
        make_subdivided_box(0.0, 0.55, -0.32, 0.60, 0.54, 0.20, 28, 22, 10),
        make_subdivided_box(-0.37, 0.39, 0.0, 0.14, 0.48, 0.84, 8, 20, 26),
        make_subdivided_box(0.37, 0.39, 0.0, 0.14, 0.48, 0.84, 8, 20, 26),
        make_subdivided_box(-0.35, 0.075, 0.33, 0.06, 0.15, 0.06, 5, 8, 5),
        make_subdivided_box(0.35, 0.075, 0.33, 0.06, 0.15, 0.06, 5, 8, 5),
        make_subdivided_box(-0.35, 0.075, -0.33, 0.06, 0.15, 0.06, 5, 8, 5),
        make_subdivided_box(0.35, 0.075, -0.33, 0.06, 0.15, 0.06, 5, 8, 5),
    ]
    return merge_parts(parts)


def build_tv_cabinet():
    """Kệ TV: rộng 1.80m, cao 0.52m, sâu 0.44m."""
    parts = [
        # Thân tủ chính
        make_subdivided_box(0.0, 0.31, 0.0, 1.80, 0.38, 0.44, 48, 20, 20),
        # Viền mặt trên
        make_subdivided_box(0.0, 0.51, 0.0, 1.80, 0.02, 0.44, 36, 4, 16),
        # 4 chân kệ
        make_subdivided_box(-0.82, 0.06, 0.16, 0.06, 0.12, 0.06, 6, 8, 6),
        make_subdivided_box(0.82, 0.06, 0.16, 0.06, 0.12, 0.06, 6, 8, 6),
        make_subdivided_box(-0.82, 0.06, -0.16, 0.06, 0.12, 0.06, 6, 8, 6),
        make_subdivided_box(0.82, 0.06, -0.16, 0.06, 0.12, 0.06, 6, 8, 6),
    ]
    return merge_parts(parts)


def build_dining_table():
    """Bàn ăn 4 chỗ: rộng 1.40m, cao 0.75m, sâu 0.85m."""
    parts = [
        make_subdivided_box(0.0, 0.725, 0.0, 1.40, 0.05, 0.85, 48, 6, 30),
        # Khung yếm bàn
        make_subdivided_box(0.0, 0.66, 0.36, 1.24, 0.08, 0.03, 30, 6, 3),
        make_subdivided_box(0.0, 0.66, -0.36, 1.24, 0.08, 0.03, 30, 6, 3),
        # 4 chân bàn
        make_subdivided_box(-0.62, 0.35, 0.35, 0.07, 0.70, 0.07, 6, 26, 6),
        make_subdivided_box(0.62, 0.35, 0.35, 0.07, 0.70, 0.07, 6, 26, 6),
        make_subdivided_box(-0.62, 0.35, -0.35, 0.07, 0.70, 0.07, 6, 26, 6),
        make_subdivided_box(0.62, 0.35, -0.35, 0.07, 0.70, 0.07, 6, 26, 6),
    ]
    return merge_parts(parts)


def build_bookshelf():
    """Kệ sách đứng: rộng 0.80m, cao 1.80m, sâu 0.34m."""
    parts = [
        # Hai vách hông
        make_subdivided_box(-0.385, 0.90, 0.0, 0.03, 1.80, 0.34, 4, 40, 14),
        make_subdivided_box(0.385, 0.90, 0.0, 0.03, 1.80, 0.34, 4, 40, 14),
        # Tấm hậu phía sau
        make_subdivided_box(0.0, 0.90, -0.16, 0.74, 1.80, 0.02, 22, 34, 3),
    ]
    # 6 đợt kệ ngang
    for y_shelf in (0.04, 0.39, 0.74, 1.09, 1.44, 1.785):
        parts.append(make_subdivided_box(0.0, y_shelf, 0.0, 0.74, 0.03, 0.32, 22, 3, 12))
    return merge_parts(parts)


def to_raw_cad_space(verts_yup_m):
    """
    Chuyển ngược sang hệ trục Z-up, đơn vị cm và dịch lệch gốc tọa độ
    để mô phỏng tệp 3D thô tải từ nguồn ngoài trước khi tiền xử lý.
    """
    x = verts_yup_m[:, 0] * 100.0 + 35.0
    y = -verts_yup_m[:, 2] * 100.0 - 18.0
    z = verts_yup_m[:, 1] * 100.0 + 12.0
    return np.stack([x, y, z], axis=1)


def save_obj(path, verts, faces):
    with open(path, "w", encoding="utf-8") as f:
        f.write("# Raw furniture mesh (Z-up, cm)\n")
        for v in verts:
            f.write(f"v {v[0]:.6f} {v[1]:.6f} {v[2]:.6f}\n")
        for tri in faces:
            f.write(f"f {tri[0]+1} {tri[1]+1} {tri[2]+1}\n")


SPECS = [
    {
        "id": "sofa_3seat",
        "name": "Sofa 3 cho ngoi",
        "category": "sofa",
        "builder": build_sofa_3seat,
        "target_tris": 6000,
        "allowed_support_types": ["HorizontalUp"],
        "clearance_front_m": 0.60,
        "base_color_rgba": [0.34, 0.42, 0.47, 1.0],
    },
    {
        "id": "coffee_table",
        "name": "Ban tra phong khach",
        "category": "table",
        "builder": build_coffee_table,
        "target_tris": 5000,
        "allowed_support_types": ["HorizontalUp"],
        "clearance_front_m": 0.45,
        "base_color_rgba": [0.56, 0.41, 0.28, 1.0],
    },
    {
        "id": "armchair",
        "name": "Ghe don thu gian",
        "category": "chair",
        "builder": build_armchair,
        "target_tris": 5000,
        "allowed_support_types": ["HorizontalUp"],
        "clearance_front_m": 0.50,
        "base_color_rgba": [0.68, 0.54, 0.36, 1.0],
    },
    {
        "id": "tv_cabinet",
        "name": "Ke TV phong khach",
        "category": "cabinet",
        "builder": build_tv_cabinet,
        "target_tris": 5000,
        "allowed_support_types": ["HorizontalUp"],
        "clearance_front_m": 0.50,
        "base_color_rgba": [0.46, 0.33, 0.23, 1.0],
    },
    {
        "id": "dining_table",
        "name": "Ban an 4 cho",
        "category": "table",
        "builder": build_dining_table,
        "target_tris": 5500,
        "allowed_support_types": ["HorizontalUp"],
        "clearance_front_m": 0.75,
        "base_color_rgba": [0.62, 0.46, 0.30, 1.0],
    },
    {
        "id": "bookshelf",
        "name": "Ke sach dung",
        "category": "shelf",
        "builder": build_bookshelf,
        "target_tris": 5500,
        "allowed_support_types": ["HorizontalUp"],
        "clearance_front_m": 0.55,
        "base_color_rgba": [0.50, 0.38, 0.27, 1.0],
    },
]


def main():
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    raw_dir = os.path.join(root, "5. Data", "raw_models")
    os.makedirs(raw_dir, exist_ok=True)

    manifest = []
    for item in SPECS:
        verts_m, faces = item["builder"]()
        raw_verts = to_raw_cad_space(verts_m)
        obj_path = os.path.join(raw_dir, f"{item['id']}.obj")
        save_obj(obj_path, raw_verts, faces)

        dims = verts_m.max(axis=0) - verts_m.min(axis=0)
        manifest.append({
            "id": item["id"],
            "name": item["name"],
            "category": item["category"],
            "raw_file": f"{item['id']}.obj",
            "source_axis": "Z_UP",
            "source_unit_scale": 0.01,
            "target_triangles": item["target_tris"],
            "allowed_support_types": item["allowed_support_types"],
            "clearance_front_m": item["clearance_front_m"],
            "base_color_rgba": item["base_color_rgba"],
            "expected_real_dims_m": {
                "w": round(float(dims[0]), 4),
                "h": round(float(dims[1]), 4),
                "l": round(float(dims[2]), 4),
            },
        })
        print(
            f"[RAW] {item['id']:14s} | verts={len(raw_verts):5d} | tris={len(faces):5d} "
            f"| dims=({dims[0]:.2f}, {dims[1]:.2f}, {dims[2]:.2f}) m"
        )

    manifest_path = os.path.join(raw_dir, "raw_manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
    print(f"Saved raw manifest: {manifest_path}")


if __name__ == "__main__":
    main()

# 6. Source code - Ứng dụng AR bố trí nội thất có ràng buộc không gian (v3)

Thư mục này chứa toàn bộ mã nguồn của đồ án 5.1, xây dựng trên nền các bộ mã nguồn tham khảo (`arfoundation-samples`, `XR-Interaction-Toolkit-Examples`, `arcore-depth-lab`, `glTFast`) theo kiến trúc hai giai đoạn (Offline - Online) đã trình bày ở Chương 3.

## Cấu trúc thư mục

```text
6. Source code/
├── builds/
│   └── ARFurniturePlacement.apk       # Bản cài Android v3 (~36 MB, ARM64, API 24+, ARCore 6.0.8)
├── offline_preprocess/                # Giai đoạn Offline (Python + NumPy + Pillow)
│   ├── download_cc0_furniture.py      # Tải 6 mô hình nội thất 3D thật (Poly Haven CC0) kèm texture PBR
│   ├── qem_preprocess.py              # Chuẩn hóa Y-up 1:1, QEM (phạt cạnh biên/UV, ngưỡng sqrt(Delta), 3 LOD, e_dim<=1mm)
│   └── generate_sample_furniture.py   # Script tạo khối hộp kiểm thử nhanh (giữ tham khảo)
├── unity_ar_furniture/                # Dự án Unity 6 (6000.0.85f2, AR Foundation 6.0.8, ARCore 6.0.8, URP)
│   ├── Assets/
│   │   ├── Materials/                 # Vật liệu URP Lit + ContactShadow + 3 màu mặt phẳng (xanh sàn, cam đồ thật, xanh nhạt tường)
│   │   ├── Models/ARFurniture/        # 6 mô hình 3D thật LOD1 (.obj) + 6 bản LOD2 (_lod2.obj)
│   │   ├── Textures/ARFurniture/      # 6 ảnh Diffuse + 6 ảnh Normal Map (512x512) + contact_shadow.png
│   │   ├── Prefabs/                   # 6 Prefab nội thất (BoxCollider, LODGroup, ContactShadowPlane, Metadata) + ARPlaneVisual
│   │   ├── Resources/                 # furniture_catalog.json (schema 2.0) + Fonts/DejaVuSans*.ttf (tiếng Việt có dấu)
│   │   ├── Scenes/                    # ARFurnitureDemo.unity
│   │   ├── Settings/                  # ARFurnitureURPAsset (SRP Batcher) + ARFurnitureURPRenderer (ARBackgroundRendererFeature)
│   │   ├── XR/                        # XRGeneralSettingsPerBuildTarget + ARCoreLoader + ARCoreSettings
│   │   ├── Scripts/ARFurniture/
│   │   │   ├── Data/                  # FurnitureMetadata.cs (clearance 4 phía, against_wall, mass), GltfRuntimeLoader.cs
│   │   │   ├── Geometry/              # OBBTransformHelper.cs, OBBSATCollision.cs (SAT 15 trục + MTV), FloorBoundaryChecker.cs
│   │   │   ├── Tracking/              # RoomPlaneTracker.cs (tách sàn thấp nhất vs mặt đồ thật + PointCloud 3D), RoomModelBuilder.cs (Phòng S + Depth 18 điểm)
│   │   │   ├── Placement/             # ConstraintPlacementSolver.cs (Omega vs E, tỷ lệ động, PBD + hút tường), FurniturePlacementController.cs
│   │   │   ├── Measurement/           # ARRulerController.cs (Depth 3x3 median + K^-1 + chọn mốc groundtruth trên UI)
│   │   │   ├── Rendering/             # DepthOcclusionSetup.cs (Environmental HDR + 9 SH + Early-Z Occlusion)
│   │   │   ├── Experiment/            # ExperimentModeSwitcher.cs (A/B/C, Phòng S, Thước đo), ExperimentMetricsLogger.cs
│   │   │   ├── UI/                    # ARFurnitureHUD.cs (tiếng Việt có dấu, safeArea, bảng Danh mục 6 mẫu, chỉnh tỷ lệ Nhỏ-/1:1/Lớn+)
│   │   │   └── Editor/                # ARFurnitureSceneBuilder.cs, ARFurnitureEditModeTests.cs (8 Unit Test C#)
│   │   └── StreamingAssets/ARFurnitureData/   # Đồng bộ .glb (nhúng texture) + furniture_catalog.json
│   ├── Packages/manifest.json
│   └── ProjectSettings/
└── verification_tests/
    ├── run_verification.py            # Kiểm thử tự động 6 nhóm thuật toán (mô phỏng Python + kiểm tra tĩnh C#)
    └── analyze_real_logs.py           # Tổng hợp bảng TB +- SD và vẽ biểu đồ từ CSV đo thật trên điện thoại
```

## Phân biệt rõ dữ liệu thật và kết quả mô phỏng

- **Dữ liệu 3D thật (Offline):** 6 mẫu nội thất trong `5. Data/raw_models/` và `processed_models/` là mô hình 3D thật bản quyền **CC0 1.0** từ *Poly Haven* (`sofa_03`, `CoffeeTable_01`, `ArmChair_01`, `ClassicConsole_01`, `round_wooden_table_01`, `wooden_bookshelf_worn`), có đầy đủ `source_url`, `license`, texture Diffuse/Normal và số liệu rút gọn QEM thật trong `5. Data/reports/qem_decimation_report.csv`.
- **Kiểm thử thuật toán (C# EditMode & mô phỏng Python):** 8 Unit Test C# (`ARFurnitureEditModeTests.cs`) chạy trực tiếp trên mã C# Unity đạt 8/8; số liệu A/B/C trong `5. Data/reports/algorithm_benchmark_summary.csv` là **kết quả kiểm thử thuật toán bằng mô phỏng** (không phải số đo trên thiết bị thật).
- **Thực nghiệm trên điện thoại Android thật:** Các tệp CSV xuất từ ứng dụng trên máy thật được lưu riêng tại `5. Data/real_logs/` và tổng hợp bằng `analyze_real_logs.py`.

## 1. Cài đặt tệp APK v3 lên điện thoại Android

- Tệp build sẵn: `6. Source code/builds/ARFurniturePlacement.apk` (~36 MB, `arm64-v8a`, Android 7.0+ / API 24+, cần cài *Google Play Services for AR*).
- Chép sang điện thoại và cài đặt, hoặc chạy qua USB Debugging:
  ```bash
  adb install -r "6. Source code/builds/ARFurniturePlacement.apk"
  ```
- Tính năng chính khi test trên máy (bản v3):
  - **Tự phân biệt sàn thực tế và đồ vật thực tế (3 lớp):** Mặt phẳng thấp nhất được nhận là **sàn trống (màu xanh lá)**; mọi mặt phẳng cao hơn sàn từ 16 cm trở lên (mặt bàn, giường, ghế thật) tự đổi sang **màu cam/đỏ** và tạo OBB vật cản thực, kết hợp **đám mây điểm 3D (`ARPointCloudManager`)** và **Depth API 18 điểm** để chặn đặt đồ ảo đè lên đồ thật. Tia raycast luôn khóa ở cao độ sàn thực.
  - **Giao diện tiếng Việt có dấu & chọn danh mục trực tiếp:** Nhúng font `DejaVuSans`, hỗ trợ `Screen.safeArea`; bấm **Danh mục (6)** để mở bảng chọn trực tiếp cả 6 mẫu nội thất kèm kích thước thật (`Sofa 3 chỗ`, `Bàn trà`, `Ghế đơn`, `Kệ TV`, `Bàn ăn`, `Kệ sách`).
  - **Chỉnh kích thước đồ nội thất (`50% - 100%`, mặc định và tối đa `1:1`):** Nút **Nhỏ -**, **1:1** (bấm để trả về tỷ lệ thực 100%), **Lớn +** cho phép thu nhỏ để mường tượng và phóng to trở lại tối đa đúng tỷ lệ thực `1:1` (không vượt quá `100%`, tự trả về `1:1` khi bấm **Bắt đầu đo**), áp dụng cho cả đồ đang xem trước lẫn đồ đã đặt và cập nhật chính xác hộp bao OBB-SAT/PBD.
  - **Phòng S & AR Ruler:** Dựng đa giác tường $B_{room}$, vùng cấm thủ công và làn đi 0.9m ở **Phòng S**; đo kích thước đối chiếu Groundtruth (0.50m - 3.00m) ở **Thước đo**; ghi log CSV qua **Bắt đầu đo** -> **Lưu Log**.

## 2. Chạy lại tiền xử lý Offline & Kiểm thử

```bash
# (Tùy chọn) Tải lại 6 mô hình CC0 từ Poly Haven
python3 "6. Source code/offline_preprocess/download_cc0_furniture.py"

# Chạy QEM (3 mức LOD, ngưỡng sai số sqrt(Delta), e_dim <= 1mm) và đồng bộ sang Unity
python3 "6. Source code/offline_preprocess/qem_preprocess.py"

# Chạy kiểm thử thuật toán Python & kiểm tra tĩnh 16 tệp C#
python3 "6. Source code/verification_tests/run_verification.py"

# Tổng hợp log CSV thật sau khi kéo từ điện thoại về 5. Data/real_logs/
python3 "6. Source code/verification_tests/analyze_real_logs.py"
```

## 3. Biên dịch lại và chạy Unit Test C# trên Unity 6 (`6000.0.85f2`)

1. Sao chép hoặc clone dự án vào đường dẫn **không có dấu tiếng Việt** (để tránh lỗi Android Gradle BuildPipeline).
2. Mở thư mục `6. Source code/unity_ar_furniture/` bằng **Unity 6.0 LTS (`6000.0.85f2`)** có cài **Android Build Support** (OpenJDK, SDK & NDK).
3. Trên thanh menu Unity Editor:
   - `AR Furniture -> 4. Run C# EditMode Self-Tests`: chạy trực tiếp 8 Unit Test C# kiểm thử `OBBSATCollision`, `FloorBoundaryChecker`, `RoomModelBuilder`, `RoomPlaneTracker`, `ConstraintPlacementSolver` (kể cả tỷ lệ động & đám mây điểm 3D), `ExperimentMetricsLogger`.
   - `AR Furniture -> 3. Build Android APK`: dựng lại toàn bộ Prefab (texture, LOD, BoxCollider, bóng tiếp xúc), Scene AR và xuất tệp `.apk`.

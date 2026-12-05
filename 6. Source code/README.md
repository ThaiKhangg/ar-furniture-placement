# 6. Source code - Ứng dụng AR bố trí nội thất có ràng buộc không gian (v2)

Thư mục này chứa toàn bộ mã nguồn của đồ án 5.1, xây dựng trên nền các bộ mã nguồn tham khảo (`arfoundation-samples`, `XR-Interaction-Toolkit-Examples`, `arcore-depth-lab`, `glTFast`) theo kiến trúc hai giai đoạn (Offline - Online) đã trình bày ở Chương 3.

## Cấu trúc thư mục

```text
6. Source code/
├── builds/
│   └── ARFurniturePlacement.apk       # Bản cài Android v2 (~35 MB, ARM64, API 24+, ARCore 6.0.8)
├── offline_preprocess/                # Giai đoạn Offline (Python + NumPy + Pillow)
│   ├── download_cc0_furniture.py      # Tải 6 mô hình nội thất 3D thật (Poly Haven CC0) kèm texture PBR
│   ├── qem_preprocess.py              # Chuẩn hóa Y-up 1:1, QEM (phạt cạnh biên/UV, ngưỡng sqrt(Delta), 3 LOD, e_dim<=1mm)
│   └── generate_sample_furniture.py   # Script tạo khối hộp kiểm thử nhanh (giữ tham khảo)
├── unity_ar_furniture/                # Dự án Unity 6 (6000.0.85f2, AR Foundation 6.0.8, ARCore 6.0.8, URP)
│   ├── Assets/
│   │   ├── Materials/                 # Vật liệu URP Lit (Diffuse + Normal + GPU Instancing) và ContactShadow.mat
│   │   ├── Models/ARFurniture/        # 6 mô hình 3D thật LOD1 (.obj) + 6 bản LOD2 (_lod2.obj)
│   │   ├── Textures/ARFurniture/      # 6 ảnh Diffuse + 6 ảnh Normal Map (512x512) + contact_shadow.png
│   │   ├── Prefabs/                   # 6 Prefab nội thất (BoxCollider, LODGroup, ContactShadowPlane, Metadata) + ARPlaneVisual
│   │   ├── Resources/                 # furniture_catalog.json (schema 2.0)
│   │   ├── Scenes/                    # ARFurnitureDemo.unity
│   │   ├── Settings/                  # ARFurnitureURPAsset (SRP Batcher) + ARFurnitureURPRenderer (ARBackgroundRendererFeature)
│   │   ├── XR/                        # XRGeneralSettingsPerBuildTarget + ARCoreLoader + ARCoreSettings
│   │   ├── Scripts/ARFurniture/
│   │   │   ├── Data/                  # FurnitureMetadata.cs (clearance 4 phía, against_wall, mass), GltfRuntimeLoader.cs
│   │   │   ├── Geometry/              # OBBTransformHelper.cs, OBBSATCollision.cs (SAT 15 trục + MTV), FloorBoundaryChecker.cs
│   │   │   ├── Tracking/              # RoomPlaneTracker.cs, RoomModelBuilder.cs (B_room, vùng cấm isReal, làn đi 0.9m, Depth 8 góc)
│   │   │   ├── Placement/             # ConstraintPlacementSolver.cs (Omega vs E, PBD + hút tường + 24 điểm), FurniturePlacementController.cs
│   │   │   ├── Measurement/           # ARRulerController.cs (Depth 3x3 median + K^-1 + chọn mốc groundtruth trên UI)
│   │   │   ├── Rendering/             # DepthOcclusionSetup.cs (Environmental HDR + 9 SH + Early-Z Occlusion)
│   │   │   ├── Experiment/            # ExperimentModeSwitcher.cs (A/B/C, Phong S, Ruler), ExperimentMetricsLogger.cs
│   │   │   ├── UI/                    # ARFurnitureHUD.cs (Rolling FPS, 1% low, RAM, banner ARSession, điều khiển đầy đủ)
│   │   │   └── Editor/                # ARFurnitureSceneBuilder.cs, ARFurnitureEditModeTests.cs (6 Unit Test C#)
│   │   └── StreamingAssets/ARFurnitureData/   # Đồng bộ .glb (nhúng texture) + furniture_catalog.json
│   ├── Packages/manifest.json
│   └── ProjectSettings/
└── verification_tests/
    ├── run_verification.py            # Kiểm thử tự động 6 nhóm thuật toán (mô phỏng Python + kiểm tra tĩnh C#)
    └── analyze_real_logs.py           # Tổng hợp bảng TB +- SD và vẽ biểu đồ từ CSV đo thật trên điện thoại
```

## Phân biệt rõ dữ liệu thật và kết quả mô phỏng

- **Dữ liệu 3D thật (Offline):** 6 mẫu nội thất trong `5. Data/raw_models/` và `processed_models/` là mô hình 3D thật bản quyền **CC0 1.0** từ *Poly Haven* (`sofa_03`, `CoffeeTable_01`, `ArmChair_01`, `ClassicConsole_01`, `round_wooden_table_01`, `wooden_bookshelf_worn`), có đầy đủ `source_url`, `license`, texture Diffuse/Normal và số liệu rút gọn QEM thật trong `5. Data/reports/qem_decimation_report.csv`.
- **Kiểm thử thuật toán (C# EditMode & mô phỏng Python):** 6 Unit Test C# (`ARFurnitureEditModeTests.cs`) chạy trực tiếp trên mã C# Unity đạt 6/6; số liệu A/B/C trong `5. Data/reports/algorithm_benchmark_summary.csv` là **kết quả kiểm thử thuật toán bằng mô phỏng** (không phải số đo trên thiết bị thật).
- **Thực nghiệm trên điện thoại Android thật:** Các tệp CSV xuất từ ứng dụng trên máy thật được lưu riêng tại `5. Data/real_logs/` và tổng hợp bằng `analyze_real_logs.py`.

## 1. Cài đặt tệp APK v2 lên điện thoại Android

- Tệp build sẵn: `6. Source code/builds/ARFurniturePlacement.apk` (~35 MB, `arm64-v8a`, Android 7.0+ / API 24+, cần cài *Google Play Services for AR*).
- Chép sang điện thoại và cài đặt, hoặc chạy qua USB Debugging:
  ```bash
  adb install -r "6. Source code/builds/ARFurniturePlacement.apk"
  ```
- Tính năng chính khi test trên máy:
  - **Phong S:** Chạm các góc sàn rồi bấm **Dong phong** để tạo đa giác tường $B_{room}$ (độ cao sàn = trung vị $y$); chọn **Vung cam** (chạm 2 góc chéo quanh đồ thật) và **Lan di 0.9m** (chạm 2 điểm từ cửa).
  - **Đặt & chỉnh sửa nội thất:** Chọn chế độ **Mode A / B / C**, chọn 6 mẫu nội thất có texture thật và bóng tiếp xúc, chạm **Dat do**; chạm trực tiếp vào món đã đặt để chọn lại, kéo 1 ngón (có bù độ lệch $\delta$), xoay 2 ngón hoặc nút xoay tinh `+-1° / +-15°`, bấm **Xoa chon** để xóa đúng món đang chọn.
  - **AR Ruler:** Chọn **Moc chuan Groundtruth** ngay trên màn hình (0.50m - 3.00m), chạm 2 điểm để đo và tự động ghi sai số cm vào `ar_ruler_measurements.csv`.
  - **Ghi log thực nghiệm:** Bấm **Bat dau do** -> hoàn thành bố trí -> bấm **Luu Log** để xuất `ar_experiment_metrics.csv` (FPS điều hòa, FPS 1% low trên cửa sổ 500 khung, Solver ms, CPU/GPU ms, RAM MB, tách va chạm ảo vs vùng cấm thật).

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
   - `AR Furniture -> 4. Run C# EditMode Self-Tests`: chạy trực tiếp 6 Unit Test C# kiểm thử `OBBSATCollision`, `FloorBoundaryChecker`, `RoomModelBuilder`, `ConstraintPlacementSolver`, `ExperimentMetricsLogger`.
   - `AR Furniture -> 3. Build Android APK`: dựng lại toàn bộ Prefab (texture, LOD, BoxCollider, bóng tiếp xúc), Scene AR và xuất tệp `.apk`.

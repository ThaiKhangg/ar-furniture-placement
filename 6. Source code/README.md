# 6. Source code - Ứng dụng AR bố trí nội thất có ràng buộc không gian (v4)

Thư mục này chứa toàn bộ mã nguồn của đồ án 5.1, xây dựng trên nền các bộ mã nguồn tham khảo (`arfoundation-samples`, `XR-Interaction-Toolkit-Examples`, `arcore-depth-lab`, `glTFast`) theo kiến trúc hai giai đoạn (Offline - Online) đã trình bày ở Chương 3, hỗ trợ đa nền tảng **Android (ARCore)** và **iOS (ARKit)**.

## Cấu trúc thư mục

```text
6. Source code/
├── builds/
│   └── ARFurniturePlacement.apk       # Bản cài Android v4.3 (38 MB, ARM64, API 24+, ARCore 6.7.1, 60 FPS, khóa dọc)
├── Huong_dan_Cai_dat_va_Chay_thu_Android.pdf # Hướng dẫn cài APK & đo thực nghiệm trên Android
├── HUONG_DAN_BUILD_IOS.md             # Hướng dẫn build trực tiếp lên iPhone (iOS ARKit) qua MacBook + Xcode
├── offline_preprocess/                # Giai đoạn Offline (Python + NumPy + Pillow)
│   ├── download_cc0_furniture.py      # Tải 8 mô hình nội thất 3D thật (Poly Haven CC0) kèm texture PBR
│   ├── qem_preprocess.py              # Chuẩn hóa Y-up 1:1, QEM (phạt cạnh biên/UV, ngưỡng sqrt(Delta), 3 LOD, e_dim<=1mm)
│   └── generate_sample_furniture.py   # Script tạo khối hộp kiểm thử nhanh (giữ tham khảo)
├── unity_ar_furniture/                # Dự án Unity 6 (6000.0.85f2, AR Foundation 6.7.1, ARCore 6.7.1, ARKit 6.7.1, URP)
│   ├── Assets/
│   │   ├── Materials/                 # URP Lit + ARShadowCatcher + ContactShadow + 3 màu mặt phẳng (sàn/đồ thật/tường)
│   │   ├── Shaders/ARFurniture/       # TransparentShadowReceiver.shader (URP Real-Time Shadow Catcher)
│   │   ├── Models/ARFurniture/        # 8 mô hình 3D thật LOD1 (.obj) + 8 bản LOD2 (_lod2.obj)
│   │   ├── Textures/ARFurniture/      # 8 ảnh Diffuse + 8 ảnh Normal Map (512x512) + contact_shadow.png
│   │   ├── Prefabs/                   # 8 Prefab nội thất (BoxCollider, LODGroup, ContactShadowPlane, Metadata) + ARPlaneVisual
│   │   ├── Resources/                 # furniture_catalog.json (schema 2.0, 8 mẫu) + Fonts/DejaVuSans*.ttf
│   │   ├── Scenes/                    # ARFurnitureDemo.unity (có sẵn FloorShadowReceiver & ARCameraGeometryInfo)
│   │   ├── Settings/                  # ARFurnitureURPAsset (Soft Shadows 2048, SRP Batcher) + ARFurnitureURPRenderer
│   │   ├── XR/                        # XRGeneralSettingsPerBuildTarget (ARCore Android + ARKit iOS)
│   │   ├── Scripts/ARFurniture/       # 21 tệp C# (19 runtime + 2 Editor/Tests)
│   │   │   ├── Data/                  # FurnitureMetadata.cs, GltfRuntimeLoader.cs, RoomLayoutStorage.cs (Lưu/Tải bố cục)
│   │   │   ├── Geometry/              # OBBTransformHelper.cs, OBBSATCollision.cs (SAT 15 trục + MTV), FloorBoundaryChecker.cs
│   │   │   ├── Tracking/              # ARCameraGeometryInfo.cs, RoomPlaneTracker.cs, RoomModelBuilder.cs, LiDARMeshObstacleProvider.cs
│   │   │   ├── Placement/             # ConstraintPlacementSolver.cs (Omega/E, PBD, Auto-Fit), FurniturePlacementController.cs
│   │   │   ├── Measurement/           # ARRulerController.cs (LiDAR Mesh / Depth 3x3 + displayMatrix + Gợi ý khớp khe đo)
│   │   │   ├── Rendering/             # DepthOcclusionSetup.cs, FloorShadowReceiver.cs, DimensionGizmoRenderer.cs (Thước 3D OBB)
│   │   │   ├── Experiment/            # ExperimentModeSwitcher.cs (A/B/C, Phòng S, Thước đo), ExperimentMetricsLogger.cs
│   │   │   ├── UI/                    # ARFurnitureHUD.cs (tiếng Việt có dấu, safeArea, Tâm chiếu, Bố cục, Danh mục 8 mẫu, Gợi ý sau đo)
│   │   │   └── Editor/                # ARFurnitureSceneBuilder.cs (Android + iOS ARKit/LiDAR), ARFurnitureEditModeTests.cs (15 Unit Test C#)
│   │   └── StreamingAssets/ARFurnitureData/   # Đồng bộ 8 tệp .glb (nhúng texture) + furniture_catalog.json
│   ├── Packages/manifest.json         # Bao gồm com.unity.xr.arcore và com.unity.xr.arkit (6.7.1, tương thích iOS 27 / Xcode 27)
│   └── ProjectSettings/
└── verification_tests/
    ├── run_verification.py            # Kiểm thử tự động 6 nhóm thuật toán (mô phỏng Python + kiểm tra tĩnh 20 tệp C#)
    └── analyze_real_logs.py           # Tổng hợp bảng TB +- SD và vẽ biểu đồ từ CSV đo thật trên điện thoại
```

## Phân biệt rõ dữ liệu thật và kết quả mô phỏng

- **Dữ liệu 3D thật (Offline):** 8 mẫu nội thất trong `5. Data/raw_models/` và `processed_models/` là mô hình 3D thật bản quyền **CC0 1.0** từ *Poly Haven* (`sofa_03`, `CoffeeTable_01`, `ArmChair_01`, `ClassicConsole_01`, `round_wooden_table_01`, `wooden_bookshelf_worn`, `GothicBed_01`, `ClassicNightstand_01`), có đầy đủ `source_url`, `license`, 16 ảnh texture Diffuse/Normal và số liệu rút gọn QEM thật trong `5. Data/reports/qem_decimation_report.csv`.
- **Kiểm thử thuật toán (C# EditMode & mô phỏng Python):** 15 Unit Test C# (`ARFurnitureEditModeTests.cs`) chạy trực tiếp trên mã C# Unity đạt 15/15; số liệu A/B/C trong `5. Data/reports/algorithm_benchmark_summary.csv` là **kết quả kiểm thử thuật toán bằng mô phỏng** (không phải số đo trên thiết bị thật).
- **Thực nghiệm trên điện thoại thật:** Các tệp CSV xuất từ ứng dụng trên máy Android/iOS thật được lưu riêng tại `5. Data/real_logs/` và tổng hợp bằng `analyze_real_logs.py`.

## 1. Cài đặt bản v4 trên Android và iOS

### Trên Android (tệp APK build sẵn)
- Tệp build sẵn: `6. Source code/builds/ARFurniturePlacement.apk` (38 MB, `arm64-v8a`, Android 7.0+ / API 24+, `ARCore 6.7.1`, cần cài *Google Play Services for AR*).
- Xem hướng dẫn chi tiết từng bước tại `6. Source code/Huong_dan_Cai_dat_va_Chay_thu_Android.pdf`, hoặc cài nhanh qua cáp USB Debugging:
  ```bash
  adb install -r "6. Source code/builds/ARFurniturePlacement.apk"
  ```

### Trên iPhone (iOS ARKit qua MacBook + Xcode)
- Dự án Unity đã tích hợp sẵn `com.unity.xr.arkit: 6.0.8`, `ARKitLoader`, `PlaneClassifications` (`Floor`, `Table`, `Seat`, `Couch`), `Metal`, `ARM64` và `NSCameraUsageDescription`.
- Do Apple yêu cầu biên dịch và ký ứng dụng iOS trên macOS, trên MacBook mở dự án bằng Unity 6 (chọn mục `AR Furniture -> 6. Build iOS Xcode Project`) rồi cài thẳng xuống iPhone qua Xcode. Xem hướng dẫn từng bước tại `6. Source code/HUONG_DAN_BUILD_IOS.md`.

### Điểm nổi bật của bản v4
- **Bóng đổ thời gian thực URP (`TransparentShadowReceiver.shader`):** Mặt sàn thật trong suốt nhưng nhận bóng mềm đúng hình dáng đồ nội thất 3D và tự xoay hướng theo ánh sáng môi trường (HDR + 9 SH).
- **Kiểm chứng Tâm chiếu & Mặt phẳng chiếu (`Tâm chiếu`):** Bảng thông số đọc trực tiếp ma trận nội tại $\mathbf{K}(f_x, f_y, c_x, c_y)$, góc mở FOV và độ lệch tâm NDC từ `Camera.projectionMatrix`, tâm chiếu $\mathbf{O}_c$, khoảng cách $z_c$ và bề rộng chiếu $w_{px}$; đồng bộ `displayMatrix` cho Depth UV trên cả Android và iOS.
- **Thu nhỏ 2 ngón (`1/3` đến `1:1`), Tự khớp khe (`Khớp khe`) & Thước 3D:** Cử chỉ chụm 2 ngón thu nhỏ xuống tới 33% (có thể cấu hình `minScaleRatio` trong Inspector) và phóng to tối đa đúng tỷ lệ thực `1:1` (bảo toàn kiểu dáng, màu sắc và tọa độ UV), tách rạch ròi ý định chụm vs xoay 2 ngón; nút **Khớp khe** chạy tìm kiếm nhị phân 8 bước (Thuật toán 3.6) gợi ý kích thước lớn nhất vừa khít khoảng trống; thước 3D (`DimensionGizmoRenderer`) hiển thị sống `Rộng / Sâu / Cao` ngay trên cạnh OBB.
- **Lưu/Tải phương án bố cục (`Bố cục`) & Danh mục 8 mẫu (`Danh mục (8)`):** Lưu và nạp lại 2 phương án bố trí phòng (JSON) kèm 8 mẫu nội thất phòng khách, phòng ăn và phòng ngủ.
- **Nối thẳng `Thước đo AR` với `Khớp kích thước & Gợi ý 1:1`:** Sau khi chạm 2 mép khe trống thực tế ($d_{AB}$), bảng gợi ý tự đối chiếu với món đang chọn (báo vừa `1:1` hay cần thu nhỏ đúng tỷ lệ trong `[1/3, 1:1]` và xoay thẳng hàng khe đo) đồng thời liệt kê các mẫu trong kho vừa nguyên bản `1:1` để chạm đặt ngay.
- **Tách sàn thực vs đồ vật thật 3 lớp + Lớp 4 LiDAR tự động:** Sàn thấp nhất (xanh lá), mặt đồ thật cao hơn sàn >= 16 cm (cam/đỏ) + ARKit `PlaneClassifications`, đám mây điểm 3D, lưới 18 điểm Depth API, và tự động kích hoạt **lưới 3D LiDAR (`ARMeshManager` / `LiDARMeshObstacleProvider`)** khi chạy trên iPhone/iPad dòng Pro có LiDAR (tự tắt nhẹ trên Android và iPhone không LiDAR).

## 2. Chạy lại tiền xử lý Offline & Kiểm thử

```bash
# (Tùy chọn) Tải lại 8 mô hình CC0 từ Poly Haven
python3 "6. Source code/offline_preprocess/download_cc0_furniture.py"

# Chạy QEM (3 mức LOD, ngưỡng sai số sqrt(Delta), e_dim <= 1mm) và đồng bộ sang Unity
python3 "6. Source code/offline_preprocess/qem_preprocess.py"

# Chạy kiểm thử thuật toán Python & kiểm tra tĩnh 21 tệp C#
python3 "6. Source code/verification_tests/run_verification.py"

# Tổng hợp log CSV thật sau khi kéo từ điện thoại về 5. Data/real_logs/
python3 "6. Source code/verification_tests/analyze_real_logs.py"
```

## 3. Biên dịch lại và chạy Unit Test C# trên Unity 6 (`6000.0.85f2`)

1. Sao chép hoặc clone dự án vào đường dẫn **không có dấu tiếng Việt** (để tránh lỗi Android Gradle BuildPipeline).
2. Mở thư mục `6. Source code/unity_ar_furniture/` bằng **Unity 6.0 LTS (`6000.0.85f2`)** có cài **Android Build Support** (hoặc **iOS Build Support** trên macOS).
3. Trên thanh menu Unity Editor:
   - `AR Furniture -> 4. Run C# EditMode Self-Tests`: chạy trực tiếp 15 Unit Test C# kiểm thử `OBBSATCollision`, `FloorBoundaryChecker`, `RoomModelBuilder`, `RoomPlaneTracker`, `ConstraintPlacementSolver`, `ARCameraGeometryInfo`, `RoomLayoutStorage`, `ARRulerController` (đối chiếu khe đo & gợi ý `1:1`), `LiDARMeshObstacleProvider` và `ExperimentMetricsLogger`.
   - `AR Furniture -> 3. Build Android APK`: dựng lại toàn bộ 8 Prefab, vật liệu Shadow Catcher, Scene AR và xuất tệp `.apk`.
   - `AR Furniture -> 6. Build iOS Xcode Project`: cấu hình ARKit iOS và xuất dự án Xcode (trên macOS).

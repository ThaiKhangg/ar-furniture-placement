# 6. Source code - Ứng dụng AR bố trí nội thất có ràng buộc không gian

Thư mục này chứa toàn bộ mã nguồn của đồ án 5.1, được xây dựng trực tiếp trên nền các bộ mã nguồn tham khảo (`arfoundation-samples`, `XR-Interaction-Toolkit-Examples`, `arcore-depth-lab`, `glTFast`) theo đúng kiến trúc hai giai đoạn (Offline - Online) đã trình bày ở Chương 3.

## Cấu trúc thư mục

```text
6. Source code/
├── builds/
│   └── ARFurniturePlacement.apk       # Tệp cài đặt Android (ARM64, API 24+, đã ký Debug, ARCore 6.0.8)
├── offline_preprocess/                # Giai đoạn Offline (Python + NumPy)
│   ├── generate_sample_furniture.py   # Sinh 6 mô hình 3D thô (Z-up, cm) để kiểm thử
│   └── qem_preprocess.py              # Chuẩn hóa trục/tỷ lệ/pivot, QEM (Thuật toán 3.1), OBB, xuất .obj/.glb & JSON
├── unity_ar_furniture/                # Dự án Unity 6 (AR Foundation 6.0.8 + ARCore 6.0.8 + URP)
│   ├── Assets/
│   │   ├── Materials/                 # Vật liệu URP Lit cho 6 mẫu nội thất và mặt phẳng sàn
│   │   ├── Models/ARFurniture/        # 6 mô hình .obj sau rút gọn QEM
│   │   ├── Prefabs/                   # 6 Prefab nội thất (kèm FurnitureMetadata) + ARPlaneVisual.prefab
│   │   ├── Resources/                 # furniture_catalog.json (đọc trực tiếp trên Android APK)
│   │   ├── Scenes/                    # ARFurnitureDemo.unity (đã nối sẵn toàn bộ tham chiếu)
│   │   ├── Settings/                  # ARFurnitureURPAsset + ARFurnitureURPRenderer (kèm ARBackgroundRendererFeature)
│   │   ├── XR/                        # XRGeneralSettingsPerBuildTarget + ARCoreLoader + ARCoreSettings
│   │   ├── Scripts/ARFurniture/
│   │   │   ├── Data/                  # FurnitureMetadata.cs, GltfRuntimeLoader.cs
│   │   │   ├── Geometry/              # OBBTransformHelper.cs, OBBSATCollision.cs (TT 3.2), FloorBoundaryChecker.cs (TT 3.3)
│   │   │   ├── Tracking/              # RoomPlaneTracker.cs (ARPlane.boundary, phân loại sàn/tường)
│   │   │   ├── Placement/             # ConstraintPlacementSolver.cs (TT 3.4), FurniturePlacementController.cs
│   │   │   ├── Measurement/           # ARRulerController.cs (TT 3.5: Depth API 3x3 median + K^-1 + Raycast fallback)
│   │   │   ├── Rendering/             # DepthOcclusionSetup.cs (Environmental HDR + 9 SH + Early-Z Depth Occlusion)
│   │   │   ├── Experiment/            # ExperimentModeSwitcher.cs (A/B/C), ExperimentMetricsLogger.cs (CSV log)
│   │   │   ├── UI/                    # ARFurnitureHUD.cs (giao diện thử nghiệm di động)
│   │   │   └── Editor/                # ARFurnitureSceneBuilder.cs (dựng Prefab, Scene, URP/ARCore và build APK)
│   │   └── StreamingAssets/ARFurnitureData/   # Đồng bộ sẵn .glb + furniture_catalog.json từ 5. Data/
│   ├── Packages/manifest.json         # Bộ gói gọn nhẹ (AR Foundation 6.0.8, ARCore 6.0.8, XR Management 4.6.1, URP)
│   └── ProjectSettings/               # Cấu hình sẵn Android API 24, IL2CPP ARM64, OpenGLES3, Active Input = Both
└── verification_tests/                # Bộ kiểm thử tự động các thuật toán 3.1 - 3.5 và kiểm tra mã nguồn C#
    └── run_verification.py
```

## 1. Chạy lại quy trình tiền xử lý Offline (Python)

Yêu cầu: Python 3.8+ và `numpy`.

```bash
python3 "6. Source code/offline_preprocess/generate_sample_furniture.py"
python3 "6. Source code/offline_preprocess/qem_preprocess.py"
```

Kết quả được ghi ra `5. Data/processed_models/` (`.obj` và `.glb`), `5. Data/metadata/` (`furniture_catalog.json` và từng tệp `<id>.json`), cùng bảng thống kê `5. Data/reports/qem_decimation_report.csv`.

## 2. Cài đặt tệp APK đã biên dịch sẵn và cách biên dịch lại trên Unity 6

### 2.1. Cài đặt trực tiếp tệp APK lên điện thoại Android
- Tệp build sẵn: `6. Source code/builds/ARFurniturePlacement.apk` (~32 MB, kiến trúc `arm64-v8a`, yêu cầu Android 7.0+ / API 24 trở lên và đã cài *Google Play Services for AR*).
- Cách cài đặt:
  1. Chép tệp `ARFurniturePlacement.apk` sang điện thoại (qua cáp USB, Google Drive hoặc chạy lệnh `adb install -r "6. Source code/builds/ARFurniturePlacement.apk"`).
  2. Bật cho phép cài đặt từ nguồn không xác định (Unknown Sources) và cài đặt ứng dụng **AR Furniture Placement**.
  3. Mở ứng dụng, cấp quyền Camera, di chuyển điện thoại quanh mặt sàn đủ sáng để ARCore phát hiện lưới sàn, sau đó thử nghiệm:
     - Chuyển đổi 3 chế độ **Mode A** (Baseline), **Mode B** (Chặn va chạm) và **Mode C** (Chặn + Tự hút vị trí hợp lệ).
     - Chọn 6 mẫu nội thất, chạm màn hình để đặt, kéo 1 ngón để di chuyển, xoay 2 ngón, bấm **Do (Ruler)** để đo khoảng cách thực tế.
     - Bấm **Bat dau do** và **Luu Log** để xuất bảng thông số thử nghiệm (`.csv`) vào thư mục dữ liệu ứng dụng (`Android/data/com.hcmus.arfurniture/files/experiment_logs.csv`).

### 2.2. Biên dịch lại từ mã nguồn Unity 6 (`6000.0.85f2`)
Thư mục `6. Source code/unity_ar_furniture/` đã được cấu hình sẵn đầy đủ Prefabs, Scene `Assets/Scenes/ARFurnitureDemo.unity`, URP `ARBackgroundRendererFeature`, `ARCoreLoader` (ARCore `6.0.8`, AR Foundation `6.0.8`, XR Management `4.6.1`) và cấu hình Android (`API 24`, `IL2CPP`, `ARM64`, `OpenGLES3`, `Active Input Handling = Both`).

1. Mở Unity Hub (đã cài **Unity 6.0 LTS `6000.0.85f2`** kèm module **Android Build Support**: OpenJDK, Android SDK & NDK Tools).
2. Lưu ý đường dẫn khi build Android: Gradle/Unity yêu cầu đường dẫn thư mục dự án không chứa ký tự tiếng Việt có dấu. Nếu build lại từ máy cá nhân, nên sao chép thư mục `unity_ar_furniture/` sang một đường dẫn ASCII thuần (ví dụ `/tmp/unity_ar_furniture` hoặc `D:\unity_ar_furniture`) trước khi mở bằng Unity Hub.
3. Trong Unity Editor, chọn menu `AR Furniture -> 3. Build Android APK` (hoặc chạy lần lượt mục `1. Create Prefabs & AR Demo Scene`, mục `2. Configure Android ARCore Build Settings` rồi `File -> Build Profiles -> Android -> Build`).

*(Tùy chọn nạp động `.glb` lúc chạy: thêm gói `glTFast` từ bản cục bộ vào Package Manager và khai báo `GLTFAST` trong `Scripting Define Symbols`.)*

## 3. Chạy bộ kiểm thử tự động các thuật toán (Verification Suite)

```bash
python3 "6. Source code/verification_tests/run_verification.py"
```

Bộ kiểm thử xác minh tính đúng đắn của Thuật toán 3.1 (QEM), 3.2 (OBB-SAT 15 trục & MTV), 3.3 (Point-in-Polygon cho phòng lồi & phòng chữ L), 3.4 (đối đầu 3 cấu hình Baseline A / Proposed B / Proposed C trên 3 phòng mẫu trong `5. Data/`), 3.5 (lọc trung vị $3\times 3$ và chiếu ngược 3D của AR Ruler), đồng thời kiểm tra cú pháp tĩnh toàn bộ các tệp C#.


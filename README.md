# Constraint-Aware AR Furniture Placement (Đồ án 5.1 - Đồ họa máy tính)

Mã nguồn và bộ dữ liệu cho đề tài **Xây dựng ứng dụng AR hỗ trợ bố trí và trực quan hóa nội thất 3D trong không gian thực** (Trường ĐH Khoa học Tự nhiên, ĐHQG-HCM), hỗ trợ đa nền tảng **Android (ARCore)** và **iOS (ARKit)**.

## Cấu trúc thư mục

- `5. Data/`:
  - `raw_models/` & `textures/`: 8 mô hình nội thất 3D thật bản quyền **CC0 1.0** từ Poly Haven phủ phòng khách, phòng ăn và phòng ngủ (`sofa_03`, `CoffeeTable_01`, `ArmChair_01`, `ClassicConsole_01`, `round_wooden_table_01`, `wooden_bookshelf_worn`, `GothicBed_01`, `ClassicNightstand_01`) kèm 16 ảnh Diffuse/Normal (`512x512`) và `raw_manifest.json` có đủ `source_url` & `license`.
  - `processed_models/`: 8 mô hình sau chuẩn hóa Unity Y-up, tỷ lệ 1:1 mét, pivot đáy `y = 0` và rút gọn QEM (ngưỡng sai số `sqrt(Delta) <= 2.5 mm`, `e_dim <= 1.0 mm`, 3 mức `LOD0/LOD1/LOD2`, `.obj` có UV và `.glb` nhúng texture).
  - `metadata/`: `furniture_catalog.json` (schema 2.0) gồm OBB, `clearance_m` 4 phía, `against_wall`, `mass_kg`, `allowed_support_types`.
  - `reports/`: `qem_decimation_report.csv` (số liệu QEM thật trên 8 model CC0), ảnh preview 3D (`preview_8_furniture_models.png`) và `algorithm_benchmark_summary.csv` (**kết quả kiểm thử thuật toán bằng mô phỏng Python**, không phải số đo máy thật).
  - `real_logs/`: thư mục lưu nhật ký CSV đo trực tiếp trên điện thoại Android / iOS thật.
- `6. Source code/`:
  - `builds/ARFurniturePlacement.apk`: bản cài đặt Android v4.3 (38 MB, ARM64, API 24+, ARCore 6.7.1, 60 FPS, khóa dọc).
  - `Huong_dan_Cai_dat_va_Chay_thu_Android.pdf`: tài liệu hướng dẫn cài đặt và chạy thử chi tiết trên Android (2 trang A4).
  - `HUONG_DAN_BUILD_IOS.md`: hướng dẫn build trực tiếp từ Unity 6 + Xcode trên MacBook xuống iPhone (iOS ARKit).
  - `offline_preprocess/`: `download_cc0_furniture.py` và `qem_preprocess.py`.
  - `unity_ar_furniture/`: dự án Unity 6 (`6000.0.85f2`, 21 script C# + custom shader URP bản v4):
    - **Bóng đổ thời gian thực URP (`TransparentShadowReceiver.shader`, `FloorShadowReceiver.cs`):** sàn thật trong suốt nhận bóng mềm đúng hình dáng đồ nội thất đồng bộ ánh sáng HDR (9 SH).
    - **Kiểm chứng Tâm chiếu & Mặt phẳng chiếu (`ARCameraGeometryInfo.cs`, nút `Tâm chiếu`):** hiển thị sống nội tại `K(fx, fy, cx, cy)`, `Camera.projectionMatrix` (off-axis NDC shift & FOV), tâm chiếu `O_c`, khoảng cách `z_c` và đồng bộ `displayMatrix` cho Depth UV trên cả Android & iOS.
    - **Thu nhỏ 2 ngón (`1/3` đến `1:1`), Tự khớp khe (`Khớp khe`) & Thước 3D (`DimensionGizmoRenderer.cs`):** chụm 2 ngón thu nhỏ tối thiểu 33% (có thể cấu hình) và tối đa đúng tỷ lệ thực `1:1` (bảo toàn kiểu dáng/màu/UV), tách rạch ròi cử chỉ chụm vs xoay 2 ngón; nút `Khớp khe` chạy tìm kiếm nhị phân 8 bước (Thuật toán 3.6) tự tìm tỷ lệ lớn nhất vừa khoảng trống.
    - **Lưu/Tải phương án bố cục (`RoomLayoutStorage.cs`, nút `Bố cục`) & Danh mục 8 mẫu (`Danh mục (8)`).**
    - **Nối thẳng `Thước đo AR` với `Khớp kích thước & Gợi ý 1:1`** (đo khe trống thực tế xong tự đối chiếu đề xuất tỷ lệ vừa khe, xoay thẳng hàng và liệt kê các mẫu vừa nguyên bản 1:1) và **tách sàn thực vs đồ vật thật 3 lớp + Lớp 4 LiDAR 3D Mesh tự kích hoạt trên iPhone Pro** (`ARMeshManager` / `LiDARMeshObstacleProvider`) và **15 Unit Test C# EditMode đạt 15/15**.
  - `verification_tests/`: `run_verification.py` (kiểm thử thuật toán mô phỏng & kiểm tra tĩnh 21 tệp C#) và `analyze_real_logs.py` (tổng hợp bảng + vẽ biểu đồ từ CSV máy thật).

## Chạy thử nhanh

### 1. Cài trực tiếp lên điện thoại Android
Tải tệp `6. Source code/builds/ARFurniturePlacement.apk` sang điện thoại Android (Android 7.0+, đã cài *Google Play Services for AR*) và cài đặt, hoặc chạy:
```bash
adb install -r "6. Source code/builds/ARFurniturePlacement.apk"
```

### 2. Build cài lên iPhone (iOS ARKit qua MacBook + Xcode)
Clone repo trên MacBook (đường dẫn không dấu tiếng Việt), mở `6. Source code/unity_ar_furniture/` bằng Unity 6 (có *iOS Build Support*), chọn `AR Furniture -> 6. Build iOS Xcode Project`, rồi mở `Unity-iPhone.xcodeproj` trong Xcode để chạy thẳng lên iPhone. Xem chi tiết tại `6. Source code/HUONG_DAN_BUILD_IOS.md`.

### 3. Chạy kiểm thử Python & phân tích log thật
```bash
python3 "6. Source code/verification_tests/run_verification.py"
python3 "6. Source code/verification_tests/analyze_real_logs.py"
```

### 4. Mở và chạy Unit Test C# trong Unity 6 (`6000.0.85f2`)
1. Clone repo vào đường dẫn **không có dấu tiếng Việt** (ví dụ `D:\ar-furniture-placement` hoặc `~/ar-furniture-placement`).
2. Mở `6. Source code/unity_ar_furniture/` bằng Unity 6.0 LTS (`6000.0.85f2`).
3. Menu `AR Furniture -> 4. Run C# EditMode Self-Tests` để chạy 15 Unit Test C#, hoặc `AR Furniture -> 3. Build Android APK` / `AR Furniture -> 6. Build iOS Xcode Project`.

# Constraint-Aware AR Furniture Placement (Đồ án 5.1 - Đồ họa máy tính)

Mã nguồn và bộ dữ liệu cho đề tài **Xây dựng ứng dụng AR hỗ trợ bố trí và trực quan hóa nội thất 3D trong không gian thực** (Trường ĐH Khoa học Tự nhiên, ĐHQG-HCM).

## Cấu trúc thư mục

- `5. Data/`:
  - `raw_models/` & `textures/`: 6 mô hình nội thất 3D thật bản quyền **CC0 1.0** từ Poly Haven (`sofa_03`, `CoffeeTable_01`, `ArmChair_01`, `ClassicConsole_01`, `round_wooden_table_01`, `wooden_bookshelf_worn`) kèm 12 ảnh Diffuse/Normal (`512x512`) và `raw_manifest.json` có đủ `source_url` & `license`.
  - `processed_models/`: 6 mô hình sau chuẩn hóa Unity Y-up, tỷ lệ 1:1 mét, pivot đáy `y = 0` và rút gọn QEM (ngưỡng sai số `sqrt(Delta) <= 2.5 mm`, `e_dim <= 1.0 mm`, 3 mức `LOD0/LOD1/LOD2`, `.obj` có UV và `.glb` nhúng texture).
  - `metadata/`: `furniture_catalog.json` (schema 2.0) gồm OBB, `clearance_m` 4 phía, `against_wall`, `mass_kg`, `allowed_support_types`.
  - `reports/`: `qem_decimation_report.csv` (số liệu QEM thật trên 6 model CC0), ảnh preview 3D và `algorithm_benchmark_summary.csv` (**kết quả kiểm thử thuật toán bằng mô phỏng Python**, không phải số đo máy thật).
  - `real_logs/`: thư mục lưu nhật ký CSV đo trực tiếp trên điện thoại Android thật.
- `6. Source code/`:
  - `builds/ARFurniturePlacement.apk`: bản cài đặt Android v3 (~36 MB, ARM64, API 24+, ARCore 6.0.8).
  - `Huong_dan_Cai_dat_va_Chay_thu_Android.pdf`: tài liệu hướng dẫn cài đặt và chạy thử chi tiết (2 trang A4).
  - `offline_preprocess/`: `download_cc0_furniture.py` và `qem_preprocess.py`.
  - `unity_ar_furniture/`: dự án Unity 6 (`6000.0.85f2`, 16 script C# bản v3: tự tách sàn thấp nhất màu xanh khỏi đồ thật cao hơn màu cam + đám mây điểm 3D `ARPointCloudManager` + Depth API 18 điểm, HUD tiếng Việt có dấu `DejaVuSans` hỗ trợ `safeArea`, bảng chọn trực tiếp `Danh mục (6)`, chỉnh kích thước `50%-100% (tối đa 1:1)` mặc định `1:1` cập nhật chuẩn OBB-SAT/PBD, và 8 Unit Test C# EditMode đạt 8/8).
  - `verification_tests/`: `run_verification.py` (kiểm thử thuật toán mô phỏng & kiểm tra tĩnh) và `analyze_real_logs.py` (tổng hợp bảng + vẽ biểu đồ từ CSV máy thật).

## Chạy thử nhanh

### 1. Cài trực tiếp lên điện thoại Android
Chép `6. Source code/builds/ARFurniturePlacement.apk` sang điện thoại Android (Android 7.0+, đã cài *Google Play Services for AR*) và cài đặt, hoặc chạy:
```bash
adb install -r "6. Source code/builds/ARFurniturePlacement.apk"
```

### 2. Chạy kiểm thử Python & phân tích log thật
```bash
python3 "6. Source code/verification_tests/run_verification.py"
python3 "6. Source code/verification_tests/analyze_real_logs.py"
```

### 3. Mở trong Unity 6 (`6000.0.85f2`)
1. Clone repo vào đường dẫn **không có dấu tiếng Việt** (ví dụ `D:\ar-furniture-placement`).
2. Mở `6. Source code/unity_ar_furniture/` bằng Unity 6.0 LTS (`6000.0.85f2`) kèm *Android Build Support*.
3. Menu `AR Furniture -> 4. Run C# EditMode Self-Tests` để chạy 8 Unit Test C#, hoặc `AR Furniture -> 3. Build Android APK` để biên dịch lại `.apk`.

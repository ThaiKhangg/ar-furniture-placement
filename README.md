# Constraint-Aware AR Furniture Placement (Đồ án 5.1 - Đồ họa máy tính K2024)

Mã nguồn và bộ dữ liệu thử nghiệm cho đề tài **Xây dựng ứng dụng AR hỗ trợ bố trí và trực quan hóa nội thất 3D trong không gian thực** (Trường ĐH Khoa học Tự nhiên, ĐHQG-HCM).

## Cấu trúc thư mục

- `5. Data/`: 6 mô hình nội thất 3D thô và sau tiền xử lý QEM (`.obj`, `.glb`), tệp `metadata/furniture_catalog.json`, dữ liệu kiểm thử phòng mẫu (`groundtruth/test_rooms_groundtruth.json`) và báo cáo thống kê (`reports/`).
- `6. Source code/`:
  - `builds/ARFurniturePlacement.apk`: tệp cài đặt Android build sẵn (~32 MB, ARM64, API 24+, ARCore 6.0.8).
  - `offline_preprocess/`: mã nguồn Python cài đặt chuẩn hóa hệ trục Y-up, tỷ lệ 1:1 mét, pivot đáy, rút gọn lưới QEM và trích xuất OBB/Metadata.
  - `unity_ar_furniture/`: dự án Unity 6 (`6000.0.85f2`) gồm 14 script C# (AR Foundation 6.0.8, ARCore 6.0.8, URP), 6 Prefab nội thất và Scene `ARFurnitureDemo.unity`.
  - `verification_tests/run_verification.py`: bộ kiểm thử tự động các thuật toán tiền xử lý, OBB-SAT 15 trục, biên đa giác sàn, đối đầu 3 chế độ A/B/C và AR Ruler.

## Hướng dẫn chạy thử nhanh

### 1. Cài trực tiếp lên điện thoại Android (không cần cài Unity)
1. Tải hoặc lấy tệp `6. Source code/builds/ARFurniturePlacement.apk` chép sang điện thoại Android (Android 7.0+ đã cài *Google Play Services for AR*).
2. Cho phép cài đặt từ nguồn không xác định và cài đặt ứng dụng **AR Furniture Placement**.
3. Hoặc cài qua cáp USB (đã bật USB Debugging):
   ```bash
   adb install -r "6. Source code/builds/ARFurniturePlacement.apk"
   ```

### 2. Chạy bộ kiểm thử thuật toán (Python 3.8+ và `numpy`)
```bash
python3 "6. Source code/verification_tests/run_verification.py"
```

### 3. Mở dự án và biên dịch lại trong Unity 6
1. Clone repository vào đường dẫn **không chứa ký tự tiếng Việt có dấu** (ví dụ `D:\ar-furniture-placement-k2024` hoặc `/tmp/ar-furniture-placement-k2024`) để tránh lỗi đường dẫn của Android Gradle.
2. Mở **Unity Hub**, cài **Unity 6.0 LTS (`6000.0.85f2`)** kèm module **Android Build Support** (OpenJDK, Android SDK & NDK Tools).
3. Chọn **Add project from disk** và trỏ vào thư mục `6. Source code/unity_ar_furniture/`.
4. Chọn menu `AR Furniture -> 3. Build Android APK` (hoặc `File -> Build Profiles -> Android -> Build`).

Chi tiết từng mô-đun và cách sử dụng các chế độ thử nghiệm A/B/C xem thêm tại `6. Source code/README.md`.

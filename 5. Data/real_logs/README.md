# Thư mục lưu nhật ký thực nghiệm trên thiết bị Android thật (`real_logs/`)

Thư mục này dùng để lưu riêng các tệp dữ liệu đo đạc trực tiếp trên điện thoại Android thật, tách biệt hoàn toàn với các kết quả kiểm thử mô phỏng bằng Python tại `5. Data/reports/algorithm_benchmark_summary.csv`.

## Các tệp cần chép từ điện thoại Android sau khi chạy thử

Đường dẫn mặc định trên điện thoại sau khi bấm **Bat dau do** -> **Luu Log** hoặc dùng **AR Ruler** trong ứng dụng **AR Furniture Placement**:
- `Android/data/com.hcmus.arfurniture/files/ar_experiment_metrics.csv`
- `Android/data/com.hcmus.arfurniture/files/ar_ruler_measurements.csv`
- `Android/data/com.hcmus.arfurniture/files/room_model_s.json`

Cách kéo nhanh bằng cáp USB (khi bật USB Debugging):
```bash
adb pull /sdcard/Android/data/com.hcmus.arfurniture/files/ar_experiment_metrics.csv "5. Data/real_logs/"
adb pull /sdcard/Android/data/com.hcmus.arfurniture/files/ar_ruler_measurements.csv "5. Data/real_logs/"
adb pull /sdcard/Android/data/com.hcmus.arfurniture/files/room_model_s.json "5. Data/real_logs/"
```

Sau khi chép dữ liệu vào thư mục này, chạy lệnh sau để tự động tính bảng thống kê (trung bình +- độ lệch chuẩn) và vẽ biểu đồ phục vụ Chương 4:
```bash
python3 "6. Source code/verification_tests/analyze_real_logs.py"
```


# 5. Data - Dữ liệu mô hình 3D, Siêu dữ liệu và Chuẩn xác thực

Thư mục lưu trữ dữ liệu đầu vào/đầu ra cho giai đoạn tiền xử lý Offline (Chương 3) và đánh giá thực nghiệm (Chương 4).

## Cấu trúc thư mục

- `raw_models/`: 6 mô hình nội thất 3D lưới dày (`14.5k - 18.8k` tam giác/món) ở hệ tọa độ thô `Z-up`, đơn vị `cm`, lệch gốc tọa độ, kèm `raw_manifest.json`.
- `processed_models/`: 6 mô hình sau khi chạy `qem_preprocess.py` (đã chuẩn hóa trục `Y-up`, tỷ lệ `1:1` mét, điểm neo đáy `y = 0`, rút gọn lưới QEM xuống `5.0k - 6.0k` tam giác), lưu ở cả hai định dạng `.obj` và `.glb` (glTF 2.0 nhị phân cho Unity `glTFast`).
- `metadata/`: Tệp danh mục tổng `furniture_catalog.json` và 6 tệp `<id>.json` chứa kích thước thực `real_dimensions_m`, hộp bao `obb_local`, `allowed_support_types` và `clearance_front_m`.
- `groundtruth/`: `test_rooms_groundtruth.json` định nghĩa 3 không gian thử nghiệm chuẩn (phòng khách `4.5m x 5.2m`, phòng ngủ nhỏ `3.2m x 3.8m`, phòng chữ L đa giác lõm) cùng các đoạn chuẩn đo thước dây phục vụ đánh giá AR Ruler và bố trí A/B/C.
- `reports/`: Các tệp CSV thống kê kết quả chạy tiền xử lý QEM (`qem_decimation_report.csv`) và kết quả kiểm thử định lượng các thuật toán (`algorithm_benchmark_summary.csv`).


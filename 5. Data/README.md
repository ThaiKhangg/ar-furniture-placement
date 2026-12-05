# 5. Data - Dữ liệu mô hình 3D thật (CC0), Siêu dữ liệu và Nhật ký thực nghiệm

Thư mục lưu trữ dữ liệu đầu vào/đầu ra cho giai đoạn tiền xử lý Offline (Chương 3) và thực nghiệm đánh giá (Chương 4).

## Cấu trúc thư mục

- `raw_models/`: 6 mô hình nội thất 3D thật bản quyền **CC0 1.0 Universal** tải từ *Poly Haven* (`sofa_03`, `CoffeeTable_01`, `ArmChair_01`, `ClassicConsole_01`, `round_wooden_table_01`, `wooden_bookshelf_worn`, từ `5.6k` đến `10.4k` tam giác/món), kèm tệp `raw_manifest.json` ghi rõ `source_url`, `license` và thông số gốc.
- `textures/`: 12 ảnh bản đồ vật liệu PBR (`512x512` JPEG: 6 ảnh màu Diffuse và 6 ảnh Normal Map) trích xuất từ các bộ tài nguyên CC0 tương ứng.
- `processed_models/`: Các mô hình sau khi chạy `qem_preprocess.py` (chuẩn hóa trục `Y-up`, tỷ lệ `1:1` mét bảo toàn hình dáng gốc, điểm neo đáy `y = 0`, rút gọn lưới QEM theo ngưỡng sai số $\sqrt{\Delta} \le 2.5\text{ mm}$, đảm bảo sai số kích thước $e_{dim} \le 1.0\text{ mm}$), gồm 3 mức chi tiết `LOD0 / LOD1 / LOD2` (`.obj` có UV và pháp tuyến) cùng tệp `.glb` (glTF 2.0 nhúng ảnh Diffuse).
- `metadata/`: Danh mục tổng `furniture_catalog.json` (schema `2.0`) và 6 tệp `<id>.json` chứa `source_url`, `license`, `real_dimensions_m`, `obb_local`, `allowed_support_types`, `clearance_m` 4 phía, `against_wall`, `mass_kg`, `textures`, `lods` và `mesh_stats`.
- `groundtruth/`: `test_rooms_groundtruth.json` định nghĩa 3 không gian thử nghiệm chuẩn (phòng khách, phòng nhỏ, phòng chữ L đa giác lõm) và 7 đoạn chuẩn phục vụ kiểm thử thuật toán.
- `reports/`:
  - `qem_decimation_report.csv`: số liệu rút gọn QEM thật trên 6 mô hình 3D CC0 (tam giác trước/sau, 3 mức LOD, $\sqrt{\Delta_{\max}}$, $e_{dim}$, dung lượng `.glb`).
  - `preview_6_furniture_models.png` và `preview_qem_sofa_before_after.png`: ảnh kiểm tra trực quan 6 mô hình thật kèm hộp OBB, điểm neo đáy và chuỗi 3 mức LOD.
  - `algorithm_benchmark_summary.csv`: **kết quả kiểm thử thuật toán bằng mô phỏng Python** (tách biệt với số liệu thực nghiệm trên máy thật).
- `real_logs/`: Thư mục dành riêng để lưu tệp nhật ký CSV đo trực tiếp trên điện thoại Android thật (`ar_experiment_metrics.csv`, `ar_ruler_measurements.csv`, `room_model_s.json`) và tổng hợp bằng `analyze_real_logs.py`.

# Hướng dẫn Cập nhật Mã nguồn v5.3 & Build Ứng dụng AR Furniture Placement lên iPhone 14 (iOS / ARKit)

Tài liệu này hướng dẫn đầy đủ quy trình đồng bộ mã nguồn mới nhất từ GitHub, kiểm tra xác thực đúng phiên bản **v5.3 (Spatial Glass Pro + Vá lỗi thực tế iPhone 14)**, xuất dự án Xcode từ Unity 6 và cài đặt trực tiếp lên iPhone 14 trên máy macOS.

> **LƯU Ý QUAN TRỌNG TRƯỚC KHI BẮT ĐẦU:**
> Toàn bộ mã nguồn nâng cấp (AR Foundation `6.7.1` kèm cờ `UNITY_XR_ARKIT_LOADER_ENABLED` vá lỗi đen camera iOS, giao diện **Spatial Glass Pro v5.3** có nhãn tiếng Việt dưới toàn bộ nút icon, quét sàn đa tầng cho nền gạch trắng bóng, lưới chấm bi `ARFloorDotGrid`, 27 tệp C#, 4 shader URP, plugin rung iOS `ARFurnitureHaptics.mm`, phông `Be Vietnam Pro`) nằm trên nhánh `main` của repository GitHub:
> `https://github.com/ThaiKhangg/ar-furniture-placement.git`
>
> **Tuyệt đối KHÔNG kiểm tra hay build ngay trên thư mục local cũ trên máy Mac trước khi kéo code mới từ GitHub.** Các bản clone cũ trên máy Mac (từ ngày 11/12 trở về trước) vẫn là bản `v4.1` (`AR Foundation 6.0.8`) và thường có vài file Unity tự chỉnh sửa khi build lần trước làm chặn lệnh `git pull` thông thường.

---

## Bước 1: Đồng bộ mã nguồn v5.3 mới nhất từ GitHub (BẮT BUỘC CHẠY ĐẦU TIÊN)

Mở **Terminal** trên macOS và chạy đúng theo 1 trong 2 trường hợp sau (dùng đường dẫn **không dấu tiếng Việt**):

### Trường hợp A: Máy Mac đã có sẵn thư mục `~/ar-furniture-placement` (hoặc thư mục repo cũ)

```bash
# Thay ~/ar-furniture-placement bằng đường dẫn thư mục repo hiện có trên máy Mac nếu khác
cd ~/ar-furniture-placement

# Xóa các thay đổi tạm do Unity tự lưu ở lần build trước và kéo thẳng bản v5.2 mới nhất từ GitHub
git fetch origin main
git checkout -f main
git reset --hard origin/main

# Dọn sạch bản xuất Xcode cũ (tránh lẫn thư viện ARKit 6.0.8 cũ)
rm -rf "6. Source code/builds/iOS_Xcode"
```

*(Lưu ý: Lệnh `git reset --hard origin/main` giữ nguyên thư mục `Library/` bị bỏ qua trong `.gitignore`, giúp Unity mở lại nhanh hơn; chỉ cập nhật sạch toàn bộ `Assets/`, `Packages/`, `ProjectSettings/` và `5. Data/`.)*

### Trường hợp B: Máy Mac chưa clone repository lần nào

```bash
git clone https://github.com/ThaiKhangg/ar-furniture-placement.git ~/ar-furniture-placement
cd ~/ar-furniture-placement
```

---

## Bước 2: Kiểm tra xác thực đã có đúng mã nguồn v5.3 (BẮT BUỘC TRƯỚC KHI BUILD)

Chạy đoạn lệnh sau trong thư mục gốc repository (`~/ar-furniture-placement`) để chắc chắn 100% máy Mac đã nhận đủ code v5.3 từ GitHub:

```bash
cd ~/ar-furniture-placement

echo "=== 1. Kiem tra commit moi nhat (phai la v5.3) ==="
git log -1 --oneline

echo "=== 2. Kiem tra phien ban AR Foundation / ARKit / ARCore (phai la 6.7.1) ==="
grep -E "arfoundation|arkit|arcore" "6. Source code/unity_ar_furniture/Packages/manifest.json"

echo "=== 3. Kiem tra co UNITY_XR_ARKIT_LOADER_ENABLED trong ProjectSettings ==="
grep "UNITY_XR_ARKIT_LOADER_ENABLED" "6. Source code/unity_ar_furniture/ProjectSettings/ProjectSettings.asset"

echo "=== 4. Kiem tra du cac tep moi cua ban v5.3 ==="
PROJ="6. Source code/unity_ar_furniture"
echo "So tep C# (phai = 27):"
find "$PROJ/Assets/Scripts/ARFurniture" -name "*.cs" | wc -l
ls -1 \
  "$PROJ/Assets/Plugins/iOS/ARFurnitureHaptics.mm" \
  "$PROJ/Assets/Shaders/ARFurniture/ARFloorDotGrid.shader" \
  "$PROJ/Assets/Shaders/ARFurniture/SpatialGlassBlur.shader" \
  "$PROJ/Assets/Shaders/ARFurniture/CollisionFresnelRim.shader" \
  "$PROJ/Assets/Shaders/ARFurniture/TransparentShadowReceiver.shader" \
  "$PROJ/Assets/Scripts/ARFurniture/UI/ARFurnitureUITheme.cs" \
  "$PROJ/Assets/Scripts/ARFurniture/Rendering/WorldSpacePlacementGuides.cs" \
  "$PROJ/Assets/Scripts/ARFurniture/UI/RoomMinimapRenderer.cs" \
  "$PROJ/Assets/Resources/UI/SpatialGlassBlurMat.mat" \
  "$PROJ/Assets/Resources/UI/CollisionFresnelRimMat.mat"
```

**Điều kiện đạt để đi tiếp Bước 3:**
- `git log -1 --oneline` hiển thị commit **v5.3**.
- `manifest.json` hiển thị `com.unity.xr.arfoundation`, `com.unity.xr.arkit`, `com.unity.xr.arcore` đều là **`6.7.1`**.
- `ProjectSettings.asset` có dòng `iPhone: UNITY_XR_ARKIT_LOADER_ENABLED`.
- Có đủ **27 tệp C#** và tất cả 10 tệp liệt kê ở mục 4 đều tồn tại (không báo `No such file or directory`).

Nếu chưa đạt 3 điều kiện trên, **dừng lại và kiểm tra kết nối mạng / đường dẫn thư mục repo**, không build nhầm bản cũ.

---

## Bước 3: Xuất dự án Xcode (`builds/iOS_Xcode`) bằng Unity 6

Yêu cầu trên máy Mac: đã cài **Xcode** (đăng nhập sẵn 1 tài khoản Apple ID thường trong *Xcode -> Settings -> Accounts*) và **Unity Hub + Unity `6000.0.85f2`** kèm module **iOS Build Support**.

Có 2 cách xuất dự án Xcode (chọn 1 trong 2 cách, kết quả giống hệt nhau):

### Cách 1: Chạy tự động bằng dòng lệnh Terminal (nhanh, ít thao tác sai)

```bash
cd ~/ar-furniture-placement
UNITY_BIN="/Applications/Unity/Hub/Editor/6000.0.85f2/Unity.app/Contents/MacOS/Unity"
PROJ="$PWD/6. Source code/unity_ar_furniture"
IOS_OUT="$PWD/6. Source code/builds/iOS_Xcode"

# Xoa ban xuat cu neu con ton tai de dam bao build sach 100%
rm -rf "$IOS_OUT"

# Neu truoc do Unity tung mo ban 6.0.8, xoa PackageCache AR cu de UPM nap dung 6.7.1
rm -rf "$PROJ/Library/PackageCache/com.unity.xr.ar"*

# Xuat thang Xcode Project (tu dong dung 8 Prefab, Scene ARFurnitureDemo, Sprite/Shader v5.2 va cau hinh ARKit/Metal)
AR_IOS_XCODE_OUTPUT_DIR="$IOS_OUT" \
  "$UNITY_BIN" -batchmode -nographics -buildTarget iOS \
  -projectPath "$PROJ" \
  -executeMethod ARFurniture.Editor.ARFurnitureSceneBuilder.BuildIOSXcodeProjectBatch \
  -quit -logFile /tmp/unity_ios_build_v52.log

echo "EXIT_CODE=$?"
grep -E "XUAT XCODE|error CS|Shader error|Exception:" /tmp/unity_ios_build_v52.log | tail -n 30
```

Khi thấy dòng `XUAT XCODE PROJECT THANH CONG` và `EXIT_CODE=0`, **bắt buộc kiểm tra nhanh 3 điều kiện sau trước khi mở Xcode** (để chắc chắn ARKit native plugin và shader camera đã được đóng gói đủ, không bị đen màn hình camera):
```bash
echo "=== 1. Phai co libUnityARKit.a ==="
find "$IOS_OUT" -name "libUnityARKit.a"
echo "=== 2. Phai co arkit trong Info.plist ==="
grep -n -C 2 "arkit" "$IOS_OUT/Info.plist"
echo "=== 3. Phai co ARFurnitureHaptics.mm va Unity-iPhone.xcodeproj ==="
find "$IOS_OUT" -name "ARFurnitureHaptics.mm"
ls -d "$IOS_OUT/Unity-iPhone.xcodeproj"
```

### Cách 2: Bấm trực tiếp trên giao diện Unity Editor

1. Mở Unity Hub -> mở thư mục `~/ar-furniture-placement/6. Source code/unity_ar_furniture` bằng **Unity `6000.0.85f2`** (đợi Unity nạp xong gói AR Foundation `6.7.1`).
2. Chuyển nền tảng sang iOS: `File -> Build Profiles -> iOS -> Switch Platform`.
3. Trên thanh menu trên cùng của Unity Editor, bấm lần lượt:
   - `AR Furniture -> 1. Create Prefabs & AR Demo Scene` (tự cấu hình luôn Sprite 9-slice, vật liệu Kawase Blur / Fresnel Rim, 8 Prefab và Scene `ARFurnitureDemo.unity`).
   - `AR Furniture -> 5. Configure iOS ARKit Build Settings` (bật Apple ARKit Loader, Metal, ARM64, iOS 15+, khóa hướng dọc `Portrait` và quyền Camera).
   - `AR Furniture -> 6. Build iOS Xcode Project (Run on macOS)` -> xuất ra `6. Source code/builds/iOS_Xcode`.

---

## Bước 4: Ký chứng chỉ & Cài đặt trực tiếp lên iPhone 14 bằng Xcode

1. **Gỡ bản app cũ trên iPhone 14 (khuyến nghị):** Nhấn giữ icon *AR Furniture Placement* cũ trên màn hình chính iPhone -> chọn **Xóa ứng dụng** để xóa sạch dữ liệu cũ và tránh lỗi ghi đè chứng chỉ.
2. **Mở dự án Xcode:**
   ```bash
   open "$HOME/ar-furniture-placement/6. Source code/builds/iOS_Xcode/Unity-iPhone.xcodeproj"
   ```
3. **Cấu hình chữ ký (Signing):**
   - Nhấp vào dự án `Unity-iPhone` ở cột trái -> chọn Target **`Unity-iPhone`** -> mở tab **Signing & Capabilities**.
   - Tích chọn **Automatically manage signing**.
   - Chọn **Team** là tài khoản Apple ID cá nhân (miễn phí, không cần gói 99 USD).
   - Đổi **Bundle Identifier** thành một định danh duy nhất nếu Xcode báo trùng (ví dụ `com.hcmus.arfurniture.khang`).
4. **Kết nối iPhone 14 qua cáp USB:**
   - Mở khóa màn hình iPhone và bấm **Tin cậy máy tính này (Trust)** nếu được hỏi.
   - Đảm bảo đã bật *Chế độ nhà phát triển* (*Cài đặt -> Quyền riêng tư & Bảo mật -> Chế độ nhà phát triển*).
   - Kiểm tra nhận thiết bị (nếu dùng Terminal): `xcrun devicectl list devices`.
5. **Build & Cài đặt:**
   - Chọn thiết bị đích ở thanh trên cùng của Xcode là **iPhone 14**.
   - Bấm **Product -> Clean Build Folder (`⇧⌘K`)** nếu mở lại dự án cũ, sau đó bấm nút **Run (`⌘R`)**.
   - Chờ Xcode biên dịch IL2CPP và tự cài app vào máy (khoảng 2–4 phút).
6. **Tin cậy nhà phát triển trên iPhone (nếu cài lần đầu với Apple ID mới):**
   - Vào *Cài đặt -> Cài đặt chung -> Quản lý VPN & Thiết bị -> chọn Apple ID -> Tin cậy (Trust)*.
   - Chứng chỉ Apple ID miễn phí có hiệu lực 7 ngày; khi hết hạn chỉ cần cắm cáp vào Mac bấm `⌘R` trong Xcode là gia hạn thêm 7 ngày mà không cần xuất lại từ Unity.

---

## Bước 5: Kiểm tra nhanh trên iPhone 14 để xác nhận đúng bản v5.2

Sau khi mở ứng dụng trên iPhone 14 và cấp quyền Camera, kiểm tra nhanh 6 điểm sau:
1. **Hướng hiển thị đúng 100% (không xoay ngang 90°):** Hình ảnh camera và mặt sàn khớp thẳng đứng theo chiều cầm máy dọc (`Portrait`, 60 FPS).
2. **Trạng thái mới mở chưa thấy sàn:** Thanh trên hiện `Đang quét mặt sàn...`, giữa màn hình hiện thẻ kính `Di chuyển chậm điện thoại để quét sàn`, nút `+` ở đáy mờ và khóa bấm.
3. **Giao diện thương mại kính mờ xanh than (Spatial Glass Pro):** Khi phát hiện xong sàn, thẻ dẫn hướng tự mờ đi, nút `+` sáng viền xanh lá, màn hình thoáng (>85%), góc trái là `AR Studio`, góc phải dưới là nút cố định `Phương án bố cục` và `Hoàn tác`.
4. **Danh mục 3 nấc & bóng tiếp xúc:** Bấm thẻ tên đồ (`Sofa 3 chỗ`) mở dải cuộn ngang Peek 96 px -> bấm `Mở rộng` xem đủ 8 mẫu 3D studio; đồ đặt xuống có bóng tiếp xúc mềm và hiệu ứng nảy nhẹ + rung Haptics.
5. **Chế độ Bảo vệ đồ án (`GVHD`):** Bấm nút `GVHD` ở góc trên phải (hoặc vuốt 3 ngón xuống) -> nút chuyển màu xanh dương `#0A84FF`, hiện thanh `A | B | C`, nút ghi Log CSV, thẻ `Hình học Camera & Tâm chiếu` (`K, P_t, O_c, z_c → px`) và vòng chia độ 15° trên sàn.
6. **Thước đo AR & Phương án bố cục:** Chạm 2 điểm trên sàn trong `Thước đo AR` thấy dây đo 3D + 2 điểm neo tròn + thẻ `Smart-Fit` màu `#0A84FF`; trong `Phương án bố trí phòng` thấy ảnh chụp thật từ camera + nút chính `Tải lại` + nút phụ `Lưu đè` + nút xóa 2 nhịp (`Xóa?`).

---

## Ghi chú thiết bị & Xuất file `.ipa`

- **iPhone 14 tiêu chuẩn:** Chạy đầy đủ Apple ARKit (`PlaneClassifications` phân biệt Sàn/Bàn/Ghế/Sofa, ánh sáng HDR, bóng đổ URP, 3 lớp phát hiện vật cản thật, AR Ruler Smart-Fit, Haptics). Mô-đun LiDAR tự tắt nhẹ nhàng không tốn CPU.
- **iPhone dòng Pro (12 Pro trở lên) / iPad Pro có LiDAR:** Tự động bật thêm **Lớp 4 `LiDARMeshObstacleProvider`** quét lưới 3D phòng thật làm vật cản và làm nguồn đo ưu tiên `[LiDAR Mesh]` cho thước đo AR.
- **Cách xuất tệp `.ipa` lưu trữ (tùy chọn):** Trong Xcode chọn đích **Any iOS Device (arm64)** -> `Product -> Archive` -> trong cửa sổ Organizer chọn bản Archive -> **Distribute App -> Debugging / Ad Hoc** để xuất `.ipa`.

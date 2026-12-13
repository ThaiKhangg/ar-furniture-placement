# Hướng dẫn Build & Cài đặt ứng dụng AR Furniture Placement lên iPhone (iOS / ARKit)

Dự án Unity 6 + AR Foundation (`6.7.1`) đã được cấu hình sẵn gói `com.unity.xr.arkit` (`6.7.1`, đã vá triệt để lỗi xoay 90° `statusBarOrientation` trên iOS 27 / Xcode 27 SDK), giao diện **Spatial Glass Pro v5.2** (uGUI Retina + Kawase Blur URP + HDR Fresnel Rim + vòng chia độ 3D tương thích Metal + rung phản hồi iOS `ARFurnitureHaptics.mm`), khóa hướng dọc `Portrait`, chạy 60 FPS và có menu dựng tự động cho iOS. Khoảng 95% mã nguồn C# chạy chung cho cả Android (ARCore) và iPhone (ARKit).

> **Lưu ý thiết bị iPhone 14 & iPhone dòng Pro:**
> - **iPhone 14 bản tiêu chuẩn:** Hỗ trợ đầy đủ Apple ARKit (VIO 6-DoF ổn định, `PlaneClassifications` tự nhận biết Sàn/Bàn/Ghế/Sofa, ánh sáng HDR, bóng đổ URP Shadow Catcher, nối thẳng `Thước đo AR -> Khớp kích thước / Gợi ý 1:1`, và nhận diện đồ thật bằng phân tầng mặt phẳng + đám mây điểm 3D). Mô-đun LiDAR (`ARMeshManager`) tự tắt nhẹ nhàng không tốn CPU.
> - **iPhone dòng Pro (12 Pro / 13 Pro / 14 Pro / 15 Pro / 16 Pro) & iPad Pro có LiDAR:** Ứng dụng tự động kích hoạt thêm **Lớp 4 `LiDARMeshObstacleProvider` (`ARMeshManager` Scene Reconstruction)** để quét lưới 3D phòng thật làm vật cản va chạm (kể cả đồ chân thấp, tường trắng trơn), đo khoảng cách trực tiếp trên lưới `[LiDAR Mesh]` và che khuất thực-ảo LiDAR mà không cần sửa code.

## Chuẩn bị trên máy MacBook (mượn chạy 1 lần, không cần mua tài khoản Apple Developer 99 USD)

1. Cài **Xcode** (bản mới nhất từ Mac App Store) và đăng nhập sẵn 1 tài khoản **Apple ID thường (miễn phí)** trong *Xcode -> Settings -> Accounts*.
2. Cài **Unity Hub** + **Unity 6000.0.85f2** kèm module **iOS Build Support**.
3. Clone repository của nhóm vào đường dẫn **không dấu tiếng Việt** (nếu máy Mac đã clone trước đó thì chỉ cần chạy `cd ~/ar-furniture-placement && git pull origin main`):
   ```bash
   git clone https://github.com/ThaiKhangg/ar-furniture-placement.git ~/ar-furniture-placement
   ```

## Các bước build và cài thẳng lên iPhone 14

1. Mở thư mục `~/ar-furniture-placement/6. Source code/unity_ar_furniture` bằng **Unity 6000.0.85f2**.
2. Chuyển nền tảng sang iOS: `File -> Build Profiles -> iOS -> Switch Platform`.
3. Trên thanh menu trên cùng của Unity Editor, bấm lần lượt:
   - `AR Furniture -> 1. Create Prefabs & AR Demo Scene` (dựng đủ 8 Prefab CC0, URP Shadow Catcher và Scene AR).
   - `AR Furniture -> 5. Configure iOS ARKit Build Settings` (tự động bật Apple ARKit Loader, Metal, ARM64, iOS 15+ và quyền Camera).
   - `AR Furniture -> 6. Build iOS Xcode Project (Run on macOS)` để xuất thư mục `builds/iOS_Xcode`.
4. Mở tệp `builds/iOS_Xcode/Unity-iPhone.xcodeproj` bằng **Xcode**.
5. Trong Xcode:
   - Chọn target `Unity-iPhone` -> tab **Signing & Capabilities**.
   - Tích chọn **Automatically manage signing**, chọn **Team** là tài khoản Apple ID cá nhân, và đổi **Bundle Identifier** thành một tên duy nhất (ví dụ `com.hcmus.arfurniture.khang`).
6. Cắm **iPhone 14** vào MacBook bằng cáp USB (bật *Developer Mode* trong *Cài đặt -> Quyền riêng tư & Bảo mật -> Chế độ nhà phát triển* trên iPhone nếu được hỏi).
7. Chọn thiết bị đích là **iPhone 14** trên thanh trên cùng của Xcode rồi bấm nút **Run (Play)**.
8. Lần đầu mở ứng dụng trên iPhone, vào *Cài đặt -> Cài đặt chung -> Quản lý VPN & Thiết bị -> Tin cậy Apple ID của bạn* rồi mở ứng dụng sử dụng bình thường (chứng chỉ Apple ID miễn phí có hiệu lực 7 ngày, khi hết hạn chỉ cần cắm Mac bấm Run lại).

## Cách xuất tệp `.ipa` từ Xcode (nếu muốn lưu trữ hoặc cài qua AltStore/Sideloadly)

1. Trong Xcode, chọn thiết bị đích là **Any iOS Device (arm64)**.
2. Vào menu `Product -> Archive`.
3. Khi hộp thoại Organizer hiện ra, chọn bản Archive -> **Distribute App -> Debugging / Ad Hoc** (hoặc **Custom**) để xuất ra tệp `.ipa`.


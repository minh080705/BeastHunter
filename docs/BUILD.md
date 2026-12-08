# Build APK & phát hành thử (GitHub Releases)

Mục tiêu: ai cũng tải được file `.apk` từ trang GitHub và cài lên điện thoại Android để chơi thử — không cần Unity.

## 1. Build APK (máy có đủ package bên thứ ba)

1. Mở project bằng Unity **6000.6.9f1** (đã cài module *Android Build Support* kèm *OpenJDK* + *Android SDK & NDK Tools* —
   kiểm tra trong Unity Hub ▸ Installs ▸ ⚙ ▸ Add modules).
2. Menu **Beast Hunter ▸ Build ▸ Android APK** → **Build**.
   - Script `Assets/Editor/BeastHunterBuild.cs` tự đặt Player Settings: tên `Beast Hunter`, package
     `com.minh080705.beasthunter`, phiên bản `BeastHunterBuild.Version` (hiện **0.2.0**), IL2CPP, ARM64 + ARMv7, màn dọc.
   - Lần đầu Unity chuyển nền tảng sang Android và import lại texture (vài phút), build IL2CPP mất 5–15 phút.
3. Xong sẽ mở thư mục chứa **`Builds/Android/BeastHunter-v0.2.0.apk`** (thư mục `Builds/` không đưa lên git).

Build bằng dòng lệnh (Unity Editor phải đóng):

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Unity.exe" -batchmode -projectPath . -executeMethod BeastHunterBuild.BuildApkBatch -quit -logFile Logs/build_android.log
```

### Thử trên điện thoại của mình trước
- Cắm cáp USB, bật **Tuỳ chọn nhà phát triển ▸ Gỡ lỗi USB**, rồi dùng **File ▸ Build Profiles ▸ Android ▸ Run Device** — hoặc
- Chép file `.apk` sang điện thoại (Zalo / Google Drive / cáp) và mở để cài (xem mục 3).

## 2. Đưa lên GitHub Releases

1. Mở <https://github.com/minh080705/BeastHunter/releases/new>.
2. **Choose a tag** → gõ `v0.2.0` → *Create new tag on publish* (target: `main`).
3. **Release title**: `Beast Hunter v0.2.0`.
4. **Description**: chép mục `[0.2.0]` trong [CHANGELOG.md](../CHANGELOG.md) (dịch tiếng Anh nếu để trong CV) + dòng cài đặt:
   > Android 8.0+ (ARM). Download `BeastHunter-v0.2.0.apk`, open it on your phone and allow "Install unknown apps".
5. Kéo file `BeastHunter-v0.2.0.apk` vào ô **Attach binaries** → đợi tải lên xong → **Publish release**.

Link tải trực tiếp (đưa vào CV / README):
`https://github.com/minh080705/BeastHunter/releases/latest/download/BeastHunter-v0.2.0.apk`

## 3. Người chơi thử cài thế nào

1. Mở link trên bằng điện thoại Android (8.0 trở lên) → tải file `.apk`.
2. Mở file → Android hỏi **"Cho phép cài ứng dụng không rõ nguồn gốc"** → cho phép trình duyệt / trình quản lý file → **Cài đặt**.
3. Google Play Protect có thể cảnh báo "ứng dụng chưa được xác minh" (vì không tải từ Play Store) → **Vẫn cài đặt**.

iPhone không cài được APK. Muốn ai cũng chơi được thì làm thêm bản WebGL lên itch.io (chưa làm).

## 4. Bản sau

1. Sửa `Version` trong `BeastHunterBuild.cs` (ví dụ `0.3.0`) — versionCode tự tăng nên cài đè được bản cũ.
2. Chuyển mục `[Unreleased]` trong CHANGELOG thành `[0.3.0] — ngày`.
3. Build lại → tạo release `v0.3.0` như mục 2.

**Chữ ký APK:** hiện dùng *debug keystore* mặc định của Unity trên máy build. Cài đè bản mới chỉ được khi build trên **cùng
máy**. Muốn phát hành lâu dài (hoặc lên Google Play) thì tạo keystore riêng (Player Settings ▸ Publishing Settings ▸
Keystore Manager), **cất file .keystore + mật khẩu ngoài repo**, không commit.

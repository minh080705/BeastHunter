# Beast Hunter

> 🇬🇧 English: [README.md](README.md) (có ảnh, điểm nổi bật, giấy phép)

Game **hyper casual bắn tỉa màn dọc** (Unity 6, URP mobile): thợ săn chibi đội da hổ đứng trên tháp săn, vuốt để xoay,
**giữ** nút để ngắm (ống ngắm / kéo dây cung), **thả** để bắn. 10 màn tăng độ khó nhẹ: thú non cần bảo vệ, bẫy khúc gỗ,
Hổ Chúa, lợn lòi săn thú non, gấu cướp mồi.

**🎬 Video gameplay (33 s):** [BeastHunter-gameplay.mp4](https://github.com/minh080705/BeastHunter/releases/download/v0.2.0/BeastHunter-gameplay.mp4)
· **▶ Tải APK:** [Releases](https://github.com/minh080705/BeastHunter/releases/latest)

| | |
|---|---|
| Engine | Unity **6000.6.9f1**, URP 17.6, Animation Rigging 6.6, Test Framework 1.8 |
| Nền tảng | Android (portrait 1080×1920), 120 fps nếu máy hỗ trợ |
| Nhân vật / vũ khí | Blender 4.x+ (script `bpy` trong `blender/scripts/`) |

## Bắt đầu

1. Cài [Git LFS](https://git-lfs.com) **trước khi clone** (model, texture, âm thanh nằm trong LFS):
   ```
   git lfs install
   git clone <repo-url>
   ```
2. **Import package bên thứ ba** vào `Assets/ThirdParty/` (không có trong repo — giấy phép Asset Store không cho đăng lại,
   xem bảng dưới). Mở Unity trước khi import thì sẽ có thể báo thiếu asset — bình thường.
3. Mở bằng Unity Hub đúng phiên bản **6000.6.9f1** (kèm Android Build Support), chạy menu **Beast Hunter ▸ Setup Animals**
   (tạo lại clip lợn lòi) rồi **Setup Hunt Scene**.
4. Mở `Assets/Scenes/Hunt.unity` → Play. Game view để tỉ lệ dọc (9:16). Chọn màn: menu **Beast Hunter ▸ Levels**.

> Scene `Hunt.unity`, prefab nhân vật / thú, UI, sprite đều **sinh bằng code** từ menu **Beast Hunter ▸ …** — sửa tay sẽ mất khi
> dựng lại. Thứ tự: Setup Project → Setup Weapons → Setup Poses → Setup Animals → Setup Hunt Scene.

## Package bên thứ ba (tự tải)

Tìm trên [Unity Asset Store](https://assetstore.unity.com) theo nhà phát hành (danh sách cũng có trong [CREDITS.md](CREDITS.md)), import rồi **đặt đúng đường dẫn** dưới đây
(code dựng map / thú tìm prefab theo đường dẫn):

| Nhà phát hành | Package | Thư mục trong project | Dùng cho |
|---|---|---|---|
| ithappy | Animals FREE | `Assets/ThirdParty/ithappy/Animals_FREE` | hươu, ngựa, hổ |
| RedCambala | Wild Boar | `Assets/ThirdParty/RedCambala/Animals/WildBoar` | lợn lòi |
| Blink | Stylized Bear | `Assets/ThirdParty/Blink/Art/Animals/Stylized/Bear` | gấu |
| BluBlu Games | Low Poly Forest Mini Pack | `Assets/ThirdParty/BluBlu Games/Low Poly Forest Mini Pack` | núi nền |
| Pandazole | Ultimate Pack (Nature Environment) | `Assets/ThirdParty/Pandazole_Ultimate_Pack` | cây, bụi, đá, cỏ |
| Lux Art Studios | Vegetation Stylized Pack | `Assets/ThirdParty/Vegetation_Stylized_Pack_ByLuxArtStudios` | cây / bụi nhiều màu |

Repo chỉ chứa material URP / prefab / scene **tham chiếu** tới các package này, không chứa file gốc của chúng.

## Build APK / phát hành

Menu **Beast Hunter ▸ Build ▸ Android APK** → `Builds/Android/BeastHunter-v<phiên bản>.apk`. Hướng dẫn đầy đủ (GitHub Releases,
cài trên điện thoại): [docs/BUILD.md](docs/BUILD.md).

## Cấu trúc

```
Assets/
  Scripts/            BeastHunter.Runtime     — gameplay (Game, Animals, Aim, Weapons, Audio)
  Scripts/Debug/      BeastHunter.DebugTools  — harness quay / chụp tự động (chỉ chạy với tham số -bh…)
  Editor/             BeastHunter.Editor      — menu dựng scene, prefab, map, UI, âm thanh
  Tests/EditMode/     BeastHunter.Tests.EditMode
  Resources/          LevelDatabase, WeaponCatalog, SoundLibrary (dữ liệu chỉnh trong Inspector)
  Data/Weapons/       WeaponDef (chỉ số vũ khí)
  Art/, Audio/, Animation/, Prefabs/, Scenes/, Settings/
  ThirdParty/         package Asset Store — không có trong git, không sửa
blender/              script dựng nhân vật / vũ khí (.blend, FBX)
Tools/                script Python: chuẩn hoá âm thanh, báo cáo chuyển động
```

Chi tiết thiết kế, quy ước toạ độ, số liệu đã đo: xem [CLAUDE.md](CLAUDE.md). AI agent: đọc [AGENTS.md](AGENTS.md) (tóm tắt) rồi CLAUDE.md.

## Chỉnh dữ liệu

| Muốn sửa | Ở đâu |
|---|---|
| Màn chơi (số thú, loài, khoảng cách, luật) | `Assets/Resources/LevelDatabase.asset` |
| Số đạn, tốc độ chạy trốn theo màn | công thức trong `HuntLevels` (`AmmoFor`, `FleeSpeedFor`) |
| Vũ khí | `Assets/Data/Weapons/*.asset` + `Resources/WeaponCatalog.asset` |
| Âm lượng / pitch âm thanh | `Assets/Resources/SoundLibrary.asset` |

## Test & CI

- Trong Editor: **Window ▸ General ▸ Test Runner ▸ EditMode ▸ Run All**.
- GitHub Actions (`.github/workflows/ci.yml`, [GameCI](https://game.ci)): EditMode tests mỗi push / PR (không cần package
  bên thứ ba). Repo public không có package nên **không build APK trên CI** — build trên máy có đủ package. Chưa có secret thì job test tự bỏ qua (không báo đỏ). Cần secret `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`
  (xem [hướng dẫn kích hoạt](https://game.ci/docs/github/activation)).

## Đóng góp

Xem [CONTRIBUTING.md](CONTRIBUTING.md). Lịch sử thay đổi: [CHANGELOG.md](CHANGELOG.md).

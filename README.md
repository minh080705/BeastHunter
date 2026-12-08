# Beast Hunter

Game **hyper casual bắn tỉa màn dọc** (Unity 6, URP mobile): thợ săn chibi đội da hổ đứng trên tháp săn, vuốt để xoay,
**giữ** nút để ngắm (ống ngắm / kéo dây cung), **thả** để bắn. 10 màn tăng độ khó nhẹ: thú non cần bảo vệ, bẫy khúc gỗ,
Hổ Chúa, lợn lòi săn thú non, gấu cướp mồi.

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
2. Mở bằng Unity Hub đúng phiên bản **6000.6.9f1** (kèm Android Build Support).
3. Mở `Assets/Scenes/Hunt.unity` → Play. Game view để tỉ lệ dọc (9:16). Chọn màn: menu **Beast Hunter ▸ Levels**.

> Scene `Hunt.unity`, prefab nhân vật / thú, UI, sprite đều **sinh bằng code** từ menu **Beast Hunter ▸ …** — sửa tay sẽ mất khi
> dựng lại. Thứ tự: Setup Project → Setup Weapons → Setup Poses → Setup Animals → Setup Hunt Scene.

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
  ThirdParty/         package Asset Store — không sửa
blender/              script dựng nhân vật / vũ khí (.blend, FBX)
Tools/                script Python: chuẩn hoá âm thanh, báo cáo chuyển động
```

Chi tiết thiết kế, quy ước toạ độ, số liệu đã đo: xem [CLAUDE.md](CLAUDE.md).

## Chỉnh dữ liệu

| Muốn sửa | Ở đâu |
|---|---|
| Màn chơi (số thú, loài, khoảng cách, luật) | `Assets/Resources/LevelDatabase.asset` |
| Số đạn, tốc độ chạy trốn theo màn | công thức trong `HuntLevels` (`AmmoFor`, `FleeSpeedFor`) |
| Vũ khí | `Assets/Data/Weapons/*.asset` + `Resources/WeaponCatalog.asset` |
| Âm lượng / pitch âm thanh | `Assets/Resources/SoundLibrary.asset` |

## Test & CI

- Trong Editor: **Window ▸ General ▸ Test Runner ▸ EditMode ▸ Run All**.
- GitHub Actions (`.github/workflows/ci.yml`, [GameCI](https://game.ci)): EditMode tests mỗi push / PR; build APK Android khi
  push lên `main` (tải ở tab Actions ▸ Artifacts). Cần secret `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`
  (xem [hướng dẫn kích hoạt](https://game.ci/docs/github/activation)).

## Đóng góp

Xem [CONTRIBUTING.md](CONTRIBUTING.md). Lịch sử thay đổi: [CHANGELOG.md](CHANGELOG.md).

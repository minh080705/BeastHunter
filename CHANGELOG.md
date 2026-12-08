# Changelog

Theo [Keep a Changelog](https://keepachangelog.com/vi/1.1.0/), phiên bản theo [SemVer](https://semver.org/lang/vi/)
(tag `vX.Y.Z` — CI dùng tag để đánh số bản build Android).

## [Unreleased]

### Added
- Git + Git LFS, `.gitignore` / `.gitattributes` chuẩn Unity, GitHub Actions (GameCI: EditMode tests).
- Assembly definitions: `BeastHunter.Runtime`, `BeastHunter.DebugTools`, `BeastHunter.Editor`, `BeastHunter.Tests.EditMode`.
- `LevelDatabase` (Resources/LevelDatabase.asset): bảng màn chỉnh trong Inspector.
- EditMode tests: dữ liệu màn, công thức đạn / độ khó, WeaponCatalog.
- README, CONTRIBUTING, CHANGELOG; README tiếng Anh (ảnh, điểm nổi bật, làm cùng AI) + README.vi.md, LICENSE (MIT cho code), CREDITS.md, AGENTS.md.
- CI bỏ qua job test khi chưa có secret license Unity.

### Changed
- Package bên thứ ba gom vào `Assets/ThirdParty/`.
- File lớn tách `partial class` (MeadowBuilder, HuntSetup, AnimalSpawner) — không đổi hành vi.

### Removed
- Thư mục `Backups/` (thay bằng lịch sử git).
- Package Asset Store (`Assets/ThirdParty/`) và clip lợn lòi chép từ package khỏi repo (repo public) — tự import, xem README.
- Job build Android trên CI (cần package bên thứ ba).

## [0.1.0] — 2026-12-08

Bản đầu tiên đưa vào git: nhân vật thợ săn da hổ (Blender → Unity Humanoid, IK hai tay), súng trường + cung,
bãi săn Meadow 10 bố cục, AI thú (hươu, ngựa, hổ, lợn lòi, gấu), 10 màn (thú non, bẫy khúc gỗ, Hổ Chúa), sảnh + màn
WEAPONS + HUD kiểu Johnny Trigger, kill cam, âm thanh cơ bản + nhạc nền.

### Asset bên thứ ba
- ithappy — Animals FREE (hươu, ngựa, hổ)
- RedCambala — Wild Boar; Blink — Stylized Bear
- BluBlu Games — Low Poly Forest Mini Pack
- Pandazole — Ultimate Pack (Nature Environment)
- Lux Art Studios — Vegetation Stylized Pack

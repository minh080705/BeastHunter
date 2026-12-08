# Changelog

Theo [Keep a Changelog](https://keepachangelog.com/vi/1.1.0/), phiên bản theo [SemVer](https://semver.org/lang/vi/)
(tag `vX.Y.Z` = `BeastHunterBuild.Version` = số trên tên file APK).

## [Unreleased]

### Removed
- CI GitHub Actions (GameCI): license Unity 6 Personal (`.ulf`) bị máy chủ Unity từ chối trên CI ("TimeStamp validation failed"). Test chạy trong Unity Test Runner.

## [0.2.0] — 2026-12-08

Bản APK đầu tiên phát hành thử (GitHub Releases).

### Fixed
- Lợn lòi / gấu đứng im khi con mồi chạy sát tháp săn (đích đuổi ngoài NavMesh → chọn lại con mồi không có đường).
- Lỗi đỏ trong Console do scene demo của gói Lux (chuyển ra `ThirdPartyUnused/`).

### Added
- Menu **Beast Hunter ▸ Build ▸ Android APK** (`BeastHunterBuild`): Player Settings cố định, IL2CPP, ARM64 + ARMv7 → `Builds/Android/`.
- `docs/BUILD.md`: hướng dẫn build APK, phát hành lên GitHub Releases, cài trên điện thoại.
- Nguồn âm thanh (Pixabay) trong CREDITS.md.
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

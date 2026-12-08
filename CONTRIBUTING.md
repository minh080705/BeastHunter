# Quy ước làm việc

## Git

- `main` luôn chạy được. Làm việc trên nhánh `feature/<tên>`, `fix/<tên>` → Pull Request → EditMode tests xanh (Unity Test Runner) → merge.
- Commit nhỏ, tiêu đề tiếng Anh ngắn ở thể mệnh lệnh (`Add bear stagger animation`), thân giải thích *vì sao* nếu cần.
- Asset nhị phân (fbx, png, wav, ogg, blend…) tự đi qua **Git LFS** theo `.gitattributes` — kiểm tra `git lfs install` đã chạy.
- **Scene / prefab dễ xung đột**: báo trước trong nhóm khi sửa `Hunt.unity` hoặc prefab dùng chung. Scene Hunt sinh bằng code →
  ưu tiên sửa code builder rồi chạy lại menu thay vì sửa tay. Đã cấu hình UnityYAMLMerge (`merge=unityyamlmerge`); muốn dùng,
  thêm vào `.git/config`:
  ```
  [merge "unityyamlmerge"]
      name = Unity SmartMerge
      driver = '<Unity>/Editor/Data/Tools/UnityYAMLMerge.exe' merge -p %O %B %A %A
  ```
- Không commit: `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Screenshots/`, file build (đã có trong `.gitignore`).
  Không có thư mục backup — muốn quay lại bản cũ thì dùng lịch sử git / tag.

## Code

- Namespace theo thư mục: `BeastHunter.Game`, `BeastHunter.Animals`, `BeastHunter.Weapons`, `BeastHunter.Aim`,
  `BeastHunter.Audio`, `BeastHunter.DebugTools`. Code Editor để ở `Assets/Editor` (assembly `BeastHunter.Editor`).
- Phụ thuộc một chiều: **Runtime ← DebugTools ← Editor**. Runtime không được `using` UnityEditor (trừ trong `#if UNITY_EDITOR`)
  hay DebugTools.
- Mỗi `MonoBehaviour` / `ScriptableObject` một file cùng tên. File > ~800 dòng thì tách `partial class` theo phần
  (`Tên.Phần.cs`).
- Dữ liệu thiết kế (màn, vũ khí, âm thanh) nằm trong asset ScriptableObject, không viết cứng trong code.
- Chữ hiển thị trong game: tiếng Anh đơn giản, IN HOA. UI theo kiểu Sticker (xem CLAUDE.md).
- Comment / tài liệu nội bộ: tiếng Việt, giữ thuật ngữ kỹ thuật tiếng Anh.

## Test

- Logic thuần (công thức, dữ liệu) → EditMode test trong `Assets/Tests/EditMode`. Thêm test khi sửa công thức hoặc thêm màn.
- Gameplay → harness tự động (`-bhHunt`, `-bhAuto`, xem CLAUDE.md mục Kiểm tra tự động) chạy batchmode khi Editor đóng.

## Asset bên thứ ba

- Đặt trong `Assets/ThirdParty/<Nhà phát hành>/…`, không sửa file gốc (material URP riêng để ở `Assets/Art/...`).
- `Assets/ThirdParty/` **không đưa lên git** (repo public; giấy phép Asset Store cấm đăng lại). Không chép file của package
  (mesh, texture, clip) ra ngoài thư mục đó — cần bản sửa thì sinh bằng code lúc Setup (như clip lợn lòi).
- Thêm package mới: ghi vào bảng trong README + CHANGELOG.

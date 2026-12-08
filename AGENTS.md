# AGENTS.md — hướng dẫn cho AI agent

Repo game **Beast Hunter** (Unity 6000.6.9f1, URP mobile, Android dọc) — phát triển chủ yếu bằng AI.
**Tài liệu đầy đủ (thiết kế, số liệu, quy ước): [CLAUDE.md](CLAUDE.md) — đọc trước khi sửa.** File này chỉ là tóm tắt nhanh.

## Ngôn ngữ
- Trả lời người dùng bằng **tiếng Việt**, giữ thuật ngữ kỹ thuật tiếng Anh. Comment code tiếng Việt.
- Chữ hiển thị trong game: tiếng Anh đơn giản, IN HOA, UI tối giản kiểu Sticker.

## Sau khi clone (thiếu gì)
- `Assets/ThirdParty/` **không có trong repo** (giấy phép Asset Store). Thiếu nó thì scene Hunt mất thú / cây / bụi, nhưng
  **code vẫn biên dịch và EditMode tests vẫn chạy**. Danh sách package + đường dẫn: [CREDITS.md](CREDITS.md).
- Clip lợn lòi `Assets/Animation/Animals/Boar/` sinh lại bằng menu **Beast Hunter ▸ Setup Animals** (cần package).
- Ảnh kiểm tra `Screenshots/`, `blender/previews/` không có trong repo — tự sinh lại bằng harness / script.

## Cấu trúc code
| Assembly | Thư mục | Ghi chú |
|---|---|---|
| `BeastHunter.Runtime` | `Assets/Scripts` (trừ Debug) | gameplay; KHÔNG tham chiếu DebugTools / UnityEditor (trừ `#if UNITY_EDITOR`) |
| `BeastHunter.DebugTools` | `Assets/Scripts/Debug` | harness quay / chụp tự động, chỉ chạy với tham số `-bh…` |
| `BeastHunter.Editor` | `Assets/Editor` | menu **Beast Hunter ▸ …** dựng scene, prefab, map, UI, âm thanh |
| `BeastHunter.Tests.EditMode` | `Assets/Tests/EditMode` | NUnit |

- Dữ liệu: màn `Assets/Resources/LevelDatabase.asset`, vũ khí `Assets/Data/Weapons/*.asset` + `Resources/WeaponCatalog.asset`,
  âm thanh `Resources/SoundLibrary.asset`. Đạn / tốc độ chạy trốn theo màn = công thức trong `HuntLevels`.
- **Scene `Hunt.unity`, prefab nhân vật / thú, UI, sprite đều sinh bằng code** → sửa code builder rồi chạy lại menu, đừng
  sửa YAML scene / prefab bằng tay. Thứ tự: Setup Project → Setup Weapons → Setup Poses → Setup Animals → Setup Hunt Scene.
- Nhân vật / vũ khí: script Blender `blender/scripts/*.py` (xem CLAUDE.md mục Quy trình).

## Kiểm tra thay đổi
- **Unity Editor đang mở thì không chạy được batchmode.** Kiểm tra biên dịch nhanh bằng Roslyn đi kèm Unity (không cần mở Editor,
  cần thư mục `Library/` đã có từ lần mở project trước):
  ```bash
  E="C:/Program Files/Unity/Hub/Editor/6000.6.9f1/Editor/Data"; M="$E/Managed/UnityEngine"; O="<thư mục tạm>"
  R=""; for f in "$M"/UnityEngine*.dll "$M"/UnityEditor*.dll Library/ScriptAssemblies/Unity.*.dll Library/ScriptAssemblies/UnityEngine.UI.dll Library/ScriptAssemblies/UnityEditor.UI.dll; do R="$R -r:\"$f\""; done
  C="\"$E/DotNetSdk/dotnet.exe\" \"$(ls -d "$E"/DotNetSdk/sdk/*/Roslyn/bincore)/csc.dll\" -nologo -noconfig -nostdlib -target:library -nowarn:1701,1702,0414,0162,0618 -langversion:latest -r:\"$E/NetStandard/ref/2.1.0/netstandard.dll\" $R"
  RT=$(find Assets/Scripts -name '*.cs' -not -path '*/Debug/*' | sed 's/.*/"&"/' | tr '\n' ' ')
  eval "$C -define:UNITY_EDITOR -out:\"$O/rt.dll\" $RT"
  eval "$C -define:UNITY_EDITOR -r:\"$O/rt.dll\" -out:\"$O/dbg.dll\" -recurse:'Assets/Scripts/Debug/*.cs'"
  eval "$C -define:UNITY_EDITOR -r:\"$O/rt.dll\" -r:\"$O/dbg.dll\" -out:\"$O/ed.dll\" -recurse:'Assets/Editor/*.cs'"
  ```
  Không in gì = biên dịch sạch.
- Editor đóng: test `Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults results.xml`;
  chơi tự động `-executeMethod BeastHunterHuntSetup.Capture -bhHunt -bhAuto -bhLevel N` (xem CLAUDE.md mục Kiểm tra tự động).
- Không có CI (license Unity 6 Personal không kích hoạt được trên GameCI). Chạy EditMode tests trong Unity: Window ▸ General ▸ Test Runner.
- Build APK: menu **Beast Hunter ▸ Build ▸ Android APK** hoặc `-executeMethod BeastHunterBuild.BuildApkBatch` (Editor đóng); phiên bản = `BeastHunterBuild.Version` = CHANGELOG = tag git. Xem [docs/BUILD.md](docs/BUILD.md).

## Quy tắc làm việc
- Mỗi việc xong = 1 commit nhỏ, tiêu đề tiếng Anh; chỉ push khi người dùng bảo. Không tạo thư mục backup — dùng git.
- Không sửa / chép file trong `Assets/ThirdParty/`. Mỗi MonoBehaviour một file cùng tên; file lớn tách `partial class`.
- Cập nhật CLAUDE.md khi đổi thiết kế / số liệu (đó là bộ nhớ dài hạn của dự án cho AI).

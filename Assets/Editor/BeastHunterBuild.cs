using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Build APK Android để phát hành thử (GitHub Releases): đặt cố định Player Settings (package name, phiên bản, IL2CPP,
/// ARM64 + ARMv7, màn dọc) rồi build scene Hunt → Builds/Android/BeastHunter-v&lt;Version&gt;.apk.
/// Menu: Beast Hunter ▸ Build ▸ Android APK. Batchmode (Editor phải đóng):
/// <c>Unity.exe -batchmode -projectPath . -executeMethod BeastHunterBuild.BuildApkBatch -quit -logFile Logs/build_android.log</c>.
/// Đổi phiên bản: sửa <see cref="Version"/> + CHANGELOG + tag git vX.Y.Z cùng lúc.
/// </summary>
public static class BeastHunterBuild
{
    /// <summary>Phiên bản (SemVer) — trùng mục trong CHANGELOG.md và tag git v&lt;Version&gt;.</summary>
    public const string Version = "0.2.0";
    const string AppId = "com.minh080705.beasthunter";
    const string Company = "Minh";
    const string Product = "Beast Hunter";
    const string OutDir = "Builds/Android";
    static readonly string[] Scenes = { "Assets/Scenes/Hunt.unity" };

    /// <summary>Package Asset Store bắt buộc (thiếu thì game không có thú / cây) — xem CREDITS.md.</summary>
    static readonly string[] RequiredThirdParty =
    {
        "Assets/ThirdParty/ithappy/Animals_FREE",
        "Assets/ThirdParty/RedCambala/Animals/WildBoar",
        "Assets/ThirdParty/Blink/Art/Animals/Stylized/Bear",
        "Assets/ThirdParty/BluBlu Games/Low Poly Forest Mini Pack",
        "Assets/ThirdParty/Pandazole_Ultimate_Pack",
        "Assets/ThirdParty/Vegetation_Stylized_Pack_ByLuxArtStudios",
    };

    public static string ApkPath => $"{OutDir}/BeastHunter-v{Version}.apk";

    [MenuItem("Beast Hunter/Build/Android APK", priority = 200)]
    static void BuildApkMenu()
    {
        if (!EditorUtility.DisplayDialog("Build Android APK",
                $"Build {Product} v{Version} → {ApkPath}\n\nLần đầu chuyển sang Android sẽ import lại texture (vài phút), build IL2CPP mất 5–15 phút.",
                "Build", "Huỷ")) return;
        if (BuildApk(out string msg)) EditorUtility.RevealInFinder(ApkPath);
        EditorUtility.DisplayDialog("Build Android APK", msg, "OK");
    }

    [MenuItem("Beast Hunter/Build/Open Builds Folder", priority = 201)]
    static void OpenFolder()
    {
        Directory.CreateDirectory(OutDir);
        EditorUtility.RevealInFinder(OutDir);
    }

    /// <summary>Batchmode: thoát với mã 0 nếu build thành công.</summary>
    public static void BuildApkBatch()
    {
        bool ok = BuildApk(out string msg);
        Debug.Log("[Build] " + msg);
        EditorApplication.Exit(ok ? 0 : 1);
    }

    static bool BuildApk(out string message)
    {
        var missing = RequiredThirdParty.Where(p => !AssetDatabase.IsValidFolder(p)).ToArray();
        if (missing.Length > 0)
        {
            message = "Thiếu package bên thứ ba (xem CREDITS.md):\n" + string.Join("\n", missing);
            Debug.LogError("[Build] " + message);
            return false;
        }

        ApplyPlayerSettings();
        Directory.CreateDirectory(OutDir);
        EditorUserBuildSettings.buildAppBundle = false;   // .apk cài thẳng (không phải .aab của Google Play)

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = Scenes,
            locationPathName = ApkPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        });
        var s = report.summary;
        if (s.result != BuildResult.Succeeded)
        {
            message = $"Build lỗi ({s.result}, {s.totalErrors} lỗi) — xem Console.";
            Debug.LogError("[Build] " + message);
            return false;
        }
        message = $"Xong: {ApkPath}\n{s.totalSize / (1024f * 1024f):0.0} MB, {s.totalTime.TotalMinutes:0.0} phút.";
        Debug.Log("[Build] " + message);
        return true;
    }

    static void ApplyPlayerSettings()
    {
        var android = NamedBuildTarget.Android;
        PlayerSettings.companyName = Company;
        PlayerSettings.productName = Product;
        PlayerSettings.bundleVersion = Version;
        PlayerSettings.SetApplicationIdentifier(android, AppId);
        PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
        PlayerSettings.Android.bundleVersionCode = VersionCode(Version);
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
    }

    /// <summary>0.2.0 → 200, 1.4.12 → 10412 (versionCode phải tăng dần để cài đè bản cũ).</summary>
    static int VersionCode(string v)
    {
        var p = v.Split('.').Select(x => int.TryParse(x, out int n) ? n : 0).Concat(new[] { 0, 0, 0 }).Take(3).ToArray();
        return p[0] * 10000 + p[1] * 100 + p[2];
    }
}

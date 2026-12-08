// BeastHunterWeaponData.cs — dữ liệu vũ khí chọn được ở màn WEAPONS của sảnh (partial của BeastHunterHuntSetup).
//   Assets/Data/Weapons/<Id>.asset (WeaponDef Rifle, Bow — chỉ số mặc định, chỉ ghi lúc tạo mới, sửa tay vẫn giữ)
//   Assets/Resources/WeaponCatalog.asset (thứ tự vũ khí trên màn WEAPONS; vũ khí thêm tay vẫn giữ)
//   Assets/Art/UI/Weapons/Icon_<id>.png (ô vũ khí, nút WEAPONS) + Showcase_<id>.png (ảnh to nằm ngang đầu màn WEAPONS) —
//   chụp từ prefab cho WeaponDef chưa có ảnh; ảnh vẽ tay gán thẳng vào WeaponDef không bị ghi đè.
// Setup Hunt Scene tự gọi (chỉ chụp ảnh còn thiếu). Menu Beast Hunter ▸ Setup Weapon Data: chụp lại mọi ảnh tự chụp
// (sau khi sửa model / prefab vũ khí). Batchmode: -executeMethod BeastHunterHuntSetup.SetupWeaponDataMenu -quit
// Thêm vũ khí: Create ▸ Beast Hunter ▸ Weapon (đặt id, prefab, chỉ số) → kéo vào WeaponCatalog → chạy Setup Hunt Scene.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using BeastHunter.Game;
using BeastHunter.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static partial class BeastHunterHuntSetup
{
    const string WeaponDataDir = "Assets/Data/Weapons";
    const string CatalogPath = "Assets/Resources/WeaponCatalog.asset";
    const string WeaponIconDir = UiDir + "/Weapons";

    [MenuItem("Beast Hunter/Setup Weapon Data")]
    public static void SetupWeaponDataMenu()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string open = EditorSceneManager.GetActiveScene().path;
        RenderWeaponArt(SetupWeaponData(), force: true);
        if (!Application.isBatchMode && !string.IsNullOrEmpty(open) && File.Exists(open)) EditorSceneManager.OpenScene(open);
        Debug.Log("[WeaponData] DONE");
    }

    [MenuItem("Beast Hunter/Reset Progress")]
    public static void ResetProgress()
    {
        LevelProgress.Reset();
        Debug.Log("[WeaponData] Đã xoá tiến độ (level mở, sao, vũ khí chọn).");
    }

    /// <summary>Build Settings: Hunt đầu tiên (game chỉ có 1 scene: sảnh = bãi săn), còn lại giữ thứ tự; bỏ scene Menu cũ.</summary>
    static void EnsureBuildOrder()
    {
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath && s.path != "Assets/Scenes/Menu.unity").ToList();
        if (File.Exists(ScenePath)) list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }

    // ------------------------------------------------------------ Dữ liệu vũ khí
    struct WeaponSeed
    {
        public string id, name, prefab;
        public int power, magazine;
        public float cooldown, reload, fov, speed, recoil;
    }

    /// <summary>Vũ khí có sẵn (số = giá trị đang dùng trong ShooterController). Chỉ ghi khi tạo asset mới.</summary>
    static readonly WeaponSeed[] Seeds =
    {
        new WeaponSeed { id = "Rifle", name = "RIFLE", prefab = "Assets/Prefabs/Weapons/Rifle.prefab",
                         power = 1, magazine = 5, cooldown = 0.8f, reload = 1.6f, fov = 12f, speed = 360f, recoil = 1.2f },
        new WeaponSeed { id = "Bow", name = "BOW", prefab = "Assets/Prefabs/Weapons/Bow.prefab",
                         power = 1, magazine = 3, cooldown = 0.5f, reload = 1.2f, fov = 20f, speed = 160f, recoil = 0f },
    };

    static WeaponCatalog SetupWeaponData()
    {
        BeastHunterSetup.EnsureFolder(WeaponDataDir);
        BeastHunterSetup.EnsureFolder("Assets/Resources");
        var defs = new List<WeaponDef>();
        foreach (var s in Seeds)
        {
            string path = $"{WeaponDataDir}/{s.id}.asset";
            var d = AssetDatabase.LoadAssetAtPath<WeaponDef>(path);
            if (d == null)
            {
                d = ScriptableObject.CreateInstance<WeaponDef>();
                d.id = s.id;
                d.displayName = s.name;
                d.power = s.power;
                d.magazine = s.magazine;
                d.cooldown = s.cooldown;
                d.reloadTime = s.reload;
                d.zoomFov = s.fov;
                d.projectileSpeed = s.speed;
                d.recoil = s.recoil;
                AssetDatabase.CreateAsset(d, path);
            }
            if (d.prefab == null)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(s.prefab);
                d.prefab = go != null ? go.GetComponent<Weapon>() : null;
                if (d.prefab == null) Debug.LogWarning($"[WeaponData] Không thấy prefab {s.prefab} — chạy Setup Weapons trước.");
                EditorUtility.SetDirty(d);
            }
            defs.Add(d);
        }

        var cat = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(CatalogPath);
        if (cat == null)
        {
            cat = ScriptableObject.CreateInstance<WeaponCatalog>();
            cat.weapons = defs.ToArray();
            AssetDatabase.CreateAsset(cat, CatalogPath);
        }
        else
        {
            var list = (cat.weapons ?? new WeaponDef[0]).Where(w => w != null).ToList();
            foreach (var d in defs)
                if (!list.Contains(d)) list.Add(d);
            cat.weapons = list.ToArray();
            EditorUtility.SetDirty(cat);
        }
        AssetDatabase.SaveAssets();
        return cat;
    }

    // ------------------------------------------------------------ Ảnh vũ khí
    /// <summary>
    /// Chụp prefab vũ khí bằng camera trực giao nhìn ngang (nòng / mũi tên sang phải) trong scene tạm; nền trong suốt tách bằng
    /// 2 lần chụp nền đen / nền trắng (alpha = 1 − (trắng − đen)):
    ///  - icon 512×384 (ô vũ khí, tab, nút WEAPONS ở sảnh): súng ngóc nòng 12°, cung nghiêng 35°;
    ///  - showcase 1024×512 (ảnh to đầu màn WEAPONS): nằm ngang — súng nòng sang phải, cung cong lên, dây ở dưới.
    /// force = false: chỉ chụp ảnh còn thiếu; true: chụp lại mọi ảnh tự chụp (Icon_*, Showcase_*). Ảnh vẽ tay giữ nguyên.
    /// Mở scene trống mới (scene đang mở bị đóng — Setup Hunt Scene dựng lại scene Hunt ngay sau đó).
    /// </summary>
    static void RenderWeaponArt(WeaponCatalog cat, bool force)
    {
        bool Auto(Sprite s, string prefix) => s != null && AssetDatabase.GetAssetPath(s).StartsWith($"{WeaponIconDir}/{prefix}_");
        bool NeedIcon(WeaponDef d) => d.icon == null || force && Auto(d.icon, "Icon");
        bool NeedShowcase(WeaponDef d) => d.showcase == null || force && Auto(d.showcase, "Showcase");
        var todo = cat.weapons.Where(d => d != null && d.prefab != null && (NeedIcon(d) || NeedShowcase(d)))
                              .Select(AssetDatabase.GetAssetPath).ToList();   // đường dẫn: NewScene dỡ asset đang nạp
        if (todo.Count == 0) return;
        BeastHunterSetup.EnsureFolder(WeaponIconDir);

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.fog = false;
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.62f, 0.6f, 0.58f);
        var key = new GameObject("Key", typeof(Light)).GetComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.25f;
        key.color = new Color(1f, 0.96f, 0.9f);
        key.transform.rotation = Quaternion.Euler(35f, -120f, 0f);   // từ trước-trên chiếu vào mặt nhìn thấy (+X)

        var cam = new GameObject("WeaponCam", typeof(Camera)).GetComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.allowHDR = false;
        cam.allowMSAA = true;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 20f;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;

        foreach (var defPath in todo)
        {
            var d = AssetDatabase.LoadAssetAtPath<WeaponDef>(defPath);
            if (d == null || d.prefab == null) continue;
            bool bow = d.Kind == WeaponType.Bow;
            // Nòng hướng +Z → nhìn từ +X thì nòng chĩa sang phải. Xoay quanh X = xoay trong mặt phẳng ảnh
            if (NeedIcon(d))
                d.icon = ShootWeapon(d, cam, Quaternion.Euler(bow ? 35f : -12f, 0f, 0f), 512, 384, $"{WeaponIconDir}/Icon_{d.id}.png") ?? d.icon;
            if (NeedShowcase(d))
                d.showcase = ShootWeapon(d, cam, Quaternion.Euler(bow ? -90f : 0f, 0f, 0f), 1024, 512,
                                         $"{WeaponIconDir}/Showcase_{d.id}.png") ?? d.showcase;
            EditorUtility.SetDirty(d);
        }
        AssetDatabase.SaveAssets();
    }

    static Sprite ShootWeapon(WeaponDef d, Camera cam, Quaternion rot, int W, int H, string path)
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(d.prefab.gameObject);
        inst.transform.rotation = rot;
        var rends = inst.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) { Object.DestroyImmediate(inst); return null; }
        var b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);

        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
        cam.targetTexture = rt;
        cam.aspect = (float)W / H;
        cam.transform.SetPositionAndRotation(b.center + Vector3.right * 8f, Quaternion.LookRotation(Vector3.left));
        cam.orthographicSize = Mathf.Max(b.extents.y, b.extents.z / cam.aspect) * 1.08f;
        var black = Grab(cam, rt, Color.black);
        var white = Grab(cam, rt, Color.white);
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(inst);

        var px = new Color[W * H];
        for (int i = 0; i < px.Length; i++)
        {
            Color k = black[i], w = white[i];
            float a = Mathf.Clamp01(1f - ((w.r - k.r) + (w.g - k.g) + (w.b - k.b)) / 3f);
            px[i] = a > 0.004f ? new Color(Mathf.Clamp01(k.r / a), Mathf.Clamp01(k.g / a), Mathf.Clamp01(k.b / a), a) : Color.clear;
        }
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite(path, tex);
    }

    static Color[] Grab(Camera cam, RenderTexture rt, Color bg)
    {
        cam.backgroundColor = bg;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
        tex.ReadPixels(new UnityEngine.Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        var px = tex.GetPixels();
        Object.DestroyImmediate(tex);
        return px;
    }
}

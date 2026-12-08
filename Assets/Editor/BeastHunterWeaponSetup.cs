// BeastHunterWeaponSetup.cs — import vũ khí (Rifle, Bow, Arrow) + tạo prefab. Chạy lại an toàn.
// Menu: Beast Hunter ▸ Setup Weapons
// Batchmode: Unity.exe -batchmode -projectPath "<project>" -executeMethod BeastHunterWeaponSetup.Run -quit
//
// Không đụng tới Scenes/Main.unity: ảnh kiểm tra được chụp trong một scene tạm không lưu.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using BeastHunter.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BeastHunterWeaponSetup
{
    const string WeaponDir = "Assets/Art/Weapons";
    const string WeaponMatDir = WeaponDir + "/Materials";
    const string PrefabDir = "Assets/Prefabs/Weapons";

    // Material riêng của vũ khí; M_Leather và M_Bone dùng chung với nhân vật
    static readonly (string name, string hex)[] WeaponMaterials =
    {
        ("M_Wood", "#A9693A"), ("M_Metal", "#3A3F44"), ("M_Stone", "#9A968E"),
        ("M_Feather", "#C8402E"), ("M_String", "#E8DCC0"),
    };
    static readonly string[] SharedFromCharacter = { "M_Leather", "M_Bone" };

    [MenuItem("Beast Hunter/Setup Weapons")]
    public static void Run()
    {
        ImportAll();
        BeastHunterPoseSetup.ApplyPoses();   // prefab vừa tạo lại → tính lại điểm IK
        Verify(Load("Rifle"), Load("Bow"), Load("Arrow"));
        Debug.Log("[WeaponSetup] DONE");
    }

    /// <summary>Import 3 FBX vũ khí và tạo lại prefab (chưa có điểm IK — xem BeastHunterPoseSetup).</summary>
    public static void ImportAll()
    {
        var mats = SetupMaterials();
        ImportAndPrefab("Rifle", mats, skinned: false, WeaponType.Rifle, HandSide.Right);
        ImportAndPrefab("Bow", mats, skinned: true, WeaponType.Bow, HandSide.Left);
        ImportAndPrefab("Arrow", mats, skinned: false, null, HandSide.Right);
        AssetDatabase.SaveAssets();
    }

    static GameObject Load(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{name}.prefab");

    static Dictionary<string, Material> SetupMaterials()
    {
        BeastHunterSetup.EnsureFolder(WeaponMatDir);
        var shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        var result = new Dictionary<string, Material>();
        foreach (var (name, hex) in WeaponMaterials)
        {
            string path = $"{WeaponMatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            ColorUtility.TryParseHtmlString(hex, out var c);
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Smoothness", 0.4f);
            EditorUtility.SetDirty(mat);
            result[name] = mat;
        }
        foreach (var name in SharedFromCharacter)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{BeastHunterSetup.MatDir}/{name}.mat");
            if (mat != null) result[name] = mat;
            else Debug.LogWarning($"[WeaponSetup] Chưa có {name} của nhân vật — chạy Beast Hunter ▸ Setup Project trước.");
        }
        return result;
    }

    static GameObject ImportAndPrefab(string name, Dictionary<string, Material> mats, bool skinned,
                                      WeaponType? type, HandSide mainHand)
    {
        string fbx = $"{WeaponDir}/{name}.fbx";
        var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
        if (mi == null) { Debug.LogError($"[WeaponSetup] Không thấy {fbx}"); return null; }
        mi.globalScale = 1f;
        mi.useFileScale = true;
        mi.bakeAxisConversion = true;
        mi.importCameras = false;
        mi.importLights = false;
        mi.importBlendShapes = false;
        mi.importAnimation = false;
        mi.animationType = skinned ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
        if (skinned) mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (var kv in mats)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.SaveAndReimport();

        BeastHunterSetup.EnsureFolder(PrefabDir);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.name = name;
        var anim = inst.GetComponent<Animator>();
        if (anim != null) Object.DestroyImmediate(anim);   // vũ khí không cần Animator riêng
        if (type.HasValue)
        {
            var w = inst.GetComponent<Weapon>();
            if (w == null) w = inst.AddComponent<Weapon>();   // không dùng ?? với UnityEngine.Object
            w.type = type.Value;
            w.mainHand = mainHand;
            w.mainGrip = Find(inst.transform, "Grip_Main");
            if (type == WeaponType.Rifle)
            {
                w.supportGrip = Find(inst.transform, "Grip_Support");
                w.muzzle = Find(inst.transform, "Muzzle");
            }
            else
            {
                w.stringNock = Find(inst.transform, "Nock");
                w.supportGrip = w.stringNock;               // tay phải kéo dây
                w.muzzle = Find(inst.transform, "ArrowRest");
            }
        }
        var prefab = PrefabUtility.SaveAsPrefabAsset(inst, $"{PrefabDir}/{name}.prefab");
        Object.DestroyImmediate(inst);
        return prefab;
    }

    static Transform Find(Transform root, string name) =>
        root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

    // ------------------------------------------------------------- Kiểm tra
    static void Verify(GameObject rifle, GameObject bow, GameObject arrow)
    {
        foreach (var p in new[] { rifle, bow, arrow })
        {
            var b = new Bounds();
            bool first = true;
            foreach (var r in p.GetComponentsInChildren<Renderer>())
            {
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            }
            var names = string.Join(", ", p.GetComponentsInChildren<Transform>(true).Skip(1).Select(t => t.name));
            Debug.Log($"[WeaponSetup] {p.name}: size {b.size:F3} center {b.center:F3} | children: {names}");
        }
        var rw = rifle.GetComponent<Weapon>();
        var bw = bow.GetComponent<Weapon>();
        var tip = Find(arrow.transform, "Tip");
        Debug.Log($"[WeaponSetup] CHECK rifle muzzle z>0: {rw.muzzle.localPosition.z > 0.4f} ({rw.muzzle.localPosition:F3}), " +
                  $"support grip {rw.supportGrip.localPosition:F3}");
        Debug.Log($"[WeaponSetup] CHECK bow nock phía người bắn (z<0): {bw.transform.InverseTransformPoint(bw.stringNock.position).z < 0f} " +
                  $"({bw.transform.InverseTransformPoint(bw.stringNock.position):F3}), arrow tip z>0: {tip.localPosition.z > 0.5f}");
        CaptureLineup(rifle, bow, arrow);
    }

    static void CaptureLineup(GameObject rifle, GameObject bow, GameObject arrow)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var cam = Camera.main;
        cam.transform.position = new Vector3(0f, 1.0f, 4.6f);
        cam.transform.LookAt(new Vector3(0f, 0.8f, 0f));
        cam.fieldOfView = 38f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.62f, 0.78f, 0.9f);

        var hunterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BeastHunterSetup.PrefabPath);
        PrefabUtility.InstantiatePrefab(hunterPrefab, scene);
        // camera ở +Z nhìn về −Z → bên phải màn hình là −X
        var r = (GameObject)PrefabUtility.InstantiatePrefab(rifle, scene);
        r.transform.SetPositionAndRotation(new Vector3(-1.25f, 1.0f, 0f), Quaternion.Euler(0, -90, 0));   // nòng chĩa sang phải màn hình
        var a = (GameObject)PrefabUtility.InstantiatePrefab(arrow, scene);
        a.transform.SetPositionAndRotation(new Vector3(-0.95f, 0.55f, 0f), Quaternion.Euler(0, -90, 0));
        var bw = ((GameObject)PrefabUtility.InstantiatePrefab(bow, scene)).GetComponent<Weapon>();
        bw.transform.SetPositionAndRotation(new Vector3(1.15f, 0.75f, 0f), Quaternion.Euler(0, 90, 0));   // bắn sang trái màn hình

        bool asyncPrev = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        BeastHunterSetup.Capture(cam, null, 1200, 800);
        BeastHunterSetup.Capture(cam, "Screenshots/weapons_lineup.png", 1200, 800);

        // Thử kéo dây cung 0.3 m: dời xương Nock về −Z của cung rồi bake mesh để chụp
        var nock = bw.stringNock;
        nock.position += -bw.transform.forward * 0.3f;
        var smr = bw.GetComponentInChildren<SkinnedMeshRenderer>();
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        var temp = new GameObject("BowDrawBake");
        temp.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
        temp.AddComponent<MeshFilter>().sharedMesh = baked;
        temp.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
        smr.enabled = false;
        // đặt mũi tên lên dây đang kéo
        a.transform.SetPositionAndRotation(nock.position, bw.transform.rotation);
        BeastHunterSetup.Capture(cam, "Screenshots/weapons_bow_draw.png", 1200, 800);
        ShaderUtil.allowAsyncCompilation = asyncPrev;

        EditorSceneManager.OpenScene(BeastHunterSetup.ScenePath);   // bỏ scene tạm
    }
}

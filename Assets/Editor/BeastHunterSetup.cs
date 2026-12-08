// BeastHunterSetup.cs — thiết lập project một lần (chạy lại an toàn).
// Menu: Beast Hunter ▸ Setup Project
// Batchmode: Unity.exe -batchmode -projectPath "<project>" -executeMethod BeastHunterSetup.Run -quit
//
// Việc làm:
//  1. Tạo URP asset (cấu hình mobile) và gán làm render pipeline mặc định, color space Linear.
//  2. Tạo material URP Simple Lit cho từng màu của nhân vật, remap vào Hunter.fbx.
//  3. Import Hunter.fbx: Bake Axis Conversion, Rig = Humanoid với bảng map xương cố định.
//  4. Tạo prefab Hunter, scene Main (camera, đèn, mặt đất) và đưa vào Build Settings.
//  5. Chụp ảnh kiểm tra (T-pose + tư thế thử qua Humanoid muscles) vào thư mục Screenshots/.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class BeastHunterSetup
{
    const string CharDir = "Assets/Art/Characters/Hunter";
    const string FbxPath = CharDir + "/Hunter.fbx";
    internal const string MatDir = CharDir + "/Materials";
    const string SettingsDir = "Assets/Settings";
    internal const string PrefabPath = "Assets/Prefabs/Hunter.prefab";
    internal const string ScenePath = "Assets/Scenes/Main.unity";

    // tên, màu, smoothness, specular (Simple Lit mặc định tắt highlight) — khớp MATERIALS trong build_hunter.py.
    // Nhân vật "thợ săn đội da hổ": M_Fur = da hổ (mũ, tai, áo choàng, đuôi), M_Hide = áo da sáng, M_Ochre = băng tay, sơn chiến.
    // (Bản cũ có M_Lens cho kính râm, specular bật thì tròng thành xanh lơ chói → đã bỏ cùng kính.)
    static readonly (string name, string hex, float smoothness, bool specular)[] Materials =
    {
        ("M_Skin", "#C99674", 0.4f, false), ("M_Hair", "#241A14", 0.4f, false), ("M_Fur", "#E0862C", 0.4f, false),
        ("M_FurDark", "#5A3B26", 0.4f, false), ("M_Leather", "#3B2A1C", 0.4f, false), ("M_Bone", "#EFE6D2", 0.4f, false),
        ("M_Hide", "#D8BF94", 0.4f, false), ("M_Ochre", "#B8432F", 0.4f, false),
    };

    // Tên xương trong Blender → tên xương Humanoid của Unity
    static readonly Dictionary<string, string> BoneMap = new Dictionary<string, string>
    {
        { "Hips", "Hips" }, { "Spine", "Spine" }, { "Chest", "Chest" }, { "Neck", "Neck" }, { "Head", "Head" },
        { "Shoulder.L", "LeftShoulder" }, { "UpperArm.L", "LeftUpperArm" }, { "LowerArm.L", "LeftLowerArm" }, { "Hand.L", "LeftHand" },
        { "Shoulder.R", "RightShoulder" }, { "UpperArm.R", "RightUpperArm" }, { "LowerArm.R", "RightLowerArm" }, { "Hand.R", "RightHand" },
        { "UpperLeg.L", "LeftUpperLeg" }, { "LowerLeg.L", "LeftLowerLeg" }, { "Foot.L", "LeftFoot" },
        { "UpperLeg.R", "RightUpperLeg" }, { "LowerLeg.R", "RightLowerLeg" }, { "Foot.R", "RightFoot" },
        // Găng tay: khối găng map vào ngón trỏ → muscle "Index" của Humanoid sẽ nắm/mở cả găng
        { "Thumb.L", "Left Thumb Proximal" }, { "Fingers.L", "Left Index Proximal" },
        { "Thumb.R", "Right Thumb Proximal" }, { "Fingers.R", "Right Index Proximal" },
    };

    [MenuItem("Beast Hunter/Setup Project")]
    public static void Run()
    {
        SetupRenderPipeline();
        var mats = SetupMaterials();
        var avatar = ImportCharacter(mats);
        var prefab = CreatePrefab();
        // CreatePrefab tạo lại Hunter.prefab trống → gắn lại controller, điểm neo vũ khí, IK rig
        if (AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/Rifle.prefab") != null)
            BeastHunterPoseSetup.ApplyPoses();
        BuildScene(prefab, avatar);
        AssetDatabase.SaveAssets();
        Debug.Log("[BeastHunterSetup] DONE");
    }

    // ------------------------------------------------------------------ URP
    static void SetupRenderPipeline()
    {
        EnsureFolder(SettingsDir);
        const string rendererPath = SettingsDir + "/URP_Mobile_Renderer.asset";
        const string urpPath = SettingsDir + "/URP_Mobile.asset";

        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
        if (renderer == null)
        {
            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, rendererPath);
        }
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(urpPath);
        if (urp == null)
        {
            urp = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(urp, urpPath);
        }
        urp.supportsHDR = false;          // mobile: tắt HDR
        urp.msaaSampleCount = 2;
        urp.shadowDistance = 25f;
        urp.renderScale = 1f;
        EditorUtility.SetDirty(urp);

        GraphicsSettings.defaultRenderPipeline = urp;
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = urp;
        }
        PlayerSettings.colorSpace = ColorSpace.Linear;
        Debug.Log("[BeastHunterSetup] URP active: " + (GraphicsSettings.currentRenderPipeline != null));
    }

    // ------------------------------------------------------------ Materials
    static Dictionary<string, Material> SetupMaterials()
    {
        EnsureFolder(MatDir);
        var shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        var result = new Dictionary<string, Material>();
        foreach (var (name, hex, smoothness, specular) in Materials)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            ColorUtility.TryParseHtmlString(hex, out var c);
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Smoothness", smoothness);
            // Simple Lit: _SpecularHighlights 0 = có highlight theo _SpecColor, 1 = tắt. Đặt keyword bằng tay
            // vì ShaderGUI chỉ tự cập nhật keyword khi material được mở trong Inspector.
            mat.SetFloat("_SpecularHighlights", specular ? 0f : 1f);
            if (specular)
            {
                mat.SetColor("_SpecColor", new Color(0.6f, 0.6f, 0.6f, 1f));
                mat.EnableKeyword("_SPECULAR_COLOR");
            }
            else mat.DisableKeyword("_SPECULAR_COLOR");
            EditorUtility.SetDirty(mat);
            result[name] = mat;
        }
        return result;
    }

    /// <summary>
    /// Sau khi xuất lại Hunter.fbx có đổi màu / thêm material: tạo, cập nhật M_*.mat và remap vào FBX.
    /// Không đụng prefab, scene, avatar (khác Setup Project). Batchmode: -executeMethod BeastHunterSetup.RefreshCharacterMaterials
    /// </summary>
    [MenuItem("Beast Hunter/Refresh Character Materials")]
    public static void RefreshCharacterMaterials()
    {
        var mats = SetupMaterials();
        var mi = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
        foreach (var kv in mats)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.SaveAndReimport();
        AssetDatabase.SaveAssets();
        var smr = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath).GetComponentInChildren<SkinnedMeshRenderer>();
        Debug.Log("[BeastHunterSetup] Materials: " + string.Join(", ", smr.sharedMaterials.Select(m => m ? m.name : "NULL")));
    }

    // ------------------------------------------------------------ Character
    static Avatar ImportCharacter(Dictionary<string, Material> mats)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
        mi.globalScale = 1f;
        mi.useFileScale = true;
        mi.bakeAxisConversion = true;           // thay cho Apply Transform bên Blender
        mi.importCameras = false;
        mi.importLights = false;
        mi.importBlendShapes = false;
        mi.importAnimation = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (var kv in mats)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.animationType = ModelImporterAnimationType.Generic;   // lượt 1: lấy hierarchy
        mi.SaveAndReimport();

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        var skeleton = model.GetComponentsInChildren<Transform>(true)
            .Select(t => new SkeletonBone
            {
                name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale,
            }).ToArray();
        var existing = new HashSet<string>(skeleton.Select(s => s.name));
        var human = BoneMap.Where(kv => existing.Contains(kv.Key))
            .Select(kv => new HumanBone { boneName = kv.Key, humanName = kv.Value, limit = new HumanLimit { useDefaultValues = true } })
            .ToArray();
        var missing = BoneMap.Keys.Where(k => !existing.Contains(k)).ToArray();
        if (missing.Length > 0) Debug.LogWarning("[BeastHunterSetup] Thiếu xương: " + string.Join(", ", missing));

        mi.animationType = ModelImporterAnimationType.Human;      // lượt 2: Humanoid
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.humanDescription = new HumanDescription
        {
            human = human, skeleton = skeleton,
            upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
            armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false,
        };
        mi.SaveAndReimport();

        var avatar = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<Avatar>().FirstOrDefault();
        Debug.Log($"[BeastHunterSetup] Avatar: {(avatar ? avatar.name : "NULL")} valid={avatar && avatar.isValid} human={avatar && avatar.isHuman} mapped={human.Length}/{BoneMap.Count}");
        return avatar;
    }

    static GameObject CreatePrefab()
    {
        EnsureFolder("Assets/Prefabs");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.name = "Hunter";
        var anim = inst.GetComponent<Animator>();
        if (anim != null) anim.applyRootMotion = false;
        var prefab = PrefabUtility.SaveAsPrefabAsset(inst, PrefabPath);   // Prefab Variant của FBX
        Object.DestroyImmediate(inst);
        return prefab;
    }

    // ---------------------------------------------------------------- Scene
    static void BuildScene(GameObject prefab, Avatar avatar)
    {
        EnsureFolder("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        var cam = Camera.main;
        cam.transform.position = new Vector3(1.6f, 1.7f, 3.4f);    // nhân vật nhìn +Z → camera đặt phía +Z để thấy mặt
        cam.transform.LookAt(new Vector3(0f, 0.8f, 0f));
        cam.fieldOfView = 40f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.62f, 0.78f, 0.9f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(3f, 1f, 3f);
        string groundMatPath = SettingsDir + "/M_Ground.mat";
        var groundMat = AssetDatabase.LoadAssetAtPath<Material>(groundMatPath);
        if (groundMat == null)
        {
            groundMat = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
            groundMat.SetColor("_BaseColor", new Color(0.55f, 0.62f, 0.38f));
            AssetDatabase.CreateAsset(groundMat, groundMatPath);
        }
        ground.GetComponent<Renderer>().sharedMaterial = groundMat;

        var hunter = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        hunter.transform.position = Vector3.zero;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        // Ảnh kiểm tra
        Directory.CreateDirectory("Screenshots");
        bool asyncPrev = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;   // tránh shader tạm khi chụp batchmode
        Capture(cam, null);                          // render "làm nóng"
        Capture(cam, "Screenshots/unity_tpose.png");
        Debug.Log($"[BeastHunterSetup] Hunter forward = {hunter.transform.forward}, nhìn về +Z: {FaceIsTowardPlusZ(hunter)}");
        if (avatar != null && avatar.isHuman)
        {
            var animator = hunter.GetComponent<Animator>();
            var leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var handBefore = leftHand.position;
            var handler = new HumanPoseHandler(avatar, hunter.transform);
            var pose = new HumanPose();
            handler.GetHumanPose(ref pose);
            SetMuscle(ref pose, "Left Arm Down-Up", -0.55f);
            SetMuscle(ref pose, "Right Arm Down-Up", -0.55f);
            SetMuscle(ref pose, "Left Forearm Stretch", -0.3f);
            SetMuscle(ref pose, "Right Forearm Stretch", -0.3f);
            SetMuscle(ref pose, "Left Index 1 Stretched", -1f);
            SetMuscle(ref pose, "Right Index 1 Stretched", -1f);
            SetMuscle(ref pose, "Left Upper Leg Front-Back", 0.6f);
            SetMuscle(ref pose, "Left Lower Leg Stretch", -0.6f);
            handler.SetHumanPose(ref pose);
            Debug.Log($"[BeastHunterSetup] LeftHand {handBefore} -> {leftHand.position}");

            // Edit mode không tự skin lại mesh → bake mesh đã skin ra một object tạm để chụp
            var smr = hunter.GetComponentInChildren<SkinnedMeshRenderer>();
            var baked = new Mesh();
            smr.BakeMesh(baked, true);
            var temp = new GameObject("PoseBake");
            temp.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            temp.AddComponent<MeshFilter>().sharedMesh = baked;
            temp.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
            smr.enabled = false;
            Capture(cam, "Screenshots/unity_pose_test.png");
            Object.DestroyImmediate(temp);
            smr.enabled = true;
            handler.Dispose();
        }
        ShaderUtil.allowAsyncCompilation = asyncPrev;
        // Mở lại scene đã lưu (bỏ tư thế thử)
        EditorSceneManager.OpenScene(ScenePath);
    }

    static void SetMuscle(ref HumanPose pose, string muscle, float value)
    {
        int i = System.Array.IndexOf(HumanTrait.MuscleName, muscle);
        if (i < 0) { Debug.LogWarning("[BeastHunterSetup] Không có muscle: " + muscle); return; }
        pose.muscles[i] = value;
    }

    internal static void Capture(Camera cam, string path, int w = 720, int h = 900)
    {
        var rt = new RenderTexture(w, h, 24);
        var prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        if (path != null) File.WriteAllBytes(path, tex.EncodeToPNG());
        cam.targetTexture = prev;
        RenderTexture.active = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        if (path != null) Debug.Log("[BeastHunterSetup] Saved " + path);
    }

    // Răng thú (M_Bone) đeo ở phía trước ngực: nếu nhân vật nhìn +Z thì tâm của chúng có z > 0
    static bool FaceIsTowardPlusZ(GameObject hunter)
    {
        var smr = hunter.GetComponentInChildren<SkinnedMeshRenderer>();
        var mesh = new Mesh();
        smr.BakeMesh(mesh, true);
        var verts = mesh.vertices;
        int hair = System.Array.FindIndex(smr.sharedMaterials, m => m != null && m.name == "M_Bone");
        if (hair < 0) return false;
        var idx = mesh.GetTriangles(hair).Distinct()
            .ToArray();
        float z = idx.Length > 0 ? idx.Average(i => smr.transform.TransformPoint(verts[i]).z) : 0f;
        Object.DestroyImmediate(mesh);
        return z > 0f;
    }

    internal static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        var parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}

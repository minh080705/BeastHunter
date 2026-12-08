// BeastHunterAnimalSetup.cs — prefab thú săn từ package ithappy Animals_FREE (Deer, Horse, Tiger).
// Menu: Beast Hunter ▸ Setup Animals  → Assets/Prefabs/Animals/<Tên>.prefab, Assets/Animation/Animals/<Tên>.controller
// (Setup Hunt Scene tự gọi nếu chưa có prefab.) Batchmode: -executeMethod BeastHunterAnimalSetup.Run -quit
//
// Prefab = gốc (Rigidbody kinematic, BeastTarget, AnimalAI) → "Model" (model FBX gốc: Animator + xương + collider).
// Collider: mỗi xương có ≥ 12 đỉnh skin một capsule ôm đúng phần thịt của nó (tính từ bind pose), nên bắn trượt
// giữa hai chân là trượt thật. Xương đầu (scull / jaw…) = vùng chí mạng: trúng là chết ngay.
// Animator: Idle ↔ Move (blend tree 1D theo Speed: walk ở walkSpeed, run ở runSpeed; timeScale = tốc độ / tốc độ tự nhiên
// của clip nên bước chân khớp mặt đất) + Special (clip phụ: ngựa gặm cỏ, hổ vươn vai) khi đứng nghỉ.

using System.Collections.Generic;
using System.Linq;
using BeastHunter.Animals;
using BeastHunter.Game;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class BeastHunterAnimalSetup
{
    public const string PrefabDir = "Assets/Prefabs/Animals";
    const string CtrlDir = "Assets/Animation/Animals";
    const string PackRoot = "Assets/ThirdParty/ithappy/Animals_FREE";
    public const string AnimalLayerName = "Animal";

    public class Def
    {
        public string name;
        public float walk, walkNatural, run, runNatural;   // m/s: tốc độ trong game / tốc độ tự nhiên của clip (đo bàn chân chạm đất)
        public int hits;
        public string[] vital;                              // tên xương vùng chí mạng (cả xương con)
        public string special;                              // hậu tố clip phụ (eat, idle_rare) hoặc null
        public float skittish, weight;
        public Vector2 graze;

        // ---- Thú từ pack khác (lợn lòi RedCambala, gấu Blink): null / 0 = kiểu ithappy ({PackRoot}/Meshes/<Tên>_001.fbx)
        public string fbx;                                  // model FBX
        public Dictionary<string, string> clips;            // key → "đường dẫn" (.anim) hoặc "đường dẫn.fbx|tên clip"
        public string texture;                              // ảnh màu → material URP M_<Tên>
        public float modelScale = 1f;                       // co model gốc (gấu 2 m → 1.5 m)
        public int vitalDamage;                             // trúng đầu trừ chừng này (0 = chết ngay)
        public string attack, hurt, death;                  // key clip tấn công / trúng đạn khựng lại / chết (null = không có)
        public AnimalAI.PreyKind preys;                     // thú săn mồi: lợn lòi → thú non, gấu → thú trưởng thành
    }

    const string BoarRoot = "Assets/ThirdParty/RedCambala/Animals/WildBoar";
    const string BearRoot = "Assets/ThirdParty/Blink/Art/Animals/Stylized/Bear";

    // walk / run: tốc độ trong game (m/s). walkNatural / runNatural: tốc độ "đi" của clip ở timeScale 1, đã hiệu chỉnh trong game
    // bằng HuntRecorder (cột animv của animals.csv: bàn chân chạm đất lùi so với thân; Tools/make_hunt_report.py in tỉ lệ
    // thân / chân ≈ 1.0 là không trượt). Đặt 0 thì tự đo từ clip (MeasureGroundSpeed — clip gốc lệch nhẹ giữa các chân nên số
    // đo kém chắc hơn). timeScale = tốc độ game / tốc độ tự nhiên, nên giữ ~0.85–1.25 (nhanh hơn chân đảo vội, chậm hơn lờ đờ).
    // Tiger run: clip phi nước đại lệch giữa chân trước (lùi 3.9–4.7 m/s) và chân sau (6.6–7.4 m/s), không số nào khớp cả 4
    // chân → dùng trung vị có trọng số đo từ clip (4.84, tổng trượt nhỏ nhất); trượt nhẹ khi hổ chạy là giới hạn của asset.
    // Cột animv lúc chạy game của hổ nhảy giữa ~3.6 và ~5.5 tuỳ chân nào rơi vào frame lấy mẫu → đừng dùng nó để chỉnh hổ chạy.
    public static readonly Def[] Defs =
    {
        new Def { name = "Deer",  walk = 0.95f, walkNatural = 1.1f, run = 5.3f, runNatural = 6.2f, hits = 2,
                  vital = new[] { "scull" }, special = null, skittish = 1.3f, weight = 0.5f, graze = new Vector2(3f, 7f) },
        new Def { name = "Horse", walk = 0.9f, walkNatural = 0.99f, run = 3.5f, runNatural = 3.47f, hits = 2,
                  vital = new[] { "scull" }, special = "eat", skittish = 1f, weight = 0.3f, graze = new Vector2(4f, 8f) },
        new Def { name = "Tiger", walk = 1.1f, walkNatural = 1.18f, run = 4.0f, runNatural = 4.8f, hits = 3,
                  vital = new[] { "spine.012", "jaw" }, special = "idle_rare", skittish = 0.6f, weight = 0.2f,
                  graze = new Vector2(2.5f, 5f) },
        // Thú săn mồi (weight 0: không thả như thú thường — AnimalSpawner thả riêng theo LevelDef.boars / bears).
        // Lợn lòi: chạy 3.15 m/s (bản đầu 4.5, giảm 30% theo yêu cầu) — vẫn nhanh hơn thú non (hươu ×0.55 ≈ 2.9 m/s) — người chơi phải bắn nó trước khi nó tới chỗ thú non.
        new Def { name = "Boar", walk = 1.0f, walkNatural = 0f, run = 3.15f, runNatural = 0f, hits = 2,
                  vital = new[] { "Head" }, special = null, skittish = 0f, weight = 0f, graze = new Vector2(1.5f, 3f),
                  fbx = $"{BoarRoot}/Meshes/Boar.fbx", texture = $"{BoarRoot}/Textures/TextureBoar.png", modelScale = 1.2f,   // bản trước 0.8 (×1.5 theo yêu cầu)
                  clips = new Dictionary<string, string>
                  {
                      { "idle", $"{BoarRoot}/Animations/Idle.anim" }, { "walk", $"{BoarRoot}/Animations/Walk.anim" },
                      { "run", $"{BoarRoot}/Animations/Run.anim" }, { "attack", $"{BoarRoot}/Animations/Attack1.anim" },
                      { "hurt", $"{BoarRoot}/Animations/Hit1.anim" }, { "death", $"{BoarRoot}/Animations/Death1.anim" },
                  },
                  attack = "attack", hurt = "hurt", death = "death", preys = AnimalAI.PreyKind.Babies },
        // Gấu: chạy 4.2 m/s (bản đầu 6, giảm 30%) — đuổi kịp ngựa (3.5) / hổ (4.0), không kịp hươu lành (5.3); 4 máu, trúng đầu −2 (2 phát đầu mới hạ).
        new Def { name = "Bear", walk = 1.0f, walkNatural = 0f, run = 4.2f, runNatural = 0f, hits = 4, vitalDamage = 2,
                  vital = new[] { "Head_M" }, special = "eat", skittish = 0f, weight = 0f, graze = new Vector2(1.5f, 3f),
                  fbx = $"{BearRoot}/Bear_Meshes/Bear.fbx", texture = $"{BearRoot}/Bear_Textures/Stylized_Bear_Albedo4.png",
                  modelScale = 0.75f,
                  clips = new Dictionary<string, string>
                  {
                      { "idle", $"{BearRoot}/Bear_Animations/Bear_Idle.fbx|Bear_Idle" },
                      { "walk", $"{BearRoot}/Bear_Animations/Bear_WalkForward.fbx|Bear_WalkForward" },
                      { "run", $"{BearRoot}/Bear_Animations/Bear_RunForward.fbx|Bear_RunForward" },
                      { "attack", $"{BearRoot}/Bear_Animations/Bear_Attack1.fbx|Bear_Attack1" },
                      { "hurt", $"{BearRoot}/Bear_Animations/Bear_GetHitFromFront.fbx|Bear_GetHitFromFront" },
                      { "death", $"{BearRoot}/Bear_Animations/Bear_Death.fbx|Bear_Death" },
                      { "eat", $"{BearRoot}/Bear_Animations/Bear_Eat.fbx|Bear_Eat" },
                  },
                  attack = "attack", hurt = "hurt", death = "death", preys = AnimalAI.PreyKind.Adults },
    };

    static string FbxOf(Def d) => d.fbx ?? $"{PackRoot}/Meshes/{d.name}_001.fbx";

    [MenuItem("Beast Hunter/Setup Animals")]
    public static void Run()
    {
        int layer = EnsureLayer(AnimalLayerName);
        BeastHunterSetup.EnsureFolder(PrefabDir);
        BeastHunterSetup.EnsureFolder(CtrlDir);
        foreach (var d in Defs)
        {
            var clips = LoadClips(d);
            var fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(FbxOf(d));
            if (fbxAsset == null) { Debug.LogWarning($"[AnimalSetup] {d.name}: không thấy {FbxOf(d)} — bỏ qua"); continue; }
            // Hộp bao, bề ngang, hướng mặt (đầu ở +Z hay −Z của model gốc) — đo trên pose idle
            var m = MeasureIdle(fbxAsset, clips["idle"], d.vital[0]);
            if (d.fbx == null) m.face = 1f;   // thú ithappy: đã đúng hướng (+Z), giữ cấu trúc prefab cũ
            // tốc độ tự nhiên của clip → timeScale để chân khớp mặt đất ở tốc độ trong game (số đo từ clip chỉ để tham khảo
            // khi đã có số hiệu chỉnh trong Defs)
            float walkMeasured = MeasureGroundSpeed(fbxAsset, clips["walk"], clips["idle"], d.walkNatural, $"{d.name} walk", m.face, d.modelScale);
            float runMeasured = MeasureGroundSpeed(fbxAsset, clips["run"], clips["idle"], d.runNatural, $"{d.name} run", m.face, d.modelScale);
            float walkNat = d.walkNatural > 0f ? d.walkNatural : walkMeasured;
            float runNat = d.runNatural > 0f ? d.runNatural : runMeasured;
            var ctrl = BuildController(d, clips, d.walk / walkNat, d.run / runNat);
            BuildPrefab(d, ctrl, clips, layer, d.walk / walkNat, d.run / runNat, m);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[AnimalSetup] DONE");
    }

    public static bool PrefabsExist() =>
        Defs.All(d => AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{d.name}.prefab") != null);

    /// <summary>Prefab thú khớp bảng Defs (tốc độ walk / run) — lệch thì Setup Hunt tự chạy lại Setup Animals.</summary>
    public static bool PrefabsUpToDate() =>
        Defs.All(d =>
        {
            if (d.fbx != null && AssetDatabase.LoadAssetAtPath<GameObject>(d.fbx) == null) return true;   // pack chưa import: bỏ qua
            var ai = LoadPrefab(d.name);
            if (ai == null || !Mathf.Approximately(ai.walkSpeed, d.walk) || !Mathf.Approximately(ai.runSpeed, d.run) || ai.preys != d.preys)
                return false;
            var visual = ai.transform.Find("Model/Visual");   // model bọc trong Model → Visual (co theo modelScale)
            return visual == null || Mathf.Approximately(visual.localScale.x, d.modelScale);
        });

    public static AnimalAI LoadPrefab(string name) =>
        AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{name}.prefab")?.GetComponent<AnimalAI>();

    // ------------------------------------------------------------ Layer
    public static int EnsureLayer(string name)
    {
        int idx = LayerMask.NameToLayer(name);
        if (idx >= 0) return idx;
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; i++)
        {
            var sp = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(sp.stringValue)) continue;
            sp.stringValue = name;
            tm.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[AnimalSetup] thêm layer {name} = {i}");
            return i;
        }
        throw new System.Exception("Không còn layer trống cho " + name);
    }

    // ------------------------------------------------------------ Animator
    static Dictionary<string, AnimationClip> LoadClips(Def d)
    {
        if (d.clips == null) return LoadClips(d.name);
        var dict = new Dictionary<string, AnimationClip>();
        foreach (var kv in d.clips)
        {
            var parts = kv.Value.Split('|');
            var clip = parts.Length > 1
                ? AssetDatabase.LoadAllAssetsAtPath(parts[0]).OfType<AnimationClip>().FirstOrDefault(c => c.name == parts[1])
                : AssetDatabase.LoadAssetAtPath<AnimationClip>(parts[0]);
            if (clip == null) throw new System.Exception($"{d.name}: không thấy clip {kv.Value}");
            // clip đi / chạy / đứng / ăn phải lặp: clip gốc không bật Loop Time → chép ra bản lặp (không sửa asset của pack)
            bool loop = kv.Key == "idle" || kv.Key == "walk" || kv.Key == "run" || kv.Key == d.special;
            dict[kv.Key] = loop ? LoopCopy(clip, d.name, kv.Key) : clip;
        }
        foreach (var need in new[] { "idle", "walk", "run" })
            if (!dict.ContainsKey(need)) throw new System.Exception($"{d.name}: thiếu clip {need}");
        return dict;
    }

    static AnimationClip LoopCopy(AnimationClip src, string animal, string key)
    {
        var s = AnimationUtility.GetAnimationClipSettings(src);
        if (s.loopTime) return src;
        string dir = $"{CtrlDir}/{animal}";
        BeastHunterSetup.EnsureFolder(dir);
        string path = $"{dir}/{animal}_{key}.anim";
        AssetDatabase.DeleteAsset(path);
        var copy = Object.Instantiate(src);
        copy.name = $"{animal}_{key}";
        copy.legacy = false;
        s.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(copy, s);
        AssetDatabase.CreateAsset(copy, path);
        return copy;
    }

    static Dictionary<string, AnimationClip> LoadClips(string animal)
    {
        string fbx = $"{PackRoot}/Meshes/{animal}_001.fbx";
        var dict = new Dictionary<string, AnimationClip>();
        foreach (var c in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>())
        {
            if (c.name.StartsWith("__preview__")) continue;
            int k = c.name.IndexOf("_00", System.StringComparison.Ordinal);
            string key = k >= 0 && c.name.Length > k + 5 ? c.name.Substring(k + 5) : c.name;   // Deer_001_walk → walk
            dict[key] = c;
        }
        foreach (var need in new[] { "idle", "walk", "run" })
            if (!dict.ContainsKey(need)) throw new System.Exception($"{animal}: thiếu clip {need} trong {fbx}");
        return dict;
    }

    static AnimatorController BuildController(Def d, Dictionary<string, AnimationClip> clips, float walkScale, float runScale)
    {
        string path = $"{CtrlDir}/{d.name}.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        bool special = d.special != null && clips.ContainsKey(d.special);
        if (special) ctrl.AddParameter("Special", AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;
        var idle = sm.AddState("Idle", new Vector3(300f, 80f, 0f));
        idle.motion = clips["idle"];
        var move = ctrl.CreateBlendTreeInController("Move", out var tree, 0);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        tree.AddChild(clips["walk"], d.walk);
        tree.AddChild(clips["run"], d.run);
        var ch = tree.children;
        ch[0].timeScale = walkScale;
        ch[1].timeScale = runScale;
        tree.children = ch;
        sm.defaultState = idle;

        var toMove = idle.AddTransition(move);
        toMove.hasExitTime = false;
        toMove.duration = 0.2f;
        toMove.AddCondition(AnimatorConditionMode.Greater, 0.05f, "Speed");
        var toIdle = move.AddTransition(idle);
        toIdle.hasExitTime = false;
        toIdle.duration = 0.3f;
        toIdle.AddCondition(AnimatorConditionMode.Less, 0.05f, "Speed");

        if (special)
        {
            var sp = sm.AddState("Special", new Vector3(300f, 200f, 0f));
            sp.motion = clips[d.special];
            var t1 = idle.AddTransition(sp);
            t1.hasExitTime = false;
            t1.duration = 0.25f;
            t1.AddCondition(AnimatorConditionMode.If, 0f, "Special");
            var t2 = sp.AddTransition(idle);
            t2.hasExitTime = true;
            t2.exitTime = 0.92f;
            t2.duration = 0.25f;
            var t3 = sp.AddTransition(move);   // đang gặm cỏ mà bị bắn: chạy ngay
            t3.hasExitTime = false;
            t3.duration = 0.15f;
            t3.AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");
        }

        // Thú săn mồi / có clip riêng: Attack (vồ / húc), Hurt (trúng đạn khựng lại), Die (clip chết thật) — từ Any State
        void OneShot(string key, string trigger, Vector3 at, bool back)
        {
            if (key == null || !clips.ContainsKey(key)) return;
            ctrl.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
            var st = sm.AddState(trigger, at);
            st.motion = clips[key];
            var tin = sm.AddAnyStateTransition(st);
            tin.hasExitTime = false;
            tin.duration = 0.1f;
            tin.canTransitionToSelf = false;
            tin.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            if (!back) return;
            var tout = st.AddTransition(idle);
            tout.hasExitTime = true;
            tout.exitTime = 0.9f;
            tout.duration = 0.15f;
        }
        OneShot(d.attack, "Attack", new Vector3(560f, 0f, 0f), true);
        OneShot(d.hurt, "Hurt", new Vector3(560f, 100f, 0f), true);
        OneShot(d.death, "Die", new Vector3(560f, 200f, 0f), false);
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    // ------------------------------------------------------------ Prefab
    static void BuildPrefab(Def d, AnimatorController ctrl, Dictionary<string, AnimationClip> clips, int layer,
                            float walkScale, float runScale, IdleMeasure m)
    {
        string fbx = FbxOf(d);
        var fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        var src = d.fbx == null ? AssetDatabase.LoadAssetAtPath<GameObject>($"{PackRoot}/Prefabs/{d.name}_001.prefab") : null;

        var root = new GameObject(d.name);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
        // Model gốc quay đầu về −Z hoặc phải co lại: bọc trong "Model" rỗng (AnimalAI nghiêng / diễn cảnh chết trên "Model",
        // ghi đè localRotation), model FBX ("Visual") quay 180° / co bên trong. Thú ithappy: model FBX chính là "Model".
        var visualRot = m.face < 0f ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
        bool wrap = m.face < 0f || !Mathf.Approximately(d.modelScale, 1f);
        GameObject model;
        if (wrap)
        {
            model = new GameObject("Model");
            model.transform.SetParent(root.transform, false);
            inst.name = "Visual";
            inst.transform.SetParent(model.transform, false);
            inst.transform.localRotation = visualRot;
            inst.transform.localScale = Vector3.one * d.modelScale;
            // gốc model của pack nằm ở mông (lợn lòi) → dời để tâm thân nằm trên gốc prefab: thú xoay quanh giữa thân
            var c = visualRot * (m.center * d.modelScale);
            inst.transform.localPosition = new Vector3(-c.x, 0f, -c.z);
        }
        else
        {
            model = inst;
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
        }
        var anim = inst.GetComponent<Animator>();
        if (anim == null) anim = inst.AddComponent<Animator>();
        anim.runtimeAnimatorController = ctrl;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (anim.avatar == null) anim.avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();

        var smr = inst.GetComponentInChildren<SkinnedMeshRenderer>();
        var srcSmr = src != null ? src.GetComponentInChildren<SkinnedMeshRenderer>() : null;
        if (srcSmr != null) smr.sharedMaterials = srcSmr.sharedMaterials;   // material URP Lit của package
        if (d.texture != null) smr.sharedMaterials = Enumerable.Repeat(EnsureMaterial(d), smr.sharedMaterials.Length).ToArray();

        // Hộp bao + bề ngang thân (đo trên pose idle ở toạ độ model gốc) → toạ độ gốc prefab (quay / co theo Visual)
        var boxCenter = visualRot * (m.center * d.modelScale);
        if (wrap) boxCenter = new Vector3(0f, boxCenter.y, 0f);   // đã dời Visual cho tâm thân trùng gốc
        var boxSize = m.size * d.modelScale;
        float bodyWidth = m.width * d.modelScale;

        var (all, vital) = BuildHitboxes(smr, d.vital);
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;

        var rb = root.AddComponent<Rigidbody>();   // collider con di chuyển theo xương: kinematic cho rẻ
        rb.isKinematic = true;
        rb.useGravity = false;

        var bt = root.AddComponent<BeastTarget>();
        bt.renderers = new Renderer[] { smr };
        bt.hitsToKill = d.hits;
        bt.vitalDamage = d.vitalDamage;
        bt.vitalColliders = vital.ToArray();
        bt.builtinFall = false;

        var ai = root.AddComponent<AnimalAI>();
        ai.species = d.name;
        ai.animator = anim;
        ai.model = model.transform;
        ai.target = bt;
        ai.boxCenter = boxCenter;
        ai.boxSize = boxSize;
        ai.bodyWidth = bodyWidth;
        ai.walkSpeed = d.walk;
        ai.runSpeed = d.run;
        ai.skittish = d.skittish;
        ai.grazeTime = d.graze;
        ai.hasSpecial = d.special != null && clips.ContainsKey(d.special);
        ai.preys = d.preys;
        ai.hasAttack = d.attack != null && clips.ContainsKey(d.attack);
        ai.hasHurt = d.hurt != null && clips.ContainsKey(d.hurt);
        ai.hasDeathClip = d.death != null && clips.ContainsKey(d.death);
        if (ai.hasAttack) ai.attackTime = clips[d.attack].length;
        if (d.preys != AnimalAI.PreyKind.None) ai.neverLeave = true;   // thú săn mồi ở lại bãi tới khi bị hạ

        string path = $"{PrefabDir}/{d.name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        Debug.Log($"[AnimalSetup] {path}: box {boxSize} @ {boxCenter}, thân rộng {bodyWidth:F2} m, hướng mặt {(m.face > 0 ? "+Z" : "−Z → quay 180°")}, " +
                  $"co ×{d.modelScale}, {all.Count} capsule ({vital.Count} chí mạng), walk {d.walk} m/s ×{walkScale:F2}, " +
                  $"run {d.run} m/s ×{runScale:F2}{(d.preys != AnimalAI.PreyKind.None ? $", săn {d.preys}" : "")}");
    }

    const string AnimalMatDir = "Assets/Art/Animals/Materials";

    /// <summary>Material URP Lit M_&lt;Tên&gt; dùng ảnh màu của pack (material gốc của pack là Standard — hồng trong URP).</summary>
    static Material EnsureMaterial(Def d)
    {
        BeastHunterSetup.EnsureFolder(AnimalMatDir);
        string path = $"{AnimalMatDir}/M_{d.name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = Shader.Find("Universal Render Pipeline/Lit");
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(d.texture);
        mat.SetTexture("_BaseMap", tex);
        mat.SetTexture("_MainTex", tex);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.12f);
        mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>
    /// Tốc độ "đi" của clip tại chỗ (m/s, timeScale 1): bàn chân đang chạm đất lùi về sau so với thân với đúng tốc độ này.
    /// Bàn chân = transform lá thấp ở tư thế idle, có xuống tới mặt đất của clip (h &lt; 10 cm); chạm đất = cách độ cao thấp nhất
    /// của chính nó ≤ 3.5 cm.
    /// Mỗi đoạn chạm đất liền mạch: hồi quy tuyến tính z theo thời gian → vận tốc lùi; mỗi chân lấy trung bình theo độ dài đoạn,
    /// rồi lấy trung vị các chân (bỏ chân chạm đất &lt; 6% chu kỳ hoặc không lùi). Đo hỏng thì dùng giá trị dự phòng.
    /// </summary>
    static float MeasureGroundSpeed(GameObject fbxAsset, AnimationClip clip, AnimationClip idle, float fallback, string label,
                                    float face = 1f, float scale = 1f)
    {
        var tmp = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
        try
        {
            var root = tmp.transform;
            var smr = tmp.GetComponentInChildren<SkinnedMeshRenderer>();
            idle.SampleAnimation(tmp, 0f);   // chọn bàn chân ở tư thế đứng (đủ 4 chân chạm đất)
            var leaves = tmp.GetComponentsInChildren<Transform>()
                .Where(t => t.childCount == 0 && t != root && t != smr.transform && t.GetComponent<Renderer>() == null).ToArray();
            if (leaves.Length == 0) throw new System.Exception("không có xương lá");
            float minY = leaves.Min(b => root.InverseTransformPoint(b.position).y);
            var feet = leaves.Where(b => root.InverseTransformPoint(b.position).y < minY + 0.12f).ToArray();
            const int N = 240;
            const float tol = 0.035f;
            float dt = clip.length / N;
            var pos = new Vector3[feet.Length, N + 1];
            for (int i = 0; i <= N; i++)
            {
                clip.SampleAnimation(tmp, i * dt);
                for (int f = 0; f < feet.Length; f++)
                {
                    var lp = root.InverseTransformPoint(feet[f].position);
                    lp.z *= face;   // model quay đầu về −Z: đổi chiều để "lùi về sau" vẫn là z giảm
                    pos[f, i] = lp;
                }
            }
            // Các đoạn chạm đất của mọi chân gộp chung, trọng số = thời gian chạm đất: chân nào chạm đất lâu (đỡ thân nhiều)
            // quyết định nhiều hơn — clip gốc thường lệch nhẹ giữa chân trước / sau, không tốc độ nào khớp cả 4 chân.
            var segs = new List<(float v, int n)>();
            var perFoot = new List<string>();
            var lows = new float[feet.Length];
            for (int f = 0; f < feet.Length; f++)
            {
                lows[f] = float.MaxValue;
                for (int i = 0; i <= N; i++) lows[f] = Mathf.Min(lows[f], pos[f, i].y);
            }
            float ground = lows.Min();   // mặt đất của clip = điểm thấp nhất của chân thấp nhất
            for (int f = 0; f < feet.Length; f++)
            {
                float lo = lows[f];
                var footSegs = new List<(float v, int n)>();
                for (int i = 0; i <= N;)
                {
                    if (pos[f, i].y >= lo + tol) { i++; continue; }
                    int j = i;
                    while (j + 1 <= N && pos[f, j + 1].y < lo + tol) j++;
                    int n = j - i + 1;
                    if (n >= 4)   // hồi quy z(t) trên đoạn [i, j]
                    {
                        float mt = 0f, mz = 0f;
                        for (int k = i; k <= j; k++) { mt += k * dt; mz += pos[f, k].z; }
                        mt /= n; mz /= n;
                        float num = 0f, den = 0f;
                        for (int k = i; k <= j; k++) { num += (k * dt - mt) * (pos[f, k].z - mz); den += (k * dt - mt) * (k * dt - mt); }
                        footSegs.Add((-num / den, n));
                    }
                    i = j + 1;
                }
                int total = footSegs.Sum(x => x.n);
                float mean = total > 0 ? footSegs.Sum(x => x.v * x.n) / total : 0f;
                float h = lo - ground;   // chỗ thấp nhất của chân này cách mặt đất clip bao nhiêu
                // không xuống tới đất (> 10 cm: đuôi, chân co lúc bay) / chạm đất quá ngắn / không lùi về sau: không tính
                bool ok = h < 0.1f && total >= N * 0.06f && mean > 0.1f;
                perFoot.Add($"{feet[f].name}{(ok ? "" : "(bỏ)")} h{h:F2} {mean:F2}×{total * 100 / N}%");
                if (ok) segs.AddRange(footSegs);
            }
            if (segs.Count == 0)
            {
                if (fallback <= 0f) fallback = 1f;
                Debug.LogWarning($"[AnimalSetup] {label}: không đo được tốc độ clip, dùng {fallback} m/s");
                return fallback;
            }
            segs.Sort((x, y) => x.v.CompareTo(y.v));
            int half = segs.Sum(x => x.n) / 2, acc = 0;
            float speed = segs[segs.Count - 1].v;
            foreach (var (v, n) in segs)
                if ((acc += n) >= half) { speed = v; break; }   // trung vị có trọng số
            speed *= scale;   // model co lại thì bước chân ngắn lại cùng tỉ lệ
            Debug.Log($"[AnimalSetup] {label}: clip {clip.length:F2} s, {feet.Length} xương lá thấp, " +
                      $"tốc độ tự nhiên {speed:F2} m/s (từng chân: tốc độ × % thời gian chạm đất: {string.Join(", ", perFoot)}; " +
                      $"hiệu chỉnh trong game {fallback})");
            return speed;
        }
        finally { Object.DestroyImmediate(tmp); }
    }

    public struct IdleMeasure
    {
        public Vector3 center, size;
        public float width;
        public float face;   // +1: đầu (xương chí mạng) ở phía +Z của model gốc, −1: phía −Z
    }

    static IdleMeasure MeasureIdle(GameObject fbxAsset, AnimationClip idle, string headBone)
    {
        var tmp = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
        idle.SampleAnimation(tmp, 0f);
        var smr = tmp.GetComponentInChildren<SkinnedMeshRenderer>();
        var mesh = new Mesh();
        smr.BakeMesh(mesh, true);
        var pts = mesh.vertices.Select(v => tmp.transform.InverseTransformPoint(smr.transform.TransformPoint(Vector3.zero) +
                                                                                 smr.transform.rotation * v)).ToArray();
        var head = tmp.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == headBone);
        var headLocal = head != null ? tmp.transform.InverseTransformPoint(head.position) : Vector3.forward;
        Object.DestroyImmediate(mesh);
        Object.DestroyImmediate(tmp);
        var b = new Bounds(pts[0], Vector3.zero);
        foreach (var p in pts) b.Encapsulate(p);
        // bề ngang thân: đỉnh ở đoạn giữa thân (40% giữa theo chiều dài, 35–75% chiều cao)
        var mid = pts.Where(p => Mathf.Abs(p.z - b.center.z) < b.size.z * 0.2f &&
                                 p.y > b.min.y + b.size.y * 0.35f && p.y < b.min.y + b.size.y * 0.75f).ToArray();
        float width = mid.Length > 10 ? mid.Max(p => p.x) - mid.Min(p => p.x) : b.size.x * 0.5f;
        return new IdleMeasure { center = b.center, size = b.size, width = width, face = headLocal.z >= b.center.z ? 1f : -1f };
    }

    /// <summary>Mỗi xương một capsule ôm các đỉnh mà nó chi phối mạnh nhất (bind pose, toạ độ xương).</summary>
    static (List<Collider> all, List<Collider> vital) BuildHitboxes(SkinnedMeshRenderer smr, string[] vitalNames)
    {
        var mesh = smr.sharedMesh;
        var bones = smr.bones;
        var bind = mesh.bindposes;
        var verts = mesh.vertices;
        var weights = mesh.boneWeights;
        if (verts.Length == 0 || weights.Length != verts.Length)
            throw new System.Exception($"{mesh.name}: không đọc được đỉnh / trọng số skin");

        var groups = new List<Vector3>[bones.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            var w = weights[i];
            int b = w.boneIndex0;
            float best = w.weight0;
            if (w.weight1 > best) { best = w.weight1; b = w.boneIndex1; }
            if (w.weight2 > best) { best = w.weight2; b = w.boneIndex2; }
            if (w.weight3 > best) { b = w.boneIndex3; }
            (groups[b] ??= new List<Vector3>()).Add(bind[b].MultiplyPoint3x4(verts[i]));
        }

        var vitalSet = new HashSet<Transform>();
        foreach (var bone in bones)
            if (bone != null && vitalNames.Any(n => bone.name == n))
                foreach (var t in bone.GetComponentsInChildren<Transform>()) vitalSet.Add(t);

        var all = new List<Collider>();
        var vital = new List<Collider>();
        for (int b = 0; b < bones.Length; b++)
        {
            var pts = groups[b];
            if (bones[b] == null || pts == null || pts.Count < 12) continue;
            // trục capsule = trục toạ độ xương có độ trải lớn nhất
            var mean = new Vector3(pts.Average(p => p.x), pts.Average(p => p.y), pts.Average(p => p.z));
            var var3 = new Vector3(pts.Average(p => (p.x - mean.x) * (p.x - mean.x)),
                                   pts.Average(p => (p.y - mean.y) * (p.y - mean.y)),
                                   pts.Average(p => (p.z - mean.z) * (p.z - mean.z)));
            int axis = var3.x >= var3.y && var3.x >= var3.z ? 0 : var3.y >= var3.z ? 1 : 2;
            int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
            var along = pts.Select(p => p[axis]).OrderBy(v => v).ToList();
            float lo = Pct(along, 0.06f), hi = Pct(along, 0.94f);
            var radial = pts.Select(p => new Vector2(p[a1] - mean[a1], p[a2] - mean[a2]).magnitude).OrderBy(v => v).ToList();
            float r = Mathf.Max(0.02f, Pct(radial, 0.8f));
            var cap = bones[b].gameObject.AddComponent<CapsuleCollider>();
            cap.direction = axis;
            cap.radius = r;
            cap.height = Mathf.Max(2f * r, hi - lo + r);
            var c = mean;
            c[axis] = (lo + hi) * 0.5f;
            cap.center = c;
            all.Add(cap);
            if (vitalSet.Contains(bones[b])) vital.Add(cap);
        }
        return (all, vital);
    }

    static float Pct(List<float> sorted, float q) => sorted[Mathf.Clamp(Mathf.RoundToInt(q * (sorted.Count - 1)), 0, sorted.Count - 1)];
}

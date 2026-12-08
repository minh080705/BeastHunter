// BeastHunterPoseSetup.cs — tư thế tay cầm vũ khí (Idle / Rifle_Aim / Bow_Aim) + IK rig. Chạy lại an toàn.
// Menu: Beast Hunter ▸ Setup Poses
// Batchmode: -executeMethod BeastHunterPoseSetup.Run -quit
//            -executeMethod BeastHunterPoseSetup.CaptureTestScene -bhCapture   (vào play mode, chụp ảnh, tự thoát)
//
// Ý tưởng: tư thế được THIẾT KẾ bằng hình học (vị trí tâm găng, hướng ngón, hướng lòng bàn tay, hướng khuỷu)
// trong không gian nhân vật (nhìn +Z). Script giải IK 2 xương trên một instance, chuyển sang Humanoid muscles
// và ghi thành AnimationClip. Đồng thời tính:
//   - điểm neo vũ khí (WeaponPivot_*) dưới xương Chest,
//   - điểm IK cho xương bàn tay (IK_MainHand / IK_SupportHand + Hint) lưu trong prefab vũ khí.
// Lúc chạy game: clip lo xoay người + nắm găng, Two Bone IK đưa hai tay khớp chính xác vào vũ khí.

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BeastHunter.DebugTools;
using BeastHunter.Weapons;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations.Rigging;

public static class BeastHunterPoseSetup
{
    const string AnimDir = "Assets/Animation";
    const string ClipDir = AnimDir + "/Clips";
    const string ControllerPath = AnimDir + "/Hunter.controller";
    const string MaskPath = AnimDir + "/UpperBody.mask";
    const string TestScenePath = "Assets/Scenes/WeaponTest.unity";
    const string RiflePath = "Assets/Prefabs/Weapons/Rifle.prefab";
    const string BowPath = "Assets/Prefabs/Weapons/Bow.prefab";
    const string ArrowPath = "Assets/Prefabs/Weapons/Arrow.prefab";

    const float BowDraw = 0.20f;   // kéo dây 20 cm khi ngắm
    const float BowCant = 70f;    // cung nghiêng (độ, đầu cung ngả sang trái) để nhìn từ sau lưng thấy cung

    // ------------------------------------------------------------ Thế đứng (chung cho MỌI clip)
    // Hạ hông, dạng chân, gối chùng, chân trái bước lên trước (người cầm súng / kéo dây tay phải → vai trái
    // hướng về mục tiêu). Idle, Rifle_Aim, Bow_Aim phải dùng CÙNG thế đứng: layer thân trên có Body trong mask
    // nên vị trí/hướng thân (RootT/RootQ) lấy từ clip vũ khí, còn chân lấy từ Idle — hông lệch nhau thì lúc
    // tăng layer weight bàn chân sẽ trôi khỏi mặt đất.
    // Toạ độ Unity: nhân vật nhìn +Z, bên trái −X. Mắt cá chân lúc T-pose cao 0.07 m.
    static readonly Vector3 HipOffset = new Vector3(0f, -0.02f, 0f);
    struct FootDesign
    {
        public Vector3 ankle;   // vị trí mắt cá (xương Foot)
        public float toeOut;    // xoay mũi chân ra ngoài (độ, quanh trục Y)
        public Vector3 knee;    // đầu gối hướng về đây
        public FootDesign(Vector3 ankle, float toeOut, Vector3 knee) { this.ankle = ankle; this.toeOut = toeOut; this.knee = knee; }
    }
    static readonly FootDesign LeftFoot = new FootDesign(new Vector3(-0.15f, 0.07f, 0.08f), -12f, new Vector3(-0.20f, 0.30f, 0.40f));
    static readonly FootDesign RightFoot = new FootDesign(new Vector3(0.16f, 0.07f, -0.06f), 28f, new Vector3(0.25f, 0.30f, 0.35f));

    /// <summary>Điểm thân trên thiết kế theo T-pose → dời theo hông đã hạ (thân trên tịnh tiến cùng hông).</summary>
    static Vector3 Body(float x, float y, float z) => new Vector3(x, y, z) + HipOffset;

    static void ApplyStance(Animator anim)
    {
        anim.GetBoneTransform(HumanBodyBones.Hips).position += HipOffset;
        foreach (var (up, lo, foot, d) in new[]
                 {
                     (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, LeftFoot),
                     (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, RightFoot),
                 })
        {
            var f = anim.GetBoneTransform(foot);
            var footRot = Quaternion.AngleAxis(d.toeOut, Vector3.up) * f.rotation;   // bàn chân vẫn phẳng, chỉ xoay mũi
            SolveTwoBone(anim.GetBoneTransform(up), anim.GetBoneTransform(lo), f, d.ankle, footRot, d.knee);
        }
    }

    // ------------------------------------------------------------ Thiết kế
    struct HandDesign
    {
        public Vector3 glove;   // tâm găng (xương Fingers) — vị trí thế giới
        public Vector3 finger;  // hướng cổ tay → găng
        public Vector3 palm;    // pháp tuyến lòng bàn tay
        public Vector3 hint;    // khuỷu tay hướng về đây
        public HandDesign(Vector3 glove, Vector3 finger, Vector3 palm, Vector3 hint)
        { this.glove = glove; this.finger = finger.normalized; this.palm = palm.normalized; this.hint = hint; }
    }

    class PoseResult
    {
        public AnimationClip clip;
        public Vector3 chestPos; public Quaternion chestRot;
        public Vector3[] handPos = new Vector3[2]; public Quaternion[] handRot = new Quaternion[2];  // 0 = Left, 1 = Right
        public Vector3[] hint = new Vector3[2];
        public float[] gloveError = new float[2];
        public float[] footError = new float[2];
    }

    [MenuItem("Beast Hunter/Setup Poses")]
    public static void Run()
    {
        BeastHunterWeaponSetup.ImportAll();
        ApplyPoses();
        CreateTestScene();
        Debug.Log("[PoseSetup] DONE");
    }

    public static void ApplyPoses()
    {
        BeastHunterSetup.EnsureFolder(ClipDir);
        // NewScene có thể dọn asset đã nạp → nạp prefab SAU NewScene và đọc sẵn toạ độ cần dùng
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var hunterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BeastHunterSetup.PrefabPath);
        var rifle = AssetDatabase.LoadAssetAtPath<GameObject>(RiflePath).GetComponent<Weapon>();
        var bow = AssetDatabase.LoadAssetAtPath<GameObject>(BowPath).GetComponent<Weapon>();
        var rifleMainGrip = LocalOf(rifle, rifle.mainGrip);
        var rifleSupportGrip = LocalOf(rifle, rifle.supportGrip);
        var bowMainGrip = LocalOf(bow, bow.mainGrip);
        var bowNock = LocalOf(bow, bow.stringNock);

        // Vị trí găng / khuỷu dưới đây thiết kế theo chiều cao T-pose; Body() dời chúng theo hông đã hạ.
        // --- Idle: tay buông hai bên
        var idle = DesignPose("Hunter_Idle", hunterPrefab, 0f, 0f,
            new HandDesign(Body(-0.27f, 0.47f, 0.03f), Vector3.down, Vector3.right, Body(-0.22f, 0.70f, -0.25f)),
            new HandDesign(Body(0.27f, 0.47f, 0.03f), Vector3.down, Vector3.left, Body(0.22f, 0.70f, -0.25f)),
            fist: false);

        // --- Rifle: báng tì ngực, tay phải ở cổ báng, tay trái đỡ ốp, người xoay phải 15°
        var rifleRot = Quaternion.identity;
        var rightGlove = Body(0.06f, 0.86f, 0.30f);
        var rifleRootPos = rightGlove - rifleRot * rifleMainGrip;
        var leftGlove = rifleRootPos + rifleRot * rifleSupportGrip;
        var rifleRes = DesignPose("Hunter_Rifle_Aim", hunterPrefab, 8f, 7f,
            new HandDesign(leftGlove, new Vector3(0.55f, 0f, 0.83f), Vector3.up, Body(-0.22f, 0.68f, 0.25f)),
            new HandDesign(rightGlove, new Vector3(-0.55f, 0.1f, 0.83f), new Vector3(-0.5f, -0.85f, 0f), Body(0.30f, 0.70f, 0.05f)),
            fist: true);

        // --- Bow: tay trái duỗi cầm chuôi, tay phải kéo dây về gần cằm, người xoay phải 30°.
        // Cung nghiêng BowCant (đầu cung ngả sang trái, cổ tay trái ngửa theo): camera ở giữa sau lưng,
        // cung dựng thẳng thì nằm gọn sau cái đầu to — nghiêng ra thì cánh trên ló bên trái đầu, cánh dưới ló bên phải.
        var bowRot = Quaternion.AngleAxis(BowCant, Vector3.forward);
        var bowGlove = Body(-0.05f, 0.92f, 0.50f);
        var bowRootPos = bowGlove - bowRot * bowMainGrip;
        var nockDrawn = bowRootPos + bowRot * (bowNock + new Vector3(0, 0, -BowDraw));
        var bowRes = DesignPose("Hunter_Bow_Aim", hunterPrefab, 15f, 15f,
            new HandDesign(bowGlove, Vector3.forward, bowRot * Vector3.right, Body(-0.28f, 0.78f, 0.25f)),
            new HandDesign(nockDrawn, new Vector3(-0.6f, 0f, 0.8f), new Vector3(-0.8f, 0f, -0.6f), Body(0.42f, 0.95f, -0.08f)),
            fist: true);

        var mask = CreateUpperBodyMask();
        var ctrl = CreateController(mask, idle.clip, rifleRes.clip, bowRes.clip);

        // --- Lưu điểm IK vào prefab vũ khí (toạ độ trong không gian vũ khí)
        WriteWeaponIK(RiflePath, rifleRootPos, rifleRot, rifleRes, mainSide: 1);
        WriteWeaponIK(BowPath, bowRootPos, bowRot, bowRes, mainSide: 0);

        // --- Hunter.prefab: controller, điểm neo, IK rig, WeaponHandler
        SetupHunterPrefab(ctrl, rifleRes, rifleRootPos, rifleRot, bowRes, bowRootPos, bowRot);

        foreach (var (n, r) in new[] { ("Idle", idle), ("Rifle", rifleRes), ("Bow", bowRes) })
            Debug.Log($"[PoseSetup] {n}: sai số găng sau khi đổi sang muscles L={r.gloveError[0]:F3} m R={r.gloveError[1]:F3} m (IK lúc chạy sẽ bù)" +
                      $", mắt cá L={r.footError[0]:F3} m R={r.footError[1]:F3} m");
        AssetDatabase.SaveAssets();
    }

    static Vector3 LocalOf(Weapon w, Transform t) => w.transform.InverseTransformPoint(t.position);

    // ------------------------------------------------- Giải tư thế → clip
    static PoseResult DesignPose(string clipName, GameObject hunterPrefab, float spineYaw, float chestYaw,
                                 HandDesign left, HandDesign right, bool fist)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(hunterPrefab);
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var anim = go.GetComponent<Animator>();
        var res = new PoseResult();
        ApplyStance(anim);   // hông chỉ tịnh tiến → hướng xương tay lúc T-pose (dùng bên dưới) không đổi
        var designs = new[] { left, right };
        var hands = new[] { anim.GetBoneTransform(HumanBodyBones.LeftHand), anim.GetBoneTransform(HumanBodyBones.RightHand) };
        var gloves = new[] { anim.GetBoneTransform(HumanBodyBones.LeftIndexProximal), anim.GetBoneTransform(HumanBodyBones.RightIndexProximal) };
        var uppers = new[] { anim.GetBoneTransform(HumanBodyBones.LeftUpperArm), anim.GetBoneTransform(HumanBodyBones.RightUpperArm) };
        var lowers = new[] { anim.GetBoneTransform(HumanBodyBones.LeftLowerArm), anim.GetBoneTransform(HumanBodyBones.RightLowerArm) };

        // tư thế xương bàn tay mong muốn (tính ở T-pose: lòng bàn tay úp xuống, ngón chĩa ra ngoài)
        for (int s = 0; s < 2; s++)
        {
            var restRot = hands[s].rotation;
            var gloveLocal = Quaternion.Inverse(restRot) * (gloves[s].position - hands[s].position);
            var restFrame = Quaternion.LookRotation((gloves[s].position - hands[s].position).normalized, Vector3.down);
            var want = Quaternion.LookRotation(designs[s].finger, designs[s].palm);
            res.handRot[s] = want * Quaternion.Inverse(restFrame) * restRot;
            res.handPos[s] = designs[s].glove - res.handRot[s] * gloveLocal;
            res.hint[s] = designs[s].hint;
        }

        var spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        var chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        spine.rotation = Quaternion.AngleAxis(spineYaw, Vector3.up) * spine.rotation;
        chest.rotation = Quaternion.AngleAxis(chestYaw, Vector3.up) * chest.rotation;
        for (int s = 0; s < 2; s++)
            SolveTwoBone(uppers[s], lowers[s], hands[s], res.handPos[s], res.handRot[s], designs[s].hint);

        // đổi sang muscles (cách Animator sẽ phát lại) + nắm găng
        var handler = new HumanPoseHandler(anim.avatar, go.transform);
        var pose = new HumanPose();
        handler.GetHumanPose(ref pose);
        if (fist)
        {
            foreach (var side in new[] { "Left", "Right" })
            {
                SetMuscle(ref pose, $"{side} Index 1 Stretched", -1f);
                SetMuscle(ref pose, $"{side} Thumb 1 Stretched", -0.4f);
            }
        }
        handler.SetHumanPose(ref pose);
        handler.Dispose();

        for (int s = 0; s < 2; s++)
            res.gloveError[s] = Vector3.Distance(gloves[s].position, designs[s].glove);
        res.footError[0] = Vector3.Distance(anim.GetBoneTransform(HumanBodyBones.LeftFoot).position, LeftFoot.ankle);
        res.footError[1] = Vector3.Distance(anim.GetBoneTransform(HumanBodyBones.RightFoot).position, RightFoot.ankle);
        res.chestPos = chest.position;
        res.chestRot = chest.rotation;
        res.clip = WriteClip(clipName, pose);
        Object.DestroyImmediate(go);
        return res;
    }

    /// <summary>IK 2 xương giải tích: đặt khuỷu trong mặt phẳng (vai, đích, hint), rồi xoay cẳng tay tới đích.</summary>
    static void SolveTwoBone(Transform upper, Transform mid, Transform end, Vector3 target, Quaternion endRot, Vector3 hint)
    {
        Vector3 a = upper.position;
        float l1 = Vector3.Distance(a, mid.position), l2 = Vector3.Distance(mid.position, end.position);
        Vector3 toT = target - a;
        float d = Mathf.Clamp(toT.magnitude, 0.01f, l1 + l2 - 1e-4f);
        Vector3 dir = toT.normalized;
        float x = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - x * x));
        Vector3 pole = Vector3.ProjectOnPlane(hint - a, dir).normalized;
        Vector3 elbow = a + dir * x + pole * h;
        upper.rotation = Quaternion.FromToRotation(mid.position - a, elbow - a) * upper.rotation;
        mid.rotation = Quaternion.FromToRotation(end.position - mid.position, a + dir * d - mid.position) * mid.rotation;
        end.rotation = endRot;
    }

    static void SetMuscle(ref HumanPose pose, string muscle, float value)
    {
        int i = System.Array.IndexOf(HumanTrait.MuscleName, muscle);
        if (i >= 0) pose.muscles[i] = value;
        else Debug.LogWarning("[PoseSetup] Không có muscle " + muscle);
    }

    // "Left Index 1 Stretched" → "LeftHand.Index.1 Stretched" (tên thuộc tính trong AnimationClip)
    static string MuscleAttribute(string muscle)
    {
        var m = Regex.Match(muscle, @"^(Left|Right) (Thumb|Index|Middle|Ring|Little) (.+)$");
        return m.Success ? $"{m.Groups[1].Value}Hand.{m.Groups[2].Value}.{m.Groups[3].Value}" : muscle;
    }

    static AnimationClip WriteClip(string name, HumanPose pose)
    {
        string path = $"{ClipDir}/{name}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            clip = new AnimationClip();
            AssetDatabase.CreateAsset(clip, path);
        }
        else clip.ClearCurves();

        void Set(string attr, float v) =>
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), attr),
                AnimationCurve.Constant(0f, 1f, v));

        for (int i = 0; i < HumanTrait.MuscleCount; i++)
            Set(MuscleAttribute(HumanTrait.MuscleName[i]), pose.muscles[i]);
        Set("RootT.x", pose.bodyPosition.x); Set("RootT.y", pose.bodyPosition.y); Set("RootT.z", pose.bodyPosition.z);
        Set("RootQ.x", pose.bodyRotation.x); Set("RootQ.y", pose.bodyRotation.y);
        Set("RootQ.z", pose.bodyRotation.z); Set("RootQ.w", pose.bodyRotation.w);

        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    // ------------------------------------------------- Mask + Controller
    static AvatarMask CreateUpperBodyMask()
    {
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
        if (mask == null)
        {
            mask = new AvatarMask();
            AssetDatabase.CreateAsset(mask, MaskPath);
        }
        var upper = new HashSet<AvatarMaskBodyPart>
        {
            AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head, AvatarMaskBodyPart.LeftArm, AvatarMaskBodyPart.RightArm,
            AvatarMaskBodyPart.LeftFingers, AvatarMaskBodyPart.RightFingers,
            AvatarMaskBodyPart.LeftHandIK, AvatarMaskBodyPart.RightHandIK,
        };
        for (var p = AvatarMaskBodyPart.Root; p < AvatarMaskBodyPart.LastBodyPart; p++)
            mask.SetHumanoidBodyPartActive(p, upper.Contains(p));
        EditorUtility.SetDirty(mask);
        return mask;
    }

    static AnimatorController CreateController(AvatarMask mask, AnimationClip idle, AnimationClip rifle, AnimationClip bow)
    {
        AssetDatabase.DeleteAsset(ControllerPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ctrl.AddParameter("WeaponType", AnimatorControllerParameterType.Int);

        var baseSm = ctrl.layers[0].stateMachine;
        var idleState = baseSm.AddState("Idle");
        idleState.motion = idle;
        baseSm.defaultState = idleState;

        // Mỗi vũ khí một layer thân trên (tên layer = tên WeaponType), weight 0.
        // WeaponHandler tự tăng/giảm layer weight bằng smoothstep (transition của Animator chỉ nội suy tuyến tính
        // → tay giật lúc bắt đầu/kết thúc). Thứ tự layer = thứ tự enum WeaponType.
        AddPoseLayer(ctrl, mask, nameof(WeaponType.Rifle), "Rifle_Aim", rifle);
        AddPoseLayer(ctrl, mask, nameof(WeaponType.Bow), "Bow_Aim", bow);
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    static void AddPoseLayer(AnimatorController ctrl, AvatarMask mask, string layerName, string stateName, AnimationClip clip)
    {
        ctrl.AddLayer(layerName);
        var layers = ctrl.layers;
        var l = layers[layers.Length - 1];
        l.avatarMask = mask;
        l.defaultWeight = 0f;
        l.blendingMode = AnimatorLayerBlendingMode.Override;
        ctrl.layers = layers;
        var state = l.stateMachine.AddState(stateName);
        state.motion = clip;
        l.stateMachine.defaultState = state;
    }

    // ------------------------------------------------- Ghi vào prefab
    static void WriteWeaponIK(string prefabPath, Vector3 rootPos, Quaternion rootRot, PoseResult r, int mainSide)
    {
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        var w = root.GetComponent<Weapon>();
        var inv = Quaternion.Inverse(rootRot);
        Transform Place(string n, Vector3 worldPos, Quaternion worldRot)
        {
            var t = GetOrCreate(root.transform, n);
            t.localPosition = inv * (worldPos - rootPos);
            t.localRotation = inv * worldRot;
            return t;
        }
        int sup = 1 - mainSide;
        w.mainHandIK = Place("IK_MainHand", r.handPos[mainSide], r.handRot[mainSide]);
        w.mainHandHint = Place("IK_MainHint", r.hint[mainSide], Quaternion.identity);
        w.supportHandIK = Place("IK_SupportHand", r.handPos[sup], r.handRot[sup]);
        w.supportHandHint = Place("IK_SupportHint", r.hint[sup], Quaternion.identity);
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }

    static Transform GetOrCreate(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (t == null) { t = new GameObject(name).transform; t.SetParent(parent, false); }
        return t;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : go.AddComponent<T>();
    }

    static void SetupHunterPrefab(AnimatorController ctrl, PoseResult rifle, Vector3 rPos, Quaternion rRot,
                                  PoseResult bow, Vector3 bPos, Quaternion bRot)
    {
        var root = PrefabUtility.LoadPrefabContents(BeastHunterSetup.PrefabPath);
        var anim = root.GetComponent<Animator>();
        anim.runtimeAnimatorController = ctrl;
        anim.applyRootMotion = false;
        // Luôn ghi transform xương: WeaponHandler đọc vị trí găng tay mỗi frame (dây cung, mũi tên)
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var chest = anim.GetBoneTransform(HumanBodyBones.Chest);

        Transform Anchor(string n, PoseResult r, Vector3 pos, Quaternion rot)
        {
            // pose của Chest lúc thiết kế → điểm neo cố định trong không gian Chest
            var t = GetOrCreate(chest, n);
            var inv = Quaternion.Inverse(r.chestRot);
            t.localPosition = inv * (pos - r.chestPos);
            t.localRotation = inv * rot;
            return t;
        }
        var rifleAnchor = Anchor("WeaponPivot_Rifle", rifle, rPos, rRot);
        var bowAnchor = Anchor("WeaponPivot_Bow", bow, bPos, bRot);

        var rigGo = GetOrCreate(root.transform, "WeaponRig").gameObject;
        var rig = GetOrAdd<Rig>(rigGo);
        rig.weight = 1f;
        TwoBoneIKConstraint Arm(string n, HumanBodyBones up, HumanBodyBones lo, HumanBodyBones hand,
                                out Transform target, out Transform hint)
        {
            var go = GetOrCreate(rigGo.transform, n).gameObject;
            var c = GetOrAdd<TwoBoneIKConstraint>(go);
            target = GetOrCreate(go.transform, "IdleTarget");
            hint = GetOrCreate(go.transform, "IdleHint");
            var handT = anim.GetBoneTransform(hand);
            target.SetPositionAndRotation(handT.position, handT.rotation);
            hint.position = anim.GetBoneTransform(lo).position + Vector3.back * 0.2f;
            var d = c.data;
            d.root = anim.GetBoneTransform(up);
            d.mid = anim.GetBoneTransform(lo);
            d.tip = handT;
            d.target = target;
            d.hint = hint;
            d.targetPositionWeight = 1f; d.targetRotationWeight = 1f; d.hintWeight = 1f;
            c.data = d;
            c.weight = 0f;
            return c;
        }
        var leftIK = Arm("LeftArmIK", HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                         out var lt, out var lh);
        var rightIK = Arm("RightArmIK", HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                          out var rt, out var rh);

        var rb = GetOrAdd<RigBuilder>(root);
        rb.layers.Clear();
        rb.layers.Add(new RigLayer(rig, true));

        var wh = GetOrAdd<WeaponHandler>(root);
        wh.rigBuilder = rb;
        wh.leftArmIK = leftIK; wh.rightArmIK = rightIK;
        wh.leftIdleTarget = lt; wh.leftIdleHint = lh; wh.rightIdleTarget = rt; wh.rightIdleHint = rh;
        wh.rifleAnchor = rifleAnchor; wh.bowAnchor = bowAnchor;
        wh.arrowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ArrowPath);

        PrefabUtility.SaveAsPrefabAsset(root, BeastHunterSetup.PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }

    // ------------------------------------------------- Scene thử
    static void CreateTestScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var light = Object.FindAnyObjectByType<Light>();
        light.transform.rotation = Quaternion.Euler(50f, 150f, 0f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(3f, 1f, 3f);
        ground.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Settings/M_Ground.mat");

        var hunter = AssetDatabase.LoadAssetAtPath<GameObject>(BeastHunterSetup.PrefabPath);
        void Spawn(string n, float x, string weaponPath)
        {
            var h = (GameObject)PrefabUtility.InstantiatePrefab(hunter, scene);
            h.name = n;
            h.transform.position = new Vector3(x, 0f, 0f);
            h.GetComponent<WeaponHandler>().startWeapon = AssetDatabase.LoadAssetAtPath<GameObject>(weaponPath).GetComponent<Weapon>();
        }
        // camera ở +Z nhìn về −Z → bên trái màn hình là +X
        Spawn("Hunter_Rifle", 0.8f, RiflePath);
        Spawn("Hunter_Bow", -0.8f, BowPath);

        var front = Camera.main;
        front.name = "Front";
        Place(front, new Vector3(0f, 1.2f, 3.8f), new Vector3(0f, 0.85f, 0f));
        var side = NewCam("Side", new Vector3(3.6f, 1.3f, 0.9f), new Vector3(0f, 0.85f, 0.3f));
        var threeQ = NewCam("ThreeQuarter", new Vector3(-2.4f, 1.8f, 2.8f), new Vector3(0f, 0.85f, 0.2f));
        foreach (var c in new[] { front, side, threeQ })
        {
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.62f, 0.78f, 0.9f);
            c.fieldOfView = 40f;
        }

        var harness = new GameObject("ScreenshotHarness").AddComponent<ScreenshotHarness>();
        harness.cameras = new[] { front, side, threeQ };
        harness.filePrefix = "weapon_pose";

        EditorSceneManager.SaveScene(scene, TestScenePath);
        EditorSceneManager.OpenScene(BeastHunterSetup.ScenePath);
    }

    static Camera NewCam(string n, Vector3 pos, Vector3 look)
    {
        var c = new GameObject(n).AddComponent<Camera>();
        c.enabled = false;   // chỉ dùng để chụp
        Place(c, pos, look);
        return c;
    }

    static void Place(Camera c, Vector3 pos, Vector3 look)
    {
        c.transform.position = pos;
        c.transform.LookAt(look);
    }

    /// <summary>Batchmode: mở WeaponTest, vào play mode; ScreenshotHarness (-bhCapture) chụp và tự thoát.</summary>
    public static void CaptureTestScene()
    {
        EditorSceneManager.OpenScene(TestScenePath);
        EditorApplication.EnterPlaymode();
    }
}

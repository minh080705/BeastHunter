using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace BeastHunter.Weapons
{
    /// <summary>
    /// Cầm / đổi vũ khí cho Hunter.
    ///  - Vũ khí gắn vào điểm neo trên ngực (WeaponPivot_Rifle / WeaponPivot_Bow, con của xương Chest).
    ///  - Hai tay dùng Two Bone IK (Animation Rigging) bám vào IK_MainHand / IK_SupportHand của vũ khí.
    ///  - Animator: int "WeaponType" (0 = không, 1 = Rifle, 2 = Bow) chọn tư thế ở layer UpperBody.
    ///  - Cung: xương Nock (giữa dây) bám theo găng tay phải; mũi tên đặt lên dây.
    /// Mọi tham chiếu được menu Beast Hunter ▸ Setup Poses gán sẵn trong Hunter.prefab.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class WeaponHandler : MonoBehaviour
    {
        /// <summary>Thời gian chuyển mặc định — BeastHunterPoseSetup dùng cho transition của Animator.</summary>
        public const float DefaultBlendTime = 0.25f;

        [Tooltip("Vũ khí cầm khi bắt đầu (prefab trong Assets/Prefabs/Weapons). Để trống = tay không.")]
        public Weapon startWeapon;
        [Tooltip("Prefab mũi tên đặt lên dây khi cầm cung.")]
        public GameObject arrowPrefab;
        [Tooltip("Thời gian tay chuyển khi cầm / đổi / cất vũ khí (nên bằng transition duration trong Animator).")]
        public float blendTime = DefaultBlendTime;

        [Header("Điểm neo vũ khí (con của xương Chest)")]
        public Transform rifleAnchor;
        public Transform bowAnchor;

        [Header("Animation Rigging")]
        public RigBuilder rigBuilder;
        public TwoBoneIKConstraint leftArmIK;
        public TwoBoneIKConstraint rightArmIK;
        [Tooltip("Proxy target / hint của IK (lúc chạy được chuyển vào dưới xương Chest). " +
                 "Tay bám vào proxy; proxy trượt mượt sang điểm IK của vũ khí.")]
        public Transform leftIdleTarget, leftIdleHint, rightIdleTarget, rightIdleHint;

        static readonly int WeaponTypeHash = Animator.StringToHash("WeaponType");

        /// <summary>Trạng thái chuyển của một tay. Mọi pose lưu trong không gian xương Chest.</summary>
        class Arm
        {
            public TwoBoneIKConstraint ik;
            public Transform proxyTarget, proxyHint;
            public Transform srcTarget, srcHint;          // điểm IK trên vũ khí; null = tay không
            public Vector3 fromPos, fromHint;
            public Quaternion fromRot;
            public float fromWeight, toWeight;
            public bool support;                          // tay phụ (cung: tay phải kéo dây)
        }

        [Tooltip("Cung: mức kéo dây 0 (thả lỏng) → 1 (kéo hết). Tay phải trượt dọc thân cung theo giá trị này.")]
        [Range(0f, 1f)] public float bowDraw = 1f;
        [Tooltip("Cung: true = dây đã bật về (vừa bắn), không bám tay nữa; tay phải tự đưa về đặt tên mới.")]
        public bool stringReleased;

        /// <summary>Mũi tên đang đặt trên dây (null nếu không cầm cung).</summary>
        public Transform NockedArrow => arrow;

        Animator animator;
        Transform chest;
        Transform rightGlove;     // xương Fingers.R = tâm găng tay phải
        Transform arrow;
        Arm left, right;
        float blend = 1f;         // 0 → 1 trong blendTime sau mỗi lần đổi
        Vector3 nockRest;         // vị trí nghỉ của xương Nock (local) — dây cung kéo dần từ đây

        // Layer tư thế của từng vũ khí (tên layer = tên WeaponType); weight do script điều khiển
        int[] poseLayers;         // chỉ số layer trong Animator, theo thứ tự tăng dần
        float[] layerFrom, layerTo;
        bool[] layerZeroAtEnd;

        public Weapon Current { get; private set; }

        void Awake()
        {
            animator = GetComponent<Animator>();
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            rightGlove = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            left = MakeArm("L", leftArmIK, leftIdleTarget, leftIdleHint);
            right = MakeArm("R", rightArmIK, rightIdleTarget, rightIdleHint);
            // Proxy là con của Chest → nằm trong animation stream, đi theo thân ngay trong frame (không trễ 1 frame)
            rigBuilder.Build();

            var list = new System.Collections.Generic.List<int>();
            foreach (WeaponType t in System.Enum.GetValues(typeof(WeaponType)))
            {
                int li = t == WeaponType.None ? -1 : animator.GetLayerIndex(t.ToString());
                if (li >= 0) list.Add(li);
            }
            list.Sort();
            poseLayers = list.ToArray();
            layerFrom = new float[poseLayers.Length];
            layerTo = new float[poseLayers.Length];
            layerZeroAtEnd = new bool[poseLayers.Length];
        }

        /// <summary>
        /// Đặt đích cho layer weight. Layer override chồng lên nhau, nên để pose đi thẳng từ cũ sang mới
        /// (không ghé qua Idle): layer mới nằm TRÊN → tăng dần, layer dưới giữ nguyên rồi về 0 khi xong;
        /// layer mới nằm DƯỚI một layer đang hiện → bật ngay 1, các layer trên giảm dần.
        /// </summary>
        void SetPoseLayers(WeaponType type)
        {
            int target = type == WeaponType.None ? -1 : animator.GetLayerIndex(type.ToString());
            bool coveredAbove = false;
            for (int i = 0; i < poseLayers.Length; i++)
                if (poseLayers[i] > target && target >= 0 && animator.GetLayerWeight(poseLayers[i]) > 0.001f)
                    coveredAbove = true;
            for (int i = 0; i < poseLayers.Length; i++)
            {
                int li = poseLayers[i];
                float w = animator.GetLayerWeight(li);
                layerFrom[i] = w;
                layerZeroAtEnd[i] = false;
                if (target < 0 || li > target) layerTo[i] = 0f;
                else if (li == target) { layerTo[i] = 1f; if (coveredAbove) layerFrom[i] = 1f; }
                else { layerTo[i] = w; layerZeroAtEnd[i] = true; }
            }
        }

        Arm MakeArm(string side, TwoBoneIKConstraint ik, Transform target, Transform hint)
        {
            // Tên phải duy nhất dưới Chest: Animator bind transform theo đường dẫn tên,
            // trùng tên (IdleTarget ×2) thì tay phải sẽ đọc nhầm proxy của tay trái.
            target.name = $"IKProxy_{side}_Target";
            hint.name = $"IKProxy_{side}_Hint";
            target.SetParent(chest, true);
            hint.SetParent(chest, true);
            var d = ik.data;
            d.target = target;
            d.hint = hint;
            d.targetPositionWeight = 1f;
            d.targetRotationWeight = 1f;
            d.hintWeight = 1f;
            ik.data = d;
            ik.weight = 0f;
            return new Arm { ik = ik, proxyTarget = target, proxyHint = hint,
                             fromPos = target.localPosition, fromRot = target.localRotation, fromHint = hint.localPosition };
        }

        void Start()
        {
            if (startWeapon != null)
            {
                Equip(startWeapon);
                blend = 1f;   // vào game là đã cầm sẵn, không cần chuyển
                Apply();
            }
            else Unequip();
        }

        /// <summary>Cầm (hoặc đổi sang) vũ khí từ prefab. Hai tay trượt sang vị trí mới trong blendTime. Trả về instance.</summary>
        public Weapon Equip(Weapon prefab)
        {
            Snapshot(left);
            Snapshot(right);
            ClearWeapon();
            var anchor = prefab.type == WeaponType.Bow ? bowAnchor : rifleAnchor;
            Current = Instantiate(prefab, anchor, false);
            Current.transform.localPosition = Vector3.zero;
            Current.transform.localRotation = Quaternion.identity;

            var main = Current.mainHand == HandSide.Right ? right : left;
            var support = Current.mainHand == HandSide.Right ? left : right;
            Retarget(main, Current.mainHandIK, Current.mainHandHint);
            Retarget(support, Current.supportHandIK, Current.supportHandHint);
            main.support = false;
            support.support = true;

            if (Current.stringNock != null) nockRest = Current.stringNock.localPosition;
            if (Current.type == WeaponType.Bow && arrowPrefab != null)
                arrow = Instantiate(arrowPrefab, Current.transform).transform;

            blend = 0f;
            SetPoseLayers(Current.type);
            animator.SetInteger(WeaponTypeHash, (int)Current.type);
            return Current;
        }

        /// <summary>Cất vũ khí: IK nhả dần về tư thế của Animator.</summary>
        public void Unequip()
        {
            Snapshot(left);
            Snapshot(right);
            ClearWeapon();
            foreach (var a in new[] { left, right })
            {
                a.srcTarget = a.srcHint = null;
                a.toWeight = 0f;
            }
            blend = 0f;
            SetPoseLayers(WeaponType.None);
            animator.SetInteger(WeaponTypeHash, (int)WeaponType.None);
        }

        void ClearWeapon()
        {
            if (Current != null) Destroy(Current.gameObject);
            Current = null;
            arrow = null;
        }

        /// <summary>Ghi pose hiện tại của proxy làm điểm xuất phát (đổi giữa chừng vẫn liền mạch).</summary>
        static void Snapshot(Arm a)
        {
            a.fromPos = a.proxyTarget.localPosition;
            a.fromRot = a.proxyTarget.localRotation;
            a.fromHint = a.proxyHint.localPosition;
            a.fromWeight = a.ik.weight;
        }

        void Retarget(Arm a, Transform target, Transform hint)
        {
            a.srcTarget = target;
            a.srcHint = hint;
            a.toWeight = 1f;
            if (a.fromWeight < 0.01f)
            {
                // tay đang tự do: đặt proxy ngay tại vũ khí, chỉ tăng dần weight
                a.fromPos = chest.InverseTransformPoint(target.position);
                a.fromRot = Quaternion.Inverse(chest.rotation) * target.rotation;
                a.fromHint = chest.InverseTransformPoint(hint.position);
            }
        }

        void Update()
        {
            if (blend < 1f) blend = Mathf.Min(1f, blend + Time.deltaTime / Mathf.Max(blendTime, 0.0001f));
            Apply();
        }

        /// <summary>Đặt proxy + weight theo tiến độ blend (smoothstep). Chạy trong Update, trước Animator + IK.</summary>
        void Apply()
        {
            float s = blend * blend * (3f - 2f * blend);
            var invChest = Quaternion.Inverse(chest.rotation);
            foreach (var a in new[] { left, right })
            {
                Vector3 pos = a.fromPos, hint = a.fromHint;
                Quaternion rot = a.fromRot;
                if (a.srcTarget != null)
                {
                    // điểm IK của vũ khí là con của Chest → toạ độ local so với Chest không đổi, không bị trễ frame
                    pos = Vector3.Lerp(a.fromPos, chest.InverseTransformPoint(a.srcTarget.position), s);
                    rot = Quaternion.Slerp(a.fromRot, invChest * a.srcTarget.rotation, s);
                    hint = Vector3.Lerp(a.fromHint, chest.InverseTransformPoint(a.srcHint.position), s);
                    if (a.support && Current != null && Current.type == WeaponType.Bow)
                    {
                        // IK_SupportHand là vị trí kéo hết dây; thả lỏng = trượt về phía trước dọc thân cung
                        var slack = Current.transform.forward * ((1f - bowDraw) * Current.drawLength);
                        pos += invChest * slack;
                    }
                }
                a.proxyTarget.localPosition = pos;
                a.proxyTarget.localRotation = rot;
                a.proxyHint.localPosition = hint;
                a.ik.weight = Mathf.Lerp(a.fromWeight, a.toWeight, s);
            }
            for (int i = 0; i < poseLayers.Length; i++)
            {
                float w = blend >= 1f && layerZeroAtEnd[i] ? 0f : Mathf.Lerp(layerFrom[i], layerTo[i], s);
                animator.SetLayerWeight(poseLayers[i], w);
            }
        }

        /// <summary>Thông tin chẩn đoán (ScreenshotHarness ghi ra log).</summary>
        public string DebugInfo()
        {
            var feet = $" | feet L {animator.GetBoneTransform(HumanBodyBones.LeftFoot).position:F3}" +
                       $" R {animator.GetBoneTransform(HumanBodyBones.RightFoot).position:F3}" +
                       $" hips {animator.GetBoneTransform(HumanBodyBones.Hips).position:F3}";
            if (Current == null) return $"{name}: tay không" + feet;
            var rh = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var lh = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            return $"{name}: {Current.type} | R hand {rh.position:F3} → IK {rightArmIK.data.target.position:F3} (w {rightArmIK.weight}) " +
                   $"| L hand {lh.position:F3} → IK {leftArmIK.data.target.position:F3} (w {leftArmIK.weight}) " +
                   $"| R glove {rightGlove.position:F3}" +
                   (Current.stringNock ? $" | nock {Current.stringNock.position:F3} (bone {Current.stringNock.name})" : "") + feet;
        }

        void LateUpdate()
        {
            // Sau khi IK chạy xong: dây cung kéo dần theo găng tay phải, mũi tên nằm trên dây
            if (Current == null || Current.stringNock == null) return;
            var nock = Current.stringNock;
            float s = stringReleased ? 0f : blend * blend * (3f - 2f * blend);   // vừa thả: dây bật về vị trí nghỉ
            nock.localPosition = Vector3.Lerp(nockRest, nock.parent.InverseTransformPoint(rightGlove.position), s);
            if (arrow != null)
                arrow.SetPositionAndRotation(Current.stringNock.position, Current.transform.rotation);
        }
    }
}

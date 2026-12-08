using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Animations.Rigging;

namespace BeastHunter.Aim
{
    /// <summary>
    /// Job: xoay Spine + Chest thêm một phép quay thế giới (aimRotation), chia theo spineShare.
    /// Spine nhận Q^share, Chest nhận phần còn lại → tổng tại Chest đúng bằng Q (vũ khí gắn ở Chest xoay đúng Q).
    /// Đặt constraint này TRƯỚC Two Bone IK của hai tay trong Rig để tay bám theo vũ khí sau khi thân đã xoay.
    /// </summary>
    public struct SpineAimJob : IWeightedAnimationJob
    {
        public ReadWriteTransformHandle spine;
        public ReadWriteTransformHandle chest;
        public Vector4Property aimRotation;   // quaternion (x, y, z, w), không gian thế giới
        public float spineShare;

        public FloatProperty jobWeight { get; set; }

        public void ProcessRootMotion(AnimationStream stream) { }

        public void ProcessAnimation(AnimationStream stream)
        {
            float w = jobWeight.Get(stream);
            var v = aimRotation.Get(stream);
            float len = Mathf.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z + v.w * v.w);
            if (w <= 0f || len < 1e-4f)
            {
                AnimationRuntimeUtils.PassThrough(stream, spine);
                AnimationRuntimeUtils.PassThrough(stream, chest);
                return;
            }
            var q = new Quaternion(v.x / len, v.y / len, v.z / len, v.w / len);
            q = Quaternion.Slerp(Quaternion.identity, q, w);
            var qs = Quaternion.Slerp(Quaternion.identity, q, spineShare);
            var qc = q * Quaternion.Inverse(qs);

            spine.GetGlobalTR(stream, out var sp, out var sr);
            spine.SetGlobalTR(stream, sp, qs * sr);
            chest.GetGlobalTR(stream, out var cp, out var cr);   // đã gồm phần xoay của Spine
            chest.SetGlobalTR(stream, cp, qc * cr);
        }
    }

    [System.Serializable]
    public struct SpineAimData : IAnimationJobData
    {
        public Transform spine;
        public Transform chest;
        [Tooltip("Phần xoay dồn cho Spine (phần còn lại cho Chest).")]
        [Range(0f, 1f)] public float spineShare;
        [Tooltip("Phép quay thế giới cần thêm (x, y, z, w) — HunterAim ghi mỗi frame.")]
        [SyncSceneToStream] public Vector4 aimRotation;

        public bool IsValid() => spine != null && chest != null;

        public void SetDefaultValues()
        {
            spine = chest = null;
            spineShare = 0.45f;
            aimRotation = new Vector4(0f, 0f, 0f, 1f);
        }
    }

    public class SpineAimBinder : AnimationJobBinder<SpineAimJob, SpineAimData>
    {
        public override SpineAimJob Create(Animator animator, ref SpineAimData data, Component component)
        {
            return new SpineAimJob
            {
                spine = ReadWriteTransformHandle.Bind(animator, data.spine),
                chest = ReadWriteTransformHandle.Bind(animator, data.chest),
                spineShare = data.spineShare,
                aimRotation = Vector4Property.Bind(animator, component,
                    ConstraintsUtils.ConstructConstraintDataPropertyName(nameof(data.aimRotation))),
            };
        }

        public override void Destroy(SpineAimJob job) { }
    }

    [DisallowMultipleComponent, AddComponentMenu("Animation Rigging/Beast Hunter/Spine Aim")]
    public class SpineAimConstraint : RigConstraint<SpineAimJob, SpineAimData, SpineAimBinder> { }
}

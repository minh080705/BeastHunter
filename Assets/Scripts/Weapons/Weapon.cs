using UnityEngine;

namespace BeastHunter.Weapons
{
    public enum WeaponType { None = 0, Rifle = 1, Bow = 2 }

    public enum HandSide { Right, Left }

    /// <summary>
    /// Dữ liệu cầm của một vũ khí. Gắn ở root prefab vũ khí (Assets/Prefabs/Weapons).
    /// Quy ước: +Z = hướng bắn, +Y = lên, +X = bên phải vũ khí.
    /// Điểm mốc (Grip_Main, Grip_Support, Muzzle, ArrowRest, Nock) xuất từ Blender.
    /// Các điểm IK_* do menu Beast Hunter ▸ Setup Poses tính và lưu vào prefab:
    /// đó là tư thế XƯƠNG BÀN TAY (không phải tâm găng) mà Two Bone IK cần đạt tới.
    /// </summary>
    public class Weapon : MonoBehaviour
    {
        [Tooltip("Rifle hoặc Bow — WeaponHandler đặt vào tham số WeaponType của Animator.")]
        public WeaponType type;

        [Tooltip("Tay cầm chính: súng trường = tay phải, cung = tay trái.")]
        public HandSide mainHand;

        [Header("Điểm mốc từ Blender")]
        public Transform mainGrip;
        [Tooltip("Súng trường: chỗ tay trái đỡ. Cung: khấc dây (xương Nock).")]
        public Transform supportGrip;
        [Tooltip("Súng trường: đầu nòng. Cung: chỗ tựa tên (ArrowRest).")]
        public Transform muzzle;
        [Tooltip("Chỉ có ở cung: xương Nock — WeaponHandler cho nó bám theo găng tay phải để căng dây.")]
        public Transform stringNock;
        [Tooltip("Chỉ có ở cung: quãng kéo dây (m) giữa thả lỏng và kéo hết — khớp BowDraw trong BeastHunterPoseSetup.")]
        public float drawLength = 0.2f;

        [Header("IK (tính tự động bởi Setup Poses)")]
        public Transform mainHandIK;
        public Transform mainHandHint;
        public Transform supportHandIK;
        public Transform supportHandHint;

        public HandSide SupportHand => mainHand == HandSide.Right ? HandSide.Left : HandSide.Right;
    }
}

using BeastHunter.Weapons;
using UnityEngine;

namespace BeastHunter.Aim
{
    /// <summary>
    /// Xoay thân trên của Hunter để vũ khí chĩa đúng vào điểm ngắm (SetAimPoint).
    ///  - Yaw (trái/phải) và pitch (cúi/ngửa) dồn vào Spine + Chest qua SpineAimConstraint.
    ///  - Vượt quá maxUpperYaw thì cả người xoay tại chỗ (chân không bước).
    ///  - Hướng "nghỉ" của vũ khí (khi chưa xoay) được đo lại mỗi frame → nòng luôn chĩa chính xác,
    ///    kể cả khi tư thế Rifle_Aim / Bow_Aim bị chỉnh.
    /// </summary>
    [RequireComponent(typeof(WeaponHandler))]
    public class HunterAim : MonoBehaviour
    {
        public SpineAimConstraint spineAim;
        [Tooltip("Thân trên xoay tối đa bao nhiêu độ sang mỗi bên trước khi cả người xoay theo.")]
        public float maxUpperYaw = 60f;
        public float minPitch = -40f, maxPitch = 35f;
        [Tooltip("Tốc độ xoay cả người (độ/giây) khi ngắm vượt maxUpperYaw.")]
        public float bodyTurnSpeed = 240f;
        [Tooltip("Lệch thêm (yaw sang phải +, pitch ngửa +, độ) so với hướng tới điểm ngắm — ShooterController đặt mỗi frame:\n" +
                 "lúc chưa ngắm vũ khí chĩa lệch ra để nhìn từ sau lưng không bị cái đầu to che, lúc ngắm về 0.")]
        public Vector2 aimOffset;

        WeaponHandler weapons;
        Vector3 aimPoint;
        bool hasAim;
        Quaternion applied = Quaternion.identity;   // phép quay đã gửi cho constraint trong frame này
        Vector3 restDir = Vector3.forward;          // hướng vũ khí khi chưa xoay (không gian root)

        /// <summary>Góc lệch (độ) giữa hướng vũ khí và hướng tới điểm ngắm, đo sau khi animation chạy.</summary>
        public float AimErrorDeg { get; private set; }
        public Vector3 AimPoint => aimPoint;

        void Awake() => weapons = GetComponent<WeaponHandler>();

        public void SetAimPoint(Vector3 worldPoint)
        {
            aimPoint = worldPoint;
            hasAim = true;
        }

        public void ClearAim() => hasAim = false;

        /// <summary>Điểm bắn ra: nòng súng / mũi tên trên dây.</summary>
        public Vector3 ShotOrigin
        {
            get
            {
                var w = weapons.Current;
                if (w == null) return transform.position + Vector3.up * 0.9f;
                if (w.type == WeaponType.Bow && weapons.NockedArrow != null) return weapons.NockedArrow.position;
                return w.muzzle != null ? w.muzzle.position : w.transform.position;
            }
        }

        void Update()
        {
            var w = weapons.Current;
            if (!hasAim || w == null)
            {
                Write(Quaternion.identity);
                return;
            }

            Vector3 origin = w.transform.position;
            Vector3 dir = aimPoint - origin;
            if (dir.sqrMagnitude < 0.01f) return;
            Vector3 local = Quaternion.Inverse(transform.rotation) * dir.normalized;
            float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg + aimOffset.x;

            // Ngắm quá xa sang một bên → xoay cả người tại chỗ
            float excess = Mathf.Abs(yaw) - maxUpperYaw;
            if (excess > 0f)
            {
                float turn = Mathf.Min(excess, bodyTurnSpeed * Time.deltaTime) * Mathf.Sign(yaw);
                transform.rotation = Quaternion.AngleAxis(turn, Vector3.up) * transform.rotation;
                local = Quaternion.Inverse(transform.rotation) * dir.normalized;
                yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg + aimOffset.x;
            }
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg + aimOffset.y, minPitch, maxPitch);

            float yaw0 = Mathf.Atan2(restDir.x, restDir.z) * Mathf.Rad2Deg;
            float pitch0 = Mathf.Asin(Mathf.Clamp(restDir.y, -1f, 1f)) * Mathf.Rad2Deg;
            // Euler(x, y, 0): ngửa/cúi quanh trục ngang trước, rồi xoay quanh trục đứng → không nghiêng (cant) vũ khí
            var localQ = Quaternion.Euler(-pitch, yaw, 0f) * Quaternion.Inverse(Quaternion.Euler(-pitch0, yaw0, 0f));
            Write(transform.rotation * localQ * Quaternion.Inverse(transform.rotation));
        }

        void Write(Quaternion q)
        {
            applied = q;
            if (spineAim != null) spineAim.data.aimRotation = new Vector4(q.x, q.y, q.z, q.w);
        }

        void LateUpdate()
        {
            var w = weapons.Current;
            if (w == null) return;
            // vũ khí là con của Chest, Chest đã nhận đúng 'applied' → hướng nghỉ = applied⁻¹ · hướng hiện tại
            Vector3 fwd = w.transform.forward;
            restDir = Quaternion.Inverse(transform.rotation) * (Quaternion.Inverse(applied) * fwd);
            if (hasAim) AimErrorDeg = Vector3.Angle(fwd, aimPoint - w.transform.position);
        }
    }
}

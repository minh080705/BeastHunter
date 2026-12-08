using System;
using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Mũi tên đang bay THẲNG (<see cref="ShotPath"/>) — không bám theo thú. Trúng gì xét dọc đường ngắm lúc thả nút theo quãng
    /// mũi tên đã bay: con thú còn nằm trên đường ngắm lúc tên tới thì cắm vào nó, đã đi / chạy ra khỏi thì tên cắm xuống đất /
    /// cây phía sau (tên chậm hơn đạn nhiều: thú đi bộ ở xa, thú chạy phải ngắm đón đầu). Hình ảnh bay thẳng từ dây cung tới
    /// điểm ngắm lúc bắn (không tự va chạm theo đường từ dây cung — lệch ~1 m so với camera, vật bên cạnh sẽ chặn oan).
    /// Tới nơi: <see cref="judge"/> (đếm phát trúng, đoán hạ con cuối) → BeastTarget.Hit / đứt dây bẫy → tiếng động →
    /// <see cref="landed"/> (ShooterController giữ zoom tới lúc này) → kill cam (nếu hạ con cuối) → hiệu ứng: thú → chớp sáng +
    /// vụn lông + giọt đỏ, vật khác → nổ đất nhỏ (<see cref="ImpactFx.Burst"/>, cỡ 0.7 so với đạn súng). Tên cắm lại trên vật /
    /// xương thú bị trúng (con của collider) 8 s.
    /// Vệt gió trắng ngà sau đuôi tên (dày cố định trên màn hình): nhìn qua zoom cung từ ngay sau lưng, mũi tên chỉ là
    /// một chấm — vệt cho thấy đường tên bay từ dưới khung hình vào mục tiêu; cắm rồi thì vệt rút về đuôi tên.
    /// </summary>
    public class ArrowProjectile : MonoBehaviour
    {
        public float length = 0.64f;        // gốc mũi tên ở khấc đuôi, đầu nhọn ở +Z
        public float penetration = 0.12f;
        [Tooltip("Bán kính tiếng động lúc cắm (thú gần đó giật mình).")]
        public float impactNoise = 7f;
        public Vector3 danger;              // vị trí thợ săn (thú chạy tránh xa điểm này)
        public Action landed;               // gọi 1 lần khi tên cắm / biến mất
        [Tooltip("Kill cam: tới đích mà judge báo phát này hạ con cuối thì gọi KillCam.Begin.")]
        public KillCam cine;
        [Tooltip("Sát thương mỗi phát trúng thân (WeaponDef.power).")]
        public int power = 1;
        /// <summary>Gọi lúc chạm vật (trước khi tính trúng): đếm phát trúng, true = phát này hạ con cuối → bật kill cam.</summary>
        public Func<Collider, bool> judge;
        [Tooltip("Vệt gió sau tên (đặt trước Launch): material (alpha blend), camera để tính bề dày trên màn hình.")]
        public Material trailMaterial;
        public Camera viewCam;
        [Tooltip("Vệt gió: dài = quãng bay trong chừng này giây; dày (tỉ lệ chiều cao màn hình) ở đuôi tên; độ đậm.")]
        public float trailTime = 0.12f, trailScreenWidth = 0.006f, trailAlpha = 0.6f;

        LineRenderer trail;
        ShotPath path;
        float flown, trailLen;   // flown: quãng hình ảnh đã bay (từ dây cung) — độ dài vệt
        Vector3 dir;
        float speed;
        bool stuck;

        /// <param name="aimRay">Tia camera qua tâm ngắm lúc thả dây.</param>
        /// <param name="aimDist">Khoảng cách tới vật tia chạm lúc thả (không chạm gì = maxRange).</param>
        /// <param name="nock">Vị trí khấc đuôi tên trên dây cung.</param>
        public void Launch(Ray aimRay, float aimDist, Vector3 nock, float speed, float maxRange, LayerMask mask)
        {
            var aimPoint = aimRay.GetPoint(aimDist);
            dir = (aimPoint - nock).normalized;
            path = new ShotPath(aimRay, aimDist, nock + dir * length, maxRange, mask);   // quãng bay tính theo mũi tên
            this.speed = speed;
            transform.SetPositionAndRotation(nock, Quaternion.LookRotation(dir));
            if (trailMaterial != null && trail == null)
            {
                var go = new GameObject("Trail");
                go.transform.SetParent(transform, false);
                trail = go.AddComponent<LineRenderer>();
                trail.sharedMaterial = trailMaterial;
                trail.positionCount = 2;
                trail.useWorldSpace = true;
                trail.numCapVertices = 2;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.startColor = new Color(1f, 0.97f, 0.88f, 0f);   // đuôi vệt mờ hẳn
                trail.endColor = new Color(1f, 0.97f, 0.88f, trailAlpha);
                trail.enabled = false;
            }
        }

        void Update()
        {
            if (stuck || path == null) return;
            Physics.SyncTransforms();   // collider gắn xương thú theo pose animation mới nhất
            float before = path.Traveled;
            bool hit = path.Advance(speed * Time.deltaTime, out var info, out bool end);
            flown += Mathf.Max(0f, path.Traveled - before);
            PlaceAlongPath();
            if (hit)
            {
                Stick(info);
                return;
            }
            if (end)   // bay hết tầm (bắn lên trời): biến mất
            {
                stuck = true;
                Land();
                Destroy(gameObject);
            }
        }

        /// <summary>Mũi tên theo đường bay: đầu nhọn ở vị trí hình ảnh, thân dọc hướng bay.</summary>
        void PlaceAlongPath()
        {
            float s = path.Traveled;
            dir = path.VisualDir(s);
            var tip = path.PointAt(s);
            transform.SetPositionAndRotation(tip - dir * length, Quaternion.LookRotation(dir));
        }

        void Stick(RaycastHit hit)
        {
            stuck = true;
            var col = hit.collider;
            var target = hit.point;
            dir = path.Dir;
            var normal = hit.normal.sqrMagnitude > 1e-4f ? hit.normal : -dir;
            bool cineOk = judge != null && judge(col);   // trước Hit: đoán theo máu hiện tại
            var trapHit = col.GetComponentInParent<LogTrap>();
            if (trapHit != null && trapHit.IsRope(col))   // dây: tên cắt đứt dây rồi bay mất (không cắm vào dây đã ẩn)
            {
                trapHit.Trigger(dir);
                ShotNoise.Emit(target, impactNoise, danger);
                Land();
                if (cineOk && cine != null) cine.Begin(null, trapHit, target, dir);
                ImpactFx.Burst(target, normal, dir, col, 0.25f);
                Destroy(gameObject);
                return;
            }
            transform.SetPositionAndRotation(target - dir * (length - penetration), Quaternion.LookRotation(dir));
            transform.SetParent(col.transform, true);
            var beast = col.GetComponentInParent<BeastTarget>();
            if (beast != null) beast.Hit(target, dir, col, power);
            ShotNoise.Emit(target, impactNoise, danger);
            Land();
            // Kill cam (con cuối): camera cạnh con thú ngay frame này, rồi mới tạo hiệu ứng trúng (cỡ tính theo camera mới)
            if (cineOk && cine != null && beast != null) cine.Begin(beast, null, target, dir);
            if (beast != null)
            {
                ImpactFx.HitAnimal(target, normal, dir, beast, 0.8f, beast.Dead, beast.LastHitVital);
                BeastHunter.Audio.Sfx.Play(BeastHunter.Audio.SoundId.AnimalHit);   // (cung tạm dùng chung tiếng trúng của đạn)
            }
            else ImpactFx.Burst(target, normal, dir, col, 0.7f);
            Destroy(gameObject, 8f);
        }

        void LateUpdate()
        {
            if (trail == null) return;
            // bay: vệt dài dần tới speed × trailTime; cắm / mất: rút về đuôi tên (theo thời gian thật — kill cam đang chậm)
            trailLen = stuck ? trailLen - speed * KillCam.RealDelta : Mathf.Min(speed * trailTime, flown);
            if (stuck && trailLen <= 0.02f)
            {
                Destroy(trail.gameObject);
                trail = null;
                return;
            }
            var head = transform.position;   // khấc đuôi
            var tail = head - dir * trailLen;
            trail.SetPosition(0, tail);
            trail.SetPosition(1, head);
            trail.startWidth = WorldSize(tail) * 0.25f;
            trail.endWidth = WorldSize(head);
            trail.enabled = trailLen > 0.05f;
        }

        /// <summary>Bề rộng thế giới (m) để vệt cách camera d mét dày đúng trailScreenWidth × chiều cao màn hình.</summary>
        float WorldSize(Vector3 p)
        {
            var c = viewCam != null ? viewCam : Camera.main;
            if (c == null) return trailScreenWidth * 10f;
            float d = Mathf.Max(Vector3.Distance(c.transform.position, p), 0.3f);
            return trailScreenWidth * 2f * d * Mathf.Tan(c.fieldOfView * 0.5f * Mathf.Deg2Rad);
        }

        void Land()
        {
            var cb = landed;
            landed = null;
            cb?.Invoke();
        }

        void OnDestroy() => Land();
    }
}

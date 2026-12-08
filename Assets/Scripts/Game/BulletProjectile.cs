using System;
using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Viên đạn súng đang bay: vệt sáng ngắn bay THẲNG (<see cref="ShotPath"/>) — không bám theo thú. Trúng gì xét dọc đường
    /// ngắm lúc thả nút theo quãng đã bay: con thú còn nằm trên đường ngắm lúc đạn tới thì trúng, đã đi / chạy ra khỏi thì đạn
    /// cắm xuống đất / cây phía sau (thú chạy phải ngắm đón đầu). Tới nơi mới tính trúng: <see cref="judge"/> (ShooterController:
    /// đếm phát trúng, đoán phát hạ con cuối) → BeastTarget.Hit / đứt dây bẫy → tiếng động → báo <see cref="landed"/>
    /// (ShooterController giữ ống ngắm tới lúc này) → kill cam (nếu hạ con cuối) → hiệu ứng: thú → chớp sáng + vụn lông + giọt
    /// đỏ (<see cref="ImpactFx.HitAnimal"/>), mọi vật khác → nổ đất (<see cref="ImpactFx.Burst"/>).
    /// Vệt đạn tính bề dày theo khoảng cách + FOV của camera → trên màn hình to như nhau dù gần / xa / zoom.
    /// </summary>
    public class BulletProjectile : MonoBehaviour
    {
        [Tooltip("Bề dày vệt đạn trên màn hình (tỉ lệ chiều cao màn hình).")]
        public float screenWidth = 0.003f;   // bản trước 0.009 — thu nhỏ 3 lần theo yêu cầu
        [Tooltip("Quầng sáng quanh vệt đạn: bề dày (lần vệt chính) và độ đậm.")]
        public float glowWidth = 3f, glowAlpha = 0.35f;
        [Tooltip("Độ dài vệt đạn = quãng bay trong chừng này giây (bản trước 0.06 s ở 180 m/s = 10.8 m; nay 0.01 s ở 360 m/s = 3.6 m).")]
        public float streakTime = 0.01f;
        [Tooltip("Kill cam: tới đích mà judge báo phát này hạ con cuối thì gọi KillCam.Begin.")]
        public KillCam cine;
        [Tooltip("Sát thương mỗi phát trúng thân (WeaponDef.power).")]
        public int power = 1;
        /// <summary>Gọi lúc chạm vật (trước khi tính trúng): đếm phát trúng, true = phát này hạ con cuối → bật kill cam.</summary>
        public Func<Collider, bool> judge;

        static readonly Color HeadColor = new Color(1f, 0.97f, 0.78f, 1f);
        static readonly Color GlowColor = new Color(1f, 0.72f, 0.25f, 1f);

        Camera viewCam;
        LineRenderer line, glow;
        ShotPath path;
        bool arrived;
        float speed, streak, impactNoise;
        Vector3 danger;
        Action landed;

        public static BulletProjectile Spawn(Material mat, Camera cam, Ray aimRay, float aimDist, Vector3 muzzle, float maxRange,
                                             LayerMask mask, float speed, float impactNoise, Vector3 danger, Action landed)
        {
            var go = new GameObject("Bullet");
            var b = go.AddComponent<BulletProjectile>();
            b.viewCam = cam;
            b.path = new ShotPath(aimRay, aimDist, muzzle, maxRange, mask);
            b.speed = Mathf.Max(speed, 1f);
            b.streak = b.speed * b.streakTime;
            b.impactNoise = impactNoise;
            b.danger = danger;
            b.landed = landed;
            go.transform.SetPositionAndRotation(muzzle, Quaternion.LookRotation(b.path.VisualDir(0f)));
            b.glow = NewLine(go.transform, "Glow", mat);   // vẽ trước (dưới) vệt chính
            b.glow.startColor = new Color(GlowColor.r, GlowColor.g, GlowColor.b, 0f);
            b.glow.endColor = new Color(GlowColor.r, GlowColor.g, GlowColor.b, b.glowAlpha);
            b.line = NewLine(go.transform, "Streak", mat);
            b.line.startColor = new Color(HeadColor.r, HeadColor.g, HeadColor.b, 0f);   // đuôi mờ dần
            b.line.endColor = HeadColor;
            b.Draw();
            return b;
        }

        static LineRenderer NewLine(Transform parent, string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        /// <summary>Bề rộng thế giới (m) để vật cách camera d mét cao đúng <paramref name="screen"/> × chiều cao màn hình.</summary>
        float WorldSize(Vector3 p, float screen)
        {
            if (viewCam == null) return screen * 10f;
            float d = Mathf.Max(Vector3.Distance(viewCam.transform.position, p), 0.5f);
            return screen * 2f * d * Mathf.Tan(viewCam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        }

        void Update()
        {
            if (arrived) return;
            Physics.SyncTransforms();   // collider gắn xương thú theo pose animation mới nhất
            if (path.Advance(speed * Time.deltaTime, out var hit, out bool end))
            {
                Draw();
                Arrive(hit);
                return;
            }
            Draw();
            if (end)   // bay hết tầm (bắn lên trời): biến mất
            {
                arrived = true;
                Land();
                Destroy(gameObject);
            }
        }

        void Draw()
        {
            float s = path.Traveled;
            var head = path.PointAt(s);
            var tail = path.PointAt(Mathf.Max(0f, s - streak));
            transform.SetPositionAndRotation(head, Quaternion.LookRotation(path.VisualDir(s)));
            line.SetPosition(0, tail);
            line.SetPosition(1, head);
            line.startWidth = WorldSize(tail, screenWidth) * 0.35f;
            line.endWidth = WorldSize(head, screenWidth);
            glow.SetPosition(0, tail);
            glow.SetPosition(1, head);
            glow.startWidth = line.startWidth * glowWidth;
            glow.endWidth = line.endWidth * glowWidth;
        }

        void Arrive(RaycastHit hit)
        {
            arrived = true;
            line.enabled = false;
            glow.enabled = false;
            var col = hit.collider;
            var point = hit.point;
            var dir = path.Dir;
            var normal = hit.normal.sqrMagnitude > 1e-4f ? hit.normal : -dir;
            transform.position = point;
            bool cineOk = judge != null && judge(col);   // trước Hit: đoán theo máu hiện tại
            var beast = col.GetComponentInParent<BeastTarget>();
            LogTrap trap = null;
            if (beast != null) beast.Hit(point, dir, col, power);
            else
            {
                trap = col.GetComponentInParent<LogTrap>();
                if (trap != null && trap.IsRope(col)) trap.Trigger(dir);   // đứt dây → khúc gỗ rơi
                else trap = null;
            }
            ShotNoise.Emit(point, impactNoise, danger);
            Land();
            // Kill cam (con cuối): đặt camera cạnh con thú ngay frame này — hiệu ứng trúng bên dưới tính cỡ theo camera đó
            if (cineOk && cine != null) cine.Begin(beast, trap, point, dir);
            if (beast == null)   // đất / đá / cây / bụi cây…: nổ đất
            {
                ImpactFx.Burst(point, normal, dir, col, trap != null ? 0.3f : 1f);   // dây: chỉ vài sợi vụn
                Destroy(gameObject);
                return;
            }
            // Trúng thú: chớp sáng + vụn lông + giọt đỏ (nháy sáng con thú do BeastTarget.Hit gọi HitFlash)
            ImpactFx.HitAnimal(point, normal, dir, beast, 1f, beast.Dead, beast.LastHitVital);
            BeastHunter.Audio.Sfx.Play(BeastHunter.Audio.SoundId.AnimalHit);
            Destroy(gameObject);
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

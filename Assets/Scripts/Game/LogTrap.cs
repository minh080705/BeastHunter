using System;
using System.Collections;
using System.Collections.Generic;
using BeastHunter.Animals;
using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Bẫy khúc gỗ treo (giống thùng nổ của game bắn tỉa, theo chủ đề thời tiền sử): khúc gỗ to treo ngang trên 2 cột bằng
    /// 1 sợi dây đỏ; dưới là ụ cỏ non (<see cref="bait"/>) — thú đi lang thang hay ghé vào gặm (AnimalSpawner.PickWanderPoint).
    /// Bắn trúng dây (<see cref="ropeCollider"/>, to hơn sợi dây cho dễ trúng) → dây đứt, khúc gỗ rơi, đè chết mọi con có tâm
    /// nằm trong vùng <see cref="killHalf"/> dưới khúc gỗ (tính cả vào số thú hạ — bắn 1 phát hạ nhiều con), nổ đất 2 đầu
    /// khúc gỗ, tiếng động lớn làm thú quanh đó bỏ chạy. Thú non bị đè cũng tính là thua. Mỗi bẫy dùng 1 lần.
    /// Toạ độ bẫy: trục X = dọc khúc gỗ, gốc = mặt đất giữa bẫy (BeastHunterHuntSetup dựng bằng khối cơ bản).
    /// </summary>
    public class LogTrap : MonoBehaviour
    {
        public Transform log;
        [Tooltip("Dây + nút buộc: ẩn khi đứt.")]
        public GameObject rope;
        public Collider ropeCollider;
        [Tooltip("Ụ cỏ non dưới khúc gỗ: thú hay ghé vào gặm.")]
        public Transform bait;
        [Tooltip("Vùng bị đè (nửa dài dọc khúc gỗ, nửa rộng — m) tính theo tâm con thú.")]
        public Vector2 killHalf = new Vector2(2.1f, 1.3f);
        public float logRadius = 0.32f;
        public float gravity = 18f;
        [Tooltip("Bán kính tiếng động khi khúc gỗ đập xuống (thú trong vùng bỏ chạy).")]
        public float noiseRadius = 24f;

        public static readonly List<LogTrap> All = new List<LogTrap>();
        /// <summary>Dây đứt (bắt đầu rơi).</summary>
        public static event Action<LogTrap> Sprung;
        /// <summary>Khúc gỗ chạm đất: (bẫy, số thú bị đè chết — không tính thú non).</summary>
        public static event Action<LogTrap, int> Landed;

        public bool IsSprung { get; private set; }
        public bool Falling { get; private set; }
        /// <summary>Khúc gỗ đã chạm đất (đè xong) — kill cam rung camera, đếm thời gian xem thú đổ.</summary>
        public bool Impacted { get; private set; }
        public static bool AnyFalling => All.Exists(t => t != null && t.Falling);
        /// <summary>Số thú (trừ thú non) nằm dưới khúc gỗ lúc dây đứt.</summary>
        public int Victims { get; private set; }
        public Vector3 BaitPoint => bait != null ? bait.position : transform.position;
        /// <summary>Điểm camera kill cam nhìn vào: giữa bẫy và (các) con bị đè — thú hay đứng lệch về một đầu khúc gỗ.</summary>
        public Vector3 FocusPoint
        {
            get
            {
                var c = transform.position;
                int n = 0;
                var sum = Vector3.zero;
                foreach (var v in victims)
                    if (v != null) { sum += v.position; n++; }
                if (n > 0) c = Vector3.Lerp(c, sum / n, 0.55f);
                return c + Vector3.up * 1.3f;
            }
        }
        readonly List<Transform> victims = new List<Transform>();

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        /// <summary>Các con đang sống có tâm nằm trong vùng dưới khúc gỗ.</summary>
        public List<AnimalAI> Under()
        {
            var list = new List<AnimalAI>();
            foreach (var a in AnimalAI.Active)
            {
                if (a == null) continue;
                var l = transform.InverseTransformPoint(a.transform.position);
                if (Mathf.Abs(l.x) <= killHalf.x && Mathf.Abs(l.z) <= killHalf.y && l.y > -1.5f && l.y < 2f) list.Add(a);
            }
            return list;
        }

        /// <summary>Bắn đứt dây bây giờ thì có hạ được con nào (không phải thú non) không — để bật kill cam.</summary>
        public bool WouldKill()
        {
            if (IsSprung) return false;
            foreach (var a in Under())
                if (a.target != null && !a.target.isProtected) return true;
            return false;
        }

        public bool IsRope(Collider c) => c != null && c == ropeCollider;

        /// <summary>Đạn / tên trúng dây: dây đứt, khúc gỗ rơi.</summary>
        public void Trigger(Vector3 shotDir)
        {
            if (IsSprung) return;
            IsSprung = true;
            Victims = 0;
            victims.Clear();
            foreach (var a in Under())
            {
                victims.Add(a.transform);
                if (a.target != null && !a.target.isProtected) Victims++;
            }
            if (rope != null) rope.SetActive(false);
            Sprung?.Invoke(this);
            StartCoroutine(Drop());
        }

        IEnumerator Drop()
        {
            Falling = true;
            var p = log.position;
            float floor = transform.position.y + logRadius;
            float vel = 0f, spin = 0f;
            var rot0 = log.rotation;
            while (p.y > floor)
            {
                float dt = Time.deltaTime;
                vel += gravity * dt;
                p.y = Mathf.Max(floor, p.y - vel * dt);
                spin = Mathf.Min(spin + 9f * dt, 6f);   // hơi lệch một đầu khi rơi
                log.SetPositionAndRotation(p, rot0 * Quaternion.Euler(0f, 0f, spin));
                yield return null;
            }
            Impacted = true;
            // Đè: mọi con dưới khúc gỗ lúc chạm đất
            int killed = 0;
            foreach (var a in Under())
            {
                if (a.target == null || a.target.Dead) continue;
                var away = a.transform.position - transform.position;
                away.y = 0f;
                a.target.Kill((away.sqrMagnitude > 1e-3f ? away.normalized : transform.forward) + Vector3.down);
                if (!a.target.isProtected) killed++;
            }
            // Nổ đất ở 2 đầu + giữa khúc gỗ
            foreach (float x in new[] { -1.2f, 0f, 1.2f })
            {
                var at = log.position + log.right * x;
                if (Physics.Raycast(at + Vector3.up, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore))
                    ImpactFx.Burst(hit.point, Vector3.up, Vector3.down, hit.collider, x == 0f ? 1.3f : 1f);
            }
            ShotNoise.Emit(transform.position, noiseRadius, transform.position);
            // nảy nhẹ
            for (float t = 0f; t < 0.22f; t += Time.deltaTime)
            {
                p.y = floor + 0.14f * Mathf.Sin(t / 0.22f * Mathf.PI);
                log.position = p;
                yield return null;
            }
            p.y = floor;
            log.position = p;
            Falling = false;
            Landed?.Invoke(this, killed);
        }
    }
}

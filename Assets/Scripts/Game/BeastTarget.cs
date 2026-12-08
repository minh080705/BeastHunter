using System;
using System.Collections;
using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Mục tiêu bắn được. Trúng vùng chí mạng (<see cref="vitalColliders"/>, thường là đầu) hoặc trúng đủ
    /// <see cref="hitsToKill"/> phát → chết (<see cref="Killed"/>); chưa chết → <see cref="Damaged"/>
    /// (AnimalAI chuyển sang chạy trốn). Thú tạm bằng khối cơ bản (không có AnimalAI) tự ngã + tối màu (<see cref="builtinFall"/>).
    /// </summary>
    public class BeastTarget : MonoBehaviour
    {
        /// <summary>Ai gây ra lần trúng / cái chết gần nhất.</summary>
        public enum KillCause { Shot, Trap, Predator }

        public Renderer[] renderers;
        public Color deadTint = new Color(0.45f, 0.45f, 0.45f);
        [Min(1)] public int hitsToKill = 1;
        [Tooltip("Collider vùng chí mạng (đầu): trúng là hạ ngay.")]
        public Collider[] vitalColliders;
        [Tooltip("Tự ngã + tối màu khi chết (thú tạm). Thú có AnimalAI để false — AnimalAI tự diễn cảnh chết.")]
        public bool builtinFall = true;
        [Tooltip("Trúng vùng chí mạng trừ chừng này phát (0 = chết ngay) — trùm: trúng đầu mất nửa thanh máu.")]
        [Min(0)] public int vitalDamage = 0;
        [Tooltip("Thú non / thú cần bảo vệ: bắn trúng (hoặc bẫy đè trúng) là thua màn; không tính vào số thú hạ.")]
        public bool isProtected;
        [Tooltip("Trùm (Hổ Chúa): HUD hiện thanh máu; phải hạ mới qua màn.")]
        public bool isBoss;

        public event Action<BeastTarget> Killed;
        /// <summary>Trúng nhưng chưa chết: (mục tiêu, điểm trúng, hướng đạn).</summary>
        public event Action<BeastTarget, Vector3, Vector3> Damaged;
        public static event Action<BeastTarget> AnyKilled;
        /// <summary>Mọi phát trúng: (mục tiêu, đã chết chưa) — dùng cho dấu trúng trên UI.</summary>
        public static event Action<BeastTarget, bool> AnyHit;

        public bool Dead { get; private set; }
        public int Hits { get; private set; }
        /// <summary>Sát thương đã nhận (phát thân = 1, phát chí mạng = vitalDamage hoặc hết máu).</summary>
        public int Damage { get; private set; }
        /// <summary>Máu còn lại 1 → 0.</summary>
        public float Health01 => Dead ? 0f : 1f - Mathf.Clamp01(Damage / (float)Mathf.Max(1, hitsToKill));
        public bool LastHitVital { get; private set; }
        public Vector3 LastHitDir { get; private set; }
        /// <summary>Điểm trúng của phát gần nhất (thế giới).</summary>
        public Vector3 LastHitPoint { get; private set; }
        /// <summary>Collider (xương) bị trúng ở phát gần nhất — để bám điểm trúng khi thú di chuyển / đổ.</summary>
        public Collider LastHitCollider { get; private set; }
        /// <summary>Lần trúng gần nhất do đạn / tên (false: khúc gỗ của bẫy đè) — HUD chỉ hiện dấu trúng khi true.</summary>
        public bool LastHitByShot { get; private set; }
        /// <summary>Đạn / tên, khúc gỗ của bẫy, hay thú săn mồi (lợn lòi, gấu) — con bị thú săn mồi giết không tính cho người chơi.</summary>
        public KillCause LastCause { get; private set; }

        public void Hit(Vector3 point, Vector3 dir) => Hit(point, dir, null);

        public bool IsVital(Collider col) => col != null && vitalColliders != null && Array.IndexOf(vitalColliders, col) >= 0;

        /// <summary>Sát thương của 1 phát: thân = power (WeaponDef.power), đầu = chết ngay (trùm / gấu: vitalDamage + power − 1).</summary>
        int DamageOf(Collider col, int power = 1) =>
            IsVital(col) ? (vitalDamage > 0 ? vitalDamage + power - 1 : hitsToKill) : Mathf.Max(1, power);

        /// <summary>Phát trúng collider này có hạ được không (ShooterController quyết định bật kill cam ngay lúc bắn).</summary>
        public bool WouldKill(Collider col, int power = 1) => !Dead && Damage + DamageOf(col, power) >= hitsToKill;

        public void Hit(Vector3 point, Vector3 dir, Collider col) => Hit(point, dir, col, 1);

        public void Hit(Vector3 point, Vector3 dir, Collider col, int power)
        {
            if (Dead) return;
            Hits++;
            LastHitVital = IsVital(col);
            LastHitDir = dir;
            LastHitPoint = point;
            LastHitCollider = col;
            LastHitByShot = true;
            LastCause = KillCause.Shot;
            Damage += DamageOf(col, power);
            HitFlash.Play(this, Damage >= hitsToKill);   // nháy sáng
            if (Damage >= hitsToKill) Die(dir);
            else
            {
                Damaged?.Invoke(this, point, dir);
                AnyHit?.Invoke(this, false);
            }
        }

        /// <summary>Hạ ngay (khúc gỗ của bẫy đè trúng) — không cần trúng đạn.</summary>
        public void Kill(Vector3 dir) => Kill(dir, KillCause.Trap);

        /// <summary>Hạ ngay không do đạn: bẫy khúc gỗ / thú săn mồi vồ chết.</summary>
        public void Kill(Vector3 dir, KillCause cause)
        {
            if (Dead) return;
            LastHitVital = false;
            LastHitDir = dir;
            LastHitByShot = false;
            LastCause = cause;
            Damage = Mathf.Max(Damage, hitsToKill);
            Die(dir);
        }

        void Die(Vector3 dir)
        {
            Dead = true;
            Killed?.Invoke(this);
            AnyKilled?.Invoke(this);
            AnyHit?.Invoke(this, true);
            if (builtinFall) StartCoroutine(Fall(dir));
        }

        IEnumerator Fall(Vector3 dir)
        {
            var mpb = new MaterialPropertyBlock();
            foreach (var r in renderers)
            {
                r.GetPropertyBlock(mpb);
                var c = r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : Color.white;
                mpb.SetColor("_BaseColor", c * deadTint);
                r.SetPropertyBlock(mpb);
            }
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = transform.forward;
            var axis = Vector3.Cross(Vector3.up, dir.normalized);
            var pivot = transform.position;
            float done = 0f, t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / 0.35f);
                float target = 90f * t * t;   // ngã nhanh dần
                transform.RotateAround(pivot, axis, target - done);
                done = target;
                yield return null;
            }
        }
    }
}

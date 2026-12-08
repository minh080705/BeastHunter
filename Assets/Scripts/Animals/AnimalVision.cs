using UnityEngine;

namespace BeastHunter.Animals
{
    /// <summary>Kiểm tra thú có lọt vào tầm nhìn camera không (bằng tia, không phụ thuộc hướng camera đang nhìn).</summary>
    public static class AnimalVision
    {
        /// <summary>Độ cao mặt đất tại p (Terrain nếu có, không thì NavMesh).</summary>
        public static float GroundY(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            if (t != null) return t.SampleHeight(p) + t.transform.position.y;
            return UnityEngine.AI.NavMesh.SamplePosition(p, out var h, 3f, UnityEngine.AI.NavMesh.AllAreas) ? h.position.y : p.y;
        }

        public static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        public static float FlatDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// Tỉ lệ điểm mẫu (3×3×3) trên hộp bao con thú nhìn thấy được từ <paramref name="eye"/>: 0 = khuất hoàn toàn.
        /// Hộp: tâm <paramref name="center"/> (toạ độ gốc con thú), kích thước <paramref name="size"/>, đặt tại pos/rot.
        /// Tia bị chặn bởi bất kỳ collider nào trong <paramref name="mask"/> (đá, cây, bụi, địa hình) — mask không chứa layer thú.
        /// </summary>
        /// <summary>
        /// Khuất hoàn toàn (không tia nào tới được điểm mẫu nào) — như <see cref="VisibleFraction"/> = 0 nhưng dừng ngay ở tia
        /// lọt đầu tiên, xét hàng trên cùng trước (lưng, đầu, sừng hay lộ nhất) nên chỗ không khuất chỉ tốn vài tia.
        /// </summary>
        public static bool Hidden(Vector3 eye, Vector3 pos, Quaternion rot, Vector3 center, Vector3 size, int mask)
        {
            for (int iy = 1; iy >= -1; iy--)
            for (int ix = -1; ix <= 1; ix++)
            for (int iz = -1; iz <= 1; iz++)
            {
                var p = pos + rot * (center + new Vector3(ix * 0.42f * size.x, iy * 0.4f * size.y, iz * 0.45f * size.z));
                var d = p - eye;
                float dist = d.magnitude;
                if (dist < 0.1f || !Physics.Raycast(eye, d / dist, dist - 0.05f, mask, QueryTriggerInteraction.Ignore))
                    return false;
            }
            return true;
        }

        public static float VisibleFraction(Vector3 eye, Vector3 pos, Quaternion rot, Vector3 center, Vector3 size, int mask)
        {
            int seen = 0, total = 0;
            for (int ix = -1; ix <= 1; ix++)
            for (int iy = -1; iy <= 1; iy++)
            for (int iz = -1; iz <= 1; iz++)
            {
                var local = center + new Vector3(ix * 0.42f * size.x, iy * 0.4f * size.y, iz * 0.45f * size.z);
                var p = pos + rot * local;
                var d = p - eye;
                float dist = d.magnitude;
                total++;
                if (dist < 0.1f || !Physics.Raycast(eye, d / dist, dist - 0.05f, mask, QueryTriggerInteraction.Ignore))
                    seen++;
            }
            return seen / (float)total;
        }
    }
}

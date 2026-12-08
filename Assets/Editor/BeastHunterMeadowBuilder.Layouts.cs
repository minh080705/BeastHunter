using System.Collections.Generic;
using System.Linq;
using BeastHunter.Animals;
using BeastHunter.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

/// <summary>Phần Layouts của <see cref="BeastHunterMeadowBuilder"/> (tách file cho dễ đọc / review).</summary>
public static partial class BeastHunterMeadowBuilder
{
    // ------------------------------------------------------------ Sinh bố cục giữa bãi theo màn
    /// <summary>Số bố cục giữa bãi: màn N (đếm từ 1) dùng bố cục ((N − 1) mod LayoutCount) + 1 — xem HuntLayouts.</summary>
    public const int LayoutCount = 10;

    struct Slot
    {
        public string name;
        public float bearing, dist;
        public bool rocks, focal, extra, zone;
        public bool row;     // vật che dàn đều gần → xa (đá / bụi, không cây): chỗ thú nấp rồi ló ra ở mọi khoảng cách
        public float side;   // phía ưu tiên (−1 trái / +1 phải) — xen kẽ giữa các hàng
    }

    static readonly string[] MainTrees = { "Tree_05_Spring", "Tree_19_Spring", "Tree_16_Spring", "Tree_20_Spring" };
    static readonly string[] SideTrees = { "Tree_16_Spring", "Tree_20_Spring", "Tree_19_Spring", "Tree_05_Spring" };

    /// <summary>
    /// Sinh 1 bố cục giữa bãi (ngẫu nhiên theo số bố cục — dựng lại ra y hệt). Khung: các chỗ của bảng <see cref="Clusters"/>
    /// (dàn đều zic-zắc gần / xa) → mỗi chỗ lệch hướng ±6°, xa / gần ±12%, kiểu cụm bốc ngẫu nhiên (cây 1–3 + hàng bụi, đá +
    /// bụi, gần bệ chỉ bụi + đá), lật trái / phải; bớt ngẫu nhiên vài cụm xa, thêm 1–3 cụm ở chỗ ngẫu nhiên. Mỗi cụm phải:
    /// trong bìa rừng − 16 m, cách cụm khác ≥ 15 m, không lấn bãi trống / đường mòn / chỗ bẫy, và KHÔNG che bãi trống (đặt thử
    /// rồi bắn tia: bãi trống nào thấy kém hơn lúc chưa có cụm quá 5 điểm % thì bỏ, thử chỗ khác, tối đa 8 lần). Cuối cùng áp
    /// quy luật cây (<see cref="TreeSightLayout"/>: ≥ 35 m, tán không che nhau) cho cả bố cục.
    /// </summary>
    static List<CoverPoint> BuildLayout(int li, Transform root, Vector3 hunterPos, Vector3 pivot, Vector3 shoulder, float[] baseline,
                                        List<(Vector2 p, float r)> blocked)
    {
        var lr = new System.Random(7919 * (li + 1) + 13);
        float U(float a, float b) => a + (float)lr.NextDouble() * (b - a);
        var slots = new List<Slot>();
        // Hàng vật che dàn đều từ gần tới xa (đặt trước — ưu tiên chỗ), xen kẽ trái / phải trong góc thú
        float rowSide = lr.NextDouble() < 0.5 ? -1f : 1f;
        for (int i = 0; i < RowDistances.Length; i++, rowSide = -rowSide)
            slots.Add(new Slot { name = $"Row{i + 1:00}", row = true, dist = RowDistances[i], side = rowSide, rocks = lr.NextDouble() < 0.25 });
        foreach (var c in Clusters)
        {
            var sl = new Slot
            {
                name = c.name, bearing = Bearing(c.pos), dist = c.pos.magnitude,
                rocks = c.items[0].prefab.StartsWith("HardRock"), focal = c.name == "Center",
            };
            if (Mathf.Abs(sl.bearing) > ConeHalf + 9f) continue;   // ngoài góc thú: đồng cỏ trống (chỉ còn bìa rừng)
            slots.Add(sl);
        }
        int extras = lr.Next(1, 4);
        for (int i = 0; i < extras; i++) slots.Add(new Slot { name = $"Extra{i + 1}", extra = true, rocks = lr.NextDouble() < 0.3 });

        var placed = new List<(string name, Vector2 pos, Transform root, List<(GameObject go, Vector2 off, float h)> items)>();
        var treeCands = new List<(GameObject go, Vector2 pos, float radius)>();
        int rejectedSight = 0, missing = 0;
        int zoneExtras = 0;
        for (int si = 0; si < slots.Count; si++)
        {
            var sl = slots[si];
            bool done = false;
            for (int attempt = 0; attempt < (sl.row ? 12 : 8) && !done; attempt++)
            {
                float bearing, dist;
                if (sl.row)   // phía ưu tiên trước, rồi phía kia, rồi lệch khoảng cách ±4 m
                {
                    float side = attempt < 4 ? sl.side : -sl.side;
                    bearing = attempt < 8 ? side * U(2.5f, 10.5f) : U(-11f, 11f);
                    dist = sl.dist + U(-2f, 2f) + (attempt >= 6 ? (attempt % 2 == 0 ? 4f : -4f) : 0f);
                }
                else if (sl.zone) { bearing = U(-14f, 14f); dist = U(45f, 100f); }   // bù chỗ nấp trong vùng thú xuất hiện
                else if (sl.extra) { bearing = U(-(ConeHalf - 3f), ConeHalf - 3f); dist = U(38f, 100f); }
                else
                {
                    float j = sl.focal ? 2f : 6f + attempt;   // thử lại thì lệch nhiều hơn
                    bearing = Mathf.Clamp(sl.bearing + U(-j, j), -(ConeHalf - 3f), ConeHalf - 3f);   // kéo vào trong góc thú
                    dist = sl.dist * (sl.focal ? U(0.96f, 1.06f) : U(0.88f, 1.12f));
                }
                var pos = Dir(bearing) * dist;
                if (dist > ForestR(bearing) - 16f ||
                    placed.Any(o => (o.pos - pos).magnitude < (sl.row || o.name.StartsWith("Row") ? 9f : 15f))) continue;
                var items = Template(sl, dist, lr);
                var fwd = pos.normalized;
                var right = new Vector2(fwd.y, -fwd.x);
                bool ok = true;
                foreach (var it in items)
                {
                    var p = pos + right * it.x + fwd * it.z;
                    float rad = it.h * (it.prefab.StartsWith("Tree") ? 0.2f : 0.45f);
                    if (Mathf.Abs(Bearing(p)) + Mathf.Asin(Mathf.Clamp01(rad / Mathf.Max(p.magnitude, 1f))) * Mathf.Rad2Deg > ConeHalf + ConeSlack ||
                        Clearings.Any(k => (p - new Vector2(k.x, k.y)).magnitude < (sl.row ? k.z * 0.8f + rad * 0.5f : k.z + 1.2f + rad)) ||
                        TrapSpots.Any(t => (p - t).magnitude < 6f + rad) || PathDist(p) < 1.8f + rad)
                    {
                        ok = false;
                        break;
                    }
                }
                if (!ok) continue;
                var croot = new GameObject(sl.name).transform;
                croot.SetParent(root, false);
                var list = new List<(GameObject go, Vector2 off, float h)>();
                var trees = new List<(GameObject go, Vector2 pos, float radius)>();
                foreach (var it in items)
                {
                    var p = pos + right * it.x + fwd * it.z;
                    float yaw = float.IsNaN(it.yaw) ? R(0f, 360f) : bearing + it.yaw;
                    var go = Place(it.prefab, croot, p, it.h, yaw, it.prefab.StartsWith("HardRock") ? 6f : 1.5f);
                    list.Add((go, new Vector2(it.x, it.z), it.h));
                    if (it.prefab.StartsWith("Tree")) trees.Add((go, p, TreeSightLayout.CrownRadius(go)));
                }
                Physics.SyncTransforms();
                var vis = ClearingVisibility(hunterPos, pivot, shoulder);
                bool blocks = false;
                for (int k = 0; k < vis.Length; k++) blocks |= vis[k] < baseline[k] - (sl.row ? 15f : 5f);   // hàng vật che: được ở rìa bãi trống
                if (blocks)   // cụm này che bãi trống → bỏ, thử chỗ khác
                {
                    Object.DestroyImmediate(croot.gameObject);
                    rejectedSight++;
                    continue;
                }
                placed.Add((sl.name, pos, croot, list));
                treeCands.AddRange(trees);
                done = true;
            }
            if (!done) missing++;
            // Hết khung mà trong vùng thú xuất hiện (±16° nhìn thẳng) chưa đủ 4 cụm → thêm cụm ngẫu nhiên trong vùng (≤ 12 lần)
            if (si == slots.Count - 1 && zoneExtras < 12 && placed.Count(o => Mathf.Abs(Bearing(o.pos)) <= 16f) < 4)
                slots.Add(new Slot { name = $"Zone{++zoneExtras}", extra = true, zone = true, rocks = lr.NextDouble() < 0.25 });
        }
        // Quy luật cây giữa bãi (TreeSightLayout): ≥ 35 m từ bệ, tán không chồng góc nhìn — bỏ cây vi phạm, bụi / đá giữ nguyên
        var keep = new HashSet<int>(TreeSightLayout.Select(treeCands.Select(t => (t.pos, t.radius)).ToList(), Vector2.zero));
        for (int i = 0; i < treeCands.Count; i++)
            if (!keep.Contains(i)) Object.DestroyImmediate(treeCands[i].go);
        var covers = new List<CoverPoint>();
        var coverRoot = new GameObject("Covers").transform;
        coverRoot.SetParent(root, false);
        int inZone = 0;
        foreach (var (name, pos, croot, items) in placed)
        {
            float reach = 0f;
            foreach (var (go, off, h) in items)
                if (go != null) reach = Mathf.Max(reach, off.magnitude + h * 0.35f);
            blocked.Add((pos, reach + 1.5f));
            var cp = MakeCover(coverRoot, name, pos, croot.gameObject);
            if (cp == null) continue;
            covers.Add(cp);
            if (Mathf.Abs(Bearing(pos)) <= 18f) inZone++;
        }
        Debug.Log($"[Meadow] bố cục {li + 1}: {placed.Count} cụm (hàng vật che gần → xa {placed.Count(o => o.name.StartsWith("Row"))}/{RowDistances.Length}: " +
                  string.Join(" ", placed.Where(o => o.name.StartsWith("Row")).Select(o => $"{o.pos.magnitude:0}m")) + "; {missing} chỗ bỏ trống, {rejectedSight} lần thử bị loại vì che bãi trống), " +
                  $"cây {keep.Count}/{treeCands.Count}, {covers.Count} vật che ({inZone} trong vùng thú ±18°)");
        return covers;
    }

    /// <summary>Các món của 1 cụm (toạ độ trong hệ của cụm: x ngang, z hướng ra xa thợ săn), bốc ngẫu nhiên theo kiểu chỗ.</summary>
    static Piece[] Template(Slot sl, float dist, System.Random lr)
    {
        float U(float a, float b) => a + (float)lr.NextDouble() * (b - a);
        string Of(string[] a) => a[lr.Next(a.Length)];
        float m = lr.NextDouble() < 0.5 ? 1f : -1f;   // lật trái / phải
        bool far = dist >= TreeSightLayout.MinDistance;
        var list = new List<Piece>();
        if (sl.row)   // vật che gọn: đá to + bụi, hoặc 2 bụi cao sát nhau (+ đá nhỏ) — đủ che hươu / ngựa / hổ
        {
            if (sl.rocks)
            {
                bool r27 = lr.NextDouble() < 0.5;
                list.Add(P(r27 ? "HardRock_27" : "HardRock_09", 0f, U(0.2f, 0.5f), U(3.0f, 3.5f), r27 ? 20f : 60f));
                list.Add(P(lr.NextDouble() < 0.5 ? "Bush_10" : "Bush_12", 1.7f * m, U(-1.4f, -1.0f), U(2.2f, 2.5f)));
            }
            else
            {
                list.Add(P("Bush_12", -1.1f * m, U(-0.4f, 0f), U(2.6f, 2.9f)));
                list.Add(P("Bush_10", 1.2f * m, U(0f, 0.4f), U(2.5f, 2.8f)));
                if (lr.NextDouble() < 0.4) list.Add(P("HardRock_16", 2.7f * m, U(-1.0f, -0.6f), U(1.2f, 1.5f), 10f));
            }
            return list.ToArray();
        }
        if (sl.rocks)
        {
            bool r27 = lr.NextDouble() < 0.5;
            list.Add(P(r27 ? "HardRock_27" : "HardRock_09", 0f, U(0.4f, 0.8f), U(4.0f, 4.6f), r27 ? 20f : 60f));
            if (lr.NextDouble() < 0.6) list.Add(P("HardRock_16", 3.2f * m, U(1.0f, 1.6f), U(2.3f, 2.7f), 10f * m));
            list.Add(P("Bush_10", -1.0f * m, U(-2.8f, -2.4f), U(1.9f, 2.2f)));
            list.Add(P("Bush_05", 2.4f * m, U(-2.2f, -1.8f), U(1.5f, 1.8f)));
            if (far && lr.NextDouble() < 0.7) list.Add(P("Tree_24_Spring", -0.5f * m, U(4.2f, 4.8f), U(7.5f, 8.5f)));
        }
        else if (!far)   // gần bệ: chỉ bụi + đá nhỏ (cây gần hơn 35 m bị quy luật bỏ)
        {
            list.Add(P("Bush_12", -2.2f * m, U(-2.0f, -1.6f), U(2.6f, 2.8f)));
            list.Add(P("Bush_10", 1.0f * m, U(-2.4f, -2.0f), U(2.5f, 2.7f)));
            list.Add(P("Bush_05", 3.4f * m, U(-1.2f, -0.8f), U(1.7f, 1.9f)));
            if (lr.NextDouble() < 0.5) list.Add(P("HardRock_16", -3.8f * m, U(0.4f, 1.0f), U(1.4f, 1.8f), 10f));
        }
        else
        {
            float lift = sl.focal || dist > 85f ? 1f : 0f;
            list.Add(P(sl.focal ? "Tree_22_Spring" : Of(MainTrees), 0f, 1.5f, sl.focal ? U(12f, 13f) : U(10.5f, 12f) + lift));
            int sides = sl.focal ? 2 : lr.Next(0, 3);
            if (sides >= 1) list.Add(P(Of(SideTrees), -U(4.4f, 6f) * m, U(2.6f, 3.0f), U(8f, 10f)));
            if (sides >= 2) list.Add(P(Of(SideTrees), U(4.4f, 6f) * m, U(2.6f, 3.0f), U(8f, 10f)));
            var xs = lr.Next(2, 4) == 3 ? new[] { -2.8f, 0.3f, 3.4f } : new[] { -1.8f, 1.4f };
            foreach (float x in xs)
                list.Add(P(lr.NextDouble() < 0.5 ? "Bush_12" : "Bush_10", (x + U(-0.4f, 0.4f)) * m, U(-2.6f, -1.9f), U(2.6f, 2.9f)));
            if (lr.NextDouble() < 0.35) list.Add(P("Bush_03", -4.8f * m, U(-1.2f, -0.8f), U(2.1f, 2.3f)));
            if (lr.NextDouble() < 0.2) list.Add(P("HardRock_16", 4.4f * m, U(-0.8f, -0.2f), U(2.2f, 2.5f), 10f));
        }
        return list.ToArray();
    }

    /// <summary>Khoảng cách (m) tới đường tâm đường mòn gần nhất.</summary>
    static float PathDist(Vector2 p)
    {
        pathSegs ??= PathSegments();
        float d = float.MaxValue;
        foreach (var (a, b) in pathSegs)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            d = Mathf.Min(d, (a + ab * t - p).sqrMagnitude);
        }
        return Mathf.Sqrt(d);
    }

    /// <summary>(yaw so với hướng nhìn gốc +Z, pitch) để tâm màn hình nằm đúng điểm p — như ShooterController.SolveLook.</summary>
    static Vector2 Look(Vector3 hunter, Vector3 pivot, Vector3 shoulder, Vector3 p)
    {
        float y = 0f, pt = 0f;
        for (int i = 0; i < 6; i++)
        {
            var camPos = hunter + pivot + Quaternion.Euler(-pt, y, 0f) * shoulder;
            var d = (p - camPos).normalized;
            y = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            pt = Mathf.Asin(d.y) * Mathf.Rad2Deg;
        }
        return new Vector2(Mathf.DeltaAngle(0f, y), pt);
    }
}

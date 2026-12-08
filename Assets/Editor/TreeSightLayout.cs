using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Quy luật bố trí cây giữa bãi săn (dùng cho mọi map, kể cả map sinh ngẫu nhiên):
/// 1) cây cách chỗ thợ săn đứng ≥ <see cref="MinDistance"/> m (gần hơn chỉ để bụi thấp / đá — cây gần choán cả mảng màn hình);
/// 2) nhìn từ chỗ thợ săn, khoảng góc ngang của tán cây [hướng ± asin(bán kính tán / khoảng cách)] không chồng lên nhau
///    (cách nhau ≥ <see cref="GapDeg"/>°) → không cây nào nấp sau cây khác, thú đứng sau cây nào cũng chỉ có 1 lớp che.
/// Ưu tiên cây gần (chọn trước), cây xa lấp các khe còn trống. Rừng viền (che đường chân trời) không áp quy luật này.
/// </summary>
public static class TreeSightLayout
{
    public const float MinDistance = 35f;
    public const float GapDeg = 1.5f;

    /// <summary>Khoảng góc (độ, 0 = +Z, tăng sang +X) mà tán cây chiếm khi nhìn từ <paramref name="eye"/>.</summary>
    public static Vector2 Span(Vector2 eye, Vector2 pos, float crownRadius)
    {
        var d = pos - eye;
        float dist = d.magnitude;
        float bearing = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
        float half = dist <= crownRadius ? 180f : Mathf.Asin(crownRadius / dist) * Mathf.Rad2Deg;
        return new Vector2(bearing - half, bearing + half);
    }

    /// <summary>Chọn các cây giữ lại (chỉ số trong <paramref name="trees"/>): gần trước, bỏ cây quá gần hoặc chồng góc nhìn.</summary>
    public static List<int> Select(IList<(Vector2 pos, float radius)> trees, Vector2 eye,
                                   float minDistance = MinDistance, float gapDeg = GapDeg)
    {
        var kept = new List<int>();
        var spans = new List<Vector2>();
        foreach (int i in Enumerable.Range(0, trees.Count).OrderBy(i => (trees[i].pos - eye).sqrMagnitude))
        {
            if ((trees[i].pos - eye).magnitude < minDistance) continue;
            var s = Span(eye, trees[i].pos, trees[i].radius);
            if (spans.Any(o => s.x < o.y + gapDeg && o.x < s.y + gapDeg)) continue;
            spans.Add(s);
            kept.Add(i);
        }
        return kept;
    }

    /// <summary>Bán kính tán (m) đo từ renderer: nửa bề ngang lớn nhất của hộp bao.</summary>
    public static float CrownRadius(GameObject tree)
    {
        var rs = tree.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return 0f;
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return Mathf.Max(b.extents.x, b.extents.z);
    }
}

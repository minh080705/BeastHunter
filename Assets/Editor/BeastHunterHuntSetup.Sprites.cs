using System.Collections.Generic;
using System.IO;
using System.Linq;
using BeastHunter.Aim;
using BeastHunter.Animals;
using BeastHunter.DebugTools;
using BeastHunter.Game;
using BeastHunter.Weapons;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Texture / sprite / mesh hiệu ứng vẽ bằng code cho scene Hunt (phần của <see cref="BeastHunterHuntSetup"/>).</summary>
public static partial class BeastHunterHuntSetup
{
    // ------------------------------------------------------------ Ống ngắm, nút bắn, biểu tượng đạn (texture vẽ bằng code)
    /// <summary>Độ tối phần màn hình ngoài vòng ống ngắm — 0: ngoài vòng thấy cảnh rõ như thường (kiểu Johnny Trigger).</summary>
    const float ScopeOutsideDim = 0f;

    static float Cov(float sd) => Mathf.Clamp01(0.5f - sd);   // sd: khoảng cách có dấu (px), âm = bên trong hình

    /// <summary>Phủ màu src (độ phủ a) lên dst — alpha thường (không nhân sẵn).</summary>
    static Color Over(Color dst, Color src, float a)
    {
        a *= src.a;
        float outA = a + dst.a * (1f - a);
        if (outA < 1e-5f) return new Color(0f, 0f, 0f, 0f);
        var c = (src * a + dst * (dst.a * (1f - a))) / outA;
        c.a = outA;
        return c;
    }

    /// <summary>Vòng kính: vành đen dày, mặt kính xanh nhạt tối dần về mép + vệt sáng, chữ thập mảnh có vạch chia,
    /// 4 thanh dày ở ngoài, chấm đỏ giữa; ngoài vòng tối nhẹ (ScopeOutsideDim) — khớp 4 dải quanh ảnh.</summary>
    static Sprite CreateScopeSprite()
    {
        BeastHunterSetup.EnsureFolder(UiDir);
        const int N = 768;
        float u = N / 1024f;                      // số đo bên dưới theo ảnh 1024 px
        float c = N * 0.5f, glass = 0.90f * c, outer = 0.985f * c, step = 0.055f * c;
        var tint = new Color(0.82f, 0.93f, 1f);
        var red = new Color(0.92f, 0.16f, 0.12f);
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = x + 0.5f - c, dy = y + 0.5f - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                var col = Over(new Color(0f, 0f, 0f, ScopeOutsideDim), Color.black, Cov(d - outer));   // vành đen
                float inGlass = Cov(d - glass);
                if (inGlass > 0f)
                {
                    float v = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f * c, glass, d));
                    var g = Color.Lerp(tint, Color.black, v);
                    g.a = Mathf.Lerp(0.08f, 0.6f, v * v);
                    float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;   // vệt sáng mặt kính, góc trên trái
                    float arc = Mathf.Clamp01(1f - Mathf.Abs(ang - 128f) / 30f) * Mathf.Clamp01(1f - Mathf.Abs(d - 0.76f * c) / (0.035f * c));
                    g = Over(g, Color.white, 0.22f * arc);
                    float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy), m = Mathf.Max(ax, ay), n = Mathf.Min(ax, ay);
                    float thin = n - 1.4f * u;                                           // chữ thập mảnh
                    float post = Mathf.Max(n - 6.5f * u, 0.56f * c - m);                 // thanh dày ngoài
                    float tick = float.MaxValue;                                         // vạch chia, dài / ngắn xen kẽ
                    int k = Mathf.RoundToInt(m / step);
                    if (k >= 1 && k <= 8)
                        tick = Mathf.Max(Mathf.Abs(m - k * step) - 1.3f * u, n - (k % 2 == 0 ? 13f : 7f) * u);
                    g = Over(g, Color.black, Cov(Mathf.Min(thin, Mathf.Min(post, tick))));
                    g = Over(g, red, Cov(d - 4.5f * u));
                    col = Color.Lerp(col, g, inGlass);
                }
                px[y * N + x] = col;
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite(ScopeTexPath, tex);
    }

    // ---- Nút kiểu "Sticker" (skill mobile-game-ui của ahmed1921): một màu mực ấm cho mọi viền, viền dày, bóng cứng thẳng
    //      xuống (lớp Shadow riêng — bấm thì mặt nút lún đúng bằng bóng), dải sáng trong mép trên, môi tối ở đáy.
    //      Màu theo vai trò: vàng = hành động chính (bắn, MÀN TIẾP), xanh dương = phụ (CHƠI LẠI), đỏ = huỷ.
    static Color HexC(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
    static readonly Color Ink = HexC("#3B2414");
    static readonly Color StickerYellow = HexC("#FFC93C"), StickerYellowLip = HexC("#D9931A");
    static readonly Color StickerBlue = HexC("#3D8BFF"), StickerBlueLip = HexC("#2563C9");
    static readonly Color StickerRed = HexC("#F2554A"), StickerRedLip = HexC("#C2352C");
    const float StickerLift = 12f;   // bóng cứng dưới nút chữ (đơn vị canvas)
    const float FireLift = 14f;      // bóng cứng dưới nút bắn

    /// <summary>Nút tròn sticker: viền mực, mặt màu + môi tối ở đáy + dải sáng trên. icon 0 = tâm ngắm (mực), 1 = dấu X,
    /// 2 = mũi tên vòng (chơi lại), 3 = nhà (về sảnh), 4 = mũi tên ← (quay lại), 5 = dấu ✓, 6 = tạm dừng II,
    /// 7 = nút bắn kiểu Johnny Trigger (vòng tâm ngắm mực + chấm + 4 tam giác chụm vào), chỉ số vũ khí: 8 = tia sét (POWER),
    /// 9 = tâm ngắm (ZOOM), 10 = » (SPEED), 11 = 3 viên đạn (AMMO) — biểu tượng trắng viền mực (trừ 0, 7: mực).</summary>
    static Sprite CreateStickerCircle(string file, Color face, Color lip, int icon)
    {
        const int N = 256;
        const float R = 124f, ow = 11f, rin = R - ow, lipH = 16f;
        float c = N * 0.5f;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        var band = new Color(1f, 1f, 1f, 0.45f);
        var bolt = new[] { new Vector2(0.1f, 0.54f), new Vector2(-0.3f, -0.06f), new Vector2(-0.04f, -0.06f),
                           new Vector2(-0.12f, -0.54f), new Vector2(0.3f, 0.08f), new Vector2(0.04f, 0.08f) }
                   .Select(v => v * rin).ToArray();
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = x + 0.5f - c, dy = y + 0.5f - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                var col = Over(new Color(0f, 0f, 0f, 0f), Ink, Cov(d - R));
                col = Over(col, lip, Cov(d - rin));
                float dUp = Mathf.Sqrt(dx * dx + (dy - lipH) * (dy - lipH));
                col = Over(col, face, Cov(Mathf.Max(d - rin, dUp - rin)));             // môi tối = phần đáy còn lại
                float ex = dx / (rin * 0.58f), ey = (dy - rin * 0.62f) / (rin * 0.15f);
                col = Over(col, band, Cov((Mathf.Sqrt(ex * ex + ey * ey) - 1f) * rin * 0.15f) * Cov(d - rin));
                float iy = dy - lipH * 0.35f;                                          // biểu tượng nằm giữa mặt (trên môi)
                float id = Mathf.Sqrt(dx * dx + iy * iy);
                if (icon == 0)
                {
                    float ax = Mathf.Abs(dx), ay = Mathf.Abs(iy), m = Mathf.Max(ax, ay);
                    float ring = Mathf.Abs(id - rin * 0.42f) - rin * 0.055f;
                    float bar = Mathf.Max(Mathf.Min(ax, ay) - rin * 0.05f, Mathf.Max(rin * 0.16f - m, m - rin * 0.62f));
                    float dot = id - rin * 0.08f;
                    col = Over(col, Ink, Cov(Mathf.Min(ring, Mathf.Min(bar, dot))));
                }
                else if (icon == 2)   // mũi tên vòng (chơi lại): cung 300° + đầu mũi tên ở đầu trên, trắng viền mực
                {
                    float rr = rin * 0.4f, hw = rin * 0.1f;
                    float ang = Mathf.Atan2(iy, dx) * Mathf.Rad2Deg;
                    float arc = Mathf.Abs(id - rr) - hw;
                    if (ang > -15f && ang < 45f)   // khe hở bên phải: chỉ còn đầu tròn của 2 mút cung
                    {
                        float a0 = -15f * Mathf.Deg2Rad, a1 = 45f * Mathf.Deg2Rad;
                        float ex0 = dx - rr * Mathf.Cos(a0), ey0 = iy - rr * Mathf.Sin(a0);
                        float ex1 = dx - rr * Mathf.Cos(a1), ey1 = iy - rr * Mathf.Sin(a1);
                        arc = Mathf.Min(Mathf.Sqrt(ex0 * ex0 + ey0 * ey0), Mathf.Sqrt(ex1 * ex1 + ey1 * ey1)) - hw;
                    }
                    float ta = 45f * Mathf.Deg2Rad;
                    var tc = new Vector2(rr * Mathf.Cos(ta), rr * Mathf.Sin(ta));
                    var radial = new Vector2(Mathf.Cos(ta), Mathf.Sin(ta));
                    var tang = new Vector2(Mathf.Sin(ta), -Mathf.Cos(ta));   // chiều kim đồng hồ
                    float tri = SdTri(new Vector2(dx, iy), tc + radial * hw * 2.6f, tc - radial * hw * 2.6f, tc + tang * hw * 3.2f);
                    float sx = Mathf.Min(arc, tri);
                    col = Over(col, Ink, Cov(sx - 8f));
                    col = Over(col, Color.white, Cov(sx));
                }
                else if (icon == 3)   // nhà (về menu): mái tam giác + thân vuông có cửa, trắng viền mực
                {
                    float roof = SdTri(new Vector2(dx, iy), new Vector2(-rin * 0.5f, rin * 0.06f), new Vector2(rin * 0.5f, rin * 0.06f),
                                       new Vector2(0f, rin * 0.5f));
                    float body = SdRoundBox(dx, iy, 0f, -rin * 0.2f, rin * 0.33f, rin * 0.28f, rin * 0.04f);
                    float door = SdRoundBox(dx, iy, 0f, -rin * 0.3f, rin * 0.09f, rin * 0.19f, rin * 0.04f);
                    float sx = Mathf.Min(roof, body);
                    col = Over(col, Ink, Cov(sx - 8f));
                    col = Over(col, Color.white, Cov(Mathf.Max(sx, -door)));
                    col = Over(col, Ink, Cov(door) * Cov(sx - 8f));
                }
                else if (icon == 4)   // mũi tên quay lại (←): thân + đầu tam giác, trắng viền mực
                {
                    float shaft = SdRoundBox(dx, iy, rin * 0.1f, 0f, rin * 0.3f, rin * 0.1f, rin * 0.05f);
                    float head = SdTri(new Vector2(dx, iy), new Vector2(-rin * 0.45f, 0f), new Vector2(-rin * 0.08f, rin * 0.33f),
                                       new Vector2(-rin * 0.08f, -rin * 0.33f));
                    float sx = Mathf.Min(shaft, head);
                    col = Over(col, Ink, Cov(sx - 8f));
                    col = Over(col, Color.white, Cov(sx));
                }
                else if (icon == 7)   // nút bắn: vòng tâm ngắm + chấm giữa + 4 tam giác chụm vào tâm (mực)
                {
                    var p = new Vector2(dx, iy);
                    float ring = Mathf.Abs(id - rin * 0.36f) - rin * 0.055f;
                    float tri = id - rin * 0.09f;
                    for (int k = 0; k < 4; k++)
                    {
                        var u = new Vector2(Mathf.Cos(k * Mathf.PI * 0.5f), Mathf.Sin(k * Mathf.PI * 0.5f));
                        var v = new Vector2(-u.y, u.x);
                        tri = Mathf.Min(tri, SdTri(p, u * rin * 0.76f + v * rin * 0.15f, u * rin * 0.76f - v * rin * 0.15f, u * rin * 0.5f));
                    }
                    col = Over(col, Ink, Cov(Mathf.Min(ring, tri)));
                }
                else if (icon >= 5)
                {
                    var p = new Vector2(dx, iy);
                    float sx;
                    if (icon == 5)        // ✓
                        sx = Mathf.Min(SdSeg(p, new Vector2(-0.36f, 0.02f) * rin, new Vector2(-0.1f, -0.26f) * rin),
                                       SdSeg(p, new Vector2(-0.1f, -0.26f) * rin, new Vector2(0.4f, 0.3f) * rin)) - rin * 0.12f;
                    else if (icon == 6)   // II
                        sx = Mathf.Min(SdRoundBox(dx, iy, -rin * 0.19f, 0f, rin * 0.1f, rin * 0.34f, rin * 0.05f),
                                       SdRoundBox(dx, iy, rin * 0.19f, 0f, rin * 0.1f, rin * 0.34f, rin * 0.05f));
                    else if (icon == 8)   // tia sét
                        sx = SdPoly(p, bolt);
                    else if (icon == 9)   // tâm ngắm
                    {
                        float ax = Mathf.Abs(dx), ay = Mathf.Abs(iy), m = Mathf.Max(ax, ay);
                        sx = Mathf.Min(Mathf.Abs(id - rin * 0.34f) - rin * 0.075f,
                                       Mathf.Max(Mathf.Min(ax, ay) - rin * 0.07f, Mathf.Max(rin * 0.18f - m, m - rin * 0.58f)));
                    }
                    else if (icon == 10)  // »
                    {
                        sx = float.MaxValue;
                        foreach (float cx in new[] { -0.15f, 0.17f })
                        {
                            var tip = new Vector2(cx + 0.13f, 0f) * rin;
                            sx = Mathf.Min(sx, Mathf.Min(SdSeg(p, new Vector2(cx - 0.13f, 0.3f) * rin, tip),
                                                         SdSeg(p, new Vector2(cx - 0.13f, -0.3f) * rin, tip)) - rin * 0.1f);
                        }
                    }
                    else                  // 3 viên đạn
                    {
                        sx = float.MaxValue;
                        foreach (float bx in new[] { -0.26f, 0f, 0.26f })
                        {
                            float body = SdRoundBox(dx, iy, bx * rin, -0.12f * rin, 0.085f * rin, 0.22f * rin, 0.02f * rin);
                            float nose = new Vector2(dx - bx * rin, iy - 0.1f * rin).magnitude - 0.085f * rin;
                            sx = Mathf.Min(sx, Mathf.Min(body, nose));
                        }
                    }
                    col = Over(col, Ink, Cov(sx - 8f));
                    col = Over(col, Color.white, Cov(sx));
                }
                else
                {
                    float u = (dx + iy) * 0.7071f, v = (dx - iy) * 0.7071f;
                    float hw = rin * 0.12f, hl = rin * 0.48f;
                    float sx = Mathf.Min(Mathf.Max(Mathf.Abs(u) - hw, Mathf.Abs(v) - hl), Mathf.Max(Mathf.Abs(v) - hw, Mathf.Abs(u) - hl));
                    col = Over(col, Ink, Cov(sx - 8f));
                    col = Over(col, Color.white, Cov(sx));
                }
                px[y * N + x] = col;
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite($"{UiDir}/{file}.png", tex);
    }

    /// <summary>Khoảng cách có dấu (gần đúng, đủ để khử răng cưa) tới tam giác abc.</summary>
    static float SdTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float s = Mathf.Sign((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
        float E(Vector2 u, Vector2 v)
        {
            var e = (v - u).normalized;
            return -s * (e.x * (p.y - u.y) - e.y * (p.x - u.x));
        }
        return Mathf.Max(E(a, b), Mathf.Max(E(b, c), E(c, a)));
    }

    /// <summary>Khoảng cách tới đoạn thẳng ab (nét bút: trừ đi nửa bề dày).</summary>
    static float SdSeg(Vector2 p, Vector2 a, Vector2 b)
    {
        var e = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, e) / e.sqrMagnitude);
        return (p - a - e * t).magnitude;
    }

    /// <summary>Khoảng cách có dấu tới đa giác (âm = bên trong).</summary>
    static float SdPoly(Vector2 p, Vector2[] pts)
    {
        float d = float.MaxValue;
        bool inside = false;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
        {
            Vector2 a = pts[j], b = pts[i], e = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, e) / e.sqrMagnitude);
            d = Mathf.Min(d, (p - a - e * t).magnitude);
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
        }
        return inside ? -d : d;
    }

    static Vector2[] StarPoints(Vector2 c, float ro, float ri)
    {
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = (90f + 36f * i) * Mathf.Deg2Rad, r = i % 2 == 0 ? ro : ri;
            pts[i] = c + new Vector2(r * Mathf.Cos(a), r * Mathf.Sin(a));
        }
        return pts;
    }

    /// <summary>Ngôi sao sticker 256 px (bảng thắng): viền mực dày, mặt màu, sao nhỏ đậm hơn lệch xuống, vệt sáng góc trên trái.
    /// Bóng cứng = hiệu ứng Shadow trên Image.</summary>
    static Sprite CreateStarSticker(string file, Color face, Color inner, bool shine)
    {
        const int N = 256;
        var c = new Vector2(128f, 124f);
        var outer = StarPoints(c, 118f, 118f * 0.5f);
        var mid = StarPoints(c, 100f, 100f * 0.5f);
        var core = StarPoints(c + new Vector2(0f, -10f), 58f, 58f * 0.5f);
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        var hl = new Color(1f, 1f, 1f, 0.75f);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                var col = Over(new Color(0f, 0f, 0f, 0f), Ink, Cov(SdPoly(p, outer)));
                float dm = SdPoly(p, mid);
                col = Over(col, face, Cov(dm));
                col = Over(col, inner, Cov(SdPoly(p, core)));
                if (shine)
                {
                    float ex = (p.x - 96f) / 20f, ey = (p.y - 160f) / 13f;
                    col = Over(col, hl, Cov((Mathf.Sqrt(ex * ex + ey * ey) - 1f) * 13f) * Cov(dm + 6f));
                }
                px[y * N + x] = col;
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite($"{UiDir}/{file}.png", tex);
    }

    /// <summary>Lấp lánh 4 cánh 64×64 (đường astroid).</summary>
    static bool SparkleShape(float x, float y)
    {
        float u = Mathf.Abs(x - 32f) / 31f, v = Mathf.Abs(y - 32f) / 31f;
        return Mathf.Sqrt(u) + Mathf.Sqrt(v) <= 1f;
    }

    static float SdRoundBox(float px, float py, float cx, float cy, float hx, float hy, float r)
    {
        float qx = Mathf.Abs(px - cx) - (hx - r), qy = Mathf.Abs(py - cy) - (hy - r);
        float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
        return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }

    /// <summary>Nút chữ nhật bo tròn sticker (9-slice, viền 44 px): viền mực, mặt màu, môi tối đáy, dải sáng trên.
    /// band = false + face = lip = Ink → lớp bóng cứng cùng hình.</summary>
    static Sprite CreateStickerPill(string file, Color face, Color lip, bool band = true)
    {
        const int N = 128;
        const float R = 40f, ow = 6f, lipH = 11f, h = N * 0.5f;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        var bandC = new Color(1f, 1f, 1f, 0.45f);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float outer = SdRoundBox(fx, fy, h, h, h, h, R);
                float inner = SdRoundBox(fx, fy, h, h, h - ow, h - ow, R - ow);
                var col = Over(new Color(0f, 0f, 0f, 0f), Ink, Cov(outer));
                col = Over(col, lip, Cov(inner));
                col = Over(col, face, Cov(Mathf.Max(inner, SdRoundBox(fx, fy, h, h + lipH, h - ow, h - ow, R - ow))));
                if (band)
                    col = Over(col, bandC, Cov(SdRoundBox(fx, fy, h, N - ow - 11f, h - ow - 14f, 6f, 6f)) * Cov(inner));
                px[y * N + x] = col;
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite($"{UiDir}/{file}.png", tex, new Vector4(44f, 44f, 44f, 44f));
    }

    /// <summary>Biểu tượng trắng (tô màu bằng Image.color), khử răng cưa bằng lấy mẫu 4×4 mỗi pixel.</summary>
    static Sprite CreateIconSprite(string file, int w, int h, System.Func<float, float, bool> inside)
    {
        const int S = 4;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int n = 0;
                for (int j = 0; j < S; j++)
                    for (int i = 0; i < S; i++)
                        if (inside(x + (i + 0.5f) / S, y + (j + 0.5f) / S)) n++;
                px[y * w + x] = new Color32(255, 255, 255, (byte)(255 * n / (S * S)));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return SaveSprite($"{UiDir}/{file}.png", tex);
    }

    /// <summary>Viên đạn 32×80: vỏ đáy bo + rãnh vành, khe hở, đầu đạn tròn nhọn.</summary>
    static bool BulletShape(float x, float y)
    {
        float dx = Mathf.Abs(x - 16f);
        if (y >= 4f && y <= 50f)
        {
            if (y < 8f && dx > 6f) return (dx - 6f) * (dx - 6f) + (8f - y) * (8f - y) < 16f;
            if (y > 12.5f && y < 15f) return dx < 8f;
            return dx < 10f;
        }
        if (y >= 52.5f && y <= 78f)
        {
            float t = (y - 52.5f) / 25.5f;
            return dx < 9f * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t));
        }
        return false;
    }

    /// <summary>Dải sáng cong sát mép trái (128×640, trắng): lòng mờ, viền sáng — mép phải dùng bản lật.</summary>
    static Sprite CreateEdgeGlowSprite()
    {
        const int W = 128, H = 640;
        const float cx = -60f, cy = H * 0.5f, rx = 150f, ry = 300f;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f - cx) / rx, v = (y + 0.5f - cy) / ry;
                float sd = (Mathf.Sqrt(u * u + v * v) - 1f) * Mathf.Min(rx, ry) * 0.75f;   // ≈ khoảng cách tới viền elip (px)
                float fill = Cov(sd) * Mathf.Lerp(0.16f, 0.34f, Mathf.Clamp01(1f + sd / 60f));   // sáng dần ra viền
                float rim = Cov(Mathf.Abs(sd + 3f) - 2.5f) * 0.6f;
                float a = Mathf.Max(fill, rim) * Mathf.Clamp01(Mathf.Min(y, H - 1 - y) / 40f);
                px[y * W + x] = new Color(0.92f, 0.94f, 0.96f, a);
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite(UiDir + "/EdgeGlow.png", tex);
    }

    /// <summary>Mũi tên đá 40×40 chĩa xuống (về tâm khi xoay): tam giác nhọn, đuôi khoét chữ V.</summary>
    static bool BowTickShape(float x, float y)
    {
        float dx = Mathf.Abs(x - 20f);
        if (y < 3f || y > 36f) return false;
        if (dx > (y - 3f) * 0.42f) return false;          // hai cạnh nhọn về đáy (y = 3)
        return y < 36f - (14f - dx) * 0.75f || dx > 14f;  // khoét chữ V ở đuôi
    }

    /// <summary>Viền tối ấm toàn màn hình (256×256, kéo giãn theo màn hình dọc thành elip): giữa trong suốt, tối dần ra mép.</summary>
    static Sprite CreateBowVignetteSprite()
    {
        const int N = 256;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                float t = Mathf.Clamp01((Mathf.Sqrt(u * u + v * v) - 0.38f) / 0.72f);
                px[y * N + x] = new Color(0.09f, 0.055f, 0.03f, 0.8f * t * t * (3f - 2f * t));
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite(UiDir + "/BowVignette.png", tex);
    }

    /// <summary>Mũi tên tam giác 48×64 chĩa sang trái.</summary>
    static bool EdgeArrowShape(float x, float y) => x > 8f && x < 40f && Mathf.Abs(y - 32f) < (x - 8f) * 0.8f;

    /// <summary>Mũi tên 32×96: mũi đá tam giác, thân mảnh, lông đuôi chữ V.</summary>
    static bool ArrowShape(float x, float y)
    {
        float dx = Mathf.Abs(x - 16f);
        if (y >= 70f && y <= 94f) return dx < 10f * (94f - y) / 24f;
        if (y >= 8f && y < 72f && dx < 2f) return true;
        if (y >= 4f && dx >= 2f && dx <= 9f)
        {
            float low = 4f + (dx - 2f) * 0.9f;
            return y >= low && y <= low + 16f;
        }
        return false;
    }

    static Sprite CreateRingSprite()
    {
        const string path = UiDir + "/Ring.png";
        const int N = 128;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float a = Mathf.Clamp01(1.5f - Mathf.Abs(d - 56f) / 2.5f);   // vành dày ~7 px, mép mềm
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    const string FxDir = "Assets/Art/Effects";

    /// <summary>Tài nguyên cho hiệu ứng nổ đất (ImpactFx): chấm mềm T_SoftDot (bụi, tia đất), M_ImpactDust
    /// (Particles/Unlit, trong suốt), M_ImpactChunk (Particles/Simple Lit, đục — màu lấy từ particle) và mesh cục vụn
    /// low-poly ImpactChunk (bát diện méo, pháp tuyến phẳng).</summary>
    static void CreateImpactFx(ShooterController shooter)
    {
        BeastHunterSetup.EnsureFolder(FxDir);
        // Chấm mềm 64 px: trắng, alpha giảm dần ra mép, mép hơi gợn (bụi không tròn vo)
        const int N = 64;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float ang = Mathf.Atan2(dy, dx);
                float r = Mathf.Sqrt(dx * dx + dy * dy) / (0.92f + 0.06f * Mathf.Sin(ang * 5f) + 0.03f * Mathf.Sin(ang * 9f + 1f));
                float a = Mathf.Clamp01(1f - r);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
            }
        tex.Apply();
        string dotPath = FxDir + "/T_SoftDot.png";
        File.WriteAllBytes(dotPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(dotPath, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(dotPath);
        ti.textureType = TextureImporterType.Default;
        ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.mipmapEnabled = true;
        ti.SaveAndReimport();
        var dot = AssetDatabase.LoadAssetAtPath<Texture2D>(dotPath);

        var dust = Mat("M_ImpactDust", "#FFFFFF", FxDir, "Universal Render Pipeline/Particles/Unlit");
        dust.SetTexture("_BaseMap", dot);
        dust.SetFloat("_Surface", 1f);
        dust.SetFloat("_Blend", 0f);
        dust.SetOverrideTag("RenderType", "Transparent");
        dust.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        dust.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        dust.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        dust.SetInt("_ZWrite", 0);
        dust.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        EditorUtility.SetDirty(dust);

        var chunk = Mat("M_ImpactChunk", "#FFFFFF", FxDir, "Universal Render Pipeline/Particles/Simple Lit");
        chunk.SetFloat("_Surface", 0f);
        EditorUtility.SetDirty(chunk);

        // Cục vụn: bát diện méo (bán kính mỗi đỉnh khác nhau), mỗi mặt 3 đỉnh riêng → pháp tuyến phẳng kiểu low-poly
        var tips = new[]
        {
            new Vector3(0.55f, 0.05f, 0f), new Vector3(-0.47f, -0.04f, 0.03f), new Vector3(0.02f, 0.42f, -0.04f),
            new Vector3(-0.03f, -0.5f, 0.02f), new Vector3(0.04f, 0.03f, 0.6f), new Vector3(-0.02f, -0.02f, -0.45f),
        };
        int[][] faces =
        {
            new[] { 0, 2, 4 }, new[] { 2, 1, 4 }, new[] { 1, 3, 4 }, new[] { 3, 0, 4 },
            new[] { 2, 0, 5 }, new[] { 1, 2, 5 }, new[] { 3, 1, 5 }, new[] { 0, 3, 5 },
        };
        var verts = new List<Vector3>();
        var tris = new List<int>();
        foreach (var f in faces)
        {
            Vector3 a = tips[f[0]], b = tips[f[1]], c = tips[f[2]];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) (b, c) = (c, b);   // mặt quay ra ngoài
            tris.Add(verts.Count); verts.Add(a);
            tris.Add(verts.Count); verts.Add(b);
            tris.Add(verts.Count); verts.Add(c);
        }
        var mesh = new Mesh { name = "ImpactChunk" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        string meshPath = FxDir + "/ImpactChunk.asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);

        shooter.impactDustMaterial = dust;
        shooter.impactChunkMaterial = chunk;
        shooter.impactChunkMesh = mesh;
    }

    static Sprite SaveSprite(string path, Texture2D tex, Vector4 border = default)
    {
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;   // mặc định của project là Multiple → mất viền 9-slice
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.spriteBorder = border;
        ti.textureCompression = TextureImporterCompression.Uncompressed;   // vạch 1–3 px của ống ngắm không bị nhoè
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>Hình chữ nhật bo tròn trắng (9-slice) cho các thẻ HUD.</summary>
    static Sprite CreateRoundSprite()
    {
        const int N = 64;
        const float R = 30f;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float qx = Mathf.Max(Mathf.Abs(x + 0.5f - N * 0.5f) - (N * 0.5f - R), 0f);
                float qy = Mathf.Max(Mathf.Abs(y + 0.5f - N * 0.5f) - (N * 0.5f - R), 0f);
                float a = Mathf.Clamp01(R + 0.5f - Mathf.Sqrt(qx * qx + qy * qy));
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return SaveSprite(UiDir + "/Round.png", tex, new Vector4(31f, 31f, 31f, 31f));
    }

    /// <summary>Biểu tượng dấu chân thú (đệm chính + 4 ngón) màu trắng, tô màu bằng Image.color.</summary>
    static Sprite CreatePawSprite()
    {
        const int N = 128;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color32[N * N];
        var blobs = new[] { (64f, 42f, 31f, 26f, 0f), (25f, 80f, 12f, 16f, 25f), (49f, 101f, 12.5f, 16.5f, 8f),
                            (79f, 101f, 12.5f, 16.5f, -8f), (103f, 80f, 12f, 16f, -25f) };
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float a = 0f;
                foreach (var (cx, cy, rx, ry, rot) in blobs)
                {
                    float r = rot * Mathf.Deg2Rad, dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                    float u = dx * Mathf.Cos(r) - dy * Mathf.Sin(r), v = dx * Mathf.Sin(r) + dy * Mathf.Cos(r);
                    float d = (Mathf.Sqrt(u * u / (rx * rx) + v * v / (ry * ry)) - 1f) * Mathf.Min(rx, ry);
                    a = Mathf.Max(a, Mathf.Clamp01(0.5f - d));
                }
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return SaveSprite(UiDir + "/Paw.png", tex);
    }
}

// BeastHunterHuntSetup.cs — scene săn thú (nhân vật đứng yên, xoay theo tâm ngắm, giữ nút ngắm / thả bắn).
// Menu: Beast Hunter ▸ Setup Hunt Scene  → Assets/Scenes/Hunt.unity (scene DUY NHẤT của game, đầu Build Settings: sảnh = bãi săn
// của màn kế tiếp, giữ nút bắn = vào trận) + dữ liệu vũ khí (BeastHunterWeaponData.cs) + UI (BeastHunterHuntUI.cs).
// Cần chạy SAU Setup Poses (thêm SpineAim + HunterAim vào Hunter.prefab). Tự chạy Setup Animals nếu chưa có prefab thú.
// Bãi săn: hằng Map — Meadow (mặc định, BeastHunterMeadowBuilder: đồng cỏ + cụm cây / đá + rừng nền), BluBluDemo
// (BeastHunterMapBuilder: map dựng sẵn của pack BluBlu), Generated (BeastHunterForestBuilder, bản cũ). Thú: AnimalSpawner + AnimalAI.
// Batchmode quay kiểm tra (KHÔNG thêm -quit, HuntRecorder tự thoát):
//   Unity.exe -batchmode -projectPath "<project>" -executeMethod BeastHunterHuntSetup.Capture -bhHunt -bhWeapon Rifle -bhSeed 1
//   python Tools/make_motion_gif.py Screenshots/motion_hunt_rifle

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

public static partial class BeastHunterHuntSetup
{
    const string ScenePath = "Assets/Scenes/Hunt.unity";
    const string EnvMatDir = "Assets/Art/Environment/Materials";
    const string UiDir = "Assets/Art/UI";
    const string ScopeTexPath = UiDir + "/ScopeOverlay.png";
    const string TracerMatPath = "Assets/Art/Effects/M_Tracer.mat";

    [MenuItem("Beast Hunter/Setup Hunt Scene")]
    public static void Run()
    {
        if (!BeastHunterAnimalSetup.PrefabsUpToDate()) BeastHunterAnimalSetup.Run();   // chưa có / Defs đổi tốc độ
        SetupHunterPrefab();
        RenderWeaponArt(SetupWeaponData(), force: false);   // WeaponDef + ảnh ô / ảnh to của màn WEAPONS (chỉ chụp ảnh còn thiếu)
        BeastHunterAudioSetup.Run();   // Resources/SoundLibrary.asset theo file trong Assets/Audio/SFX
        var scope = CreateScopeSprite();
        var ring = CreateRingSprite();
        CreateScene(scope, ring);
        Debug.Log("[HuntSetup] DONE");
    }

    /// <summary>Batchmode: dựng lại scene rồi vào play mode; HuntRecorder (-bhHunt) quay và tự thoát.</summary>
    public static void Capture()
    {
        Run();
        EditorSceneManager.OpenScene(ScenePath);
        EditorApplication.EnterPlaymode();
    }

    // ------------------------------------------------------------ Prefab
    static void SetupHunterPrefab()
    {
        var root = PrefabUtility.LoadPrefabContents(BeastHunterSetup.PrefabPath);
        var anim = root.GetComponent<Animator>();
        var rig = root.transform.Find("WeaponRig");
        if (rig == null) throw new System.Exception("Hunter.prefab chưa có WeaponRig — chạy Beast Hunter ▸ Setup Poses trước.");

        var t = rig.Find("SpineAim");
        if (t == null) { t = new GameObject("SpineAim").transform; t.SetParent(rig, false); }
        t.SetSiblingIndex(0);   // xoay thân TRƯỚC IK hai tay
        var c = t.GetComponent<SpineAimConstraint>();
        if (c == null) c = t.gameObject.AddComponent<SpineAimConstraint>();
        c.data.spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        c.data.chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        c.data.spineShare = 0.45f;
        c.data.aimRotation = new Vector4(0f, 0f, 0f, 1f);
        c.weight = 1f;

        var aim = root.GetComponent<HunterAim>();
        if (aim == null) aim = root.AddComponent<HunterAim>();
        aim.spineAim = c;

        PrefabUtility.SaveAsPrefabAsset(root, BeastHunterSetup.PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }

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

    // ------------------------------------------------------------ Scene
    static Material Mat(string name, string hex, string dir = EnvMatDir, string shader = "Universal Render Pipeline/Simple Lit")
    {
        BeastHunterSetup.EnsureFolder(dir);
        string path = $"{dir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find(shader);
        ColorUtility.TryParseHtmlString(hex, out var col);
        m.SetColor("_BaseColor", col);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
        EditorUtility.SetDirty(m);
        return m;
    }

    public enum MapStyle
    {
        /// <summary>Đồng cỏ thoáng, vài cụm cây / đá lớn rời nhau giữa bãi, rừng vòng cung làm nền (BeastHunterMeadowBuilder).</summary>
        Meadow,
        /// <summary>Map dựng sẵn của pack BluBlu (Scenes/Demo.unity, BeastHunterMapBuilder) — thợ săn trên bệ ở rìa map.</summary>
        BluBluDemo,
        /// <summary>Bãi sinh bằng code bản cũ (BeastHunterForestBuilder: terrain 400×420 m, rừng dày, nhiều vật che).</summary>
        Generated,
    }

    /// <summary>Bãi săn dùng cho scene Hunt.</summary>
    public const MapStyle Map = MapStyle.Meadow;

    static void CreateScene(Sprite scopeSprite, Sprite ringSprite)
    {
        int animalLayer = BeastHunterAnimalSetup.EnsureLayer(BeastHunterAnimalSetup.AnimalLayerName);
        var sky = new Color(0.66f, 0.8f, 0.9f);
        UnityEngine.SceneManagement.Scene scene;
        CoverPoint[] covers;
        UnityEngine.AI.NavMeshData nav;
        BeastHunterMapBuilder.Result map = null;
        Vector3 hunterPos = Vector3.zero;
        float hunterYaw = 0f;
        if (Map != MapStyle.Generated)
        {
            map = Map == MapStyle.Meadow ? BeastHunterMeadowBuilder.Build(ScenePath, animalLayer)
                                         : BeastHunterMapBuilder.Build(ScenePath, animalLayer);
            scene = map.scene;
            covers = map.covers;
            nav = map.nav;
            hunterPos = map.hunterPos;
            hunterYaw = map.hunterYaw;
        }
        else
        {
            scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = sky;
            RenderSettings.fogStartDistance = 80f;     // thú ở ≤ 120 m vẫn rõ; núi nền ~330 m mờ trong sương
            RenderSettings.fogEndDistance = 430f;
            var sun = Object.FindAnyObjectByType<Light>();
            sun.transform.rotation = Quaternion.Euler(40f, 35f, 0f);
            sun.shadows = LightShadows.Soft;

            // ---- Bãi săn: terrain đồi thoải + rừng + vật che (BeastHunterForestBuilder); thợ săn trên gò, y = 0
            var env = new GameObject("Environment").transform;
            (_, covers) = BeastHunterForestBuilder.Build(env);
            nav = BeastHunterForestBuilder.BakeNavMesh(hunterPos, animalLayer);
        }

        // ---- Nhân vật
        var hunterGo = (GameObject)PrefabUtility.InstantiatePrefab(
            AssetDatabase.LoadAssetAtPath<GameObject>(BeastHunterSetup.PrefabPath), scene);
        hunterGo.name = "Hunter";
        hunterGo.transform.SetPositionAndRotation(hunterPos, Quaternion.Euler(0f, hunterYaw, 0f));
        var weapons = hunterGo.GetComponent<WeaponHandler>();
        var rifle = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/Rifle.prefab").GetComponent<Weapon>();
        var bow = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/Bow.prefab").GetComponent<Weapon>();
        weapons.startWeapon = rifle;

        // ---- NavMesh cho thú (bake sẵn thành asset, nạp lúc chạy)
        var navLoader = new GameObject("NavMesh").AddComponent<NavMeshDataLoader>();
        navLoader.data = nav;

        // ---- Camera + điều khiển
        var cam = Camera.main;
        if (Map == MapStyle.Generated)   // các map khác: giữ skybox + sương của map
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = sky;
        }
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 700f;
        cam.fieldOfView = 55f;

        var game = new GameObject("GameController");
        var shooter = game.AddComponent<ShooterController>();
        shooter.hunter = hunterGo.GetComponent<HunterAim>();
        shooter.weapons = weapons;
        shooter.cam = cam;
        shooter.riflePrefab = rifle;
        shooter.bowPrefab = bow;
        shooter.tracerMaterial = Mat("M_Tracer", "#FFF2B3", "Assets/Art/Effects", "Universal Render Pipeline/Unlit");
        var tracerMat = shooter.tracerMaterial;
        tracerMat.SetFloat("_Surface", 1f);          // Transparent để mờ dần
        tracerMat.SetFloat("_Blend", 0f);
        tracerMat.SetOverrideTag("RenderType", "Transparent");
        tracerMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        tracerMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        tracerMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        tracerMat.SetInt("_ZWrite", 0);
        tracerMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        CreateImpactFx(shooter);

        shooter.killGoal = 5;
        int ignoreShot = (1 << 2) | (1 << 5);   // đạn bỏ qua Ignore Raycast (bệ quan sát), UI
        if (map != null)
        {
            ignoreShot |= 1 << map.foliageLayer;   // đạn bay qua tán lá (tán lá chỉ che tầm nhìn)
            if (map.bushLayer > 0) ignoreShot |= 1 << map.bushLayer;   // và qua bụi cây; gỗ, đá vẫn chặn
            shooter.minPitch = map.minPitch;      // đứng trên bệ: cúi nhìn xuống bãi
            shooter.startLook = map.startLook;
        }
        shooter.hitMask = ~ignoreShot;

        // ---- Thú: xuất hiện sau vật che (chỗ camera không thấy), đi ra bãi, bị bắn thì chạy
        var spawner = game.AddComponent<AnimalSpawner>();
        spawner.shooter = shooter;
        spawner.covers = covers;
        spawner.visionMask = ~((1 << animalLayer) | (1 << 2) | (1 << 5));   // trừ thú, Ignore Raycast, UI
        spawner.species = BeastHunterAnimalSetup.Defs.Select(d => new AnimalSpawner.Species
        {
            prefab = BeastHunterAnimalSetup.LoadPrefab(d.name),
            weight = d.weight,
        }).ToArray();
        if (map != null)
        {
            spawner.minDistance = map.minDistance;
            spawner.maxDistance = map.maxDistance;
            spawner.maxYaw = map.maxYaw;
            spawner.preferredDistance = map.preferred;
            spawner.despawnDistance = map.maxDistance + 45f;   // thú chạy vào rừng (bìa rừng tới ~124 m + 15 m) không bị xoá sớm
            spawner.rangeScale = map.rangeScale;
            spawner.useZoneCenter = true;
            spawner.zoneCenter = map.zoneCenter;
            spawner.useNavAnchor = true;
            spawner.navAnchor = map.navAnchor;
            spawner.clearings = map.clearings ?? new Vector4[0];
        }
        if (map != null && map.layouts != null && map.layouts.Length > 0)   // Meadow: mỗi màn một bố cục giữa bãi
        {
            var hl = navLoader.gameObject.AddComponent<HuntLayouts>();
            hl.spawner = spawner;
            hl.loader = navLoader;
            hl.sharedCovers = map.sharedCovers ?? new CoverPoint[0];
            hl.layouts = map.layouts.Select(l => new HuntLayouts.Layout { root = l.root, nav = l.nav, covers = l.covers }).ToArray();
        }

        // ---- Bẫy khúc gỗ treo (bãi Meadow): màn nào dùng bao nhiêu cái do HuntLevels quyết định, thừa thì ẩn lúc chạy
        shooter.traps = Map == MapStyle.Meadow ? BuildTraps(hunterPos) : new LogTrap[0];

        var canvas = BuildUI(shooter, spawner, scopeSprite, ringSprite);

        // ---- Kiểm tra tự động (chỉ chạy khi có -bhHunt): camera bám theo con thú + bản đồ từ trên cao
        Camera ExtraCam(string name, float fov)
        {
            var c = new GameObject(name).AddComponent<Camera>();
            c.enabled = false;
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = sky;
            c.fieldOfView = fov;
            c.nearClipPlane = 0.1f;
            c.farClipPlane = 700f;
            return c;
        }
        var chase = ExtraCam("Chase", 40f);
        var mapCam = ExtraCam("Map", 60f);
        var rec = new GameObject("HuntRecorder").AddComponent<HuntRecorder>();
        if (map != null)
        {
            rec.mapCenter = map.mapCenter;
            rec.mapHalfSize = map.mapHalfSize;
        }
        mapCam.orthographic = true;
        mapCam.orthographicSize = rec.mapHalfSize;
        mapCam.transform.SetPositionAndRotation(new Vector3(rec.mapCenter.x, hunterPos.y + 150f, rec.mapCenter.z), Quaternion.Euler(90f, 0f, 0f));
        rec.shooter = shooter;
        rec.spawner = spawner;
        rec.cameras = new[] { cam, chase };
        rec.mapCamera = mapCam;
        rec.canvas = canvas;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureBuildOrder();
        AssetDatabase.SaveAssets();
        Debug.Log("[HuntSetup] scene " + ScenePath);
    }

    // ------------------------------------------------------------ Bẫy khúc gỗ treo
    /// <summary>Chỗ đặt bẫy trên bãi Meadow (x, z): trong bãi trống, cạnh đường mòn (bảng TrapSpots của BeastHunterMeadowBuilder).</summary>
    static Vector2[] TrapSpots => BeastHunterMeadowBuilder.TrapSpots;

    /// <summary>
    /// Dựng bẫy bằng khối cơ bản: 2 cột + xà ngang (cao ~5 m), khúc gỗ to (Ø 0.64 m, dài 3.6 m) treo ngang ở 3.3 m bằng 1 dây đỏ
    /// + 2 dây chẽ, mảnh vải đỏ ở nút dây (dễ thấy qua ống ngắm), ụ cỏ non bên dưới làm mồi. Trục X của bẫy vuông góc hướng
    /// nhìn từ bệ (thấy khúc gỗ nằm ngang). Collider dây to hơn sợi dây (bắn trúng dễ); cột chặn NavMesh (carve).
    /// </summary>
    static LogTrap[] BuildTraps(Vector3 hunterPos)
    {
        var terrain = Object.FindAnyObjectByType<Terrain>();
        var root = new GameObject("Traps").transform;
        var wood = Mat("M_TrapWood", "#6E4A2C");
        var logMat = Mat("M_TrapLog", "#96673B");
        var endMat = Mat("M_TrapLogEnd", "#DDB77F");
        var ropeMat = Mat("M_TrapRope", "#C2452E");
        var flagMat = Mat("M_TrapFlag", "#EE5A2E");
        var baitMat = Mat("M_TrapBait", "#A6D85E");
        var list = new List<LogTrap>();
        int count = Mathf.Min(TrapSpots.Length, HuntLevels.All.Max(l => l.traps));   // chỉ dựng số bẫy màn nhiều nhất cần (Hổ Chúa: 1)
        for (int i = 0; i < count; i++)
        {
            var pos = new Vector3(TrapSpots[i].x, 0f, TrapSpots[i].y);
            pos.y = terrain != null ? terrain.SampleHeight(pos) + terrain.transform.position.y : 0f;
            var fwd = pos - hunterPos;
            fwd.y = 0f;
            var go = new GameObject($"LogTrap_{i + 1}");
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd.normalized));
            var t = go.transform;

            GameObject Part(string name, PrimitiveType type, Transform parent, Vector3 lpos, float rotZ, Vector3 scale, Material m, bool collider)
            {
                var p = GameObject.CreatePrimitive(type);
                p.name = name;
                p.transform.SetParent(parent, false);
                p.transform.localPosition = lpos;
                p.transform.localRotation = Quaternion.Euler(0f, 0f, rotZ);
                p.transform.localScale = scale;
                p.GetComponent<MeshRenderer>().sharedMaterial = m;
                if (!collider) Object.DestroyImmediate(p.GetComponent<Collider>());
                return p;
            }
            // Khung: 2 cột cắm đất + xà ngang
            foreach (float x in new[] { -2.25f, 2.25f })
            {
                var post = Part("Post", PrimitiveType.Cylinder, t, new Vector3(x, 2.5f, 0f), 0f, new Vector3(0.26f, 2.6f, 0.26f), wood, true);
                var ob = post.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                ob.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
                ob.carving = true;
                ob.carveOnlyStationary = true;
            }
            Part("Crossbar", PrimitiveType.Cylinder, t, new Vector3(0f, 4.95f, 0f), 90f, new Vector3(0.22f, 2.55f, 0.22f), wood, true);
            // Dây treo (ẩn khi đứt): dây chính + nút + 2 dây chẽ xuống 2 đầu khúc gỗ + mảnh vải đỏ phía thợ săn
            var rope = new GameObject("TrapRope");
            rope.transform.SetParent(t, false);
            Part("Rope", PrimitiveType.Cylinder, rope.transform, new Vector3(0f, 4.4f, 0f), 0f, new Vector3(0.09f, 0.45f, 0.09f), ropeMat, false);
            Part("Knot", PrimitiveType.Sphere, rope.transform, new Vector3(0f, 3.95f, 0f), 0f, Vector3.one * 0.17f, ropeMat, false);
            foreach (float sx in new[] { -1f, 1f })
            {
                float dx = 1.15f * sx, dy = -0.35f;
                Part("Bridle", PrimitiveType.Cylinder, rope.transform, new Vector3(dx * 0.5f, 3.95f + dy * 0.5f, 0f),
                     Mathf.Atan2(-dx, dy) * Mathf.Rad2Deg, new Vector3(0.07f, Mathf.Sqrt(dx * dx + dy * dy) * 0.5f, 0.07f), ropeMat, false);
            }
            Part("Flag", PrimitiveType.Cube, rope.transform, new Vector3(0f, 4.25f, -0.07f), 8f, new Vector3(0.36f, 0.44f, 0.02f), flagMat, false);
            var rc = rope.AddComponent<CapsuleCollider>();
            rc.direction = 1;
            rc.center = new Vector3(0f, 4.3f, 0f);
            rc.radius = 0.3f;
            rc.height = 1.5f;
            // Khúc gỗ: trục dọc theo X của bẫy, 2 mặt cắt sáng màu ở 2 đầu
            var log = new GameObject("Log").transform;
            log.SetParent(t, false);
            log.localPosition = new Vector3(0f, 3.3f, 0f);
            Part("Trunk", PrimitiveType.Cylinder, log, Vector3.zero, 90f, new Vector3(0.64f, 1.8f, 0.64f), logMat, true);
            foreach (float x in new[] { -1.805f, 1.805f })
                Part("End", PrimitiveType.Cylinder, log, new Vector3(x, 0f, 0f), 90f, new Vector3(0.56f, 0.01f, 0.56f), endMat, false);
            // Mồi: ụ cỏ non dưới khúc gỗ
            var bait = Part("BaitGrass", PrimitiveType.Sphere, t, new Vector3(0f, 0.02f, 0f), 0f, new Vector3(1.7f, 0.32f, 1.1f), baitMat, false);
            foreach (var (bx, bz, bs) in new[] { (-0.75f, 0.25f, 0.55f), (0.7f, -0.2f, 0.6f), (0.1f, 0.4f, 0.5f) })
                Part("Tuft", PrimitiveType.Sphere, bait.transform, new Vector3(bx / 1.7f, 0.5f, bz / 1.1f), 0f,
                     new Vector3(bs / 1.7f, bs * 0.5f / 0.32f, bs / 1.1f), baitMat, false);

            var trap = go.AddComponent<LogTrap>();
            trap.log = log;
            trap.rope = rope;
            trap.ropeCollider = rc;
            trap.bait = bait.transform;
            trap.logRadius = 0.32f;
            list.Add(trap);
        }
        Debug.Log($"[HuntSetup] {list.Count} bẫy khúc gỗ: {string.Join(", ", list.Select(x => x.transform.position.ToString("F1")))}");
        return list.ToArray();
    }

    /// <summary>Ngôi sao 5 cánh 128×128 (bảng thắng).</summary>
    static bool StarShape(float x, float y)
    {
        const float cx = 64f, cy = 61f, ro = 60f, ri = 25f;
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = (90f + 36f * i) * Mathf.Deg2Rad, r = i % 2 == 0 ? ro : ri;
            pts[i] = new Vector2(cx + r * Mathf.Cos(a), cy + r * Mathf.Sin(a));
        }
        bool inside = false;
        for (int i = 0, j = 9; i < 10; j = i++)
            if ((pts[i].y > y) != (pts[j].y > y) &&
                x < (pts[j].x - pts[i].x) * (y - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x)
                inside = !inside;
        return inside;
    }

    /// <summary>Ghim vị trí 72×96: đầu tròn, nhọn dần xuống mũi ở đáy (chỉ vào con thú bị thương).</summary>
    static bool PinShape(float x, float y)
    {
        float dx = x - 36f, dy = y - 62f;
        if (dx * dx + dy * dy <= 31f * 31f) return true;
        return y >= 3f && y <= 62f && Mathf.Abs(dx) <= (y - 3f) * 0.47f;
    }

    /// <summary>Mũi tên tam giác 40×40 chĩa sang phải (HuntHud xoay theo hướng con thú khi ghim bám mép màn hình).</summary>
    static bool PinArrowShape(float x, float y) => x > 6f && x < 36f && Mathf.Abs(y - 20f) < (36f - x) * 0.6f;

    /// <summary>Trái tim 96×96 (dấu thú non — đừng bắn).</summary>
    static bool HeartShape(float x, float y)
    {
        float u = (x - 48f) / 34f, v = (y - 44f) / 34f;
        float a = u * u + v * v - 1f;
        return a * a * a - u * u * v * v * v <= 0f;
    }

}

// BeastHunterHuntUI.cs — UI của scene Hunt (partial của BeastHunterHuntSetup, dựng trong menu Setup Hunt Scene).
// Bố cục theo Johnny Trigger - Sniper Game, ưu tiên tối giản; hình vẽ riêng kiểu Sticker (viền mực #3B2414, bóng cứng; màu theo
// vai trò: vàng = hành động chính, xanh dương = phụ, đỏ = huỷ, xanh lá = vũ khí / đang chọn). Canvas dọc 1080×1920.
//  - SẢNH (trước khi vào trận): thẻ LEVEL N trên cùng (ô dấu chân ×N + luật của màn), nút WEAPONS xanh lá dính mép trái,
//    nút bắn vàng giữa dưới — giữ nút = vào trận luôn.
//  - TRONG TRẬN: nút II góc trên trái, ô dấu chân + "đã hạ/cần hạ" trên giữa, thanh máu Hổ Chúa ngay dưới; tâm ngắm nhỏ.
//    Ống ngắm: ngoài vòng không tối; băng đạn (+N dự trữ) trên vòng kính; tab X đỏ dính mép trái ngang nút bắn.
//  - Màn WEAPONS (WeaponsScreen), bảng tạm dừng, kết quả (LEVEL N / COMPLETED + sao + NEXT; LEVEL N / FAILED + lý do +
//    TRY AGAIN), kill cam (chỉ chớp sáng + chạm để bỏ qua: không dải đen, không chữ).
// Mọi sprite vẽ bằng code → Assets/Art/UI (sửa tay sẽ bị ghi đè khi chạy lại Setup Hunt Scene).

using BeastHunter.Animals;
using BeastHunter.Game;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static partial class BeastHunterHuntSetup
{
    static Font UIFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    static Sprite Knob => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
    const float FireButtonSize = 280f;   // nút bắn (đơn vị canvas 1080×1920)
    const float FireButtonY = 245f;      // tâm nút cách đáy màn hình
    /// <summary>Tab X huỷ ngắm: dính mép trái, ngang nút bắn (tâm cách mép 60 → ~1/4 tab nằm ngoài màn hình).</summary>
    static readonly Vector2 CancelTabPos = new Vector2(60f, FireButtonY), CancelTabSize = new Vector2(250f, 160f);
    static readonly Color StickerGreen = HexC("#5BCB4A"), StickerGreenLip = HexC("#3E9E33");
    static readonly Color StatOrange = HexC("#FF9F2E"), StatOrangeLip = HexC("#D9771A");

    // ------------------------------------------------------------ Hàm dựng UI
    static RectTransform Rect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Vector2? pivot = null)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = aMin;
        rt.anchorMax = aMax;
        rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    static Image Img(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color color,
                     Sprite sprite = null, bool raycast = false, Vector2? pivot = null)
    {
        var img = Rect(name, parent, aMin, aMax, pos, size, pivot).gameObject.AddComponent<Image>();
        img.color = color;
        img.sprite = sprite;
        img.raycastTarget = raycast;
        return img;
    }

    static Text Label(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, string text, int fontSize)
    {
        var t = Rect(name, parent, anchor, anchor, pos, size).gameObject.AddComponent<Text>();
        t.font = UIFont;
        t.text = text;
        t.fontSize = fontSize;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Color.white;
        t.raycastTarget = false;
        var o = t.gameObject.AddComponent<Outline>();   // chữ trắng viền mực (kiểu sticker)
        o.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.9f);
        o.effectDistance = new Vector2(3f, -3f);
        return t;
    }

    /// <summary>Chữ đậm IN HOA trắng, viền mực dày 4 px.</summary>
    static Text BoldLabel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, string text, int fontSize)
    {
        var t = Label(name, parent, anchor, pos, size, text, fontSize);
        t.fontStyle = FontStyle.Bold;
        var o = t.GetComponent<Outline>();
        o.effectColor = Ink;
        o.effectDistance = new Vector2(4f, -4f);
        return t;
    }

    /// <summary>Thẻ HUD kiểu sticker: sprite 9-slice có viền mực + môi + dải sáng, bóng cứng màu mực thẳng xuống (hiệu ứng Shadow).</summary>
    static void Stickerize(Image img, Sprite face, float shadow, float alpha)
    {
        img.sprite = face;
        img.type = Image.Type.Sliced;
        img.color = new Color(1f, 1f, 1f, alpha);
        var s = img.gameObject.AddComponent<Shadow>();
        s.effectColor = Ink;
        s.effectDistance = new Vector2(0f, -shadow);
    }

    /// <summary>Chữ tiêu đề to: viền mực dày + bóng cứng (kiểu sticker).</summary>
    static void BigTitle(Text t, Color color)
    {
        t.fontStyle = FontStyle.Bold;
        t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        var o = t.GetComponent<Outline>();
        o.effectColor = Ink;
        o.effectDistance = new Vector2(7f, -7f);
        var o2 = t.gameObject.AddComponent<Outline>();
        o2.effectColor = Ink;
        o2.effectDistance = new Vector2(-7f, 7f);
        var sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = Ink;
        sh.effectDistance = new Vector2(0f, -14f);
    }

    /// <summary>Viền mực cho biểu tượng / thanh (hiệu ứng Outline).</summary>
    static void InkOutline(Graphic g, float width = 4f)
    {
        var o = g.gameObject.AddComponent<Outline>();
        o.effectColor = Ink;
        o.effectDistance = new Vector2(width, -width);
    }

    /// <summary>Nút tròn sticker (biểu tượng): bóng mực + mặt, StickerPress lún khi chạm.</summary>
    static Button MakeRoundButton(string name, Transform parent, Vector2 pos, float size, Sprite face, Vector2? anchor = null)
    {
        var c = new Vector2(0.5f, 0.5f);
        var a = anchor ?? c;
        var root = Img(name, parent, a, a, pos, new Vector2(size, size), new Color(1f, 1f, 1f, 0f), Knob, raycast: true);
        Img("Shadow", root.transform, c, c, new Vector2(0f, -StickerLift), Vector2.one * (size * 0.97f), Ink, Knob);
        var f = Img("Face", root.transform, c, c, Vector2.zero, new Vector2(size, size), Color.white, face);
        var b = root.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.targetGraphic = f;
        var press = root.gameObject.AddComponent<StickerPress>();
        press.face = f.rectTransform;
        press.lift = StickerLift;
        return b;
    }

    /// <summary>Nút chữ kiểu sticker: lớp Shadow (mực, lệch xuống <see cref="StickerLift"/>) + Face; chữ trắng viền mực + bóng cứng.
    /// StickerPress: chạm thì mặt lún xuống bằng bóng, <paramref name="pulse"/> = nút chính "thở" nhẹ.</summary>
    static Button MakeButton(string name, Transform parent, Vector2 pos, Vector2 size, string text, Sprite face, Sprite shadow, bool pulse,
                             Vector2? anchor = null)
    {
        var c = new Vector2(0.5f, 0.5f);
        var a = anchor ?? c;
        var root = Img(name, parent, a, a, pos, size, new Color(1f, 1f, 1f, 0f), shadow, raycast: true);
        root.type = Image.Type.Sliced;
        Img("Shadow", root.transform, c, c, new Vector2(0f, -StickerLift), size, Color.white, shadow).type = Image.Type.Sliced;
        var f = Img("Face", root.transform, c, c, Vector2.zero, size, Color.white, face);
        f.type = Image.Type.Sliced;
        var label = Label("Text", f.transform, c, new Vector2(0f, 5f), size, text, 58);
        label.fontStyle = FontStyle.Bold;
        var o = label.GetComponent<Outline>();
        o.effectColor = Ink;
        o.effectDistance = new Vector2(4f, -4f);
        var sh = label.gameObject.AddComponent<Shadow>();
        sh.effectColor = Ink;
        sh.effectDistance = new Vector2(0f, -7f);
        var b = root.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.targetGraphic = f;
        var press = root.gameObject.AddComponent<StickerPress>();
        press.face = f.rectTransform;
        press.lift = StickerLift;
        press.pulse = pulse;
        return b;
    }

    /// <summary>Gạch ngang có viên đạn nằm giữa (giữa LEVEL N và COMPLETED / FAILED).</summary>
    static RectTransform Divider(Transform parent, Vector2 pos, Color color, Sprite bullet)
    {
        var c = new Vector2(0.5f, 0.5f);
        var d = Rect("Divider", parent, c, c, pos, new Vector2(660f, 80f));
        foreach (float s in new[] { -1f, 1f })
            InkOutline(Img("Bar", d, c, c, new Vector2(s * 195f, 0f), new Vector2(250f, 14f), color));
        var b = Img("Bullet", d, c, c, Vector2.zero, new Vector2(32f, 80f), color, bullet);
        b.rectTransform.localEulerAngles = new Vector3(0f, 0f, -90f);
        InkOutline(b);
        return d;
    }

    // ------------------------------------------------------------ Hình vẽ bằng code
    /// <summary>Ổ khoá 64×80: quai tròn + thân bo góc có lỗ khoá (trắng, tô màu bằng Image.color).</summary>
    static bool LockShape(float x, float y)
    {
        float dx = x - 32f;
        float body = SdRoundBox(x, y, 32f, 23f, 28f, 23f, 7f);
        float hole = Mathf.Sqrt(dx * dx + (y - 26f) * (y - 26f)) - 6f;
        float slot = SdRoundBox(x, y, 32f, 16f, 2.6f, 8f, 2.5f);
        if (body <= 0f) return Mathf.Min(hole, slot) > 0f;
        if (y < 40f) return false;
        float d = Mathf.Sqrt(dx * dx + (y - 50f) * (y - 50f));
        return d <= 22f && d >= 13f && y >= 44f || (Mathf.Abs(dx) >= 13f && Mathf.Abs(dx) <= 22f && y >= 40f && y <= 50f);
    }

    /// <summary>Dấu X 64×64 (tab huỷ ngắm).</summary>
    static bool XShape(float x, float y)
    {
        float dx = x - 32f, dy = y - 32f;
        float u = (dx + dy) * 0.7071f, v = (dx - dy) * 0.7071f;
        return Mathf.Abs(u) < 7.5f && Mathf.Abs(v) < 26f || Mathf.Abs(v) < 7.5f && Mathf.Abs(u) < 26f;
    }

    /// <summary>Vòng mờ 4 mũi tên (256 px) thay mặt nút bắn khi đang vuốt xoay tầm nhìn: vòng trắng + 4 mũi tên chĩa ra, viền mực nhạt.</summary>
    static Sprite CreateFireGhostSprite()
    {
        const int N = 256;
        float c = N * 0.5f;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        var ink = new Color(Ink.r, Ink.g, Ink.b, 0.55f);
        var white = new Color(1f, 1f, 1f, 0.9f);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                var p = new Vector2(x + 0.5f - c, y + 0.5f - c);
                float sx = Mathf.Abs(p.magnitude - 78f) - 6f;
                for (int k = 0; k < 4; k++)
                {
                    var u = new Vector2(Mathf.Cos(k * Mathf.PI * 0.5f), Mathf.Sin(k * Mathf.PI * 0.5f));
                    var v = new Vector2(-u.y, u.x);
                    sx = Mathf.Min(sx, SdTri(p, u * 94f + v * 21f, u * 94f - v * 21f, u * 121f));
                }
                var col = Over(new Color(0f, 0f, 0f, 0f), ink, Cov(sx - 5f));
                px[y * N + x] = Over(col, white, Cov(sx));
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite(UiDir + "/FireGhost.png", tex);
    }

    /// <summary>Đầu ngón tay mẫu của hướng dẫn: chấm trắng viền mực + vòng sáng mờ quanh (256 px).</summary>
    static Sprite CreateTouchSprite()
    {
        const int N = 256;
        float c = N * 0.5f;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        var ring = new Color(1f, 1f, 1f, 0.55f);
        var ringInk = new Color(Ink.r, Ink.g, Ink.b, 0.35f);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = new Vector2(x + 0.5f - c, y + 0.5f - c).magnitude;
                float sRing = Mathf.Abs(r - 96f) - 6f;
                var col = Over(new Color(0f, 0f, 0f, 0f), ringInk, Cov(sRing - 4f));
                col = Over(col, ring, Cov(sRing));
                float sDot = r - 50f;
                col = Over(col, Ink, Cov(sDot - 9f));
                col = Over(col, Color.white, Cov(sDot));
                px[y * N + x] = col;
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite(UiDir + "/TouchDot.png", tex);
    }

    /// <summary>Nền màn WEAPONS (128×256, kéo giãn toàn màn hình): xám xanh sáng dần lên trên + quầng sáng sau ảnh vũ khí.</summary>
    static Sprite CreateWeaponsBackdropSprite()
    {
        const int W = 128, H = 256;
        var top = HexC("#EEF4F9");
        var bottom = HexC("#A9BED3");
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float t = (y + 0.5f) / H;
                var col = Color.Lerp(bottom, top, Mathf.SmoothStep(0f, 1f, t));
                float u = ((x + 0.5f) / W - 0.5f) / 0.48f, v = (t - 0.755f) / 0.14f;
                float g = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                col = Color.Lerp(col, Color.white, 0.6f * g * g * (3f - 2f * g));
                col.a = 1f;
                px[y * W + x] = col;
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite(UiDir + "/WeaponsBackdrop.png", tex);
    }

    /// <summary>Mũi nhọn 64×40 chĩa xuống dưới tab đang mở (viền mực; mép trên nằm khuất dưới tab).</summary>
    static Sprite CreateNotchSprite(string file, Color face)
    {
        const int W = 64, H = 40;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float sd = SdTri(new Vector2(x + 0.5f, y + 0.5f), new Vector2(9f, 46f), new Vector2(55f, 46f), new Vector2(32f, 8f));
                var col = Over(new Color(0f, 0f, 0f, 0f), Ink, Cov(sd - 5f));
                px[y * W + x] = Over(col, face, Cov(sd));
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite($"{UiDir}/{file}.png", tex);
    }

    /// <summary>Ô trống 9-slice (viền 44 px): lòng mờ + nét viền mờ (trên nền xanh của màn WEAPONS).</summary>
    static Sprite CreateOutlinePill(string file, Color fill, Color line, float width)
    {
        const int N = 128;
        const float R = 40f, h = N * 0.5f;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float sd = SdRoundBox(x + 0.5f, y + 0.5f, h, h, h - 3f, h - 3f, R - 3f);
                var col = Over(new Color(0f, 0f, 0f, 0f), fill, Cov(sd));
                px[y * N + x] = Over(col, line, Cov(sd) * (1f - Cov(sd + width)));
            }
        tex.SetPixels(px);
        tex.Apply();
        return SaveSprite($"{UiDir}/{file}.png", tex, new Vector4(44f, 44f, 44f, 44f));
    }

    // ------------------------------------------------------------ Canvas
    static Canvas BuildUI(ShooterController shooter, AnimalSpawner spawner, Sprite scopeSprite, Sprite ringSprite)
    {
        var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var hudGroup = canvasGo.AddComponent<CanvasGroup>();   // kill cam ẩn cả HUD
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);   // game dọc
        scaler.matchWidthOrHeight = 0.5f;
        var root = canvasGo.transform;
        Vector2 Z = Vector2.zero, One = Vector2.one, C = new Vector2(0.5f, 0.5f);
        Vector2 Top = new Vector2(0.5f, 1f), Bot = new Vector2(0.5f, 0f), TopLeft = new Vector2(0f, 1f), Left = new Vector2(0f, 0.5f);
        var clear = new Color(1f, 1f, 1f, 0f);

        // ---- Sprite dùng chung
        var round = CreateRoundSprite();
        var paw = CreatePawSprite();
        var heart = CreateIconSprite("Heart", 96, 96, HeartShape);
        var bullet = CreateIconSprite("AmmoBullet", 32, 80, BulletShape);
        var arrowIcon = CreateIconSprite("AmmoArrow", 32, 96, ArrowShape);
        var lockIcon = CreateIconSprite("Lock", 64, 80, LockShape);
        var iconX = CreateIconSprite("IconX", 64, 64, XShape);
        var cardDark = CreateStickerPill("CardDark", HexC("#6B4A33"), HexC("#4E3424"));
        var cardBone = CreateStickerPill("CardBone", HexC("#FAF2E0"), HexC("#DECDAA"));
        var tileBlue = CreateStickerPill("TileBlue", HexC("#8FD3FF"), HexC("#5DAEE6"));
        var btnShadow = CreateStickerPill("BtnShadow", Ink, Ink, band: false);
        var btnYellow = CreateStickerPill("BtnYellow", StickerYellow, StickerYellowLip);
        var btnGreen = CreateStickerPill("BtnGreen", StickerGreen, StickerGreenLip);
        var chipRed = CreateStickerPill("ChipRed", StickerRed, StickerRedLip);
        var homeSprite = CreateStickerCircle("HomeButton", StickerBlue, StickerBlueLip, 3);

        // ==================== Dưới cùng: vùng kéo toàn màn hình (vuốt = xoay tầm nhìn; ở sảnh cũng xem quanh được)
        var pad = Img("AimPad", root, Z, One, Z, Z, new Color(0f, 0f, 0f, 0f), raycast: true);
        pad.gameObject.AddComponent<AimPad>().shooter = shooter;

        // ==================== Khung ngắm cung (giữ nút kéo dây): viền tối ấm, vòng lực kéo, 4 mũi tên đá chụm vào tâm, chấm giữa,
        // khoảng cách. BowSightUI hiện theo mức zoom cung, tô màu theo thứ dưới tâm
        var bowRt = Rect("BowSight", root, Z, One, Z, Z);
        var bowGroup = bowRt.gameObject.AddComponent<CanvasGroup>();
        bowGroup.alpha = 0f;
        bowGroup.blocksRaycasts = false;
        bowGroup.interactable = false;
        Img("Vignette", bowRt, Z, One, Z, Z, Color.white, CreateBowVignetteSprite());
        var reticle = Rect("Reticle", bowRt, C, C, Z, new Vector2(320f, 320f));
        Img("TrackShadow", reticle, C, C, Z, new Vector2(174f, 174f), new Color(0.1f, 0.06f, 0.03f, 0.35f), ringSprite);
        var track = Img("Track", reticle, C, C, Z, new Vector2(168f, 168f), new Color(1f, 1f, 1f, 0.3f), ringSprite);
        var arc = Img("DrawArc", reticle, C, C, Z, new Vector2(168f, 168f), Color.white, ringSprite);
        arc.type = Image.Type.Filled;
        arc.fillMethod = Image.FillMethod.Radial360;
        arc.fillOrigin = (int)Image.Origin360.Top;
        arc.fillClockwise = true;
        arc.fillAmount = 0f;
        var tickSprite = CreateIconSprite("BowTick", 40, 40, BowTickShape);
        var ticks = new RectTransform[4];
        var tickImages = new Image[4];
        for (int i = 0; i < 4; i++)
        {
            var t = Rect($"Tick{i}", reticle, C, C, Z, new Vector2(34f, 34f));
            var tImg = Img("Img", t, C, C, Z, new Vector2(34f, 34f), Color.white, tickSprite);
            var o = tImg.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.12f, 0.07f, 0.04f, 0.7f);
            o.effectDistance = new Vector2(2f, -2f);
            ticks[i] = t;
            tickImages[i] = tImg;
        }
        var bowDot = Img("Dot", reticle, C, C, Z, new Vector2(12f, 12f), Color.white, Knob);
        bowDot.gameObject.AddComponent<Outline>().effectColor = new Color(0.12f, 0.07f, 0.04f, 0.6f);
        var bowDist = Label("Distance", reticle, C, new Vector2(0f, -128f), new Vector2(240f, 50f), "", 36);
        bowDist.fontStyle = FontStyle.Bold;
        var bowSight = bowRt.gameObject.AddComponent<BowSightUI>();
        bowSight.shooter = shooter;
        bowSight.group = bowGroup;
        bowSight.reticle = reticle;
        bowSight.track = track;
        bowSight.drawArc = arc;
        bowSight.dot = bowDot;
        bowSight.ticks = ticks;
        bowSight.tickImages = tickImages;
        bowSight.distance = bowDist;

        // ==================== Ống ngắm: chỉ vòng kính giữa màn hình (ngoài vòng thấy cảnh rõ — không dải tối)
        var scopeRt = Rect("ScopeOverlay", root, Z, One, Z, Z);
        var so = scopeRt.gameObject.AddComponent<ScopeOverlayUI>();
        so.group = scopeRt.gameObject.AddComponent<CanvasGroup>();
        so.group.blocksRaycasts = false;
        so.scope = Img("Scope", scopeRt, C, C, Z, new Vector2(990, 990), Color.white, scopeSprite).rectTransform;
        scopeRt.gameObject.SetActive(false);

        // ==================== HUD trong trận (HuntHud.gameHud: hiện dần khi vào trận, ẩn khi bảng kết quả hiện)
        var gameRt = Rect("GameHud", root, Z, One, Z, Z);
        var gameHud = gameRt.gameObject.AddComponent<CanvasGroup>();
        gameHud.alpha = 0f;
        gameHud.blocksRaycasts = gameHud.interactable = false;

        // Tâm ngắm giữa màn hình (dấu cộng: vạch 8 px — bản đầu 5 px bị chê mỏng; to hơn bản trước 30%: vạch dài 26, cách tâm 27)
        var cross = Rect("Crosshair", gameRt, C, C, Z, new Vector2(100f, 100f));
        var white = new Color(1f, 1f, 1f, 0.9f);
        foreach (var (p, s) in new[] { (new Vector2(0, 27), new Vector2(8, 26)), (new Vector2(0, -27), new Vector2(8, 26)),
                                       (new Vector2(27, 0), new Vector2(26, 8)), (new Vector2(-27, 0), new Vector2(26, 8)),
                                       (Z, new Vector2(9, 9)) })
            Img("Bar", cross, C, C, p, s, white).gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.5f);
        var crossGroup = cross.gameObject.AddComponent<CanvasGroup>();   // BowSightUI làm mờ khi khung ngắm cung hiện
        crossGroup.blocksRaycasts = false;
        bowSight.crosshair = crossGroup;

        // Tim xanh trên đầu thú non (HuntHud đặt vị trí theo con thú): viền nâu + tim xanh + DON'T SHOOT
        var markers = new RectTransform[3];
        for (int i = 0; i < markers.Length; i++)
        {
            var m = Rect("BabyMarker", gameRt, C, C, Z, new Vector2(80f, 80f));
            Img("Outline", m, C, C, Z, new Vector2(84f, 84f), new Color(0.12f, 0.2f, 0.08f, 0.9f), heart);
            Img("Heart", m, C, C, new Vector2(0f, 2f), new Vector2(66f, 66f), new Color(0.45f, 0.9f, 0.35f), heart);
            Label("Text", m, C, new Vector2(0f, -54f), new Vector2(220f, 40f), "DON'T SHOOT", 26).fontStyle = FontStyle.Bold;
            m.gameObject.SetActive(false);
            markers[i] = m;
        }

        // Ghim đỏ trên thú bị thương / thú săn mồi: ghim đỏ đất viền nâu + dấu chân ngà, thanh máu dưới chân ghim; ra ngoài màn
        // hình thì HuntHud cho bám mép + mũi tên chỉ hướng. Đáy ghim (pivot) chỉ vào đầu con thú
        var pinSprite = CreateIconSprite("Pin", 72, 96, PinShape);
        var pinArrowSprite = CreateIconSprite("PinArrow", 40, 40, PinArrowShape);
        var pins = new RectTransform[4];
        var pinFills = new RectTransform[4];
        var pinArrows = new RectTransform[4];
        for (int i = 0; i < pins.Length; i++)
        {
            var m = Rect("WoundPin", gameRt, C, C, Z, new Vector2(64f, 85f), new Vector2(0.5f, 0f));
            Img("Outline", m, C, C, new Vector2(0f, -2.3f), new Vector2(76f, 101f), new Color(0.17f, 0.09f, 0.05f, 0.92f), pinSprite);
            Img("Pin", m, C, C, Z, new Vector2(64f, 85f), new Color(0.88f, 0.29f, 0.17f), pinSprite);
            Img("Paw", m, C, C, new Vector2(0f, 12f), new Vector2(36f, 36f), new Color(0.98f, 0.94f, 0.86f), paw);
            var bar = Img("Health", m, C, C, new Vector2(0f, -54f), new Vector2(74f, 14f), new Color(0.12f, 0.07f, 0.04f, 0.85f));
            bar.gameObject.AddComponent<Outline>().effectColor = new Color(0.98f, 0.94f, 0.86f, 0.5f);
            var fill = Img("Fill", bar.transform, Z, One, Z, new Vector2(-4f, -4f), new Color(1f, 0.45f, 0.26f), pivot: new Vector2(0f, 0.5f));
            var arrow = Img("Arrow", m, C, C, Z, new Vector2(40f, 40f), new Color(0.88f, 0.29f, 0.17f), pinArrowSprite);
            arrow.gameObject.AddComponent<Outline>().effectColor = new Color(0.17f, 0.09f, 0.05f, 0.9f);
            arrow.gameObject.SetActive(false);
            m.gameObject.SetActive(false);
            pins[i] = m;
            pinFills[i] = fill.rectTransform;
            pinArrows[i] = arrow.rectTransform;
        }

        // Dấu trúng: 4 vạch chéo quanh chỗ đạn / tên trúng thú (HuntHud đặt theo điểm trúng, bung ra rồi mờ) — trắng = trúng,
        // vàng = hạ gục, đỏ = trúng đầu. Vạch mảnh 8 px (bản trước 12) + viền tối 2 px để nổi trên cỏ sáng và trong ống ngắm
        var hitMarker = Rect("HitMarker", gameRt, C, C, Z, new Vector2(140f, 140f));
        var hitBars = new Image[4];
        for (int i = 0; i < 4; i++)
        {
            float ang = 45f + 90f * i;
            var dirV = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
            var bar = Img("Bar", hitMarker, C, C, dirV * 40f, new Vector2(8f, 38f), Color.white);
            bar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ang - 90f);
            var o = bar.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.1f, 0.06f, 0.04f, 0.8f);
            o.effectDistance = new Vector2(2f, -2f);
            hitBars[i] = bar;
        }
        hitMarker.gameObject.SetActive(false);

        // Chữ trúng (HIT! / GOT IT! / HEADSHOT!…): HuntHud đặt ngay trên chỗ trúng
        var popup = Label("HitPopup", gameRt, C, new Vector2(0f, 230f), new Vector2(1000f, 140f), "", 80);
        popup.fontStyle = FontStyle.Bold;
        popup.GetComponent<Outline>().effectDistance = new Vector2(4f, -4f);

        // Lia camera ở mép (giữ ngón sát mép khi ngắm): dải sáng cong + mũi tên chĩa ra mép đang lia. Mép phải = bản lật
        var edgeGlow = CreateEdgeGlowSprite();
        var edgeArrow = CreateIconSprite("EdgeArrow", 48, 64, EdgeArrowShape);
        (CanvasGroup group, RectTransform arrow) EdgeIndicator(string name, float side)
        {
            var rt = Rect(name, gameRt, new Vector2(side, 0.5f), new Vector2(side, 0.5f), Z, new Vector2(160f, 1000f), new Vector2(0f, 0.5f));
            if (side > 0.5f) rt.localScale = new Vector3(-1f, 1f, 1f);   // tâm xoay ở mép màn hình → lật vào trong
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = edgeGlow;
            img.raycastTarget = false;
            var a = Img("Arrow", rt, Left, Left, new Vector2(36f, 0f), new Vector2(52f, 70f), Color.white, edgeArrow);
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;
            return (group, a.rectTransform);
        }
        var (edgeL, arrowL) = EdgeIndicator("EdgePanLeft", 0f);
        var (edgeR, arrowR) = EdgeIndicator("EdgePanRight", 1f);

        // Nút II (tạm dừng) góc trên trái
        var pauseBtn = MakeRoundButton("PauseButton", gameRt, new Vector2(95f, -115f), 110f,
                                       CreateStickerCircle("PauseButton", StickerBlue, StickerBlueLip, 6), TopLeft);

        // Ô mục tiêu trên giữa: ô xanh nhạt có dấu chân + viên "đã hạ / cần hạ" vàng đè mép dưới (nảy khi hạ)
        var tile = Img("TargetTile", gameRt, Top, Top, new Vector2(0f, -150f), new Vector2(170f, 170f), Color.white);
        Stickerize(tile, tileBlue, 10f, 1f);
        Img("Paw", tile.transform, C, C, new Vector2(0f, 16f), new Vector2(100f, 100f), Ink, paw);
        var countPill = Img("CountPill", tile.transform, Bot, Bot, new Vector2(0f, 4f), new Vector2(170f, 72f), Color.white);
        Stickerize(countPill, btnYellow, 6f, 1f);
        var count = BoldLabel("Count", countPill.transform, C, new Vector2(0f, 3f), new Vector2(170f, 72f), "0/5", 46);
        // ✓ xanh lá: hạ con cuối thì bung to giữa ô rồi thu về góc trên bên trái (HuntHud.UpdateCheck)
        var tileCheck = Img("Check", tile.transform, C, C, Z, new Vector2(120f, 120f), Color.white,
                            CreateStickerCircle("CheckGreen", StickerGreen, StickerGreenLip, 5));
        var tileCheckShadow = tileCheck.gameObject.AddComponent<Shadow>();
        tileCheckShadow.effectColor = Ink;
        tileCheckShadow.effectDistance = new Vector2(0f, -6f);

        // Thanh máu Hổ Chúa ngay dưới ô mục tiêu (chỉ hiện khi trùm xuất hiện): huy hiệu đỏ dấu chân + thanh đỏ
        var bossBg = Img("BossBar", gameRt, Top, Top, new Vector2(20f, -305f), new Vector2(540f, 60f), Color.white);
        Stickerize(bossBg, cardDark, 8f, 1f);
        var bossGroup = bossBg.gameObject.AddComponent<CanvasGroup>();
        bossGroup.blocksRaycasts = false;
        bossGroup.alpha = 0f;
        var bossTrack = Img("Track", bossBg.transform, Z, One, Z, Z, new Color(0.1f, 0.06f, 0.04f, 0.85f), round);
        bossTrack.type = Image.Type.Sliced;
        bossTrack.pixelsPerUnitMultiplier = 2f;
        bossTrack.rectTransform.offsetMin = new Vector2(56f, 16f);
        bossTrack.rectTransform.offsetMax = new Vector2(-18f, -14f);
        var bossFillImg = Img("Fill", bossTrack.transform, Z, One, Z, Z, HexC("#FF5A3C"), round);
        bossFillImg.type = Image.Type.Sliced;
        bossFillImg.pixelsPerUnitMultiplier = 2f;
        bossFillImg.rectTransform.offsetMin = new Vector2(3f, 3f);
        bossFillImg.rectTransform.offsetMax = new Vector2(-3f, -3f);
        var badge = Img("Badge", bossBg.transform, Left, Left, new Vector2(4f, 2f), new Vector2(88f, 88f), StickerRed, Knob);
        InkOutline(badge, 5f);
        Img("Paw", badge.transform, C, C, new Vector2(0f, 1f), new Vector2(52f, 52f), Color.white, paw);

        // ==================== Nút bắn tròn to giữa dưới: giữ = ngắm (ở sảnh: vào trận luôn), kéo ngón = ngắm tinh, thả = bắn.
        // Mặt vàng có vòng tâm ngắm + 4 tam giác; đang vuốt xoay tầm nhìn thì thành vòng mờ 4 mũi tên (kiểu Johnny Trigger)
        var fire = Img("FireButton", root, Bot, Bot, new Vector2(0f, FireButtonY), new Vector2(FireButtonSize, FireButtonSize), clear,
                       Knob, raycast: true);
        fire.gameObject.AddComponent<FireButton>().shooter = shooter;
        var fireGroup = fire.gameObject.AddComponent<CanvasGroup>();
        var fireBody = Rect("Body", fire.transform, C, C, Z, new Vector2(FireButtonSize, FireButtonSize));
        var fireBodyGroup = fireBody.gameObject.AddComponent<CanvasGroup>();
        Img("Shadow", fireBody, C, C, new Vector2(0f, -FireLift), Vector2.one * (FireButtonSize * 0.97f), Ink, Knob);
        var fireFace = Img("Face", fireBody, C, C, Z, new Vector2(FireButtonSize, FireButtonSize), Color.white,
                           CreateStickerCircle("FireButton", StickerYellow, StickerYellowLip, 7));
        var ghost = Img("Ghost", fire.transform, C, C, Z, Vector2.one * FireButtonSize, Color.white, CreateFireGhostSprite());
        var fireGhost = ghost.gameObject.AddComponent<CanvasGroup>();
        fireGhost.alpha = 0f;
        fireGhost.blocksRaycasts = false;
        // Vòng nạp đạn / lắp tên ôm sát vành nút bắn
        var reload = Img("Reload", fire.transform, C, C, Z, Vector2.one * (FireButtonSize * 1.2f), new Color(1f, 0.84f, 0.35f, 0.95f), ringSprite);
        reload.type = Image.Type.Filled;
        reload.fillMethod = Image.FillMethod.Radial360;
        reload.fillOrigin = (int)Image.Origin360.Top;
        reload.fillClockwise = true;
        reload.enabled = false;

        // ==================== Tab X đỏ huỷ ngắm: dính mép trái ngang nút bắn, trượt ra khi đang giữ ngắm. Phải CHẠM vào nó
        // (ngón khác) mới huỷ — kéo ngón đang giữ qua đây không huỷ (nhấc ngón ở đâu cũng là bắn)
        var cancel = Img("CancelAim", root, Z, Z, CancelTabPos, CancelTabSize, Color.white, raycast: true);
        Stickerize(cancel, chipRed, 8f, 1f);
        InkOutline(Img("X", cancel.transform, C, C, new Vector2(34f, 5f), new Vector2(78f, 78f), Color.white, iconX), 5f);
        cancel.gameObject.AddComponent<CancelAimButton>().shooter = shooter;

        // ==================== Băng đạn / số tên ngay trên vòng ống ngắm (+N = dự trữ ngoài băng); HuntHud xếp chỗ, tô màu
        var ammo = Img("Ammo", root, C, C, new Vector2(0f, 575f), new Vector2(300f, 104f), Color.white);
        Stickerize(ammo, cardDark, 10f, 1f);
        var ammoGroup = ammo.gameObject.AddComponent<CanvasGroup>();
        ammoGroup.blocksRaycasts = false;
        ammoGroup.alpha = 0f;
        var ammoIcons = new Image[8];
        for (int i = 0; i < ammoIcons.Length; i++)
            ammoIcons[i] = Img($"Round{i}", ammo.transform, C, C, Z, new Vector2(30f, 74f), Color.white, bullet);
        var ammoReserve = BoldLabel("Reserve", ammo.transform, C, Z, new Vector2(110f, 80f), "+5", 46);
        ammoReserve.enabled = false;

        // ==================== Hướng dẫn (màn có LevelDef.tutorial): ngón tay mẫu + chữ SWIPE TO LOOK / HOLD TO AIM / LET GO TO SHOOT,
        //                      vẽ trên nút bắn; không nhận chạm
        var tutRt = Rect("Tutorial", root, Z, One, Z, Z);
        var tutGroup = tutRt.gameObject.AddComponent<CanvasGroup>();
        tutGroup.alpha = 0f;
        tutGroup.blocksRaycasts = tutGroup.interactable = false;
        var tutLabel = BoldLabel("Label", tutRt, Bot, new Vector2(0f, 500f), new Vector2(900f, 110f), "HOLD TO AIM", 72);
        var tutFinger = Img("Finger", tutRt, Bot, Bot, new Vector2(0f, FireButtonY), new Vector2(150f, 150f), Color.white, CreateTouchSprite());
        var tutFingerGroup = tutFinger.gameObject.AddComponent<CanvasGroup>();
        var tut = tutRt.gameObject.AddComponent<TutorialHints>();
        tut.shooter = shooter;
        tut.group = tutGroup;
        tut.label = tutLabel;
        tut.labelRect = (RectTransform)tutLabel.transform;
        tut.finger = (RectTransform)tutFinger.transform;
        tut.fingerGroup = tutFingerGroup;
        tut.firePos = new Vector2(0f, FireButtonY);

        // ==================== SẢNH: thẻ nhiệm vụ trên cùng — tem LEVEL N vắt qua mép trên; hàng nhiệm vụ (ô dấu chân + "HUNT 3
        // ANIMALS" chữ to); vạch chia; chip mẹo của màn (chấm "!" vàng + chữ nâu). Các khối cách nhau ≥ 24 px, lề trong 44 px.
        // + nút WEAPONS dính mép trái
        var lobbyRt = Rect("Lobby", root, Z, One, Z, Z);
        var lobby = lobbyRt.gameObject.AddComponent<CanvasGroup>();
        var mission = Img("MissionCard", lobbyRt, Top, Top, new Vector2(0f, -420f), new Vector2(880f, 390f), Color.white);
        Stickerize(mission, cardBone, 12f, 1f);
        {
            // Trang trí (vẽ trước → nằm dưới nội dung): mũi chỉ khâu viền như tấm da, vết cào góc trái, vệt dấu chân mờ góc phải
            var stitch = HexC("#CDB68C");
            const float sx = 410f, sy = 166f, dash = 20f, gap = 14f, corner = 34f;
            for (float x = -sx + corner; x <= sx - corner - dash * 0.5f; x += dash + gap)
                foreach (float y in new[] { sy, -sy })
                    Img("Stitch", mission.transform, C, C, new Vector2(x + dash * 0.5f, y), new Vector2(dash, 5f), stitch);
            for (float y = -sy + corner; y <= sy - corner - dash * 0.5f; y += dash + gap)
                foreach (float x in new[] { -sx, sx })
                    Img("Stitch", mission.transform, C, C, new Vector2(x, y + dash * 0.5f), new Vector2(5f, dash), stitch);
            var scratch = new Color(Ink.r, Ink.g, Ink.b, 0.22f);
            for (int i = 0; i < 3; i++)
                Img("Scratch", mission.transform, C, C, new Vector2(-372f + i * 20f, 132f + i * 4f), new Vector2(8f, 54f - i * 6f), scratch)
                    .rectTransform.localRotation = Quaternion.Euler(0f, 0f, -28f);
            var trail = new Color(Ink.r, Ink.g, Ink.b, 0.1f);
            for (int i = 0; i < 4; i++)
                Img("PawTrail", mission.transform, C, C, new Vector2(282f + i * 30f + (i % 2) * 6f, -2f + i * 34f + (i % 2 == 0 ? 0f : 14f)),
                    new Vector2(34f, 34f), trail, paw).rectTransform.localRotation = Quaternion.Euler(0f, 0f, -24f);
            // đuôi ruy-băng hai bên tem LEVEL (sau tem)
            foreach (float s in new[] { -1f, 1f })
            {
                var tail = Img("RibbonTail", mission.transform, Top, Top, new Vector2(s * 228f, -6f), new Vector2(120f, 74f), new Color(0.82f, 0.82f, 0.82f));
                Stickerize(tail, cardDark, 8f, 1f);
                tail.color = new Color(0.8f, 0.8f, 0.8f);
                tail.rectTransform.localRotation = Quaternion.Euler(0f, 0f, s * -6f);
            }
        }
        var head = Img("Header", mission.transform, Top, Top, new Vector2(0f, 8f), new Vector2(440f, 104f), Color.white);
        Stickerize(head, cardDark, 10f, 1f);
        var lobbyLevel = BoldLabel("Level", head.transform, C, new Vector2(0f, 5f), new Vector2(300f, 96f), "LEVEL 1", 60);
        lobbyLevel.resizeTextForBestFit = true;   // LEVEL 10+: co chữ, không xuống dòng
        lobbyLevel.resizeTextMinSize = 36;
        lobbyLevel.resizeTextMaxSize = 60;
        foreach (float s in new[] { -1f, 1f })   // dấu chân ngà hai bên chữ LEVEL N
            Img("HeadPaw", head.transform, C, C, new Vector2(s * 168f, 6f), new Vector2(42f, 42f), HexC("#F3E3C3"), paw)
                .rectTransform.localRotation = Quaternion.Euler(0f, 0f, s * -14f);
        // hàng nhiệm vụ: tâm y = +40 (đỉnh nội dung cách đáy tem ~44 px)
        var goalTile = Img("Target", mission.transform, C, C, new Vector2(-318f, 40f), new Vector2(150f, 150f), Color.white);
        Stickerize(goalTile, tileBlue, 8f, 1f);
        Img("Paw", goalTile.transform, C, C, new Vector2(0f, 4f), new Vector2(96f, 96f), Ink, paw);
        var lobbyMission = Label("Mission", mission.transform, C, new Vector2(82f, 40f), new Vector2(590f, 150f), "HUNT 5 ANIMALS", 62);
        lobbyMission.fontStyle = FontStyle.Bold;
        lobbyMission.color = Ink;
        lobbyMission.alignment = TextAnchor.MiddleLeft;
        Object.DestroyImmediate(lobbyMission.GetComponent<Outline>());
        lobbyMission.resizeTextForBestFit = true;
        lobbyMission.resizeTextMinSize = 34;
        lobbyMission.resizeTextMaxSize = 62;
        lobbyMission.lineSpacing = 0.95f;
        Img("Divider", mission.transform, C, C, new Vector2(0f, -66f), new Vector2(792f, 6f), HexC("#E6CFA3"));
        // chip mẹo: tâm y = −125, cao 92 → đáy cách mép dưới thẻ 24 px
        var ruleBg = Img("Rule", mission.transform, C, C, new Vector2(0f, -125f), new Vector2(792f, 92f), Color.white,
                         CreateStickerPill("ChipCream", HexC("#F3E3C3"), HexC("#E6CFA3"), band: false));
        ruleBg.type = Image.Type.Sliced;
        var tipDot = Img("TipDot", ruleBg.transform, Left, Left, new Vector2(48f, 2f), new Vector2(60f, 60f), Color.white);
        Stickerize(tipDot, btnYellow, 4f, 1f);
        BoldLabel("Bang", tipDot.transform, C, new Vector2(0f, 2f), new Vector2(60f, 60f), "!", 40);
        var lobbyRule = Label("Text", ruleBg.transform, C, new Vector2(40f, 2f), new Vector2(660f, 76f), "TIP", 36);
        lobbyRule.fontStyle = FontStyle.Bold;
        lobbyRule.color = HexC("#6B4A33");
        lobbyRule.alignment = TextAnchor.MiddleLeft;
        Object.DestroyImmediate(lobbyRule.GetComponent<Outline>());
        lobbyRule.resizeTextForBestFit = true;
        lobbyRule.resizeTextMinSize = 24;
        lobbyRule.resizeTextMaxSize = 36;
        lobbyRule.lineSpacing = 0.9f;

        // Nút WEAPONS: xanh lá, dính mép trái (phần trái nằm ngoài màn hình), ảnh vũ khí đang cầm + chữ
        var weaponsBtn = Img("WeaponsButton", lobbyRt, Z, Z, new Vector2(120f, 700f), new Vector2(330f, 200f), clear, raycast: true);
        Img("Shadow", weaponsBtn.transform, C, C, new Vector2(0f, -StickerLift), new Vector2(330f, 200f), Color.white, btnShadow).type =
            Image.Type.Sliced;
        var weaponsFace = Img("Face", weaponsBtn.transform, C, C, Z, new Vector2(330f, 200f), Color.white, btnGreen);
        weaponsFace.type = Image.Type.Sliced;
        var lobbyWeaponIcon = Img("Icon", weaponsFace.transform, C, C, new Vector2(26f, 24f), new Vector2(220f, 118f), Color.white);
        lobbyWeaponIcon.preserveAspect = true;
        BoldLabel("Text", weaponsFace.transform, C, new Vector2(26f, -58f), new Vector2(280f, 60f), "WEAPONS", 42);
        var weaponsButton = weaponsBtn.gameObject.AddComponent<Button>();
        weaponsButton.transition = Selectable.Transition.None;
        weaponsButton.targetGraphic = weaponsFace;
        var weaponsPress = weaponsBtn.gameObject.AddComponent<StickerPress>();
        weaponsPress.face = weaponsFace.rectTransform;
        weaponsPress.lift = StickerLift;

        // ==================== KẾT QUẢ — thắng: LEVEL N / ─•─ / COMPLETED (vàng) + 3 sao đóng dấu + chip PERFECT! / MISSED N,
        // nút NEXT to ở dưới. Thua: LEVEL N / ─•─ / FAILED (đỏ) + biểu tượng gạch chéo + lý do, nút TRY AGAIN.
        // Thứ tự xuất hiện do HuntHud.UpdateResult diễn
        var starOn = CreateStarSticker("StarOn", StickerYellow, HexC("#FFB21E"), true);
        var starOff = CreateStarSticker("StarOff", HexC("#CDBB97"), HexC("#B9A47C"), false);
        var sparkleSprite = CreateIconSprite("Sparkle", 64, 64, SparkleShape);

        var win = Rect("WinScreen", root, Z, One, Z, Z);
        var winShade = Img("Shade", win, Z, One, Z, Z, new Color(0.12f, 0.07f, 0.04f, 0f), raycast: true);
        var wTitle = Rect("Title", win, Top, Top, new Vector2(0f, -400f), new Vector2(1000f, 400f));
        wTitle.gameObject.AddComponent<CanvasGroup>();
        var winLevel = Label("Level", wTitle, C, new Vector2(0f, 98f), new Vector2(1000f, 170f), "LEVEL 1", 130);
        BigTitle(winLevel, StickerYellow);
        winLevel.gameObject.AddComponent<CanvasGroup>();
        var winDivider = Divider(wTitle, Z, StickerYellow, bullet);
        winDivider.gameObject.AddComponent<CanvasGroup>();
        var winCompleted = Label("Completed", wTitle, C, new Vector2(0f, -96f), new Vector2(1000f, 160f), "COMPLETED", 116);
        BigTitle(winCompleted, StickerYellow);
        winCompleted.gameObject.AddComponent<CanvasGroup>();
        var stars = new Image[3];
        for (int i = 0; i < 3; i++)
        {
            float s = i == 1 ? 230f : 185f;
            var st = Img($"Star{i}", win, C, C, new Vector2((i - 1) * 200f, i == 1 ? 190f : 150f), new Vector2(s, s), Color.white, starOn);
            st.rectTransform.localEulerAngles = new Vector3(0f, 0f, (1 - i) * 16f);
            var sh = st.gameObject.AddComponent<Shadow>();
            sh.effectColor = Ink;
            sh.effectDistance = new Vector2(0f, -10f);
            st.gameObject.AddComponent<CanvasGroup>();
            stars[i] = st;
        }
        var sparkles = new RectTransform[4];
        var sparkPos = new[] { new Vector2(-320f, 300f), new Vector2(320f, 290f), new Vector2(-250f, 70f), new Vector2(260f, 60f) };
        for (int i = 0; i < sparkles.Length; i++)
            sparkles[i] = Img($"Sparkle{i}", win, C, C, sparkPos[i], Vector2.one * (i < 2 ? 70f : 52f), Color.white, sparkleSprite).rectTransform;
        var wChip = Img("Chip", win, C, C, new Vector2(0f, -30f), new Vector2(360f, 96f), Color.white);
        Stickerize(wChip, chipRed, 8f, 1f);
        wChip.gameObject.AddComponent<CanvasGroup>();
        var wSub = BoldLabel("Text", wChip.transform, C, new Vector2(0f, 4f), new Vector2(360f, 96f), "PERFECT!", 52);
        var winButtons = Rect("Buttons", win, Bot, Bot, new Vector2(0f, 300f), new Vector2(1080f, 220f));
        var winButtonsGroup = winButtons.gameObject.AddComponent<CanvasGroup>();
        var next = MakeButton("NextButton", winButtons, Z, new Vector2(600f, 190f), "NEXT", btnYellow, btnShadow, pulse: true);
        next.GetComponentInChildren<Text>().fontSize = 90;
        win.gameObject.SetActive(false);

        var lose = Rect("LoseScreen", root, Z, One, Z, Z);
        var loseShade = Img("Shade", lose, Z, One, Z, Z, new Color(0.13f, 0.2f, 0.32f, 0f), raycast: true);
        var lTitle = Rect("Title", lose, Top, Top, new Vector2(0f, -400f), new Vector2(1000f, 400f));
        lTitle.gameObject.AddComponent<CanvasGroup>();
        var loseLevel = Label("Level", lTitle, C, new Vector2(0f, 98f), new Vector2(1000f, 170f), "LEVEL 1", 130);
        BigTitle(loseLevel, Color.white);
        Divider(lTitle, Z, Color.white, bullet);
        BigTitle(Label("Failed", lTitle, C, new Vector2(0f, -96f), new Vector2(1000f, 160f), "FAILED", 116), StickerRed);
        var loseBodyRt = Rect("Body", lose, C, C, new Vector2(0f, 60f), new Vector2(1000f, 500f));
        var loseBody = loseBodyRt.gameObject.AddComponent<CanvasGroup>();
        loseBody.alpha = 0f;
        loseBody.blocksRaycasts = false;
        var loseIcons = new Image[3];
        for (int i = 0; i < 3; i++)
        {
            loseIcons[i] = Img($"Icon{i}", loseBodyRt, C, C, new Vector2((i - 1) * 95f, 120f), new Vector2(56f, 140f),
                               new Color(1f, 1f, 1f, 0.6f), bullet);
            InkOutline(loseIcons[i], 3f);
        }
        var slash = Img("Slash", loseBodyRt, C, C, new Vector2(0f, 120f), new Vector2(360f, 24f), StickerRed);
        slash.rectTransform.localEulerAngles = new Vector3(0f, 0f, -24f);
        InkOutline(slash);
        var lReason = BoldLabel("Reason", loseBodyRt, C, new Vector2(0f, -60f), new Vector2(980f, 100f), "", 60);
        lReason.resizeTextForBestFit = true;
        lReason.resizeTextMinSize = 36;
        lReason.resizeTextMaxSize = 60;
        var loseButtons = Rect("Buttons", lose, Bot, Bot, new Vector2(0f, 300f), new Vector2(1080f, 220f));
        var loseButtonsGroup = loseButtons.gameObject.AddComponent<CanvasGroup>();
        var retry = MakeButton("RetryButton", loseButtons, Z, new Vector2(600f, 190f), "TRY AGAIN", btnYellow, btnShadow, pulse: true);
        retry.GetComponentInChildren<Text>().fontSize = 80;
        lose.gameObject.SetActive(false);

        // ==================== Màn WEAPONS (che kín màn hình; thợ săn đổi vũ khí phía sau): ← + WEAPONS trên cùng, ảnh vũ khí to,
        // tên + 4 chỉ số (2 cột), tấm xanh dưới: tab loại (RIFLES / BOWS), tên loại, lưới 3 × 2 ô
        var wsRt = Rect("WeaponsScreen", root, Z, One, Z, Z);
        var wsGroup = wsRt.gameObject.AddComponent<CanvasGroup>();
        wsGroup.alpha = 0f;
        wsGroup.blocksRaycasts = wsGroup.interactable = false;
        var ws = wsRt.gameObject.AddComponent<WeaponsScreen>();
        ws.shooter = shooter;
        ws.group = wsGroup;
        Img("Backdrop", wsRt, Z, One, Z, Z, Color.white, CreateWeaponsBackdropSprite(), raycast: true);
        var back = MakeRoundButton("BackButton", wsRt, new Vector2(110f, -120f), 140f,
                                   CreateStickerCircle("BackButton", StickerBlue, StickerBlueLip, 4), TopLeft);
        BigTitle(Label("Title", wsRt, Top, new Vector2(0f, -120f), new Vector2(700f, 130f), "WEAPONS", 84), Color.white);
        var showcase = Img("Showcase", wsRt, Top, Top, new Vector2(0f, -480f), new Vector2(980f, 470f), Color.white);
        showcase.preserveAspect = true;
        var wName = Label("Name", wsRt, TopLeft, new Vector2(60f + 450f, -770f), new Vector2(900f, 110f), "RIFLE", 84);
        BigTitle(wName, Color.white);
        wName.alignment = TextAnchor.MiddleLeft;
        string[] statNames = { "POWER", "ZOOM", "SPEED", "AMMO" };
        Color[] statFaces = { StickerRed, StickerBlue, StickerGreen, StatOrange };
        Color[] statLips = { StickerRedLip, StickerBlueLip, StickerGreenLip, StatOrangeLip };
        var statFills = new RectTransform[4];
        for (int i = 0; i < 4; i++)
        {
            float x0 = i % 2 == 0 ? 60f : 560f, y = i < 2 ? -870f : -950f;   // mép trái ô, tâm hàng (tính từ góc trên trái)
            Img(statNames[i] + "Icon", wsRt, TopLeft, TopLeft, new Vector2(x0 + 38f, y), new Vector2(76f, 76f), Color.white,
                CreateStickerCircle("Stat" + statNames[i], statFaces[i], statLips[i], 8 + i));
            var l = BoldLabel(statNames[i], wsRt, TopLeft, new Vector2(x0 + 92f + 80f, y + 2f), new Vector2(160f, 60f), statNames[i], 36);
            l.alignment = TextAnchor.MiddleLeft;
            var bar = Img(statNames[i] + "Bar", wsRt, TopLeft, TopLeft, new Vector2(x0 + 260f + 105f, y), new Vector2(210f, 34f),
                          new Color(Ink.r, Ink.g, Ink.b, 0.8f), round);
            bar.type = Image.Type.Sliced;
            bar.pixelsPerUnitMultiplier = 2f;
            var fill = Img("Fill", bar.transform, Z, new Vector2(0.5f, 1f), Z, Z, statFaces[i], round);
            fill.type = Image.Type.Sliced;
            fill.pixelsPerUnitMultiplier = 2f;
            fill.rectTransform.offsetMin = new Vector2(4f, 4f);
            fill.rectTransform.offsetMax = new Vector2(-4f, -4f);
            statFills[i] = fill.rectTransform;
        }
        // Tấm xanh dưới (rộng hơn màn hình: góc bo nằm ngoài → mép trên thẳng)
        var panel = Img("Panel", wsRt, Z, new Vector2(1f, 0f), new Vector2(0f, -40f), new Vector2(100f, 950f), Color.white,
                        CreateStickerPill("PanelBlue", HexC("#3B7FE6"), HexC("#2D63BD"), band: false), pivot: new Vector2(0.5f, 0f));
        panel.type = Image.Type.Sliced;
        // Tab loại vũ khí (HorizontalLayoutGroup: tab ẩn không chiếm chỗ, các tab hiện luôn nằm giữa); tab đang mở = xanh lá + mũi nhọn
        var tabRow = Rect("Tabs", wsRt, Bot, Bot, new Vector2(0f, 800f), new Vector2(1000f, 150f));
        var hl = tabRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 36f;
        hl.childAlignment = TextAnchor.MiddleCenter;
        hl.childControlWidth = hl.childControlHeight = false;
        hl.childForceExpandWidth = hl.childForceExpandHeight = false;
        var notchSprite = CreateNotchSprite("TabNotch", StickerGreen);
        int tabCount = 4;
        var tabs = new Button[tabCount];
        var tabFaces = new Image[tabCount];
        var tabIcons = new Image[tabCount];
        var tabNotches = new Image[tabCount];
        var tabSize = new Vector2(230f, 140f);
        for (int i = 0; i < tabCount; i++)
        {
            var t = Img($"Tab{i}", tabRow, C, C, Z, tabSize, clear, raycast: true);
            var body = Rect("Body", t.transform, C, C, Z, tabSize);
            tabNotches[i] = Img("Notch", body, Bot, Bot, new Vector2(0f, -14f), new Vector2(64f, 40f), Color.white, notchSprite);
            tabFaces[i] = Img("Face", body, Z, One, Z, Z, Color.white, cardBone);
            tabFaces[i].type = Image.Type.Sliced;
            tabIcons[i] = Img("Icon", tabFaces[i].transform, C, C, new Vector2(0f, 6f), new Vector2(190f, 100f), Color.white);
            tabIcons[i].preserveAspect = true;
            tabs[i] = t.gameObject.AddComponent<Button>();
            tabs[i].transition = Selectable.Transition.None;
            tabs[i].targetGraphic = tabFaces[i];
            var sp = t.gameObject.AddComponent<StickerPress>();
            sp.face = body;
            sp.lift = 6f;
        }
        var catTitle = BoldLabel("Category", wsRt, Bot, new Vector2(0f, 640f), new Vector2(900f, 90f), "RIFLES", 62);
        // Lưới 3 × 2 ô: đang cầm = xanh lá + huy hiệu ✓, có sẵn = ngà, chưa mở = tối + ổ khoá + LEVEL N, trống = viền mờ
        var slotEmpty = CreateOutlinePill("SlotEmpty", new Color(1f, 1f, 1f, 0.12f), new Color(1f, 1f, 1f, 0.45f), 5f);
        var checkBadge = CreateStickerCircle("CheckBadge", StickerBlue, StickerBlueLip, 5);
        int slotCount = 6;
        var slots = new Button[slotCount];
        var slotFaces = new Image[slotCount];
        var slotIcons = new Image[slotCount];
        var slotChecks = new Image[slotCount];
        var slotLocks = new Image[slotCount];
        var slotLabels = new Text[slotCount];
        var slotSize = new Vector2(300f, 200f);
        for (int i = 0; i < slotCount; i++)
        {
            var pos = new Vector2((i % 3 - 1) * 325f, 460f - i / 3 * 225f);
            var s = Img($"Slot{i}", wsRt, Bot, Bot, pos, slotSize, clear, raycast: true);
            var body = Rect("Body", s.transform, C, C, Z, slotSize);
            slotFaces[i] = Img("Face", body, Z, One, Z, Z, Color.white, slotEmpty);
            slotFaces[i].type = Image.Type.Sliced;
            slotIcons[i] = Img("Icon", body, C, C, new Vector2(0f, 8f), new Vector2(250f, 150f), Color.white);
            slotIcons[i].preserveAspect = true;
            slotLocks[i] = Img("Lock", body, C, C, new Vector2(0f, 20f), new Vector2(64f, 80f), HexC("#FAF2E0"), lockIcon);
            slotLabels[i] = BoldLabel("Level", body, C, new Vector2(0f, -62f), new Vector2(280f, 50f), "", 34);
            slotChecks[i] = Img("Check", body, One, One, new Vector2(-30f, -30f), new Vector2(78f, 78f), Color.white, checkBadge);
            slots[i] = s.gameObject.AddComponent<Button>();
            slots[i].transition = Selectable.Transition.None;
            slots[i].targetGraphic = slotFaces[i];
            var sp = s.gameObject.AddComponent<StickerPress>();
            sp.face = body;
            sp.lift = 6f;
        }
        ws.showcase = showcase;
        ws.weaponName = wName;
        ws.statFills = statFills;
        ws.tabs = tabs;
        ws.tabFaces = tabFaces;
        ws.tabIcons = tabIcons;
        ws.tabNotches = tabNotches;
        ws.tabOn = btnGreen;
        ws.tabOff = cardBone;
        ws.categoryTitle = catTitle;
        ws.slots = slots;
        ws.slotFaces = slotFaces;
        ws.slotIcons = slotIcons;
        ws.slotChecks = slotChecks;
        ws.slotLocks = slotLocks;
        ws.slotLabels = slotLabels;
        ws.slotOn = btnGreen;
        ws.slotOff = cardBone;
        ws.slotLocked = cardDark;
        ws.slotEmpty = slotEmpty;
        UnityEventTools.AddPersistentListener(back.onClick, ws.Close);

        // ==================== Tạm dừng (nút II / Back của Android): RESUME + về sảnh (chơi lại màn này từ đầu)
        var pauseRt = Rect("PausePanel", root, Z, One, Z, Z);
        var pausePanel = pauseRt.gameObject.AddComponent<CanvasGroup>();
        pausePanel.alpha = 0f;
        pausePanel.blocksRaycasts = pausePanel.interactable = false;
        Img("Shade", pauseRt, Z, One, Z, Z, new Color(0.12f, 0.07f, 0.04f, 0.55f), raycast: true);
        BigTitle(Label("Title", pauseRt, C, new Vector2(0f, 330f), new Vector2(1000f, 200f), "PAUSED", 130), Color.white);
        var resume = MakeButton("ResumeButton", pauseRt, new Vector2(0f, 20f), new Vector2(600f, 190f), "RESUME", btnYellow, btnShadow, pulse: true);
        resume.GetComponentInChildren<Text>().fontSize = 84;
        var home = MakeRoundButton("HomeButton", pauseRt, new Vector2(0f, -230f), 150f, homeSprite);

        tut.pausePanel = pausePanel;

        // ==================== HuntHud
        var hud = canvasGo.AddComponent<HuntHud>();
        hud.shooter = shooter;
        hud.spawner = spawner;
        hud.counter = count;
        hud.counterCard = tile.rectTransform;
        hud.counterCheck = tileCheck.rectTransform;
        hud.cooldownRing = reload;
        hud.popup = popup;
        hud.hitMarker = hitMarker;
        hud.hitMarkerBars = hitBars;
        hud.lobby = lobby;
        hud.lobbyLevel = lobbyLevel;
        hud.lobbyGoal = null;
        hud.lobbyMission = lobbyMission;
        hud.lobbyRule = lobbyRule;
        hud.lobbyWeaponIcon = lobbyWeaponIcon;
        hud.weaponsScreen = ws;
        hud.gameHud = gameHud;
        hud.pausePanel = pausePanel;
        hud.winPanel = win.gameObject;
        hud.winShade = winShade;
        hud.winTitle = wTitle;
        hud.winLevel = winLevel;
        hud.winDivider = winDivider;
        hud.winCompleted = winCompleted.rectTransform;
        hud.stars = stars;
        hud.starOn = starOn;
        hud.starOff = starOff;
        hud.sparkles = sparkles;
        hud.winChip = wChip;
        hud.winSub = wSub;
        hud.chipPerfect = chipRed;
        hud.chipPlain = cardDark;
        hud.winButtons = winButtonsGroup;
        hud.losePanel = lose.gameObject;
        hud.loseShade = loseShade;
        hud.loseTitle = lTitle;
        hud.loseLevel = loseLevel;
        hud.loseBody = loseBody;
        hud.loseReason = lReason;
        hud.loseIcons = loseIcons;
        hud.loseSlash = slash;
        hud.heartIcon = heart;
        hud.pawIcon = paw;
        hud.loseButtons = loseButtonsGroup;
        hud.markers = markers;
        hud.woundPins = pins;
        hud.woundFills = pinFills;
        hud.woundArrows = pinArrows;
        hud.bossGroup = bossGroup;
        hud.bossFill = bossFillImg.rectTransform;
        hud.fireGroup = fireGroup;
        hud.fireFace = fireFace.rectTransform;
        hud.fireBody = fireBody;
        hud.fireBodyGroup = fireBodyGroup;
        hud.fireGhost = fireGhost;
        hud.fireLift = FireLift;
        hud.cancelButton = cancel.rectTransform;
        hud.ammoGroup = ammoGroup;
        hud.ammoPanel = ammo.rectTransform;
        hud.ammoIcons = ammoIcons;
        hud.ammoReserve = ammoReserve;
        hud.bulletIcon = bullet;
        hud.arrowIcon = arrowIcon;
        hud.scopeDiameter = so.diameter;
        hud.edgeLeft = edgeL;
        hud.edgeRight = edgeR;
        hud.edgeArrowLeft = arrowL;
        hud.edgeArrowRight = arrowR;
        UnityEventTools.AddPersistentListener(weaponsButton.onClick, hud.OpenWeapons);
        UnityEventTools.AddPersistentListener(pauseBtn.onClick, hud.Pause);
        UnityEventTools.AddPersistentListener(resume.onClick, hud.Resume);
        UnityEventTools.AddPersistentListener(home.onClick, hud.Home);
        UnityEventTools.AddPersistentListener(next.onClick, hud.NextLevel);
        UnityEventTools.AddPersistentListener(retry.onClick, hud.Retry);

        // ==================== Kill cam: canvas riêng vẽ trên HUD (CanvasGroup của HUD ẩn cả con dù ignoreParentGroups) — vùng chạm
        // để bỏ qua + chớp sáng (chỉ kiểu Cinematic). Kiểu Scope (mặc định): giữ góc ống ngắm, KillCam làm mờ cả canvas HUD
        var kcCanvasGo = new GameObject("KillCamCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var kcCanvas = kcCanvasGo.GetComponent<Canvas>();
        kcCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        kcCanvas.sortingOrder = 10;
        var kcScaler = kcCanvasGo.GetComponent<CanvasScaler>();
        kcScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        kcScaler.referenceResolution = new Vector2(1080f, 1920f);
        kcScaler.matchWidthOrHeight = 0.5f;
        var kcRt = Rect("KillCam", kcCanvasGo.transform, Z, One, Z, Z);
        var kcGroup = kcRt.gameObject.AddComponent<CanvasGroup>();
        kcGroup.alpha = 0f;
        kcGroup.blocksRaycasts = false;
        Img("SkipPad", kcRt, Z, One, Z, Z, new Color(0f, 0f, 0f, 0f), raycast: true);
        var flash = Img("Flash", kcRt, Z, One, Z, Z, new Color(1f, 1f, 1f, 0f));
        var kc = kcRt.gameObject.AddComponent<KillCam>();
        kc.shooter = shooter;
        kc.hudGroup = hudGroup;
        kc.overlay = kcGroup;
        kc.flash = flash;
        kc.obstacleMask = spawner.visionMask;
        shooter.killCam = kc;

        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        shooter.crosshair = cross.gameObject;
        shooter.scopeOverlay = scopeRt.gameObject;
        shooter.hitMarker = null;   // dấu trúng do HuntHud vẽ ở chỗ trúng
        shooter.killText = null;
        return canvas;
    }
}

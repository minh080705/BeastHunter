// BeastHunterMeadowBuilder.cs — bãi săn kiểu "sân khấu" đơn giản, thoáng (mặc định của Setup Hunt Scene).
//   Bố cục theo kiểu game bắn tỉa màn hình dọc: thợ săn đứng trên bệ ở tiền cảnh, nhìn ra một đồng cỏ phẳng; giữa bãi là
//   7 CỤM cây / đá DÀN ĐỀU (zic-zắc gần / xa, cứ 23° một cụm) đóng vai trò "toà nhà" — thú nấp sau cụm; giữa các cụm là
//   3 BÃI TRỐNG nhìn thấy trọn từ bệ (thú hay ghé vào); bìa rừng gần (62 m giữa, 48 m hai bên) + 5 hàng cây so le cao dần,
//   thưa dần về sau, che đường chân trời; núi thấp mờ trong sương chỉ ló đỉnh.
//   Prefab: Pandazole (cây, bụi, đá, khúc gỗ, cỏ — 1 material) + BluBlu (núi nền). Kích thước đặt theo CHIỀU CAO (m).
//   Chỉnh bố cục: bảng Clusters (cụm giữa bãi), Clearings (bãi trống), TrapSpots (bẫy), ForestR (bìa rừng),
//   ForestRows (số hàng cây nền), Paths (đường mòn), PlatformHeight (bệ).
//   Toạ độ: thợ săn ở gốc (trên bệ), nhìn +Z; mặt đất y = 0.
//   Kết quả (vị trí, vùng săn, độ cúi…) trả về dạng BeastHunterMapBuilder.Result cho BeastHunterHuntSetup.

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

public static class BeastHunterMeadowBuilder
{
    const string PZ = "Assets/ThirdParty/Pandazole_Ultimate_Pack/Pandazole Nature Environment Pack/Prefabs/";
    const string BB = "Assets/ThirdParty/BluBlu Games/Low Poly Forest Mini Pack/Prefabs/";
    const string EnvDir = "Assets/Art/Environment";
    const string TexDir = EnvDir + "/Textures";
    const string MatDir = EnvDir + "/Materials";
    const string PlatformMatPath = MatDir + "/M_Platform.mat";

    /// <summary>Mặt bệ quan sát (chân thợ săn) cao hơn mặt đất (m).</summary>
    public const float PlatformHeight = 4.5f;
    const float PlatformHalf = 1.3f;
    const float HunterClear = 12f;          // NavMesh chừa quanh bệ (m, nửa cạnh)
    const float TargetHeight = 0.9f;        // tâm thân thú
    static readonly Vector3 TerrainOrigin = new Vector3(-280f, -4f, -160f);
    static readonly Vector3 TerrainSize = new Vector3(560f, 60f, 470f);

    // ------------------------------------------------------------ Bố cục
    struct Piece
    {
        public string prefab;
        public float x, z, h, yaw;   // x: ngang (phải), z: dọc theo hướng từ thợ săn ra (xa hơn) — trong hệ của cụm; h: chiều cao (m)
    }

    static Piece P(string prefab, float x, float z, float h, float yaw = float.NaN) =>
        new Piece { prefab = prefab, x = x, z = z, h = h, yaw = yaw };

    class Cluster
    {
        public string name;
        public Vector2 pos;
        public Piece[] items;
    }

    static Cluster C(string name, float x, float z, params Piece[] items) =>
        new Cluster { name = name, pos = new Vector2(x, z), items = items };

    static Cluster CB(string name, float bearing, float dist, params Piece[] items)
    {
        var d = Dir(bearing) * dist;
        return C(name, d.x, d.y, items);
    }

    /// <summary>
    /// Các cụm giữa bãi, DÀN ĐỀU theo hình zic-zắc nhìn từ bệ: cứ 23° một cụm, xen kẽ gần (20–22 m) / xa (43–47 m).
    /// Cụm gần chừa trống phía sau; cụm xa đứng ngay sau một bãi trống (<see cref="Clearings"/>) làm nền cho bãi → từ bệ nhìn
    /// thấy: cụm gần · bãi trống có cây làm nền · cụm gần · … Mỗi cụm: cây tròn xanh (cùng tông, không cây màu lẫn vào) hoặc
    /// tảng đá ở hai rìa + hàng bụi cao 2.3–2.9 m phía thợ săn để thú nấp. Toạ độ món: x ngang, z hướng ra xa thợ săn.
    /// </summary>
    static readonly Cluster[] Clusters =
    {
        CB("Center", 0f, 47f,                                     // giữa, sau bãi trống giữa — điểm nhấn đầu ván
           P("Tree_22_Spring", 0f, 1.5f, 12.5f), P("Tree_16_Spring", -5.6f, 2.6f, 8f), P("Tree_19_Spring", 5.6f, 3f, 8.5f),
           P("Bush_12", -2.8f, -2.2f, 2.8f), P("Bush_10", 0.3f, -2.6f, 2.7f), P("Bush_12", 3.4f, -2.0f, 2.8f)),
        CB("FarL", -46f, 43f,
           P("Tree_05_Spring", 0f, 1.5f, 11f), P("Tree_20_Spring", -4.6f, 2.8f, 8f),
           P("Bush_12", -2.0f, -2.2f, 2.7f), P("Bush_10", 1.2f, -2.4f, 2.6f), P("Bush_03", -4.8f, -1.0f, 2.2f)),
        CB("FarR", 46f, 43f,
           P("Tree_05_Spring", 0f, 1.5f, 11f), P("Tree_20_Spring", 4.6f, 2.8f, 8f),
           P("Bush_10", -1.2f, -2.4f, 2.6f), P("Bush_12", 2.0f, -2.2f, 2.7f), P("Bush_03", 4.8f, -1.0f, 2.2f)),
        CB("NearL", -23f, 20f,
           P("Tree_19_Spring", 0f, 1.5f, 9.5f),
           P("Bush_12", -2.2f, -1.8f, 2.7f), P("Bush_10", 1.0f, -2.2f, 2.6f), P("Bush_05", 3.4f, -1.0f, 1.8f)),
        CB("NearR", 23f, 20f,
           P("Tree_16_Spring", 0f, 1.5f, 9.5f),
           P("Bush_10", -1.0f, -2.2f, 2.6f), P("Bush_12", 2.2f, -1.8f, 2.7f), P("Bush_05", -3.4f, -1.0f, 1.8f)),
        CB("RocksL", -69f, 22f,                                   // hai rìa: tảng đá (quay người mới thấy)
           P("HardRock_27", 0f, 0.5f, 4.0f, 20f), P("HardRock_16", 3.2f, 1.4f, 2.6f, 10f),
           P("Bush_10", -1.0f, -2.6f, 1.9f), P("Bush_05", 2.4f, -2.0f, 1.5f), P("Tree_24_Spring", -0.4f, 4.6f, 7.5f)),
        CB("RocksR", 69f, 22f,
           P("HardRock_09", 0f, 0.8f, 4.4f, 60f), P("HardRock_16", -3.2f, 1.4f, 2.6f, -10f),
           P("Bush_10", 1.0f, -2.6f, 1.9f), P("Bush_05", -2.4f, -2.0f, 1.5f), P("Tree_24_Spring", 0.4f, 4.6f, 7.5f)),

        // Vòng ngoài (bãi gấp đôi): cùng mật độ — vòng C 66–68 m lệch nửa bước (±11.5°, ±34.5°, ±57.5°), vòng D 92–98 m
        // (0°, ±23°, ±46°) làm nền, 2 cụm rìa ±70° 78 m
        CB("MidL1", -11.5f, 68f, P("Tree_19_Spring", 0f, 1.5f, 11f), P("Tree_16_Spring", -4.4f, 2.6f, 8f),
           P("Bush_12", -1.8f, -2.2f, 2.8f), P("Bush_10", 1.4f, -2.4f, 2.6f)),
        CB("MidR1", 11.5f, 68f, P("Tree_05_Spring", 0f, 1.5f, 11f), P("Tree_20_Spring", 4.4f, 2.6f, 8f),
           P("Bush_10", -1.4f, -2.4f, 2.6f), P("Bush_12", 1.8f, -2.2f, 2.8f)),
        CB("MidL2", -34.5f, 67f, P("Tree_16_Spring", 0f, 1.5f, 10.5f),
           P("Bush_12", -2.2f, -1.8f, 2.7f), P("Bush_10", 1.0f, -2.2f, 2.6f), P("Bush_05", 3.4f, -1.0f, 1.8f)),
        CB("MidR2", 34.5f, 67f, P("Tree_19_Spring", 0f, 1.5f, 10.5f),
           P("Bush_10", -1.0f, -2.2f, 2.6f), P("Bush_12", 2.2f, -1.8f, 2.7f), P("Bush_05", -3.4f, -1.0f, 1.8f)),
        CB("MidL3", -57.5f, 66f, P("HardRock_27", 0f, 0.5f, 4.4f, 20f), P("Tree_24_Spring", -0.6f, 4.4f, 8f),
           P("Bush_10", -1.2f, -2.6f, 2.0f), P("Bush_05", 2.6f, -2.0f, 1.6f)),
        CB("MidR3", 57.5f, 66f, P("HardRock_09", 0f, 0.8f, 4.6f, 60f), P("Tree_24_Spring", 0.6f, 4.4f, 8f),
           P("Bush_10", 1.2f, -2.6f, 2.0f), P("Bush_05", -2.6f, -2.0f, 1.6f)),
        CB("OuterC", 0f, 98f, P("Tree_22_Spring", 0f, 1.5f, 13.5f), P("Tree_05_Spring", -6f, 3f, 10f), P("Tree_20_Spring", 6f, 3f, 10f),
           P("Bush_12", -2.8f, -2.2f, 2.9f), P("Bush_10", 0.3f, -2.6f, 2.8f), P("Bush_12", 3.4f, -2.0f, 2.9f)),
        CB("OuterL1", -23f, 96f, P("Tree_05_Spring", 0f, 1.5f, 12f), P("Tree_16_Spring", -5f, 2.8f, 9f),
           P("Bush_12", -2.0f, -2.2f, 2.8f), P("Bush_10", 1.2f, -2.4f, 2.7f)),
        CB("OuterR1", 23f, 96f, P("Tree_05_Spring", 0f, 1.5f, 12f), P("Tree_16_Spring", 5f, 2.8f, 9f),
           P("Bush_10", -1.2f, -2.4f, 2.7f), P("Bush_12", 2.0f, -2.2f, 2.8f)),
        CB("OuterL2", -46f, 92f, P("Tree_20_Spring", 0f, 1.5f, 11.5f),
           P("Bush_12", -2.0f, -2.0f, 2.8f), P("Bush_10", 1.2f, -2.4f, 2.6f), P("HardRock_16", -4.2f, -0.6f, 2.4f, 10f)),
        CB("OuterR2", 46f, 92f, P("Tree_20_Spring", 0f, 1.5f, 11.5f),
           P("Bush_10", -1.2f, -2.4f, 2.6f), P("Bush_12", 2.0f, -2.0f, 2.8f), P("HardRock_16", 4.2f, -0.6f, 2.4f, -10f)),
        CB("SideL", -70f, 78f, P("Tree_19_Spring", 0f, 1.5f, 10.5f), P("HardRock_27", 2.6f, -0.6f, 3.0f, -30f),
           P("Bush_10", -2.2f, -1.8f, 2.5f)),
        CB("SideR", 70f, 78f, P("Tree_19_Spring", 0f, 1.5f, 10.5f), P("HardRock_27", -2.6f, -0.6f, 3.0f, 30f),
           P("Bush_10", 2.2f, -1.8f, 2.5f)),
    };

    /// <summary>
    /// Bãi trống (x, z, bán kính): không vật gì đứng giữa bệ và bãi → nhìn thấy trọn từ bệ. Thú đi lang thang hay ghé vào
    /// (AnimalSpawner.clearings), bẫy khúc gỗ đặt ở đây.
    /// </summary>
    public static readonly Vector3[] Clearings =
    {
        new Vector3(0.5f, 32f, 7.5f),     // giữa (đầu ván nhìn vào đây)
        new Vector3(-20.1f, 19.5f, 6.5f), // trái (−46°, 28 m)
        new Vector3(20.1f, 19.5f, 6.5f),  // phải (+46°, 28 m)
        // vòng ngoài: nằm ở khe giữa các cụm trong (±11.5°, ±34.5° — thấy từ bệ), cụm vòng C ngay sau làm nền
        new Vector3(-11.4f, 55.9f, 5.5f), // −11.5°, 57 m
        new Vector3(11.4f, 55.9f, 5.5f),  // +11.5°, 57 m
        new Vector3(-30.6f, 44.5f, 6f),   // −34.5°, 54 m
        new Vector3(30.6f, 44.5f, 6f),    // +34.5°, 54 m
    };

    /// <summary>Chỗ đặt bẫy khúc gỗ (x, z): trong bãi trống giữa và bãi phải, cạnh đường mòn. Màn dùng 1 bẫy thì chỉ cái đầu hiện.</summary>
    public static readonly Vector2[] TrapSpots = { new Vector2(3f, 31.5f), new Vector2(21f, 21.5f) };

    /// <summary>Đường mòn đất (chỉ là màu nền, thú đi lại tự do): từ chân bệ qua 3 bãi trống vào rừng, nối bằng Catmull-Rom.</summary>
    static readonly Vector2[][] Paths =
    {
        new[] { new Vector2(1.5f, 2f), new Vector2(2f, 12f), new Vector2(0.5f, 24f), new Vector2(-1f, 33f), new Vector2(-7.5f, 43f),
                new Vector2(-9.5f, 55f), new Vector2(-4f, 67f), new Vector2(0f, 80f), new Vector2(10f, 88f), new Vector2(16f, 104f),
                new Vector2(18f, 128f) },
        new[] { new Vector2(2f, 8f), new Vector2(10f, 11f), new Vector2(19f, 18f), new Vector2(28f, 21f), new Vector2(38f, 21f),
                new Vector2(49f, 24f), new Vector2(63f, 19f), new Vector2(85f, 17f), new Vector2(102f, 15f) },
        new[] { new Vector2(-1f, 8.5f), new Vector2(-10f, 11.5f), new Vector2(-19f, 18.5f), new Vector2(-28f, 21.5f),
                new Vector2(-38f, 21.5f), new Vector2(-49f, 24f), new Vector2(-63f, 19f), new Vector2(-85f, 17f), new Vector2(-102f, 15f) },
    };

    /// <summary>
    /// Bìa rừng (m) theo hướng (độ, 0 = thẳng trước mặt): 124 m ở giữa, 96 m hai bên (bản trước 62 / 48 m: bãi nhỏ, thú ra
    /// sát người). Rừng dày như cũ (5 hàng), núi dời ra xa tương ứng.
    /// </summary>
    static float ForestR(float deg)
    {
        float c = Mathf.Cos(Mathf.Clamp(deg, -90f, 90f) * Mathf.Deg2Rad);
        return 96f + 28f * c * c + 3f * (Mathf.PerlinNoise(deg * 0.05f + 10f, 3.7f) - 0.5f);
    }

    /// <summary>Rừng: số hàng cây sau hàng bụi bìa rừng (càng sau càng cao, thưa dần, đất dốc lên) — che đường chân trời.</summary>
    const int ForestRows = 2;   // bản trước 5 hàng (304 cây) bị chê nhiều → 2 hàng thưa (~1/4 số cây)
    const float RowGap = 7f;
    /// <summary>Hàng ≥ này bỏ collider (chỉ để nhìn; thú vào rừng tối đa ~15 m sau hàng bụi).</summary>
    const int ColliderRows = 4;

    static readonly (string name, float w)[] EdgeTrees =
    {
        ("Tree_05_Spring", 2f), ("Tree_19_Spring", 2f), ("Tree_20_Spring", 2f), ("Tree_16_Spring", 1.5f), ("Tree_02_Spring", 1f),
        ("Tree_24_Spring", 1f), ("Tree_15_Spring", 1f),
    };
    static readonly (string name, float w)[] BackTrees =
    {
        ("Tree_02_Spring", 3f), ("Tree_04_Spring", 2f), ("Tree_05_Spring", 1.5f), ("Tree_20_Spring", 1.5f), ("Tree_16_Spring", 1f),
        ("Tree_19_Spring", 1f), ("Tree_24_Spring", 0.7f),
    };
    static readonly string[] EdgeBushes = { "Bush_12", "Bush_10", "Bush_03", "Bush_14", "Bush_05" };
    static readonly string[] GrassKinds = { "Grass_22", "Grass_31", "Grass_34", "Grass_37", "Grass_40" };
    static readonly string[] Pebbles = { "HardRock_03", "HardRock_06", "HardRock_13", "HardRock_17", "HardRock_22" };

    // Màu nền (sRGB) — phẳng, tươi như game hyper casual
    static readonly Color GrassA = Hex("#82BC52"), GrassB = Hex("#72AD47"), ForestFloor = Hex("#4E8538"), Dirt = Hex("#D6AA68");
    static readonly Color SkyTop = Hex("#3F92E8"), Horizon = Hex("#B4DEF7");

    static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

    // ------------------------------------------------------------ Thử cây gói Vegetation Stylized Kit (Lux Art Studios)
    /// <summary>
    /// true = cây giữa bãi đổi hết sang cây gói Lux nhiều màu, rừng viền chỉ <see cref="LuxForestShare"/> là cây Lux
    /// (bảng <see cref="LuxTreePalette"/>); false = cây Pandazole như cũ (backup: Backups/2026-12-07_truoc_cay_Lux).
    /// Material gốc của gói là shader built-in (hồng trong URP) → bản URP riêng ở Art/Environment/Materials/Lux
    /// (lá: shader BeastHunter/StylizedFoliage, thân: URP Lit); không sửa gì trong thư mục gói.
    /// </summary>
    const bool UseLuxTrees = true;
    const string LUX = "Assets/ThirdParty/Vegetation_Stylized_Pack_ByLuxArtStudios/Prefabs/Trees/";
    const string LuxMatDir = MatDir + "/Lux";
    /// <summary>
    /// Cây Lux nhiều màu (tỉ lệ chọn). Giữa bãi: mọi cây Pandazole → bốc ngẫu nhiên từ bảng này (cây to điểm nhấn Tree_22 → J).
    /// Rừng viền: chỉ <see cref="LuxForestShare"/> số cây là cây Lux (bốc từ bảng), còn lại giữ cây Pandazole cũ.
    /// Màu theo material: E / H / J = LUX_S_Tree_04A (xanh lục), B = 02A (ô liu), A = 01A và F / I = 06A (cam), G = 05A (vàng),
    /// C / D = 03A (hồng) — sửa màu trong Art/Environment/Materials/Lux/LUX_*.mat.
    /// </summary>
    static readonly (string name, float w)[] LuxTreePalette =
    {
        ("S_Tree_E", 1.5f), ("S_Tree_H", 1.5f), ("S_Tree_B", 1.5f),   // xanh lục, ô liu
        ("S_Tree_A", 1f), ("S_Tree_F", 0.8f), ("S_Tree_I", 0.8f),     // cam
        ("S_Tree_G", 1.4f),                                           // vàng
        ("S_Tree_C", 0.8f), ("S_Tree_D", 0.7f),                       // hồng
    };
    const string LuxFocalTree = "S_Tree_J";
    /// <summary>Tỉ lệ cây Lux ở rừng viền (còn lại cây Pandazole).</summary>
    const float LuxForestShare = 0.2f;
    static bool placingForest;
    static System.Random luxRnd;   // riêng, không đụng chuỗi ngẫu nhiên của bố cục (rnd)

    static string PickLuxTree()
    {
        float r = (float)luxRnd.NextDouble() * LuxTreePalette.Sum(e => e.w);
        foreach (var (n, w) in LuxTreePalette) if ((r -= w) <= 0f) return n;
        return LuxTreePalette[0].name;
    }

    /// <summary>
    /// true = thay bụi Pandazole ở CỤM GIỮA BÃI (chỗ người chơi nhìn rõ) bằng bụi gói Lux theo bảng (hàng bụi bìa rừng, bụi dưới tán,
    /// chân bệ giữ Pandazole — bụi Lux ~2.3k tris / bụi, 377 bụi Lux = ~870k tris, quá nặng cho mobile) — bảng
    /// <see cref="LuxBushes"/>; false = bụi Pandazole (backup: Backups/2026-12-07_cay_Lux_truoc_bui_Lux).
    /// Bụi Lux thấp, bè và không có collider → giữ đúng cao + bề ngang của bụi cũ (scale ngang riêng), thêm collider khối lồi
    /// (mesh LOD0) ở layer Bush: che tầm nhìn thú, chặn đường NavMesh, đạn xuyên qua — như bụi Pandazole.
    /// </summary>
    const bool UseLuxBushes = true;
    const float LuxBushLift = 1.12f;
    const string LUXB = "Assets/ThirdParty/Vegetation_Stylized_Pack_ByLuxArtStudios/Prefabs/Bushes/";
    /// <summary>Bụi Pandazole → bụi Lux (A, B lá xanh; D xanh có hoa hồng; C ô liu có hoa không dùng).</summary>
    static readonly Dictionary<string, string> LuxBushes = new Dictionary<string, string>
    {
        { "Bush_10", "S_Bush_A" },
        { "Bush_03", "S_Bush_A" },
        { "Bush_12", "S_Bush_B" },
        { "Bush_14", "S_Bush_B" },
        { "Bush_05", "S_Bush_D" },
    };

    static bool luxBushZone;   // đang dựng cụm giữa bãi: chỉ ở đây mới dùng bụi Lux

    /// <summary>Kích thước tối đa texture gói Lux (gốc 2048 — ở 30–120 m không thấy khác, tiết kiệm ~4× bộ nhớ GPU).</summary>
    const int LuxTextureMax = 1024;

    /// <summary>Giảm texture gói Lux xuống <see cref="LuxTextureMax"/> (sửa import setting — backup .meta gốc:
    /// Backups/2026-12-07_truoc_toi_uu_cay). Chỉ reimport ảnh còn lớn hơn.</summary>
    static void LimitLuxTextures()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/ThirdParty/Vegetation_Stylized_Pack_ByLuxArtStudios/Textures" }))
        {
            var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
            if (ti == null) continue;
            bool dirty = false;
            if (ti.maxTextureSize > LuxTextureMax) { ti.maxTextureSize = LuxTextureMax; dirty = true; }
            foreach (var plat in new[] { "Android", "iPhone", "Standalone" })
            {
                var ps = ti.GetPlatformTextureSettings(plat);
                if (ps.overridden && ps.maxTextureSize > LuxTextureMax) { ps.maxTextureSize = LuxTextureMax; ti.SetPlatformTextureSettings(ps); dirty = true; }
            }
            if (dirty) ti.SaveAndReimport();
        }
    }

    /// <summary>Tắt đổ bóng (rừng viền, bụi dưới tán: xa hoặc nằm trong bóng tán — bóng của chúng gần như không thấy).</summary>
    static void NoShadows(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
    }

    static string LuxSource(string name)
    {
        if (UseLuxTrees && name.StartsWith("Tree_"))
        {
            if (placingForest) return luxRnd.NextDouble() < LuxForestShare ? PickLuxTree() : name;
            return name == "Tree_22_Spring" ? LuxFocalTree : PickLuxTree();
        }
        return UseLuxBushes && luxBushZone && LuxBushes.TryGetValue(name, out var b) ? b : name;
    }

    static readonly Dictionary<Material, Material> luxMats = new Dictionary<Material, Material>();

    /// <summary>
    /// Bản URP của material gói Lux. Chỉ chép số từ material gốc khi TẠO MỚI — đã có thì giữ nguyên (màu chỉnh tay trong
    /// LUX_*.mat không bị ghi đè; muốn lấy lại màu gốc thì xoá file LUX_ đó rồi dựng lại). Material shader graph có đích URP
    /// (M_Plant_Atlas — hoa trên bụi) dùng thẳng bản gốc.
    /// </summary>
    static Material LuxMaterial(Material src)
    {
        if (src == null) return null;
        if (luxMats.TryGetValue(src, out var m)) return m;
        if (src.shader != null && src.shader.isSupported && src.shader.name.StartsWith("Shader Graphs/")) return luxMats[src] = src;
        BeastHunterSetup.EnsureFolder(LuxMatDir);
        string path = $"{LuxMatDir}/LUX_{src.name}.mat";
        bool leaf = src.shader != null && src.shader.name == "Custom/S_ShaderTree";
        var shader = Shader.Find(leaf ? "BeastHunter/StylizedFoliage" : "Universal Render Pipeline/Lit");
        m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null)
        {
            if (m.shader != shader) { m.shader = shader; EditorUtility.SetDirty(m); }
            return luxMats[src] = m;
        }
        m = new Material(shader);
        AssetDatabase.CreateAsset(m, path);
        Texture tex = src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : null;
        Color col = src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white;
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", col);
        if (leaf)
        {
            m.SetColor("_FresnelColor", src.GetColor("_FresnelColor"));
            m.SetFloat("_FresnelPower", src.GetFloat("_FresnelPower"));
            m.SetFloat("_Contrast", src.GetFloat("_Contrast"));
            m.SetFloat("_Cutoff", src.HasProperty("_Cutoff") ? src.GetFloat("_Cutoff") : 0.5f);
        }
        else
        {
            var bump = src.HasProperty("_BumpMap") ? src.GetTexture("_BumpMap") : null;
            m.SetTexture("_BumpMap", bump);
            if (bump != null) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            m.SetFloat("_Smoothness", 0.1f);
            m.SetFloat("_Metallic", 0f);
        }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return luxMats[src] = m;
    }

    /// <summary>Cây / bụi Lux vừa đặt: đổi material sang bản URP. Collider — cây: giữ capsule thân (chặn đạn, NavMesh tránh gốc)
    /// + collider tán (mesh LOD0) ở layer Foliage (che tầm nhìn, đạn bay qua); bụi: khối lồi mesh LOD0 ở layer Bush.</summary>
    static void SetupLuxTree(GameObject tree, bool colliders, bool bush = false)
    {
        foreach (var r in tree.GetComponentsInChildren<Renderer>(true))
            r.sharedMaterials = r.sharedMaterials.Select(LuxMaterial).ToArray();
        // Prefab ẩn hẳn cây khi cao < 10% màn hình; Android (chất lượng Medium, lodBias 0.7) → cây ≥ ~90 m biến mất, mở ống ngắm
        // lại hiện, collider vẫn còn (thú nấp sau cây vô hình) → LOD cuối không bao giờ ẩn.
        var lod = tree.GetComponent<LODGroup>();
        if (lod != null && lod.lodCount > 0)
        {
            var lods = lod.GetLODs();
            lods[lods.Length - 1].screenRelativeTransitionHeight = 0f;
            lod.SetLODs(lods);
        }
        if (!colliders) return;
        var lod0 = lod != null && lod.lodCount > 0 ? lod.GetLODs()[0].renderers.FirstOrDefault(r => r != null) : tree.GetComponentInChildren<Renderer>();
        var mf = lod0 != null ? lod0.GetComponent<MeshFilter>() : null;
        if (mf == null || mf.sharedMesh == null) return;
        var go = new GameObject(bush ? "BushCollider" : "FoliageCollider") { layer = bush ? bushLayer : foliageLayer };
        go.transform.SetParent(mf.transform, false);
        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mf.sharedMesh;
        mc.convex = bush;   // bụi: khối đặc (lá thẻ thưa → tia nhìn lọt qua khe)
        if (!bush) crowns++;
    }

    // ------------------------------------------------------------ Prefab
    class Kind
    {
        public GameObject prefab;
        public float minY, height, width;
    }

    static readonly Dictionary<string, Kind> kinds = new Dictionary<string, Kind>();

    static Kind Load(string name)
    {
        if (kinds.TryGetValue(name, out var k)) return k;
        string path = (name.StartsWith("S_Tree_") ? LUX : name.StartsWith("S_Bush_") ? LUXB : name.StartsWith("SM_") || name == "Fir" ? BB : PZ) + name + ".prefab";
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null) throw new System.Exception("Thiếu prefab " + path);
        var toRoot = go.transform.worldToLocalMatrix;   // bounds theo gốc prefab, tính từ mesh
        bool first = true;
        var b = new Bounds();
        // Prefab có LODGroup (gói Lux): chỉ đo LOD0 — LOD xa lệch kích thước làm cây / bụi đặt sai chiều cao
        var lodGroup = go.GetComponent<LODGroup>();
        var lod0 = lodGroup != null && lodGroup.lodCount > 0
            ? new HashSet<Renderer>(lodGroup.GetLODs()[0].renderers.Where(r => r != null)) : null;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            if (lod0 != null && !lod0.Contains(mf.GetComponent<Renderer>())) continue;
            var m = toRoot * mf.transform.localToWorldMatrix;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (first) { b = new Bounds(corner, Vector3.zero); first = false; }
                else b.Encapsulate(corner);
            }
        }
        return kinds[name] = new Kind { prefab = go, minY = b.min.y, height = Mathf.Max(0.01f, b.size.y),
                                        width = Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z)) };
    }

    static float Sink(string name) =>
        name.StartsWith("HardRock") ? 0.12f : name.StartsWith("Log") ? 0.06f : name.StartsWith("Bush") ? 0.06f :
        name.StartsWith("Grass") ? 0.1f : 0.03f;

    static System.Random rnd;
    static float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

    static string Pick((string name, float w)[] list)
    {
        float r = R(0f, list.Sum(e => e.w));
        foreach (var (n, w) in list) if ((r -= w) <= 0f) return n;
        return list[list.Length - 1].name;
    }

    static Terrain terrain;
    static int foliageLayer, bushLayer;
    static int crowns;

    static float Ground(Vector2 xz) => terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + terrain.transform.position.y;

    /// <summary>Đặt prefab cao <paramref name="height"/> m, đáy chạm (lún nhẹ) mặt đất.</summary>
    static GameObject Place(string name, Transform parent, Vector2 xz, float height, float yaw, float tilt = 0f, bool colliders = true)
    {
        string src = LuxSource(name);
        var k = Load(src);
        float s = height / k.height;
        var scale = Vector3.one * s;
        if (src != name && src.StartsWith("S_Bush_"))   // bụi Lux thấp, bè: giữ bề ngang của bụi cũ cùng chiều cao
        {
            var k0 = Load(name);
            float sx = Mathf.Clamp(k0.width * (height / k0.height) / k.width, s * 0.6f, s * 1.6f);
            // khối lồi của collider bỏ ngọn lá nhọn (~85% chiều cao mesh) → cao thêm 12% để chỗ nấp cao như bụi cũ
            scale = new Vector3(sx, s * LuxBushLift, sx);
        }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(k.prefab, parent);
        float y = Ground(xz) - k.minY * scale.y - Sink(name) * height;
        go.transform.SetPositionAndRotation(new Vector3(xz.x, y, xz.y), Quaternion.Euler(R(-tilt, tilt), yaw, R(-tilt, tilt)));
        go.transform.localScale = scale;
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        if (src != name) { if (!colliders) StripColliders(go); SetupLuxTree(go, colliders, src.StartsWith("S_Bush_")); }
        else if (!colliders) StripColliders(go);
        else if (name.StartsWith("Tree")) SplitCrowns(go, y + k.minY * s);
        else if (name.StartsWith("Bush"))   // bụi: đạn xuyên qua (layer Bush), vẫn che tầm nhìn + chặn đường thú
            foreach (var c in go.GetComponentsInChildren<Collider>()) c.gameObject.layer = bushLayer;
        return go;
    }

    /// <summary>
    /// Tán cây (collider không chạm đất) → collider con ở layer Foliage: vẫn che tầm nhìn (thú núp dưới tán),
    /// nhưng đạn bay qua lá và NavMesh bỏ qua (thú đi dưới tán được).
    /// </summary>
    static void SplitCrowns(GameObject tree, float baseY)
    {
        Physics.SyncTransforms();
        var cols = tree.GetComponentsInChildren<MeshCollider>();
        if (cols.Length == 0) return;
        var all = cols[0].bounds;
        foreach (var c0 in cols) all.Encapsulate(c0.bounds);
        float treeR = Mathf.Max(all.extents.x, all.extents.z);
        int trunks = 0;
        foreach (var mc in cols)
        {
            // Thân (gỗ — đạn không xuyên): phần chạm đất VÀ mảnh. Tán lá rủ thấp (cây liễu, cây nón) chạm gần đất nhưng rộng
            // → vẫn là tán (bản trước chỉ xét chạm đất: tán rủ thấp bị coi là thân, chặn đạn)
            var b = mc.bounds;
            if (b.min.y < baseY + 1.2f && Mathf.Max(b.extents.x, b.extents.z) < treeR * 0.45f) { trunks++; continue; }
            var go = new GameObject("FoliageCollider") { layer = foliageLayer };
            go.transform.SetParent(mc.transform, false);
            var c = go.AddComponent<MeshCollider>();
            c.sharedMesh = mc.sharedMesh;
            c.convex = mc.convex;
            Object.DestroyImmediate(mc);
            crowns++;
        }
        if (trunks == 0)   // cây 1 mesh (thân + tán chung): thêm thân capsule để đạn vẫn bị gỗ chặn, NavMesh vẫn tránh gốc
        {
            var trunk = new GameObject("TrunkCollider").AddComponent<CapsuleCollider>();
            trunk.transform.SetParent(tree.transform, false);
            float s = tree.transform.lossyScale.y;
            trunk.radius = Mathf.Max(0.15f, treeR * 0.12f) / s;
            trunk.height = all.size.y * 0.45f / s;
            trunk.center = new Vector3(0f, (baseY - tree.transform.position.y) / s + trunk.height * 0.5f, 0f);
        }
    }

    static void StripColliders(GameObject go)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
    }

    static Vector2 Dir(float deg) => new Vector2(Mathf.Sin(deg * Mathf.Deg2Rad), Mathf.Cos(deg * Mathf.Deg2Rad));
    static float Bearing(Vector2 p) => Mathf.Atan2(p.x, p.y) * Mathf.Rad2Deg;

    /// <summary>Nửa góc (độ) của vùng thú quanh hướng nhìn thẳng: giữa bãi chỉ có cụm cây / đá / bụi và đá nhỏ trong góc này;
    /// ngoài góc là đồng cỏ trống tới bìa rừng (bìa rừng, bụi dưới tán, đồ chân bệ giữ nguyên).</summary>
    const float ConeHalf = 15f;
    /// <summary>Lề cho mép tán / bụi của 1 món ló khỏi góc (độ).</summary>
    const float ConeSlack = 1f;
    /// <summary>Khoảng cách (m) các hàng vật che dàn đều trong góc thú — mỗi màn (khoảng cách thú riêng) đều có chỗ nấp.</summary>
    static readonly float[] RowDistances = { 16f, 27f, 40f, 55f, 72f, 92f };   // bản trước 10 hàng — chê nhiều đá
    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    static float Smooth(float a, float b, float v)
    {
        float t = Mathf.Clamp01((v - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    // ------------------------------------------------------------ Dựng
    public static BeastHunterMapBuilder.Result Build(string scenePath, int animalLayer)
    {
        kinds.Clear();
        luxMats.Clear();
        if (UseLuxTrees || UseLuxBushes) LimitLuxTextures();
        crowns = 0;
        rnd = new System.Random(5);
        luxRnd = new System.Random(11);
        placingForest = false;
        BeastHunterForestBuilder.ConvertPandazoleMaterial();
        foliageLayer = BeastHunterAnimalSetup.EnsureLayer(BeastHunterMapBuilder.FoliageLayerName);
        bushLayer = BeastHunterAnimalSetup.EnsureLayer(BeastHunterMapBuilder.BushLayerName);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var cam = Camera.main;
        SetupSkyAndLight(cam);

        var env = new GameObject("Environment").transform;
        terrain = BuildTerrain();
        terrain.transform.SetParent(env, true);
        RelinkTerrain();

        // 1) Bệ quan sát + trang trí chân bệ
        var hunterPos = new Vector3(0f, PlatformHeight, 0f);
        BuildPlatform(env);
        var deco = new GameObject("PlatformDeco").transform;
        deco.SetParent(env, false);
        Place("Bush_10", deco, new Vector2(-2.3f, 1.1f), 1.3f, 40f);
        Place("Bush_05", deco, new Vector2(2.2f, -1.6f), 1.1f, 0f);
        Place("HardRock_13", deco, new Vector2(2.0f, 1.7f), 0.7f, 75f, 8f);
        Place("HardRock_06", deco, new Vector2(-1.9f, -2.1f), 0.5f, 10f, 8f);

        // 2) Giữa bãi: LayoutCount bố cục sinh ngẫu nhiên (mỗi màn một bố cục — HuntLayouts bật đúng bố cục lúc chạy), mỗi bố
        //    cục có vật che riêng; vật che bìa rừng (bên dưới) dùng chung
        var covers = new List<CoverPoint>();
        var coverRoot = new GameObject("Covers").transform;
        coverRoot.SetParent(env, false);
        var mid = new GameObject("Clusters").transform;
        mid.SetParent(env, false);
        var blocked = new List<(Vector2 p, float r)> { (Vector2.zero, 4f) };
        var tmp = new GameObject("tmp").AddComponent<ShooterController>();
        Vector3 pivot = tmp.pivotOffset, shoulder = tmp.shoulderOffset;
        Object.DestroyImmediate(tmp.gameObject);
        Physics.SyncTransforms();
        var baseline = ClearingVisibility(hunterPos, pivot, shoulder);
        var layouts = new List<BeastHunterMapBuilder.LayoutInfo>();
        luxBushZone = true;
        for (int li = 0; li < LayoutCount; li++)
        {
            var lroot = new GameObject($"Layout_{li + 1:00}").transform;
            lroot.SetParent(mid, false);
            var lcovers = BuildLayout(li, lroot, hunterPos, pivot, shoulder, baseline, blocked);
            layouts.Add(new BeastHunterMapBuilder.LayoutInfo { root = lroot.gameObject, covers = lcovers.ToArray() });
            lroot.gameObject.SetActive(false);
        }
        luxBushZone = false;

        // 3) Bìa rừng: cụm bụi đều nhau (vật che, thú vào / ra bãi) + ForestRows hàng cây vòng cung so le, càng sau càng cao
        //    (đất cũng dốc lên sau bìa rừng) → nhìn từ bệ là bức tường cây kín, không thấy đường chân trời qua kẽ cây
        var forest = new GameObject("Forest").transform;
        forest.SetParent(env, false);
        int edgeCovers = 0, trees = 0, undergrowth = 0;
        for (float deg = -132f; deg <= 132f;)
        {
            float r0 = ForestR(deg) - 4f;
            var c = Dir(deg) * r0;
            var clump = new GameObject($"EdgeBush_{deg:+000;-000}").transform;
            clump.SetParent(forest, false);
            var tang = new Vector2(Dir(deg).y, -Dir(deg).x);
            for (int i = 0; i < 3; i++)
            {
                var p = c + tang * ((i - 1) * 2.2f) + Dir(deg) * R(-0.3f, 0.3f);
                Place(EdgeBushes[rnd.Next(EdgeBushes.Length)], clump, p, R(2.2f, 2.7f), R(0f, 360f));
            }
            if (Mathf.Abs(deg) <= 82f)
            {
                var cp = MakeCover(coverRoot, $"ForestEdge_{deg:+000;-000}", c, clump.gameObject);
                if (cp != null) { cp.edge = true; covers.Add(cp); edgeCovers++; }   // thú vào / ra bãi qua bìa rừng
            }
            // Bụi rậm dưới tán, so le với hàng bụi bìa rừng (sau khe giữa 2 cụm, rồi sau cụm): thú vào rừng vài mét là khuất
            // hẳn (không thấy xuyên kẽ thân cây), vẫn còn lối đi zic-zắc cho NavMesh
            float halfStep = 5f / r0 * Mathf.Rad2Deg;
            foreach (var (ud, depth) in new[] { (deg + halfStep, 3f), (deg, 9.5f) })
            {
                var uc = Dir(ud) * (ForestR(ud) + depth);
                var ut = new Vector2(Dir(ud).y, -Dir(ud).x);
                for (int i = 0; i < 2; i++)
                    NoShadows(Place(EdgeBushes[rnd.Next(EdgeBushes.Length)], forest, uc + ut * ((i - 0.5f) * 2.3f), R(2.4f, 3.0f), R(0f, 360f)));
                undergrowth += 2;
            }
            deg += 10f / r0 * Mathf.Rad2Deg;   // cụm bụi cách đều 10 m
        }
        placingForest = true;
        for (int row = 0; row < ForestRows; row++)
        {
            float step = Mathf.Lerp(14f, 16f, row / Mathf.Max(1f, ForestRows - 1f));   // m giữa 2 cây cùng hàng: hàng sau thưa dần
            float height = 10.5f + row * 4f;                                 // 10.5 / 14.5 m
            float span = row < 3 ? 140f : 128f;
            float dDeg = step / (ForestR(0f) + row * RowGap) * Mathf.Rad2Deg;
            for (float deg = -span + (row % 2) * 0.5f * dDeg; deg <= span;)   // so le với hàng trước
            {
                float rr = ForestR(deg) + row * RowGap + R(-0.8f, 0.8f);
                NoShadows(Place(Pick(row < 3 ? EdgeTrees : BackTrees), forest, Dir(deg) * rr, height * R(0.92f, 1.08f), R(0f, 360f), 2f,
                                colliders: row < ColliderRows));
                trees++;
                deg += step / rr * Mathf.Rad2Deg * R(0.96f, 1.04f);
            }
        }
        placingForest = false;

        // 4) Chi tiết trên đồng cỏ: cỏ (không collider), đá nhỏ lác đác
        var detail = new GameObject("Details").transform;
        detail.SetParent(env, false);
        bool InClearing(Vector2 p, float pad) => Clearings.Any(k => (p - new Vector2(k.x, k.y)).magnitude < k.z + pad);
        bool Free(Vector2 p, float pad)
        {
            foreach (var (q, r) in blocked) if ((p - q).sqrMagnitude < (r + pad) * (r + pad)) return false;
            return PathWeight(p) < 0.05f && p.magnitude < ForestR(Bearing(p)) - 7f;
        }
        int grass = 0, pebbles = 0;
        for (int i = 0; i < 12000 && grass < 380; i++)
        {
            var p = new Vector2(R(-130f, 130f), R(-6f, 125f));
            float r = p.magnitude;
            if (r < 4.5f || rnd.NextDouble() > (r < 25f ? 1f : r < 50f ? 0.35f : 0.12f) || !Free(p, 0.5f)) continue;
            var g = Place(GrassKinds[rnd.Next(GrassKinds.Length)], detail, p, R(0.35f, 0.65f), R(0f, 360f));
            StripColliders(g);
            grass++;
        }
        for (int i = 0; i < 4000 && pebbles < 8; i++)
        {
            var p = new Vector2(R(-30f, 30f), R(14f, 115f));
            if (p.magnitude < 16f || Mathf.Abs(Bearing(p)) > ConeHalf - 1f || !Free(p, 4f) || InClearing(p, 1f)) continue;   // chỉ trong góc thú
            Place(Pebbles[rnd.Next(Pebbles.Length)], detail, p, R(0.5f, 0.9f), R(0f, 360f), 10f);
            blocked.Add((p, 1f));
            pebbles++;
        }

        // 5) Núi nền trong sương
        var bg = new GameObject("Background").transform;
        bg.SetParent(env, false);
        foreach (var (deg, dist, s) in new[] { (-52f, 420f, 5.4f), (-20f, 455f, 6.4f), (8f, 430f, 5.8f), (34f, 445f, 6.3f), (58f, 410f, 5.2f) })
        {
            var p = Dir(deg) * dist;
            var k = Load("SM_Mountain_01");
            var m = (GameObject)PrefabUtility.InstantiatePrefab(k.prefab, bg);
            m.transform.SetPositionAndRotation(new Vector3(p.x, Ground(p) - 10f, p.y), Quaternion.Euler(0f, R(0f, 360f), 0f));
            m.transform.localScale = new Vector3(s, s * 0.55f, s);   // thấp: chỉ ló đỉnh sau bức tường cây (không lộ đường chân trời)
            StripColliders(m);
        }
        Physics.SyncTransforms();
        Debug.Log($"[Meadow] {LayoutCount} bố cục giữa bãi, {trees} cây rừng, {undergrowth} bụi dưới tán, {crowns} tán cây → layer Foliage, {grass} khóm cỏ, {pebbles} đá nhỏ; " +
                  $"{covers.Count} vật che ({edgeCovers} ở bìa rừng)");

        // 6) Vùng săn + camera
        var res = new BeastHunterMapBuilder.Result
        {
            scene = scene, camera = cam, hunterPos = hunterPos, hunterYaw = 0f, platformHeight = PlatformHeight,
            foliageLayer = foliageLayer, bushLayer = bushLayer, covers = covers.ToArray(),
            minDistance = 28f, maxDistance = 120f, maxYaw = 15f, preferred = new Vector2(30f, 115f),   // spawn rải 30–120 m, chỉ trong góc ±15° nhìn thẳng
            clearings = Clearings.Select(k => new Vector4(k.x, Ground(new Vector2(k.x, k.y)), k.y, k.z)).ToArray(),
        };
        res.rangeScale = 1f;   // bãi sâu ~100 m
        res.mapCenter = new Vector3(0f, 0f, 55f);
        res.mapHalfSize = 130f;

        // 7) NavMesh: mỗi bố cục một bản (chỉ bật bố cục đó) — địa hình đi được, mọi vật = Not Walkable, chừa quanh bệ
        RelinkTerrain();
        int navMask = ~((1 << animalLayer) | (1 << 2) | (1 << 5) | (1 << foliageLayer));
        BeastHunterSetup.EnsureFolder(BeastHunterForestBuilder.HuntDir);
        AssetDatabase.DeleteAsset(BeastHunterForestBuilder.HuntDir + "/HuntNavMesh.asset");   // bản 1 bố cục cũ
        var want = new Vector3(0f, 0f, 31f);
        var visLog = new List<string>();
        for (int li = 0; li < layouts.Count; li++)
        {
            for (int k = 0; k < layouts.Count; k++) layouts[k].root.SetActive(k == li);
            Physics.SyncTransforms();
            var nav = Bake(navMask);
            nav.name = $"HuntNavMesh_L{li + 1:00}";
            var inst = NavMesh.AddNavMeshData(nav);
            if (!NavMesh.SamplePosition(want, out var hit, 6f, NavMesh.AllAreas))
                throw new System.Exception($"NavMesh trống giữa bãi ở bố cục {li + 1} (diện tích {NavArea(NavMesh.CalculateTriangulation()):0} m², " +
                                           $"mặt đất tại neo y = {Height(want.x, want.z):0.00}) — báo lại kèm log [Meadow] NavMesh");
            if (li == 0) { res.navAnchor = hit.position; res.zoneCenter = hit.position; }
            float area = NavArea(NavMesh.CalculateTriangulation());
            inst.Remove();
            string navPath = $"{BeastHunterForestBuilder.HuntDir}/{nav.name}.asset";
            AssetDatabase.DeleteAsset(navPath);
            AssetDatabase.CreateAsset(nav, navPath);
            layouts[li].nav = nav;
            var vis = ClearingVisibility(hunterPos, pivot, shoulder);
            visLog.Add($"{li + 1}: {area:F0} m², bãi trống thấy {string.Join("/", vis.Select(v => v.ToString("0")))}%");
        }
        for (int k = 0; k < layouts.Count; k++) layouts[k].root.SetActive(k == 0);   // scene mở ra: bố cục màn 1
        Physics.SyncTransforms();
        res.nav = layouts[0].nav;
        res.layouts = layouts.ToArray();
        res.sharedCovers = covers.ToArray();
        res.covers = covers.Concat(layouts[0].covers).ToArray();
        Debug.Log($"[Meadow] NavMesh theo bố cục — {string.Join(" · ", visLog)}");

        float steepest = 0f;
        for (float a = -res.maxYaw; a <= res.maxYaw; a += 6f)
        {
            var q = Dir(a) * res.minDistance;
            steepest = Mathf.Max(steepest, -Look(hunterPos, pivot, shoulder, new Vector3(q.x, TargetHeight, q.y)).y);
        }
        res.minPitch = -Mathf.Clamp(Mathf.Ceil(steepest + 6f), 30f, 50f);
        res.startLook = Look(hunterPos, pivot, shoulder, new Vector3(1f, 0.9f, 29f));   // bãi trống giữa
        res.startLook = new Vector2(Mathf.Round(res.startLook.x), Mathf.Round(res.startLook.y));

        Debug.Log($"[Meadow] vùng săn {res.minDistance}–{res.maxDistance} m (ưu tiên {res.preferred.x}–{res.preferred.y}), ±{res.maxYaw}°, " +
                  $"rangeScale {res.rangeScale:F2}; neo {res.navAnchor}; cúi tối đa {res.minPitch}°, nhìn đầu ván {res.startLook}");
        Debug.Log($"[Meadow] vật che bìa rừng: {covers.Count}");
        return res;
    }

    /// <summary>
    /// % điểm của từng bãi trống (lưới 1.5 m, cao 0.9 m) nhìn thấy từ camera khi nhìn thẳng vào bãi — chỉ tính vật đang bật.
    /// </summary>
    static float[] ClearingVisibility(Vector3 hunterPos, Vector3 pivot, Vector3 shoulder)
    {
        var res = new float[Clearings.Length];
        for (int i = 0; i < Clearings.Length; i++)
        {
            var k = Clearings[i];
            var c3 = new Vector3(k.x, Ground(new Vector2(k.x, k.y)) + TargetHeight, k.y);
            var lk = Look(hunterPos, pivot, shoulder, c3);
            var eye = hunterPos + pivot + Quaternion.Euler(-lk.y, lk.x, 0f) * shoulder;
            int all = 0, seen = 0;
            for (float dx = -k.z; dx <= k.z; dx += 1.5f)
            for (float dz = -k.z; dz <= k.z; dz += 1.5f)
            {
                var q = new Vector2(k.x + dx, k.y + dz);
                if (dx * dx + dz * dz > k.z * k.z) continue;
                all++;
                if (!Physics.Linecast(eye, new Vector3(q.x, Ground(q) + TargetHeight, q.y))) seen++;
            }
            res[i] = seen * 100f / Mathf.Max(1, all);
        }
        return res;
    }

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

    // ------------------------------------------------------------ Bầu trời, ánh sáng
    static void SetupSkyAndLight(Camera cam)
    {
        BeastHunterSetup.EnsureFolder(MatDir);
        string skyPath = MatDir + "/M_Sky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (sky == null) { sky = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sky, skyPath); }
        sky.shader = Shader.Find("Skybox/Procedural");
        sky.SetFloat("_SunDisk", 0f);
        sky.SetFloat("_AtmosphereThickness", 0.4f);
        sky.SetColor("_SkyTint", SkyTop);
        sky.SetColor("_GroundColor", Horizon);
        sky.SetFloat("_Exposure", 1.25f);
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;

        var sun = Object.FindAnyObjectByType<Light>();
        sun.name = "Sun";
        sun.transform.rotation = Quaternion.Euler(50f, 40f, 0f);   // sau lưng camera, lệch phải: mặt cây phía người chơi sáng
        sun.color = Hex("#FFF1D6");
        sun.intensity = 1.45f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.7f;   // bóng rõ → khối cây / đá nổi hẳn
        RenderSettings.sun = sun;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Hex("#A9CBF2");
        RenderSettings.ambientEquatorColor = Hex("#86A889");
        RenderSettings.ambientGroundColor = Hex("#4F5A3A");   // tối hơn → mặt khuất sẫm, tương phản cao
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = Horizon;
        RenderSettings.fogStartDistance = 90f;    // ít sương: cả bãi (≤ 120 m) rõ nét, rừng nền mờ nhẹ, núi ~430 m mờ ~2/3
        RenderSettings.fogEndDistance = 600f;

        cam.clearFlags = CameraClearFlags.Skybox;
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 900f;
        SetupColorGrading(cam);
    }

    /// <summary>
    /// Chỉnh màu kiểu hyper casual: bật post-process (renderer mobile để postProcessData = null → Volume bị bỏ qua) +
    /// Volume toàn cục tăng tương phản / độ bão hoà (profile Settings/HuntColorGrading.asset, sinh lại mỗi lần Setup Hunt).
    /// </summary>
    static void SetupColorGrading(Camera cam)
    {
        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/URP_Mobile_Renderer.asset");
        if (rd != null && rd.postProcessData == null)
        {
            rd.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            EditorUtility.SetDirty(rd);
        }
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

        const string path = "Assets/Settings/HuntColorGrading.asset";
        var prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (prof == null) { prof = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(prof, path); }
        foreach (var c in prof.components.ToList()) { prof.components.Remove(c); Object.DestroyImmediate(c, true); }
        var ca = prof.Add<ColorAdjustments>(true);
        ca.contrast.Override(8f);       // khối sáng / tối tách rõ
        ca.saturation.Override(6f);     // cỏ, trời, da hổ tươi hơn
        ca.postExposure.Override(0.05f);
        ca.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(ca, prof);
        EditorUtility.SetDirty(prof);
        AssetDatabase.SaveAssets();

        var go = new GameObject("ColorGrading");
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 0f;
        vol.sharedProfile = prof;
    }

    // ------------------------------------------------------------ Địa hình
    static float Height(float x, float z)
    {
        var p = new Vector2(x, z);
        float r = p.magnitude, edge = ForestR(Bearing(p));
        float n1 = Mathf.PerlinNoise(x * 0.035f + 21.3f, z * 0.035f + 4.1f) - 0.5f;
        float n2 = Mathf.PerlinNoise(x * 0.012f + 3.3f, z * 0.012f + 9.9f);
        float y = 0.45f * n1 + Smooth(edge + 4f, edge + 75f, r) * (8f + 14f * n2);   // đồng cỏ gần phẳng; đồi sau bìa rừng
        return Mathf.Lerp(y, 0f, Smooth(14f, 6f, r));                              // chỗ bệ: phẳng y = 0
    }

    static List<(Vector2 a, Vector2 b)> pathSegs;

    static List<(Vector2, Vector2)> PathSegments()
    {
        var segs = new List<(Vector2, Vector2)>();
        foreach (var pts in Paths)
        {
            Vector2 prev = pts[0];
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector2 p0 = pts[Mathf.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Mathf.Min(i + 2, pts.Length - 1)];
                for (int s = 1; s <= 8; s++)
                {
                    float t = s / 8f, t2 = t * t, t3 = t2 * t;
                    var q = 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
                    segs.Add((prev, q));
                    prev = q;
                }
            }
        }
        return segs;
    }

    /// <summary>0..1: mức "đường đất" tại p (đường mòn + khoảng đất quanh bệ).</summary>
    static float PathWeight(Vector2 p)
    {
        pathSegs ??= PathSegments();
        float d = float.MaxValue;
        foreach (var (a, b) in pathSegs)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            d = Mathf.Min(d, (a + ab * t - p).sqrMagnitude);
        }
        d = Mathf.Sqrt(d);
        float half = 1.15f + 0.35f * Mathf.PerlinNoise(p.x * 0.08f + 40f, p.y * 0.08f);
        float path = Smooth(half + 0.45f, half - 0.15f, d);
        float clearing = Smooth(4.6f, 3.4f, p.magnitude);
        return Mathf.Max(path, clearing);
    }

    static TerrainLayer MakeLayer(string name, Color c)
    {
        BeastHunterSetup.EnsureFolder(TexDir);
        string tp = $"{TexDir}/T_{name}.asset", lp = $"{TexDir}/TL_{name}.terrainlayer";
        // Sửa TẠI CHỖ, không xoá + tạo lại: dựng trong Editor đang mở mà xoá asset thì terrain / layer trong bộ nhớ còn trỏ vào
        // texture đã huỷ → mặt đất trắng (batchmode không bị). Chỉ tạo mới khi chưa có / sai định dạng.
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
        bool newTex = tex == null || tex.width != 4 || tex.height != 4 || tex.format != TextureFormat.RGBA32 || !tex.isReadable;
        if (newTex)
        {
            if (tex != null) AssetDatabase.DeleteAsset(tp);
            tex = new Texture2D(4, 4, TextureFormat.RGBA32, true) { name = "T_" + name };
        }
        tex.wrapMode = TextureWrapMode.Repeat;
        c.a = 0f;   // alpha = độ bóng của terrain layer → 0 (mặt cỏ lì)
        tex.SetPixels(Enumerable.Repeat(c, 16).ToArray());
        tex.Apply(true);
        if (newTex) AssetDatabase.CreateAsset(tex, tp);
        else EditorUtility.SetDirty(tex);
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(lp);
        bool newLayer = layer == null;
        if (newLayer) layer = new TerrainLayer();
        layer.diffuseTexture = tex;
        layer.tileSize = new Vector2(8f, 8f);
        layer.smoothness = 0f;
        layer.metallic = 0f;
        if (newLayer) AssetDatabase.CreateAsset(layer, lp);
        else EditorUtility.SetDirty(layer);
        return layer;
    }

    static string terrainPath;

    /// <summary>
    /// Gắn lại TerrainData (asset) cho Terrain + TerrainCollider. Trong Editor đang mở, MeadowTerrain.asset có thể bị import lại
    /// giữa chừng (auto refresh) → TerrainCollider trỏ vào object cũ đã huỷ → NavMesh bake thiếu mặt đất ("NavMesh trống giữa bãi").
    /// </summary>
    static void RelinkTerrain()
    {
        var td = AssetDatabase.LoadAssetAtPath<TerrainData>(terrainPath);
        if (td == null) throw new System.Exception("Không nạp được " + terrainPath);
        if (terrain.terrainData != td) terrain.terrainData = td;
        // layer / texture còn sống (asset vừa import lại thì nạp lại theo đường dẫn) — thiếu là mặt đất trắng
        var layers = td.terrainLayers;
        if (layers == null || layers.Length < 4 || layers.Any(l => l == null || l.diffuseTexture == null))
        {
            td.terrainLayers = new[] { "GrassA", "GrassB", "ForestFloor", "Dirt" }
                .Select(n => AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{TexDir}/TL_{n}.terrainlayer")).ToArray();
            EditorUtility.SetDirty(td);
            Debug.Log("[Meadow] gắn lại terrain layer (texture vừa được import lại)");
        }
        var tc = terrain.GetComponent<TerrainCollider>();
        if (tc.terrainData != td)
        {
            tc.terrainData = td;
            Debug.Log("[Meadow] gắn lại TerrainData cho TerrainCollider (asset vừa được import lại)");
        }
        Physics.SyncTransforms();
    }

    static Terrain BuildTerrain()
    {
        pathSegs = null;
        BeastHunterSetup.EnsureFolder(BeastHunterForestBuilder.HuntDir);
        string path = BeastHunterForestBuilder.HuntDir + "/MeadowTerrain.asset";
        // Dùng lại asset cũ (sửa tại chỗ) — xoá + tạo lại trong Editor đang mở làm terrain trong scene trỏ vào object đã huỷ
        var td = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
        if (td == null)
        {
            td = new TerrainData();
            AssetDatabase.CreateAsset(td, path);   // tạo asset TRƯỚC rồi mới sửa: alphamap (sub-asset) mới được lưu theo
        }
        td.heightmapResolution = 257;
        td.size = TerrainSize;
        int res = td.heightmapResolution;
        var h = new float[res, res];
        for (int zi = 0; zi < res; zi++)
        for (int xi = 0; xi < res; xi++)
        {
            float x = TerrainOrigin.x + xi / (res - 1f) * TerrainSize.x;
            float z = TerrainOrigin.z + zi / (res - 1f) * TerrainSize.z;
            h[zi, xi] = Mathf.Clamp01((Height(x, z) - TerrainOrigin.y) / TerrainSize.y);
        }
        td.SetHeights(0, 0, h);

        td.terrainLayers = new[] { MakeLayer("GrassA", GrassA), MakeLayer("GrassB", GrassB), MakeLayer("ForestFloor", ForestFloor),
                                   MakeLayer("Dirt", Dirt) };
        td.alphamapResolution = 1024;
        int ar = td.alphamapResolution;
        var a = new float[ar, ar, 4];
        for (int zi = 0; zi < ar; zi++)
        for (int xi = 0; xi < ar; xi++)
        {
            float x = TerrainOrigin.x + (xi + 0.5f) / ar * TerrainSize.x;
            float z = TerrainOrigin.z + (zi + 0.5f) / ar * TerrainSize.z;
            var p = new Vector2(x, z);
            float r = p.magnitude;
            float forest = Smooth(ForestR(Bearing(p)) - 7f, ForestR(Bearing(p)) + 1f, r);
            float dirt = r < 110f ? PathWeight(p) * (1f - forest) : 0f;
            float patch = Smooth(0.42f, 0.62f, Mathf.PerlinNoise(x * 0.04f + 70f, z * 0.04f + 30f)) * (1f - forest) * (1f - dirt);
            a[zi, xi, 3] = dirt;
            a[zi, xi, 2] = forest * (1f - dirt);
            a[zi, xi, 1] = patch;
            a[zi, xi, 0] = Mathf.Max(0f, 1f - dirt - forest * (1f - dirt) - patch);
        }
        td.SetAlphamaps(0, 0, a);
        EditorUtility.SetDirty(td);
        AssetDatabase.SaveAssets();
        terrainPath = path;
        td = AssetDatabase.LoadAssetAtPath<TerrainData>(path) ?? td;   // Editor có thể vừa import lại asset → lấy bản đang nạp

        var go = Terrain.CreateTerrainGameObject(td);
        go.name = "Terrain";
        go.transform.position = TerrainOrigin;
        var t = go.GetComponent<Terrain>();
        string matPath = MatDir + "/M_Terrain.mat";
        BeastHunterSetup.EnsureFolder(MatDir);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            AssetDatabase.CreateAsset(mat, matPath);
        }
        t.materialTemplate = mat;
        t.heightmapPixelError = 4f;
        t.basemapDistance = 400f;
        t.drawInstanced = true;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
        return t;
    }

    // ------------------------------------------------------------ Bệ quan sát: tháp săn bằng gỗ (dựng bằng khối cơ bản)
    /// <summary>
    /// Tháp săn gỗ: sàn ván vuông 2·PlatformHalf, mặt sàn đúng PlatformHeight (thợ săn đứng ở gốc toạ độ, nhìn +Z); 4 chân gỗ tròn
    /// xoè ra dưới đất + giằng chéo / ngang, dây buộc ở khớp; lan can trước + hai bên cao 0.95 m (thấp hơn tia camera ~1.25 m
    /// khi cúi −30° — không che tầm ngắm), sau lưng để trống + thang leo; tấm da hổ vắt lan can trước, thảm da dưới chân.
    /// Mọi khối layer Ignore Raycast, không collider (không chắn tia ngắm / tầm nhìn / NavMesh).
    /// </summary>
    static void BuildPlatform(Transform parent)
    {
        var root = new GameObject("ObservationPlatform").transform;
        root.SetParent(parent, false);
        root.gameObject.layer = 2;
        var log = PlatMat("M_PlatformLog", "#7A5233");
        var plankA = PlatMat("M_PlatformPlank", "#A8743F");
        var plankB = PlatMat("M_PlatformPlank2", "#93643A");
        var rope = PlatMat("M_PlatformRope", "#D2B27A");
        var fur = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Characters/Hunter/Materials/M_Fur.mat") ?? PlatMat("M_PlatformFur", "#E0862C");
        var stripe = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Characters/Hunter/Materials/M_Hair.mat") ?? PlatMat("M_PlatformStripe", "#241A14");
        const float H = PlatformHeight, half = PlatformHalf, bottom = -0.5f;
        const float topIn = half - 0.1f, footOut = half + 0.45f, rail = 0.95f;

        // điểm trên chân (sx, sz = ±1) ở độ cao y: chân xoè từ footOut dưới đất vào topIn ở mặt sàn
        Vector3 Leg(float sx, float sz, float y)
        {
            float k = Mathf.Lerp(footOut, topIn, Mathf.InverseLerp(bottom, H, y));
            return new Vector3(sx * k, y, sz * k);
        }

        // Chân + cột lan can + dây buộc
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sz in new[] { -1f, 1f })
        {
            Beam(root, Leg(sx, sz, bottom), Leg(sx, sz, H), 0.11f, log);
            Beam(root, Leg(sx, sz, H - 0.05f), Leg(sx, sz, H) + Vector3.up * (rail + 0.06f), 0.075f, log);
            Part(root, PrimitiveType.Cylinder, Leg(sx, sz, H - 0.32f), new Vector3(0.27f, 0.05f, 0.27f), Quaternion.identity, rope);
            Part(root, PrimitiveType.Cylinder, Leg(sx, sz, 2.1f), new Vector3(0.28f, 0.045f, 0.28f), Quaternion.identity, rope);
        }
        // Giằng: ngang ở 2.1 m + chéo X ở 2 tầng, cả 4 mặt
        var sides = new[] { (new Vector2(-1f, 1f), new Vector2(1f, 1f)), (new Vector2(-1f, -1f), new Vector2(1f, -1f)),
                            (new Vector2(-1f, -1f), new Vector2(-1f, 1f)), (new Vector2(1f, -1f), new Vector2(1f, 1f)) };
        foreach (var (a, b) in sides)
        {
            Beam(root, Leg(a.x, a.y, 2.1f), Leg(b.x, b.y, 2.1f), 0.065f, log);
            Beam(root, Leg(a.x, a.y, 0.25f), Leg(b.x, b.y, 2.0f), 0.055f, log);
            Beam(root, Leg(b.x, b.y, 0.25f), Leg(a.x, a.y, 2.0f), 0.055f, log);
            Beam(root, Leg(a.x, a.y, 2.25f), Leg(b.x, b.y, H - 0.35f), 0.05f, log);
            Beam(root, Leg(b.x, b.y, 2.25f), Leg(a.x, a.y, H - 0.35f), 0.05f, log);
            // khung sàn
            Beam(root, Leg(a.x, a.y, H - 0.2f) * 1f + new Vector3(a.x, 0f, a.y) * 0.08f, Leg(b.x, b.y, H - 0.2f) + new Vector3(b.x, 0f, b.y) * 0.08f, 0.1f, log);
        }
        // Sàn ván chạy ngang (trái–phải), xen 2 màu, lệch nhẹ
        const int planks = 9;
        float pitch = half * 2f / planks;
        for (int i = 0; i < planks; i++)
        {
            float z = -half + pitch * (i + 0.5f);
            float jitter = (i * 37 % 7 - 3) * 0.012f;
            Part(root, PrimitiveType.Cube, new Vector3(jitter, H - 0.045f, z), new Vector3(half * 2f + 0.16f, 0.09f, pitch - 0.025f),
                 Quaternion.Euler(0f, (i % 3 - 1) * 0.8f, 0f), i % 2 == 0 ? plankA : plankB);
        }
        // Lan can: trước + hai bên (sau lưng để trống — chỗ thang)
        var top = new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f) };
        for (int e = 0; e < 3; e++)
        {
            var a = e == 0 ? top[0] : e == 1 ? top[1] : top[3];
            var b = e == 0 ? top[1] : e == 1 ? top[2] : top[0];
            foreach (float y in new[] { rail, rail * 0.5f })
                Beam(root, Leg(a.x, a.y, H) + Vector3.up * y, Leg(b.x, b.y, H) + Vector3.up * y, y > 0.6f ? 0.07f : 0.055f, log);
        }
        // Thang sau lưng: 2 thanh dọc + bậc
        var ladTop = new Vector3(0f, H + 0.75f, -half - 0.05f);
        var ladBot = new Vector3(0f, bottom + 0.2f, -half - 1.75f);
        foreach (float sx in new[] { -0.3f, 0.3f })
            Beam(root, ladBot + Vector3.right * sx, ladTop + Vector3.right * sx, 0.055f, log);
        for (float y = 0.25f; y < H - 0.05f; y += 0.38f)
        {
            float t = Mathf.InverseLerp(ladBot.y, ladTop.y, y);
            var c = Vector3.Lerp(ladBot, ladTop, t);
            Beam(root, c + Vector3.left * 0.3f, c + Vector3.right * 0.3f, 0.035f, log);
        }
        // Tấm da hổ vắt lan can trước (phần trên nằm trên tay vịn, phần rủ ra ngoài) + 3 vằn
        float fz = Leg(1f, 1f, H).z;
        Part(root, PrimitiveType.Cube, new Vector3(0.25f, H + rail + 0.08f, fz), new Vector3(1.0f, 0.04f, 0.3f), Quaternion.identity, fur);
        var drape = Part(root, PrimitiveType.Cube, new Vector3(0.25f, H + rail - 0.2f, fz + 0.16f), new Vector3(1.0f, 0.55f, 0.04f),
                         Quaternion.Euler(-8f, 0f, 0f), fur);
        for (int i = 0; i < 3; i++)
        {
            var st = Part(root, PrimitiveType.Cube, Vector3.zero, Vector3.one, Quaternion.identity, stripe);
            st.transform.SetParent(drape.transform, false);
            st.transform.localPosition = new Vector3(-0.3f + i * 0.3f, 0.05f, 0.6f);
            st.transform.localRotation = Quaternion.Euler(0f, 0f, (i - 1) * 12f);
            st.transform.localScale = new Vector3(0.06f, 0.75f, 0.4f);
        }
        // Thảm da dưới chân thợ săn
        Part(root, PrimitiveType.Cylinder, new Vector3(0f, H + 0.008f, 0.05f), new Vector3(1.15f, 0.008f, 0.85f), Quaternion.Euler(0f, 12f, 0f), fur);

        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer = 2;   // Ignore Raycast: không chắn tia ngắm / tầm nhìn
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        }
    }

    static Material PlatMat(string name, string hex)
    {
        BeastHunterSetup.EnsureFolder(MatDir);
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        ColorUtility.TryParseHtmlString(hex, out var c);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", 0.08f);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Khối cơ bản không collider.</summary>
    static GameObject Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Quaternion rot, Material m)
    {
        var g = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.SetLocalPositionAndRotation(pos, rot);
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = m;
        return g;
    }

    /// <summary>Thanh gỗ tròn (cylinder) nối a → b, bán kính r.</summary>
    static GameObject Beam(Transform parent, Vector3 a, Vector3 b, float r, Material m)
    {
        var d = b - a;
        return Part(parent, PrimitiveType.Cylinder, (a + b) * 0.5f, new Vector3(r * 2f, d.magnitude * 0.5f, r * 2f),
                    Quaternion.FromToRotation(Vector3.up, d.normalized), m);
    }

    // ------------------------------------------------------------ Vật che
    /// <summary>CoverPoint tại tâm cụm: bán kính / chiều cao đo từ collider rắn (thân, bụi, đá — không tính tán lá).</summary>
    static CoverPoint MakeCover(Transform parent, string name, Vector2 c, GameObject root)
    {
        Physics.SyncTransforms();
        var center = new Vector3(c.x, Ground(c), c.y);
        float rad = 0.5f, top = 0f;
        foreach (var col in root.GetComponentsInChildren<Collider>())
        {
            if (col.gameObject.layer == foliageLayer) continue;
            var b = col.bounds;
            rad = Mathf.Max(rad, Flat(b.center - center).magnitude + Mathf.Min(b.extents.x, b.extents.z));
            top = Mathf.Max(top, b.max.y - center.y);
        }
        if (top < 1.2f) return null;
        var go = new GameObject("Cover_" + name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        var cp = go.AddComponent<CoverPoint>();
        cp.radius = rad;
        cp.height = top;
        return cp;
    }

    // ------------------------------------------------------------ NavMesh
    static NavMeshData Bake(int mask)
    {
        var bounds = new Bounds(new Vector3(0f, 12f, 60f), new Vector3(340f, 90f, 300f));
        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(bounds, mask, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
        // Mặt đất KHÔNG lấy từ terrain (TerrainCollider / asset MeadowTerrain.asset): asset bị xoá + tạo lại mỗi lần dựng, Editor
        // đang mở import lại nó vào lúc không cố định → lúc thì thiếu nguồn terrain (493 nguồn), lúc có nguồn mà dữ liệu hỏng →
        // "NavMesh trống giữa bãi" (lặp 3 lần; batchmode không bao giờ bị). Thay bằng lưới tam giác tính thẳng từ Height() —
        // đúng các điểm heightmap của terrain (GroundNavMesh), không phụ thuộc asset nào.
        sources.RemoveAll(s => s.shape == NavMeshBuildSourceShape.Terrain);
        for (int i = 0; i < sources.Count; i++)
        {
            var s = sources[i];
            s.area = 1;   // Not Walkable: thú đi vòng, không leo lên đá / bụi / thân cây
            sources[i] = s;
        }
        sources.Add(new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Mesh, area = 0, sourceObject = GroundNavMesh(bounds), transform = Matrix4x4.identity,
        });
        sources.Add(new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.ModifierBox, area = 1,
            size = new Vector3(HunterClear * 2f, 60f, HunterClear * 2f),
            transform = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one),
        });
        var settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 0.6f;
        settings.agentHeight = 1.8f;
        settings.agentSlope = 38f;
        settings.agentClimb = 0.35f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = 0.3f;
        settings.overrideTileSize = true;
        settings.tileSize = 128;
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        data.name = "HuntNavMesh";
        Debug.Log($"[Meadow] NavMesh: {sources.Count} nguồn");
        return data;
    }

    /// <summary>
    /// Mặt đất cho NavMesh: lưới tam giác tại đúng các điểm heightmap của terrain (257 × 257 trên <see cref="TerrainSize"/>,
    /// độ cao = <see cref="Height"/> kẹp như BuildTerrain), chỉ phần nằm trong <paramref name="b"/>. Mặt tam giác hướng lên.
    /// </summary>
    static Mesh GroundNavMesh(Bounds b)
    {
        const int res = 257;   // = td.heightmapResolution trong BuildTerrain
        float dx = TerrainSize.x / (res - 1), dz = TerrainSize.z / (res - 1);
        int x0 = Mathf.Max(0, Mathf.FloorToInt((b.min.x - TerrainOrigin.x) / dx));
        int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((b.max.x - TerrainOrigin.x) / dx));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((b.min.z - TerrainOrigin.z) / dz));
        int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((b.max.z - TerrainOrigin.z) / dz));
        int nx = x1 - x0 + 1, nz = z1 - z0 + 1;
        var v = new Vector3[nx * nz];
        for (int j = 0; j < nz; j++)
        for (int i = 0; i < nx; i++)
        {
            float x = TerrainOrigin.x + (x0 + i) * dx, z = TerrainOrigin.z + (z0 + j) * dz;
            float h01 = Mathf.Clamp01((Height(x, z) - TerrainOrigin.y) / TerrainSize.y);
            v[j * nx + i] = new Vector3(x, TerrainOrigin.y + h01 * TerrainSize.y, z);
        }
        var t = new int[(nx - 1) * (nz - 1) * 6];
        int k = 0;
        for (int j = 0; j < nz - 1; j++)
        for (int i = 0; i < nx - 1; i++)
        {
            int a = j * nx + i, c = a + nx;
            t[k++] = a; t[k++] = c; t[k++] = c + 1;       // nhìn từ trên: chiều kim đồng hồ → mặt hướng lên
            t[k++] = a; t[k++] = c + 1; t[k++] = a + 1;
        }
        var m = new Mesh { name = "NavGround", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.vertices = v;
        m.triangles = t;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static float NavArea(NavMeshTriangulation tri)
    {
        float a = 0f;
        for (int t = 0; t < tri.indices.Length; t += 3)
            a += Vector3.Cross(tri.vertices[tri.indices[t + 1]] - tri.vertices[tri.indices[t]],
                               tri.vertices[tri.indices[t + 2]] - tri.vertices[tri.indices[t]]).magnitude * 0.5f;
        return a;
    }
}

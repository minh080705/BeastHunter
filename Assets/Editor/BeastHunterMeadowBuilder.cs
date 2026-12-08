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

public static partial class BeastHunterMeadowBuilder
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

}

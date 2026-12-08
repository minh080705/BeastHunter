// BeastHunterForestBuilder.cs — bãi săn cho scene Hunt, sinh bằng code (gọi từ BeastHunterHuntSetup).
//   Terrain 400×420 m: thợ săn đứng trên gò nhỏ (y = 0) nhìn xuống thung lũng cỏ (y ≈ −2.5), hai bên và phía xa là đồi rừng.
//   Rừng: chỉ trong quạt camera nhìn được (thợ săn không quay ra sau), dày ở bìa rừng, thưa dần vào trong.
//   Vật che giữa bãi (CoverPoint): cụm đá lớn, bụi rậm, cụm cây, cây đổ; vách đá ở mép bãi; điểm che dọc bìa rừng.
//   Prefab: BluBlu (đá rêu, vách đá, núi, cây đổ, thông Fir, cỏ) + Pandazole (cây, bụi, đá nhỏ, khúc gỗ — 1 material).
//   NavMesh bake bằng UnityEngine.AI.NavMeshBuilder (không cần package): mọi vật cản = Not Walkable, chừa vùng quanh thợ săn.

using System;
using System.Collections.Generic;
using System.Linq;
using BeastHunter.Animals;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

public static class BeastHunterForestBuilder
{
    public const string HuntDir = "Assets/Scenes/Hunt";
    const string BB = "Assets/ThirdParty/BluBlu Games/Low Poly Forest Mini Pack/Prefabs/";
    const string PZ = "Assets/ThirdParty/Pandazole_Ultimate_Pack/Pandazole Nature Environment Pack/Prefabs/";
    const string PandaMatPath = "Assets/ThirdParty/Pandazole_Ultimate_Pack/Pandazole Nature Environment Pack/Materials/PandaMat.mat";
    const string LayerDir = "Assets/ThirdParty/BluBlu Games/Low Poly Forest Mini Pack/Textures/TerrainLayers/";

    public static readonly Vector3 TerrainOrigin = new Vector3(-200f, -15f, -70f);
    public static readonly Vector3 TerrainSize = new Vector3(400f, 75f, 420f);
    public static readonly Bounds NavBounds = new Bounds(new Vector3(0f, 10f, 112f), new Vector3(340f, 90f, 330f));

    // ------------------------------------------------------------ Danh mục prefab
    class Kind
    {
        public GameObject prefab;
        public Vector2 scale;
        public float weight, sink;   // sink: lún xuống đất theo tỉ lệ chiều cao
        public float minY, height, radius;
    }

    static Kind K(string path, float s0, float s1, float w = 1f, float sink = 0.02f)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null) throw new Exception("Thiếu prefab " + path);
        // bounds theo toạ độ gốc prefab, tính từ mesh (Renderer.bounds của prefab asset không tin được)
        var toRoot = go.transform.worldToLocalMatrix;
        bool first = true;
        var b = new Bounds();
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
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
        return new Kind { prefab = go, scale = new Vector2(s0, s1), weight = w, sink = sink, minY = b.min.y, height = b.size.y,
                          radius = Mathf.Max(b.extents.x, b.extents.z) };
    }

    static Kind[] forestTrees, meadowTrees, bushes, bigRocks, smallRocks, logs, stumps, grass, walls, mountains;

    static void LoadKinds()
    {
        string T(int i) => $"{PZ}Tree_{i:00}_Spring.prefab";
        forestTrees = new[]
        {
            K(BB + "Fir.prefab", 1.3f, 1.9f, 3f), K(T(2), 1.8f, 2.5f, 2.5f), K(T(4), 1.1f, 1.5f, 2f), K(T(1), 1.8f, 2.4f, 0.8f),
            K(T(5), 1.5f, 2f, 1f), K(T(14), 1.4f, 1.8f, 0.6f), K(T(19), 1.6f, 2f, 0.6f), K(T(22), 1.2f, 1.5f, 0.5f),
        };
        meadowTrees = new[]
        {
            K(BB + "Fir.prefab", 1.2f, 1.6f, 2f), K(T(2), 1.7f, 2.2f, 2f), K(T(4), 1.1f, 1.4f, 1.5f), K(T(5), 1.4f, 1.8f, 1.2f),
            K(T(19), 1.5f, 1.9f, 1f), K(T(14), 1.3f, 1.7f, 0.8f), K(BB + "SM_Tree_Green.prefab", 1f, 1.2f, 0.5f),
        };
        string Bu(int i) => $"{PZ}Bush_{i:00}.prefab";
        bushes = new[] { K(Bu(3), 1.7f, 2.4f, 2f), K(Bu(5), 1.6f, 2.2f, 2f), K(Bu(10), 1.6f, 2.3f, 2f), K(Bu(14), 1.4f, 2f, 1.5f),
                         K(Bu(12), 1.4f, 1.9f, 0.6f), K(Bu(9), 1.5f, 2f, 0.6f) };
        string HR(int i) => $"{PZ}HardRock_{i:00}.prefab";
        bigRocks = new[]
        {
            K(BB + "SM_Rock_01.prefab", 0.8f, 1.15f, 1.5f, 0.15f), K(BB + "SM_Rock_03.prefab", 0.55f, 0.8f, 1f, 0.2f),
            K(BB + "SM_Rock_04.prefab", 0.45f, 0.65f, 1f, 0.15f), K(BB + "SM_Rock_05.prefab", 1.3f, 1.8f, 1f, 0.15f),
            K(HR(8), 2.2f, 3f, 1f, 0.12f), K(HR(27), 1.8f, 2.4f, 1f, 0.12f), K(HR(16), 2.2f, 3f, 0.8f, 0.12f),
        };
        smallRocks = new[] { K(HR(3), 1f, 1.6f), K(HR(6), 1f, 1.6f), K(HR(13), 1f, 1.5f), K(HR(22), 1f, 1.4f),
                             K(BB + "SM_Rock_06.prefab", 0.6f, 1f), K(BB + "SM_Rock_07.prefab", 0.7f, 1.1f) };
        foreach (var k in smallRocks) k.sink = 0.2f;
        logs = new[] { K(BB + "SM_FallenTree.prefab", 1.3f, 1.6f, 2f, 0.05f), K($"{PZ}Log_01.prefab", 1.9f, 2.4f, 1f, 0.05f),
                       K($"{PZ}Log_02.prefab", 1.9f, 2.4f, 1f, 0.05f), K($"{PZ}Log_04.prefab", 1.9f, 2.3f, 1f, 0.05f) };
        stumps = new[] { K(BB + "SM_Stump_01.prefab", 1f, 1.4f, 1f, 0.05f), K($"{PZ}Log_06.prefab", 1.2f, 1.6f, 1f, 0.05f),
                         K($"{PZ}Log_07.prefab", 1.1f, 1.5f, 0.7f, 0.05f) };
        grass = new[] { K(BB + "SM_Grass_01.prefab", 0.9f, 1.5f), K(BB + "SM_Grass_02.prefab", 0.9f, 1.4f) };
        walls = new[] { K(BB + "SM_RockWall_01.prefab", 0.6f, 0.8f, 1f, 0.12f), K(BB + "SM_RockWall_02.prefab", 0.6f, 0.8f, 1f, 0.12f) };
        mountains = new[] { K(BB + "SM_Mountain_01.prefab", 4f, 6f, 1f, 0.03f) };
    }

    // ------------------------------------------------------------ Ngẫu nhiên, chiếm chỗ
    static System.Random rnd;
    static float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
    static float R(Vector2 v) => R(v.x, v.y);

    static Kind Pick(Kind[] kinds)
    {
        float sum = kinds.Sum(k => k.weight), r = R(0f, sum);
        foreach (var k in kinds) if ((r -= k.weight) <= 0f) return k;
        return kinds[kinds.Length - 1];
    }

    class Occupancy
    {
        const float Cell = 4f;
        readonly Dictionary<(int, int), List<(Vector2 p, float r)>> cells = new Dictionary<(int, int), List<(Vector2, float)>>();

        public bool Free(Vector2 p, float r)
        {
            int cx = Mathf.FloorToInt(p.x / Cell), cy = Mathf.FloorToInt(p.y / Cell);
            int span = Mathf.CeilToInt((r + 9f) / Cell);
            for (int dx = -span; dx <= span; dx++)
            for (int dy = -span; dy <= span; dy++)
                if (cells.TryGetValue((cx + dx, cy + dy), out var l))
                    foreach (var (q, qr) in l)
                        if ((q - p).sqrMagnitude < (r + qr) * (r + qr)) return false;
            return true;
        }

        public void Add(Vector2 p, float r)
        {
            var key = (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell));
            if (!cells.TryGetValue(key, out var l)) cells[key] = l = new List<(Vector2, float)>();
            l.Add((p, r));
        }
    }

    static Occupancy occ;
    static Terrain terrain;

    // ------------------------------------------------------------ Địa hình
    static float Smooth(float a, float b, float v)
    {
        float t = Mathf.Clamp01((v - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    /// <summary>Bìa rừng hai bên (|x|) theo z, và phía xa (z) theo x.</summary>
    static float EdgeX(float z) => 72f + 18f * (Mathf.PerlinNoise(z * 0.03f, 3.3f) - 0.5f);
    static float EdgeZ(float x) => 158f + 28f * (Mathf.PerlinNoise(x * 0.025f, 8.8f) - 0.5f);

    /// <summary>Độ sâu vào rừng (m): &gt; 0 là trong rừng.</summary>
    static float ForestDepth(float x, float z) => Mathf.Max(Mathf.Abs(x) - EdgeX(z), z - EdgeZ(x));

    static float Height(float x, float z)
    {
        float n1 = Mathf.PerlinNoise(x * 0.018f + 31.7f, z * 0.018f + 12.3f) - 0.5f;
        float n2 = Mathf.PerlinNoise(x * 0.055f + 5.1f, z * 0.055f + 77.7f) - 0.5f;
        float floor = -2.5f + 2.4f * n1 + 0.7f * n2;                    // đáy thung lũng nhấp nhô
        float side = Smooth(68f, 185f, Mathf.Abs(x)) * (14f + 10f * n1);   // sườn đồi hai bên
        float far = Smooth(140f, 330f, z) * (20f + 12f * n2 + 8f * n1);    // đồi phía xa
        float back = Smooth(-10f, -60f, z) * 6f;
        float y = floor + side + far + back;
        float knoll = Smooth(24f, 7f, Mathf.Sqrt(x * x + z * z));           // gò thợ săn đứng: phẳng ở y = 0
        return Mathf.Lerp(y, 0f, knoll);
    }

    static float Ground(Vector2 xz) => terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + terrain.transform.position.y;

    static Terrain BuildTerrain()
    {
        BeastHunterSetup.EnsureFolder(HuntDir);
        string path = HuntDir + "/HuntTerrain.asset";
        AssetDatabase.DeleteAsset(path);
        var td = new TerrainData { heightmapResolution = 257 };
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

        var layers = new[]
        {
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(LayerDir + "GrassPolygon.terrainlayer"),
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(LayerDir + "TL_Grass_02.terrainlayer"),
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(LayerDir + "SandPolygon_01.terrainlayer"),
        };
        td.terrainLayers = layers;
        td.alphamapResolution = 256;
        int ar = td.alphamapResolution;
        var a = new float[ar, ar, 3];
        for (int zi = 0; zi < ar; zi++)
        for (int xi = 0; xi < ar; xi++)
        {
            float x = TerrainOrigin.x + (xi + 0.5f) / ar * TerrainSize.x;
            float z = TerrainOrigin.z + (zi + 0.5f) / ar * TerrainSize.z;
            float dark = Mathf.Clamp01(Smooth(-6f, 10f, ForestDepth(x, z)) +
                                       0.5f * Smooth(0.55f, 0.75f, Mathf.PerlinNoise(x * 0.04f + 9f, z * 0.04f)));
            float sand = Smooth(0.72f, 0.82f, Mathf.PerlinNoise(x * 0.06f + 50f, z * 0.06f + 20f)) * (1f - dark) * 0.8f;
            float r = Mathf.Sqrt(x * x + z * z);
            sand = Mathf.Max(sand, Smooth(6f, 2.5f, r) * 0.7f);   // đất trống chỗ thợ săn đứng
            a[zi, xi, 2] = sand;
            a[zi, xi, 1] = dark * (1f - sand);
            a[zi, xi, 0] = 1f - a[zi, xi, 1] - sand;
        }
        td.SetAlphamaps(0, 0, a);
        AssetDatabase.CreateAsset(td, path);

        var go = Terrain.CreateTerrainGameObject(td);
        go.name = "Terrain";
        go.transform.position = TerrainOrigin;
        var t = go.GetComponent<Terrain>();
        var matPath = "Assets/Art/Environment/Materials/M_Terrain.mat";
        BeastHunterSetup.EnsureFolder("Assets/Art/Environment/Materials");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            AssetDatabase.CreateAsset(mat, matPath);
        }
        t.materialTemplate = mat;
        t.heightmapPixelError = 6f;
        t.basemapDistance = 250f;
        t.drawInstanced = true;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
        return t;
    }

    // ------------------------------------------------------------ Đặt prefab
    static GameObject Place(Kind k, Transform parent, Vector2 xz, float? yaw = null, float? scale = null, float tilt = 0f)
    {
        float s = scale ?? R(k.scale);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(k.prefab, parent);
        float y = Ground(xz) - k.minY * s - k.sink * k.height * s;
        go.transform.SetPositionAndRotation(new Vector3(xz.x, y, xz.y),
            Quaternion.Euler(R(-tilt, tilt), yaw ?? R(0f, 360f), R(-tilt, tilt)));
        go.transform.localScale = Vector3.one * s;
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        return go;
    }

    static bool InTerrain(Vector2 p, float margin = 4f) =>
        p.x > TerrainOrigin.x + margin && p.x < TerrainOrigin.x + TerrainSize.x - margin &&
        p.y > TerrainOrigin.z + margin && p.y < TerrainOrigin.z + TerrainSize.z - margin;

    /// <summary>Trong quạt camera nhìn được (thợ săn quay tối đa ~±100°, không nhìn ra sau).</summary>
    static bool InViewFan(Vector2 p) => p.y > -20f && Mathf.Abs(Mathf.Atan2(p.x, Mathf.Max(p.y, 0.01f)) * Mathf.Rad2Deg) < 108f;

    // ------------------------------------------------------------ Dựng bãi săn
    public static (Terrain terrain, CoverPoint[] covers) Build(Transform env, int seed = 7)
    {
        ConvertPandazoleMaterial();
        LoadKinds();
        rnd = new System.Random(seed);
        occ = new Occupancy();
        terrain = BuildTerrain();
        occ.Add(Vector2.zero, 22f);   // chỗ thợ săn đứng + tầm nhìn gần

        var covers = new List<CoverPoint>();
        var coverRoot = new GameObject("Covers").transform;
        coverRoot.SetParent(env, false);

        // 1) Vách đá ở mép bãi (vật che lớn)
        foreach (var (x, z, yaw) in new[] { (-64f, 104f, 75f), (60f, 62f, -100f), (-28f, 150f, 10f) })
        {
            var c = NewCover(coverRoot, "Cliff", new Vector2(x, z));
            Place(Pick(walls), c.transform, new Vector2(x, z), yaw);
            Place(Pick(bushes), c.transform, new Vector2(x, z) + Rot(yaw + 90f) * 6.5f);
            Place(Pick(smallRocks), c.transform, new Vector2(x, z) + Rot(yaw - 70f) * 6f);
            Finish(c, covers, 9f);
        }

        // 2) Cụm vật che giữa bãi
        var meadow = Scatter(2500, 9f, p =>
            Mathf.Abs(p.x) < EdgeX(p.y) - 9f && p.y > 30f && p.y < EdgeZ(p.x) - 9f && p.magnitude > 30f ? 1f : 0f,
            new Rect(-80f, 25f, 160f, 160f), 26);
        int ci = 0;
        foreach (var p in meadow)
        {
            float r = R(0f, 1f);
            string type = r < 0.3f ? "Rocks" : r < 0.55f ? "Bushes" : r < 0.85f ? "Trees" : "Log";
            var c = NewCover(coverRoot, $"{type}_{ci++:00}", p);
            BuildCluster(type, c.transform, p);
            Finish(c, covers, 6f);
        }

        // 3) Rừng (bìa dày, vào trong thưa) + bụi bìa rừng + điểm che dọc bìa rừng
        var forest = new GameObject("Forest").transform;
        forest.SetParent(env, false);
        var edgeBush = Scatter(5000, 2.3f, p => ForestDepth(p.x, p.y) is var d && d > -5f && d < 7f && InViewFan(p) ? 0.85f : 0f,
                               TerrainRect(), 400);
        foreach (var p in edgeBush) Place(Pick(bushes), forest, p);
        var trees = Scatter(16000, 3.4f, p =>
        {
            if (!InViewFan(p)) return 0f;
            float d = ForestDepth(p.x, p.y);
            return d < -2f ? 0f : d < 30f ? 0.95f : d < 65f ? 0.45f : 0.12f;
        }, TerrainRect(), 900);
        foreach (var p in trees) Place(Pick(forestTrees), forest, p, tilt: 2f);
        int fi = 0;
        foreach (var e in ForestEdgePoints(16f))
        {
            var c = NewCover(coverRoot, $"ForestEdge_{fi++:00}", e);
            c.radius = 3.5f;
            c.height = 3f;
            covers.Add(c);
        }

        // 4) Chi tiết: bụi lẻ, đá nhỏ, gốc cây, cỏ
        var detail = new GameObject("Details").transform;
        detail.SetParent(env, false);
        bool MeadowArea(Vector2 p) => ForestDepth(p.x, p.y) < -3f && p.y > 8f && InViewFan(p);
        foreach (var p in Scatter(1500, 2f, p => MeadowArea(p) && p.magnitude > 26f ? 1f : 0f, new Rect(-90f, 0f, 180f, 190f), 22))
            Place(Pick(bushes), detail, p, scale: R(1.1f, 1.6f));
        foreach (var p in Scatter(1500, 1.2f, p => MeadowArea(p) && p.magnitude > 12f ? 1f : 0f, new Rect(-90f, 0f, 180f, 190f), 30))
            Place(Pick(smallRocks), detail, p, tilt: 10f);
        foreach (var p in Scatter(800, 1.5f, p => MeadowArea(p) && p.magnitude > 25f ? 1f : 0f, new Rect(-90f, 0f, 180f, 190f), 10))
            Place(Pick(stumps), detail, p);
        var solid = occ;
        occ = new Occupancy();   // cỏ: không có collider, được mọc cả trong vùng chừa quanh thợ săn
        foreach (var p in Scatter(3000, 0.7f, p => p.magnitude > 3.5f && p.magnitude < 24f && p.y > -6f ? 1f : 0f,
                                  new Rect(-26f, -8f, 52f, 34f), 70))
            Place(Pick(grass), detail, p);   // quanh gò thợ săn
        foreach (var p in Scatter(4000, 0.9f, p => MeadowArea(p) && solid.Free(p, 0.5f) ? 0.8f : 0f,
                                  new Rect(-90f, 20f, 180f, 170f), 140))
            Place(Pick(grass), detail, p);
        occ = solid;

        // 5) Núi nền phía xa (trong sương mù)
        var bg = new GameObject("Background").transform;
        bg.SetParent(env, false);
        foreach (var (x, z, s) in new[] { (-150f, 330f, 5.5f), (-40f, 345f, 6.5f), (75f, 335f, 5f), (175f, 300f, 5.5f), (-215f, 220f, 4.5f), (215f, 150f, 4.5f) })
        {
            var m = Place(mountains[0], bg, new Vector2(Mathf.Clamp(x, -190f, 190f), Mathf.Min(z, 340f)), scale: s);
            foreach (var col in m.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);   // xa, không cần va chạm
        }

        Debug.Log($"[Forest] {covers.Count} vật che ({meadow.Count} cụm giữa bãi), {trees.Count} cây rừng, {edgeBush.Count} bụi bìa rừng");
        return (terrain, covers.ToArray());
    }

    static Vector2 Rot(float yawDeg) => new Vector2(Mathf.Sin(yawDeg * Mathf.Deg2Rad), Mathf.Cos(yawDeg * Mathf.Deg2Rad));

    static Rect TerrainRect() => new Rect(TerrainOrigin.x, TerrainOrigin.z, TerrainSize.x, TerrainSize.z);

    static CoverPoint NewCover(Transform parent, string name, Vector2 p)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(p.x, Ground(p), p.y);
        return go.AddComponent<CoverPoint>();
    }

    /// <summary>Đo bán kính / chiều cao vật che từ collider con; đăng ký chiếm chỗ.</summary>
    static void Finish(CoverPoint c, List<CoverPoint> list, float occupyRadius)
    {
        Physics.SyncTransforms();   // edit mode: bounds collider vừa đặt chưa cập nhật nếu không sync
        var center = c.transform.position;
        float rad = 1f, top = 1f;
        foreach (var col in c.GetComponentsInChildren<Collider>())
        {
            var b = col.bounds;
            var d = new Vector2(b.center.x - center.x, b.center.z - center.z).magnitude;
            rad = Mathf.Max(rad, d + Mathf.Min(b.extents.x, b.extents.z));   // convex hull to hơn hình thật: lấy cạnh ngắn
            top = Mathf.Max(top, b.max.y - center.y);
        }
        c.radius = rad;
        c.height = top;
        var p = new Vector2(center.x, center.z);
        occ.Add(p, Mathf.Max(occupyRadius, rad + 2f));
        list.Add(c);
    }

    static void BuildCluster(string type, Transform parent, Vector2 c)
    {
        Vector2 Around(float r0, float r1) => c + Rot(R(0f, 360f)) * R(r0, r1);
        switch (type)
        {
            case "Rocks":
                Place(Pick(bigRocks), parent, c, tilt: 6f);
                if (R(0f, 1f) < 0.5f) Place(Pick(bigRocks), parent, Around(2.5f, 3.5f), scale: null, tilt: 6f);
                for (int i = 0, n = (int)R(1f, 3.99f); i < n; i++) Place(Pick(smallRocks), parent, Around(2f, 4f), tilt: 12f);
                for (int i = 0, n = (int)R(1f, 2.99f); i < n; i++) Place(Pick(bushes), parent, Around(1.8f, 3.5f));
                break;
            case "Bushes":
                for (int i = 0, n = (int)R(3f, 5.99f); i < n; i++) Place(Pick(bushes), parent, i == 0 ? c : Around(1.2f, 2.8f));
                if (R(0f, 1f) < 0.5f) Place(Pick(smallRocks), parent, Around(1.5f, 3f), tilt: 12f);
                break;
            case "Trees":
                for (int i = 0, n = (int)R(2f, 4.99f); i < n; i++) Place(Pick(meadowTrees), parent, i == 0 ? c : Around(2.2f, 4f), tilt: 2f);
                for (int i = 0, n = (int)R(2f, 4.99f); i < n; i++) Place(Pick(bushes), parent, Around(0.8f, 3.2f));
                break;
            default:   // Log
                float yaw = R(0f, 360f);
                Place(Pick(logs), parent, c, yaw);
                Place(Pick(bushes), parent, c + Rot(yaw + 90f) * R(1.2f, 2f) + Rot(yaw) * R(-1.5f, 1.5f));
                Place(Pick(bushes), parent, c - Rot(yaw + 90f) * R(1.2f, 2f) + Rot(yaw) * R(-1.5f, 1.5f));
                if (R(0f, 1f) < 0.6f) Place(Pick(stumps), parent, Around(2.5f, 3.5f));
                if (R(0f, 1f) < 0.5f) Place(Pick(meadowTrees), parent, Around(2.5f, 4f), tilt: 2f);
                break;
        }
    }

    /// <summary>Gieo điểm ngẫu nhiên (dart throwing) có khoảng cách tối thiểu, theo mật độ 0..1, tránh chỗ đã chiếm.</summary>
    static List<Vector2> Scatter(int attempts, float radius, Func<Vector2, float> density, Rect area, int max)
    {
        var pts = new List<Vector2>();
        for (int i = 0; i < attempts && pts.Count < max; i++)
        {
            var p = new Vector2(R(area.xMin, area.xMax), R(area.yMin, area.yMax));
            if (!InTerrain(p)) continue;
            float d = density(p);
            if (d <= 0f || R(0f, 1f) > d) continue;
            if (!occ.Free(p, radius)) continue;
            occ.Add(p, radius);
            pts.Add(p);
        }
        return pts;
    }

    /// <summary>Điểm che dọc bìa rừng (lùi vào rừng 5 m), cách nhau ~step m, trong quạt nhìn.</summary>
    static IEnumerable<Vector2> ForestEdgePoints(float step)
    {
        foreach (float s in new[] { -1f, 1f })
            for (float z = 20f; z < 175f; z += step)
            {
                var p = new Vector2(s * (EdgeX(z) + 5f), z);
                if (p.y < EdgeZ(p.x) - 4f) yield return p;
            }
        for (float x = -95f; x <= 95f; x += step)
        {
            var p = new Vector2(x, EdgeZ(x) + 5f);
            if (Mathf.Abs(x) < EdgeX(p.y) - 4f) yield return p;
        }
    }

    // ------------------------------------------------------------ Material Pandazole → URP
    /// <summary>Pack Pandazole dùng shader Standard (built-in) → hồng trong URP. Đổi sang URP Simple Lit, giữ texture.</summary>
    public static void ConvertPandazoleMaterial()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(PandaMatPath);
        if (m == null || m.shader.name.StartsWith("Universal Render Pipeline")) return;
        var tex = m.GetTexture("_MainTex");
        var col = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
        m.shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", col);
        m.SetFloat("_Smoothness", 0.1f);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();
        Debug.Log("[Forest] PandaMat → URP Simple Lit");
    }

    // ------------------------------------------------------------ NavMesh
    /// <summary>Bake NavMesh cho thú: địa hình đi được; đá, cây, bụi, khúc gỗ = Not Walkable; chừa vùng quanh thợ săn.</summary>
    public static NavMeshData BakeNavMesh(Vector3 hunterPos, int excludeLayer)
    {
        var sources = new List<NavMeshBuildSource>();
        int mask = ~(1 << excludeLayer) & ~(1 << 2) & ~(1 << 5);
        NavMeshBuilder.CollectSources(NavBounds, mask, NavMeshCollectGeometry.PhysicsColliders, 0,
                                      new List<NavMeshBuildMarkup>(), sources);
        int terrainSrc = 0;
        for (int i = 0; i < sources.Count; i++)
        {
            var s = sources[i];
            if (s.shape == NavMeshBuildSourceShape.Terrain) { terrainSrc++; continue; }
            s.area = 1;   // Not Walkable: thú đi vòng, không leo lên đá / bụi
            sources[i] = s;
        }
        sources.Add(new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.ModifierBox,
            size = new Vector3(44f, 40f, 44f),
            transform = Matrix4x4.TRS(hunterPos, Quaternion.identity, Vector3.one),
            area = 1,
        });
        var settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 0.6f;
        settings.agentHeight = 1.8f;
        settings.agentSlope = 38f;
        settings.agentClimb = 0.35f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = 0.25f;
        settings.overrideTileSize = true;
        settings.tileSize = 128;
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources, NavBounds, Vector3.zero, Quaternion.identity);
        data.name = "HuntNavMesh";
        string path = HuntDir + "/HuntNavMesh.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(data, path);
        Debug.Log($"[Forest] NavMesh: {sources.Count} nguồn ({terrainSrc} terrain) → {path}");
        return data;
    }
}

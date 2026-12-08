// BeastHunterMapBuilder.cs — bãi săn từ map dựng sẵn của pack BluBlu (Scenes/Demo.unity), gọi từ BeastHunterHuntSetup.
//   1. Chép Demo.unity → Assets/Scenes/Hunt.unity: giữ nguyên địa hình, cây, đá, sông, ánh sáng, sương mù, skybox, camera.
//   2. Collider: MeshCollider của môi trường → non-convex (vách đá cong không còn lấp kín chỗ trống phía trong);
//      tán cây thêm MeshCollider ở layer "Foliage": che tầm nhìn (thú núp dưới tán) nhưng đạn bay qua lá.
//   3. Chỗ đứng thợ săn: ở RÌA map, ưu tiên mảnh đất tách khỏi bãi thú (đảo nhỏ bên kia sông) — thú không tới gần được.
//      Chấm điểm từng ô × độ cao bệ (0–10 m): tỉ lệ điểm trên bãi thú nhìn thấy được (tia từ camera vai tới thân thú).
//      Chọn bệ thấp nhất kém điểm tốt nhất ≤ 5 điểm %. Cây trên mảnh đất của thợ săn vướng bệ / camera / chắn tầm nhìn thì dọn.
//   4. Bệ quan sát: khối cube (tạm, chưa có model) dưới chân thợ săn nếu cần nâng lên.
//   5. Vật che (CoverPoint) từ cây / bụi / đá / tường đá trên bãi; NavMesh: địa hình trên mặt nước, trừ mảnh đất thợ săn.
//   Kết quả (vị trí, hướng, vùng săn, độ cúi…) trả về cho BeastHunterHuntSetup gán vào ShooterController / AnimalSpawner.

using System.Collections.Generic;
using System.Linq;
using BeastHunter.Animals;
using BeastHunter.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class BeastHunterMapBuilder
{
    public const string DemoScene = "Assets/ThirdParty/BluBlu Games/Low Poly Forest Mini Pack/Scenes/Demo.unity";
    public const string FoliageLayerName = "Foliage";
    /// <summary>Layer bụi cây: đạn / tên bay xuyên qua, nhưng vẫn che tầm nhìn và NavMesh vẫn tránh (thú không đi xuyên bụi).</summary>
    public const string BushLayerName = "Bush";
    const string PlatformMatPath = "Assets/Art/Environment/Materials/M_Platform.mat";

    /// <summary>Vật trang trí giả làm thú (tượng sói) — tắt để người chơi không nhầm là mục tiêu.</summary>
    static readonly string[] DisableNames = { "SM_Wolf_01" };
    /// <summary>Không làm vật che: nền xa, nước, cầu, biển chỉ đường, cỏ, đom đóm, mạng nhện…</summary>
    static readonly string[] NoCoverNames = { "Water", "Mountain", "Bridge", "SignPost", "Grass", "Foliage", "Firefly", "Cobweb", "Spider", "Wolf" };

    const float Cell = 1f;            // lưới đất (m)
    const float SampleStep = 2f;      // lưới điểm mẫu trên bãi thú (m)
    const float TargetHeight = 0.9f;  // tâm thân thú trên mặt đất
    const float PlatformHalf = 1.3f;  // bệ 2.6 × 2.6 m
    const float MaxPlatform = 10f;

    public class Result
    {
        public Scene scene;
        public Camera camera;
        public Vector3 hunterPos;
        public float hunterYaw;
        public float platformHeight;
        public CoverPoint[] covers;
        public NavMeshData nav;
        public Vector3 navAnchor, zoneCenter;
        public float minDistance, maxDistance, maxYaw, rangeScale;
        public Vector2 preferred;
        public Vector2 startLook;
        public float minPitch;
        public Vector3 mapCenter;
        public float mapHalfSize;
        public int foliageLayer;
        /// <summary>Layer bụi cây (đạn xuyên qua); 0 = map không dùng.</summary>
        public int bushLayer;
        /// <summary>Bãi trống (x, y mặt đất, z, bán kính) — thú đi lang thang hay ghé vào. null = không có.</summary>
        public Vector4[] clearings;
        /// <summary>Bố cục giữa bãi theo màn (Meadow: sinh ngẫu nhiên, mỗi màn một bố cục). null = map chỉ có 1 bố cục.</summary>
        public LayoutInfo[] layouts;
        /// <summary>Vật che dùng chung mọi bố cục (bìa rừng). Chỉ dùng khi có layouts.</summary>
        public CoverPoint[] sharedCovers;
    }

    /// <summary>Một bố cục giữa bãi: gốc (bật / tắt theo màn), vật che của nó, NavMesh bake riêng.</summary>
    public class LayoutInfo
    {
        public GameObject root;
        public CoverPoint[] covers;
        public NavMeshData nav;
    }

    // ------------------------------------------------------------ Bản đồ đất (lưới 1 m)
    class Land
    {
        public Terrain terrain;
        public float waterY;
        public Vector3 origin;
        public int nx, nz;
        public bool[,] land;
        public int[,] comp;          // id mảnh đất liền (4 láng giềng), -1 = nước
        public List<int> compSize = new List<int>();

        public Vector3 CellPos(int i, int k) => new Vector3(origin.x + (i + 0.5f) * Cell, 0f, origin.z + (k + 0.5f) * Cell);
        public bool ToCell(Vector3 p, out int i, out int k)
        {
            i = Mathf.FloorToInt((p.x - origin.x) / Cell);
            k = Mathf.FloorToInt((p.z - origin.z) / Cell);
            return i >= 0 && k >= 0 && i < nx && k < nz;
        }
        public int CompAt(Vector3 p) => ToCell(p, out int i, out int k) ? comp[i, k] : -1;
        public float Ground(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;
        /// <summary>Khoảng cách tới mép terrain (m).</summary>
        public float EdgeDist(Vector3 p) => Mathf.Min(p.x - origin.x, origin.x + nx * Cell - p.x, p.z - origin.z, origin.z + nz * Cell - p.z);
    }

    static Land BuildLand(Terrain t, float waterY)
    {
        var size = t.terrainData.size;
        var L = new Land { terrain = t, waterY = waterY, origin = t.transform.position,
                           nx = Mathf.FloorToInt(size.x / Cell), nz = Mathf.FloorToInt(size.z / Cell) };
        L.land = new bool[L.nx, L.nz];
        L.comp = new int[L.nx, L.nz];
        for (int i = 0; i < L.nx; i++)
        for (int k = 0; k < L.nz; k++)
        {
            L.land[i, k] = L.Ground(L.CellPos(i, k)) > waterY + 0.05f;
            L.comp[i, k] = -1;
        }
        var q = new Queue<(int, int)>();
        for (int i = 0; i < L.nx; i++)
        for (int k = 0; k < L.nz; k++)
        {
            if (!L.land[i, k] || L.comp[i, k] >= 0) continue;
            int id = L.compSize.Count, n = 0;
            L.comp[i, k] = id;
            q.Enqueue((i, k));
            while (q.Count > 0)
            {
                var (a, b) = q.Dequeue();
                n++;
                foreach (var (da, db) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int c = a + da, d = b + db;
                    if (c < 0 || d < 0 || c >= L.nx || d >= L.nz || !L.land[c, d] || L.comp[c, d] >= 0) continue;
                    L.comp[c, d] = id;
                    q.Enqueue((c, d));
                }
            }
            L.compSize.Add(n);
        }
        return L;
    }

    // ------------------------------------------------------------ Dựng
    public static Result Build(string scenePath, int animalLayer)
    {
        // 1) Scene = bản sao map demo
        AssetDatabase.DeleteAsset(scenePath);
        if (!AssetDatabase.CopyAsset(DemoScene, scenePath)) throw new System.Exception("Không chép được " + DemoScene);
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var roots = scene.GetRootGameObjects();
        var terrain = Object.FindAnyObjectByType<Terrain>();
        if (terrain == null) throw new System.Exception("Map demo không có Terrain");
        var cam = roots.Select(r => r.GetComponentInChildren<Camera>()).FirstOrDefault(c => c != null);
        var waters = roots.Where(r => r.GetComponentsInChildren<Renderer>()
                                       .Any(x => x.sharedMaterial != null && x.sharedMaterial.shader.name.Contains("Water"))).ToList();
        float waterY = waters.Count > 0 ? waters.Max(w => w.GetComponentsInChildren<Renderer>().Max(r => r.bounds.max.y)) : -1e4f;
        Vector3 demoView = cam != null ? cam.transform.position : terrain.transform.position + terrain.terrainData.size * 0.5f;

        foreach (var r in roots)
            if (DisableNames.Any(n => r.name.StartsWith(n))) { r.SetActive(false); Debug.Log($"[Map] tắt {r.name} (tượng, không phải thú thật)"); }
        // Mặt nước demo rộng 200 m: camera demo chỉ nhìn về tây bắc; thợ săn quay ±80° thì thấy mép nước (khoảng trống đen) → rộng ×3
        foreach (var w in waters) w.transform.localScale = Vector3.Scale(w.transform.localScale, new Vector3(3f, 1f, 3f));

        // 2) Collider
        int foliage = BeastHunterAnimalSetup.EnsureLayer(FoliageLayerName);
        var env = roots.Where(r => r.activeSelf && r.GetComponent<Terrain>() == null && r.GetComponentInChildren<Camera>() == null &&
                                   r.GetComponentInChildren<Light>() == null && !waters.Contains(r)).ToList();
        int convexFixed = 0, crowns = 0;
        foreach (var r in env)
        {
            foreach (var mc in r.GetComponentsInChildren<MeshCollider>(true))
                if (mc.convex) { mc.convex = false; convexFixed++; }
            if (!r.name.Contains("Tree")) continue;
            var lod = r.GetComponentInChildren<LODGroup>();
            var rends = lod != null ? lod.GetLODs()[0].renderers : r.GetComponentsInChildren<MeshRenderer>();
            foreach (var rend in rends)
            {
                var mf = rend != null ? rend.GetComponent<MeshFilter>() : null;
                if (mf == null || mf.sharedMesh == null) continue;
                var go = new GameObject("FoliageCollider") { layer = foliage };
                go.transform.SetParent(rend.transform, false);
                go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                crowns++;
            }
        }
        Physics.SyncTransforms();
        Debug.Log($"[Map] {env.Count} vật môi trường; {convexFixed} MeshCollider → non-convex; {crowns} tán cây có collider (layer {foliage})");

        // 3) Đất liền + NavMesh sơ bộ → bãi thú (mảnh NavMesh lớn nhất)
        var L = BuildLand(terrain, waterY);
        var bakeBounds = BakeBounds(L);
        int navMask = ~((1 << animalLayer) | (1 << 2) | (1 << 5) | (1 << foliage));
        int visionMask = ~((1 << animalLayer) | (1 << 2) | (1 << 5));
        var pre = Bake(bakeBounds, navMask, L, null);
        var preInst = NavMesh.AddNavMeshData(pre);
        var anchor = MainAnchor(NavMesh.CalculateTriangulation());
        var samples = Samples(L, anchor);
        preInst.Remove();
        if (samples.Count < 20) throw new System.Exception($"Bãi thú quá nhỏ ({samples.Count} điểm mẫu)");
        int mainLand = samples.GroupBy(L.CompAt).Where(g => g.Key >= 0).OrderByDescending(g => g.Count()).First().Key;
        Debug.Log($"[Map] mặt nước y {waterY:F2}; {L.compSize.Count} mảnh đất liền; bãi thú: mảnh #{mainLand} ({L.compSize[mainLand]} m²), " +
                  $"{samples.Count} điểm mẫu, neo NavMesh {anchor}");

        // 4) Chỗ đứng + độ cao bệ
        var tmp = new GameObject("tmp").AddComponent<ShooterController>();
        var view = new ViewModel { pivot = tmp.pivotOffset, shoulder = tmp.shoulderOffset, mask = visionMask, land = L };
        Object.DestroyImmediate(tmp.gameObject);
        var pick = PickStand(L, mainLand, samples, view, env, demoView);
        foreach (var r in pick.removed) { r.SetActive(false); Debug.Log($"[Map] dọn {r.name} {r.transform.position} (vướng bệ / camera / tầm nhìn)"); }
        Physics.SyncTransforms();

        var hunterPos = pick.pos;
        if (pick.height >= 0.5f) BuildPlatform(L, pick);

        // 5) Vùng săn (tính từ chỗ đứng, theo hướng nhìn)
        var res = new Result { scene = scene, camera = cam, hunterPos = hunterPos, hunterYaw = pick.yaw, platformHeight = pick.height,
                               foliageLayer = foliage, navAnchor = anchor };
        var fwd = Quaternion.Euler(0f, pick.yaw, 0f) * Vector3.forward;
        var dists = samples.Select(s => Flat(s - hunterPos).magnitude).OrderBy(d => d).ToList();
        var yaws = samples.Select(s => Mathf.Abs(Vector3.SignedAngle(fwd, Flat(s - hunterPos), Vector3.up))).OrderBy(a => a).ToList();
        float Pct(List<float> l, float p) => l[Mathf.Clamp(Mathf.RoundToInt(p * (l.Count - 1)), 0, l.Count - 1)];
        res.minDistance = Mathf.Max(6f, Mathf.Floor(Pct(dists, 0.03f)));
        res.maxDistance = Mathf.Ceil(dists[dists.Count - 1] + 3f);
        res.maxYaw = Mathf.Min(70f, Mathf.Ceil(Pct(yaws, 0.97f) + 3f));
        res.preferred = new Vector2(Mathf.Round(Pct(dists, 0.2f)), Mathf.Round(Pct(dists, 0.85f)));
        res.rangeScale = Mathf.Clamp(res.maxDistance / 120f, 0.35f, 1f);
        var mid = samples.Where(s => Mathf.Abs(Flat(s - hunterPos).magnitude - Pct(dists, 0.5f)) < 4f).ToList();
        if (mid.Count == 0) mid = samples;
        var midAvg = mid.Aggregate(Vector3.zero, (a, s) => a + s) / mid.Count;
        res.zoneCenter = mid.OrderBy(s => (s - midAvg).sqrMagnitude).First();
        // Độ cúi: nhìn được điểm gần nhất (+ lề); bắt đầu ván nhìn vào giữa bãi
        float steepest = samples.Max(s => -view.Look(hunterPos, pick.yaw, s + Vector3.up * TargetHeight).y);
        res.minPitch = -Mathf.Clamp(Mathf.Ceil(steepest + 6f), 30f, 50f);
        res.startLook = view.Look(hunterPos, pick.yaw, res.zoneCenter + Vector3.up * TargetHeight);
        res.startLook.x = Mathf.Round(res.startLook.x);
        res.startLook.y = Mathf.Round(res.startLook.y);
        var tb = terrain.terrainData.size;
        res.mapCenter = terrain.transform.position + new Vector3(tb.x * 0.5f, 0f, tb.z * 0.5f);
        res.mapHalfSize = Mathf.Max(tb.x, tb.z) * 0.5f + 4f;
        Debug.Log($"[Map] thợ săn {hunterPos} hướng {pick.yaw:F0}°, bệ {pick.height:F1} m, nhìn thấy {pick.score:P0} bãi thú; " +
                  $"vùng săn {res.minDistance}–{res.maxDistance} m (ưu tiên {res.preferred.x}–{res.preferred.y}), ±{res.maxYaw}°; " +
                  $"cúi tối đa {res.minPitch}°, nhìn đầu ván {res.startLook}");

        // 6) Vật che + NavMesh chính thức (trừ mảnh đất của thợ săn)
        res.covers = BuildCovers(L, mainLand, env, hunterPos);
        res.nav = Bake(bakeBounds, navMask, L, (L.CompAt(hunterPos), hunterPos, res.minDistance * 0.7f, mainLand));
        res.nav.name = "HuntNavMesh";
        string navPath = BeastHunterForestBuilder.HuntDir + "/HuntNavMesh.asset";
        BeastHunterSetup.EnsureFolder(BeastHunterForestBuilder.HuntDir);
        AssetDatabase.DeleteAsset(navPath);
        AssetDatabase.CreateAsset(res.nav, navPath);

        // 7) Camera demo → camera game
        if (cam != null)
        {
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 700f;
            cam.tag = "MainCamera";
        }
        return res;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    // ------------------------------------------------------------ NavMesh
    static Bounds BakeBounds(Land L)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < L.nx; i++)
        for (int k = 0; k < L.nz; k++)
        {
            float g = L.Ground(L.CellPos(i, k));
            lo = Mathf.Min(lo, g);
            hi = Mathf.Max(hi, g);
        }
        lo = Mathf.Min(lo, L.waterY) - 3f;
        hi += 12f;
        var size = new Vector3(L.nx * Cell + 4f, hi - lo, L.nz * Cell + 4f);
        return new Bounds(new Vector3(L.origin.x + L.nx * Cell * 0.5f, (lo + hi) * 0.5f, L.origin.z + L.nz * Cell * 0.5f), size);
    }

    /// <summary>
    /// Bake: chỉ địa hình đi được (đá, cây, bụi, cầu… = Not Walkable), dưới mặt nước + 0.25 m không đi được.
    /// <paramref name="exclude"/>: (mảnh đất thợ săn, vị trí, bán kính chừa, mảnh bãi thú) — chừa cả mảnh đất nếu nó tách khỏi bãi thú.
    /// </summary>
    static NavMeshData Bake(Bounds bounds, int mask, Land L, (int comp, Vector3 pos, float radius, int mainLand)? exclude)
    {
        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(bounds, mask, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
        for (int i = 0; i < sources.Count; i++)
        {
            var s = sources[i];
            if (s.shape == NavMeshBuildSourceShape.Terrain) continue;
            s.area = 1;
            sources[i] = s;
        }
        void Box(Vector3 center, Vector3 size) => sources.Add(new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.ModifierBox, size = size, area = 1,
            transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
        });
        float below = bounds.min.y - 5f, top = L.waterY + 0.25f;
        Box(new Vector3(bounds.center.x, (below + top) * 0.5f, bounds.center.z), new Vector3(bounds.size.x + 10f, top - below, bounds.size.z + 10f));
        int boxes = 0;
        if (exclude.HasValue)
        {
            var (comp, pos, radius, mainLand) = exclude.Value;
            Box(pos, new Vector3(radius * 2f, 60f, radius * 2f));
            if (comp >= 0 && comp != mainLand)
                for (int k = 0; k < L.nz; k++)   // mảnh đất riêng của thợ săn: từng dải theo hàng
                    for (int i = 0; i < L.nx; i++)
                    {
                        if (L.comp[i, k] != comp) continue;
                        int j = i;
                        while (j + 1 < L.nx && L.comp[j + 1, k] == comp) j++;
                        var a = L.CellPos(i, k);
                        var b = L.CellPos(j, k);
                        Box(new Vector3((a.x + b.x) * 0.5f, bounds.center.y, a.z), new Vector3(b.x - a.x + Cell + 3f, bounds.size.y + 20f, Cell + 1f));
                        boxes++;
                        i = j;
                    }
        }
        var settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 0.6f;
        settings.agentHeight = 1.8f;
        settings.agentSlope = 38f;
        settings.agentClimb = 0.35f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = 0.2f;
        settings.overrideTileSize = true;
        settings.tileSize = 128;
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        if (exclude.HasValue) Debug.Log($"[Map] NavMesh: {sources.Count} nguồn, {boxes} dải chừa mảnh đất thợ săn");
        return data;
    }

    /// <summary>Điểm neo trên mảnh NavMesh lớn nhất (bãi thú): tam giác lớn nhất của mảnh đó.</summary>
    static Vector3 MainAnchor(NavMeshTriangulation tri)
    {
        var v = tri.vertices;
        var idx = tri.indices;
        var weld = new Dictionary<Vector3Int, int>();
        var vid = new int[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var key = Vector3Int.RoundToInt(v[i] * 20f);
            if (!weld.TryGetValue(key, out int w)) weld[key] = w = weld.Count;
            vid[i] = w;
        }
        var parent = Enumerable.Range(0, weld.Count).ToArray();
        int Find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
        for (int t = 0; t < idx.Length; t += 3)
        {
            int a = Find(vid[idx[t]]), b = Find(vid[idx[t + 1]]), c = Find(vid[idx[t + 2]]);
            parent[b] = a;
            parent[Find(c)] = Find(a);
        }
        var area = new Dictionary<int, float>();
        float TriArea(int t) => Vector3.Cross(v[idx[t + 1]] - v[idx[t]], v[idx[t + 2]] - v[idx[t]]).magnitude * 0.5f;
        for (int t = 0; t < idx.Length; t += 3)
        {
            int r = Find(vid[idx[t]]);
            area[r] = (area.TryGetValue(r, out float a) ? a : 0f) + TriArea(t);
        }
        int main = area.OrderByDescending(kv => kv.Value).First().Key;
        int best = -1;
        float bestA = -1f;
        for (int t = 0; t < idx.Length; t += 3)
            if (Find(vid[idx[t]]) == main && TriArea(t) > bestA) { bestA = TriArea(t); best = t; }
        Debug.Log($"[Map] NavMesh sơ bộ: {area.Count} mảnh, lớn nhất {area[main]:F0} m²");
        return (v[idx[best]] + v[idx[best + 1]] + v[idx[best + 2]]) / 3f;
    }

    /// <summary>Điểm mẫu lưới 2 m trên bãi thú (nối được tới điểm neo).</summary>
    static List<Vector3> Samples(Land L, Vector3 anchor)
    {
        var list = new List<Vector3>();
        var path = new NavMeshPath();
        var seen = new HashSet<Vector3Int>();
        for (float x = L.origin.x + SampleStep * 0.5f; x < L.origin.x + L.nx * Cell; x += SampleStep)
        for (float z = L.origin.z + SampleStep * 0.5f; z < L.origin.z + L.nz * Cell; z += SampleStep)
        {
            var p = new Vector3(x, L.Ground(new Vector3(x, 0f, z)), z);
            if (!NavMesh.SamplePosition(p, out var h, SampleStep * 0.6f, NavMesh.AllAreas)) continue;
            if (!seen.Add(Vector3Int.RoundToInt(h.position / SampleStep))) continue;
            if (!NavMesh.CalculatePath(anchor, h.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            var q = h.position;
            q.y = L.Ground(q);
            list.Add(q);
        }
        return list;
    }

    // ------------------------------------------------------------ Tầm nhìn từ camera vai (giống ShooterController)
    class ViewModel
    {
        public Vector3 pivot, shoulder;
        public int mask;
        public Land land;
        readonly RaycastHit[] hits = new RaycastHit[32];

        /// <summary>(yaw so với hướng nhìn gốc, pitch) để tâm màn hình nằm đúng điểm p — như ShooterController.SolveLook.</summary>
        public Vector2 Look(Vector3 hunter, float baseYaw, Vector3 p)
        {
            float y = 0f, pt = 0f;
            for (int i = 0; i < 6; i++)
            {
                var camPos = hunter + pivot + Quaternion.Euler(-pt, baseYaw + y, 0f) * shoulder;
                var d = (p - camPos).normalized;
                y = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg - baseYaw;
                pt = Mathf.Asin(d.y) * Mathf.Rad2Deg;
            }
            return new Vector2(Mathf.DeltaAngle(0f, y), pt);
        }

        public Vector3 Eye(Vector3 hunter, float baseYaw, Vector2 look) =>
            hunter + pivot + Quaternion.Euler(-look.y, baseYaw + look.x, 0f) * shoulder;

        /// <summary>Gốc (root) các vật chắn tia eye → p; null nếu chạm địa hình (không dọn được).</summary>
        public List<GameObject> Blockers(Vector3 eye, Vector3 p, List<GameObject> into)
        {
            into.Clear();
            var d = p - eye;
            int n = Physics.RaycastNonAlloc(eye, d.normalized, hits, d.magnitude, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c is TerrainCollider) return null;
                var r = c.transform.root.gameObject;
                if (!into.Contains(r)) into.Add(r);
            }
            return into;
        }
    }

    class Stand
    {
        public Vector3 pos;      // chân thợ săn (mặt bệ)
        public Vector3 cell;     // tâm ô (mặt đất)
        public float yaw, height, score;
        public float groundLow, groundHigh;
        public List<GameObject> removed = new List<GameObject>();
        public string curve = "";   // điểm theo từng độ cao bệ (log)
    }

    static float MeanYaw(Vector3 from, List<Vector3> pts)
    {
        var s = Vector2.zero;
        foreach (var p in pts)
        {
            var d = Flat(p - from).normalized;
            s += new Vector2(d.x, d.z);
        }
        return Mathf.Atan2(s.x, s.y) * Mathf.Rad2Deg;
    }

    /// <summary>
    /// Chọn chỗ đứng ở rìa map + độ cao bệ. Ô ứng viên: đất liền cách nước ≥ 2 m, cách mép terrain ≤ 14 m, KHÔNG thuộc bãi thú
    /// (mảnh đất riêng); không có thì lấy rìa bãi thú. Điểm = tỉ lệ điểm mẫu nhìn thấy − 2%/cây phải dọn.
    /// </summary>
    static Stand PickStand(Land L, int mainLand, List<Vector3> samples, ViewModel view, List<GameObject> env, Vector3 demoView)
    {
        bool NearWater(int i, int k, int r)
        {
            for (int a = -r; a <= r; a++)
            for (int b = -r; b <= r; b++)
            {
                int c = i + a, d = k + b;
                if (c < 0 || d < 0 || c >= L.nx || d >= L.nz) continue;   // ngoài terrain: rìa map, coi như được
                if (!L.land[c, d] || L.Ground(L.CellPos(c, d)) < L.waterY + 0.3f) return true;
            }
            return false;
        }
        var cands = new List<Vector3>();
        for (int pass = 0; pass < 2 && cands.Count == 0; pass++)
            for (int i = 0; i < L.nx; i++)
            for (int k = 0; k < L.nz; k++)
            {
                int c = L.comp[i, k];
                if (c < 0 || L.compSize[c] < 40 || (pass == 0 ? c == mainLand : c != mainLand)) continue;
                var p = L.CellPos(i, k);
                if (L.EdgeDist(p) > (pass == 0 ? 14f : 7f) || NearWater(i, k, 2)) continue;
                cands.Add(p);
            }
        if (cands.Count == 0) throw new System.Exception("Không tìm được chỗ đứng ở rìa map");
        // thưa bớt: lưới 1.5–2 m là đủ
        cands = cands.Where(p => Mathf.Repeat(p.x - L.origin.x, 2f) < 1f && Mathf.Repeat(p.z - L.origin.z, 2f) < 1f).ToList();

        // vật dọn được: cây / bụi đứng trên cùng mảnh đất với ứng viên (không phải bãi thú)
        bool Removable(GameObject r, int comp) =>
            comp != mainLand && (r.name.Contains("Tree") || r.name.Contains("Bush")) && L.CompAt(r.transform.position) == comp;
        var tmpList = new List<GameObject>();
        var counts = new Dictionary<GameObject, int>();
        Stand best = null;
        float bestRank = float.MinValue;
        foreach (var c in cands)
        {
            int comp = L.CompAt(c);
            float yaw = MeanYaw(c, samples);
            float gHigh = float.MinValue, gLow = float.MaxValue;
            for (int a = -1; a <= 1; a++)
            for (int b = -1; b <= 1; b++)
            {
                float g = L.Ground(c + new Vector3(a * PlatformHalf, 0f, b * PlatformHalf));
                gHigh = Mathf.Max(gHigh, g);
                gLow = Mathf.Min(gLow, g);
            }
            var perH = new List<Stand>();
            for (float h = 0f; h <= MaxPlatform + 0.01f; h += 1f)
            {
                var pos = new Vector3(c.x, (h < 0.5f ? L.Ground(c) : gHigh + h), c.z);
                // vùng phải trống: bệ, thân người, quỹ đạo camera (yaw ±80°, pitch −40…25°)
                var clear = new HashSet<GameObject>();
                bool blocked = false;
                void Collect(Collider[] cols)
                {
                    foreach (var col in cols)
                    {
                        if (col is TerrainCollider) continue;
                        var r = col.transform.root.gameObject;
                        if (Removable(r, comp)) clear.Add(r); else blocked = true;
                    }
                }
                if (h >= 0.5f)
                    Collect(Physics.OverlapBox(new Vector3(c.x, (gLow + pos.y) * 0.5f, c.z),
                        new Vector3(PlatformHalf, (pos.y - gLow) * 0.5f, PlatformHalf), Quaternion.Euler(0f, yaw, 0f), view.mask, QueryTriggerInteraction.Ignore));
                Collect(Physics.OverlapCapsule(pos + Vector3.up * 0.4f, pos + Vector3.up * 1.9f, 0.6f, view.mask, QueryTriggerInteraction.Ignore));
                var piv = pos + view.pivot;
                for (float dy = -80f; dy <= 80.1f; dy += 20f)
                    foreach (float pt in new[] { -40f, 0f, 25f })
                    {
                        var eye = view.Eye(pos, yaw, new Vector2(dy, pt));
                        Collect(Physics.OverlapSphere(eye, 0.7f, view.mask, QueryTriggerInteraction.Ignore));
                        var seg = eye - piv;
                        foreach (var hit in Physics.SphereCastAll(piv, 0.3f, seg.normalized, seg.magnitude, view.mask, QueryTriggerInteraction.Ignore))
                        {
                            if (hit.collider is TerrainCollider) { if (pt > -1f) blocked = true; continue; }
                            var r = hit.collider.transform.root.gameObject;
                            if (Removable(r, comp)) clear.Add(r); else blocked = true;
                        }
                    }
                if (blocked) continue;

                // tầm nhìn tới từng điểm mẫu; đếm cây trên mảnh đất thợ săn chắn tầm nhìn
                int seen = 0;
                counts.Clear();
                var onlyRemovable = new List<List<GameObject>>();
                foreach (var s in samples)
                {
                    var t = s + Vector3.up * TargetHeight;
                    var eye = view.Eye(pos, yaw, view.Look(pos, yaw, t));
                    var bl = view.Blockers(eye, t, tmpList);
                    if (bl == null) continue;
                    var extra = bl.Where(r => !clear.Contains(r)).ToList();
                    if (extra.Count == 0) { seen++; continue; }
                    if (extra.All(r => Removable(r, comp)))
                    {
                        onlyRemovable.Add(extra);
                        foreach (var r in extra) counts[r] = (counts.TryGetValue(r, out int n) ? n : 0) + 1;
                    }
                }
                var cut = counts.Where(kv => kv.Value >= 0.03f * samples.Count).Select(kv => kv.Key).ToList();
                foreach (var r in cut) clear.Add(r);
                seen += onlyRemovable.Count(l => l.All(clear.Contains));
                float vis = seen / (float)samples.Count;
                perH.Add(new Stand { pos = pos, cell = c, yaw = yaw, height = h, score = vis, groundLow = gLow, groundHigh = gHigh,
                                     removed = clear.ToList() });
            }
            if (perH.Count == 0) continue;
            float top = perH.Max(s => s.score - 0.02f * s.removed.Count);
            var pick = perH.First(s => s.score - 0.02f * s.removed.Count >= top - 0.05f);   // bệ thấp nhất kém tốt nhất ≤ 5 điểm %
            pick.curve = string.Join("  ", perH.Select(s => $"{s.height:0}m {s.score:P0}" + (s.removed.Count > 0 ? $"/-{s.removed.Count}" : "")));
            // ưu tiên: nhìn rõ, ít phải dọn, bệ thấp, gần chỗ đặt camera của map gốc (góc nhìn tác giả chọn)
            float rank = pick.score - 0.02f * pick.removed.Count - 0.006f * pick.height - 0.002f * Flat(c - demoView).magnitude;
            if (rank > bestRank) { bestRank = rank; best = pick; }
        }
        if (best == null) throw new System.Exception("Không ô nào đủ trống để đặt bệ quan sát");
        Debug.Log($"[Map] {cands.Count} ô ứng viên; chọn {best.cell} (cách mép map {L.EdgeDist(best.cell):F1} m): bệ {best.height} m, " +
                  $"nhìn thấy {best.score:P0}, dọn {best.removed.Count} cây; theo độ cao bệ: {best.curve}");
        return best;
    }

    static void BuildPlatform(Land L, Stand s)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "ObservationPlatform";
        go.layer = 2;   // Ignore Raycast: không chắn tia ngắm / tầm nhìn (bệ nằm dưới chân, camera ở trên)
        float bottom = s.groundLow - 0.4f;
        go.transform.SetPositionAndRotation(new Vector3(s.cell.x, (bottom + s.pos.y) * 0.5f, s.cell.z), Quaternion.Euler(0f, s.yaw, 0f));
        go.transform.localScale = new Vector3(PlatformHalf * 2f, s.pos.y - bottom, PlatformHalf * 2f);
        BeastHunterSetup.EnsureFolder("Assets/Art/Environment/Materials");
        var m = AssetDatabase.LoadAssetAtPath<Material>(PlatformMatPath);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
            AssetDatabase.CreateAsset(m, PlatformMatPath);
        }
        m.SetColor("_BaseColor", new Color(0.42f, 0.29f, 0.17f));
        m.SetFloat("_Smoothness", 0.1f);
        EditorUtility.SetDirty(m);
        go.GetComponent<Renderer>().sharedMaterial = m;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    // ------------------------------------------------------------ Vật che
    static CoverPoint[] BuildCovers(Land L, int mainLand, List<GameObject> env, Vector3 hunterPos)
    {
        var parent = new GameObject("Covers").transform;
        var list = new List<CoverPoint>();
        foreach (var r in env)
        {
            if (!r.activeInHierarchy || NoCoverNames.Any(n => r.name.Contains(n))) continue;
            var cols = r.GetComponentsInChildren<Collider>().Where(c => c.enabled && !(c is TerrainCollider)).ToArray();
            if (cols.Length == 0) continue;
            var b = cols[0].bounds;
            foreach (var c in cols) b.Encapsulate(c.bounds);
            var center = new Vector3(b.center.x, 0f, b.center.z);
            if (L.CompAt(center) != mainLand && L.CompAt(r.transform.position) != mainLand) continue;
            center.y = L.Ground(center);
            float rad = 0.5f, top = 0f;
            foreach (var c in cols)
            {
                var cb = c.bounds;
                rad = Mathf.Max(rad, Flat(cb.center - center).magnitude + Mathf.Min(cb.extents.x, cb.extents.z));
                top = Mathf.Max(top, cb.max.y - center.y);
            }
            if (top < 1.2f || rad > 9f) continue;   // thấp quá không che được thú; to quá (vách đá) không có "sau lưng"
            var go = new GameObject($"Cover_{r.name}");
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var cp = go.AddComponent<CoverPoint>();
            cp.radius = rad;
            cp.height = top;
            list.Add(cp);
        }
        Debug.Log($"[Map] {list.Count} vật che: {string.Join(", ", list.Select(c => $"{c.name.Substring(6)} r{c.radius:F1} h{c.height:F1}"))}");
        return list.ToArray();
    }
}

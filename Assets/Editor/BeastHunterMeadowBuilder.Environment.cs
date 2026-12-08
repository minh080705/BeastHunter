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

/// <summary>Phần Environment của <see cref="BeastHunterMeadowBuilder"/> (tách file cho dễ đọc / review).</summary>
public static partial class BeastHunterMeadowBuilder
{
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
}

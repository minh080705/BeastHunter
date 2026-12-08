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

/// <summary>Phần Lux của <see cref="BeastHunterMeadowBuilder"/> (tách file cho dễ đọc / review).</summary>
public static partial class BeastHunterMeadowBuilder
{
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
}

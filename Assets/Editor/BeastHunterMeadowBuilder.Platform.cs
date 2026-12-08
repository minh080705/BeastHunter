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

/// <summary>Phần Platform của <see cref="BeastHunterMeadowBuilder"/> (tách file cho dễ đọc / review).</summary>
public static partial class BeastHunterMeadowBuilder
{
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
}

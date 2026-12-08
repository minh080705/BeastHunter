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

/// <summary>Phần Navigation của <see cref="BeastHunterMeadowBuilder"/> (tách file cho dễ đọc / review).</summary>
public static partial class BeastHunterMeadowBuilder
{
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

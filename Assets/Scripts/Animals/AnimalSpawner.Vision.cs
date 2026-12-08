using System;
using System.Collections.Generic;
using System.Linq;
using BeastHunter.Game;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace BeastHunter.Animals
{
    /// <summary>Tầm nhìn (khuất / lộ từ camera) + tiện ích của <see cref="AnimalSpawner"/>.</summary>
    public partial class AnimalSpawner
    {
        // ------------------------------------------------------------ Tầm nhìn
        float Visible(Vector3 eye, AnimalAI a, Vector3 pos, Quaternion rot, float scale) =>
            AnimalVision.VisibleFraction(eye, pos, rot, a.boxCenter * scale, a.boxSize * scale, visionMask);

        bool Hidden(Vector3 eye, AnimalAI a, Vector3 pos, Quaternion rot, float scale, float inflate = 1f) =>
            AnimalVision.Hidden(eye, pos, rot, a.boxCenter * scale, a.boxSize * (scale * inflate), visionMask);

        /// <summary>
        /// Lề khi thả: khuất cả hộp thân thật lẫn hộp to hơn 15% (frame đầu thú xoay người về hướng đi, góc thân không được ló
        /// khỏi mép vật che). Phải thử cả hai: 27 điểm chỉ là mẫu — thân cây mảnh có thể che điểm của hộp to mà lộ điểm hộp thật.
        /// </summary>
        const float SpawnMargin = 1.15f;

        bool HiddenWithMargin(Vector3 eye, AnimalAI a, Vector3 pos, Quaternion rot, float scale) =>
            Hidden(eye, a, pos, rot, scale) && Hidden(eye, a, pos, rot, scale, SpawnMargin);

        static readonly float[] SwingYaw = { -1f, -0.5f, 0.5f, 1f };

        /// <summary>
        /// Khuất từ camera hiện tại, từ vị trí camera khi người chơi quay sang nhìn thẳng chỗ đó, VÀ khi quay trái / phải
        /// hết cỡ hoặc cúi hết cỡ: camera xoay quanh vai (bán kính ~3.3 m) nên vị trí mắt lệch tới vài mét — bãi nhỏ thì đủ
        /// để nhìn thấy sau lưng vật che.
        /// </summary>
        bool HiddenFromHunter(AnimalAI a, Vector3 pos, Quaternion rot, float scale)
        {
            if (!HiddenWithMargin(Eye, a, pos, rot, scale)) return false;
            var look = shooter.SolveLook(pos + Vector3.up * (a.boxCenter.y * scale));
            if (!HiddenWithMargin(shooter.EyeFor(look), a, pos, rot, scale)) return false;
            if (!HiddenWithMargin(shooter.EyeFor(new Vector2(look.x, shooter.minPitch)), a, pos, rot, scale)) return false;
            foreach (float k in SwingYaw)
                if (!HiddenWithMargin(shooter.EyeFor(new Vector2(k * shooter.yawRange, look.y)), a, pos, rot, scale)) return false;
            return true;
        }

        public bool IsHidden(AnimalAI a) => Hidden(Eye, a, a.transform.position, a.transform.rotation, a.Scale);
        public float VisibleFraction(AnimalAI a) => Visible(Eye, a, a.transform.position, a.transform.rotation, a.Scale);
        /// <summary>Điểm lùi sâu thêm <paramref name="dist"/> m theo hướng nhìn của camera (ra sau vật che, vào sâu trong rừng) —
        /// rời bãi mà tới nơi vẫn còn lộ.</summary>
        public Vector3 Deeper(Vector3 p, float dist = 4f)
        {
            var q = p + AnimalVision.Flat(p - Eye).normalized * dist;
            return Sample(ref q, 2.5f) ? q : p;
        }

        /// <summary>Góc (độ) của điểm p nhìn từ thợ săn, so với hướng nhìn ban đầu (phải +).</summary>
        float Bearing(Vector3 p) => Vector3.SignedAngle(forward, AnimalVision.Flat(p - HunterPosition), Vector3.up);

        /// <summary>Khoảng cách hàng bụi bìa rừng theo hướng của p (nội suy giữa 2 vật che bìa rừng kề nhau theo góc).</summary>
        public float EdgeDistance(Vector3 p)
        {
            int n = edges.Length;
            if (n == 0) return float.PositiveInfinity;
            float b = Bearing(p);
            if (b <= edgeBearing[0]) return edgeDist[0];
            if (b >= edgeBearing[n - 1]) return edgeDist[n - 1];
            int i = 1;
            while (edgeBearing[i] < b) i++;
            return Mathf.Lerp(edgeDist[i - 1], edgeDist[i], Mathf.InverseLerp(edgeBearing[i - 1], edgeBearing[i], b));
        }

        /// <summary>Độ sâu vào rừng (m): > 0 = đã qua hàng bụi bìa rừng, < 0 = còn trên đồng cỏ. Bãi không có bìa rừng: −∞.</summary>
        public float ForestDepth(Vector3 p) => HasEdge ? AnimalVision.FlatDist(p, HunterPosition) - EdgeDistance(p) : float.NegativeInfinity;

        /// <summary>Điểm p nằm ở ụ cỏ dưới một bẫy chưa sập (thú tới đây gặm lâu hơn).</summary>
        public bool AtBait(Vector3 p)
        {
            foreach (var t in LogTrap.All)
                if (t != null && !t.IsSprung && AnimalVision.FlatDist(t.BaitPoint, p) < 2.5f) return true;
            return false;
        }

        public bool IsFar(AnimalAI a) => AnimalVision.FlatDist(a.transform.position, HunterPosition) > despawnDistance;

        /// <summary>Kiểm tra (debug): mỗi vật che trong vùng giấu được loài nào (cỡ 1.0, khuất cả khi quay sang nhìn).</summary>
        public List<(CoverPoint cover, float dist, bool[] hides)> SurveyCovers()
        {
            var res = new List<(CoverPoint, float, bool[])>();
            foreach (var c in covers)
            {
                if (c == null || !InZone(c.transform.position, 12f * S, 12f)) continue;
                var hides = species.Select(sp => sp.prefab != null && FindCoverSpot(sp.prefab, c, 1f, true, out _, out _)).ToArray();
                res.Add((c, AnimalVision.FlatDist(c.transform.position, HunterPosition), hides));
            }
            return res;
        }

        // ------------------------------------------------------------ Tiện ích
        Species PickSpecies()
        {
            float sum = species.Where(s => s.prefab != null).Sum(s => s.weight);
            if (sum <= 0f) return null;
            float r = Random.value * sum;
            foreach (var s in species)
            {
                if (s.prefab == null) continue;
                if ((r -= s.weight) <= 0f) return s;
            }
            return species.Last(s => s.prefab != null);
        }

        /// <summary>Đã có thú (sống hoặc xác) gần đó, hoặc vừa thả ở đây: không thả thêm (2 con chui ra cùng một chỗ trông giả).</summary>
        bool Crowded(Vector3 p, AnimalAI[] others)
        {
            float r = CrowdRadius;
            foreach (var a in others)
                if (AnimalVision.FlatDist(a.transform.position, p) < r) return true;
            foreach (var q in recentSpawns)
                if (AnimalVision.FlatDist(q, p) < r) return true;
            return false;
        }

        /// <summary>Bán kính "đông" khi thả: 20 m; màn thú ở gần (vùng nhỏ) thì nhỏ lại theo khoảng xuất hiện.</summary>
        float CrowdRadius => Mathf.Min(20f * S, Mathf.Max(8f, preferredDistance.y * 0.45f));

        /// <summary>Trong khoảng cách đi lại của màn (<see cref="roamDistance"/>).</summary>
        bool InRoam(Vector3 p)
        {
            float d = AnimalVision.FlatDist(p, HunterPosition);
            return d >= roamDistance.x && d <= roamDistance.y;
        }

        /// <summary>Như <see cref="InZone"/> nhưng ở gần thì góc được nới theo dải ngang ±spawnHalfWidth (chỗ nấp lúc thả thú).</summary>
        bool InSpawnZone(Vector3 p, float distMargin = 0f, float yawMargin = 0f)
        {
            var d = AnimalVision.Flat(p - HunterPosition);
            float dist = d.magnitude;
            if (dist < minDistance - Mathf.Min(distMargin, 6f * S) || dist > maxDistance + distMargin) return false;
            float yaw = Mathf.Max(maxYaw, Mathf.Atan2(spawnHalfWidth, Mathf.Max(dist, 1f)) * Mathf.Rad2Deg);
            return Mathf.Abs(Vector3.SignedAngle(forward, d, Vector3.up)) <= yaw + yawMargin;
        }

        float PreferDistance(float d) => d >= preferredDistance.x && d <= preferredDistance.y ? 1f : 0.15f;

        bool InZone(Vector3 p, float distMargin = 0f, float yawMargin = 0f)
        {
            var d = AnimalVision.Flat(p - HunterPosition);
            float dist = d.magnitude;
            if (dist < minDistance - Mathf.Min(distMargin, 6f * S) || dist > maxDistance + distMargin) return false;
            return Mathf.Abs(Vector3.SignedAngle(forward, d, Vector3.up)) <= maxYaw + yawMargin;
        }

        Vector3 RandomZonePoint()
        {
            float yaw = Random.Range(-maxYaw - 10f, maxYaw + 10f);
            float dist = Random.Range(minDistance + 5f * S, maxDistance + 15f * S);
            return HunterPosition + Quaternion.Euler(0f, yaw, 0f) * forward * dist;
        }

        bool Sample(ref Vector3 p, float radius)
        {
            if (!NavMesh.SamplePosition(p, out var h, radius, NavMesh.AllAreas)) return false;
            if (useNavAnchor)
            {
                testPath ??= new NavMeshPath();
                if (!NavMesh.CalculatePath(navAnchor, h.position, NavMesh.AllAreas, testPath) ||
                    testPath.status != NavMeshPathStatus.PathComplete) return false;   // mảng NavMesh rời (hốc đá…)
            }
            p = h.position;
            p.y = AnimalVision.GroundY(p);
            return true;
        }

        bool PathOk(Vector3 a, Vector3 b, float maxLength)
        {
            testPath ??= new NavMeshPath();
            if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, testPath) || testPath.status != NavMeshPathStatus.PathComplete)
                return false;
            var cs = testPath.corners;
            float len = 0f;
            for (int i = 1; i < cs.Length; i++) len += Vector3.Distance(cs[i - 1], cs[i]);
            return len <= maxLength;
        }
    }
}

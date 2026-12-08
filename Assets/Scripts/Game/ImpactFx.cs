using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BeastHunter.Game
{
    /// <summary>
    /// Hiệu ứng "nổ đất" khi đạn / mũi tên chạm vật không phải thú (đất, đá, thân cây, khúc gỗ, bụi cây…):
    /// cục bụi đất tối bung mạnh ở tâm, cục vụn low-poly văng lên rồi rơi theo trọng lực, tia đất bắn vọt,
    /// đám bụi sáng bung ra rồi tan.
    /// Màu theo bề mặt bị trúng (<see cref="Classify"/>: lớp terrain chiếm nhiều nhất tại điểm trúng, hoặc tên object).
    /// Cỡ tăng nhẹ theo khoảng cách tới camera (ở xa vẫn thấy). Particle System dựng bằng code; material / mesh do
    /// BeastHunterHuntSetup tạo và ShooterController truyền vào lúc Awake (<see cref="Configure"/>).
    /// Không dùng UnityEngine.Random (spawner thú chạy theo seed cố định để quay kiểm tra lặp lại được).
    /// </summary>
    public static class ImpactFx
    {
        public enum Surface { Grass, Dirt, Rock, Wood, Leaves }

        /// <summary>Mỗi lần nổ: (loại bề mặt, điểm, tên collider) — để ghi log kiểm tra.</summary>
        public static event Action<Surface, Vector3, string> Spawned;

        struct Palette
        {
            public Color a, b, dust, spray, core;
            public float gravity;
            public int chunks;
        }

        static Material chunkMat, dustMat;
        static Mesh chunkMesh;
        static Camera viewCam;

        public static void Configure(Material chunk, Material dust, Mesh mesh, Camera cam)
        {
            chunkMat = chunk;
            dustMat = dust;
            chunkMesh = mesh;
            viewCam = cam;
        }

        static Color C(int hex, float a = 1f) =>
            new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f, a);

        static Palette For(Surface s) => s switch
        {
            Surface.Grass => new Palette { a = C(0x5E3F25), b = C(0x7BAA3A), dust = C(0xCDB48A), spray = C(0x4E3420), core = C(0x6A4A30), gravity = 1.6f, chunks = 18 },
            Surface.Rock => new Palette { a = C(0x9A9A9C), b = C(0x5E5E63), dust = C(0xDAD6CE), spray = C(0xFFE7A8), core = C(0x7E7B76), gravity = 1.8f, chunks = 16 },
            Surface.Wood => new Palette { a = C(0x7A4C28), b = C(0xD49A5C), dust = C(0xC9AB80), spray = C(0x5E3A1F), core = C(0x7C5A3A), gravity = 1.5f, chunks = 16 },
            Surface.Leaves => new Palette { a = C(0x3F7A22), b = C(0xC2DC4A), dust = C(0xD8DDB0), spray = C(0x355F1C), core = C(0x6B7A3A), gravity = 0.7f, chunks = 20 },
            _ => new Palette { a = C(0x7A5434), b = C(0x4E3420), dust = C(0xD6BE94), spray = C(0x4E3420), core = C(0x6E4C30), gravity = 1.6f, chunks = 18 },
        };

        static bool Has(string n, params string[] keys)
        {
            foreach (var k in keys) if (n.Contains(k)) return true;
            return false;
        }

        /// <summary>Loại bề mặt: terrain → lớp màu chiếm nhiều nhất tại điểm trúng; vật khác → theo tên object
        /// (từ collider đi ngược lên cha: Rock / Bush / Tree, Log… — prefab Pandazole, BluBlu đều đặt tên như vậy).</summary>
        public static Surface Classify(Collider c, Vector3 p)
        {
            if (c == null) return Surface.Dirt;
            if (c is TerrainCollider) return TerrainSurface(c.GetComponent<Terrain>(), p);
            for (var t = c.transform; t != null; t = t.parent)
            {
                string n = t.name.ToLowerInvariant();
                if (Has(n, "rock", "stone", "boulder", "cliff", "mountain", "pebble")) return Surface.Rock;
                if (Has(n, "bush", "leaf", "leaves", "fern", "shrub", "plant", "flower", "grass", "foliage", "canopy")) return Surface.Leaves;
                if (Has(n, "tree", "log", "stump", "trunk", "wood", "branch", "fence", "bridge", "plank", "rope", "trap", "post")) return Surface.Wood;
            }
            return Surface.Dirt;
        }

        static Surface TerrainSurface(Terrain t, Vector3 p)
        {
            if (t == null || t.terrainData == null) return Surface.Dirt;
            var td = t.terrainData;
            var layers = td.terrainLayers;
            if (layers == null || layers.Length == 0 || td.alphamapLayers == 0) return Surface.Grass;
            var local = p - t.transform.position;
            int x = Mathf.Clamp(Mathf.FloorToInt(local.x / td.size.x * td.alphamapWidth), 0, td.alphamapWidth - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt(local.z / td.size.z * td.alphamapHeight), 0, td.alphamapHeight - 1);
            var a = td.GetAlphamaps(x, z, 1, 1);
            int best = 0;
            for (int i = 1; i < a.GetLength(2); i++) if (a[0, 0, i] > a[0, 0, best]) best = i;
            string n = best < layers.Length && layers[best] != null ? layers[best].name.ToLowerInvariant() : "";
            if (Has(n, "dirt", "path", "soil", "mud", "sand", "floor", "ground")) return Surface.Dirt;
            if (Has(n, "rock", "stone", "cliff")) return Surface.Rock;
            return Surface.Grass;
        }

        /// <summary>Nổ đất tại <paramref name="point"/>. size: 1 = đạn súng, 0.7 = mũi tên.</summary>
        /// <summary>Hệ số cỡ chung của nổ đất (bản trước 1 — thu nhỏ 2 lần theo yêu cầu).</summary>
        public static float burstScale = 0.5f;

        public static void Burst(Vector3 point, Vector3 normal, Vector3 shotDir, Collider c, float size)
        {
            if (chunkMat == null || dustMat == null || chunkMesh == null) return;
            var surface = Classify(c, point);
            var pal = For(surface);
            float k = size * burstScale;
            if (viewCam != null) k *= Mathf.Clamp(Vector3.Distance(viewCam.transform.position, point) / 45f, 0.75f, 1.6f);
            if (normal.sqrMagnitude < 1e-4f) normal = -shotDir;
            // hướng văng: theo pháp tuyến, hơi ngược hướng đạn (đất bắn về phía người bắn) và hất lên trên
            var up = (normal.normalized - shotDir.normalized * 0.35f + Vector3.up * 0.25f).normalized;
            var go = new GameObject("ImpactBurst_" + surface);
            go.transform.SetPositionAndRotation(point + normal.normalized * 0.03f, Quaternion.FromToRotation(Vector3.forward, up));
            Core(go.transform, pal, k);
            Chunks(go.transform, pal, k);
            Spray(go.transform, pal, k, surface == Surface.Rock);
            Dust(go.transform, pal, k);
            Object.Destroy(go, 2.5f);
            Spawned?.Invoke(surface, point, c != null ? c.name : "-");
        }

        // ------------------------------------------------------------ Trúng thú

        /// <summary>Giọt đỏ cách điệu (khối low-poly, không vũng máu) khi trúng thú. Tắt = chỉ còn chớp sáng + vụn lông + tia
        /// màu lông (bản nhẹ nhàng hơn nếu cần hạ độ tuổi trên store).</summary>
        public static bool blood = true;

        /// <summary>
        /// Hiệu ứng đạn / tên trúng thú: chớp sáng tròn ở chỗ trúng, vụn lông màu con thú bay ra rồi rơi chậm, giọt đỏ văng
        /// theo trọng lực, vài tia toé kéo dài. Hạ gục / trúng đầu thì nhiều và to hơn. Văng về phía người bắn (thấy rõ từ
        /// camera), hất lên. Cỡ theo khoảng cách tới camera như <see cref="Burst"/>. size: 1 = đạn súng, 0.8 = mũi tên.
        /// </summary>
        public static void HitAnimal(Vector3 point, Vector3 normal, Vector3 shotDir, BeastTarget beast, float size, bool killed, bool vital)
        {
            if (chunkMat == null || dustMat == null || chunkMesh == null) return;
            float k = size * (killed ? 1.15f : 1f);
            // gần (kill cam sát đầu thú ~1 m) thì nhỏ hẳn: chỉ là tia lấm tấm, không phủ kín mặt con thú
            if (viewCam != null) k *= Mathf.Clamp(Vector3.Distance(viewCam.transform.position, point) / 45f, 0.35f, 1.5f);
            if (normal.sqrMagnitude < 1e-4f) normal = -shotDir;
            var up = (normal.normalized - shotDir.normalized * 0.4f + Vector3.up * 0.35f).normalized;
            var go = new GameObject("AnimalHit");
            go.transform.SetPositionAndRotation(point + normal.normalized * 0.02f, Quaternion.FromToRotation(Vector3.forward, up));
            FurColors(beast, out var furA, out var furB);
            HitPop(go.transform, k, vital);
            Tufts(go.transform, furA, furB, k, killed ? 14 : 9);
            if (blood) Drops(go.transform, k, vital ? 12 : killed ? 10 : 7);
            Streaks(go.transform, blood ? C(0xA3161B) : furA, k, vital ? 12 : 8);
            Object.Destroy(go, 2f);
        }

        /// <summary>Màu lông theo loài (tên object: Tiger…, Horse…, còn lại như hươu).</summary>
        static void FurColors(BeastTarget b, out Color a, out Color c)
        {
            string n = b != null ? b.name.ToLowerInvariant() : "";
            if (n.Contains("tiger")) { a = C(0xE0862C); c = C(0x2A1E16); }
            else if (n.Contains("horse")) { a = C(0x7A4E30); c = C(0xD9C3A0); }
            else { a = C(0xA8754A); c = C(0xEDE2CC); }
        }

        /// <summary>Chớp sáng tròn ngay chỗ trúng (0.16 s) — đọc được "đã trúng" cả khi thú ở xa.</summary>
        static void HitPop(Transform parent, float k, bool vital)
        {
            var ps = NewSystem(parent, "Pop", dustMat);
            var main = ps.main;
            main.startLifetime = 0.16f;
            main.startSpeed = 0f;
            main.startSize = (vital ? 1.25f : 0.95f) * k;
            main.startColor = vital ? new Color(1f, 0.92f, 0.55f) : new Color(1f, 0.97f, 0.86f);
            var shape = ps.shape;
            shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(1f, 0.3f, 0.8f);
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.3f, 1f), new Keyframe(1f, 1.3f)));
            ps.Play();
            ps.Emit(2);
        }

        /// <summary>Vụn lông (khối nhỏ màu lông) bung ra, chậm dần, rơi lả tả.</summary>
        static void Tufts(Transform parent, Color a, Color b, float k, int count)
        {
            var ps = NewSystem(parent, "Fur", chunkMat);
            float sk = Mathf.Sqrt(k);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f * sk, 5f * sk);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f * k, 0.12f * k);
            main.startRotation3D = true;
            var anyAngle = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationX = anyAngle;
            main.startRotationY = anyAngle;
            main.startRotationZ = anyAngle;
            main.gravityModifier = 0.45f;
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 55f;
            shape.radius = 0.06f * k;
            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = 2.2f;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            var spin = new ParticleSystem.MinMaxCurve(-8f, 8f);
            rot.x = spin;
            rot.y = spin;
            rot.z = spin;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.6f, 1f), new Keyframe(1f, 0f)));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = chunkMesh;
            r.alignment = ParticleSystemRenderSpace.World;
            ps.Play();
            ps.Emit(count);
        }

        /// <summary>Giọt đỏ cách điệu: khối nhỏ văng nhanh, rơi theo trọng lực, thu nhỏ rồi biến mất (không đọng lại).</summary>
        static void Drops(Transform parent, float k, int count)
        {
            var ps = NewSystem(parent, "Drops", chunkMat);
            float sk = Mathf.Sqrt(k);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f * sk, 6.5f * sk);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f * k, 0.085f * k);
            main.startRotation3D = true;
            var anyAngle = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationX = anyAngle;
            main.startRotationY = anyAngle;
            main.startRotationZ = anyAngle;
            main.gravityModifier = 1.8f;
            main.startColor = new ParticleSystem.MinMaxGradient(C(0xC8191F), C(0x7A0B10));
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.04f * k;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.5f, 0.9f), new Keyframe(1f, 0f)));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = chunkMesh;
            r.alignment = ParticleSystemRenderSpace.World;
            ps.Play();
            ps.Emit(count);
        }

        /// <summary>Vài tia toé kéo dài theo vận tốc, tắt rất nhanh.</summary>
        static void Streaks(Transform parent, Color color, float k, int count)
        {
            var ps = NewSystem(parent, "Streaks", dustMat);
            float sk = Mathf.Sqrt(k);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.26f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f * sk, 10f * sk);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f * k, 0.13f * k);
            main.gravityModifier = 1.5f;
            main.startColor = color;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = 0.03f * k;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(1f, 0.5f, 0.85f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 3f;
            r.velocityScale = 0.03f;
            ps.Play();
            ps.Emit(count);
        }

        static ParticleSystem NewSystem(Transform parent, string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // AddComponent tự chạy với thiết lập mặc định
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;
            var em = ps.emission;
            em.enabled = false;   // chỉ phát 1 lần bằng Emit
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static Gradient Fade(float a0, float tMid, float aMid)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(aMid, tMid), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        /// <summary>Cục vụn low-poly (mesh) văng lên, xoay, rơi theo trọng lực, thu nhỏ dần lúc cuối.</summary>
        static void Chunks(Transform parent, Palette pal, float k)
        {
            var ps = NewSystem(parent, "Chunks", chunkMat);
            float sk = Mathf.Sqrt(k);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f * sk, 9f * sk);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f * k, 0.32f * k);
            main.startRotation3D = true;
            var anyAngle = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationX = anyAngle;
            main.startRotationY = anyAngle;
            main.startRotationZ = anyAngle;
            main.gravityModifier = pal.gravity;
            main.startColor = new ParticleSystem.MinMaxGradient(pal.a, pal.b);
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.12f * k;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            var spin = new ParticleSystem.MinMaxCurve(-12f, 12f);   // rad/s
            rot.x = spin;
            rot.y = spin;
            rot.z = spin;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 1f), new Keyframe(1f, 0f)));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = chunkMesh;
            r.alignment = ParticleSystemRenderSpace.World;
            ps.Play();
            ps.Emit(Mathf.Max(4, Mathf.RoundToInt(pal.chunks * Mathf.Clamp(k, 0.5f, 1f))));
        }

        /// <summary>Vài tia đất (hoặc tia lửa khi trúng đá) bắn vọt lên rất nhanh, kéo dài theo vận tốc.</summary>
        static void Spray(Transform parent, Palette pal, float k, bool sparks)
        {
            var ps = NewSystem(parent, "Spray", dustMat);
            float sk = Mathf.Sqrt(k);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(sparks ? 0.15f : 0.25f, sparks ? 0.3f : 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f * sk, 12f * sk);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f * k, 0.28f * k);
            main.gravityModifier = 2.2f;
            main.startColor = pal.spray;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = sparks ? 40f : 20f;
            shape.radius = 0.05f * k;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(1f, 0.5f, 0.85f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 3f;
            r.velocityScale = 0.03f;
            ps.Play();
            ps.Emit(sparks ? 12 : 16);
        }

        /// <summary>Đám bụi mềm bung ra, chậm dần (drag), to dần rồi tan.</summary>
        static void Dust(Transform parent, Palette pal, float k)
        {
            var ps = NewSystem(parent, "Dust", dustMat);
            float sk = Mathf.Sqrt(k);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f * sk, 3.2f * sk);
            main.startSize = new ParticleSystem.MinMaxCurve(0.9f * k, 1.7f * k);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.03f;
            main.startColor = new Color(pal.dust.r, pal.dust.g, pal.dust.b, 1f);
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 60f;
            shape.radius = 0.3f * k;
            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = 2.5f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(1f, 0.35f, 0.85f);
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.4f, 0.85f), new Keyframe(1f, 1.15f)));
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-1f, 1f);
            ps.Play();
            ps.Emit(11);
        }

        /// <summary>Cục bụi đất tối bung mạnh ngay chỗ trúng trong ~0.35 s — "cú nổ" đọc được rõ trong ống ngắm.</summary>
        static void Core(Transform parent, Palette pal, float k)
        {
            var ps = NewSystem(parent, "Core", dustMat);
            float sk = Mathf.Sqrt(k);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f * sk, 4.5f * sk);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f * k, 1.2f * k);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = pal.core;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 30f;
            shape.radius = 0.1f * k;
            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = 5f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(1f, 0.5f, 0.9f);
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.35f, 1f), new Keyframe(1f, 1.4f)));
            ps.Play();
            ps.Emit(6);
        }
    }
}

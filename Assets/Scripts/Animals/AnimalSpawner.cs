using System;
using System.Collections.Generic;
using System.Linq;
using BeastHunter.Game;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace BeastHunter.Animals
{
    /// <summary>
    /// Thả thú vào bãi săn ở chỗ camera KHÔNG nhìn thấy: sau lưng vật che (CoverPoint) tính từ vị trí camera,
    /// hoặc chỗ khuất bất kỳ (sau gò đất, trong rừng). "Khuất" kiểm tra bằng 27 tia từ camera tới hộp bao con thú,
    /// từ cả vị trí camera hiện tại lẫn vị trí camera khi người chơi quay sang nhìn thẳng chỗ đó.
    /// Mỗi con được giao một điểm đến trong vùng nhìn thấy để đi ra (walk). Cũng chọn điểm đi lang thang,
    /// chỗ khuất để rời đi / chạy trốn cho AnimalAI. Ngừng thả khi đã hạ đủ số thú (ShooterController.KillGoal).
    /// Theo màn chơi (ShooterController.Level): tỉ lệ loài, thú non cần bảo vệ (hươu nhỏ, bắn trúng là thua),
    /// Hổ Chúa (hổ to, nhiều máu, không rời bãi — xuất hiện khi đã hạ đủ bossAfter con; lúc đó ngừng thả thú thường).
    /// Bẫy khúc gỗ: thú đi lang thang hay ghé vào ụ cỏ dưới khúc gỗ (baitChance) → người chơi chờ thời cơ bắn dây.
    /// Bãi có bìa rừng (vật che <see cref="CoverPoint.edge"/>): thú có sẵn đầu ván núp sau cụm cây lớn giữa bãi (người chơi có
    /// thú để bắn ngay), thú đến sau đi ra từ trong rừng (sau hàng bụi bìa rừng) ra đồng cỏ; rời bãi / chạy trốn thì đi (chạy) vào lại rừng — điểm sâu <see cref="exitDepth"/>
    /// sau hàng bụi — và chỉ biến mất khi đã ở trong rừng (<see cref="ForestDepth"/> > 0) + khuất tầm nhìn: không còn cảnh thú biến
    /// mất sau bụi giữa đồng cỏ (người chơi nhìn quanh bụi không thấy đâu). Thú đang rời bãi / đã chạy vào rừng không chiếm chỗ
    /// trong maxAlive (con mới vẫn ra đều).
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public class AnimalSpawner : MonoBehaviour
    {
        [Serializable]
        public class Species
        {
            public AnimalAI prefab;
            [Min(0f)] public float weight = 1f;
            [Tooltip("Ngẫu nhiên tỉ lệ to/nhỏ của từng con.")]
            public Vector2 scale = new Vector2(0.92f, 1.08f);
        }

        [Header("Tham chiếu")]
        public ShooterController shooter;
        public Species[] species;
        public CoverPoint[] covers;
        [Tooltip("Layer chặn tầm nhìn: mọi thứ trừ layer thú, UI, Ignore Raycast.")]
        public LayerMask visionMask = ~0;

        [Header("Nhịp xuất hiện")]
        [Tooltip("Số thú trên bãi tối đa (tính cả con đang đi / chạy ra mà chưa vào rừng).")]
        public int maxAlive = 3;
        [Tooltip("Ít hơn chừng này con trên bãi thì thả con mới gần như ngay (refillDelay) thay vì chờ spawnDelay.")]
        public int minAlive = 2;
        public float refillDelay = 0.8f;
        public int startCount = 2;
        public Vector2 spawnDelay = new Vector2(3f, 7f);
        [Tooltip("0 = ngẫu nhiên mỗi ván. Kiểm tra tự động: tham số dòng lệnh -bhSeed N.")]
        public int seed = 0;

        [Header("Thú dễ tìm (theo màn chơi)")]
        [Tooltip("Thú mới (thú thường, thú non) ra từ sau vật che là chính; không tìm được chỗ nấp thì đi vào từ ngay ngoài mép " +
                 "trái / phải khung nhìn (thấy ngay khi nó bước vào).")]
        public bool sideFallback = true;
        [Tooltip("Tỉ lệ thú mới ra từ sau vật che (đá / bụi / bìa rừng); còn lại đi vào từ ngay ngoài mép khung nhìn (thấy ngay).")]
        [Range(0f, 1f)] public float coverSpawnChance = 0.3f;
        [Tooltip("Chỗ thả ở ngoài mép khung nhìn thường (FOV normalFov) thêm chừng này độ.")]
        public Vector2 sideOffset = new Vector2(4f, 10f);
        [Tooltip("Thú đầu ván (sảnh) đứng sẵn trong tầm nhìn, đang gặm cỏ.")]
        public bool openingVisible = true;
        [Tooltip("Thú không tự rời bãi (bị bắn / giật mình vẫn chạy trốn).")]
        public bool stayOnField;
        [Tooltip("Hệ số tốc độ chạy trốn của thú (màn dễ < 1).")]
        [Range(0.1f, 1f)] public float fleeSpeedMul = 1f;

        [Header("Thú non, trùm, mồi bẫy (theo màn chơi)")]
        [Tooltip("Số thú non tối đa cùng lúc (0 = không có).")]
        public int babies;
        public float babyScale = 0.55f;
        [Tooltip("Hạ đủ chừng này con thì Hổ Chúa xuất hiện (−1 = không có trùm).")]
        public int bossAfter = -1;
        public float bossScale = 1.7f;
        [Tooltip("Máu Hổ Chúa (số phát vào thân), trúng đầu trừ bossVitalDamage.")]
        public int bossHits = 6, bossVitalDamage = 3;
        public Color bossTint = new Color(0.78f, 0.6f, 0.52f);
        [Tooltip("Mỗi lần chọn điểm đi lang thang: xác suất ghé ụ cỏ dưới bẫy khúc gỗ gần đó (≤ baitRange × rangeScale).")]
        [Range(0f, 1f)] public float baitChance = 0.6f;
        public float baitRange = 75f;
        [Tooltip("Gặm cỏ ở ụ mồi lâu hơn chừng này lần.")]
        public float baitGrazeMul = 1.8f;

        [Header("Thú săn mồi (theo màn chơi)")]
        [Tooltip("Lợn lòi tối đa cùng lúc — chỉ ra khi có thú non trên bãi.")]
        public int boars;
        [Tooltip("Gấu tối đa cùng lúc — chỉ ra khi có thú thường trên bãi.")]
        public int bears;
        [Tooltip("Con đầu tiên ra sau chừng này giây.")]
        public float predatorDelay = 8f;
        [Tooltip("Con trước bị hạ thì con sau ra sau chừng này giây.")]
        public Vector2 predatorRespawn = new Vector2(8f, 14f);

        [Header("Bìa rừng: thú vào / ra bãi (cần vật che edge)")]
        [Tooltip("Thú đến sau đầu ván: tỉ lệ đi ra từ bìa rừng (trong rừng, sau hàng bụi); còn lại sau cụm cây giữa bãi. " +
                 "Không tìm được chỗ thì thử loại kia. Không có vật che edge: như cũ.")]
        [Range(0f, 1f)] public float edgeSpawnChance = 0.5f;
        [Tooltip("Đầu ván (startCount con): tỉ lệ thả ở bìa rừng — còn lại đã có sẵn trên đồng cỏ (núp sau cụm cây giữa bãi) " +
                 "để người chơi có thú để bắn ngay.")]
        [Range(0f, 1f)] public float openingEdgeChance = 0f;
        [Tooltip("Rời bãi / chạy trốn: đích sâu chừng này (m) sau hàng bụi bìa rừng — khuất sớm hơn thì biến mất sớm hơn.")]
        public float exitDepth = 15f;
        [Tooltip("Chạy trốn thẳng: điểm cuối nằm sâu chừng này trong rừng.")]
        public float straightDepth = 12f;
        [Tooltip("Chạy trốn thẳng: đường thẳng phải vào rừng ít nhất chừng này (qua hàng bụi bìa rừng) mới nhận.")]
        public float straightMinDepth = 2f;
        [Tooltip("Đi ra đồng cỏ: điểm đến đầu tiên cách chỗ thả trong rừng chừng này (m), phía thợ săn, cách bìa rừng ≥ 4 m.")]
        public Vector2 emergeFromForest = new Vector2(15f, 55f);

        [Header("Bãi trống (thú hay ghé vào, nhìn thấy trọn từ bệ)")]
        [Tooltip("(x, y, z, bán kính) — do map builder gán.")]
        public Vector4[] clearings = new Vector4[0];
        [Tooltip("Mỗi lần chọn điểm đi lang thang: xác suất đi tới một bãi trống khác (trong clearingRange × rangeScale).")]
        [Range(0f, 1f)] public float clearingChance = 0.55f;
        public float clearingRange = 60f;

        [Header("Vùng săn (tính từ thợ săn, theo hướng nhìn ban đầu)")]
        public float minDistance = 28f;
        public float maxDistance = 120f;
        public float maxYaw = 70f;
        [Tooltip("Thú chạy xa hơn khoảng này thì biến mất.")]
        public float despawnDistance = 160f;
        [Tooltip("Khoảng cách xuất hiện ưu tiên (m): vật che trong khoảng này được chọn nhiều hơn.")]
        public Vector2 preferredDistance = new Vector2(40f, 90f);
        [Tooltip("Thú đi lang thang / ghé bãi trống chỉ trong khoảng cách này (m) — theo màn: near × 0.8 … far × 1.15. Thú ra xa hơn " +
                 "(từ bìa rừng, sau cụm cây xa) thì đi dần vào khoảng này.")]
        public Vector2 roamDistance = new Vector2(0f, 999f);
        [Tooltip("Chỗ nấp lúc thả thú ở gần được lệch khỏi góc ±maxYaw, miễn nằm trong dải ngang ±spawnHalfWidth m (≈ bề ngang góc " +
                 "±15° ở 45 m): bụi gần bệ ở ±20–30° vẫn giấu được thú, thú đi ra vào góc nhìn.")]
        public float spawnHalfWidth = 12f;
        [Tooltip("Hệ số cho các quãng đường cố định (đi lang thang 10–28 m, tìm chỗ nấp, chạy trốn 40–70 m, khoảng cách giữa các con…) " +
                 "theo cỡ bãi săn: 1 = bãi sâu 120 m.")]
        [Range(0.3f, 1f)] public float rangeScale = 1f;
        [Tooltip("Giữa bãi săn (thú ra tới rìa vùng thì quay vào đây). Tắt = điểm giữa vùng săn theo hướng nhìn.")]
        public bool useZoneCenter;
        public Vector3 zoneCenter;
        [Tooltip("Mọi điểm thả / điểm đến phải đi được tới điểm neo này (loại các mảng NavMesh rời: trong hốc đá, đảo khác).")]
        public bool useNavAnchor;
        public Vector3 navAnchor;

        public Vector3 HunterPosition => shooter.hunter.transform.position;
        public Vector3 ZoneCenter => useZoneCenter ? zoneCenter : HunterPosition + forward * ((minDistance + maxDistance) * 0.5f);
        float S => rangeScale;
        public Vector3 Eye => shooter.cam.transform.position;
        public int SpawnCount { get; private set; }
        public int AliveCount => alive.Count;
        /// <summary>(con thú, tỉ lệ nhìn thấy từ camera lúc xuất hiện — đúng thiết kế thì = 0).</summary>
        public event Action<AnimalAI, float> Spawned;
        public event Action<AnimalAI> BossSpawned;
        /// <summary>Con bị thương (chưa chết) biến mất vào rừng — thoát mất.</summary>
        public event Action<AnimalAI> Escaped;
        /// <summary>Hổ Chúa đang trên bãi (kể cả xác chưa lún), null = chưa có / đã mất.</summary>
        public AnimalAI Boss => boss;
        /// <summary>Lợn lòi / gấu vừa ra (từ trong rừng).</summary>
        public event Action<AnimalAI> PredatorSpawned;
        /// <summary>Thú săn mồi còn sống trên bãi.</summary>
        public IReadOnlyList<AnimalAI> Predators => predatorsAlive;

        readonly List<AnimalAI> alive = new List<AnimalAI>();
        readonly List<AnimalAI> babiesAlive = new List<AnimalAI>();
        readonly List<AnimalAI> predatorsAlive = new List<AnimalAI>();
        float predatorTimer;
        AnimalAI boss;
        bool bossSpawned;
        float babyTimer = 2f, bossTimer = 2.5f;
        int bossFails;
        readonly Queue<Vector3> recentSpawns = new Queue<Vector3>();
        float timer;
        Vector3 forward;
        NavMeshPath testPath;
        CoverPoint[] edges = Array.Empty<CoverPoint>();   // vật che bìa rừng, xếp theo góc
        float[] edgeBearing, edgeDist;

        /// <summary>Bãi có bìa rừng: thú vào / ra bãi qua rừng.</summary>
        public bool HasEdge => edges.Length > 0;

        void Start()
        {
            var args = Environment.GetCommandLineArgs();
            int si = Array.IndexOf(args, "-bhSeed");
            if (si >= 0 && si + 1 < args.Length && int.TryParse(args[si + 1], out int s)) seed = s;
            if (seed != 0) Random.InitState(seed);
            var lv = shooter.Level;
            if (lv != null)
            {
                foreach (var sp in species) if (sp.prefab != null) sp.weight = lv.Weight(sp.prefab.name);
                babies = lv.babies;
                bossAfter = lv.bossAfter;
                boars = lv.boars;
                bears = lv.bears;
                predatorDelay = lv.predatorDelay;
                if (lv.predatorsOnly) predatorRespawn = new Vector2(2.5f, 4f);   // chỉ có thú săn mồi: con sau ra gần như ngay
                if (lv.far > 0f)   // độ khó: thú ra xa dần theo màn — cả chỗ xuất hiện lẫn chỗ đi lại
                {
                    preferredDistance = new Vector2(lv.near, lv.far);
                    roamDistance = new Vector2(lv.near * 0.8f, lv.far * 1.15f);
                    minDistance = Mathf.Min(minDistance, roamDistance.x);
                    useZoneCenter = true;   // thú ra rìa vùng đi lại thì quay về giữa khoảng của màn
                    zoneCenter = shooter.hunter.transform.position +
                                 AnimalVision.Flat(shooter.hunter.transform.forward).normalized * ((lv.near + lv.far) * 0.5f);
                }
                if (lv.edgeChance >= 0f) edgeSpawnChance = lv.edgeChance;
                minAlive = Mathf.Max(1, lv.minAlive);
                maxAlive = Mathf.Max(minAlive, lv.maxAlive);
                startCount = minAlive;
                stayOnField = lv.stay;
                fleeSpeedMul = lv.fleeSpeed;
            }
            predatorTimer = predatorDelay;
            forward = AnimalVision.Flat(shooter.hunter.transform.forward).normalized;
            edges = covers.Where(c => c != null && c.edge).OrderBy(c => Bearing(c.transform.position)).ToArray();
            edgeBearing = edges.Select(c => Bearing(c.transform.position)).ToArray();
            edgeDist = edges.Select(c => AnimalVision.FlatDist(c.transform.position, HunterPosition)).ToArray();
            for (int i = 0; i < startCount; i++)   // đầu ván: đứng sẵn trong tầm nhìn (không được thì núp như cũ)
            {
                var sp = PickSpecies();
                if (!(openingVisible && VisibleSpawn(sp, null, alive))) TrySpawn(sp, null, true, null, alive, true);
            }
            timer = Random.Range(spawnDelay.x, spawnDelay.y);
        }

        void Update()
        {
            if (shooter.GameOver) return;
            float dt = Time.deltaTime;
            if (babies > 0 && babiesAlive.Count < babies && (babyTimer -= dt) <= 0f)
                babyTimer = SpawnBaby() ? Random.Range(6f, 12f) : 1.5f;
            if (bossAfter >= 0 && !bossSpawned && shooter.Kills >= bossAfter && (bossTimer -= dt) <= 0f)
                bossTimer = SpawnBoss() ? 0f : 1f;
            if (shooter.Started && predatorsAlive.Count < boars + bears && (predatorTimer -= dt) <= 0f)   // sảnh: chưa thả
                predatorTimer = SpawnPredator() ? Random.Range(predatorRespawn.x, predatorRespawn.y) : 1.5f;
            if (boss != null) return;   // Hổ Chúa đã ra: đấu tay đôi, không thả thêm thú thường
            int onField = OnField();
            if (onField >= maxAlive) return;
            if (onField < minAlive) timer = Mathf.Min(timer, refillDelay);   // luôn giữ ≥ 2 con trên bãi
            if ((timer -= dt) > 0f) return;
            timer = TrySpawn() ? Random.Range(spawnDelay.x, spawnDelay.y) : 1f;   // không tìm được chỗ: thử lại sau 1 s
        }

        /// <summary>Số thú "trên bãi" (người chơi còn thấy / sắp thấy): mọi con còn sống, trừ con đang đi bộ rời bãi
        /// (thả con thay thế luôn) và con chạy trốn đã vào tới rừng (sắp biến mất). Con mới thả đang đi vào vẫn tính.</summary>
        int OnField()
        {
            int n = 0;
            foreach (var a in alive)
            {
                if (a == null) continue;
                if (a.State == AnimalState.Leave) continue;   // đang đi bộ rời bãi: thả con thay thế luôn (thừa thú cũng được)
                if (a.State == AnimalState.Flee && HasEdge && ForestDepth(a.transform.position) > 0f) continue;
                n++;
            }
            return n;
        }

        void OnRemoved(AnimalAI a)
        {
            if (a != null && a.target != null && !a.target.Dead && !a.target.isProtected && a.target.Damage > 0) Escaped?.Invoke(a);
            alive.Remove(a);
            babiesAlive.Remove(a);
            if (predatorsAlive.Remove(a)) predatorTimer = Mathf.Max(predatorTimer, Random.Range(predatorRespawn.x, predatorRespawn.y));
        }

        Species Find(string n) => species.FirstOrDefault(s => s.prefab != null && s.prefab.name == n);

        bool OnFieldNow(AnimalAI a) => a != null && a.State != AnimalState.Dead && (!HasEdge || ForestDepth(a.transform.position) < 0f);

        /// <summary>
        /// Thả thú săn mồi từ trong rừng (sau hàng bụi bìa rừng): lợn lòi khi có thú non trên đồng cỏ, gấu khi có thú thường.
        /// Lợn lòi ưu tiên (thú non cần bảo vệ). Không tính vào maxAlive.
        /// </summary>
        bool SpawnPredator()
        {
            if (shooter.Kills >= shooter.KillGoal) return false;
            int boarCount = predatorsAlive.Count(p => p != null && p.preys == AnimalAI.PreyKind.Babies);
            int bearCount = predatorsAlive.Count(p => p != null && p.preys == AnimalAI.PreyKind.Adults);
            Species sp = null;
            if (boarCount < boars && babiesAlive.Any(OnFieldNow)) sp = Find("Boar");
            else if (bearCount < bears && alive.Any(a => OnFieldNow(a) && !a.target.isBoss)) sp = Find("Bear");
            if (sp == null) return false;
            AnimalAI spawned = null;
            bool ok = TrySpawn(sp, null, true, ai =>
            {
                ai.name = $"{sp.prefab.name}_{SpawnCount:00}";
                ai.neverLeave = true;
                ai.skittish = 0f;
                spawned = ai;
            }, predatorsAlive, false, true);
            if (ok) PredatorSpawned?.Invoke(spawned);
            return ok;
        }

        Species Named(string n) => species.FirstOrDefault(s => s.prefab != null && s.prefab.name == n) ??
                                   species.FirstOrDefault(s => s.prefab != null);

        /// <summary>Thú non: hươu nhỏ, không chết (bắn trúng chỉ bỏ chạy), bắn trúng là thua màn (ShooterController).</summary>
        bool SpawnBaby()
        {
            var sp = Named("Deer");
            return sp != null && TrySpawn(sp, babyScale, true, ai =>
            {
                ai.name = $"{sp.prefab.name}Baby_{SpawnCount:00}";
                ai.target.isProtected = true;
                ai.target.hitsToKill = 999;
                ai.target.vitalColliders = Array.Empty<Collider>();
                ai.skittish = Mathf.Max(ai.skittish, 1.2f);
            }, babiesAlive, side: sideFallback);
        }

        /// <summary>Hổ Chúa: hổ to (bossScale), tối màu, nhiều máu, không rời bãi. Khó tìm chỗ khuất cho con to → thử 5 lần rồi nới.</summary>
        bool SpawnBoss()
        {
            var sp = Named("Tiger");
            if (sp == null) return false;
            Action<AnimalAI> setup = ai =>
            {
                ai.name = "TigerBoss";
                ai.target.isBoss = true;
                ai.target.hitsToKill = bossHits;
                ai.target.vitalDamage = bossVitalDamage;
                ai.neverLeave = true;
                ai.skittish = 0f;
                Tint(ai, bossTint);
                boss = ai;
            };
            // màn có bẫy khúc gỗ: trùm ra ngay cạnh bẫy rồi đi thẳng vào ụ cỏ dưới khúc gỗ (người chơi bắn dây là đè trúng)
            bool ok = SpawnNearTrap(sp, bossScale, setup, alive) || TrySpawn(sp, bossScale, bossFails < 5, setup, alive);
            if (!ok) { bossFails++; return false; }
            bossSpawned = true;
            BossSpawned?.Invoke(boss);
            return true;
        }

        /// <summary>
        /// Thả cạnh bẫy khúc gỗ chưa sập (6–10 m từ ụ cỏ, phía xa / hai bên so với thợ săn — đi vào bẫy theo hướng ngang tầm nhìn),
        /// điểm đến = ụ cỏ dưới khúc gỗ. Không có bẫy / không tìm được chỗ → false.
        /// </summary>
        bool SpawnNearTrap(Species sp, float scale, Action<AnimalAI> setup, List<AnimalAI> list)
        {
            var trap = LogTrap.All.FirstOrDefault(t => t != null && !t.IsSprung);
            if (trap == null || sp == null) return false;
            var bait = trap.BaitPoint;
            if (!Sample(ref bait, 2f)) return false;
            var away = AnimalVision.Flat(bait - HunterPosition).normalized;
            for (int i = 0; i < 30; i++)
            {
                float ang = Random.Range(-110f, 110f);
                var p = bait + Quaternion.Euler(0f, ang, 0f) * away * Random.Range(6f, 10f);
                if (!Sample(ref p, 2f) || (HasEdge && ForestDepth(p) > -3f)) continue;
                if (AnimalVision.FlatDist(p, bait) < 4f || !PathOk(p, bait, 18f)) continue;
                var dir = AnimalVision.Flat(bait - p).normalized;
                if (SpawnAt(sp.prefab, p, Quaternion.LookRotation(dir), scale, setup, list, bait)) return true;
            }
            return false;
        }

        static void Tint(AnimalAI ai, Color tint)
        {
            var mpb = new MaterialPropertyBlock();
            foreach (var r in ai.GetComponentsInChildren<Renderer>())
            {
                var m = r.sharedMaterial;
                if (m == null) continue;
                string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                if (prop == null) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetColor(prop, m.GetColor(prop) * tint);
                r.SetPropertyBlock(mpb);
            }
        }

        // ------------------------------------------------------------ Thả thú
        public bool TrySpawn() => TrySpawn(PickSpecies(), null, true, null, alive, side: sideFallback);

        /// <summary>
        /// Thả 1 con loài <paramref name="sp"/> (cỡ cố định hoặc ngẫu nhiên) ở chỗ khuất; <paramref name="strict"/> = khuất cả khi
        /// người chơi quay sang nhìn; <paramref name="setup"/> chỉnh con thú trước khi nó bắt đầu đi; thêm vào <paramref name="list"/>.
        /// </summary>
        bool TrySpawn(Species sp, float? fixedScale, bool strict, Action<AnimalAI> setup, List<AnimalAI> list, bool opening = false,
                      bool? forceEdge = null, bool side = false)
        {
            if (sp == null) return false;
            float scale = fixedScale ?? Random.Range(sp.scale.x, sp.scale.y);
            var a = sp.prefab;
            var eye = Eye;
            // 0) Phần lớn (1 − coverSpawnChance): đi vào từ ngay ngoài mép khung nhìn — thấy ngay
            if (side && Random.value >= coverSpawnChance && SideSpawn(a, scale, setup, list)) return true;
            // 1) Sau lưng vật che (nhìn từ camera): bãi có bìa rừng thì thú đến sau đi ra từ trong rừng (sau hàng bụi bìa rừng),
            //    thú có sẵn đầu ván núp sau cụm cây giữa bãi; không được thì thử loại kia. Ưu tiên tầm trung (đủ to để thấy, đủ xa để ngắm)
            var others = FindObjectsByType<AnimalAI>();
            bool fromEdge = HasEdge && (forceEdge ?? Random.value < (opening ? openingEdgeChance : edgeSpawnChance));
            for (int pass = 0; pass < (HasEdge ? 2 : 1); pass++)
            {
                bool edgePass = HasEdge && (pass == 0 ? fromEdge : !fromEdge);
                int tries = 0;
                foreach (var c in covers.Where(c => c != null && c.edge == edgePass && !Crowded(c.transform.position, others))
                             .OrderByDescending(c => Random.value * PreferDistance(AnimalVision.FlatDist(c.transform.position, HunterPosition))))
                {
                    if (!InSpawnZone(c.transform.position, 12f * S, 3f)) continue;   // vật che phải nằm trong góc xuất hiện (lề 3° cho bề ngang cụm)
                    if (FindCoverSpot(a, c, scale, strict, out var pos, out var rot) && SpawnAt(a, pos, rot, scale, setup, list)) return true;
                    if (++tries >= 14) break;
                }
            }
            // 1b) Sau vật che giữa bãi, nới điều kiện: chỉ cần khuất từ camera hiện tại (không xét lúc quay ngang hết cỡ)
            if (strict)
            {
                int tries = 0;
                foreach (var c in covers.Where(c => c != null && !c.edge && !Crowded(c.transform.position, others))
                             .OrderByDescending(c => Random.value * PreferDistance(AnimalVision.FlatDist(c.transform.position, HunterPosition))))
                {
                    if (!InSpawnZone(c.transform.position, 12f * S, 3f)) continue;
                    if (FindCoverSpot(a, c, scale, false, out var pos, out var rot) && SpawnAt(a, pos, rot, scale, setup, list)) return true;
                    if (++tries >= 10) break;
                }
            }
            // 1c) Không có chỗ nấp: đi vào từ ngay ngoài mép khung nhìn
            if (side && SideSpawn(a, scale, setup, list)) return true;
            // 2) Chỗ khuất bất kỳ trong vùng (sau gò, trong rừng) — bãi có bìa rừng: chỉ trong rừng
            for (int i = 0; i < 25; i++)
            {
                var p = RandomZonePoint();
                if (Crowded(p, others) || (HasEdge && ForestDepth(p) < 2f)) continue;
                var away = AnimalVision.Flat(p - eye).normalized;
                if (HiddenSpot(a, p, away, scale, strict, out var pos, out var rot) && SpawnAt(a, pos, rot, scale, setup, list)) return true;
            }
            return false;
        }

        static readonly float[] CoverAngles = { 0f, 35f, -35f, 65f, -65f };
        static readonly float[] CoverDepths = { 0.55f, 0.85f, 1.15f };

        /// <summary>
        /// Chỗ nấp sau vật che <paramref name="c"/> (nhìn từ camera): ngay sau lưng rồi lệch dần sang hai bên, sát vật che trước
        /// (bán kính vật che đo tới collider ngoài cùng của cả cụm nên điểm sát tâm hơn thường được che kín hơn).
        /// <paramref name="strict"/>: khuất cả từ camera khi người chơi quay sang nhìn thẳng chỗ đó (lúc thả thú).
        /// </summary>
        public bool FindCoverSpot(AnimalAI a, CoverPoint c, float scale, bool strict, out Vector3 pos, out Quaternion rot)
        {
            var center = c.transform.position;
            var away = AnimalVision.Flat(center - Eye).normalized;
            float half = a.boxSize.z * 0.5f * scale;
            foreach (float k in CoverDepths)
            foreach (float ang in CoverAngles)
            {
                var spot = center + Quaternion.Euler(0f, ang, 0f) * away * (c.radius * k + half * 0.6f + 0.3f);
                if (HiddenSpot(a, spot, away, scale, strict, out pos, out rot)) return true;
            }
            pos = default;
            rot = Quaternion.identity;
            return false;
        }

        bool HiddenSpot(AnimalAI a, Vector3 spot, Vector3 away, float scale, bool strict, out Vector3 pos, out Quaternion rot)
        {
            rot = Quaternion.identity;
            pos = spot;
            if (!Sample(ref pos, 2f) || !InSpawnZone(pos, 15f * S)) return false;   // chỗ nấp cũng trong vùng xuất hiện (thú chỉ ló ra trong góc)
            var side = Vector3.Cross(Vector3.up, away);
            foreach (var dir in new[] { away, -away, side, -side })   // dọc tầm nhìn khó lộ nhất, rồi tới vuông góc
            {
                rot = Quaternion.LookRotation(dir);
                if (strict ? HiddenFromHunter(a, pos, rot, scale) : Hidden(Eye, a, pos, rot, scale)) return true;
            }
            return false;
        }

        bool SpawnAt(AnimalAI prefab, Vector3 pos, Quaternion rot, float scale, Action<AnimalAI> setup, List<AnimalAI> list,
                     Vector3? fixedDest = null)
        {
            Vector3 dest;
            if (fixedDest.HasValue) dest = fixedDest.Value;   // thả ngoài khung nhìn / trong tầm nhìn: hướng đã chọn sẵn
            else
            {
                if (!PickEmergePoint(prefab, pos, scale, out dest)) return false;
                var face = Quaternion.LookRotation(AnimalVision.Flat(dest - pos).normalized);
                if (HiddenFromHunter(prefab, pos, face, scale)) rot = face;   // quay sẵn về hướng sẽ đi nếu vẫn khuất
            }
            recentSpawns.Enqueue(pos);
            while (recentSpawns.Count > 3) recentSpawns.Dequeue();
            var ai = Instantiate(prefab, pos, rot, transform);
            ai.transform.localScale = Vector3.one * scale;
            ai.name = $"{prefab.name}_{++SpawnCount:00}";
            ai.fleeSpeedMul = fleeSpeedMul;
            ai.stayOnField |= stayOnField;
            setup?.Invoke(ai);
            list.Add(ai);
            ai.Removed += OnRemoved;
            ai.Begin(this, dest);
            Spawned?.Invoke(ai, Visible(Eye, prefab, ai.transform.position, ai.transform.rotation, scale));
            return true;
        }

        /// <summary>Nửa góc ngang (độ) của khung nhìn thường (chưa zoom) — màn hình dọc.</summary>
        float HalfHFov
        {
            get
            {
                var cam = shooter.cam;
                float aspect = cam != null && cam.aspect > 0.01f ? cam.aspect : 9f / 16f;
                return Mathf.Atan(Mathf.Tan(shooter.normalFov * 0.5f * Mathf.Deg2Rad) * aspect) * Mathf.Rad2Deg;
            }
        }

        /// <summary>Có thú khác (sống / xác) hoặc chỗ vừa thả trong bán kính r.</summary>
        bool Near(Vector3 p, float r)
        {
            foreach (var o in FindObjectsByType<AnimalAI>())
                if (AnimalVision.FlatDist(o.transform.position, p) < r) return true;
            foreach (var q in recentSpawns)
                if (AnimalVision.FlatDist(q, p) < r) return true;
            return false;
        }

        /// <summary>
        /// Thả ngay ngoài mép trái / phải khung nhìn thường của camera (ngoài thêm <see cref="sideOffset"/> độ + nửa thân),
        /// trên đồng cỏ trong khoảng cách của màn, rồi đi vào vùng thú (cùng phía, chặng ngắn) — người chơi thấy nó bước vào
        /// sau 1–3 s. Bên phía gần vùng thú được thử trước (camera đang quay ra ngoài vùng thì thú vẫn đi vào vùng).
        /// </summary>
        bool SideSpawn(AnimalAI a, float scale, Action<AnimalAI> setup, List<AnimalAI> list)
        {
            var eye = Eye;
            var camFwd = AnimalVision.Flat(shooter.cam.transform.forward);
            camFwd = camFwd.sqrMagnitude > 1e-4f ? camFwd.normalized : forward;
            float camBearing = Vector3.SignedAngle(forward, camFwd, Vector3.up);
            float hh = HalfHFov;
            float first = Random.value < 0.5f ? -1f : 1f;
            if (Mathf.Abs(camBearing) > 4f) first = -Mathf.Sign(camBearing);   // phía quay về vùng thú
            var hunterFlat = AnimalVision.Flat(HunterPosition - eye);
            for (int i = 0; i < 20; i++)
            {
                float s = i % 2 == 0 ? first : -first;
                float target = Random.Range(preferredDistance.x, preferredDistance.y);   // khoảng cách tới thợ săn
                float de = target + Vector3.Dot(hunterFlat, camFwd);                    // ≈ khoảng cách tới camera
                float body = Mathf.Atan2(a.boxSize.z * 0.6f * scale + 0.5f, Mathf.Max(de, 1f)) * Mathf.Rad2Deg;
                float ang = s * (hh + body + Random.Range(sideOffset.x, sideOffset.y));
                var p = eye + Quaternion.Euler(0f, ang, 0f) * camFwd * de;
                if (!Sample(ref p, 3f)) continue;
                float off = Mathf.Abs(Vector3.SignedAngle(camFwd, AnimalVision.Flat(p - eye), Vector3.up));
                if (off < hh + body + 2f) continue;   // NavMesh kéo điểm vào trong khung nhìn
                float dist = AnimalVision.FlatDist(p, HunterPosition), b = Bearing(p);
                if (Mathf.Abs(b) > 75f || dist < roamDistance.x * 0.9f || dist > roamDistance.y || ForestDepth(p) > -4f) continue;
                if (Near(p, 5f)) continue;
                // đích: trong vùng thú, cùng phía với chỗ thả (chặng ngắn), cùng tầm xa, nhìn thấy được (không sau vật che)
                for (int k = 0; k < 10; k++)
                {
                    float db = Mathf.Sign(b == 0f ? s : b) * Random.Range(0f, maxYaw - 2f);
                    if (k >= 6) db = Random.Range(-(maxYaw - 2f), maxYaw - 2f);
                    float dd = Mathf.Clamp(dist * Random.Range(0.85f, 1.15f), roamDistance.x, roamDistance.y);
                    var q = HunterPosition + Quaternion.Euler(0f, db, 0f) * forward * dd;
                    if (!Sample(ref q, 3f) || !InZone(q) || !InRoam(q) || ForestDepth(q) > -4f) continue;
                    var dir = AnimalVision.Flat(q - p);
                    if (dir.sqrMagnitude < 4f) continue;
                    if (Visible(eye, a, q, Quaternion.LookRotation(dir.normalized), scale) < 0.5f) continue;
                    if (!PathOk(p, q, dir.magnitude * 1.6f + 8f)) continue;
                    return SpawnAt(a, p, Quaternion.LookRotation(dir.normalized), scale, setup, list, q);
                }
            }
            return false;
        }

        /// <summary>Thả đứng sẵn trong vùng thú, nhìn thấy rõ (≥ 60% thân) từ camera — thú đầu ván, đang gặm cỏ.</summary>
        bool VisibleSpawn(Species sp, Action<AnimalAI> setup, List<AnimalAI> list)
        {
            if (sp == null) return false;
            var a = sp.prefab;
            float scale = Random.Range(sp.scale.x, sp.scale.y);
            for (int i = 0; i < 40; i++)
            {
                float b = Random.Range(-(maxYaw - 2f), maxYaw - 2f);
                float d = Random.Range(preferredDistance.x, preferredDistance.y);
                var p = HunterPosition + Quaternion.Euler(0f, b, 0f) * forward * d;
                if (!Sample(ref p, 3f) || !InZone(p) || !InRoam(p) || ForestDepth(p) > -4f) continue;
                if (Near(p, Mathf.Max(5f, CrowdRadius * 0.5f))) continue;
                var rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                if (Visible(Eye, a, p, rot, scale) < 0.6f) continue;
                return SpawnAt(a, p, rot, scale, setup, list, p);
            }
            return false;
        }

        static readonly float[] EmergeDistances = { 6f, 9f, 13f, 18f };

        /// <summary>
        /// Điểm ra khỏi chỗ nấp: sang ngang (hơi tiến về phía thợ săn), nhìn thấy rõ (≥ 60%), có đường đi — gần nhất có thể
        /// (6 → 18 m) để thú lộ diện sau vài giây chứ không đi bộ nửa phút.
        /// </summary>
        bool PickEmergePoint(AnimalAI a, Vector3 from, float scale, out Vector3 dest)
        {
            var eye = Eye;
            if (HasEdge && ForestDepth(from) > -2f)   // thả trong rừng: đi ra đồng cỏ (phía thợ săn, chếch sang bên)
            {
                var inward = AnimalVision.Flat(HunterPosition - from).normalized;
                for (int i = 0; i < 24; i++)
                {
                    float dist = Mathf.Lerp(emergeFromForest.x, emergeFromForest.y, (i / 6) / 3f) * Random.Range(0.9f, 1.1f);
                    var dir = Quaternion.Euler(0f, Random.Range(-50f, 50f), 0f) * inward;
                    var p = from + dir * dist;
                    if (!Sample(ref p, 3f) || !InZone(p) || ForestDepth(p) > -4f) continue;
                    if (Visible(eye, a, p, Quaternion.LookRotation(dir), scale) < 0.6f) continue;
                    if (!PathOk(from, p, dist * 1.8f + 6f)) continue;
                    dest = p;
                    return true;
                }
            }
            var los = AnimalVision.Flat(from - eye).normalized;
            var side = Vector3.Cross(Vector3.up, los);
            foreach (float dist in EmergeDistances)
                for (int i = 0; i < 6; i++)
                {
                    float s = Random.value < 0.5f ? -1f : 1f;
                    float ang = Random.Range(-20f, 45f) * Mathf.Deg2Rad;
                    var dir = (side * (s * Mathf.Cos(ang)) - los * Mathf.Sin(ang)).normalized;
                    var p = from + dir * (dist * Mathf.Max(S, 0.6f) * Random.Range(0.9f, 1.15f) * scale);
                    if (!Sample(ref p, 3f) || !InZone(p)) continue;
                    if (Visible(eye, a, p, Quaternion.LookRotation(dir), scale) < 0.6f) continue;
                    if (!PathOk(from, p, dist * Mathf.Max(S, 0.6f) * 2.2f + 4f)) continue;
                    dest = p;
                    return true;
                }
            dest = default;
            return false;
        }

        // ------------------------------------------------------------ Điểm đến cho AnimalAI
        /// <summary>Điểm đi lang thang kế tiếp: ụ cỏ dưới bẫy, hoặc một bãi trống khác (clearingChance), hoặc 10–28 m
        /// (× rangeScale) theo hướng đang đi — trong vùng săn, nhìn thấy được.</summary>
        public Vector3 PickWanderPoint(AnimalAI ai)
        {
            var from = ai.transform.position;
            float scale = ai.Scale;
            foreach (var t in LogTrap.All)   // ụ cỏ dưới bẫy khúc gỗ: hay ghé vào gặm
            {
                if (t == null || t.IsSprung || Random.value > baitChance) continue;
                var bp = t.BaitPoint;
                if (AnimalVision.FlatDist(bp, from) > baitRange * S || AnimalVision.FlatDist(bp, from) < 3f || !InZone(bp)) continue;
                var b = bp + t.transform.right * Random.Range(-1f, 1f) + t.transform.forward * Random.Range(-0.5f, 0.5f);
                if (Sample(ref b, 1.2f) && PathOk(from, b, 70f * S)) return b;
            }
            if (clearings != null && clearings.Length > 0 && Random.value < clearingChance)   // bãi trống: đất trống, thấy rõ
            {
                int n = clearings.Length, k0 = Random.Range(0, n);
                for (int j = 0; j < n; j++)
                {
                    var k = clearings[(k0 + j) % n];
                    var c = new Vector3(k.x, k.y, k.z);
                    float d = AnimalVision.FlatDist(c, from);
                    if (d < k.w * 0.8f || d > clearingRange * S) continue;   // đang đứng trong bãi này / quá xa
                    var off = Random.insideUnitCircle * (k.w * 0.7f);
                    var p = c + new Vector3(off.x, 0f, off.y);
                    if (!Sample(ref p, 2f) || !InZone(p) || !InRoam(p) || !PathOk(from, p, d * 1.6f + 10f)) continue;
                    return p;
                }
            }
            // khoảng đi lại hẹp (màn đầu, sát bệ): chặng ngắn hơn
            float leg = Mathf.Clamp((roamDistance.y - roamDistance.x) / 60f, 0.4f, 1f);
            for (int i = 0; i < 16; i++)
            {
                var dir = Quaternion.Euler(0f, Random.Range(-110f, 110f), 0f) * ai.transform.forward;
                var p = from + dir * (Random.Range(10f, 28f) * S * leg);
                if (!Sample(ref p, 3f) || !InZone(p) || !InRoam(p) || ForestDepth(p) > -4f) continue;   // đi dạo trên đồng cỏ, không vào rừng
                if (Visible(Eye, ai, p, Quaternion.LookRotation(dir), scale) < 0.5f) continue;
                if (!PathOk(from, p, 45f * S)) continue;
                return p;
            }
            var center = ZoneCenter;   // ra rìa vùng: quay vào giữa
            var q = from + AnimalVision.Flat(center - from).normalized * Mathf.Min(15f * S, AnimalVision.FlatDist(center, from));
            return Sample(ref q, 6f) ? q : from;
        }

        /// <summary>Chỗ khuất gần (sau vật che) để rời bãi săn.</summary>
        public Vector3 PickExitPoint(AnimalAI ai)
        {
            var from = ai.transform.position;
            if (HasEdge) return ForestExit(ai, null) ?? Outward(from);   // về rừng (bìa rừng gần nhất)
            var p = HiddenNear(ai, from, 12f * S, 70f * S, null);
            if (p.HasValue) return p.Value;
            var away = AnimalVision.Flat(from - HunterPosition).normalized;
            var q = from + away * (45f * S);
            return Sample(ref q, 10f) ? q : from + away * (20f * S);
        }

        /// <summary>Chỗ chạy trốn: sau vật che xa thợ săn hơn hiện tại; không có thì chạy thẳng ra xa.</summary>
        public Vector3 PickFleePoint(AnimalAI ai, Vector3 danger)
        {
            var from = ai.transform.position;
            if (HasEdge) return StraightForestExit(ai, danger) ?? ForestExit(ai, danger) ?? Outward(from);   // chạy thẳng vào rừng
            var p = HiddenNear(ai, from, 15f * S, 75f * S, danger);
            if (p.HasValue) return p.Value;
            var away = AnimalVision.Flat(from - danger).normalized;
            for (int i = 0; i < 10; i++)
            {
                var q = from + Quaternion.Euler(0f, Random.Range(-50f, 50f), 0f) * away * (Random.Range(40f, 70f) * S);
                if (Sample(ref q, 8f) && PathOk(from, q, 130f * S)) return q;
            }
            for (int i = 0; i < 12; i++)   // bãi nhỏ / sát mép nước: chạy xa thợ săn hơn theo hướng bất kỳ
            {
                var q = from + Quaternion.Euler(0f, Random.Range(-150f, 150f), 0f) * away * (Random.Range(20f, 45f) * S);
                if (Sample(ref q, 8f) && AnimalVision.FlatDist(q, danger) > AnimalVision.FlatDist(from, danger) - 3f &&
                    PathOk(from, q, 130f * S)) return q;
            }
            var r = from + away * (30f * S);
            return Sample(ref r, 15f) ? r : from + away * (30f * S);
        }

        /// <summary>
        /// Điểm trong rừng (sâu <see cref="exitDepth"/> sau hàng bụi bìa rừng) để rời bãi / chạy trốn. Rời bãi: bìa rừng gần
        /// con thú nhất (đi bộ ít). Chạy trốn (<paramref name="danger"/>): bìa rừng gần hướng của chính nó nhìn từ thợ săn —
        /// chạy ra xa, không cắt ngang trước mặt thợ săn — và xa nguy hiểm hơn chỗ đang đứng. Đi vòng qua bên bụi (không xuyên).
        /// </summary>
        Vector3? ForestExit(AnimalAI ai, Vector3? danger)
        {
            var from = ai.transform.position;
            float mine = Bearing(from);
            var list = edges
                .Where(c => danger.HasValue || Mathf.Abs(Bearing(c.transform.position)) <= maxYaw + 5f)   // rời bãi: vẫn trong góc; chạy trốn: hướng nào cũng được
                .Select(c => (c, score: danger.HasValue
                    ? Mathf.Abs(Mathf.DeltaAngle(Bearing(c.transform.position), mine)) * 1.5f + Random.Range(0f, 20f)
                    : AnimalVision.FlatDist(c.transform.position, from) + Random.Range(0f, 15f)))
                .OrderBy(x => x.score).Take(6);
            foreach (var (c, _) in list)
            {
                var cp = c.transform.position;
                var outward = AnimalVision.Flat(cp - HunterPosition).normalized;
                var side = Vector3.Cross(Vector3.up, outward);
                float sgn = Vector3.Dot(from - cp, side) >= 0f ? 1f : -1f;   // đi vòng bên phía con thú
                for (int k = 0; k < 4; k++)
                {
                    var p = cp + outward * (exitDepth * Random.Range(0.85f, 1.15f)) + side * (sgn * Random.Range(0f, c.radius + 3f));
                    if (!Sample(ref p, 4f) || ForestDepth(p) < exitDepth * 0.5f) continue;
                    if (danger.HasValue && AnimalVision.FlatDist(p, danger.Value) < AnimalVision.FlatDist(from, danger.Value) + 5f) continue;
                    if (!PathOk(from, p, Vector3.Distance(from, p) * 1.6f + 20f)) continue;
                    return p;
                }
            }
            return null;
        }

        /// <summary>
        /// Chạy trốn theo một đường thẳng: quét các hướng cách nhau 2° quanh hướng ra xa nguy hiểm (lệch ngẫu nhiên ≤ 40°, nới dần
        /// tới ±100°), lấy hướng gần nhất mà đường thẳng từ chỗ đứng nằm trọn trên NavMesh (không vòng qua đá / bụi) cho tới khi đã
        /// qua hàng bụi bìa rừng (sâu ≥ <see cref="straightMinDepth"/> — lọt khe giữa 2 cụm bụi; không cần tới hết
        /// <see cref="straightDepth"/>). Path chỉ có 2 góc nên AnimalAI chạy một mạch thẳng. Không có hướng nào thì null.
        /// </summary>
        Vector3? StraightForestExit(AnimalAI ai, Vector3 danger)
        {
            var from = ai.transform.position;
            var away = AnimalVision.Flat(from - danger);
            if (away.sqrMagnitude < 1e-4f) away = AnimalVision.Flat(from - HunterPosition);
            away.Normalize();
            float bias = Random.Range(-40f, 40f);
            float fromDanger = AnimalVision.FlatDist(from, danger);
            for (int k = 0; k <= 100; k++)
            {
                float off = bias + (k % 2 == 1 ? 1f : -1f) * 2f * ((k + 1) / 2);
                if (Mathf.Abs(off) > 100f) continue;
                var dir = Quaternion.Euler(0f, off, 0f) * away;
                Vector3 end = from;
                bool deep = false;
                for (float t = 4f; t <= 170f; t += 2f)
                {
                    end = from + dir * t;
                    if (ForestDepth(end) >= straightDepth) { deep = true; break; }
                }
                if (!deep) continue;
                var stop = end;
                if (NavMesh.Raycast(from, end, out var hit, NavMesh.AllAreas)) stop = hit.position - dir * 0.6f;
                if (ForestDepth(stop) < straightMinDepth) continue;                       // bị bụi bìa rừng chặn ngoài bãi
                if (AnimalVision.FlatDist(stop, danger) < fromDanger + 5f) continue;
                if (!Sample(ref stop, 2f)) continue;
                return stop;
            }
            return null;
        }

        /// <summary>Dự phòng: điểm trong rừng thẳng hướng ra xa thợ săn (sâu exitDepth sau bìa rừng).</summary>
        Vector3 Outward(Vector3 from)
        {
            var outward = AnimalVision.Flat(from - HunterPosition).normalized;
            var q = HunterPosition + outward * (EdgeDistance(from) + exitDepth);
            return Sample(ref q, 10f) ? q : from + outward * (30f * S);
        }

        Vector3? HiddenNear(AnimalAI ai, Vector3 from, float minD, float maxD, Vector3? danger)
        {
            var eye = Eye;
            float scale = ai.Scale;
            var list = covers.Where(c => c != null)
                .Select(c => (c, d: AnimalVision.FlatDist(c.transform.position, from)))
                .Where(x => x.d >= minD && x.d <= maxD)
                .OrderBy(x => x.d + Random.Range(0f, 12f * S))
                .Take(12);
            foreach (var (c, _) in list)
            {
                if (danger.HasValue &&
                    AnimalVision.FlatDist(c.transform.position, danger.Value) < AnimalVision.FlatDist(from, danger.Value) + 8f * S)
                    continue;   // chạy trốn: chỗ nấp phải xa thợ săn hơn
                if (!FindCoverSpot(ai, c, scale, false, out var p, out _)) continue;
                if (!PathOk(from, p, maxD * 1.7f)) continue;
                return p;
            }
            return null;
        }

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

// BeastHunterHuntSetup.cs — scene săn thú (nhân vật đứng yên, xoay theo tâm ngắm, giữ nút ngắm / thả bắn).
// Menu: Beast Hunter ▸ Setup Hunt Scene  → Assets/Scenes/Hunt.unity (scene DUY NHẤT của game, đầu Build Settings: sảnh = bãi săn
// của màn kế tiếp, giữ nút bắn = vào trận) + dữ liệu vũ khí (BeastHunterWeaponData.cs) + UI (BeastHunterHuntUI.cs).
// Cần chạy SAU Setup Poses (thêm SpineAim + HunterAim vào Hunter.prefab). Tự chạy Setup Animals nếu chưa có prefab thú.
// Bãi săn: hằng Map — Meadow (mặc định, BeastHunterMeadowBuilder: đồng cỏ + cụm cây / đá + rừng nền), BluBluDemo
// (BeastHunterMapBuilder: map dựng sẵn của pack BluBlu), Generated (BeastHunterForestBuilder, bản cũ). Thú: AnimalSpawner + AnimalAI.
// Batchmode quay kiểm tra (KHÔNG thêm -quit, HuntRecorder tự thoát):
//   Unity.exe -batchmode -projectPath "<project>" -executeMethod BeastHunterHuntSetup.Capture -bhHunt -bhWeapon Rifle -bhSeed 1
//   python Tools/make_motion_gif.py Screenshots/motion_hunt_rifle

using System.Collections.Generic;
using System.IO;
using System.Linq;
using BeastHunter.Aim;
using BeastHunter.Animals;
using BeastHunter.DebugTools;
using BeastHunter.Game;
using BeastHunter.Weapons;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static partial class BeastHunterHuntSetup
{
    const string ScenePath = "Assets/Scenes/Hunt.unity";
    const string EnvMatDir = "Assets/Art/Environment/Materials";
    const string UiDir = "Assets/Art/UI";
    const string ScopeTexPath = UiDir + "/ScopeOverlay.png";
    const string TracerMatPath = "Assets/Art/Effects/M_Tracer.mat";

    [MenuItem("Beast Hunter/Setup Hunt Scene")]
    public static void Run()
    {
        if (!BeastHunterAnimalSetup.PrefabsUpToDate()) BeastHunterAnimalSetup.Run();   // chưa có / Defs đổi tốc độ
        SetupHunterPrefab();
        RenderWeaponArt(SetupWeaponData(), force: false);   // WeaponDef + ảnh ô / ảnh to của màn WEAPONS (chỉ chụp ảnh còn thiếu)
        BeastHunterAudioSetup.Run();   // Resources/SoundLibrary.asset theo file trong Assets/Audio/SFX
        var scope = CreateScopeSprite();
        var ring = CreateRingSprite();
        CreateScene(scope, ring);
        Debug.Log("[HuntSetup] DONE");
    }

    /// <summary>Batchmode: dựng lại scene rồi vào play mode; HuntRecorder (-bhHunt) quay và tự thoát.</summary>
    public static void Capture()
    {
        Run();
        EditorSceneManager.OpenScene(ScenePath);
        EditorApplication.EnterPlaymode();
    }

    // ------------------------------------------------------------ Prefab
    static void SetupHunterPrefab()
    {
        var root = PrefabUtility.LoadPrefabContents(BeastHunterSetup.PrefabPath);
        var anim = root.GetComponent<Animator>();
        var rig = root.transform.Find("WeaponRig");
        if (rig == null) throw new System.Exception("Hunter.prefab chưa có WeaponRig — chạy Beast Hunter ▸ Setup Poses trước.");

        var t = rig.Find("SpineAim");
        if (t == null) { t = new GameObject("SpineAim").transform; t.SetParent(rig, false); }
        t.SetSiblingIndex(0);   // xoay thân TRƯỚC IK hai tay
        var c = t.GetComponent<SpineAimConstraint>();
        if (c == null) c = t.gameObject.AddComponent<SpineAimConstraint>();
        c.data.spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        c.data.chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        c.data.spineShare = 0.45f;
        c.data.aimRotation = new Vector4(0f, 0f, 0f, 1f);
        c.weight = 1f;

        var aim = root.GetComponent<HunterAim>();
        if (aim == null) aim = root.AddComponent<HunterAim>();
        aim.spineAim = c;

        PrefabUtility.SaveAsPrefabAsset(root, BeastHunterSetup.PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }

    // ------------------------------------------------------------ Scene
    static Material Mat(string name, string hex, string dir = EnvMatDir, string shader = "Universal Render Pipeline/Simple Lit")
    {
        BeastHunterSetup.EnsureFolder(dir);
        string path = $"{dir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find(shader);
        ColorUtility.TryParseHtmlString(hex, out var col);
        m.SetColor("_BaseColor", col);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
        EditorUtility.SetDirty(m);
        return m;
    }

    public enum MapStyle
    {
        /// <summary>Đồng cỏ thoáng, vài cụm cây / đá lớn rời nhau giữa bãi, rừng vòng cung làm nền (BeastHunterMeadowBuilder).</summary>
        Meadow,
        /// <summary>Map dựng sẵn của pack BluBlu (Scenes/Demo.unity, BeastHunterMapBuilder) — thợ săn trên bệ ở rìa map.</summary>
        BluBluDemo,
        /// <summary>Bãi sinh bằng code bản cũ (BeastHunterForestBuilder: terrain 400×420 m, rừng dày, nhiều vật che).</summary>
        Generated,
    }

    /// <summary>Bãi săn dùng cho scene Hunt.</summary>
    public const MapStyle Map = MapStyle.Meadow;

    static void CreateScene(Sprite scopeSprite, Sprite ringSprite)
    {
        int animalLayer = BeastHunterAnimalSetup.EnsureLayer(BeastHunterAnimalSetup.AnimalLayerName);
        var sky = new Color(0.66f, 0.8f, 0.9f);
        UnityEngine.SceneManagement.Scene scene;
        CoverPoint[] covers;
        UnityEngine.AI.NavMeshData nav;
        BeastHunterMapBuilder.Result map = null;
        Vector3 hunterPos = Vector3.zero;
        float hunterYaw = 0f;
        if (Map != MapStyle.Generated)
        {
            map = Map == MapStyle.Meadow ? BeastHunterMeadowBuilder.Build(ScenePath, animalLayer)
                                         : BeastHunterMapBuilder.Build(ScenePath, animalLayer);
            scene = map.scene;
            covers = map.covers;
            nav = map.nav;
            hunterPos = map.hunterPos;
            hunterYaw = map.hunterYaw;
        }
        else
        {
            scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = sky;
            RenderSettings.fogStartDistance = 80f;     // thú ở ≤ 120 m vẫn rõ; núi nền ~330 m mờ trong sương
            RenderSettings.fogEndDistance = 430f;
            var sun = Object.FindAnyObjectByType<Light>();
            sun.transform.rotation = Quaternion.Euler(40f, 35f, 0f);
            sun.shadows = LightShadows.Soft;

            // ---- Bãi săn: terrain đồi thoải + rừng + vật che (BeastHunterForestBuilder); thợ săn trên gò, y = 0
            var env = new GameObject("Environment").transform;
            (_, covers) = BeastHunterForestBuilder.Build(env);
            nav = BeastHunterForestBuilder.BakeNavMesh(hunterPos, animalLayer);
        }

        // ---- Nhân vật
        var hunterGo = (GameObject)PrefabUtility.InstantiatePrefab(
            AssetDatabase.LoadAssetAtPath<GameObject>(BeastHunterSetup.PrefabPath), scene);
        hunterGo.name = "Hunter";
        hunterGo.transform.SetPositionAndRotation(hunterPos, Quaternion.Euler(0f, hunterYaw, 0f));
        var weapons = hunterGo.GetComponent<WeaponHandler>();
        var rifle = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/Rifle.prefab").GetComponent<Weapon>();
        var bow = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/Bow.prefab").GetComponent<Weapon>();
        weapons.startWeapon = rifle;

        // ---- NavMesh cho thú (bake sẵn thành asset, nạp lúc chạy)
        var navLoader = new GameObject("NavMesh").AddComponent<NavMeshDataLoader>();
        navLoader.data = nav;

        // ---- Camera + điều khiển
        var cam = Camera.main;
        if (Map == MapStyle.Generated)   // các map khác: giữ skybox + sương của map
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = sky;
        }
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 700f;
        cam.fieldOfView = 55f;

        var game = new GameObject("GameController");
        var shooter = game.AddComponent<ShooterController>();
        shooter.hunter = hunterGo.GetComponent<HunterAim>();
        shooter.weapons = weapons;
        shooter.cam = cam;
        shooter.riflePrefab = rifle;
        shooter.bowPrefab = bow;
        shooter.tracerMaterial = Mat("M_Tracer", "#FFF2B3", "Assets/Art/Effects", "Universal Render Pipeline/Unlit");
        var tracerMat = shooter.tracerMaterial;
        tracerMat.SetFloat("_Surface", 1f);          // Transparent để mờ dần
        tracerMat.SetFloat("_Blend", 0f);
        tracerMat.SetOverrideTag("RenderType", "Transparent");
        tracerMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        tracerMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        tracerMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        tracerMat.SetInt("_ZWrite", 0);
        tracerMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        CreateImpactFx(shooter);

        shooter.killGoal = 5;
        int ignoreShot = (1 << 2) | (1 << 5);   // đạn bỏ qua Ignore Raycast (bệ quan sát), UI
        if (map != null)
        {
            ignoreShot |= 1 << map.foliageLayer;   // đạn bay qua tán lá (tán lá chỉ che tầm nhìn)
            if (map.bushLayer > 0) ignoreShot |= 1 << map.bushLayer;   // và qua bụi cây; gỗ, đá vẫn chặn
            shooter.minPitch = map.minPitch;      // đứng trên bệ: cúi nhìn xuống bãi
            shooter.startLook = map.startLook;
        }
        shooter.hitMask = ~ignoreShot;

        // ---- Thú: xuất hiện sau vật che (chỗ camera không thấy), đi ra bãi, bị bắn thì chạy
        var spawner = game.AddComponent<AnimalSpawner>();
        spawner.shooter = shooter;
        spawner.covers = covers;
        spawner.visionMask = ~((1 << animalLayer) | (1 << 2) | (1 << 5));   // trừ thú, Ignore Raycast, UI
        spawner.species = BeastHunterAnimalSetup.Defs.Select(d => new AnimalSpawner.Species
        {
            prefab = BeastHunterAnimalSetup.LoadPrefab(d.name),
            weight = d.weight,
        }).ToArray();
        if (map != null)
        {
            spawner.minDistance = map.minDistance;
            spawner.maxDistance = map.maxDistance;
            spawner.maxYaw = map.maxYaw;
            spawner.preferredDistance = map.preferred;
            spawner.despawnDistance = map.maxDistance + 45f;   // thú chạy vào rừng (bìa rừng tới ~124 m + 15 m) không bị xoá sớm
            spawner.rangeScale = map.rangeScale;
            spawner.useZoneCenter = true;
            spawner.zoneCenter = map.zoneCenter;
            spawner.useNavAnchor = true;
            spawner.navAnchor = map.navAnchor;
            spawner.clearings = map.clearings ?? new Vector4[0];
        }
        if (map != null && map.layouts != null && map.layouts.Length > 0)   // Meadow: mỗi màn một bố cục giữa bãi
        {
            var hl = navLoader.gameObject.AddComponent<HuntLayouts>();
            hl.spawner = spawner;
            hl.loader = navLoader;
            hl.sharedCovers = map.sharedCovers ?? new CoverPoint[0];
            hl.layouts = map.layouts.Select(l => new HuntLayouts.Layout { root = l.root, nav = l.nav, covers = l.covers }).ToArray();
        }

        // ---- Bẫy khúc gỗ treo (bãi Meadow): màn nào dùng bao nhiêu cái do HuntLevels quyết định, thừa thì ẩn lúc chạy
        shooter.traps = Map == MapStyle.Meadow ? BuildTraps(hunterPos) : new LogTrap[0];

        var canvas = BuildUI(shooter, spawner, scopeSprite, ringSprite);

        // ---- Kiểm tra tự động (chỉ chạy khi có -bhHunt): camera bám theo con thú + bản đồ từ trên cao
        Camera ExtraCam(string name, float fov)
        {
            var c = new GameObject(name).AddComponent<Camera>();
            c.enabled = false;
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = sky;
            c.fieldOfView = fov;
            c.nearClipPlane = 0.1f;
            c.farClipPlane = 700f;
            return c;
        }
        var chase = ExtraCam("Chase", 40f);
        var mapCam = ExtraCam("Map", 60f);
        var rec = new GameObject("HuntRecorder").AddComponent<HuntRecorder>();
        if (map != null)
        {
            rec.mapCenter = map.mapCenter;
            rec.mapHalfSize = map.mapHalfSize;
        }
        mapCam.orthographic = true;
        mapCam.orthographicSize = rec.mapHalfSize;
        mapCam.transform.SetPositionAndRotation(new Vector3(rec.mapCenter.x, hunterPos.y + 150f, rec.mapCenter.z), Quaternion.Euler(90f, 0f, 0f));
        rec.shooter = shooter;
        rec.spawner = spawner;
        rec.cameras = new[] { cam, chase };
        rec.mapCamera = mapCam;
        rec.canvas = canvas;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureBuildOrder();
        AssetDatabase.SaveAssets();
        Debug.Log("[HuntSetup] scene " + ScenePath);
    }

    // ------------------------------------------------------------ Bẫy khúc gỗ treo
    /// <summary>Chỗ đặt bẫy trên bãi Meadow (x, z): trong bãi trống, cạnh đường mòn (bảng TrapSpots của BeastHunterMeadowBuilder).</summary>
    static Vector2[] TrapSpots => BeastHunterMeadowBuilder.TrapSpots;

    /// <summary>
    /// Dựng bẫy bằng khối cơ bản: 2 cột + xà ngang (cao ~5 m), khúc gỗ to (Ø 0.64 m, dài 3.6 m) treo ngang ở 3.3 m bằng 1 dây đỏ
    /// + 2 dây chẽ, mảnh vải đỏ ở nút dây (dễ thấy qua ống ngắm), ụ cỏ non bên dưới làm mồi. Trục X của bẫy vuông góc hướng
    /// nhìn từ bệ (thấy khúc gỗ nằm ngang). Collider dây to hơn sợi dây (bắn trúng dễ); cột chặn NavMesh (carve).
    /// </summary>
    static LogTrap[] BuildTraps(Vector3 hunterPos)
    {
        var terrain = Object.FindAnyObjectByType<Terrain>();
        var root = new GameObject("Traps").transform;
        var wood = Mat("M_TrapWood", "#6E4A2C");
        var logMat = Mat("M_TrapLog", "#96673B");
        var endMat = Mat("M_TrapLogEnd", "#DDB77F");
        var ropeMat = Mat("M_TrapRope", "#C2452E");
        var flagMat = Mat("M_TrapFlag", "#EE5A2E");
        var baitMat = Mat("M_TrapBait", "#A6D85E");
        var list = new List<LogTrap>();
        int count = Mathf.Min(TrapSpots.Length, HuntLevels.All.Max(l => l.traps));   // chỉ dựng số bẫy màn nhiều nhất cần (Hổ Chúa: 1)
        for (int i = 0; i < count; i++)
        {
            var pos = new Vector3(TrapSpots[i].x, 0f, TrapSpots[i].y);
            pos.y = terrain != null ? terrain.SampleHeight(pos) + terrain.transform.position.y : 0f;
            var fwd = pos - hunterPos;
            fwd.y = 0f;
            var go = new GameObject($"LogTrap_{i + 1}");
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd.normalized));
            var t = go.transform;

            GameObject Part(string name, PrimitiveType type, Transform parent, Vector3 lpos, float rotZ, Vector3 scale, Material m, bool collider)
            {
                var p = GameObject.CreatePrimitive(type);
                p.name = name;
                p.transform.SetParent(parent, false);
                p.transform.localPosition = lpos;
                p.transform.localRotation = Quaternion.Euler(0f, 0f, rotZ);
                p.transform.localScale = scale;
                p.GetComponent<MeshRenderer>().sharedMaterial = m;
                if (!collider) Object.DestroyImmediate(p.GetComponent<Collider>());
                return p;
            }
            // Khung: 2 cột cắm đất + xà ngang
            foreach (float x in new[] { -2.25f, 2.25f })
            {
                var post = Part("Post", PrimitiveType.Cylinder, t, new Vector3(x, 2.5f, 0f), 0f, new Vector3(0.26f, 2.6f, 0.26f), wood, true);
                var ob = post.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                ob.shape = UnityEngine.AI.NavMeshObstacleShape.Capsule;
                ob.carving = true;
                ob.carveOnlyStationary = true;
            }
            Part("Crossbar", PrimitiveType.Cylinder, t, new Vector3(0f, 4.95f, 0f), 90f, new Vector3(0.22f, 2.55f, 0.22f), wood, true);
            // Dây treo (ẩn khi đứt): dây chính + nút + 2 dây chẽ xuống 2 đầu khúc gỗ + mảnh vải đỏ phía thợ săn
            var rope = new GameObject("TrapRope");
            rope.transform.SetParent(t, false);
            Part("Rope", PrimitiveType.Cylinder, rope.transform, new Vector3(0f, 4.4f, 0f), 0f, new Vector3(0.09f, 0.45f, 0.09f), ropeMat, false);
            Part("Knot", PrimitiveType.Sphere, rope.transform, new Vector3(0f, 3.95f, 0f), 0f, Vector3.one * 0.17f, ropeMat, false);
            foreach (float sx in new[] { -1f, 1f })
            {
                float dx = 1.15f * sx, dy = -0.35f;
                Part("Bridle", PrimitiveType.Cylinder, rope.transform, new Vector3(dx * 0.5f, 3.95f + dy * 0.5f, 0f),
                     Mathf.Atan2(-dx, dy) * Mathf.Rad2Deg, new Vector3(0.07f, Mathf.Sqrt(dx * dx + dy * dy) * 0.5f, 0.07f), ropeMat, false);
            }
            Part("Flag", PrimitiveType.Cube, rope.transform, new Vector3(0f, 4.25f, -0.07f), 8f, new Vector3(0.36f, 0.44f, 0.02f), flagMat, false);
            var rc = rope.AddComponent<CapsuleCollider>();
            rc.direction = 1;
            rc.center = new Vector3(0f, 4.3f, 0f);
            rc.radius = 0.3f;
            rc.height = 1.5f;
            // Khúc gỗ: trục dọc theo X của bẫy, 2 mặt cắt sáng màu ở 2 đầu
            var log = new GameObject("Log").transform;
            log.SetParent(t, false);
            log.localPosition = new Vector3(0f, 3.3f, 0f);
            Part("Trunk", PrimitiveType.Cylinder, log, Vector3.zero, 90f, new Vector3(0.64f, 1.8f, 0.64f), logMat, true);
            foreach (float x in new[] { -1.805f, 1.805f })
                Part("End", PrimitiveType.Cylinder, log, new Vector3(x, 0f, 0f), 90f, new Vector3(0.56f, 0.01f, 0.56f), endMat, false);
            // Mồi: ụ cỏ non dưới khúc gỗ
            var bait = Part("BaitGrass", PrimitiveType.Sphere, t, new Vector3(0f, 0.02f, 0f), 0f, new Vector3(1.7f, 0.32f, 1.1f), baitMat, false);
            foreach (var (bx, bz, bs) in new[] { (-0.75f, 0.25f, 0.55f), (0.7f, -0.2f, 0.6f), (0.1f, 0.4f, 0.5f) })
                Part("Tuft", PrimitiveType.Sphere, bait.transform, new Vector3(bx / 1.7f, 0.5f, bz / 1.1f), 0f,
                     new Vector3(bs / 1.7f, bs * 0.5f / 0.32f, bs / 1.1f), baitMat, false);

            var trap = go.AddComponent<LogTrap>();
            trap.log = log;
            trap.rope = rope;
            trap.ropeCollider = rc;
            trap.bait = bait.transform;
            trap.logRadius = 0.32f;
            list.Add(trap);
        }
        Debug.Log($"[HuntSetup] {list.Count} bẫy khúc gỗ: {string.Join(", ", list.Select(x => x.transform.position.ToString("F1")))}");
        return list.ToArray();
    }

    /// <summary>Ngôi sao 5 cánh 128×128 (bảng thắng).</summary>
    static bool StarShape(float x, float y)
    {
        const float cx = 64f, cy = 61f, ro = 60f, ri = 25f;
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = (90f + 36f * i) * Mathf.Deg2Rad, r = i % 2 == 0 ? ro : ri;
            pts[i] = new Vector2(cx + r * Mathf.Cos(a), cy + r * Mathf.Sin(a));
        }
        bool inside = false;
        for (int i = 0, j = 9; i < 10; j = i++)
            if ((pts[i].y > y) != (pts[j].y > y) &&
                x < (pts[j].x - pts[i].x) * (y - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x)
                inside = !inside;
        return inside;
    }

    /// <summary>Ghim vị trí 72×96: đầu tròn, nhọn dần xuống mũi ở đáy (chỉ vào con thú bị thương).</summary>
    static bool PinShape(float x, float y)
    {
        float dx = x - 36f, dy = y - 62f;
        if (dx * dx + dy * dy <= 31f * 31f) return true;
        return y >= 3f && y <= 62f && Mathf.Abs(dx) <= (y - 3f) * 0.47f;
    }

    /// <summary>Mũi tên tam giác 40×40 chĩa sang phải (HuntHud xoay theo hướng con thú khi ghim bám mép màn hình).</summary>
    static bool PinArrowShape(float x, float y) => x > 6f && x < 36f && Mathf.Abs(y - 20f) < (36f - x) * 0.6f;

    /// <summary>Trái tim 96×96 (dấu thú non — đừng bắn).</summary>
    static bool HeartShape(float x, float y)
    {
        float u = (x - 48f) / 34f, v = (y - 44f) / 34f;
        float a = u * u + v * v - 1f;
        return a * a * a - u * u * v * v * v <= 0f;
    }

}

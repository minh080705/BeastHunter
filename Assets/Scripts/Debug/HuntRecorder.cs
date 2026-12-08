using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BeastHunter.Aim;
using BeastHunter.Animals;
using BeastHunter.Game;
using UnityEngine;

namespace BeastHunter.DebugTools
{
    /// <summary>
    /// Quay kiểm tra scene Hunt (chỉ chạy với tham số -bhHunt; vũ khí -bhWeapon Rifle|Bow; ngẫu nhiên cố định -bhSeed N).
    /// Kịch bản (thú do AnimalSpawner thả ngẫu nhiên nên mục tiêu chọn lúc chạy):
    ///   1. nhìn về chỗ con thú đầu tiên vừa xuất hiện (phải khuất sau vật che rồi mới đi ra);
    ///   2. con A: ngắm thân, bắn → phải chuyển sang chạy; bám theo, bắn thân lần nữa (đủ 2 phát → chết);
    ///   3. con B: ngắm đầu, bắn → chết ngay;
    ///   4. con C: bắn xuống đất cạnh nó (trượt) → phải giật mình bỏ chạy.
    /// Ghi: Game_*.png (camera game, có UI), Chase_*.png (camera bám theo con đang nhắm), map.png (bản đồ từ trên cao),
    /// motion.csv (tay, nòng, yaw/pitch, số thú hạ…), animals.csv (mỗi frame mỗi con: trạng thái, vị trí, tốc độ,
    /// tỉ lệ nhìn thấy từ camera), covers.csv, events.txt. Xong tự thoát Editor.
    /// Màn chơi: -bhLevel N (mặc định 1). -bhAuto: tự chơi tới khi thắng / thua — mỗi lượt chọn mục tiêu (ưu tiên bẫy khúc gỗ
    /// đang có thú bên dưới → bắn dây; Hổ Chúa → 2 phát thân rồi bắn đầu; thú thường → đầu nếu lộ rõ, không thì thân).
    /// -bhShootBaby: lượt đầu cố ý bắn thú non (phải thua). Kill cam: kịch bản dừng lại, frame nào cũng ghi ảnh.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class HuntRecorder : MonoBehaviour
    {
        [Tooltip("Vùng bản đồ map.png (camera nhìn từ trên xuống): tâm + nửa cạnh (m).")]
        public Vector3 mapCenter = new Vector3(0f, 0f, 95f);
        public float mapHalfSize = 115f;

        public ShooterController shooter;
        public AnimalSpawner spawner;
        public Camera[] cameras;            // [0] camera game, [1] camera bám theo thú
        public Camera mapCamera;
        public Canvas canvas;
        public int fps = 30;
        public int maxFrames = 1100;
        public int width = 360, height = 640;
        public int chaseWidth = 480, chaseHeight = 360;

        enum Aim { Body, Head, Miss, None, Look, Auto }

        class Step
        {
            public string name;
            public int frames;
            public Vector2 look;            // Aim.Look: hướng nhìn (yaw, pitch) cộng thêm vào hướng nhìn đầu ván
            public int ease = 18;           // số frame chuyển hướng nhìn (nhỏ = quét nhanh như vuốt mạnh)
            public Func<AnimalAI> pick;     // chọn mục tiêu lúc bắt đầu (null = giữ mục tiêu cũ)
            public Aim aim;
            public string cmd;              // lúc bắt đầu bước: "press" = giữ nút, "release" = thả nút (bắn),
                                            // "tap" = chạm màn hình (AimPad) — thành lượt giữ nếu ống ngắm còn mở sau phát vừa bắn
            public bool skipIfDead;         // bỏ qua bước nếu mục tiêu đã chết / biến mất (bắn thêm phát nữa nếu chưa chết)
            public float edgeX = -1f;       // ≥ 0: giả lập ngón giữ nút bắn đứng yên ở x = edgeX × bề ngang màn hình
                                            // (sát mép → ShooterController tự lia camera; recorder không điều khiển hướng nhìn)
        }

        bool active, showcase, auto, shootBaby, babyShot;
        LogTrap currentTrap;
        Aim autoAim = Aim.Body;          // tự chơi: ngắm đầu / thân — chọn 1 lần lúc chọn mục tiêu
        int bossShots, resultFrames, killCamFrames, trapWait, woundLeft, lastPins, lastEdgePins;
        HuntHud hud;
        bool lastKillCam, lastResult;
        int passiveFrames, captureEvery = 1;
        readonly Dictionary<AnimalAI, (string name, Vector3 pos, AnimalState state)> lastSeen =
            new Dictionary<AnimalAI, (string, Vector3, AnimalState)>();
        int frame, stepIndex = -1, stepFrame, waitFrames, holdFrames;
        string outDir;
        StringBuilder csv, animalCsv, events;
        RenderTexture rtGame, rtChase;
        Texture2D texGame, texChase;
        Animator anim;
        HunterAim aim;
        List<Step> steps;
        Vector2 lookFrom, lastTo;
        bool lastView, lastFollow;
        AnimalAI current;
        Vector3 missOffset;
        bool missValid;
        readonly Dictionary<AnimalAI, AnimalState> lastState = new Dictionary<AnimalAI, AnimalState>();
        Vector3 firstSpawn;
        bool hasFirstSpawn;
        AnimalAI chaseAnimal;
        float chaseAngle = 50f;
        Quaternion hunterRot0 = Quaternion.identity;

        /// <summary>Bàn chân (xương thấp nhất lúc đứng) để đo trượt chân: chân đang chạm đất phải gần như đứng yên.</summary>
        class Feet
        {
            public Transform[] bones;
            public float[] minH;      // độ cao thấp nhất từng thấy (≈ lúc chạm đất)
            public Vector3[] last, lastLocal;
        }
        readonly Dictionary<AnimalAI, Feet> feet = new Dictionary<AnimalAI, Feet>();

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            active = Array.IndexOf(args, "-bhHunt") >= 0;
            if (!active) { enabled = false; return; }
            int ArgInt(string key, int def)
            {
                int i = Array.IndexOf(args, key);
                return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int v) ? v : def;
            }
            passiveFrames = ArgInt("-bhPassive", 0);    // chỉ quan sát (không bắn) N frame: vòng đời thú xuất hiện → rời bãi → biến mất
            captureEvery = Mathf.Max(1, ArgInt("-bhEvery", 1));   // chỉ ghi ảnh mỗi K frame (CSV vẫn ghi mọi frame)
            // -bhShowcase: không bắn thú, chỉ quét camera trái / phải, giữ / thả nút → xem dáng người, vũ khí, độ trễ thân
            showcase = Array.IndexOf(args, "-bhShowcase") >= 0;
            auto = Array.IndexOf(args, "-bhAuto") >= 0;
            shootBaby = Array.IndexOf(args, "-bhShootBaby") >= 0;
            woundLeft = ArgInt("-bhWound", 0);   // tự chơi: N lượt đầu cố ý bắn thân thú chưa bị thương → xem ghim + thú chạy vào rừng
            if (auto || shootBaby) maxFrames = ArgInt("-bhFrames", 3000);
            int scale = Mathf.Clamp(ArgInt("-bhScale", 1), 1, 4);   // ảnh camera game to hơn (mặc định 360×640)
            width *= scale; height *= scale;
            if (passiveFrames > 0) maxFrames = passiveFrames;
            string weapon = Loadout.Current.ToString().ToLowerInvariant();
            string mode = showcase ? "showcase_" + weapon : passiveFrames > 0 ? "passive"
                        : auto || shootBaby ? $"level{HuntLevels.Index + 1}_{(shootBaby ? "baby_" : "")}{(woundLeft > 0 ? "wound_" : "")}{weapon}" : weapon;
            outDir = $"Screenshots/motion_hunt_{mode}";
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);
            Time.captureFramerate = fps;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;   // không chụp phải shader tạm (màu cyan) khi variant mới chưa biên dịch
#endif
            rtGame = new RenderTexture(width, height, 24);
            rtChase = new RenderTexture(chaseWidth, chaseHeight, 24);
            texGame = new Texture2D(width, height, TextureFormat.RGB24, false);
            texChase = new Texture2D(chaseWidth, chaseHeight, TextureFormat.RGB24, false);
            // UI Overlay không đi qua camera → chuyển sang Screen Space - Camera để ảnh chụp có ống ngắm, nút bắn
            cameras[0].targetTexture = rtGame;
            foreach (var c in FindObjectsByType<Canvas>())   // HUD + lớp kill cam (canvas riêng, vẽ trên cùng)
            {
                if (!c.isRootCanvas) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cameras[0];
                c.planeDistance = c.sortingOrder > canvas.sortingOrder ? 0.25f : 0.3f;
            }
            csv = new StringBuilder("frame,time,action,lx,ly,lz,rx,ry,rz,cx,cy,cz,hx,hy,hz,nx,ny,nz,err,yaw,pitch,kills,fov," +
                                    "lfx,lfy,lfz,rfx,rfy,rfz,aimw,held,view,recoil,ts,killcam,ammo\n");
            animalCsv = new StringBuilder("frame,name,species,state,x,y,z,yaw,speed,anim,vis,dist,target,slide,animv,planted\n");
            events = new StringBuilder();
            spawner.Spawned += OnSpawned;
            spawner.BossSpawned += OnBoss;
            spawner.Escaped += OnEscaped;
            BeastTarget.AnyHit += OnHit;
            ImpactFx.Spawned += OnImpact;
            LogTrap.Sprung += OnTrapSprung;
            LogTrap.Landed += OnTrapLanded;
            spawner.PredatorSpawned += OnPredatorSpawned;
            AnimalAI.PredatorStrike += OnStrike;
            AnimalAI.HuntStarted += OnHuntStarted;
        }

        void OnPredatorSpawned(AnimalAI a) =>
            Event($"THÚ SĂN MỒI {a.name} ra cách {AnimalVision.FlatDist(a.transform.position, spawner.HunterPosition):F0} m " +
                  $"(rừng {spawner.ForestDepth(a.transform.position):F1} m), săn {a.preys}");

        void OnHuntStarted(AnimalAI p, AnimalAI prey) =>
            Event($"{p.name} LAO TỚI {prey.name} (cách {AnimalVision.FlatDist(p.transform.position, prey.transform.position):F1} m)");

        void OnStrike(AnimalAI p, AnimalAI prey, bool killed) =>
            Event($"{p.name} VỒ TRÚNG {prey.name}{(killed ? " → CHẾT (không tính cho người chơi)" : " → chạy chậm ½")}" +
                  $"{(prey.target.isProtected ? ", THÚ NON" : "")}");

        void OnDestroy()
        {
            if (spawner != null) { spawner.Spawned -= OnSpawned; spawner.BossSpawned -= OnBoss; spawner.Escaped -= OnEscaped; }
            BeastTarget.AnyHit -= OnHit;
            if (spawner != null) spawner.PredatorSpawned -= OnPredatorSpawned;
            AnimalAI.PredatorStrike -= OnStrike;
            AnimalAI.HuntStarted -= OnHuntStarted;
            ImpactFx.Spawned -= OnImpact;
            LogTrap.Sprung -= OnTrapSprung;
            LogTrap.Landed -= OnTrapLanded;
        }

        void OnBoss(AnimalAI a) =>
            Event($"HỔ CHÚA XUẤT HIỆN {a.name} cách {AnimalVision.FlatDist(a.transform.position, spawner.HunterPosition):F0} m, " +
                  $"cỡ ×{a.Scale:F2}, máu {a.target.hitsToKill} (đầu −{a.target.vitalDamage})");

        void OnEscaped(AnimalAI a) => Event($"CHẠY THOÁT {a.name} (máu {a.target.Health01:P0})");

        void OnTrapSprung(LogTrap t) => Event($"BẪY {t.name}: dây đứt, {t.Victims} con bên dưới → khúc gỗ rơi");
        void OnTrapLanded(LogTrap t, int killed) => Event($"BẪY {t.name}: khúc gỗ chạm đất, đè chết {killed} con");

        void OnImpact(ImpactFx.Surface s, Vector3 p, string col) =>
            Event($"NỔ ĐẤT {s} ({col}) cách {AnimalVision.FlatDist(p, spawner.HunterPosition):F0} m");

        void OnSpawned(AnimalAI a, float vis)
        {
            var eye2 = shooter.EyeFor(shooter.SolveLook(a.BoxCenterWorld));
            float vis2 = AnimalVision.VisibleFraction(eye2, a.transform.position, a.transform.rotation,
                                                      a.boxCenter * a.Scale, a.boxSize * a.Scale, spawner.visionMask);
            float d = AnimalVision.FlatDist(a.transform.position, spawner.HunterPosition);
            Event($"SPAWN {a.name} at ({a.transform.position.x:F1}, {a.transform.position.z:F1}) dist {d:F0} m" +
                  (spawner.HasEdge ? $" (rừng {spawner.ForestDepth(a.transform.position):F1} m)" : "") + ", " +
                  $"nhìn thấy từ camera: {vis:P0} (khi quay sang nhìn thẳng: {vis2:P0}), đích ({a.Destination.x:F1}, {a.Destination.z:F1})");
            if (!hasFirstSpawn) { firstSpawn = a.BoxCenterWorld; hasFirstSpawn = true; }
        }

        void OnHit(BeastTarget t, bool killed)
        {
            var a = t.GetComponent<AnimalAI>();
            Event($"HIT {t.name} {(killed ? "CHẾT" : "bị thương")} (phát {t.Hits}, máu {t.Health01:P0}{(t.LastHitVital ? ", trúng đầu" : "")}" +
                  $"{(t.isProtected ? ", THÚ NON" : "")}{(t.isBoss ? ", HỔ CHÚA" : "")})" +
                  (a != null ? $", trạng thái {a.State}" : ""));
        }

        void Event(string s)
        {
            events.Append($"[{frame:0000} {frame / (float)fps:F2}s] {s}\n");
            Debug.Log("[Hunt] " + s);
        }

        void Start()
        {
            if (!active) return;
            shooter.StartRound();   // bỏ qua sảnh: vào trận ngay (thú săn mồi, HUD trong trận)
            anim = shooter.weapons.GetComponent<Animator>();
            aim = shooter.hunter;
            hunterRot0 = shooter.hunter.transform.rotation;
            AnimalAI Best(Func<AnimalAI, bool> filter) => AnimalAI.Active
                .Where(a => a != null && a != current && filter(a))
                .Select(a => (a, vis: spawner.VisibleFraction(a), d: AnimalVision.FlatDist(a.transform.position, spawner.HunterPosition)))
                .Where(x => x.vis > 0.5f && x.d < spawner.maxDistance + 20f)
                .OrderByDescending(x => x.vis - x.d / 300f)
                .Select(x => x.a).FirstOrDefault();
            bool Calm(AnimalAI a) => a.State != AnimalState.Flee;
            Step L(string n, int frames, float y, float p, int ease = 18, string cmd = null) =>
                new Step { name = n, frames = frames, aim = Aim.Look, look = new Vector2(y, p), ease = ease, cmd = cmd };
            Step Edge(string n, int frames, float x) => new Step { name = n, frames = frames, aim = Aim.Look, edgeX = x };
            Event($"MÀN {shooter.LevelNumber} \"{shooter.Level?.title}\": hạ {shooter.KillGoal}, đạn {shooter.ammoTotal}, " +
                  $"thú non {spawner.babies}, bẫy {LogTrap.All.Count}, trùm sau {spawner.bossAfter}");
            steps = auto || shootBaby ? AutoSteps() :
            showcase ? new List<Step>
            {
                L("intro", 30, 0f, 0f),
                L("swingL", 30, -50f, 2f, ease: 9),     // vuốt nhanh sang trái: camera tới trước, thân theo sau
                L("holdL", 20, -50f, 2f),
                L("swingR", 34, 45f, -6f, ease: 12),
                L("holdR", 20, 45f, -6f),
                L("center", 30, 0f, 0f, ease: 14),
                L("aim", 36, 0f, 0f, cmd: "press"),      // giữ nút: súng mở ống ngắm / cung kéo dây
                Edge("panR", 45, 0.97f),                 // vẫn giữ, kéo ngón sát mép phải rồi đứng yên → camera lia phải
                Edge("panMid", 12, 0.5f),                // ngón về giữa → dừng lia
                Edge("panL", 60, 0.03f),                 // sát mép trái → lia trái
                L("fire", 40, 0f, 0f, cmd: "release"),
                L("down", 30, 12f, -14f, ease: 16),
            } :
            passiveFrames > 0 ? new List<Step> { new Step { name = "observe", frames = passiveFrames, aim = Aim.None } } :
            new List<Step>
            {
                new Step { name = "intro", frames = 120, aim = Aim.None },
                new Step { name = "turnA", frames = 30, pick = () => Best(Calm), aim = Aim.Body },
                new Step { name = "aimA", frames = 30, aim = Aim.Body, cmd = "press" },
                // phát 2, 3: chạm màn hình ngay lúc ống ngắm còn giữ sau phát trước (đạn chưa tới đích) → giữ tiếp, thả = bắn
                new Step { name = "fireA", frames = 12, aim = Aim.Body, cmd = "release" },
                new Step { name = "aimA2", frames = 25, aim = Aim.Body, cmd = "tap", skipIfDead = true },
                new Step { name = "fireA2", frames = 12, aim = Aim.Body, cmd = "release", skipIfDead = true },
                new Step { name = "aimA3", frames = 25, aim = Aim.Body, cmd = "tap", skipIfDead = true },
                new Step { name = "fireA3", frames = 50, aim = Aim.Body, cmd = "release", skipIfDead = true },
                new Step { name = "watchA", frames = 30, aim = Aim.Body },
                new Step { name = "turnB", frames = 30, pick = () => Best(a => Calm(a) && HeadPoint(a, out _, true)) ?? Best(Calm), aim = Aim.Head },
                new Step { name = "aimB", frames = 35, aim = Aim.Head, cmd = "press" },
                new Step { name = "fireB", frames = 60, aim = Aim.Head, cmd = "release" },
                new Step { name = "turnC", frames = 30, pick = () => Best(a => Calm(a) && MissOffset(a, out _)) ?? Best(Calm), aim = Aim.Miss },
                new Step { name = "aimC", frames = 25, aim = Aim.Miss, cmd = "press" },
                new Step { name = "fireC", frames = 90, aim = Aim.Body, cmd = "release" },
            };
            // Vật che: vị trí, cỡ, khoảng cách, giấu được loài nào (khuất từ camera lúc đầu ván và khi quay sang nhìn)
            var inv = CultureInfo.InvariantCulture;
            var survey = spawner.SurveyCovers().ToDictionary(x => x.cover);
            var names = spawner.species.Select(sp => sp.prefab != null ? sp.prefab.name : "?").ToArray();
            var sb = new StringBuilder("name,x,z,radius,height,dist," + string.Join(",", names) + "\n");
            foreach (var c in spawner.covers.Where(c => c != null))
            {
                var p = c.transform.position;
                sb.Append(c.name).Append(',').Append(p.x.ToString("F2", inv)).Append(',').Append(p.z.ToString("F2", inv))
                  .Append(',').Append(c.radius.ToString("F2", inv)).Append(',').Append(c.height.ToString("F2", inv))
                  .Append(',').Append(AnimalVision.FlatDist(p, spawner.HunterPosition).ToString("F1", inv));
                foreach (var h in survey.TryGetValue(c, out var sv) ? sv.hides : names.Select(_ => false).ToArray())
                    sb.Append(',').Append(h ? 1 : 0);
                sb.Append('\n');
            }
            File.WriteAllText($"{outDir}/covers.csv", sb.ToString());
            Event($"VẬT CHE trong vùng: {survey.Count}; giấu được " +
                  string.Join(", ", names.Select((n, i) => $"{n} {survey.Values.Count(v => v.hides[i])}")));
            RenderMap();
            Debug.Log($"[Hunt] {Loadout.Current} → {outDir}");
        }

        // ------------------------------------------------------------ Tự chơi (-bhAuto / -bhShootBaby)
        List<Step> AutoSteps()
        {
            var list = new List<Step> { new Step { name = "intro", frames = 90, aim = Aim.None } };
            for (int i = 0; i < 24; i++)
            {
                list.Add(new Step { name = $"turn{i}", frames = 26, pick = PickAuto, aim = Aim.Auto });
                list.Add(new Step { name = $"aim{i}", frames = 24, aim = Aim.Auto, cmd = "press" });
                list.Add(new Step { name = $"fire{i}", frames = 40, aim = Aim.Auto, cmd = "release" });
            }
            return list;
        }

        /// <summary>Mục tiêu lượt kế: thú non (-bhShootBaby, 1 lần) → bẫy có thú bên dưới → Hổ Chúa → thú thường lộ rõ nhất.</summary>
        AnimalAI PickAuto()
        {
            currentTrap = null;
            float Vis(AnimalAI a) => spawner.VisibleFraction(a);
            if (shootBaby && !babyShot)
            {
                var baby = AnimalAI.Active.FirstOrDefault(a => a != null && a.target.isProtected && Vis(a) > 0.4f);
                if (baby != null) { babyShot = true; autoAim = Aim.Body; Event($"CỐ Ý BẮN THÚ NON {baby.name}"); return baby; }
                return null;   // chờ thú non lộ diện
            }
            foreach (var t in LogTrap.All)
            {
                if (t == null || !t.WouldKill() || !(FirstHit(RopePoint(t)) is Collider c) || !t.IsRope(c)) continue;
                var victim = t.Under().FirstOrDefault(a => !a.target.isProtected);
                if (victim == null) continue;
                currentTrap = t;
                Event($"BẪY {t.name}: {t.Under().Count} con bên dưới ({victim.name} {victim.State}) → ngắm dây");
                return victim;
            }
            // Màn có bẫy: 40 s đầu không bắn thú thường — chờ thú đi lang thang ghé ụ cỏ dưới bẫy rồi bắn dây
            bool trapReady = LogTrap.All.Any(t => t != null && !t.IsSprung);
            if (trapReady && frame < fps * 40)
            {
                if (trapWait++ == 0) Event("màn có bẫy → chờ thú ghé ụ cỏ dưới khúc gỗ");
                return null;
            }
            // thú săn mồi (lợn lòi, gấu) lộ diện: hạ nó trước — cứu thú non / không để gấu cướp mồi
            var pred = AnimalAI.Active
                .Where(a => a != null && a.IsPredator && !a.target.Dead && Vis(a) > 0.3f &&
                            AnimalVision.FlatDist(a.transform.position, spawner.HunterPosition) < spawner.maxDistance + 20f)
                .OrderBy(a => AnimalVision.FlatDist(a.transform.position, spawner.HunterPosition)).FirstOrDefault();
            if (pred != null)
            {
                autoAim = HeadPoint(pred, out _, true) ? Aim.Head : Aim.Body;
                return pred;
            }
            if (woundLeft > 0)
            {
                var w = AnimalAI.Active
                    .Where(a => a != null && !a.target.isProtected && !a.target.isBoss && a.target.Damage == 0 && a.State != AnimalState.Flee)
                    .Select(a => (a, vis: Vis(a), d: AnimalVision.FlatDist(a.transform.position, spawner.HunterPosition)))
                    .Where(x => x.vis > 0.5f && x.d < spawner.maxDistance + 20f)
                    .OrderByDescending(x => x.vis - x.d / 300f)
                    .Select(x => x.a).FirstOrDefault();
                if (w != null)
                {
                    woundLeft--; autoAim = Aim.Body;
                    Event($"CỐ Ý BẮN THÂN {w.name} → bị thương, xem ghim + chạy vào rừng");
                    return w;
                }
            }
            var boss = spawner.Boss;
            if (boss != null && !boss.target.Dead && Vis(boss) > 0.3f)
            {
                autoAim = bossShots >= 2 && HeadPoint(boss, out _, true) ? Aim.Head : Aim.Body;   // 2 phát thân (thấy máu tụt) rồi bắn đầu
                return boss;
            }
            var pick = AnimalAI.Active
                .Where(a => a != null && !a.target.isProtected && !a.target.isBoss)
                .Select(a => (a, vis: Vis(a), d: AnimalVision.FlatDist(a.transform.position, spawner.HunterPosition)))
                .Where(x => x.vis > 0.5f && x.d < spawner.maxDistance + 20f)
                .OrderByDescending(x => x.vis - x.d / 300f + (x.a.State != AnimalState.Flee ? 0.3f : 0f))
                .Select(x => x.a).FirstOrDefault();
            if (pick != null) autoAim = HeadPoint(pick, out _, true) ? Aim.Head : Aim.Body;
            return pick;
        }

        static Vector3 RopePoint(LogTrap t) => t.ropeCollider is CapsuleCollider cc
            ? cc.transform.TransformPoint(cc.center) : t.ropeCollider.bounds.center;

        void RenderMap()
        {
            const int N = 1024;
            var rt = new RenderTexture(N, N, 24);
            var tex = new Texture2D(N, N, TextureFormat.RGB24, false);
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            mapCamera.targetTexture = rt;
            mapCamera.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, N, N), 0, 0);
            tex.Apply();
            File.WriteAllBytes($"{outDir}/map.png", tex.EncodeToPNG());
            mapCamera.targetTexture = null;
            RenderTexture.active = null;
            RenderSettings.fog = fog;
            var hp = shooter.hunter.transform.position;
            File.WriteAllText($"{outDir}/map.txt", string.Format(CultureInfo.InvariantCulture,
                "center_x={0}\ncenter_z={1}\nhalf_size={2}\npixels={3}\nhunter_x={4}\nhunter_z={5}\nhunter_yaw={6}\n" +
                "min_dist={7}\nmax_dist={8}\npref_min={9}\npref_max={10}\nmax_yaw={11}\n",
                mapCenter.x, mapCenter.z, mapHalfSize, N, hp.x, hp.z, shooter.hunter.transform.eulerAngles.y,
                spawner.minDistance, spawner.maxDistance, spawner.preferredDistance.x, spawner.preferredDistance.y, spawner.maxYaw));
        }

        // ------------------------------------------------------------ Kịch bản
        Vector3 AimPoint(AnimalAI a, Aim mode)
        {
            var bt = a.target;
            var vital = bt.vitalColliders ?? Array.Empty<Collider>();
            Vector3 p;
            if (mode == Aim.Auto)
            {
                if (currentTrap != null && !currentTrap.IsSprung) return RopePoint(currentTrap);
                mode = autoAim;
            }
            if (mode == Aim.Head && vital.Length > 0)
                HeadPoint(a, out p);
            else if (mode == Aim.Miss)
            {
                if (!missValid)   // chọn chỗ đất cạnh con thú mà tia ngắm tới được (không vướng bụi, cây, chính con thú)
                {
                    missValid = true;
                    if (MissOffset(a, out var off)) missOffset = off;
                }
                p = a.transform.position + missOffset;
                p.y = AnimalVision.GroundY(p);
            }
            else
            {
                var center = a.BoxCenterWorld;   // capsule thân gần tâm hộp bao nhất
                var body = a.GetComponentsInChildren<Collider>().Where(c => c.enabled && Array.IndexOf(vital, c) < 0)
                    .OrderBy(c => (Center(c) - center).sqrMagnitude).FirstOrDefault();
                p = body != null ? Center(body) : center;
            }
            // đón đầu: đạn / tên bay thẳng, thú đi tiếp trong lúc đạn bay (+1 frame: camera đặt theo góc nhìn ở frame sau)
            return p + a.Velocity * (1f / fps + shooter.FlightTime(p));
        }

        /// <summary>
        /// Điểm trên đầu (collider chí mạng) mà tia từ camera chạm vào trước tiên — thử tâm rồi 4 điểm lệch quanh tâm.
        /// false nếu đầu bị vai / thân / vật khác che (thú quay lưng, đi chéo ra xa); khi đó p = trung bình các tâm đầu.
        /// strict: chỉ true khi thấy tâm đầu và ≥ 3/4 điểm quanh tâm (còn dư mép — ở 90 m đầu nhún theo bước đi, ngắm sát mép
        /// thì đạn trượt sang vai).
        /// </summary>
        bool HeadPoint(AnimalAI a, out Vector3 p, bool strict = false)
        {
            var vital = a.target.vitalColliders ?? Array.Empty<Collider>();
            p = vital.Length > 0 ? vital.Aggregate(Vector3.zero, (s, c) => s + Center(c)) / vital.Length : a.BoxCenterWorld;
            if (vital.Length == 0) return false;
            Physics.SyncTransforms();
            var fwd = (p - shooter.EyeFor(shooter.SolveLook(p))).normalized;
            var right = Vector3.Cross(Vector3.up, fwd).normalized;
            var up = Vector3.Cross(fwd, right);
            bool Sees(Vector3 q) => FirstHit(q) is Collider h && Array.IndexOf(vital, h) >= 0;
            Vector3[] Ring(Collider c, float k)
            {
                var e = c.bounds.extents;
                float r = Mathf.Min(e.x, e.y, e.z) * k;
                return new[] { up * r, -up * r, right * r, -right * r };
            }
            var cols = vital.OrderByDescending(c => c.bounds.size.sqrMagnitude).ToArray();
            // 1) thấy tâm và ≥ 3/4 điểm quanh tâm (còn dư mép)  2) thấy tâm  3) thấy một điểm quanh tâm — cùng thứ tự cho
            // kiểm tra lẫn ngắm, để ngắm đúng vào chỗ mà bước kiểm tra đã thấy rõ
            foreach (var c in cols)
                if (Sees(Center(c)) && Ring(c, 0.5f).Count(o => Sees(Center(c) + o)) >= 3) { p = Center(c); return true; }
            if (strict) return false;
            foreach (var c in cols)
                if (Sees(Center(c))) { p = Center(c); return true; }
            foreach (var c in cols)
                foreach (var o in Ring(c, 0.6f))
                    if (Sees(Center(c) + o)) { p = Center(c) + o; return true; }
            return false;
        }

        /// <summary>
        /// Chỗ đất cạnh con thú (lệch 4–7 m, không trúng nó) mà tia ngắm tới được cả bây giờ lẫn chỗ nó sẽ tới sau 1 s, 2 s
        /// (lúc thả nút) — không thì bụi / cây giữa đường chặn mất phát trượt, thú không giật mình.
        /// </summary>
        bool MissOffset(AnimalAI a, out Vector3 offset)
        {
            var los = AnimalVision.Flat(a.transform.position - spawner.HunterPosition).normalized;
            var side = Vector3.Cross(Vector3.up, los);
            bool Clear(Vector3 off) => new[] { 0f, 1f, 2f }.All(t =>
            {
                var g = a.transform.position + AnimalVision.Flat(a.Velocity) * t + off;
                g.y = AnimalVision.GroundY(g);
                return FirstHit(g, out var dist) is TerrainCollider && dist < 2.5f;
            });
            foreach (var off in new[] { side * 5f, -side * 5f, side * 4f + los * 3f, -side * 4f + los * 3f, -los * 5f, side * 7f, -side * 7f })
                if (Clear(off)) { offset = off; return true; }
            offset = side * 5f;
            return false;
        }

        Collider FirstHit(Vector3 target) => FirstHit(target, out _);

        /// <summary>Tia từ vị trí camera khi ngắm vào <paramref name="target"/>: chạm collider nào trước; dist = cách target bao xa.</summary>
        Collider FirstHit(Vector3 target, out float dist)
        {
            var eye = shooter.EyeFor(shooter.SolveLook(target));
            var d = target - eye;
            dist = float.MaxValue;
            if (!Physics.Raycast(eye, d.normalized, out var hit, d.magnitude + 1f, shooter.hitMask, QueryTriggerInteraction.Ignore))
                return null;
            dist = Vector3.Distance(hit.point, target);
            return hit.collider;
        }

        /// <summary>Tâm collider theo Transform hiện tại (bounds của collider gắn xương chỉ cập nhật khi physics sync).</summary>
        static Vector3 Center(Collider c) => c switch
        {
            CapsuleCollider cc => cc.transform.TransformPoint(cc.center),
            SphereCollider sc => sc.transform.TransformPoint(sc.center),
            BoxCollider bc => bc.transform.TransformPoint(bc.center),
            _ => c.bounds.center,
        };

        void Update()
        {
            if (steps == null) return;
            if (shooter.KillCamActive) return;   // kill cam: kịch bản dừng (camera do KillCam điều khiển)
            if (shooter.GameOver) return;        // thắng / thua: chỉ ghi tiếp bảng kết quả
            if (stepIndex < 0 || stepFrame >= steps[stepIndex].frames)
            {
                if (stepIndex + 1 >= steps.Count) return;
                var next = steps[stepIndex + 1];
                // bắn đầu: như người chơi thật, giữ ngắm thêm (tối đa 3 s) tới khi đầu không bị vai / thân / vật che khuất
                if (next.cmd == "release" && next.aim == Aim.Head && current != null && current.State != AnimalState.Dead &&
                    !HeadPoint(current, out _, true) && holdFrames < 90)
                {
                    if (holdFrames++ == 0) Event($"CHỜ {current.name} lộ đầu ({current.State})");
                    Track();
                    stepFrame++;
                    return;
                }
                if (holdFrames > 0)
                    Event(holdFrames < 90 ? $"đầu {(current != null ? current.name : "-")} lộ sau {holdFrames} frame chờ"
                                          : "chờ 3 s vẫn bị che — bắn luôn");
                holdFrames = 0;
                if (next.pick != null)
                {
                    var t = next.pick();
                    if (t == null && (waitFrames++ < 150 || auto || shootBaby)) { Track(); return; }   // chờ có con thú lộ diện
                    waitFrames = 0;
                    current = t;
                    missValid = false;
                    if (t != null)
                    {
                        // bắn trượt: xuống đất cách con thú 5 m về một bên (vuông góc tầm nhìn → không trúng nó, không vướng vật che)
                        var los = AnimalVision.Flat(t.transform.position - spawner.HunterPosition).normalized;
                        missOffset = Vector3.Cross(Vector3.up, los) * (UnityEngine.Random.value < 0.5f ? -5f : 5f);
                        Event($"MỤC TIÊU {next.name}: {t.name} ({t.State}, cách {AnimalVision.FlatDist(t.transform.position, spawner.HunterPosition):F0} m)");
                    }
                }
                stepIndex++;
                stepFrame = 0;
                while (steps[stepIndex].skipIfDead && (current == null || current.State == AnimalState.Dead) &&
                       stepIndex + 1 < steps.Count)
                    stepIndex++;
                lookFrom = new Vector2(shooter.Yaw, shooter.Pitch);
                if (steps[stepIndex].cmd == "press") shooter.BeginAim();
                else if (steps[stepIndex].cmd == "tap")
                    Event(shooter.BeginHoldAnywhere(-2)
                        ? $"CHẠM MÀN HÌNH ({steps[stepIndex].name}) khi ống ngắm còn mở{(shooter.FollowingShot ? " (đang chờ phát trước tới đích)" : "")} → thêm 1 lượt giữ"
                        : $"CHẠM MÀN HÌNH ({steps[stepIndex].name}) → chỉ xoay (ống ngắm đã đóng)");
                else if (steps[stepIndex].cmd == "release")
                {
                    // tia tâm ngắm lúc thả: trúng gì (thú / cây / đất) — để biết phát trượt vì sao
                    Physics.SyncTransforms();
                    var ray = shooter.cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                    Event(Physics.Raycast(ray, out var hit, shooter.maxRange, shooter.hitMask, QueryTriggerInteraction.Ignore)
                        ? $"tia ngắm chạm {hit.collider.name} ({hit.collider.transform.root.name}) cách {hit.distance:F1} m"
                        : "tia ngắm không chạm gì");
                    if (current != null && current.target != null && current.target.isBoss) bossShots++;
                    shooter.ReleaseFire();
                    Event($"THẢ NÚT ({steps[stepIndex].name}) mục tiêu {(current != null ? current.name : "-")}" +
                          (current != null ? $" ({current.State}, cách {AnimalVision.FlatDist(current.transform.position, spawner.HunterPosition):F0} m)" : ""));
                }
            }
            Track();
            stepFrame++;
        }

        void Track()
        {
            var s = stepIndex >= 0 ? steps[stepIndex] : null;
            if (s != null && s.edgeX >= 0f)
            {
                shooter.SetHoldPointer(new Vector2(s.edgeX * Screen.width, Screen.height * 0.5f));
                lastTo = lookFrom = new Vector2(shooter.Yaw, shooter.Pitch);
                return;
            }
            shooter.SetHoldPointer(null);
            Vector2 to;
            if (s != null && s.aim == Aim.Look)
                to = shooter.StartLook + s.look;
            else if (s == null || s.aim == Aim.None)
                to = hasFirstSpawn && passiveFrames == 0 && !showcase ? shooter.SolveLook(firstSpawn) : shooter.StartLook;
            else if (current == null)
                to = lastTo;   // mục tiêu vừa khuất mất / xác bị xoá: nhìn tiếp chỗ cũ (không quay ngoắt camera sang chỗ khác)
            else
                to = shooter.SolveLook(AimPoint(current, s.aim));
            lastTo = to;
            int ease = s != null ? s.ease : 18;
            float t = s == null ? 1f : Mathf.Clamp01((stepFrame + 1f) / ease);
            t = t * t * (3f - 2f * t);
            shooter.SetLook(Mathf.LerpAngle(lookFrom.x, to.x, t), Mathf.Lerp(lookFrom.y, to.y, t));
            if (s == null || stepFrame >= ease) lookFrom = to;
        }

        // ------------------------------------------------------------ Ghi hình + log
        void LateUpdate()
        {
            if (steps == null) return;
            if (shooter.FollowingShot != lastFollow)
                Event(shooter.FollowingShot ? "theo dõi phát bắn: giữ ống ngắm tới khi đạn / tên tới đích" : "hết theo dõi phát bắn");
            if (shooter.InAimView != lastView) Event(shooter.InAimView ? "ỐNG NGẮM MỞ" : "ỐNG NGẮM ĐÓNG");
            bool kc = shooter.KillCamActive;
            if (kc != lastKillCam)
                Event(kc ? $"KILL CAM bắt đầu (lần {shooter.killCam.Played}), timeScale {Time.timeScale:F2}"
                         : $"KILL CAM kết thúc sau {killCamFrames} frame ({killCamFrames / (float)fps:F2} s thật)");
            killCamFrames = kc ? killCamFrames + 1 : 0;
            if (shooter.ResultShown && !lastResult)
                Event(shooter.Won ? $"THẮNG: hạ {shooter.Kills}/{shooter.KillGoal}, bắn {shooter.ShotsFired} phát, trượt {shooter.Misses} → {shooter.Stars} sao"
                                  : $"THUA: {shooter.LoseReason} (hạ {shooter.Kills}/{shooter.KillGoal}, bắn {shooter.ShotsFired})");
            lastResult = shooter.ResultShown;
            lastKillCam = kc;
            lastFollow = shooter.FollowingShot;
            lastView = shooter.InAimView;
            LogAnimals();
            Log(kc ? "killcam" : stepIndex >= 0 ? steps[stepIndex].name : "wait");
            if (frame % captureEvery == 0 || kc)
            {
                Capture(cameras[0], rtGame, texGame, "Game", false);
                PlaceChase();
                Capture(cameras[1], rtChase, texChase, "Chase", true);
            }

            bool done = stepIndex == steps.Count - 1 && stepFrame >= steps[stepIndex].frames;
            if (shooter.ResultShown && ++resultFrames >= 75) done = true;   // bảng kết quả đã hiện 2.5 s
            if (++frame >= maxFrames || done)
            {
                File.WriteAllText($"{outDir}/motion.csv", csv.ToString());
                File.WriteAllText($"{outDir}/animals.csv", animalCsv.ToString());
                Event($"KẾT THÚC: {frame} frame, hạ {shooter.Kills}/{shooter.KillGoal} thú, đã thả {spawner.SpawnCount} con");
                File.WriteAllText($"{outDir}/events.txt", events.ToString());
                active = false;
                steps = null;
#if UNITY_EDITOR
                UnityEditor.EditorApplication.Exit(0);
#endif
            }
        }

        void Capture(Camera cam, RenderTexture rt, Texture2D tex, string label, bool restore)
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes($"{outDir}/{label}_{frame:0000}.png", tex.EncodeToPNG());
            if (restore) cam.targetTexture = null;
            RenderTexture.active = null;
        }

        void PlaceChase()
        {
            var cam = cameras[1];
            if (showcase)   // nhìn thợ săn từ trước-phải-trên: xem tư thế cầm vũ khí
            {
                var chest = shooter.hunter.transform.position + Vector3.up * 1.0f;
                var eye = chest + hunterRot0 * new Vector3(2.2f, 0.9f, 2.6f);   // hướng cố định theo bệ: thấy cả người xoay
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(chest - eye));
                return;
            }
            var a = current;
            if (a == null) a = AnimalAI.Active.OrderBy(x => AnimalVision.FlatDist(x.transform.position, spawner.HunterPosition)).FirstOrDefault();
            if (a == null)
            {
                cam.transform.SetPositionAndRotation(new Vector3(0f, 12f, -12f), Quaternion.Euler(14f, 0f, 0f));
                return;
            }
            var c = a.BoxCenterWorld;
            var toHunter = AnimalVision.Flat(spawner.HunterPosition - c).normalized;
            Vector3 Orbit(float ang) => c + Quaternion.Euler(0f, ang, 0f) * toHunter * (9f * a.Scale) + Vector3.up * 2.5f;
            bool Clear(Vector3 p) => !Physics.Linecast(c, p, spawner.visionMask, QueryTriggerInteraction.Ignore);
            if (a != chaseAnimal || !Clear(Orbit(chaseAngle)))   // đổi con hoặc bị cây/bụi che: tìm góc khác
            {
                chaseAnimal = a;
                foreach (float ang in new[] { 50f, -50f, 20f, -20f, 85f, -85f, 120f, -120f, 160f })
                    if (Clear(Orbit(ang))) { chaseAngle = ang; break; }
            }
            var want = Orbit(chaseAngle);
            bool jump = frame == 0 || (cam.transform.position - want).sqrMagnitude > 64f;
            cam.transform.position = jump ? want : Vector3.Lerp(cam.transform.position, want, 0.15f);
            cam.transform.LookAt(c);
        }

        void LogAnimals()
        {
            var inv = CultureInfo.InvariantCulture;
            var all = FindObjectsByType<AnimalAI>();
            foreach (var a in all)
            {
                if (!lastState.TryGetValue(a, out var prev) || prev != a.State)
                {
                    if (lastState.ContainsKey(a) || a.State != AnimalState.Walk)
                        Event($"STATE {a.name}: {(lastState.ContainsKey(a) ? prev.ToString() : "-")} → {a.State}");
                    lastState[a] = a.State;
                }
                var p = a.transform.position;
                animalCsv.Append(frame).Append(',').Append(a.name).Append(',').Append(a.species).Append(',').Append(a.State)
                    .Append(',').Append(p.x.ToString("F3", inv)).Append(',').Append(p.y.ToString("F3", inv))
                    .Append(',').Append(p.z.ToString("F3", inv)).Append(',').Append(a.transform.eulerAngles.y.ToString("F1", inv))
                    .Append(',').Append(a.Speed.ToString("F3", inv))
                    .Append(',').Append((a.animator != null ? a.animator.GetFloat("Speed") : 0f).ToString("F3", inv))
                    .Append(',').Append(spawner.VisibleFraction(a).ToString("F3", inv))
                    .Append(',').Append(AnimalVision.FlatDist(p, spawner.HunterPosition).ToString("F1", inv))
                    .Append(',').Append(a == current ? 1 : 0);
                var (slide, animV, planted) = FootSlide(a);
                animalCsv.Append(',').Append(slide.ToString("F3", inv)).Append(',').Append(animV.ToString("F3", inv))
                         .Append(',').Append(planted).Append('\n');
            }
            foreach (var a in all) lastSeen[a] = (a.name, a.transform.position, a.State);
            if (hud == null) hud = FindFirstObjectByType<HuntHud>();
            if (hud != null && hud.woundPins != null)   // ghim thú bị thương: bao nhiêu cái, cái nào đang chỉ ra mép (thú ngoài khung hình)
            {
                int pins = hud.woundPins.Count(m => m != null && m.gameObject.activeSelf);
                int edge = hud.woundArrows == null ? 0 : hud.woundArrows.Count(m => m != null && m.gameObject.activeInHierarchy);
                if (pins != lastPins || edge != lastEdgePins) Event($"GHIM thú bị thương: {pins} (chỉ ra mép: {edge})");
                lastPins = pins; lastEdgePins = edge;
            }
            foreach (var gone in lastSeen.Keys.Where(k => k == null).ToList())
            {
                var (n, pos, st) = lastSeen[gone];
                if (st != AnimalState.Dead)
                    Event($"BIẾN MẤT {n} ({st}) ở ({pos.x:F1}, {pos.z:F1}) cách {AnimalVision.FlatDist(pos, spawner.HunterPosition):F0} m" +
                          (spawner.HasEdge ? $", sâu trong rừng {spawner.ForestDepth(pos):F1} m" : ""));
                else Event($"XÁC {n} đã lún xuống đất");
                lastSeen.Remove(gone);
            }
            foreach (var gone in lastState.Keys.Where(k => k == null).ToList()) lastState.Remove(gone);
            foreach (var gone in feet.Keys.Where(k => k == null).ToList()) feet.Remove(gone);
        }

        /// <summary>
        /// Trượt chân. Với các bàn chân đang chạm đất (sát độ cao thấp nhất của chính nó): tốc độ lùi so với thân
        /// (animV = tốc độ "đi" của clip) và tốc độ dọc hướng đi trong thế giới (slide: + chân trượt tới trước = thân nhanh hơn
        /// clip, − = chậm hơn; khớp thì ≈ 0). planted = số chân chạm đất (0: pha bay khi phi nước đại → bỏ qua frame đó).
        /// </summary>
        (float slide, float animV, int planted) FootSlide(AnimalAI a)
        {
            // Đo trong toạ độ "Model" (con của gốc, đã bỏ nghiêng theo dốc) — giống cách Setup Animals đo clip tại chỗ:
            // chạm đất = độ cao trong clip sát mức thấp nhất của chính chân đó, không phụ thuộc mặt đất gồ ghề.
            var model = a.model != null ? a.model : a.transform;
            if (!feet.TryGetValue(a, out var f))
            {
                var smr = a.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr == null) return (0f, 0f, 0);
                var leaves = model.GetComponentsInChildren<Transform>()
                    .Where(t => t.childCount == 0 && t != smr.transform && t.GetComponent<Renderer>() == null).ToArray();
                float minY = leaves.Min(t => model.InverseTransformPoint(t.position).y);
                var low = leaves.Where(t => model.InverseTransformPoint(t.position).y < minY + 0.3f).ToArray();
                f = new Feet
                {
                    bones = low, minH = low.Select(_ => float.MaxValue).ToArray(), last = low.Select(b => b.position).ToArray(),
                    lastLocal = low.Select(b => model.InverseTransformPoint(b.position)).ToArray(),
                };
                feet[a] = f;
                return (0f, 0f, 0);
            }
            float slide = 0f, anim = 0f, dt = 1f / fps, s = a.Scale;
            int n = 0;
            for (int i = 0; i < f.bones.Length; i++)
            {
                var b = f.bones[i];
                if (b == null) continue;
                var p = b.position;
                var local = model.InverseTransformPoint(p);   // đơn vị model (chưa nhân scale)
                f.minH[i] = Mathf.Min(f.minH[i], local.y);
                if (local.y < f.minH[i] + 0.035f && f.lastLocal[i].y < f.minH[i] + 0.035f)
                {
                    n++;
                    slide += Vector3.Dot(p - f.last[i], a.transform.forward) / dt;
                    anim += -(local.z - f.lastLocal[i].z) * s / dt;
                }
                f.last[i] = p;
                f.lastLocal[i] = local;
            }
            return n > 0 ? (slide / n, anim / n, n) : (0f, 0f, 0);
        }

        void Log(string action)
        {
            var inv = CultureInfo.InvariantCulture;
            Vector3 P(HumanBodyBones b) => anim.GetBoneTransform(b).position;
            csv.Append(frame).Append(',').Append((frame / (float)fps).ToString("F4", inv)).Append(',').Append(action);
            foreach (var v in new[] { P(HumanBodyBones.LeftHand), P(HumanBodyBones.RightHand), P(HumanBodyBones.Chest),
                                      P(HumanBodyBones.Head), aim.ShotOrigin })
                csv.Append(',').Append(v.x.ToString("F5", inv)).Append(',').Append(v.y.ToString("F5", inv))
                   .Append(',').Append(v.z.ToString("F5", inv));
            csv.Append(',').Append(aim.AimErrorDeg.ToString("F3", inv))
               .Append(',').Append(shooter.Yaw.ToString("F2", inv)).Append(',').Append(shooter.Pitch.ToString("F2", inv))
               .Append(',').Append(shooter.Kills).Append(',').Append(cameras[0].fieldOfView.ToString("F1", inv));
            foreach (var v in new[] { P(HumanBodyBones.LeftFoot), P(HumanBodyBones.RightFoot) })   // bàn chân phải đứng yên
                csv.Append(',').Append(v.x.ToString("F5", inv)).Append(',').Append(v.y.ToString("F5", inv))
                   .Append(',').Append(v.z.ToString("F5", inv));
            csv.Append(',').Append(shooter.AimBlend.ToString("F3", inv));   // 1 = vũ khí chĩa đúng tâm (hết lệch lúc chưa ngắm)
            csv.Append(',').Append(shooter.IsAiming ? 1 : 0).Append(',').Append(shooter.InAimView ? 1 : 0);   // giữ ngón / ống ngắm mở
            csv.Append(',').Append(shooter.RecoilOffset.y.ToString("F3", inv));   // camera ngửa do giật (độ), hồi về 0
            csv.Append(',').Append(Time.timeScale.ToString("F3", inv)).Append(',').Append(shooter.KillCamActive ? 1 : 0)
               .Append(',').Append(shooter.AmmoLeft);
            csv.Append('\n');
        }
    }
}

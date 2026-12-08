using System;
using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>Một màn chơi: mục tiêu, số đạn, loài thú, luật phụ (thú non, bẫy, trùm).</summary>
    [Serializable]
    public class LevelDef
    {
        public string title;
        [Tooltip("Số thú phải hạ (màn có trùm: tính cả Hổ Chúa).")]
        public int killGoal = 5;
        [Tooltip("Tổng số đạn / tên của màn (cả băng đầu). Hết mà chưa đủ thú = thua. 0 = không giới hạn.")]
        public int ammo = 10;
        [Tooltip("Tỉ lệ xuất hiện từng loài (theo tên prefab).")]
        public float deer = 1f, horse = 0.6f, tiger = 0.3f;
        [Tooltip("Số thú non (cần bảo vệ) tối đa cùng lúc trên bãi.")]
        public int babies;
        [Tooltip("Số bẫy khúc gỗ treo dùng trong màn (scene có sẵn, thừa thì ẩn).")]
        public int traps;
        [Tooltip("Hạ đủ chừng này con thì Hổ Chúa xuất hiện (−1 = không có trùm).")]
        public int bossAfter = -1;
        [Tooltip("Lợn lòi (săn thú non — thú non bị giết là thua) tối đa cùng lúc.")]
        public int boars;
        [Tooltip("Gấu (săn thú thường — con gấu giết không tính cho người chơi; hạ gấu thì tính) tối đa cùng lúc.")]
        public int bears;
        [Tooltip("Thú săn mồi đầu tiên ra sau chừng này giây.")]
        public float predatorDelay = 8f;
        [Tooltip("Chỉ có thú non + thú săn mồi (không thả thú thường): mục tiêu = hạ killGoal con thú săn mồi (con sau ra ngay khi con trước chết).")]
        public bool predatorsOnly;
        [Tooltip("Dòng gợi ý trên thẻ nhiệm vụ đầu ván.")]
        public string rule;
        [Tooltip("Khoảng cách xuất hiện ưu tiên (m): vật che trong khoảng này được chọn nhiều hơn hẳn. far ≤ 0 = mặc định của bãi.")]
        public float near = 30f, far = 115f;
        [Tooltip("Tỉ lệ thú (đến sau) đi ra từ bìa rừng (xa, ~100 m+) thay vì núp sau cụm giữa bãi. < 0 = mặc định của bãi.")]
        public float edgeChance = -1f;
        [Tooltip("Bố cục giữa bãi (đếm từ 0). −1 = theo số màn.")]
        public int layout = -1;
        [Tooltip("Màn hướng dẫn: hiện tay chỉ VUỐT / GIỮ / THẢ cho phát bắn đầu.")]
        public bool tutorial;
        [Tooltip("Thú thường trên bãi: ít hơn minAlive thì thả ngay (đầu ván cũng thả chừng này con, đứng sẵn trong tầm nhìn); tối đa maxAlive.")]
        public int minAlive = 3, maxAlive = 4;
        [Tooltip("Hệ số tốc độ chạy trốn (tính bằng HuntLevels.FleeSpeedFor: 0.4 ở màn 1 → 1 ở màn 10).")]
        public float fleeSpeed = 1f;
        [Tooltip("Thú không tự rời bãi (vẫn chạy trốn khi bị bắn) — màn 1–5 (HuntLevels.StayFor).")]
        public bool stay;

        public bool HasBoss => bossAfter >= 0;

        public float Weight(string species) => species switch
        {
            "Deer" => deer,
            "Horse" => horse,
            "Tiger" => tiger,
            "Boar" => 0f,   // thú săn mồi: AnimalSpawner thả riêng theo boars / bears
            "Bear" => 0f,
            _ => 1f,
        };
    }

    /// <summary>
    /// Danh sách màn. Màn hiện tại lưu trong PlayerPrefs (qua màn → +1); kiểm tra tự động: <c>-bhLevel N</c> (đếm từ 1),
    /// quay bằng HuntRecorder mà không chỉ định thì là màn 1. Hết bảng: lặp lại 3 màn cuối, mỗi vòng thêm 1 con (đạn tính lại).
    /// </summary>
    public static class HuntLevels
    {
        const string Key = "bh_level";

        /// <summary>
        /// 10 màn, độ khó tăng rất nhẹ: thú ra xa dần (near / far — màn 1–2 sát bệ ~14–31 m, rồi tăng đều mỗi màn +5 / +10 m tới
        /// 55–110 m ở màn 10; thú xuất hiện VÀ đi lại trong khoảng này), số thú cần hạ tăng dần, rồi mới tới Hổ Chúa, lợn lòi, gấu.
        /// edgeChance (thú đi ra từ bìa rừng ~65–105 m rồi đi dần vào) cũng tăng đều 0 → 0.6.
        /// Số đạn KHÔNG ghi tay mà tính bằng <see cref="AmmoFor"/>: 5 × số thú ở màn 1, giảm đều còn 3 × ở màn 10; Hổ Chúa máu
        /// gấp 3 thú thường → tính 3 phần đạn, lợn lòi 1 phần, gấu (máu gấp đôi) 2 phần.
        /// </summary>
        public static readonly LevelDef[] All = Auto(new[]
        {
            // 1 — hướng dẫn: thú gần, ít con, không hổ
            new LevelDef { title = "First Hunt", killGoal = 3, deer = 1f, horse = 0.5f, tiger = 0f, near = 14f, far = 28f, edgeChance = 0f,
                           tutorial = true, rule = "Hold to aim, let go to shoot" },
            new LevelDef { title = "Meadow", killGoal = 3, deer = 1f, horse = 0.6f, tiger = 0f, near = 15f, far = 31f, edgeChance = 0.05f,
                           rule = "Shoot the head for a quick kill" },
            new LevelDef { title = "Far Field", killGoal = 4, deer = 1f, horse = 0.6f, tiger = 0.15f, near = 20f, far = 41f, edgeChance = 0.12f,
                           rule = "Tigers need 3 hits" },
            new LevelDef { title = "Babies", killGoal = 4, deer = 1f, horse = 0.5f, tiger = 0.2f, babies = 1, near = 25f, far = 51f,
                           edgeChance = 0.2f, rule = "Don't shoot the baby deer" },
            new LevelDef { title = "Forest", killGoal = 5, deer = 1f, horse = 0.6f, tiger = 0.3f, near = 30f, far = 61f, edgeChance = 0.27f,
                           rule = "Hurt animals run away. Be quick!" },
            // 6 — trùm đầu tiên (bẫy khúc gỗ chỉ có ở màn trùm)
            new LevelDef { title = "Boss Tiger", killGoal = 3, deer = 1f, horse = 0.5f, tiger = 0.3f, babies = 1, traps = 1, bossAfter = 2,
                           near = 35f, far = 70f, edgeChance = 0.35f, rule = "Shoot the rope to drop the log" },
            // 7 — lợn lòi săn thú non: bắn lợn lòi trước khi nó húc chết thú non (hạ lợn lòi được tính)
            new LevelDef { title = "Boar Attack", killGoal = 3, deer = 0f, horse = 0f, tiger = 0f, babies = 2, boars = 1, predatorDelay = 4f,
                           predatorsOnly = true,
                           near = 40f, far = 80f, edgeChance = 0.42f, rule = "Shoot the boar to save the babies" },
            new LevelDef { title = "Tigers", killGoal = 5, deer = 0.6f, horse = 0.4f, tiger = 1f, babies = 1, near = 45f, far = 90f,
                           edgeChance = 0.5f, rule = "Lots of tigers: aim for the head" },
            // 9 — gấu cướp mồi: con gấu giết không tính — hạ con mồi trước gấu, hoặc hạ luôn gấu (tính 1 con)
            new LevelDef { title = "Bear Thief", killGoal = 5, deer = 1f, horse = 0.7f, tiger = 0.2f, bears = 1, predatorDelay = 2.5f,
                           near = 50f, far = 100f, edgeChance = 0.55f, rule = "Don't let the bear steal your prey" },
            // 10 — trùm cuối: Hổ Chúa + lợn lòi + thú non
            new LevelDef { title = "Tiger King", killGoal = 5, deer = 1f, horse = 0.6f, tiger = 0.4f, babies = 1, boars = 1, predatorDelay = 10f,
                           traps = 1, bossAfter = 4, near = 55f, far = 110f, edgeChance = 0.6f, rule = "Save the baby from the boar" },
        });

        /// <summary>
        /// Nhiệm vụ chính trên thẻ sảnh (tiếng Anh đơn giản, IN HOA): "HUNT 3 ANIMALS"; màn có trùm: "HUNT 2 ANIMALS" +
        /// dòng 2 "THEN THE BOSS TIGER". Tính từ số liệu của màn nên màn lặp (thêm thú) tự đúng.
        /// </summary>
        public static string Mission(LevelDef d)
        {
            int n = d.HasBoss ? d.bossAfter : d.killGoal;
            if (d.predatorsOnly) return $"STOP {n} {(d.bears > 0 ? (n == 1 ? "BEAR" : "BEARS") : (n == 1 ? "BOAR" : "BOARS"))}";
            string hunt = $"HUNT {n} {(n == 1 ? "ANIMAL" : "ANIMALS")}";
            return d.HasBoss ? (n > 0 ? hunt + "\nTHEN THE BOSS TIGER" : "HUNT THE BOSS TIGER") : hunt;
        }

        /// <summary>Đạn / số thú: 5 ở màn 1 → 3 ở màn 10 (tuyến tính), sau đó giữ 3.</summary>
        public static float AmmoRatio(int index) => Mathf.Lerp(5f, 3f, Mathf.Clamp01(index / 9f));

        /// <summary>Phần đạn của Hổ Chúa so với 1 thú thường (máu gấp 3).</summary>
        public const float BossAmmoUnits = 3f;

        /// <summary>
        /// Số đạn của màn: tỉ lệ × (thú thường cần hạ + 3 × Hổ Chúa + 1 × lợn lòi + 2 × gấu), làm tròn lên.
        /// </summary>
        public static int AmmoFor(LevelDef d, float ratio)
        {
            if (d.predatorsOnly) return Mathf.CeilToInt(d.killGoal * 1.5f * ratio - 0.01f);   // mỗi con săn mồi 1.5 phần (lợn lòi 2 máu)
            int normal = d.killGoal - (d.HasBoss ? 1 : 0);
            float units = normal + (d.HasBoss ? BossAmmoUnits : 0f) + d.boars * 1f + d.bears * 2f;
            return Mathf.CeilToInt(units * ratio - 0.01f);
        }

        /// <summary>Tốc độ chạy trốn của thú: 40% ở màn 1 (dễ bắn tiếp con bị thương) → 100% ở màn 10, tuyến tính.</summary>
        public static float FleeSpeedFor(int index) => Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(index / 9f));

        /// <summary>Màn 1–5: thú không tự rời bãi (chỉ chạy trốn khi bị bắn / giật mình).</summary>
        public static bool StayFor(int index) => index < 5;

        static void Ease(LevelDef d, int index)
        {
            d.fleeSpeed = FleeSpeedFor(index);
            d.stay = StayFor(index);
        }

        static LevelDef[] Auto(LevelDef[] list)
        {
            for (int i = 0; i < list.Length; i++)
            {
                list[i].ammo = AmmoFor(list[i], AmmoRatio(i));
                Ease(list[i], i);
            }
            return list;
        }

        static int? cliOverride;
        static bool cliRead;

        /// <summary>Màn hiện tại, đếm từ 0 (không giới hạn — quá bảng thì lặp lại 3 màn cuối).</summary>
        public static int Index
        {
            get
            {
                if (!cliRead)
                {
                    cliRead = true;
                    var args = Environment.GetCommandLineArgs();
                    int i = Array.IndexOf(args, "-bhLevel");
                    if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int n)) cliOverride = Mathf.Max(1, n) - 1;
                    else if (Array.IndexOf(args, "-bhHunt") >= 0) cliOverride = 0;   // quay kiểm tra: màn 1 nếu không chỉ định
                }
                return cliOverride ?? Mathf.Max(0, PlayerPrefs.GetInt(Key, 0));
            }
        }

        public static LevelDef Current => Get(Index);

        /// <summary>Chạy kiểm tra tự động (-bhLevel / -bhHunt): không ghi tiến độ (sao, màn đã mở) của người chơi.</summary>
        public static bool IsTestRun
        {
            get
            {
                var args = Environment.GetCommandLineArgs();
                return Array.IndexOf(args, "-bhLevel") >= 0 || Array.IndexOf(args, "-bhHunt") >= 0;
            }
        }

        /// <summary>Tên màn (cả màn lặp sau bảng).</summary>
        public static string Title(int index) => Get(index).title;

        public static LevelDef Get(int index)
        {
            if (index < All.Length) return All[index];
            int loop = All.Length - 3;
            int over = index - All.Length;
            int cycle = over / 3 + 1;
            var src = All[loop + over % 3];
            var d = new LevelDef
            {
                title = src.title, killGoal = src.killGoal + cycle,
                deer = src.deer, horse = src.horse, tiger = src.tiger, babies = src.babies, traps = src.traps,
                bossAfter = src.bossAfter >= 0 ? src.bossAfter + cycle : -1, rule = src.rule,
                boars = src.boars, bears = src.bears, predatorDelay = src.predatorDelay, predatorsOnly = src.predatorsOnly,
                near = src.near, far = src.far, edgeChance = src.edgeChance,
                minAlive = src.minAlive, maxAlive = src.maxAlive,
            };
            d.ammo = AmmoFor(d, AmmoRatio(index));
            Ease(d, index);
            return d;
        }

        /// <summary>Chọn màn (đếm từ 0) cho lần chơi sau — menu Beast Hunter ▸ Levels trong Editor.</summary>
        public static void Set(int index)
        {
            PlayerPrefs.SetInt(Key, Mathf.Max(0, index));
            PlayerPrefs.Save();
            if (!cliOverride.HasValue) cliRead = false;
        }

        /// <summary>Màn đã lưu trong PlayerPrefs (không tính tham số dòng lệnh).</summary>
        public static int Saved => Mathf.Max(0, PlayerPrefs.GetInt(Key, 0));

        /// <summary>
        /// Lần vào scene sau chơi màn <paramref name="index"/> (thắng → màn kế tiếp). Chạy kiểm tra (-bhLevel / -bhHunt) thì chỉ
        /// đổi màn trong phiên, không ghi PlayerPrefs của người chơi.
        /// </summary>
        public static void GoTo(int index)
        {
            index = Mathf.Max(0, index);
            if (cliOverride.HasValue) { cliOverride = index; return; }
            Set(index);
        }
    }
}

namespace BeastHunter.Game
{
    /// <summary>
    /// Tiến độ người chơi: số màn đã mở (thắng màn N → mở màn N+1) và số sao tốt nhất mỗi màn (0–3). Lưu PlayerPrefs:
    /// bh_unlocked, bh_stars_&lt;index&gt;. ShooterController.Win ghi lại; mở khoá vũ khí (WeaponDef.unlockLevel) đọc ở đây.
    /// </summary>
    public static class LevelProgress
    {
        const string UnlockKey = "bh_unlocked", StarsKey = "bh_stars_";

        /// <summary>Số màn đã mở (≥ 1). Bản cũ chưa có khoá: coi như đã mở tới màn đang lưu.</summary>
        public static int Unlocked => Mathf.Max(1, Mathf.Max(PlayerPrefs.GetInt(UnlockKey, 1), HuntLevels.Saved + 1));

        public static bool IsUnlocked(int index) => index < Unlocked;

        public static int Stars(int index) => Mathf.Clamp(PlayerPrefs.GetInt(StarsKey + index, 0), 0, 3);

        /// <summary>Thắng màn index với số sao: giữ sao tốt nhất, mở màn kế tiếp.</summary>
        public static void RecordWin(int index, int stars)
        {
            if (stars > Stars(index)) PlayerPrefs.SetInt(StarsKey + index, Mathf.Clamp(stars, 0, 3));
            if (index + 2 > PlayerPrefs.GetInt(UnlockKey, 1)) PlayerPrefs.SetInt(UnlockKey, index + 2);
            PlayerPrefs.Save();
        }

        /// <summary>Xoá tiến độ (menu Beast Hunter ▸ Levels ▸ Reset Progress).</summary>
        public static void Reset()
        {
            for (int i = 0; i < 200; i++) PlayerPrefs.DeleteKey(StarsKey + i);
            PlayerPrefs.SetInt(UnlockKey, 1);
            PlayerPrefs.SetInt("bh_level", 0);
            PlayerPrefs.Save();
        }
    }
}

using BeastHunter.Weapons;
using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Vũ khí người chơi chọn ở màn WEAPONS của sảnh (scene Hunt trước khi vào trận), lưu theo id của <see cref="WeaponDef"/>.
    /// ShooterController đọc <see cref="CurrentDef"/> lúc mở scene; đổi ở sảnh qua ShooterController.SetWeapon (vào trận rồi thì
    /// không đổi). Mỗi loại (súng / cung) nhớ vũ khí chọn gần nhất (<see cref="KindChoice"/>) — đổi tab là cầm vũ khí của loại đó.
    /// Batchmode kiểm tra: -bhWeapon &lt;id&gt; (Rifle | Bow | …).
    /// </summary>
    public static class Loadout
    {
        const string IdKey = "bh_weapon";
        const string LegacyKey = "BeastHunter.Weapon";   // bản cũ lưu số WeaponType

        /// <summary>Id vũ khí đã chọn ở menu (lưu PlayerPrefs).</summary>
        public static string SelectedId
        {
            get
            {
                string id = PlayerPrefs.GetString(IdKey, "");
                if (!string.IsNullOrEmpty(id)) return id;
                if (PlayerPrefs.HasKey(LegacyKey)) return ((WeaponType)PlayerPrefs.GetInt(LegacyKey)).ToString();
                var def = WeaponCatalog.Instance != null ? WeaponCatalog.Instance.Default : null;
                return def != null ? def.id : WeaponType.Rifle.ToString();
            }
            set { PlayerPrefs.SetString(IdKey, value); PlayerPrefs.Save(); }
        }

        /// <summary>Id ép từ dòng lệnh (không lưu PlayerPrefs). null = không ép.</summary>
        public static string OverrideId { get; private set; }

        public static string CurrentId => OverrideId ?? SelectedId;

        /// <summary>Vũ khí vào trận: theo id; id lạ (vũ khí đã bị xoá) thì vũ khí đầu danh sách.</summary>
        public static WeaponDef CurrentDef
        {
            get
            {
                var cat = WeaponCatalog.Instance;
                if (cat == null) return null;
                var d = cat.Find(CurrentId);
                if (d == null && System.Enum.TryParse(CurrentId, true, out WeaponType t)) d = cat.FindKind(t);
                return d != null ? d : cat.Default;
            }
        }

        /// <summary>Loại vũ khí (cơ chế bắn) đang dùng.</summary>
        public static WeaponType Current
        {
            get
            {
                var d = CurrentDef;
                if (d != null) return d.Kind;
                return System.Enum.TryParse(CurrentId, true, out WeaponType t) ? t : WeaponType.Rifle;
            }
        }

        public static bool HasOverride => OverrideId != null;

        /// <summary>Vũ khí chọn gần nhất của một loại (tab RIFLES / BOWS ở màn WEAPONS), "" = chưa chọn.</summary>
        public static string KindChoice(WeaponType kind) => PlayerPrefs.GetString(IdKey + "_" + kind, "");

        public static void SetKindChoice(WeaponType kind, string id)
        {
            PlayerPrefs.SetString(IdKey + "_" + kind, id);
            PlayerPrefs.Save();
        }

        /// <summary>Vũ khí đã mở chưa (theo level đã mở; giá để dành cho shop).</summary>
        public static bool IsUnlocked(WeaponDef d) => d != null && d.unlockLevel <= LevelProgress.Unlocked && d.price <= 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ReadCommandLine()
        {
            OverrideId = null;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-bhWeapon");
            if (i >= 0 && i + 1 < args.Length) OverrideId = args[i + 1];
        }
    }
}

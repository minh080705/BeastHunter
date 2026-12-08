using System;
using UnityEngine;

namespace BeastHunter.Weapons
{
    /// <summary>
    /// Danh sách vũ khí theo thứ tự hiện trên menu. Asset duy nhất ở Assets/Resources/WeaponCatalog.asset (menu Setup Menu Scene
    /// tạo / cập nhật Rifle, Bow; vũ khí thêm tay vẫn giữ). Scene Menu và Hunt đều đọc qua <see cref="Instance"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Beast Hunter/Weapon Catalog", fileName = "WeaponCatalog")]
    public class WeaponCatalog : ScriptableObject
    {
        public const string ResourceName = "WeaponCatalog";

        public WeaponDef[] weapons = Array.Empty<WeaponDef>();

        static WeaponCatalog instance;
        public static WeaponCatalog Instance => instance != null ? instance : instance = Resources.Load<WeaponCatalog>(ResourceName);

        public WeaponDef Default => weapons != null && weapons.Length > 0 ? weapons[0] : null;

        /// <summary>Theo id (không phân biệt hoa thường); không có thì null.</summary>
        public WeaponDef Find(string id)
        {
            if (string.IsNullOrEmpty(id) || weapons == null) return null;
            foreach (var w in weapons)
                if (w != null && string.Equals(w.id, id, StringComparison.OrdinalIgnoreCase)) return w;
            return null;
        }

        /// <summary>Vũ khí đầu tiên thuộc loại này (Rifle / Bow).</summary>
        public WeaponDef FindKind(WeaponType kind)
        {
            if (weapons == null) return null;
            foreach (var w in weapons)
                if (w != null && w.Kind == kind) return w;
            return null;
        }

        public int IndexOf(WeaponDef d) => weapons == null ? -1 : Array.IndexOf(weapons, d);
    }
}

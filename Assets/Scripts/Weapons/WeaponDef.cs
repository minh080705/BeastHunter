using UnityEngine;

namespace BeastHunter.Weapons
{
    /// <summary>
    /// Một vũ khí người chơi chọn được ở màn WEAPONS của sảnh: prefab (cơ chế bắn + tư thế cầm theo <see cref="Weapon.type"/>), chỉ số, ảnh,
    /// điều kiện mở khoá. Thêm vũ khí mới = tạo asset WeaponDef (menu Create ▸ Beast Hunter ▸ Weapon) + kéo vào
    /// <see cref="WeaponCatalog"/> (Assets/Resources/WeaponCatalog.asset). Vũ khí cùng loại (vd. nhiều súng trường) dùng chung
    /// tư thế / Animator layer của loại đó, chỉ khác prefab và chỉ số.
    /// Loại mới hoàn toàn (vd. nỏ, súng săn) cần thêm giá trị <see cref="WeaponType"/> + layer Animator cùng tên
    /// (BeastHunterPoseSetup) + nhánh bắn trong ShooterController.
    /// </summary>
    [CreateAssetMenu(menuName = "Beast Hunter/Weapon", fileName = "Weapon")]
    public class WeaponDef : ScriptableObject
    {
        [Tooltip("Mã duy nhất: lưu trong PlayerPrefs, tham số dòng lệnh -bhWeapon <id>.")]
        public string id = "Rifle";
        [Tooltip("Tên hiện trên thẻ (tiếng Anh, IN HOA).")]
        public string displayName = "RIFLE";
        public Weapon prefab;
        [Tooltip("Ảnh ô vũ khí / nút WEAPONS ở sảnh (Setup Hunt Scene tự chụp từ prefab nếu để trống).")]
        public Sprite icon;
        [Tooltip("Ảnh to nằm ngang ở đầu màn WEAPONS (Setup Hunt Scene tự chụp nếu để trống; trống thì dùng icon).")]
        public Sprite showcase;

        [Header("Chỉ số (ShooterController đọc lúc vào trận)")]
        [Tooltip("Sát thương mỗi phát trúng thân (thú hươu / ngựa 2 máu, hổ 3, gấu 4). Trúng đầu: chết ngay (trùm: theo vitalDamage).")]
        [Min(1)] public int power = 1;
        [Tooltip("Số viên mỗi băng (súng) / số tên lấy sẵn (cung).")]
        [Min(1)] public int magazine = 5;
        [Tooltip("Chờ giữa 2 phát (s): lên đạn / lắp tên.")]
        public float cooldown = 0.8f;
        [Tooltip("Nạp băng mới khi bắn hết (s).")]
        public float reloadTime = 1.6f;
        [Tooltip("FOV khi ngắm (độ): súng = ống ngắm, cung = lúc kéo dây. Nhỏ hơn = phóng to hơn (FOV thường 55).")]
        public float zoomFov = 12f;
        [Tooltip("Tốc độ đạn (súng) / tốc độ tên khi kéo đủ (cung), m/s.")]
        public float projectileSpeed = 360f;
        [Tooltip("Độ giật camera trong ống ngắm (độ) — súng.")]
        public float recoil = 1.2f;

        [Header("Mở khoá (chưa có shop: để level 1, giá 0 = có sẵn)")]
        [Tooltip("Mở khi đã mở tới level này (đếm từ 1).")]
        [Min(1)] public int unlockLevel = 1;
        [Tooltip("Giá (để dành cho shop sau này; 0 = miễn phí).")]
        [Min(0)] public int price;

        public WeaponType Kind => prefab != null ? prefab.type : WeaponType.None;

        // ---- Thanh chỉ số trên thẻ (0 → 1)
        public float PowerBar => Mathf.Clamp01(power / 3f);
        public float ZoomBar => Mathf.Clamp01((55f / Mathf.Max(1f, zoomFov) - 1f) / 4f);   // FOV 12 ≈ 4.6× → đầy
        public float SpeedBar => Mathf.Clamp01(0.35f / Mathf.Max(0.05f, cooldown));          // chờ ngắn = bắn nhanh
        public float AmmoBar => Mathf.Clamp01(magazine / 6f);
    }
}

using System.Collections.Generic;
using System.Linq;
using BeastHunter.Weapons;
using UnityEngine;
using UnityEngine.UI;

namespace BeastHunter.Game
{
    /// <summary>
    /// Màn WEAPONS của sảnh (bố cục theo màn GUNS của Johnny Trigger, hình vẽ riêng kiểu Sticker): ảnh vũ khí to ở trên, tên
    /// căn trái + 4 thanh chỉ số chia 2 cột; nửa dưới nền xanh: hàng tab loại vũ khí (RIFLES / BOWS — tab đang mở là loại mang
    /// vào trận), tên loại, lưới 3 × 2 ô (đang cầm = xanh lá + dấu ✓, chưa mở = tối + ổ khoá + LEVEL N, ô trống = viền mờ).
    /// Chạm tab / ô = cầm luôn (ShooterController.SetWeapon — hai tay thợ săn trượt sang vũ khí mới phía sau màn này); mỗi loại
    /// nhớ vũ khí chọn gần nhất. Không có nút PLAY: ← (hoặc Back của Android) về sảnh, giữ nút bắn để vào trận.
    /// Dữ liệu: WeaponCatalog — thêm vũ khí = thêm WeaponDef, không sửa code (mỗi loại tối đa <see cref="slots"/>.Length ô).
    /// </summary>
    public class WeaponsScreen : MonoBehaviour
    {
        public ShooterController shooter;
        public CanvasGroup group;

        [Header("Vũ khí đang xem")]
        public Image showcase;
        public Text weaponName;
        [Tooltip("Thanh chỉ số POWER, ZOOM, SPEED, AMMO (fill = anchorMax.x).")]
        public RectTransform[] statFills;

        [Header("Tab loại vũ khí")]
        public Button[] tabs;
        public Image[] tabFaces, tabIcons;
        [Tooltip("Mũi nhọn dưới tab đang mở (tuỳ chọn).")]
        public Image[] tabNotches;
        public Sprite tabOn, tabOff;
        public Text categoryTitle;

        [Header("Lưới ô vũ khí")]
        public Button[] slots;
        public Image[] slotFaces, slotIcons, slotChecks, slotLocks;
        public Text[] slotLabels;
        public Sprite slotOn, slotOff, slotLocked, slotEmpty;

        public float fadeTime = 0.15f;

        /// <summary>Đóng màn (về sảnh) — HUD cập nhật ảnh vũ khí trên nút WEAPONS.</summary>
        public event System.Action Closed;
        public bool IsOpen => open;

        static readonly Color IconInk = new Color(0.23f, 0.14f, 0.08f);
        static readonly Color IconInkDim = new Color(0.23f, 0.14f, 0.08f, 0.45f);
        static readonly Color Silhouette = new Color(0.1f, 0.07f, 0.05f, 0.85f);

        readonly List<WeaponType> kinds = new List<WeaponType>();
        List<WeaponDef> page = new List<WeaponDef>();
        WeaponType kind;
        WeaponDef shown;
        bool open;
        float t;
        readonly float[] statShown = new float[4];

        void Awake()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                int k = i;
                tabs[i].onClick.AddListener(() => OnTab(k));
            }
            for (int i = 0; i < slots.Length; i++)
            {
                int k = i;
                slots[i].onClick.AddListener(() => OnSlot(k));
            }
            Apply();
        }

        public void Open()
        {
            if (shooter == null || shooter.Started) return;
            var cat = WeaponCatalog.Instance;
            kinds.Clear();
            if (cat != null)
                foreach (var d in cat.weapons)
                    if (d != null && d.prefab != null && !kinds.Contains(d.Kind)) kinds.Add(d.Kind);
            var cur = shooter.WeaponDef != null ? shooter.WeaponDef : Loadout.CurrentDef;
            kind = cur != null ? cur.Kind : kinds.FirstOrDefault();
            shown = cur;
            open = true;
            Refresh(true);
        }

        public void Close()
        {
            if (!open) return;
            open = false;
            Closed?.Invoke();
        }

        static IEnumerable<WeaponDef> OfKind(WeaponType k)
        {
            var cat = WeaponCatalog.Instance;
            return cat == null ? Enumerable.Empty<WeaponDef>() : cat.weapons.Where(d => d != null && d.prefab != null && d.Kind == k);
        }

        /// <summary>Vũ khí sẽ cầm khi mở tab loại <paramref name="k"/>: lần chọn gần nhất của loại đó, không có thì cái đầu đã mở.</summary>
        static WeaponDef Choice(WeaponType k)
        {
            var list = OfKind(k).ToList();
            string id = Loadout.KindChoice(k);
            return list.FirstOrDefault(d => d.id == id && Loadout.IsUnlocked(d)) ?? list.FirstOrDefault(Loadout.IsUnlocked);
        }

        void OnTab(int i)
        {
            if (i >= kinds.Count) return;
            kind = kinds[i];
            var d = Choice(kind);
            if (d != null) Equip(d);
            else shown = OfKind(kind).FirstOrDefault();   // cả loại chưa mở: chỉ xem
            Refresh(false);
        }

        void OnSlot(int i)
        {
            if (i >= page.Count) return;
            var d = page[i];
            if (Loadout.IsUnlocked(d)) Equip(d);
            else shown = d;
            Refresh(false);
        }

        void Equip(WeaponDef d)
        {
            if (shooter.SetWeapon(d)) Loadout.SetKindChoice(d.Kind, d.id);
            shown = d;
        }

        static string KindName(WeaponType k) => k switch
        {
            WeaponType.Rifle => "RIFLES",
            WeaponType.Bow => "BOWS",
            _ => k.ToString().ToUpperInvariant() + "S",
        };

        void Refresh(bool instant)
        {
            var equipped = shooter.WeaponDef;
            for (int i = 0; i < tabs.Length; i++)
            {
                bool on = i < kinds.Count;
                if (tabs[i].gameObject.activeSelf != on) tabs[i].gameObject.SetActive(on);
                if (!on) continue;
                bool sel = kinds[i] == kind;
                tabFaces[i].sprite = sel ? tabOn : tabOff;
                if (tabNotches != null && i < tabNotches.Length && tabNotches[i] != null) tabNotches[i].enabled = sel;
                var first = OfKind(kinds[i]).FirstOrDefault(d => d.icon != null);
                tabIcons[i].sprite = first != null ? first.icon : null;
                tabIcons[i].enabled = first != null;
                tabIcons[i].color = sel ? IconInk : IconInkDim;
            }
            if (categoryTitle != null) categoryTitle.text = KindName(kind);

            page = OfKind(kind).Take(slots.Length).ToList();
            for (int i = 0; i < slots.Length; i++)
            {
                var d = i < page.Count ? page[i] : null;
                bool unlocked = d != null && Loadout.IsUnlocked(d);
                slotFaces[i].sprite = d == null ? slotEmpty : !unlocked ? slotLocked : d == equipped ? slotOn : slotOff;
                slotIcons[i].enabled = d != null && d.icon != null;
                if (d != null) slotIcons[i].sprite = d.icon;
                slotIcons[i].color = unlocked ? Color.white : Silhouette;
                slotChecks[i].enabled = d != null && d == equipped;
                slotLocks[i].enabled = d != null && !unlocked;
                slotLabels[i].text = d != null && !unlocked ? $"LEVEL {d.unlockLevel}" : "";
                slots[i].interactable = d != null;
            }

            if (shown == null) shown = equipped;
            if (shown != null)
            {
                showcase.sprite = shown.showcase != null ? shown.showcase : shown.icon;
                showcase.enabled = showcase.sprite != null;
                showcase.color = Loadout.IsUnlocked(shown) ? Color.white : Silhouette;
                weaponName.text = string.IsNullOrEmpty(shown.displayName) ? shown.id.ToUpperInvariant() : shown.displayName;
                if (instant)
                {
                    var want = Bars(shown);
                    for (int i = 0; i < statShown.Length; i++) statShown[i] = want[i];
                }
            }
        }

        static float[] Bars(WeaponDef d) => new[] { d.PowerBar, d.ZoomBar, d.SpeedBar, d.AmmoBar };

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            t = Mathf.MoveTowards(t, open ? 1f : 0f, dt / Mathf.Max(0.01f, fadeTime));
            Apply();
            if (!open) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }   // nút Back của Android
            if (shown == null || statFills == null) return;
            var want = Bars(shown);
            for (int i = 0; i < statFills.Length && i < want.Length; i++)
            {
                if (statFills[i] == null) continue;
                statShown[i] = Mathf.MoveTowards(statShown[i], want[i], dt * 2.5f);   // thanh chạy tới giá trị mới
                var max = statFills[i].anchorMax;
                max.x = Mathf.Max(0.06f, statShown[i]);
                statFills[i].anchorMax = max;
            }
        }

        void Apply()
        {
            if (group == null) return;
            group.alpha = t;
            group.blocksRaycasts = group.interactable = open;
        }
    }
}

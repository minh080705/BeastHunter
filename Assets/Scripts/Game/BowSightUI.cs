using UnityEngine;
using UnityEngine.UI;

namespace BeastHunter.Game
{
    /// <summary>
    /// Khung ngắm cung (hiện theo mức zoom cung — <see cref="ShooterController.ZoomAmount"/>, tâm ngắm thường mờ đi):
    /// viền tối ấm quanh màn hình (vignette) dồn mắt vào giữa; vòng lực kéo (rãnh mờ + cung sáng đầy dần theo mức kéo dây);
    /// 4 mũi tên đá chụm dần vào tâm khi kéo (kéo đủ: chuyển vàng + nảy nhẹ; thả dây: bật ra); chấm giữa; khoảng cách tới
    /// điểm ngắm. Tâm nằm trên thú → đỏ cam, trên thú non → xanh lá (đừng bắn).
    /// </summary>
    public class BowSightUI : MonoBehaviour
    {
        public ShooterController shooter;
        [Tooltip("Cả khung ngắm cung (vignette + tâm), alpha = mức zoom cung.")]
        public CanvasGroup group;
        [Tooltip("Tâm ngắm thường: mờ đi khi khung cung hiện.")]
        public CanvasGroup crosshair;
        public RectTransform reticle;
        public Image track, drawArc, dot;
        public RectTransform[] ticks;
        public Image[] tickImages;
        public Text distance;
        [Tooltip("Bán kính 4 mũi nhọn lúc chưa kéo / kéo đủ (đơn vị canvas 1080×1920) — kéo đủ thì mũi chạm ngoài vòng, trong vòng để trống thấy con mồi.")]
        public float tickFar = 170f, tickNear = 96f;
        [Tooltip("Thả dây: mũi nhọn bật ra thêm chừng này rồi về.")]
        public float releaseKick = 34f;
        public Color boneColor = new Color(0.98f, 0.94f, 0.85f);
        public Color fullColor = new Color(1f, 0.8f, 0.28f);
        public Color weakColor = new Color(1f, 0.6f, 0.4f);
        public Color animalColor = new Color(1f, 0.4f, 0.26f);
        public Color protectedColor = new Color(0.52f, 0.95f, 0.4f);

        Color tint;
        float pulse, kick, drawShown;
        bool wasFull, wasReleased;

        void Awake() => tint = boneColor;

        void LateUpdate()
        {
            if (shooter == null || group == null) return;
            float dt = KillCam.RealDelta;
            // kill cam kiểu Scope: khung ngắm vẫn hiện (mờ theo HUD); hết ván thì không hiện lại lúc thu zoom
            bool bow = shooter.IsBow && !shooter.KillCamCamera && (!shooter.GameOver || shooter.KillCamActive);
            float z = bow ? shooter.ZoomAmount : 0f;
            group.alpha = z;
            if (crosshair != null) crosshair.alpha = 1f - z;
            if (z <= 0.001f)
            {
                wasFull = false;
                wasReleased = shooter.StringReleased;
                pulse = kick = 0f;
                return;
            }

            bool released = shooter.StringReleased;
            float draw = released ? 0f : shooter.BowDraw;
            // kéo dây: mũi nhọn chụm theo mức kéo; thả: bật ra ngay rồi tản dần (không nhảy về 0 cùng dây)
            drawShown = released ? Mathf.MoveTowards(drawShown, 0f, dt * 2.2f) : draw;
            bool full = !released && draw >= 0.999f;
            if (full && !wasFull) pulse = 1f;
            if (released && !wasReleased) kick = 1f;
            wasFull = full;
            wasReleased = released;
            pulse = Mathf.MoveTowards(pulse, 0f, dt / 0.28f);
            kick = Mathf.MoveTowards(kick, 0f, dt / 0.35f);

            // màu theo thứ nằm dưới tâm
            var want = boneColor;
            var col = shooter.AimCollider;
            var beast = col != null ? col.GetComponentInParent<BeastTarget>() : null;
            if (beast != null && !beast.Dead) want = beast.isProtected ? protectedColor : animalColor;
            tint = Color.Lerp(tint, want, 1f - Mathf.Exp(-dt * 14f));

            float e = drawShown * drawShown * (3f - 2f * drawShown);
            float radius = Mathf.Lerp(tickFar, tickNear, e) + releaseKick * kick * kick;
            var tickColor = Color.Lerp(tint, fullColor, full && want == boneColor ? 1f : 0f);
            for (int i = 0; i < ticks.Length; i++)
            {
                if (ticks[i] == null) continue;
                float a = (90f - 90f * i) * Mathf.Deg2Rad;   // trên, phải, dưới, trái
                ticks[i].anchoredPosition = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                ticks[i].localRotation = Quaternion.Euler(0f, 0f, -90f * i);
                if (tickImages != null && i < tickImages.Length && tickImages[i] != null)
                    tickImages[i].color = new Color(tickColor.r, tickColor.g, tickColor.b, Mathf.Lerp(0.75f, 1f, e));
            }
            if (reticle != null)
            {
                float p = Mathf.Sin(pulse * Mathf.PI);   // nảy 0 → 1 → 0
                reticle.localScale = Vector3.one * (1f + 0.1f * p);
            }
            if (drawArc != null)
            {
                drawArc.fillAmount = draw;
                var c = full ? Color.Lerp(tint, fullColor, want == boneColor ? 1f : 0.35f)
                             : draw >= shooter.minDrawToShoot ? tint : weakColor;
                drawArc.color = new Color(c.r, c.g, c.b, 0.95f);
            }
            if (track != null) track.color = new Color(tint.r, tint.g, tint.b, 0.3f);
            if (dot != null) dot.color = new Color(tint.r, tint.g, tint.b, 0.95f);
            if (distance != null)
            {
                float d = shooter.AimDistance;
                distance.text = d > 0f ? $"{Mathf.RoundToInt(d)} m" : "";
                distance.color = new Color(tint.r, tint.g, tint.b, 0.9f);
            }
        }
    }
}

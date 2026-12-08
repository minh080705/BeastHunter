using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Ống ngắm: vòng kính tròn giữa màn hình (đường kính = diameter × cạnh ngắn), bên ngoài vẫn thấy cảnh, chỉ tối nhẹ
    /// (4 dải quanh ảnh vuông cùng màu với phần ngoài vòng trong texture). Mỗi lần bật: phóng từ to → vừa và hiện dần.
    /// Khi bắn (<see cref="punch"/> 0 → 1 → 0 do ShooterController đặt theo đường cong giật): vòng kính nảy lên + phình nhẹ
    /// cùng nhịp với cảnh, rồi về chỗ cũ.
    /// </summary>
    [ExecuteAlways]
    public class ScopeOverlayUI : MonoBehaviour
    {
        public RectTransform scope, top, bottom, left, right;
        public CanvasGroup group;
        [Range(0.5f, 1f)] public float diameter = 0.92f;
        public float openTime = 0.14f;
        public float openScale = 1.12f;
        [Tooltip("Lúc giật mạnh nhất: vòng kính nảy lên (tỉ lệ đường kính) và phình ra (tỉ lệ).")]
        public float punchRise = 0.025f, punchScale = 0.03f;
        [HideInInspector] public float punch;

        float age;

        void OnEnable() => age = 0f;

        void LateUpdate()
        {
            var r = ((RectTransform)transform).rect;
            age += Application.isPlaying ? Time.deltaTime : openTime;
            float t = Mathf.Clamp01(age / Mathf.Max(openTime, 1e-4f));
            t = t * t * (3f - 2f * t);
            if (group) group.alpha = t;
            float p = Application.isPlaying ? Mathf.Clamp01(punch) : 0f;
            float s = Mathf.Min(r.width, r.height) * diameter * Mathf.Lerp(openScale, 1f, t) * (1f + punchScale * p);
            float oy = s * punchRise * p;   // tâm vòng kính nảy lên
            if (scope) { scope.sizeDelta = new Vector2(s, s); scope.anchoredPosition = new Vector2(0f, oy); }
            // Dải khít mép ảnh, không chồng lên nhau (chồng 1 px là thành đường viền vuông tối hơn)
            float v = (r.height - s) * 0.5f, h = (r.width - s) * 0.5f;
            // trên / dưới: cả bề ngang; trái / phải: chỉ dải giữa (không chồng lên góc → không tối gấp đôi)
            Place(top, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, v - oy), 0f);
            Place(bottom, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, v + oy), 0f);
            Place(left, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(h, s), oy);
            Place(right, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(h, s), oy);
        }

        static void Place(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 size, float y)
        {
            if (rt == null) return;
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.pivot = pivot;
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = size;
        }
    }
}

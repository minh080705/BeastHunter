using UnityEngine;
using UnityEngine.EventSystems;

namespace BeastHunter.Game
{
    /// <summary>
    /// Nút kiểu "sticker" (viền mực dày, bóng cứng ngay bên dưới): chạm thì mặt nút (<see cref="face"/>) lún xuống đúng bằng
    /// chiều cao bóng + co 95%, nhả thì bật lại. <see cref="pulse"/>: nút chính "thở" chậm 3–4% khi đang nghỉ.
    /// Dùng thời gian thật (không phụ thuộc timeScale — bảng kết quả hiện sau kill cam slow-motion).
    /// </summary>
    public class StickerPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public RectTransform face;
        public float lift = 12f;
        public bool pulse;
        public float pulseAmount = 0.035f;
        public float pulsePeriod = 1.8f;

        float down, target;

        public void OnPointerDown(PointerEventData e) => target = 1f;
        public void OnPointerUp(PointerEventData e) => target = 0f;
        public void OnPointerExit(PointerEventData e) => target = 0f;

        void OnDisable() { down = target = 0f; Apply(); }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            down = Mathf.MoveTowards(down, target, dt / (target > down ? 0.06f : 0.1f));   // lún 60 ms, bật lại 100 ms
            Apply();
        }

        void Apply()
        {
            if (face != null)
            {
                face.anchoredPosition = new Vector2(0f, -lift * down);
                face.localScale = Vector3.one * (1f - 0.05f * down);
            }
            float k = pulse ? pulseAmount * (0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * 2f * Mathf.PI / pulsePeriod)) * (1f - down) : 0f;
            transform.localScale = Vector3.one * (1f + k);
        }
    }
}

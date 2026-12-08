using UnityEngine;
using UnityEngine.EventSystems;

namespace BeastHunter.Game
{
    /// <summary>Nút X huỷ ngắm ở góc dưới bên trái (chỉ hiện khi đang giữ ngắm): chạm bằng ngón khác → thôi ngắm, không bắn.
    /// Kéo ngón đang giữ qua đây không huỷ — nhấc ngón đó ở đâu cũng là bắn.</summary>
    public class CancelAimButton : MonoBehaviour, IPointerDownHandler
    {
        public ShooterController shooter;
        public void OnPointerDown(PointerEventData e) => shooter.CancelAim();
    }
}

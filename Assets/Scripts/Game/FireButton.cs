using UnityEngine;
using UnityEngine.EventSystems;

namespace BeastHunter.Game
{
    /// <summary>
    /// Nút bắn: giữ = ngắm (ống ngắm / kéo dây), kéo ngón khi giữ = ngắm tinh (độ nhạy giảm theo zoom), thả = bắn.
    /// Thả ở đâu cũng bắn (huỷ = chạm nút X ở góc trái bằng ngón khác). Vị trí ngón được báo cho
    /// ShooterController để lia camera khi ngón dừng sát mép màn hình (OnDrag chỉ gọi khi ngón di chuyển — giữ yên vẫn nhớ chỗ cuối).
    /// </summary>
    public class FireButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public ShooterController shooter;

        public void OnPointerDown(PointerEventData e)
        {
            if (shooter.BeginAim(e.pointerId)) shooter.SetHoldPointer(e.position);
        }

        public void OnDrag(PointerEventData e)
        {
            if (shooter.IsHolding(e.pointerId)) shooter.SetHoldPointer(e.position);
            shooter.AddLook(e.delta);
        }

        public void OnPointerUp(PointerEventData e) => shooter.EndHold(e.pointerId);
    }
}

using UnityEngine;
using UnityEngine.EventSystems;

namespace BeastHunter.Game
{
    /// <summary>
    /// Vùng kéo toàn màn hình (dưới mọi nút): kéo để xoay tầm nhìn. Ống ngắm còn mở sau phát vừa bắn (đạn chưa tới đích)
    /// thì chạm vào đây = thêm 1 lượt giữ như nút bắn: kéo = ngắm tinh, giữ sát mép = lia, thả = bắn phát tiếp.
    /// </summary>
    public class AimPad : MonoBehaviour, IDragHandler, IPointerDownHandler, IPointerUpHandler
    {
        public ShooterController shooter;

        int swipeId = int.MinValue;   // ngón đang vuốt xoay tầm nhìn (không phải lượt giữ ngắm)

        public void OnPointerDown(PointerEventData e)
        {
            if (shooter.BeginHoldAnywhere(e.pointerId)) shooter.SetHoldPointer(e.position);
            else swipeId = e.pointerId;
        }

        public void OnDrag(PointerEventData e)
        {
            if (shooter.IsHolding(e.pointerId)) shooter.SetHoldPointer(e.position);
            else if (e.pointerId == swipeId)
            {
                shooter.Swiping = true;   // nút bắn hiện vòng mờ 4 mũi tên (kiểu Johnny Trigger)
                if (!shooter.Started) shooter.StartRound();   // sảnh: vuốt màn hình = vào trận (thẻ nhiệm vụ, nút WEAPONS mờ đi)
            }
            shooter.AddLook(e.delta);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId == swipeId) { swipeId = int.MinValue; shooter.Swiping = false; }
            shooter.EndHold(e.pointerId);
        }
    }
}

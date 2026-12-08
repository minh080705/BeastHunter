using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Đường bay thẳng của một phát bắn (đạn / tên), không bám theo thú:
    ///  - Trúng gì xét dọc TIA CAMERA lúc bắn (đường ngắm — "thấy gì trúng nấy"), theo quãng đã bay: mỗi frame xét đoạn tia vừa
    ///    bay qua, vật / con thú nằm trên đoạn đó LÚC NÀY thì trúng. Thú đi / chạy ra khỏi đường ngắm trước khi đạn tới thì trượt
    ///    (trúng đất / cây phía sau) → thú đang chạy phải ngắm đón đầu.
    ///  - Hình ảnh: bay thẳng từ đầu nòng / dây cung tới điểm ngắm lúc bắn (hội tụ vào đường ngắm), quá điểm đó thì đi tiếp trên
    ///    tia. Không cho đạn tự va chạm theo đường từ đầu nòng: đầu nòng lệch ~1 m so với camera, vật nằm giữa đầu nòng và mục
    ///    tiêu nhưng không nằm trên đường ngắm sẽ chặn đạn dù tâm ngắm đang ở trên con thú.
    /// </summary>
    public class ShotPath
    {
        readonly Vector3 origin, dir, offset;
        readonly float aimDist, maxRange;
        readonly LayerMask mask;

        /// <summary>Quãng đã bay dọc tia camera (m, tính từ camera lúc bắn).</summary>
        public float Traveled { get; private set; }
        public Vector3 Dir => dir;

        /// <param name="ray">Tia camera qua tâm ngắm lúc bắn.</param>
        /// <param name="aimDist">Khoảng cách tới vật tia chạm lúc bắn (không chạm gì = maxRange): hình ảnh hội tụ vào điểm này.</param>
        /// <param name="start">Vị trí hình ảnh lúc bắn (đầu nòng / mũi tên trên dây).</param>
        public ShotPath(Ray ray, float aimDist, Vector3 start, float maxRange, LayerMask mask)
        {
            origin = ray.origin;
            dir = ray.direction.normalized;
            this.aimDist = Mathf.Max(aimDist, 1f);
            this.maxRange = maxRange;
            this.mask = mask;
            offset = start - origin;
        }

        /// <summary>Vị trí hình ảnh khi đã bay quãng s: thẳng từ chỗ bắn tới điểm ngắm, sau đó trên tia camera.</summary>
        public Vector3 PointAt(float s) => origin + dir * s + offset * Mathf.Max(0f, 1f - s / aimDist);

        /// <summary>Hướng bay của hình ảnh tại quãng s.</summary>
        public Vector3 VisualDir(float s) => s < aimDist ? (origin + dir * aimDist - (origin + offset)).normalized : dir;

        /// <summary>
        /// Bay thêm <paramref name="step"/> m. true = chạm vật trên đường ngắm (hit) — Traveled dừng ở đó.
        /// <paramref name="end"/> = đã bay hết tầm mà không chạm gì. Tia xét lùi lại 1 m so với chỗ đang bay: thú vừa bước
        /// vào đúng chỗ viên đạn (tia bắt đầu trong collider thì không chạm collider đó) vẫn bị tính trúng.
        /// </summary>
        public bool Advance(float step, out RaycastHit hit, out bool end)
        {
            float s0 = Traveled, s1 = Mathf.Min(Traveled + step, maxRange);
            float back = Mathf.Min(1f, s0);
            Traveled = s1;
            end = s1 >= maxRange;
            if (!Physics.Raycast(origin + dir * (s0 - back), dir, out hit, s1 - s0 + back, mask, QueryTriggerInteraction.Ignore))
                return false;
            Traveled = Mathf.Max(s0 - back + hit.distance, 0f);
            end = false;
            return true;
        }
    }
}

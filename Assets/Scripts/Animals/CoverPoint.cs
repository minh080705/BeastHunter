using UnityEngine;

namespace BeastHunter.Animals
{
    /// <summary>
    /// Vật che (tảng đá, bụi rậm, cụm cây, cây đổ, mép rừng): thú xuất hiện từ phía sau nó và chạy trốn vào sau nó.
    /// AnimalSpawner lấy điểm sau lưng vật che (nhìn từ camera) rồi kiểm tra bằng tia xem có khuất thật không.
    /// Vật che bìa rừng (<see cref="edge"/>) còn đánh dấu ranh giới bãi cỏ / rừng: thú vào và ra bãi qua đó.
    /// </summary>
    public class CoverPoint : MonoBehaviour
    {
        [Tooltip("Bán kính ngang của vật che tính từ tâm transform (m) — đo sẵn từ collider lúc dựng scene.")]
        public float radius = 2f;
        public float height = 2f;
        [Tooltip("Vật che ở bìa rừng (hàng bụi trước rừng): thú vào bãi từ phía sau nó (trong rừng) và chỉ biến mất khi đã đi " +
                 "vào lại rừng (AnimalSpawner.ForestDepth) — không biến mất sau bụi / cụm cây giữa bãi.")]
        public bool edge;

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 0.85f, 0.3f, 0.6f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * (height * 0.5f), radius);
        }
    }
}

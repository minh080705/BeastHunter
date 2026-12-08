using System;
using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Tiếng động do phát bắn gây ra (đạn / mũi tên cắm xuống đất, tiếng nổ súng).
    /// Thú (AnimalAI) nằm trong bán kính nghe thấy sẽ giật mình và chạy trốn khỏi nguồn nguy hiểm.
    /// </summary>
    public static class ShotNoise
    {
        /// <summary>(điểm phát ra tiếng, bán kính nghe thấy, vị trí nguồn nguy hiểm = thợ săn).</summary>
        public static event Action<Vector3, float, Vector3> Emitted;

        public static void Emit(Vector3 point, float radius, Vector3 danger)
        {
            if (radius > 0f) Emitted?.Invoke(point, radius, danger);
        }
    }
}

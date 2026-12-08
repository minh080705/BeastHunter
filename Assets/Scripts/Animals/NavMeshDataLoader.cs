using UnityEngine;
using UnityEngine.AI;

namespace BeastHunter.Animals
{
    /// <summary>
    /// Nạp NavMesh đã bake sẵn (asset, tạo bởi menu Setup Hunt Scene) khi scene chạy —
    /// thay cho NavMeshSurface nên không cần package AI Navigation. Bãi có nhiều bố cục: <see cref="HuntLayouts"/> gọi
    /// <see cref="Load"/> với NavMesh của bố cục màn hiện tại.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class NavMeshDataLoader : MonoBehaviour
    {
        public NavMeshData data;
        NavMeshDataInstance instance;

        /// <summary>Đổi NavMesh (gỡ bản đang nạp nếu có).</summary>
        public void Load(NavMeshData d)
        {
            data = d;
            if (!isActiveAndEnabled) return;   // OnEnable sẽ nạp
            if (instance.valid) instance.Remove();
            if (data != null) instance = NavMesh.AddNavMeshData(data);
        }

        void OnEnable()
        {
            if (data != null && !instance.valid) instance = NavMesh.AddNavMeshData(data);
        }

        void OnDisable()
        {
            if (instance.valid) instance.Remove();
        }
    }
}

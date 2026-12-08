using System;
using System.Linq;
using BeastHunter.Game;
using UnityEngine;
using UnityEngine.AI;

namespace BeastHunter.Animals
{
    /// <summary>
    /// Bố cục giữa bãi theo màn (bãi Meadow sinh sẵn <c>BeastHunterMeadowBuilder.LayoutCount</c> bố cục ngẫu nhiên lúc Setup Hunt
    /// Scene): lúc vào scene bật đúng bố cục của màn hiện tại (màn N → bố cục (N − 1) mod số bố cục, hoặc
    /// <see cref="LevelDef.layout"/> nếu đặt), tắt các bố cục khác, nạp NavMesh bake riêng của bố cục đó và đưa vật che của
    /// nó (+ vật che bìa rừng dùng chung) cho <see cref="AnimalSpawner"/> — trước khi spawner thả 2 con đầu ván.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class HuntLayouts : MonoBehaviour
    {
        [Serializable]
        public class Layout
        {
            public GameObject root;
            public NavMeshData nav;
            public CoverPoint[] covers;
        }

        public Layout[] layouts = new Layout[0];
        [Tooltip("Vật che dùng chung mọi bố cục (bìa rừng).")]
        public CoverPoint[] sharedCovers = new CoverPoint[0];
        public AnimalSpawner spawner;
        public NavMeshDataLoader loader;

        /// <summary>Bố cục đang dùng (đếm từ 0), −1 = chưa chọn.</summary>
        public static int Active { get; private set; } = -1;

        /// <summary>Bố cục của màn <paramref name="levelIndex"/> (đếm từ 0).</summary>
        public static int LayoutFor(int levelIndex, int count)
        {
            if (count <= 0) return 0;
            var lv = HuntLevels.Get(levelIndex);
            int i = lv.layout >= 0 ? lv.layout : levelIndex;
            return ((i % count) + count) % count;
        }

        void Awake()
        {
            if (layouts == null || layouts.Length == 0) return;
            Active = LayoutFor(HuntLevels.Index, layouts.Length);
            for (int i = 0; i < layouts.Length; i++)
                if (layouts[i].root != null) layouts[i].root.SetActive(i == Active);
            Physics.SyncTransforms();
            var lay = layouts[Active];
            if (loader != null && lay.nav != null) loader.Load(lay.nav);
            if (spawner != null)
                spawner.covers = sharedCovers.Concat(lay.covers ?? new CoverPoint[0]).Where(c => c != null).ToArray();
        }
    }
}

using System;
using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Dữ liệu các màn (chỉnh trong Inspector): Assets/Resources/LevelDatabase.asset. Số đạn, tốc độ chạy trốn, thú ở lại bãi
    /// KHÔNG ghi ở đây mà tính bằng công thức trong <see cref="HuntLevels"/> theo thứ tự màn.
    /// </summary>
    [CreateAssetMenu(menuName = "Beast Hunter/Level Database", fileName = "LevelDatabase")]
    public class LevelDatabase : ScriptableObject
    {
        public const string ResourceName = "LevelDatabase";

        public LevelDef[] levels = Array.Empty<LevelDef>();

#if UNITY_EDITOR
        void OnValidate() => HuntLevels.Reload();   // sửa asset lúc đang chạy → lần đọc sau lấy số mới
#endif
    }
}

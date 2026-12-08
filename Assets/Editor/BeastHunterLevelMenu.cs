// BeastHunterLevelMenu.cs — menu Beast Hunter ▸ Levels ▸ <màn>: chọn màn chạy khi bấm Play (ghi PlayerPrefs bh_level).
using BeastHunter.Game;
using UnityEditor;
using UnityEngine;

public static class BeastHunterLevelMenu
{
    const string Root = "Beast Hunter/Levels/";

    static void Pick(int index)
    {
        HuntLevels.Set(index);
        var lv = HuntLevels.Get(index);
        Debug.Log($"[Levels] Play sẽ chạy màn {index + 1}: {lv.title} (hạ {lv.killGoal}, {lv.ammo} đạn, thú ra {lv.near:0}–{lv.far:0} m" +
                  $"{(lv.babies > 0 ? $", {lv.babies} thú non" : "")}{(lv.boars > 0 ? $", {lv.boars} lợn lòi" : "")}" +
                  $"{(lv.bears > 0 ? $", {lv.bears} gấu" : "")}{(lv.HasBoss ? ", Hổ Chúa" : "")})");
    }

    [MenuItem(Root + "1 First Hunt")] static void L1() => Pick(0);
    [MenuItem(Root + "2 Meadow")] static void L2() => Pick(1);
    [MenuItem(Root + "3 Far Field")] static void L3() => Pick(2);
    [MenuItem(Root + "4 Babies")] static void L4() => Pick(3);
    [MenuItem(Root + "5 Forest")] static void L5() => Pick(4);
    [MenuItem(Root + "6 Boss Tiger")] static void L6() => Pick(5);
    [MenuItem(Root + "7 Boar Attack")] public static void L7() => Pick(6);
    [MenuItem(Root + "8 Tigers")] static void L8() => Pick(7);
    [MenuItem(Root + "9 Bear Thief")] static void L9() => Pick(8);
    [MenuItem(Root + "10 Tiger King")] static void L10() => Pick(9);
}

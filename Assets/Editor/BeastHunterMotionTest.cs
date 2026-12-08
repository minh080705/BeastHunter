// BeastHunterMotionTest.cs — scene quay chuyển động đổi vũ khí (kiểm tra độ mượt).
// Menu: Beast Hunter ▸ Create Motion Test Scene  → Assets/Scenes/MotionTest.unity
// Batchmode (KHÔNG thêm -quit, MotionRecorder tự thoát):
//   Unity.exe -batchmode -projectPath "<project>" -executeMethod BeastHunterMotionTest.Capture -bhMotion -bhMotionLabel before
// Sau đó: python Tools/make_motion_gif.py Screenshots/motion_before

using BeastHunter.DebugTools;
using BeastHunter.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BeastHunterMotionTest
{
    const string ScenePath = "Assets/Scenes/MotionTest.unity";

    [MenuItem("Beast Hunter/Create Motion Test Scene")]
    public static void CreateScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        Object.FindAnyObjectByType<Light>().transform.rotation = Quaternion.Euler(50f, 150f, 0f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(2f, 1f, 2f);
        ground.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Settings/M_Ground.mat");

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BeastHunterSetup.PrefabPath);
        var hunter = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        hunter.name = "Hunter";
        var handler = hunter.GetComponent<WeaponHandler>();
        handler.startWeapon = null;

        var threeQ = Camera.main;
        threeQ.name = "ThreeQuarter";
        Aim(threeQ, new Vector3(-1.7f, 1.45f, 2.0f), new Vector3(0f, 0.85f, 0.15f));
        var side = new GameObject("Side").AddComponent<Camera>();
        side.enabled = false;
        Aim(side, new Vector3(2.5f, 1.15f, 0.5f), new Vector3(0f, 0.85f, 0.2f));
        foreach (var c in new[] { threeQ, side })
        {
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.62f, 0.78f, 0.9f);
            c.fieldOfView = 38f;
        }

        var rec = new GameObject("MotionRecorder").AddComponent<MotionRecorder>();
        rec.handler = handler;
        rec.rifle = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/Rifle.prefab").GetComponent<Weapon>();
        rec.bow = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/Bow.prefab").GetComponent<Weapon>();
        rec.cameras = new[] { threeQ, side };

        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("[MotionTest] scene " + ScenePath);
    }

    static void Aim(Camera c, Vector3 pos, Vector3 look)
    {
        c.transform.position = pos;
        c.transform.LookAt(look);
    }

    /// <summary>Batchmode: tạo lại scene, vào play mode; MotionRecorder (-bhMotion) quay rồi tự thoát.</summary>
    public static void Capture()
    {
        CreateScene();
        EditorSceneManager.OpenScene(ScenePath);
        EditorApplication.EnterPlaymode();
    }
}

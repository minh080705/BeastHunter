// BeastHunterMapPreview.cs — ảnh kiểm tra bố cục bãi săn (không cần play mode): camera vai ở vài hướng nhìn (dọc 540×960),
// ống ngắm, HUD (thẻ nhiệm vụ / bảng thắng), toàn cảnh từ sau lưng thợ săn, bản đồ từ trên → Screenshots/maps/meadow_*.png
// Menu: Beast Hunter ▸ Render Map Preview (dùng scene Hunt hiện có). Batchmode (dựng lại scene rồi chụp):
//   Unity.exe -batchmode -projectPath "<project>" -executeMethod BeastHunterMapPreview.Run -quit
using System.IO;
using BeastHunter.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BeastHunterMapPreview
{
    public static void Run()
    {
        BeastHunterHuntSetup.Run();
        Render();
    }

    [MenuItem("Beast Hunter/Render Map Preview")]
    public static void Render()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        const string scenePath = "Assets/Scenes/Hunt.unity";
        EditorSceneManager.OpenScene(scenePath);
        var shooter = Object.FindAnyObjectByType<ShooterController>();
        var cam = shooter.cam;
        var hunter = shooter.hunter.gameObject;
        foreach (var r in hunter.GetComponentsInChildren<Renderer>()) r.enabled = false;
        var canvas = GameObject.Find("Canvas");
        if (canvas != null) canvas.SetActive(false);
        Directory.CreateDirectory("Screenshots/maps");
        Vector2 start = shooter.StartLook;
        Save(cam, 64, 64, "Temp/_warmup.png");   // lần render đầu: texture / shader chưa nạp xong
        float baseYaw = hunter.transform.eulerAngles.y;
        foreach (var (name, look, fov) in new[]
                 {
                     ("start", start, 55f), ("left40", new Vector2(-40f, start.y), 55f), ("right40", new Vector2(40f, start.y), 55f),
                     ("left75", new Vector2(-75f, start.y), 55f), ("right75", new Vector2(75f, start.y), 55f),
                     ("down", new Vector2(0f, shooter.minPitch), 55f), ("scope", start, 12f),
                 })
        {
            var rot = Quaternion.Euler(-look.y, baseYaw + look.x, 0f);
            cam.transform.SetPositionAndRotation(hunter.transform.position + shooter.pivotOffset + rot * shooter.shoulderOffset, rot);
            cam.fieldOfView = fov;
            Save(cam, 540, 960, $"Screenshots/maps/meadow_{name}.png");
        }
        // HUD: canvas sang Screen Space - Camera để render được; bật bảng thắng
        if (canvas != null)
        {
            canvas.SetActive(true);
            var cv = canvas.GetComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceCamera;
            cv.worldCamera = cam;
            cv.planeDistance = 0.3f;
            var rot = Quaternion.Euler(-start.y, baseYaw + start.x, 0f);
            cam.transform.SetPositionAndRotation(hunter.transform.position + shooter.pivotOffset + rot * shooter.shoulderOffset, rot);
            cam.fieldOfView = 55f;
            canvas.transform.Find("ScopeOverlay")?.gameObject.SetActive(false);
            Save(cam, 540, 960, "Screenshots/maps/meadow_hud_start.png");
            canvas.transform.Find("MissionCard").gameObject.SetActive(false);
            canvas.transform.Find("WinPanel").gameObject.SetActive(true);
            var sub = canvas.transform.Find("WinPanel/Sub").GetComponent<UnityEngine.UI.Text>();
            sub.text = "Đã hạ 5/5 con thú";
            Save(cam, 540, 960, "Screenshots/maps/meadow_hud_win.png");
            canvas.SetActive(false);
        }
        // Toàn cảnh: cao phía sau thợ săn, ngang
        cam.fieldOfView = 50f;
        cam.transform.SetPositionAndRotation(new Vector3(0f, 26f, -38f), Quaternion.Euler(22f, 0f, 0f));
        Save(cam, 1600, 900, "Screenshots/maps/meadow_overview.png");
        // Từ trên xuống
        var top = new GameObject("TopCam").AddComponent<Camera>();
        top.orthographic = true;
        top.orthographicSize = 100f;
        top.transform.SetPositionAndRotation(new Vector3(0f, 200f, 50f), Quaternion.Euler(90f, 0f, 0f));
        top.clearFlags = CameraClearFlags.SolidColor;
        top.backgroundColor = Color.gray;
        top.farClipPlane = 500f;
        RenderSettings.fog = false;
        Save(top, 1000, 1000, "Screenshots/maps/meadow_top.png");
        EditorSceneManager.OpenScene(scenePath);   // bỏ các thay đổi tạm (ẩn nhân vật, camera chụp, tắt sương)
        Debug.Log("[Preview] done → Screenshots/maps/meadow_*.png");
    }

    static void Save(Camera cam, int w, int h, string path)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = rt;
        cam.aspect = (float)w / h;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
    }
}

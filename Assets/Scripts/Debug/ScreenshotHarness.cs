using System.IO;
using UnityEngine;

namespace BeastHunter.DebugTools
{
    /// <summary>
    /// Chỉ chạy khi Unity được mở với tham số dòng lệnh -bhCapture (batchmode kiểm tra tự động):
    /// chờ vài frame cho animation + IK ổn định, chụp từ các camera trong danh sách rồi thoát Editor.
    /// Chơi bình thường trong Editor thì component này không làm gì.
    /// </summary>
    public class ScreenshotHarness : MonoBehaviour
    {
        public Camera[] cameras;
        public string filePrefix = "pose";
        public int waitFrames = 40;

        bool active;
        int frame;

        void Start()
        {
            active = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-bhCapture") >= 0;
            if (active) Debug.Log("[Harness] start, đợi " + waitFrames + " frame");
            if (!active) return;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;   // không chụp phải shader tạm (màu cyan) khi variant mới chưa biên dịch
#endif
        }

        void LateUpdate()
        {
            if (!active || ++frame < waitFrames) return;
            active = false;
            foreach (var wh in FindObjectsByType<BeastHunter.Weapons.WeaponHandler>())
                Debug.Log("[Harness] " + wh.DebugInfo());
            Directory.CreateDirectory("Screenshots");
            foreach (var cam in cameras)
            {
                const int w = 1200, h = 900;
                var rt = new RenderTexture(w, h, 24);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                File.WriteAllBytes($"Screenshots/{filePrefix}_{cam.name}.png", tex.EncodeToPNG());
                cam.targetTexture = null;
                RenderTexture.active = null;
                Debug.Log($"[Harness] Saved Screenshots/{filePrefix}_{cam.name}.png");
            }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(0);
#endif
        }
    }
}

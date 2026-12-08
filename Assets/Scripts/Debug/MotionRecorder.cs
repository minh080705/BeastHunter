using System.Globalization;
using System.IO;
using System.Text;
using BeastHunter.Weapons;
using UnityEngine;

namespace BeastHunter.DebugTools
{
    /// <summary>
    /// Quay chuyển động đổi vũ khí theo từng frame (thời gian cố định 1/fps) để kiểm tra độ mượt.
    /// Chỉ chạy khi Unity mở với tham số -bhMotion (batchmode); tuỳ chọn -bhMotionLabel &lt;tên&gt;.
    /// Ghi: Screenshots/motion_&lt;label&gt;/&lt;camera&gt;_0000.png + motion.csv (vị trí tay, thân mỗi frame), rồi thoát Editor.
    /// </summary>
    [DefaultExecutionOrder(10000)]   // LateUpdate chạy sau WeaponHandler (dây cung, mũi tên đã đặt xong)
    public class MotionRecorder : MonoBehaviour
    {
        public WeaponHandler handler;
        public Weapon rifle, bow;
        public Camera[] cameras;
        public int fps = 30;
        public int width = 560, height = 480;

        // Kịch bản theo frame: tay không → súng → cung → tay không → súng → cung → súng,
        // rồi đổi sang cung khi đang chuyển dở (frame 220, mới 5/7.5 frame của lần chuyển trước)
        static readonly (int frame, string action)[] Script =
        {
            (15, "Rifle"), (55, "Bow"), (95, "None"), (125, "Rifle"), (175, "Bow"), (215, "Rifle"), (220, "Bow"),
            (260, "End"),
        };

        bool active;
        int frame;
        string outDir;
        StringBuilder csv;
        RenderTexture rt;
        Texture2D tex;
        Animator anim;
        string currentAction = "None";

        void Awake()
        {
            var args = System.Environment.GetCommandLineArgs();
            active = System.Array.IndexOf(args, "-bhMotion") >= 0;
            if (!active) { enabled = false; return; }
            int li = System.Array.IndexOf(args, "-bhMotionLabel");
            string label = li >= 0 && li + 1 < args.Length ? args[li + 1] : "run";
            outDir = $"Screenshots/motion_{label}";
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);
            Time.captureFramerate = fps;   // mỗi frame tiến đúng 1/fps giây, bất kể render chậm
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;   // không chụp phải shader tạm (màu cyan) khi variant mới chưa biên dịch
#endif
            rt = new RenderTexture(width, height, 24);
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            anim = handler.GetComponent<Animator>();
            csv = new StringBuilder("frame,time,action,lx,ly,lz,rx,ry,rz,cx,cy,cz,hx,hy,hz,nx,ny,nz\n");
            Debug.Log($"[Motion] ghi vào {outDir}");
        }

        void Update()
        {
            foreach (var (f, action) in Script)
            {
                if (f != frame) continue;
                currentAction = action;
                switch (action)
                {
                    case "Rifle": handler.Equip(rifle); break;
                    case "Bow": handler.Equip(bow); break;
                    case "None": handler.Unequip(); break;
                }
            }
        }

        void LateUpdate()
        {
            Log();
            foreach (var cam in cameras)
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes($"{outDir}/{cam.name}_{frame:0000}.png", tex.EncodeToPNG());
                cam.targetTexture = null;
                RenderTexture.active = null;
            }

            if (++frame > Script[Script.Length - 1].frame)
            {
                File.WriteAllText($"{outDir}/motion.csv", csv.ToString());
                Debug.Log($"[Motion] xong {frame} frame");
                active = false;
#if UNITY_EDITOR
                UnityEditor.EditorApplication.Exit(0);
#endif
            }
        }

        void Log()
        {
            var inv = CultureInfo.InvariantCulture;
            Vector3 P(HumanBodyBones b) => anim.GetBoneTransform(b).position;
            var nock = handler.Current != null && handler.Current.stringNock != null
                ? handler.Current.stringNock.position : Vector3.zero;
            csv.Append(frame).Append(',').Append((frame / (float)fps).ToString("F4", inv)).Append(',').Append(currentAction);
            foreach (var v in new[] { P(HumanBodyBones.LeftHand), P(HumanBodyBones.RightHand), P(HumanBodyBones.Chest),
                                      P(HumanBodyBones.Head), nock })
                csv.Append(',').Append(v.x.ToString("F5", inv)).Append(',').Append(v.y.ToString("F5", inv))
                   .Append(',').Append(v.z.ToString("F5", inv));
            csv.Append('\n');
        }
    }
}

using UnityEngine;

namespace BeastHunter.Game
{
    /// <summary>
    /// Thú nháy sáng khi trúng đạn / tên: nhân màu gốc (_BaseColor / _Color) qua MaterialPropertyBlock lên sáng gần trắng
    /// trong ~0.05 s rồi trả dần về trong 0.2 s (hạ gục: ngả đỏ cam). Giữ đúng màu tô riêng nếu có (Hổ Chúa — AnimalSpawner.Tint).
    /// Chỉ đổi renderer của chính con thú (<see cref="BeastTarget.renderers"/>), không đụng mũi tên đang cắm trên người nó.
    /// Thời gian theo <see cref="KillCam.RealDelta"/> → trong kill cam vẫn nháy nhanh như thường.
    /// </summary>
    public class HitFlash : MonoBehaviour
    {
        static readonly Color HitTint = new Color(2.6f, 2.4f, 2.2f);
        static readonly Color KillTint = new Color(2.8f, 1.7f, 1.4f);
        const float Hold = 0.05f, Fade = 0.2f;

        Renderer[] rs;
        string[] props;
        Color[] baseColors;
        MaterialPropertyBlock mpb;
        Color tint;
        float age;

        public static void Play(BeastTarget target, bool killed)
        {
            if (target == null) return;
            var f = target.GetComponent<HitFlash>();
            if (f == null) f = target.gameObject.AddComponent<HitFlash>();
            f.Begin(killed ? KillTint : HitTint);
        }

        void Init()
        {
            mpb = new MaterialPropertyBlock();
            var bt = GetComponent<BeastTarget>();
            rs = bt != null && bt.renderers != null && bt.renderers.Length > 0 ? bt.renderers : GetComponentsInChildren<SkinnedMeshRenderer>();
            props = new string[rs.Length];
            baseColors = new Color[rs.Length];
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                var m = r != null ? r.sharedMaterial : null;
                if (m == null) continue;
                props[i] = m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                if (props[i] == null) continue;
                r.GetPropertyBlock(mpb);
                baseColors[i] = mpb.HasColor(props[i]) ? mpb.GetColor(props[i]) : m.GetColor(props[i]);
            }
        }

        void Begin(Color t)
        {
            if (mpb == null) Init();
            tint = t;
            age = 0f;
            enabled = true;
            Apply(1f);
        }

        void Update()
        {
            age += KillCam.RealDelta;
            float k = age <= Hold ? 1f : 1f - Mathf.Clamp01((age - Hold) / Fade);
            Apply(k * k);
            if (k <= 0f) enabled = false;
        }

        void Apply(float w)
        {
            var mul = Color.Lerp(Color.white, tint, w);
            for (int i = 0; i < rs.Length; i++)
            {
                if (rs[i] == null || props[i] == null) continue;
                rs[i].GetPropertyBlock(mpb);
                mpb.SetColor(props[i], baseColors[i] * mul);
                rs[i].SetPropertyBlock(mpb);
            }
        }
    }
}

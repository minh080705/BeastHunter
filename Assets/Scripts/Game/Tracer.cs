using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BeastHunter.Game
{
    /// <summary>Vệt đạn + chớp đầu nòng, mờ dần rồi tự huỷ. Súng hiện chỉ dùng chớp đầu nòng (<see cref="SpawnFlash"/>);
    /// viên đạn bay là <see cref="BulletProjectile"/>.</summary>
    public class Tracer : MonoBehaviour
    {
        LineRenderer trail, flash;
        float t;
        const float Life = 0.12f;

        public static void Spawn(Material mat, Vector3 from, Vector3 to, Vector3 dir)
        {
            var tr = SpawnFlash(mat, from, dir);
            tr.trail = Line(tr.gameObject, "Trail", mat, from, to, 0.025f, 0.01f, new Color(1f, 0.95f, 0.7f));
        }

        /// <summary>Chỉ chớp đầu nòng.</summary>
        public static Tracer SpawnFlash(Material mat, Vector3 from, Vector3 dir)
        {
            var go = new GameObject("Tracer");
            var tr = go.AddComponent<Tracer>();
            tr.flash = Line(go, "Flash", mat, from, from + dir * 0.35f, 0.16f, 0.02f, new Color(1f, 0.75f, 0.2f));
            return tr;
        }

        static LineRenderer Line(GameObject parent, string n, Material mat, Vector3 a, Vector3 b, float w0, float w1, Color c)
        {
            var go = new GameObject(n);
            go.transform.SetParent(parent.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            lr.startWidth = w0;
            lr.endWidth = w1;
            lr.startColor = lr.endColor = c;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return lr;
        }

        void Update()
        {
            t += Time.deltaTime;
            float a = 1f - t / Life;
            foreach (var lr in new[] { trail, flash })
            {
                if (lr == null) continue;
                var c = lr.startColor;
                c.a = a;
                lr.startColor = lr.endColor = c;
            }
            if (t >= Life) Destroy(gameObject);
        }
    }
}

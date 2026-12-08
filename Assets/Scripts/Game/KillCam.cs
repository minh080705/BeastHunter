using BeastHunter.Animals;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BeastHunter.Game
{
    /// <summary>
    /// Kill cam: mặc định chỉ phát hạ con cuối cùng của màn (<see cref="Mode.LastKill"/>: đủ số thú, màn có trùm thì phải là
    /// Hổ Chúa; bẫy đè con cuối cũng tính) — các con trước bắn hạ bình thường, không làm chậm. Đạn / tên bay **bình thường**
    /// (ống ngắm vẫn theo dõi phát bắn như mọi phát khác); ShooterController đoán lúc bắn phát này có hạ con cuối không
    /// (<see cref="BeastTarget.WouldKill"/> / bẫy có thú bên dưới) rồi gắn kill cam vào projectile; tới đích mà con thú chết thật
    /// (bẫy: dây đứt, có thú bên dưới) thì projectile gọi <see cref="Begin"/>.
    ///
    /// Kiểu <see cref="Style.Scope"/> (mặc định, theo game bắn tỉa màn dọc): **không cắt cảnh** — giữ nguyên góc ống ngắm / zoom
    /// cung của người chơi (ShooterController vẫn đặt camera), khựng rất ngắn rồi chạy chậm (scopeSlowScale) để thấy con thú ngã
    /// ngay trong ống ngắm; chữ trúng + dấu ✓ trên thẻ đếm thú hiện như thường, rồi vòng kính + HUD mờ dần (hudFadeDelay,
    /// hudFadeTime). Hết pha chậm → <see cref="End"/>: ShooterController thu ống ngắm chậm (outroTime — FOV mở rộng, camera về sau
    /// lưng, thấy lại thợ săn) **cùng lúc** bảng kết quả hiện (LEVEL N → COMPLETED → sao → NEXT). Bẫy: chậm suốt lúc gỗ rơi,
    /// rung góc nhìn (<see cref="Shake"/>) khi gỗ đập xuống.
    ///
    /// Kiểu <see cref="Style.Cinematic"/> (bản trước):
    ///  1. Impact: khựng (hitStop, gần như dừng hình) + chớp trắng che cú cắt cảnh, camera nhảy tới cạnh con thú, chữ
    ///     TRÚNG ĐẦU! / HẠ GỤC! / HẠ HỔ CHÚA! / BẪY GỖ!.
    ///  2. After: chậm (afterScale) rồi nhanh dần về 1 trong afterTime giây thật — thấy rõ thú đổ; camera lùi ra + lượn quanh
    ///     (né vật che bằng Linecast). Bẫy: chậm suốt lúc khúc gỗ rơi, rung khi đập xuống (<see cref="AfterTrap"/>).
    ///     Hết thì trả camera cho ShooterController, HUD hiện lại.
    /// Trong lúc chạy: HUD ẩn (CanvasGroup), 2 dải đen trên / dưới; chạm màn hình = bỏ qua.
    /// Thời gian thật lấy theo <see cref="RealDelta"/> (Time.captureDeltaTime khi quay kiểm tra) nên ảnh quay khớp với chơi thật.
    /// </summary>
    [DefaultExecutionOrder(500)]   // LateUpdate sau khi projectile đã bay (Update), trước HuntRecorder chụp ảnh
    public class KillCam : MonoBehaviour, IPointerDownHandler
    {
        public enum Mode { Off, EveryKill, LastKill }
        public enum Style { Scope, Cinematic }

        [Header("Tham chiếu")]
        public ShooterController shooter;
        [Tooltip("CanvasGroup của HUD (gốc canvas) — ẩn khi kill cam chạy.")]
        public CanvasGroup hudGroup;
        [Tooltip("CanvasGroup của lớp kill cam (ignoreParentGroups): dải đen, chớp sáng, chữ.")]
        public CanvasGroup overlay;
        public RectTransform barTop, barBottom;
        public Image flash;
        public Text caption, skipHint;
        [Tooltip("Vật chắn camera lúc lượn quanh xác thú (trừ layer thú, UI).")]
        public LayerMask obstacleMask = ~0;

        [Header("Khi nào chạy")]
        [Tooltip("LastKill: chỉ con cuối của màn (mặc định). EveryKill: mọi phát hạ gục. Off: tắt.")]
        public Mode mode = Mode.LastKill;
        [Tooltip("Scope: giữ góc ống ngắm của người chơi, chậm lại, HUD + vòng kính mờ dần, rồi thu ống ngắm cùng lúc hiện bảng " +
                 "kết quả. Cinematic: cắt sang camera lượn quanh con thú (bản trước).")]
        public Style style = Style.Scope;

        [Header("Kiểu Scope (giữ góc ống ngắm)")]
        [Tooltip("Khựng ngay lúc trúng (giây thật) và tốc độ thời gian lúc khựng.")]
        public float scopeHitStop = 0.08f, scopeHitStopScale = 0.05f;
        [Tooltip("Tốc độ thời gian lúc chậm; giữ chậm scopeSlowHold giây thật rồi nhanh dần về 1 trong scopeSlowRamp giây.")]
        public float scopeSlowScale = 0.25f, scopeSlowHold = 0.9f, scopeSlowRamp = 0.5f;
        [Tooltip("Vòng kính + HUD bắt đầu mờ sau hudFadeDelay giây thật (kịp thấy chữ trúng, dấu ✓), mờ hết sau hudFadeTime.")]
        public float hudFadeDelay = 0.35f, hudFadeTime = 0.5f;
        [Tooltip("Bẫy: rung góc nhìn (độ) khi khúc gỗ đập xuống.")]
        public float scopeShake = 0.35f;

        [Header("Trúng đích")]
        public float hitStop = 0.14f, hitStopScale = 0.02f;
        [Tooltip("Sau khi trúng: thời gian (giây thật) để tốc độ thời gian từ afterScale về 1 — thú đổ chậm.")]
        public float afterTime = 2f, afterScale = 0.3f;
        public float fov = 46f;
        [Tooltip("Camera bắt đầu cách con thú (lần khoảng cách cuối) và lệch khỏi hướng đạn tới (độ) — nhìn chéo, thấy thú đổ.")]
        public float startDistance = 0.8f, startYaw = 22f, startElevation = 11f;
        [Tooltip("Lượn quanh con thú (độ) trong lúc nó đổ.")]
        public float orbit = 38f;
        [Header("Bẫy gỗ")]
        [Tooltip("Tốc độ thời gian lúc khúc gỗ rơi; sau khi chạm đất giữ trapHold giây thật rồi về 1 trong trapRamp giây (xem thú đổ).")]
        public float trapScale = 0.4f, trapHold = 0.6f, trapRamp = 0.7f;
        [Tooltip("Thời gian (giây thật) camera lùi ra + lượn quanh bẫy.")]
        public float trapOrbitTime = 2f;
        [Tooltip("Rung camera khi khúc gỗ đập xuống: biên độ (m), thời gian (giây thật).")]
        public float shakeAmp = 0.16f, shakeTime = 0.4f;
        [Tooltip("Dải đen trên / dưới (đơn vị canvas).")]
        public float barHeight = 170f;

        public bool Active => phase != Phase.Off;
        /// <summary>Kill cam đang tự đặt camera (kiểu Cinematic) — kiểu Scope thì ShooterController vẫn giữ camera ống ngắm.</summary>
        public bool ControlsCamera => Active && style == Style.Cinematic;
        /// <summary>Rung góc nhìn (yaw, pitch — độ) do bẫy đập xuống, kiểu Scope; ShooterController cộng vào lúc đặt camera.</summary>
        public Vector2 Shake { get; private set; }
        /// <summary>Số kill cam đã chạy trong ván (kiểm tra tự động).</summary>
        public int Played { get; private set; }

        /// <summary>Thời gian thật của frame (không bị timeScale làm chậm): khi quay kiểm tra (captureFramerate) là bước cố định.</summary>
        public static float RealDelta =>
            Mathf.Min(Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime, 0.1f);

        enum Phase { Off, Impact, After }
        Phase phase;
        bool skip;
        BeastTarget beast;
        LogTrap trap;
        float phaseTime;
        Vector3 lastPivot;
        Quaternion rotImpact;
        float orbitYaw0, orbitElev0, orbitDist0, orbitDist1, orbitElev1, orbitSign;
        float bars, flashA, captionAge = 99f;
        float activeAge, scopeHud = 1f;
        float impactAt = -1f, shakeAge = 99f;
        Camera Cam => shooter.cam;

        void Awake()
        {
            if (overlay != null)
            {
                overlay.alpha = 0f;
                overlay.blocksRaycasts = false;
            }
            if (caption != null) caption.enabled = false;
        }

        void OnDisable()
        {
            if (Active) Time.timeScale = 1f;
        }

        /// <summary>Lúc bắn: phát này (nếu hạ gục) có được chạy kill cam không (lastKill: phát này sẽ đủ số thú của màn).</summary>
        public bool ShouldPlay(bool lastKill) => !Active && (mode == Mode.EveryKill || (mode == Mode.LastKill && lastKill));

        /// <summary>
        /// Đạn / tên vừa tới đích (đã gọi BeastTarget.Hit / bẫy Trigger): con thú chết thật (hoặc dây bẫy đứt mà có thú bên dưới)
        /// thì bắt đầu kill cam ngay — đặt camera cạnh con thú trong cùng frame (hiệu ứng trúng tạo sau đó tính cỡ theo camera mới).
        /// </summary>
        public bool Begin(BeastTarget target, LogTrap logTrap, Vector3 point, Vector3 shotDir)
        {
            if (Active || mode == Mode.Off) return false;
            bool ok = logTrap != null ? logTrap.IsSprung && logTrap.Victims > 0
                                      : target != null && target.Dead && !target.isProtected;
            if (!ok) return false;
            beast = logTrap != null ? null : target;
            trap = logTrap;
            skip = false;
            lastPivot = point;
            float sign = Played % 2 == 0 ? 1f : -1f;   // lượn trái / phải xen kẽ
            Played++;
            phase = Phase.Impact;
            phaseTime = 0f;
            activeAge = 0f;
            impactAt = -1f;
            shakeAge = 99f;
            Shake = Vector2.zero;
            if (style == Style.Scope)
            {
                // Giữ góc ống ngắm: không chớp trắng, không chữ giữa màn hình (HUD hiện chữ trúng ngay chỗ trúng như mọi phát)
                Time.timeScale = scopeHitStopScale;
                shooter.OnKillCamStart();
                return true;
            }
            Time.timeScale = hitStopScale;
            flashA = 0.85f;   // chớp trắng che cú cắt từ tầm nhìn người chơi sang camera cạnh con thú
            shooter.OnKillCamStart();
            // Chữ: trùm / trúng đầu / bẫy / hạ gục
            string text = trap != null ? (trap.Victims > 1 ? $"LOG TRAP! ×{trap.Victims}" : "LOG TRAP!")
                        : beast.isBoss ? "BOSS DOWN!" : beast.LastHitVital ? "HEADSHOT!" : "GOT IT!";
            if (caption != null)
            {
                caption.text = text;
                caption.enabled = true;
                captionAge = 0f;
            }
            // Quỹ đạo: bắt đầu phía người bắn, lệch startYaw khỏi hướng đạn tới, gần hơn một chút; lùi ra + lượn orbit°
            var f = Focus(point);
            var back = -shotDir;
            back.y = 0f;
            if (back.sqrMagnitude < 1e-4f) back = f - Cam.transform.position;
            back.y = 0f;
            back = back.sqrMagnitude > 1e-4f ? back.normalized : Vector3.back;
            float size = beast != null ? BeastSize(beast) : 2f;
            orbitDist1 = trap != null ? 11f : Mathf.Max(4.5f, size * 3.4f);   // màn dọc: ngang chỉ ~30° → lùi đủ xa thấy cả con
            orbitElev1 = trap != null ? 14f : 15f;
            orbitDist0 = orbitDist1 * startDistance;
            orbitElev0 = trap != null ? 10f : startElevation;
            ChooseOrbit(f, Mathf.Atan2(back.x, back.z) * Mathf.Rad2Deg, sign);
            impactAt = -1f;
            shakeAge = 99f;
            var pos = OrbitPos(f, 0f, orbitSign);
            rotImpact = Quaternion.LookRotation(f - pos, Vector3.up);
            Cam.fieldOfView = fov;
            PlaceAfter(0f);
            return true;
        }

        /// <summary>
        /// Chọn quỹ đạo không bị cây / bụi / đá chắn: thử lần lượt hướng xuất phát lệch dần khỏi hướng đạn tới (0, ±30°, ±60°… tới
        /// ±150°), mỗi hướng thử cả hai chiều lượn; quỹ đạo đạt khi tia dày (SphereCast) từ con thú tới camera ở đầu / giữa / cuối
        /// đều trống. Không có thì đứng trên đường đạn tới (đạn vừa bay qua — chắc chắn trống), chỉ lùi ra, không lượn.
        /// </summary>
        void ChooseOrbit(Vector3 f, float baseYaw, float sign)
        {
            foreach (float d in new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 120f, -120f, 150f, -150f })
                foreach (float sg in new[] { sign, -sign })
                {
                    orbitSign = sg;
                    orbitYaw0 = baseYaw + d - sg * startYaw;   // lệch về phía ngược chiều lượn → lượn qua hướng đã chọn
                    if (PathClear(f)) return;
                }
            orbitSign = 0f;
            orbitYaw0 = baseYaw;
        }

        bool PathClear(Vector3 f)
        {
            var from = f + Vector3.up * 0.25f;   // nhấc lên chút: tia dày không quệt mặt đất gồ ghề dưới chân thú
            foreach (float e in new[] { 0f, 0.5f, 1f })
            {
                var v = OrbitPos(f, e, orbitSign) - from;
                if (Physics.SphereCast(from, CamClearance, v.normalized, out _, v.magnitude, obstacleMask, QueryTriggerInteraction.Ignore))
                    return false;
            }
            return true;
        }

        const float CamClearance = 0.35f;

        /// <summary>Bỏ qua (chạm màn hình): về trận luôn.</summary>
        public void Skip()
        {
            if (!Active) return;
            skip = true;
            End();
        }

        public void OnPointerDown(PointerEventData e) => Skip();

        void Update()
        {
            float rd = RealDelta;
            bool cine = style == Style.Cinematic;
            bars = Mathf.MoveTowards(bars, Active && cine ? 1f : 0f, rd / 0.22f);
            float b = bars * bars * (3f - 2f * bars);
            if (Active && !cine)   // kiểu Scope: vòng kính + HUD mờ dần sau hudFadeDelay
            {
                activeAge += rd;
                float u = Mathf.Clamp01((activeAge - hudFadeDelay) / Mathf.Max(hudFadeTime, 1e-3f));
                scopeHud = 1f - u * u * (3f - 2f * u);
            }
            else scopeHud = Mathf.MoveTowards(scopeHud, 1f, rd / 0.25f);   // hết: hiện lại (bảng kết quả nằm cùng canvas)
            if (hudGroup != null)
            {
                hudGroup.alpha = Mathf.Min(1f - b, scopeHud);
                hudGroup.blocksRaycasts = !Active;
            }
            if (overlay != null)
            {
                overlay.alpha = Active || bars > 0f || flashA > 0f ? 1f : 0f;
                overlay.blocksRaycasts = Active;
            }
            if (barTop != null) barTop.anchoredPosition = new Vector2(0f, barHeight * (1f - b));
            if (barBottom != null) barBottom.anchoredPosition = new Vector2(0f, -barHeight * (1f - b));
            if (skipHint != null) skipHint.enabled = Active && phase == Phase.After;
            flashA = Mathf.MoveTowards(flashA, 0f, rd / 0.25f);
            if (flash != null)
            {
                flash.color = new Color(1f, 1f, 1f, flashA);
                flash.enabled = flashA > 0f;
            }
            if (caption != null && caption.enabled)
            {
                captionAge += rd;
                float s = captionAge < 0.12f ? Mathf.Lerp(1.6f, 0.92f, captionAge / 0.12f)
                                             : Mathf.Lerp(0.92f, 1f, Mathf.Clamp01((captionAge - 0.12f) / 0.12f));
                caption.rectTransform.localScale = Vector3.one * s;
                var c = caption.color;
                c.a = Active ? 1f : Mathf.MoveTowards(c.a, 0f, rd / 0.2f);
                caption.color = c;
                if (!Active && c.a <= 0f) caption.enabled = false;
                else if (Active && c.a < 1f) { c.a = 1f; caption.color = c; }
            }
        }

        void LateUpdate()
        {
            if (phase == Phase.Off) return;
            float rd = RealDelta;
            phaseTime += rd;
            bool cine = style == Style.Cinematic;
            switch (phase)
            {
                case Phase.Impact:
                    if (phaseTime >= (cine ? hitStop : scopeHitStop))
                    {
                        phase = Phase.After;
                        phaseTime = 0f;
                        if (!cine) Time.timeScale = trap != null ? trapScale : scopeSlowScale;
                    }
                    if (cine) PlaceAfter(0f);
                    break;
                case Phase.After:
                    if (trap != null) { AfterTrap(rd); break; }
                    if (!cine)   // giữ chậm rồi nhanh dần về 1 — camera vẫn là ống ngắm của người chơi
                    {
                        float s = Mathf.Clamp01((phaseTime - scopeSlowHold) / Mathf.Max(scopeSlowRamp, 1e-3f));
                        Time.timeScale = Mathf.Lerp(scopeSlowScale, 1f, s * s);
                        if (s >= 1f) End();
                        break;
                    }
                    float k = Mathf.Clamp01(phaseTime / afterTime);
                    Time.timeScale = Mathf.Lerp(afterScale, 1f, k * k);   // thú đổ xong ở ~75%, nảy xong ~90% — cuối thấy nằm hẳn
                    PlaceAfter(k);
                    if (k >= 1f) End();
                    break;
            }
        }

        /// <summary>Bẫy: chậm vừa phải suốt lúc khúc gỗ rơi (dài ngắn tuỳ độ cao), chạm đất thì rung camera,
        /// giữ chậm thêm trapHold giây cho thấy thú đổ rồi mới nhanh dần về 1.</summary>
        void AfterTrap(float rd)
        {
            if (impactAt < 0f && trap.Impacted)
            {
                impactAt = phaseTime;
                shakeAge = 0f;
            }
            shakeAge += rd;
            float since = impactAt < 0f ? 0f : phaseTime - impactAt;
            float ramp = Mathf.Clamp01((since - trapHold) / Mathf.Max(trapRamp, 1e-3f));
            Time.timeScale = Mathf.Lerp(trapScale, 1f, ramp * ramp);
            if (style == Style.Cinematic) PlaceAfter(Mathf.Clamp01(phaseTime / trapOrbitTime));
            else if (shakeAge < shakeTime)   // rung góc nhìn tắt dần (sin lệch pha, không tiêu Random)
            {
                float a = scopeShake * (1f - shakeAge / shakeTime);
                a *= a / Mathf.Max(scopeShake, 1e-4f);
                Shake = new Vector2(Mathf.Sin(shakeAge * 71f), Mathf.Sin(shakeAge * 93f + 1.3f)) * a;
            }
            else Shake = Vector2.zero;
            if (ramp >= 1f || phaseTime > 6f) End();
        }

        void PlaceAfter(float k)
        {
            var f = Focus(lastPivot);
            // bẫy: lùi ra nhanh ngay từ đầu (camera đang sát sợi dây, vụn bay đầy khung) rồi chậm dần
            float e = trap != null ? 1f - (1f - k) * (1f - k) * (1f - k) : k * k * (3f - 2f * k);
            var pos = OrbitPos(f, e, orbitSign);
            var ray = pos - f;   // vật chắn giữa camera và thú (quỹ đạo dự phòng): đứng trước nó
            if (Physics.SphereCast(f, 0.25f, ray.normalized, out var hit, ray.magnitude, obstacleMask, QueryTriggerInteraction.Ignore))
                pos = f + ray.normalized * Mathf.Max(hit.distance - 0.1f, 1f);
            if (shakeAge < shakeTime)   // rung tắt dần (sin lệch pha — không tiêu Random để kịch bản quay lặp lại được)
            {
                float a = shakeAmp * (1f - shakeAge / shakeTime);
                a *= a / shakeAmp;
                pos += new Vector3(Mathf.Sin(shakeAge * 71f), Mathf.Sin(shakeAge * 93f + 1.3f), Mathf.Sin(shakeAge * 57f + 2.1f)) * a;
            }
            float r = Mathf.Clamp01(k / 0.3f);   // từ hướng nhìn theo đường đạn quay dần sang nhìn thẳng vào thú (không giật)
            r = r * r * (3f - 2f * r);
            Cam.transform.SetPositionAndRotation(pos, Quaternion.Slerp(rotImpact, Quaternion.LookRotation(f - pos, Vector3.up), r));
            Cam.fieldOfView = Mathf.Lerp(fov, fov + 6f, e);
        }

        Vector3 OrbitPos(Vector3 f, float e, float sign)
        {
            float yaw = (orbitYaw0 + sign * orbit * e) * Mathf.Deg2Rad;
            float elev = Mathf.Lerp(orbitElev0, orbitElev1, e) * Mathf.Deg2Rad;
            float dist = Mathf.Lerp(orbitDist0, orbitDist1, e);
            var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(elev), Mathf.Sin(elev), Mathf.Cos(yaw) * Mathf.Cos(elev));
            return f + dir * dist;
        }

        /// <summary>Điểm camera nhìn vào sau khi trúng: giữa thân con thú (thấp dần khi nó đổ) / khúc gỗ của bẫy.</summary>
        Vector3 Focus(Vector3 fallback)
        {
            if (trap != null) return trap.FocusPoint;
            if (beast != null)
            {
                var ai = beast.GetComponent<AnimalAI>();
                if (ai != null) return ai.transform.position + Vector3.up * (ai.boxCenter.y * ai.Scale * 0.75f);
                return beast.transform.position + Vector3.up * 0.6f;
            }
            return fallback;
        }

        static float BeastSize(BeastTarget b)
        {
            var ai = b.GetComponent<AnimalAI>();
            return ai != null ? Mathf.Max(ai.boxSize.y, ai.boxSize.z) * ai.Scale : 1.5f;
        }

        void End()
        {
            phase = Phase.Off;
            Time.timeScale = 1f;
            Shake = Vector2.zero;
            beast = null;
            trap = null;
            shooter.OnKillCamEnd();
        }
    }
}

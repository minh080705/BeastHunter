using BeastHunter.Animals;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BeastHunter.Game
{
    /// <summary>
    /// HUD của scene Hunt (dựng bằng code trong BeastHunterHuntSetup.BuildUI) — bố cục theo Johnny Trigger, tối giản:
    ///  - SẢNH (trước khi vào trận, ShooterController.Started = false): thẻ LEVEL N trên cùng (ô dấu chân ×N + luật của màn),
    ///    nút WEAPONS dính mép trái (ảnh vũ khí đang cầm → mở WeaponsScreen), nút bắn vàng "thở"; giữ nút bắn = vào trận luôn;
    ///  - TRONG TRẬN: nút II (tạm dừng) góc trên trái, ô dấu chân + "đã hạ / cần hạ" trên giữa (nảy khi hạ), thanh máu Hổ Chúa
    ///    ngay dưới; không chữ hướng dẫn — nút bắn có tâm ngắm + 4 tam giác, đang vuốt xoay tầm nhìn thì thành vòng mờ 4 mũi tên;
    ///  - ống ngắm: băng đạn ngay trên vòng kính (+N = đạn dự trữ), tab X đỏ dính mép trái ngang nút bắn (huỷ ngắm);
    ///  - chữ trúng (HIT! / GOT IT! / HEADSHOT!) bật lên ngay trên chỗ trúng, dấu trúng 4 vạch, vòng nạp quanh nút bắn;
    ///  - tim xanh trên thú non, ghim đỏ trên thú bị thương (ra ngoài màn hình thì bám mép + mũi tên), dải sáng mép khi lia;
    ///  - KẾT QUẢ: thắng = LEVEL N / COMPLETED + 3 sao + chip PERFECT! / MISSED N + NEXT; thua = LEVEL N / FAILED + biểu tượng
    ///    + lý do + TRY AGAIN. Hai nút đều tải lại scene = về sảnh (màn kế tiếp / màn này).
    /// </summary>
    public class HuntHud : MonoBehaviour
    {
        public ShooterController shooter;
        public AnimalSpawner spawner;
        public Text counter;
        public RectTransform counterCard;
        [Tooltip("Dấu ✓ xanh lá trên thẻ đếm thú: hạ con cuối thì bung to giữa thẻ rồi thu về góc trên bên trái.")]
        public RectTransform counterCheck;
        public Vector2 counterCheckCorner = new Vector2(-62f, 62f);
        public Image cooldownRing;
        public Text popup;
        [Tooltip("Dấu trúng (4 vạch chéo) hiện ở chỗ đạn / tên trúng thú.")]
        public RectTransform hitMarker;
        public Image[] hitMarkerBars;

        [Header("Sảnh (trước khi vào trận)")]
        public CanvasGroup lobby;
        public Text lobbyLevel, lobbyGoal, lobbyRule;
        [Tooltip("Nhiệm vụ chính trên thẻ sảnh (HuntLevels.Mission).")]
        public Text lobbyMission;
        [Tooltip("Ảnh vũ khí đang cầm trên nút WEAPONS.")]
        public Image lobbyWeaponIcon;
        public WeaponsScreen weaponsScreen;
        [Tooltip("Phần HUD chỉ có trong trận (nút II, ô đếm thú, thanh Hổ Chúa) — hiện dần khi vào trận, ẩn khi có kết quả.")]
        public CanvasGroup gameHud;
        public CanvasGroup pausePanel;

        [Header("Kết quả — thắng: LEVEL N / COMPLETED + sao + NEXT")]
        public GameObject winPanel;
        public Image winShade;
        public RectTransform winTitle;
        public Text winLevel;
        [Tooltip("Gạch ngang + COMPLETED: hiện sau LEVEL N (LEVEL N lớn dần trong lúc ống ngắm thu lại, rồi COMPLETED đóng dấu).")]
        public RectTransform winDivider, winCompleted;
        public Image[] stars;
        public Sprite starOn, starOff;
        public RectTransform[] sparkles;
        public Image winChip;
        public Text winSub;
        public Sprite chipPerfect, chipPlain;
        public CanvasGroup winButtons;
        [Header("Kết quả — thua: LEVEL N / FAILED + lý do + TRY AGAIN (lạnh, chậm, không nảy)")]
        public GameObject losePanel;
        public Image loseShade;
        public RectTransform loseTitle;
        public Text loseLevel;
        public CanvasGroup loseBody;
        public Text loseReason;
        public Image[] loseIcons;
        public Image loseSlash;
        public Sprite heartIcon;
        [Tooltip("Biểu tượng thua vì gấu cướp mồi.")]
        public Sprite pawIcon;
        public CanvasGroup loseButtons;

        [Header("Thú non, Hổ Chúa")]
        [Tooltip("Tim xanh trên đầu thú non (mỗi con một cái).")]
        public RectTransform[] markers;
        [Tooltip("Ghim đỏ trên thú bị thương (trúng mà chưa chết): gốc ghim (pivot ở mũi ghim), phần máu (anchorMax.x), mũi tên chỉ hướng khi bám mép.")]
        public RectTransform[] woundPins;
        public RectTransform[] woundFills;
        public RectTransform[] woundArrows;
        [Tooltip("Ghim ra ngoài màn hình thì bám trong khung này (lề trái, dưới, phải, trên — đơn vị canvas): tránh nút bắn, thẻ HUD.")]
        public Vector4 pinMargin = new Vector4(60f, 430f, 60f, 300f);
        public CanvasGroup bossGroup;
        [Tooltip("Phần máu còn lại (anchorMax.x = máu 0 → 1).")]
        public RectTransform bossFill;

        [Header("Nút bắn, huỷ ngắm, băng đạn")]
        public CanvasGroup fireGroup;
        public RectTransform fireFace;
        public RectTransform cancelButton;
        [Tooltip("Thân nút bắn (bóng + mặt): \"thở\" 3.5% khi sẵn sàng bắn (nút chính kiểu sticker).")]
        public RectTransform fireBody;
        [Tooltip("Mặt vàng của nút bắn / vòng mờ 4 mũi tên thay vào khi đang vuốt xoay tầm nhìn (kiểu Johnny Trigger).")]
        public CanvasGroup fireBodyGroup, fireGhost;
        [Tooltip("Giữ nút: mặt nút lún xuống đúng bằng chiều cao bóng cứng bên dưới.")]
        public float fireLift = 14f;
        public CanvasGroup ammoGroup;
        public RectTransform ammoPanel;
        public Image[] ammoIcons;
        [Tooltip("Số đạn / tên dự trữ ngoài băng (+N) ở cuối băng đạn.")]
        public Text ammoReserve;
        public Sprite bulletIcon, arrowIcon;
        [Tooltip("Dải sáng ở mép trái / phải khi đang lia camera (giữ ngón sát mép lúc ngắm); mũi tên con nhấp nháy ra phía mép.")]
        public CanvasGroup edgeLeft, edgeRight;
        public RectTransform edgeArrowLeft, edgeArrowRight;
        [Tooltip("Khớp ScopeOverlayUI.diameter: băng đạn nằm ngay trên vòng ống ngắm.")]
        public float scopeDiameter = 0.92f;

        static readonly Color HitColor = Color.white;
        // dấu trúng + chữ: trúng đầu = đỏ, kết liễu (hạ gục, không phải đầu) = vàng, trúng thân = trắng
        static readonly Color MarkKill = new Color(1f, 0.86f, 0.3f);
        static readonly Color MarkHead = new Color(1f, 0.24f, 0.2f);
        static readonly Color KillColor = new Color(1f, 0.86f, 0.3f);
        static readonly Color HeadColor = new Color(1f, 0.3f, 0.24f);
        static readonly Color BossColor = new Color(1f, 0.42f, 0.25f);
        static readonly Color BulletColor = new Color(1f, 0.8f, 0.34f);
        static readonly Color ArrowColor = new Color(0.95f, 0.91f, 0.83f);
        static readonly Color SpentColor = new Color(1f, 1f, 1f, 0.2f);

        float hitAge = 99f;
        Vector3 hitLocal;
        Transform hitBone;
        Color hitColor;
        float time, popupAge = 99f, punch, press, firePulse, cancelAge, resultAge, bossShown = 1f;
        float edgeArrowX;
        float lobbyT = 1f, hudA, ghost;
        Vector2 cancelBase;
        bool paused;
        Transform popupBone;     // chữ trúng bám theo chỗ trúng trên con thú (null = giữa màn hình)
        Vector3 popupLocal;
        bool resultOpen;
        Canvas canvas;
        bool wonSeen;
        float checkAge = 99f;
        bool KillCamCinematic => shooter.killCam != null && shooter.killCam.style == KillCam.Style.Cinematic;

        void OnEnable()
        {
            BeastTarget.AnyHit += OnHit;
            if (spawner != null)
            {
                spawner.BossSpawned += OnBoss;
                spawner.Escaped += OnEscaped;
                spawner.PredatorSpawned += OnPredator;
            }
            AnimalAI.PredatorStrike += OnStrike;
        }

        void OnDisable()
        {
            BeastTarget.AnyHit -= OnHit;
            if (spawner != null)
            {
                spawner.BossSpawned -= OnBoss;
                spawner.Escaped -= OnEscaped;
                spawner.PredatorSpawned -= OnPredator;
            }
            AnimalAI.PredatorStrike -= OnStrike;
        }

        /// <summary>Lợn lòi / gấu ra khỏi rừng.</summary>
        void OnPredator(AnimalAI a)
        {
            if (popup == null || shooter.GameOver || shooter.KillCamActive) return;
            Popup(a.preys == AnimalAI.PreyKind.Babies ? "BOAR!" : "BEAR!", BossColor, 78);
        }

        /// <summary>Thú săn mồi vồ trúng: con thường bị gấu giết → GẤU CƯỚP MẤT; thú non bị húc → cảnh báo.</summary>
        void OnStrike(AnimalAI predator, AnimalAI prey, bool killed)
        {
            if (popup == null || shooter.GameOver || shooter.KillCamActive || prey == null || prey.target == null) return;
            if (prey.target.isProtected) { if (!killed) Popup("HELP THE BABY!", BossColor, 70); return; }
            Popup(killed ? "THE BEAR GOT IT!" : "BEAR ATTACK!", killed ? new Color(0.85f, 0.8f, 0.72f) : BossColor, killed ? 70 : 64);
        }

        void Start()
        {
            BeastHunter.Audio.Music.Play(BeastHunter.Audio.SoundId.Music1);   // nhạc nền (đang phát thì chạy tiếp — tải lại scene không phát lại từ đầu)
            canvas = GetComponent<Canvas>();
            var lv = shooter.Level;
            if (lobbyLevel != null) lobbyLevel.text = $"LEVEL {shooter.LevelNumber}";
            if (lobbyGoal != null) lobbyGoal.text = $"×{shooter.KillGoal}";
            if (lobbyMission != null)
                lobbyMission.text = lv != null ? HuntLevels.Mission(lv) : $"HUNT {shooter.KillGoal} ANIMALS";
            if (lobbyRule != null)
            {
                bool has = lv != null && !string.IsNullOrEmpty(lv.rule);
                lobbyRule.text = has ? lv.rule.ToUpperInvariant() : "";
                if (lobbyMission != null && lobbyRule.transform.parent != null) lobbyRule.transform.parent.gameObject.SetActive(has);   // chip mẹo
            }
            if (winLevel != null) winLevel.text = $"LEVEL {shooter.LevelNumber}";
            if (loseLevel != null) loseLevel.text = $"LEVEL {shooter.LevelNumber}";
            RefreshWeaponIcon();
            if (weaponsScreen != null) weaponsScreen.Closed += RefreshWeaponIcon;
            if (cancelButton != null) cancelBase = cancelButton.anchoredPosition;
            ShowPause(false);
            lobbyT = shooter.Started ? 0f : 1f;
            hudA = shooter.Started ? 1f : 0f;
            ApplyLobby();
            if (popup != null) popup.enabled = false;
            if (hitMarker != null) hitMarker.gameObject.SetActive(false);
            if (counterCheck != null) counterCheck.gameObject.SetActive(false);
            if (cancelButton != null) cancelButton.gameObject.SetActive(false);
            if (ammoGroup != null) ammoGroup.alpha = 0f;
            if (edgeArrowLeft != null) edgeArrowX = edgeArrowLeft.anchoredPosition.x;
            foreach (var g in new[] { edgeLeft, edgeRight }) if (g != null) g.alpha = 0f;
            if (winPanel != null) winPanel.SetActive(false);
            if (losePanel != null) losePanel.SetActive(false);
            if (bossGroup != null) bossGroup.alpha = 0f;
            if (markers != null) foreach (var m in markers) if (m != null) m.gameObject.SetActive(false);
            if (woundPins != null) foreach (var m in woundPins) if (m != null) m.gameObject.SetActive(false);
            Refresh();
        }

        void OnHit(BeastTarget t, bool killed)
        {
            if (t.LastCause == BeastTarget.KillCause.Predator) return;   // thú săn mồi giết: chữ do OnStrike, không dấu trúng
            // Phát hạ gục sẽ có kill cam Cinematic (đang chạy, hoặc phát hạ con cuối — Win() đã gọi trước AnyHit): camera cắt
            // sang cạnh con thú, chữ ở đó. Kiểu Scope: vẫn trong ống ngắm → chữ + dấu trúng hiện ngay chỗ trúng như mọi phát
            var kc = shooter.killCam;
            if (killed && !t.isProtected && KillCamCinematic && (shooter.KillCamActive ||
                (kc != null && (kc.mode == KillCam.Mode.EveryKill || (kc.mode == KillCam.Mode.LastKill && shooter.Won)))))
                return;
            if (t.LastHitByShot && hitMarker != null)       // dấu trúng (khúc gỗ đè thì không)
            {
                hitBone = t.LastHitCollider != null ? t.LastHitCollider.transform : t.transform;
                hitLocal = hitBone.InverseTransformPoint(t.LastHitPoint);   // toạ độ theo xương bị trúng: thú đi / đổ thì dấu bám theo
                hitAge = 0f;
                hitColor = t.isProtected ? BossColor : killed && t.LastHitVital ? MarkHead : killed ? MarkKill : Color.white;
            }
            if (popup == null) return;
            var at = t.LastHitByShot ? hitBone : null;   // chữ bật lên ngay trên chỗ trúng (khúc gỗ đè: giữa màn hình)
            if (t.isProtected) { Popup("BABY!", BossColor, 76, at); return; }
            bool head = killed && t.LastHitVital;
            Popup(t.isBoss && killed ? "BOSS DOWN!" : head ? "HEADSHOT!" : killed ? "GOT IT!" : "HIT!",
                  head ? HeadColor : killed ? KillColor : HitColor, killed ? 80 : 66, at);
            if (killed) punch = 1f;
        }

        /// <summary>Con bị thương chạy vào rừng thoát mất (ghim biến mất theo).</summary>
        void OnEscaped(AnimalAI a)
        {
            if (popup != null && !shooter.GameOver && !shooter.KillCamActive) Popup("IT GOT AWAY!", new Color(0.85f, 0.8f, 0.72f), 66);
        }

        void OnBoss(AnimalAI a)
        {
            Popup("BOSS TIGER!", BossColor, 74);
            bossShown = 0f;
        }

        /// <summary>Chữ bật lên: <paramref name="at"/> = xương bị trúng (chữ bám ngay trên chỗ trúng), null = trên giữa màn hình.</summary>
        void Popup(string text, Color color, int size, Transform at = null)
        {
            popupBone = at;
            popupLocal = hitLocal;
            popup.text = text;
            popup.color = color;
            popup.fontSize = size;
            popup.enabled = true;
            popupAge = 0f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            time += dt;
            Refresh();

            UpdateLobby(dt);
            UpdateAimUI(dt);
            UpdateMarkers();
            UpdateWoundPins();
            UpdateHitMarker(dt);
            UpdateBoss(dt);
            UpdateResult(KillCam.RealDelta);
            UpdateCheck(KillCam.RealDelta);
            if (cooldownRing != null)
            {
                float p = shooter.CooldownProgress;
                cooldownRing.enabled = p < 1f && !shooter.GameOver;
                cooldownRing.fillAmount = p;
            }
            if (shooter.KillCamCamera && popup != null && popup.enabled && popupAge < 1f)
            {
                popup.enabled = false;   // phát hạ con cuối: chữ do kill cam hiện (Hit gọi trước khi kill cam kịp bật)
                hitAge = 99f;
            }
            if (popup != null && popup.enabled)
            {
                popupAge += dt;
                float k = popupAge / 0.9f;
                var c = popup.color;
                c.a = Mathf.Clamp01(1.6f - 1.6f * k);
                popup.color = c;
                float s = popupAge < 0.12f ? Mathf.Lerp(0.6f, 1.15f, popupAge / 0.12f) : Mathf.Lerp(1.15f, 1f, (popupAge - 0.12f) / 0.15f);
                popup.rectTransform.localScale = Vector3.one * s;
                popup.rectTransform.anchoredPosition = PopupAnchor() + new Vector2(0f, 60f * k);
                if (k >= 1f) popup.enabled = false;
            }
            if (counterCard != null)
            {
                if (!shooter.KillCamCamera) punch = Mathf.MoveTowards(punch, 0f, dt * 3f);   // Cinematic: nảy sau khi kill cam xong
                counterCard.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(punch * Mathf.PI));
            }
        }

        void UpdateAimUI(float dt)
        {
            // aiming = đang giữ ngón; view = ống ngắm còn mở (cả lúc vừa bắn, chờ đạn tới đích)
            bool aiming = shooter.IsAiming, view = shooter.InAimView, bow = shooter.IsBow, over = shooter.GameOver;
            if (fireGroup != null)
            {
                fireGroup.alpha = Mathf.MoveTowards(fireGroup.alpha, over ? 0f : view ? (bow ? 0.3f : 0f) : 1f, dt * 6f);
                fireGroup.blocksRaycasts = !over;
            }
            press = Mathf.MoveTowards(press, aiming ? 1f : 0f, dt * 12f);
            if (fireFace != null)   // kiểu sticker: lún xuống bằng bóng + co 95%
            {
                fireFace.localScale = Vector3.one * (1f - 0.05f * press);
                fireFace.anchoredPosition = new Vector2(0f, -fireLift * press);
            }
            firePulse = Mathf.MoveTowards(firePulse, !view && !over && !shooter.Reloading ? 1f : 0f, dt * 3f);
            if (fireBody != null)
                fireBody.localScale = Vector3.one * (1f + 0.035f * firePulse * (0.5f - 0.5f * Mathf.Cos(time * 2f * Mathf.PI / 1.8f)));
            // Đang vuốt xoay tầm nhìn: mặt vàng nhường chỗ cho vòng mờ 4 mũi tên (kiểu Johnny Trigger)
            ghost = Mathf.MoveTowards(ghost, shooter.Swiping && !view && !over ? 1f : 0f, dt * 8f);
            if (fireGhost != null) fireGhost.alpha = ghost;
            if (fireBodyGroup != null) fireBodyGroup.alpha = 1f - ghost;
            if (cancelButton != null)   // tab X đỏ trượt ra từ mép trái khi đang giữ ngắm
            {
                if (cancelButton.gameObject.activeSelf != aiming) { cancelButton.gameObject.SetActive(aiming); cancelAge = 0f; }
                cancelAge += dt;
                float t = Mathf.Clamp01(cancelAge / 0.15f);
                float e = 1f - (1f - t) * (1f - t);
                cancelButton.anchoredPosition = cancelBase - new Vector2(cancelButton.rect.width * 0.7f * (1f - e), 0f);
            }
            float pan = shooter.EdgePan;
            if (edgeLeft != null) edgeLeft.alpha = Mathf.Clamp01(-pan * 1.5f);
            if (edgeRight != null) edgeRight.alpha = Mathf.Clamp01(pan * 1.5f);
            float bob = edgeArrowX - 7f * (0.5f + 0.5f * Mathf.Sin(time * 11f));   // mũi tên nhích ra phía mép theo nhịp
            foreach (var a in new[] { edgeArrowLeft, edgeArrowRight })
                if (a != null) a.anchoredPosition = new Vector2(bob, 0f);
            if (ammoPanel != null && ammoIcons != null && ammoIcons.Length > 0)
            {
                int mag = Mathf.Min(shooter.MagazineSize, ammoIcons.Length);
                int left = shooter.Reloading ? Mathf.FloorToInt(mag * shooter.CooldownProgress) : shooter.Ammo;   // nạp: hiện dần từng viên
                if (ammoGroup != null)
                    ammoGroup.alpha = Mathf.MoveTowards(ammoGroup.alpha, (view || shooter.Reloading) && !over ? 1f : 0f, dt * 6f);
                var size = bow ? new Vector2(22f, 84f) : new Vector2(30f, 74f);
                float step = bow ? 40f : 46f;
                int spare = shooter.AmmoLeft < 0 ? -1 : shooter.AmmoLeft - shooter.Ammo;   // đạn / tên dự trữ ngoài băng
                float extra = spare > 0 ? 96f : 0f;
                for (int i = 0; i < ammoIcons.Length; i++)
                {
                    var img = ammoIcons[i];
                    bool on = i < mag;
                    if (img.enabled != on) img.enabled = on;
                    if (!on) continue;
                    img.sprite = bow ? arrowIcon : bulletIcon;
                    img.rectTransform.sizeDelta = size;
                    img.rectTransform.anchoredPosition = new Vector2((i - (mag - 1) * 0.5f) * step - extra * 0.5f, 0f);
                    img.color = i < left ? (bow ? ArrowColor : BulletColor) : SpentColor;
                }
                if (ammoReserve != null)
                {
                    if (ammoReserve.enabled != spare > 0) ammoReserve.enabled = spare > 0;
                    if (spare > 0)
                    {
                        ammoReserve.text = $"+{spare}";
                        ammoReserve.rectTransform.anchoredPosition = new Vector2(mag * step * 0.5f + 30f - extra * 0.5f + 18f, 2f);
                    }
                }
                var rr = ((RectTransform)transform).rect;
                float radius = Mathf.Min(rr.width, rr.height) * scopeDiameter * 0.5f;
                ammoPanel.sizeDelta = new Vector2(mag * step + 44f + extra, 104f);
                ammoPanel.anchoredPosition = new Vector2(0f, radius + 80f);
            }
        }

        /// <summary>Vị trí chữ bật lên (đơn vị canvas): ngay trên chỗ trúng nếu còn thấy, không thì trên giữa màn hình.</summary>
        Vector2 PopupAnchor()
        {
            var fallback = new Vector2(0f, 230f);
            if (popupBone == null || shooter.cam == null) return fallback;
            var sp = shooter.cam.WorldToScreenPoint(popupBone.TransformPoint(popupLocal));
            var uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (sp.z <= 0f || !RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, sp, uiCam, out var local))
                return fallback;
            var r = ((RectTransform)transform).rect;
            return new Vector2(Mathf.Clamp(local.x, r.xMin + 260f, r.xMax - 260f), Mathf.Clamp(local.y + 120f, r.yMin + 500f, r.yMax - 420f));
        }

        // ------------------------------------------------------------ Sảnh, tạm dừng
        /// <summary>Sảnh mờ đi khi vào trận; phần HUD trong trận hiện dần (ẩn lại khi bảng kết quả hiện).</summary>
        void UpdateLobby(float dt)
        {
            lobbyT = shooter.Started ? Mathf.MoveTowards(lobbyT, 0f, dt / 0.2f) : 1f;
            // HUD trận ẩn khi thắng (sau kill cam) / khi bảng kết quả hiện. Kill cam kiểu Scope đã làm mờ cả canvas → tắt hẳn
            // ngay để lúc canvas hiện lại (bảng kết quả) HUD không loé lên
            bool over = shooter.ResultShown || (shooter.Won && !shooter.KillCamActive);
            if (over && !KillCamCinematic && shooter.killCam != null && shooter.killCam.Played > 0) hudA = 0f;
            hudA = Mathf.MoveTowards(hudA, shooter.Started && !over ? 1f : 0f, dt * 5f);
            ApplyLobby();
            if (Input.GetKeyDown(KeyCode.Escape) && (weaponsScreen == null || !weaponsScreen.IsOpen))   // nút Back của Android
            {
                if (paused) Resume();
                else Pause();
            }
        }

        void ApplyLobby()
        {
            bool weaponsOpen = weaponsScreen != null && weaponsScreen.IsOpen;
            if (lobby != null)
            {
                lobby.alpha = lobbyT;
                lobby.blocksRaycasts = lobby.interactable = !shooter.Started && !weaponsOpen;
            }
            if (gameHud != null)
            {
                gameHud.alpha = hudA;
                gameHud.blocksRaycasts = gameHud.interactable = shooter.Started && !shooter.GameOver && !paused;
            }
        }

        void RefreshWeaponIcon()
        {
            if (lobbyWeaponIcon == null) return;
            var d = shooter.WeaponDef != null ? shooter.WeaponDef : Loadout.CurrentDef;
            lobbyWeaponIcon.sprite = d != null ? d.icon : null;
            lobbyWeaponIcon.enabled = lobbyWeaponIcon.sprite != null;
        }

        /// <summary>Nút WEAPONS ở sảnh.</summary>
        public void OpenWeapons()
        {
            if (!shooter.Started && weaponsScreen != null) weaponsScreen.Open();
        }

        /// <summary>Nút II (trong trận) / Back của Android: dừng thời gian, hiện RESUME + về sảnh.</summary>
        public void Pause()
        {
            if (paused || !shooter.Started || shooter.GameOver || shooter.KillCamActive) return;
            shooter.CancelAim();
            paused = true;
            Time.timeScale = 0f;
            BeastHunter.Audio.Sfx.Pause(true);
            ShowPause(true);
        }

        public void Resume()
        {
            if (!paused) return;
            paused = false;
            Time.timeScale = 1f;
            BeastHunter.Audio.Sfx.Pause(false);
            ShowPause(false);
        }

        void ShowPause(bool on)
        {
            if (pausePanel == null) return;
            pausePanel.alpha = on ? 1f : 0f;
            pausePanel.blocksRaycasts = pausePanel.interactable = on;
        }

        /// <summary>Tim xanh trên đầu thú non (đừng bắn) — bám theo con thú trên màn hình (cả trong ống ngắm).</summary>
        /// <summary>Dấu trúng: bung ra từ 1.5× về 1 trong 0.08 s, vạch tách ra xa dần, mờ hết sau 0.45 s; bám điểm trúng trên màn hình.</summary>
        void UpdateHitMarker(float dt)
        {
            if (hitMarker == null) return;
            hitAge += dt;
            const float life = 0.45f;
            bool show = hitAge < life && !shooter.KillCamCamera && hitBone != null;
            Vector2 local = default;
            if (show)
            {
                var sp = shooter.cam.WorldToScreenPoint(hitBone.TransformPoint(hitLocal));
                var uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                show = sp.z > 0f && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, sp, uiCam, out local);
            }
            if (hitMarker.gameObject.activeSelf != show) hitMarker.gameObject.SetActive(show);
            if (!show) return;
            float pop = Mathf.Clamp01(hitAge / 0.08f);
            hitMarker.anchoredPosition = local;
            hitMarker.localScale = Vector3.one * Mathf.Lerp(1.5f, 1f, 1f - (1f - pop) * (1f - pop));
            float a = Mathf.Clamp01((life - hitAge) / 0.2f);
            float spread = 40f + 14f * Mathf.Clamp01(hitAge / life);
            for (int i = 0; i < hitMarkerBars.Length; i++)
            {
                var b = hitMarkerBars[i];
                float ang = (45f + 90f * i) * Mathf.Deg2Rad;
                b.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spread;
                b.color = new Color(hitColor.r, hitColor.g, hitColor.b, a);
            }
        }

        void UpdateMarkers()
        {
            if (markers == null || markers.Length == 0) return;
            int n = 0;
            var cam = shooter.cam;
            var rect = (RectTransform)transform;
            var uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            foreach (var a in AnimalAI.Active)
            {
                if (n >= markers.Length) break;
                if (a == null || a.target == null || !a.target.isProtected) continue;
                var top = a.transform.position + Vector3.up * ((a.boxCenter.y + a.boxSize.y * 0.5f) * a.Scale + 0.45f);
                var sp = cam.WorldToScreenPoint(top);
                if (sp.z <= 0f) continue;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, sp, uiCam, out var local)) continue;
                var m = markers[n++];
                if (!m.gameObject.activeSelf) m.gameObject.SetActive(true);
                m.anchoredPosition = local;
                m.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(time * 6f));
            }
            for (int i = n; i < markers.Length; i++)
                if (markers[i].gameObject.activeSelf) markers[i].gameObject.SetActive(false);
        }

        /// <summary>
        /// Ghim đỏ trên đầu thú bị thương (đã trúng, chưa chết, không phải thú non) + thanh máu. Trên màn hình: mũi ghim chỉ vào
        /// đầu con thú, nhún nhẹ. Ngoài màn hình (kể cả sau lưng camera): bám mép khung <see cref="pinMargin"/> theo hướng con
        /// thú, nhỏ lại, mũi tên chỉ ra phía nó.
        /// </summary>
        void UpdateWoundPins()
        {
            if (woundPins == null || woundPins.Length == 0) return;
            int n = 0;
            var cam = shooter.cam;
            var rect = (RectTransform)transform;
            var r = rect.rect;
            var uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var min = new Vector2(r.xMin + pinMargin.x, r.yMin + pinMargin.y);
            var max = new Vector2(r.xMax - pinMargin.z, r.yMax - pinMargin.w);
            var mid = (min + max) * 0.5f;
            foreach (var a in AnimalAI.Active)
            {
                if (n >= woundPins.Length) break;
                var t = a != null ? a.target : null;
                // ghim: thú bị thương + thú săn mồi (lợn lòi, gấu) luôn có ghim — biết nó đang ở đâu, máu còn bao nhiêu
                if (t == null || t.Dead || t.isProtected || (t.Damage <= 0 && !a.IsPredator)) continue;
                var top = a.transform.position + Vector3.up * ((a.boxCenter.y + a.boxSize.y * 0.5f) * a.Scale + 0.3f);
                var sp = cam.WorldToScreenPoint(top);
                bool behind = sp.z <= 0f;
                if (behind) sp = new Vector3(Screen.width - sp.x, Screen.height - sp.y, 0f);   // sau lưng camera: lật về phía đó
                RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, sp, uiCam, out var local);
                bool off = behind || local.x < min.x || local.x > max.x || local.y < min.y || local.y > max.y;
                var pos = local;
                var dir = Vector2.zero;
                if (off)
                {
                    var d = local - mid;
                    if (d.sqrMagnitude < 1f) d = Vector2.down;
                    float kx = Mathf.Abs(d.x) > 1e-3f ? ((d.x > 0f ? max.x : min.x) - mid.x) / d.x : float.PositiveInfinity;
                    float ky = Mathf.Abs(d.y) > 1e-3f ? ((d.y > 0f ? max.y : min.y) - mid.y) / d.y : float.PositiveInfinity;
                    pos = mid + d * Mathf.Min(1f, Mathf.Min(kx, ky));
                    dir = d.normalized;
                }
                else pos.y += 6f * Mathf.Sin(time * 5f);   // nhún nhẹ
                var m = woundPins[n];
                if (!m.gameObject.activeSelf) m.gameObject.SetActive(true);
                m.anchoredPosition = pos;
                m.localScale = Vector3.one * (off ? 0.8f : 1f);
                if (woundFills != null && n < woundFills.Length && woundFills[n] != null)
                {
                    var am = woundFills[n].anchorMax;
                    am.x = Mathf.MoveTowards(am.x, t.Health01, Time.deltaTime * 2f);   // máu tụt dần
                    woundFills[n].anchorMax = am;
                }
                if (woundArrows != null && n < woundArrows.Length && woundArrows[n] != null)
                {
                    var arrow = woundArrows[n];
                    if (arrow.gameObject.activeSelf != off) arrow.gameObject.SetActive(off);
                    if (off)
                    {
                        arrow.anchoredPosition = new Vector2(0f, 12f) + dir * 62f;   // quanh đầu ghim (tâm vòng tròn), phía con thú
                        arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
                    }
                }
                n++;
            }
            for (int i = n; i < woundPins.Length; i++)
                if (woundPins[i] != null && woundPins[i].gameObject.activeSelf)
                {
                    woundPins[i].gameObject.SetActive(false);
                    if (woundFills != null && i < woundFills.Length && woundFills[i] != null)
                        woundFills[i].anchorMax = Vector2.one;   // ghim sau dùng lại cho con khác: bắt đầu đầy máu
                }
        }

        void UpdateBoss(float dt)
        {
            if (bossGroup == null) return;
            var boss = spawner != null ? spawner.Boss : null;
            bool show = boss != null && boss.target != null && (!boss.target.Dead || bossShown < 1.5f);
            if (boss != null && boss.target != null && boss.target.Dead) bossShown += dt;
            bossGroup.alpha = Mathf.MoveTowards(bossGroup.alpha, show && !shooter.GameOver ? 1f : 0f, dt * 3f);
            if (bossFill != null && boss != null && boss.target != null)
            {
                var max = bossFill.anchorMax;
                max.x = Mathf.MoveTowards(max.x, boss.target.Health01, dt * 1.5f);   // máu tụt dần
                bossFill.anchorMax = max;
            }
        }

        /// <summary>Hạ con cuối: dấu ✓ xanh lá bung to giữa thẻ đếm thú (back-out) rồi thu nhỏ về góc trên bên trái (giây thật —
        /// thấy rõ cả lúc kill cam chạy chậm).</summary>
        void UpdateCheck(float rd)
        {
            if (counterCheck == null) return;
            if (shooter.Won && !wonSeen)
            {
                wonSeen = true;
                checkAge = 0f;
                counterCheck.gameObject.SetActive(true);
            }
            if (!wonSeen) return;
            checkAge += rd;
            float pop = Seg(checkAge, 0f, 0.16f), settle = Seg(checkAge, 0.4f, 0.24f);
            settle = settle * settle * (3f - 2f * settle);
            float sc = pop <= 0f ? 0f : Mathf.LerpUnclamped(0.3f, 1.9f, BackOut(pop));
            counterCheck.localScale = Vector3.one * Mathf.Lerp(sc, 0.55f, settle);
            counterCheck.anchoredPosition = Vector2.Lerp(Vector2.zero, counterCheckCorner, settle);
        }

        // Thứ tự xuất hiện (theo mobile-game-ui motion-and-vfx + video tham khảo): thắng — LEVEL N lớn dần (trong lúc ống ngắm
        // thu lại sau kill cam) → gạch ngang + COMPLETED đóng dấu → sao từng cái (2.4 → 1, cách 0.22 s, lúc camera đã về sau
        // lưng) → lấp lánh + chip → nút tới cuối; thua — lạnh, chậm, không nảy. Chạm màn hình = bỏ qua tới cuối.
        const float WinSeqEnd = 2.15f, LoseSeqEnd = 1.5f;
        Vector2 winButtonsBase, loseButtonsBase, loseTitleBase;

        void UpdateResult(float dt)
        {
            if (!shooter.ResultShown) return;
            if (!resultOpen)
            {
                resultOpen = true;
                resultAge = 0f;
                if (shooter.Won && winPanel != null) OpenWin();
                else if (shooter.Lost && losePanel != null) OpenLose();
            }
            resultAge += dt;
            float end = shooter.Won ? WinSeqEnd : LoseSeqEnd;
            if (resultAge > 0.15f && resultAge < end && Input.GetMouseButtonDown(0)) resultAge = end;   // chạm = bỏ qua
            if (shooter.Won) AnimateWin(resultAge);
            else AnimateLose(resultAge);
        }

        void OpenWin()
        {
            winPanel.SetActive(true);
            int earned = shooter.Stars;
            if (stars != null)
                for (int i = 0; i < stars.Length; i++)
                    if (stars[i] != null) stars[i].sprite = i < earned ? starOn : starOff;
            if (winLevel != null) winLevel.text = $"LEVEL {shooter.LevelNumber}";
            if (winSub != null) winSub.text = shooter.Misses == 0 ? "PERFECT!" : $"MISSED {shooter.Misses}";
            if (winChip != null) winChip.sprite = shooter.Misses == 0 ? chipPerfect : chipPlain;
            if (winButtons != null) winButtonsBase = ((RectTransform)winButtons.transform).anchoredPosition;
            AnimateWin(0f);
        }

        void OpenLose()
        {
            losePanel.SetActive(true);
            string reason = shooter.LoseReason ?? "";
            bool baby = reason.Contains("BABY");
            bool bear = reason.Contains("BEAR");
            if (loseReason != null) loseReason.text = reason;
            if (loseIcons != null)
                for (int i = 0; i < loseIcons.Length; i++)
                {
                    var ic = loseIcons[i];
                    if (ic == null) continue;
                    if (baby || bear)   // 1 biểu tượng gạch chéo: tim xanh (thú non) / dấu chân (gấu cướp mồi)
                    {
                        ic.gameObject.SetActive(i == 1);
                        ic.sprite = baby || pawIcon == null ? heartIcon : pawIcon;
                        ic.color = baby ? new Color(0.45f, 0.9f, 0.35f) : new Color(0.93f, 0.86f, 0.72f);
                        ic.rectTransform.sizeDelta = new Vector2(150f, 150f);
                    }
                    else
                    {
                        ic.sprite = shooter.IsBow ? arrowIcon : bulletIcon;
                        ic.rectTransform.sizeDelta = shooter.IsBow ? new Vector2(46f, 150f) : new Vector2(56f, 140f);
                    }
                }
            if (loseLevel != null) loseLevel.text = $"LEVEL {shooter.LevelNumber}";
            if (loseButtons != null) loseButtonsBase = ((RectTransform)loseButtons.transform).anchoredPosition;
            if (loseTitle != null) loseTitleBase = loseTitle.anchoredPosition;
            AnimateLose(0f);
        }

        static float Seg(float a, float start, float len) => Mathf.Clamp01((a - start) / len);
        static float EaseOut(float k) => 1f - (1f - k) * (1f - k) * (1f - k);
        static float BackOut(float k)
        {
            const float c = 1.70158f;
            float x = k - 1f;
            return 1f + (c + 1f) * x * x * x + c * x * x;
        }

        static void Show(Component c, float alpha)
        {
            if (c == null) return;
            var g = c.GetComponent<CanvasGroup>();
            if (g != null) g.alpha = alpha;
        }

        void AnimateWin(float a)
        {
            // nền tối nhẹ, đến sau (lúc đầu đang thấy cảnh ống ngắm thu lại)
            if (winShade != null) winShade.color = new Color(0.12f, 0.07f, 0.04f, 0.3f * EaseOut(Seg(a, 0.55f, 0.4f)));
            if (winCompleted != null && winLevel != null)
            {
                Show(winTitle, 1f);
                winTitle.localScale = Vector3.one;
                float kl = Seg(a, 0f, 0.38f);   // LEVEL N: nhỏ → lớn dần
                winLevel.rectTransform.localScale = Vector3.one * (kl <= 0f ? 0f : Mathf.LerpUnclamped(0.4f, 1f, BackOut(kl)));
                Show(winLevel, Mathf.Clamp01(kl * 4f));
                if (winDivider != null)   // gạch ngang kéo ra hai bên
                {
                    float kd = EaseOut(Seg(a, 0.3f, 0.25f));
                    winDivider.localScale = new Vector3(kd, 1f, 1f);
                    Show(winDivider, kd);
                }
                float kc = Seg(a, 0.34f, 0.3f);   // COMPLETED: đóng dấu 2 → 1
                winCompleted.localScale = Vector3.one * (kc <= 0f ? 0f : Mathf.LerpUnclamped(2f, 1f, BackOut(kc)));
                Show(winCompleted, Mathf.Clamp01(kc * 3f));
            }
            else if (winTitle != null)   // scene cũ: cả khối đóng dấu 1.8 → 1
            {
                float k = Seg(a, 0f, 0.32f);
                winTitle.localScale = Vector3.one * Mathf.LerpUnclamped(1.8f, 1f, BackOut(k));
                Show(winTitle, Mathf.Clamp01(k * 3f));
            }
            int earned = shooter.Stars;
            if (stars != null)
                for (int i = 0; i < stars.Length; i++)
                {
                    if (stars[i] == null) continue;
                    float k = Seg(a, 0.85f + 0.22f * i, 0.3f);
                    bool on = i < earned;
                    float sc = on ? Mathf.LerpUnclamped(2.4f, 1f, BackOut(k)) : Mathf.Lerp(0.6f, 1f, EaseOut(k));
                    stars[i].rectTransform.localScale = Vector3.one * (k <= 0f ? 0f : sc);
                    Show(stars[i], Mathf.Clamp01(k * 4f));
                }
            if (sparkles != null)
                for (int i = 0; i < sparkles.Length; i++)
                {
                    if (sparkles[i] == null) continue;
                    float k = earned >= 3 ? Seg(a, 1.5f + 0.08f * i, 0.2f) : 0f;
                    float tw = 0.5f + 0.5f * Mathf.Sin(a * 5f + i * 1.9f);
                    sparkles[i].localScale = Vector3.one * k * (0.6f + 0.4f * tw);
                    sparkles[i].localEulerAngles = new Vector3(0f, 0f, a * 40f * (i % 2 == 0 ? 1f : -1f));
                }
            if (winChip != null)
            {
                float k = Seg(a, 1.5f, 0.25f);
                winChip.rectTransform.localScale = Vector3.one * (k <= 0f ? 0f : Mathf.LerpUnclamped(0.6f, 1f, BackOut(k)));
                Show(winChip, k);
            }
            SlideIn(winButtons, winButtonsBase, Seg(a, 1.8f, 0.3f), 140f);
        }

        void AnimateLose(float a)
        {
            if (loseShade != null) loseShade.color = new Color(0.13f, 0.2f, 0.32f, 0.55f * EaseOut(Seg(a, 0f, 0.4f)));
            if (loseTitle != null)   // trượt xuống nhẹ + hiện dần, không nảy
            {
                float k = EaseOut(Seg(a, 0.05f, 0.4f));
                Show(loseTitle, k);
                loseTitle.anchoredPosition = loseTitleBase + new Vector2(0f, 40f * (1f - k));
            }
            if (loseBody != null) loseBody.alpha = EaseOut(Seg(a, 0.45f, 0.4f));
            SlideIn(loseButtons, loseButtonsBase, Seg(a, 1.1f, 0.35f), 100f);
        }

        static void SlideIn(CanvasGroup g, Vector2 basePos, float k, float drop)
        {
            if (g == null) return;
            float e = EaseOut(k);
            g.alpha = e;
            g.interactable = g.blocksRaycasts = k > 0.6f;
            ((RectTransform)g.transform).anchoredPosition = basePos - new Vector2(0f, drop * (1f - e));
        }

        void Refresh()
        {
            if (counter != null) counter.text = $"{shooter.DisplayKills}/{shooter.KillGoal}";
        }

        // ------------------------------------------------------------ Nút trên bảng kết quả (Button.onClick)
        /// <summary>NEXT: về sảnh của màn kế tiếp.</summary>
        public void NextLevel()
        {
            HuntLevels.GoTo(shooter.LevelIndex + 1);
            Reload();
        }

        /// <summary>TRY AGAIN: về sảnh của màn này.</summary>
        public void Retry() => Reload();

        /// <summary>Bảng tạm dừng: về sảnh (bỏ lượt đang chơi, chơi lại màn này từ đầu).</summary>
        public void Home() => Reload();

        static void Reload()
        {
            Time.timeScale = 1f;
            BeastHunter.Audio.Sfx.Pause(false);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}

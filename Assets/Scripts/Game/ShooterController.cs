using BeastHunter.Aim;
using BeastHunter.Audio;
using BeastHunter.Weapons;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BeastHunter.Game
{
    /// <summary>
    /// Điều khiển trong trận (nhân vật đứng yên):
    ///  - Kéo màn hình (AimPad) hoặc kéo ngón đang giữ nút bắn → xoay tầm nhìn; thân Hunter xoay theo tâm ngắm.
    ///  - Giữ nút bắn (FireButton) → súng: mở ống ngắm (zoom); cung: kéo dây + zoom nhẹ.
    ///  - Thả nút → bắn. Trúng gì quyết định theo tia tâm màn hình lúc thả; viên đạn (súng) / mũi tên (cung) bay tới đó,
    ///    tới nơi mới tính trúng. Ống ngắm / zoom vẫn giữ tới khi đạn tới đích (+ scopeLinger để thấy kết quả) rồi mới đóng.
    ///  - Trong lúc đó chạm bất kỳ đâu trên màn hình (AimPad) = thêm 1 lượt giữ (ống ngắm không đóng), thả = bắn phát tiếp.
    ///    Súng chưa lên đạn xong mà thả ngón (còn ≤ fireBuffer giây) → bắn ngay khi sẵn sàng.
    ///  - Thả ngón trên nút huỷ (hoặc chạm nút huỷ bằng ngón khác) → thôi ngắm, không bắn.
    ///  - Đang ngắm mà giữ ngón sát mép trái / phải → camera tự lia tiếp về phía đó (ống ngắm zoom nên kéo ngón xoay
    ///    rất ít; ngón chạm mép màn hình trước khi bám kịp thú chạy, nhấc lên thì lại thành bắn).
    ///  - Băng đạn (súng) / số tên lấy sẵn (cung): bắn hết thì nạp lại (lâu hơn thời gian chờ giữa 2 phát).
    ///  - Màn chơi (<see cref="HuntLevels"/>): tổng số đạn có hạn; hạ đủ thú (+ Hổ Chúa nếu có) = thắng; bắn trúng thú non /
    ///    hết đạn mà chưa đủ = thua. Phát hạ con cuối → kill cam (<see cref="KillCam"/>): lúc trúng, camera cạnh con thú, thú đổ chậm.
    /// Camera ở giữa, sau lưng và cao hơn đầu một chút: nhân vật đứng giữa nửa dưới màn hình, tâm ngắm ngay trên đầu.
    /// Thân xoay theo tâm ngắm chậm hơn camera (kéo màn hình thấy người vặn theo, lộ nghiêng); lúc chưa ngắm vũ khí
    /// chĩa lệch ra một bên để không bị cái đầu to che, giữ nút thì chĩa đúng tâm.
    /// </summary>
    [DefaultExecutionOrder(-50)]   // trước HunterAim / WeaponHandler: điểm ngắm, mức kéo dây sẵn sàng trong frame
    public class ShooterController : MonoBehaviour
    {
        [Header("Tham chiếu")]
        public HunterAim hunter;
        public WeaponHandler weapons;
        public Camera cam;
        [Tooltip("Dự phòng khi chưa có WeaponCatalog (Resources/WeaponCatalog.asset). Bình thường vũ khí + chỉ số lấy từ " +
                 "WeaponDef đã chọn ở menu (Loadout.CurrentDef).")]
        public Weapon riflePrefab, bowPrefab;
        [Tooltip("Chỉ trong Editor: thử vũ khí loại này thay cho lựa chọn ở menu (None = theo Loadout).")]
        public WeaponType editorTestWeapon = WeaponType.None;
        public Material tracerMaterial;
        [Tooltip("Nổ đất khi trúng vật không phải thú (ImpactFx): cục vụn (mesh low-poly, Particles/Simple Lit), bụi + tia đất (Particles/Unlit, chấm mềm).")]
        public Material impactChunkMaterial, impactDustMaterial;
        public Mesh impactChunkMesh;
        [Tooltip("Slow-motion lúc con thú cuối của màn ngã (đạn / tên tới đích hạ gục con cuối).")]
        public KillCam killCam;

        [Header("Camera sau lưng")]
        [Tooltip("Tâm xoay camera so với chân nhân vật: ngay trên đỉnh đầu → tia ngắm luôn đi qua trên đầu, nhân vật đứng yên giữa màn hình.")]
        public Vector3 pivotOffset = new Vector3(0f, 2.0f, 0f);
        [Tooltip("Vị trí camera so với tâm xoay, trong hệ hướng nhìn (x = 0: nhân vật ở giữa màn hình).")]
        public Vector3 shoulderOffset = new Vector3(0f, 0f, -4.0f);
        public float normalFov = 55f;
        public float scopeFov = 12f;
        [Tooltip("Cung lúc kéo dây: FOV hẹp (≈ 2.7× so với thường) + camera tiến qua đỉnh đầu (bowZoomOffset) → con mồi to, gần.")]
        public float bowFov = 20f;
        [Tooltip("Cung lúc kéo dây: vị trí camera so với tâm xoay (hệ hướng nhìn). Gần tâm xoay → nhân vật trượt khỏi đáy khung hình, " +
                 "tia ngắm vẫn qua tâm xoay nên ngắm không đổi.")]
        public Vector3 bowZoomOffset = new Vector3(0f, 0f, -0.7f);
        public float zoomTime = 0.15f;
        [Tooltip("Thời gian mở zoom cung — chậm hơn ống ngắm: camera lướt qua đầu rồi thu hẹp, như nín thở nhắm.")]
        public float bowZoomTime = 0.3f;

        [Header("Ngắm")]
        [Tooltip("Độ xoay theo quãng kéo ngón tay (độ cho mỗi 1% chiều cao màn hình), giảm theo mức zoom.")]
        public float lookSensitivity = 1.2f;
        public float yawRange = 80f;
        public float minPitch = -30f, maxPitch = 25f;
        [Tooltip("Hướng nhìn đầu ván (yaw so với hướng thợ săn, pitch) — đứng trên bệ cao thì cúi nhìn xuống giữa bãi.")]
        public Vector2 startLook;

        [Header("Lia camera ở mép (khi đang ngắm)")]
        [Tooltip("Dải sát mép trái / phải (tỉ lệ bề ngang màn hình): đang ngắm mà giữ ngón trong dải này thì camera lia tiếp về phía đó.")]
        [Range(0f, 0.3f)] public float edgePanZone = 0.14f;
        [Tooltip("Tốc độ lia lớn nhất, tính bằng số bề ngang khung nhìn mỗi giây → tự đổi theo zoom (ống ngắm FOV 12 ≈ 10°/s, cung ≈ 35°/s).")]
        public float edgePanSpeed = 1.5f;
        [Tooltip("Thời gian tăng / giảm tốc khi ngón vào / ra khỏi mép (không giật).")]
        public float edgePanRamp = 0.25f;

        [Header("Thân nhân vật")]
        [Tooltip("Thân xoay theo tâm ngắm trễ hơn camera (giây, SmoothDamp) → kéo màn hình thấy người vặn theo, lộ nghiêng.")]
        public float bodyLag = 0.22f;
        [Tooltip("Độ trễ của thân khi đang giữ nút ngắm (cung đang kéo dây) — nhỏ để vũ khí bám tâm.")]
        public float bodyLagAiming = 0.05f;
        [Tooltip("Lúc chưa ngắm: vũ khí chĩa lệch khỏi tâm (yaw sang phải +, pitch ngửa +, độ) để nhìn từ sau lưng thấy rõ.")]
        public Vector2 rifleReadyOffset = new Vector2(30f, -12f);
        public Vector2 bowReadyOffset = new Vector2(-28f, -10f);
        [Tooltip("Thời gian đưa vũ khí từ thế cầm nghỉ (lệch) về đúng tâm khi giữ nút. Nhanh quá thì đầu nòng (xa ~0.7 m) giật.")]
        public float aimBlendTime = 0.25f;
        [Tooltip("Thời gian hạ vũ khí về thế cầm nghỉ sau khi bắn / thả nút.")]
        public float readyBlendTime = 0.45f;
        [Tooltip("Ẩn nhân vật (chỉ với camera game) khi nhìn qua ống ngắm.")]
        public bool hideHunterInScope = true;

        [Header("Bắn")]
        public float maxRange = 300f;
        [Tooltip("Tốc độ viên đạn (m/s) — chậm hơn đạn thật để thấy đạn bay trong ống ngắm (50 m ≈ 0.28 s).")]
        public float bulletSpeed = 360f;
        public LayerMask hitMask = ~0;
        public float rifleCooldown = 0.8f;
        public float bowCooldown = 0.5f;
        public float bowDrawTime = 0.45f;
        [Range(0f, 1f)] public float minDrawToShoot = 0.35f;
        public float arrowSpeedMin = 60f, arrowSpeedMax = 160f;
        [Header("Giật súng")]
        [Tooltip("Độ ngửa camera khi bắn lúc chưa mở ống ngắm (bắn nhanh khi zoom chưa xong).")]
        public float recoilKick = 4f;
        [Tooltip("Độ ngửa camera khi bắn trong ống ngắm (FOV 12: vòng kính bán kính ≈ 3°) — thấy rõ cảnh nảy lên " +
                 "nhưng mục tiêu không văng khỏi vòng kính.")]
        public float scopeRecoilKick = 1.2f;
        [Tooltip("Giật ngang (tỉ lệ độ ngửa), đổi bên xen kẽ mỗi phát.")]
        [Range(0f, 0.5f)] public float recoilSideways = 0.2f;
        [Tooltip("Thời gian nảy lên (ease-out).")]
        public float recoilRiseTime = 0.05f;
        [Tooltip("Thời gian hồi về đúng tâm ngắm ban đầu (smootherstep: dừng êm, không giật).")]
        public float recoilReturnTime = 0.3f;

        [Header("Theo dõi phát bắn")]
        [Tooltip("Đạn / tên tới đích rồi vẫn giữ ống ngắm thêm chừng này giây để thấy kết quả, sau đó mới bỏ ngắm.")]
        public float scopeLinger = 0.35f;
        [Tooltip("Giữ ống ngắm sau phát bắn tối đa chừng này giây (mục tiêu quá xa).")]
        public float maxFollowTime = 1.5f;
        [Tooltip("Súng: thả ngón khi còn ≤ chừng này giây nữa mới lên đạn xong → bắn ngay khi sẵn sàng (không mất lượt).")]
        public float fireBuffer = 0.3f;

        [Header("Băng đạn")]
        [Tooltip("Số viên mỗi băng (súng) / số tên lấy sẵn trên tay (cung); bắn hết thì nạp lại.")]
        public int rifleMagazine = 5;
        public int bowMagazine = 3;
        public float rifleReloadTime = 1.6f;
        public float bowReloadTime = 1.2f;

        [Header("Trận đấu")]
        [Tooltip("Lấy mục tiêu, số đạn, bẫy từ HuntLevels (màn hiện tại). Tắt = dùng killGoal / ammoTotal bên dưới.")]
        public bool useLevels = true;
        [Tooltip("Số thú phải hạ để thắng. 0 = đếm số BeastTarget có sẵn trong scene lúc bắt đầu (scene thú tạm).")]
        public int killGoal = 0;
        [Tooltip("Tổng số đạn / tên của trận (cả băng đầu). 0 = không giới hạn.")]
        public int ammoTotal = 0;
        [Tooltip("Hết đạn: chờ chừng này giây không còn gì đang bay / đang rơi rồi mới tính thua.")]
        public float outOfAmmoDelay = 1.0f;
        [Tooltip("Thắng / thua: chờ chừng này giây rồi mới hiện bảng kết quả.")]
        public float resultDelay = 0.6f;
        [Tooltip("Kill cam kiểu Scope vừa xong: chờ chừng này giây rồi hiện bảng kết quả — 0 = hiện ngay, cùng lúc ống ngắm thu lại.")]
        public float resultDelayAfterKillCam = 0f;
        [Tooltip("Kill cam kiểu Scope xong: thời gian thu ống ngắm / zoom cung (FOV mở rộng, camera về sau lưng) — chậm hơn lúc thường " +
                 "để thấy rõ cảnh lùi ra trong lúc LEVEL N / COMPLETED hiện.")]
        public float outroTime = 0.8f;
        [Tooltip("Bẫy khúc gỗ có sẵn trong scene; màn dùng ít hơn thì ẩn bớt.")]
        public LogTrap[] traps;
        [Tooltip("Bán kính (m) quanh điểm đạn / mũi tên rơi: thú trong vùng này giật mình bỏ chạy.")]
        public float bulletImpactNoise = 14f, arrowImpactNoise = 7f;
        [Tooltip("Tiếng nổ súng nghe được trong bán kính này quanh thợ săn (0 = tắt; thú thường ở xa hơn 25 m).")]
        public float muzzleNoise = 0f;

        [Header("UI")]
        public GameObject crosshair;
        public GameObject scopeOverlay;
        public CanvasGroup hitMarker;
        public Text killText;

        enum State { Ready, Cooldown }   // vũ khí: sẵn sàng / đang lên đạn, lắp tên, nạp băng
        State state;
        const int ScriptPointer = -100;  // "ngón" của code (recorder, test) — không trùng id chuột (−1…−3) / cảm ứng (≥ 0)
        bool held;                       // đang giữ ngón để ngắm (nút bắn, hoặc chạm màn hình khi đang theo dõi phát bắn)
        int holdId;                      // pointerId của ngón đang giữ
        bool queued;                     // đã thả ngón khi súng sắp lên đạn xong → bắn ngay khi sẵn sàng
        bool following;                  // vừa bắn: giữ ống ngắm tới khi đạn / tên tới đích
        int shotId;
        float followAge, landedAge = -1f;
        Vector2 recoilAmp;               // (yaw, pitch) lúc giật cao nhất
        float recoilAge = -1f;           // giây từ lúc bắn, −1 = không giật
        ScopeOverlayUI scopeUI;
        float yaw, pitch, baseYaw;
        float zoom;          // 0 → 1
        float cooldown;
        int kills, total;
        Vector3 aimPoint;
        float bodyAimDist = -1f;   // khoảng cách điểm ngắm cho thân (làm mượt, tránh giật khi tâm lướt qua mép vật)
        Vector2 bodyLook, bodyLookVel;   // hướng nhìn của thân (trễ hơn camera)
        float ready = 1f;                // 1 = thế cầm nghỉ (vũ khí lệch), 0 = ngắm đúng tâm
        int ammo = -1;                   // −1 = chưa biết vũ khí (đầy băng khi đã cầm)
        float cooldownTotal = 1f;        // độ dài lần chờ hiện tại (giữa 2 phát hoặc nạp băng)
        bool reloading;
        Vector2? holdPointer;            // vị trí ngón đang giữ nút bắn (pixel màn hình)
        float edgePan;                   // −1 … 1: đang lia trái / phải (đã làm mượt)
        Renderer[] hidden;               // renderer của nhân vật đang tắt cho camera game (ống ngắm)
        int reserve = -1;                // đạn / tên còn lại ngoài băng (−1 = không giới hạn)
        bool ammoReady;                  // đã chia đạn vào băng đầu (cần biết vũ khí)
        enum Result { Playing, Won, Lost }
        Result result;
        float resultAge, quietTime;
        string loseReason = "";
        int shotsFired, shotsHit;
        int shotsInFlight;               // đạn / tên có mục tiêu lúc bắn, chưa tới đích
        bool bossKilled;
        LevelDef level;
        bool outro;                      // kill cam kiểu Scope vừa xong: đang thu ống ngắm chậm (outroTime)
        bool wasAimView;                 // frame trước ống ngắm đang mở (âm mở ống ngắm chỉ phát lúc bắt đầu mở)
        SfxHandle reloadSfx;             // tiếng nạp đạn đang phát (dừng khi hết ván)
        bool afterKillCam;               // kết quả đến sau kill cam kiểu Scope → hiện ngay (resultDelayAfterKillCam)

        public float Yaw => yaw;
        public float Pitch => pitch;
        public Vector2 StartLook => new Vector2(Mathf.Clamp(startLook.x, -yawRange, yawRange), Mathf.Clamp(startLook.y, minPitch, maxPitch));
        /// <summary>Đang giữ ngón để ngắm (súng: nhìn qua ống ngắm; cung: kéo dây khi đã lắp tên).</summary>
        public bool IsAiming => held;
        /// <summary>Ống ngắm / zoom đang mở: đang giữ, hoặc vừa bắn và đang chờ đạn / tên tới đích.</summary>
        public bool InAimView => held || queued || following;
        /// <summary>Vừa bắn, đang giữ ống ngắm chờ đạn / tên tới đích (chạm màn hình lúc này = thêm 1 lượt giữ).</summary>
        public bool FollowingShot => following;
        public bool IsBow => Type == WeaponType.Bow;
        public int MagazineSize => IsBow ? bowMagazine : rifleMagazine;
        /// <summary>Số viên / số tên còn lại trong băng.</summary>
        public int Ammo => ammo < 0 ? MagazineSize : ammo;
        /// <summary>Đang nạp băng mới (đã bắn hết) — CooldownProgress là tiến độ nạp.</summary>
        public bool Reloading => state == State.Cooldown && reloading;
        /// <summary>Mức mở ống ngắm / zoom 0 → 1 (đã làm mượt).</summary>
        public float ZoomAmount => zoom * zoom * (3f - 2f * zoom);
        /// <summary>Lia ở mép: −1 … 1 (âm = sang trái), 0 = không lia.</summary>
        public float EdgePan => edgePan;
        /// <summary>Độ lệch camera do giật lúc này (yaw, pitch — độ); không đổi hướng ngắm thật, hồi về 0.</summary>
        public Vector2 RecoilOffset => recoilAmp * RecoilCurve(recoilAge);
        public int Kills => kills;
        public int KillGoal => total;
        /// <summary>Số thú hạ để hiện trên HUD: màn có trùm thì chưa hạ trùm chưa đủ.</summary>
        public int DisplayKills => level != null && level.HasBoss && !bossKilled ? Mathf.Min(kills, total - 1) : Mathf.Min(kills, total);
        /// <summary>Đã thắng hoặc thua: ngừng nhận lượt bắn, ngừng thả thú.</summary>
        public bool GameOver => result != Result.Playing;
        public bool Won => result == Result.Won;
        public bool Lost => result == Result.Lost;
        public string LoseReason => loseReason;
        /// <summary>Hiện bảng kết quả (sau kill cam + resultDelay).</summary>
        public bool ResultShown => result != Result.Playing && !KillCamActive &&
                                   resultAge >= (afterKillCam ? resultDelayAfterKillCam : resultDelay);
        public bool KillCamActive => killCam != null && killCam.Active;
        /// <summary>Kill cam kiểu Cinematic đang tự đặt camera (kiểu Scope: camera vẫn là ống ngắm của người chơi).</summary>
        public bool KillCamCamera => killCam != null && killCam.ControlsCamera;
        public LevelDef Level => level;
        /// <summary>Màn đang chơi (đếm từ 0) — chốt lúc vào scene (thắng thì HuntLevels đã trỏ sang màn sau).</summary>
        public int LevelIndex { get; private set; }
        public int LevelNumber => LevelIndex + 1;
        /// <summary>
        /// Đã vào trận (sảnh kiểu Johnny Trigger: scene mở ra ở trạng thái sảnh — thẻ LEVEL N, nút WEAPONS — giữ nút bắn lần đầu là
        /// bắt đầu luôn, vào thẳng ống ngắm). Trước đó: chưa thả thú săn mồi, đổi vũ khí được (<see cref="SetWeapon"/>).
        /// </summary>
        public bool Started { get; private set; }
        public event System.Action RoundStarted;
        /// <summary>Đang vuốt màn hình để xoay tầm nhìn (AimPad, không phải ngón giữ ngắm) — nút bắn hiện vòng mờ có 4 mũi tên.</summary>
        public bool Swiping { get; set; }
        /// <summary>Tổng số đạn / tên còn lại (băng + dự trữ), −1 = không giới hạn.</summary>
        public int AmmoLeft => reserve < 0 ? -1 : Ammo + reserve;
        public bool OutOfAmmo => reserve == 0 && Ammo <= 0 && !Reloading;
        public int ShotsFired => shotsFired;
        /// <summary>Phát trượt: không trúng thú / dây bẫy.</summary>
        public int Misses => Mathf.Max(0, shotsFired - shotsHit);
        /// <summary>Sao khi thắng: không trượt phát nào = 3, trượt ≤ 2 = 2, còn lại 1.</summary>
        public int Stars => Misses == 0 ? 3 : Misses <= 2 ? 2 : 1;
        /// <summary>0 → 1 trong lúc chờ phát kế tiếp (nạp đạn / lắp tên); 1 = sẵn sàng bắn.</summary>
        public float CooldownProgress => state != State.Cooldown ? 1f : Mathf.Clamp01(1f - cooldown / cooldownTotal);
        public Vector3 AimPoint => aimPoint;
        /// <summary>Vật nằm dưới tâm ngắm frame này (null = trời / quá tầm) và khoảng cách tới nó (m, −1 = không có).</summary>
        public Collider AimCollider { get; private set; }
        public float AimDistance { get; private set; } = -1f;
        /// <summary>Cung: mức kéo dây 0 → 1; dây vừa bật về (mũi tên đã bay, tay chưa lắp tên mới).</summary>
        public float BowDraw => weapons != null ? weapons.bowDraw : 0f;
        public bool StringReleased => weapons != null && weapons.stringReleased;
        /// <summary>0 = vũ khí ở thế cầm nghỉ (cố ý chĩa lệch), 1 = chĩa đúng tâm ngắm.</summary>
        public float AimBlend => 1f - ready;
        WeaponType Type => weapons.Current != null ? weapons.Current.type : WeaponType.None;

        void Awake()
        {
            var def = Loadout.CurrentDef;
            var type = def != null ? def.Kind : Loadout.Current;
#if UNITY_EDITOR
            if (editorTestWeapon != WeaponType.None && !Loadout.HasOverride)
            {
                type = editorTestWeapon;
                var cat = WeaponCatalog.Instance;
                def = cat != null ? cat.FindKind(type) : null;
            }
#endif
            if (def != null && def.prefab != null)
            {
                weapons.startWeapon = def.prefab;   // trước WeaponHandler.Start
                ApplyWeaponStats(def);
            }
            else
            {
                var sel = type == WeaponType.Bow ? bowPrefab : riflePrefab;
                if (sel != null) weapons.startWeapon = sel;
            }
            baseYaw = hunter.transform.eulerAngles.y;
            SetLook(startLook.x, startLook.y);
            if (scopeOverlay != null) scopeUI = scopeOverlay.GetComponent<ScopeOverlayUI>();
            ImpactFx.Configure(impactChunkMaterial, impactDustMaterial, impactChunkMesh, cam);
            Time.timeScale = 1f;   // vào lại scene giữa kill cam
            PlaceCamera();   // ngay từ Awake: AnimalSpawner.Start (chạy trước Start này) kiểm tra chỗ thả thú khuất từ camera này
            LevelIndex = HuntLevels.Index;
            if (useLevels)
            {
                level = HuntLevels.Get(LevelIndex);
                killGoal = level.killGoal;
                ammoTotal = level.ammo;
                if (traps != null)
                    for (int i = 0; i < traps.Length; i++)
                        if (traps[i] != null) traps[i].gameObject.SetActive(i < level.traps);
            }
            total = killGoal > 0 ? killGoal : FindObjectsByType<BeastTarget>().Length;
            BeastTarget.AnyKilled += OnKilled;
            BeastTarget.AnyHit += OnHit;
        }

        /// <summary>Vũ khí đang dùng (null = chưa có WeaponCatalog, dùng riflePrefab / bowPrefab + số trong Inspector).</summary>
        public WeaponDef WeaponDef { get; private set; }
        /// <summary>Sát thương mỗi phát trúng thân (WeaponDef.power).</summary>
        public int ShotPower { get; private set; } = 1;

        /// <summary>Rời sảnh, vào trận (giữ nút bắn lần đầu; HuntRecorder gọi thẳng lúc quay kiểm tra).</summary>
        public void StartRound()
        {
            if (Started) return;
            Started = true;
            RoundStarted?.Invoke();
        }

        /// <summary>
        /// Đổi vũ khí ở sảnh (màn WEAPONS): lưu lựa chọn, hai tay trượt sang vũ khí mới, chép chỉ số, nạp đầy băng đầu.
        /// Đã vào trận thì không đổi (trong trận không đổi vũ khí).
        /// </summary>
        public bool SetWeapon(WeaponDef def)
        {
            if (Started || def == null || def.prefab == null) return false;
            Loadout.SelectedId = def.id;
            if (WeaponDef == def && weapons.Current != null) return true;
            weapons.Equip(def.prefab);
            weapons.bowDraw = 0f;
            weapons.stringReleased = false;
            ApplyWeaponStats(def);
            ammo = -1;
            reserve = -1;
            ammoReady = false;   // Update chia lại băng đầu theo vũ khí mới
            reloading = false;
            state = State.Ready;
            cooldown = 0f;
            return true;
        }

        /// <summary>Chép chỉ số của vũ khí đã chọn vào các thông số bắn theo loại (súng / cung).</summary>
        void ApplyWeaponStats(WeaponDef def)
        {
            WeaponDef = def;
            ShotPower = Mathf.Max(1, def.power);
            if (def.Kind == WeaponType.Bow)
            {
                bowMagazine = def.magazine;
                bowReloadTime = def.reloadTime;
                bowCooldown = def.cooldown;
                bowFov = def.zoomFov;
                arrowSpeedMax = def.projectileSpeed;
            }
            else
            {
                rifleMagazine = def.magazine;
                rifleReloadTime = def.reloadTime;
                rifleCooldown = def.cooldown;
                scopeFov = def.zoomFov;
                bulletSpeed = def.projectileSpeed;
                scopeRecoilKick = def.recoil;
            }
        }

        void OnDestroy()
        {
            BeastTarget.AnyKilled -= OnKilled;
            BeastTarget.AnyHit -= OnHit;
        }

        /// <summary>Vị trí camera khi tầm nhìn ở góc (yaw, pitch) — dùng để kiểm tra chỗ nấp của thú có khuất không.</summary>
        public Vector3 EyeFor(Vector2 look) => EyeFor(look, shoulderOffset);

        Vector3 EyeFor(Vector2 look, Vector3 offset) =>
            hunter.transform.position + pivotOffset + Quaternion.Euler(-look.y, baseYaw + look.x, 0f) * offset;

        /// <summary>Vị trí camera so với tâm xoay lúc này: cung đang zoom thì tiến dần từ sau lưng tới qua đỉnh đầu.</summary>
        Vector3 CamOffset => IsBow ? Vector3.Lerp(shoulderOffset, bowZoomOffset, BowDolly) : shoulderOffset;

        /// <summary>Mức tiến camera cung 0 → 1: xong ở 2/3 thời gian zoom (FOV thu hẹp sau) → đầu nhân vật trượt khỏi
        /// khung hình sớm, không choán nửa dưới màn hình lúc camera lướt qua; smoothstep nên không giật ở hai đầu.</summary>
        float BowDolly
        {
            get
            {
                float d = Mathf.Clamp01(zoom * 1.5f);
                return d * d * (3f - 2f * d);
            }
        }

        void Start()
        {
            weapons.bowDraw = 0f;
            if (hitMarker != null) hitMarker.alpha = 0f;
            UpdateKillText();
            SetLook(startLook.x, startLook.y);
            PlaceCamera();
            bodyLook = new Vector2(yaw, pitch);
        }

        void OnEnable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += OnBeginCamera;

        void OnDisable()
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            ShowHunter();
        }

        /// <summary>Ống ngắm: tắt nhân vật chỉ khi camera game vẽ (camera khác — vd. camera quay kiểm tra — vẫn thấy).</summary>
        void OnBeginCamera(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c)
        {
            // kill cam: camera đặt cạnh con thú — nhân vật ở xa, ẩn cho chắc (camera lượn có thể đi ngang bệ)
            bool hide = c == cam && ((hideHunterInScope && Type != WeaponType.Bow && zoom > 0.6f) || KillCamCamera);
            if (hide && hidden == null)
            {
                hidden = System.Array.FindAll(hunter.GetComponentsInChildren<Renderer>(), r => r.enabled);
                foreach (var r in hidden) r.enabled = false;
            }
            else if (!hide) ShowHunter();
        }

        void ShowHunter()
        {
            if (hidden == null) return;
            foreach (var r in hidden) if (r != null) r.enabled = true;
            hidden = null;
        }

        // ------------------------------------------------------------ Input (AimPad, FireButton, test)
        public void AddLook(Vector2 pixels)
        {
            float k = lookSensitivity * 100f / Mathf.Max(Screen.height, 1) * (cam.fieldOfView / normalFov);
            SetLook(yaw + pixels.x * k, pitch + pixels.y * k);
        }

        /// <summary>Vị trí ngón đang giữ nút bắn (pixel màn hình), null = đã nhấc ngón.</summary>
        public void SetHoldPointer(Vector2? screenPos) => holdPointer = screenPos;

        public void SetLook(float newYaw, float newPitch)
        {
            yaw = Mathf.Clamp(newYaw, -yawRange, yawRange);
            pitch = Mathf.Clamp(newPitch, minPitch, maxPitch);
        }

        /// <summary>Góc (yaw, pitch) để tâm màn hình nằm đúng điểm p (camera quay quanh vai nên giải lặp).</summary>
        public Vector2 SolveLook(Vector3 p)
        {
            float y = yaw, pt = pitch;
            for (int i = 0; i < 6; i++)
            {
                var rot = Quaternion.Euler(-pt, baseYaw + y, 0f);
                var camPos = hunter.transform.position + pivotOffset + rot * shoulderOffset;
                var d = (p - camPos).normalized;
                y = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg - baseYaw;
                pt = Mathf.Asin(d.y) * Mathf.Rad2Deg;
            }
            return new Vector2(Mathf.DeltaAngle(0f, y), pt);
        }

        /// <summary>Bắt đầu giữ để ngắm (nút bắn). Được cả khi súng đang lên đạn / nạp: ống ngắm mở, thả lúc sẵn sàng thì bắn.</summary>
        public bool BeginAim() => BeginAim(ScriptPointer);

        public bool BeginAim(int pointerId)
        {
            if (held || weapons.Current == null || KillCamActive || GameOver || OutOfAmmo) return false;
            if (!Started) StartRound();   // sảnh: giữ nút bắn lần đầu = vào trận
            held = true;
            holdId = pointerId;
            queued = false;
            return true;
        }

        /// <summary>Chạm màn hình ngoài nút bắn: chỉ thành lượt giữ khi ống ngắm còn mở sau phát vừa bắn
        /// (lúc thường, chạm + kéo chỉ để xoay tầm nhìn).</summary>
        public bool BeginHoldAnywhere(int pointerId) => (following || queued || zoom > 0.5f) && BeginAim(pointerId);

        public bool IsHolding(int pointerId) => held && holdId == pointerId;

        /// <summary>Nhấc ngón đang giữ = bắn, ở bất kỳ đâu (kể cả trên nút huỷ — muốn huỷ phải chạm nút X bằng ngón khác).</summary>
        public void EndHold(int pointerId)
        {
            if (IsHolding(pointerId)) ReleaseFire();
        }

        /// <summary>Thả ngón = bắn (nếu vũ khí sẵn sàng).</summary>
        public void ReleaseFire()
        {
            if (!held) return;
            held = false;
            holdPointer = null;
            bool bow = IsBow;
            if (Ammo <= 0 && !Reloading) return;   // hết sạch đạn
            if (state == State.Ready)
            {
                if (bow && weapons.bowDraw < minDrawToShoot) return;   // kéo dây chưa đủ → không bắn
                Fire();
            }
            else if (!bow && cooldown <= fireBuffer) queued = true;   // súng sắp lên đạn xong → bắn ngay khi sẵn sàng
            // còn lâu mới lên đạn / nạp xong: thả ngón là thôi (ống ngắm đóng khi hết theo dõi phát trước)
        }

        void Fire()
        {
            bool bow = IsBow;
            int id = ++shotId;
            following = true;
            followAge = 0f;
            landedAge = -1f;
            shotsFired++;
            if (bow) FireArrow(id); else FireBullet(id);
            ammo = Ammo - 1;
            reloading = ammo <= 0 && reserve != 0;   // hết dự trữ: không nạp nữa
            cooldownTotal = reloading ? (bow ? bowReloadTime : rifleReloadTime) : (bow ? bowCooldown : rifleCooldown);
            cooldown = cooldownTotal;
            state = State.Cooldown;
            if (reloading && !bow) reloadSfx = Sfx.PlayFitted(SoundId.Reload, cooldownTotal);   // tiếng "cạch" lên đạn đúng lúc nạp xong
        }

        /// <summary>Đạn / tên của phát <paramref name="id"/> đã tới đích (hoặc không có gì để chờ).</summary>
        void OnShotLanded(int id)
        {
            if (id == shotId && landedAge < 0f) landedAge = 0f;
        }

        /// <summary>Kill cam xong. Kiểu Scope: thu ống ngắm chậm (outroTime) — bảng kết quả hiện cùng lúc. Kiểu Cinematic:
        /// về ngay camera sau lưng, ống ngắm đóng.</summary>
        public void OnKillCamEnd()
        {
            following = false;
            landedAge = -1f;
            if (killCam != null && killCam.style == KillCam.Style.Scope)
            {
                outro = true;
                if (GameOver) { afterKillCam = true; resultAge = 0f; }
                return;
            }
            zoom = 0f;
            recoilAge = -1f;
            PlaceCamera();
            cam.fieldOfView = normalFov;
        }

        /// <summary>Thôi ngắm, không bắn (nút huỷ) — đóng luôn ống ngắm dù đạn chưa tới.</summary>
        public void CancelAim()
        {
            held = false;
            holdPointer = null;
            queued = false;
            following = false;
        }

        // ------------------------------------------------------------ Vòng lặp
        void Update()
        {
            float dt = Time.deltaTime;
            if (!ammoReady && weapons.Current != null)   // băng đầu: lấy từ tổng số đạn của màn
            {
                ammoReady = true;
                if (ammoTotal > 0)
                {
                    ammo = Mathf.Min(MagazineSize, ammoTotal);
                    reserve = ammoTotal - ammo;
                }
            }
            if (state == State.Cooldown && (cooldown -= dt) <= 0f)
            {
                state = State.Ready;
                if (reloading)
                {
                    ammo = reserve < 0 ? MagazineSize : Mathf.Min(MagazineSize, reserve);
                    if (reserve > 0) reserve -= ammo;
                    reloading = false;
                }
                weapons.stringReleased = false;   // tay đã về chỗ dây → đặt tên mới
                if (weapons.NockedArrow != null) weapons.NockedArrow.gameObject.SetActive(Ammo > 0);   // hết tên: tay không
                if (queued) { queued = false; Fire(); }   // đã thả ngón lúc sắp lên đạn xong
            }
            if (following)
            {
                followAge += dt;
                if (landedAge >= 0f && !LogTrap.AnyFalling) landedAge += dt;   // bắn đứt dây bẫy: giữ ống ngắm tới khi gỗ đập xuống
                if (landedAge >= scopeLinger || (followAge >= maxFollowTime && !LogTrap.AnyFalling)) following = false;
            }
            UpdateResult(dt);
            if (GameOver && reloadSfx.source != null) { reloadSfx.Stop(); reloadSfx = default; }   // hết ván: thôi nạp đạn
            if (KillCamCamera) return;   // kill cam Cinematic điều khiển camera; thân / vũ khí giữ nguyên tư thế ngắm

            // ống ngắm mở: đang giữ, đang theo dõi phát vừa bắn, hoặc kill cam kiểu Scope (thú cuối ngã ngay trong ống ngắm)
            bool aiming = InAimView || KillCamActive;
            bool bow = Type == WeaponType.Bow;
            if (aiming) outro = false;
            if (aiming && !wasAimView && !bow && zoom < 0.5f) Sfx.Play(SoundId.ScopeZoomIn);   // súng: bắt đầu mở ống ngắm
            wasAimView = aiming;
            zoom = Mathf.MoveTowards(zoom, aiming ? 1f : 0f, dt / (outro ? outroTime : bow ? bowZoomTime : zoomTime));
            if (zoom <= 0f) outro = false;
            float z = zoom * zoom * (3f - 2f * zoom);
            cam.fieldOfView = Mathf.Lerp(normalFov, bow ? bowFov : scopeFov, z);
            if (bow)
            {
                // Giữ khi đã lắp tên: kéo dây. Thả nút chưa bắn: nhả dây nhanh. Vừa bắn: tay giữ chỗ cũ chốc lát rồi
                // đưa về dây (giữ ngón trong lúc này thì lắp xong tên mới kéo).
                bool drawing = held && state == State.Ready;
                float target = drawing ? 1f : 0f;
                float time = drawing ? bowDrawTime : state == State.Cooldown ? bowCooldown * 0.6f : 0.12f;
                bool hold = state == State.Cooldown && cooldownTotal - cooldown < bowCooldown * 0.25f;
                if (!hold) weapons.bowDraw = Mathf.MoveTowards(weapons.bowDraw, target, dt / time);
            }

            UpdateEdgePan(held, dt);
            if (recoilAge >= 0f && (recoilAge += dt) >= recoilRiseTime + recoilReturnTime) recoilAge = -1f;
            if (scopeUI != null) scopeUI.punch = RecoilCurve(recoilAge);
            if (hitMarker != null) hitMarker.alpha = Mathf.MoveTowards(hitMarker.alpha, 0f, dt * 2.5f);

            PlaceCamera();
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            bool onTarget = Physics.Raycast(ray, out var hit, maxRange, hitMask, QueryTriggerInteraction.Ignore);
            float dist = onTarget ? hit.distance : maxRange;
            aimPoint = ray.GetPoint(dist);
            AimCollider = onTarget ? hit.collider : null;
            AimDistance = onTarget ? hit.distance : -1f;
            // Vũ khí chĩa hội tụ vào điểm ngắm; khi tâm lướt qua mép cây/đá, khoảng cách nhảy (25 m ↔ 300 m)
            // làm nòng lệch 1–2° trong 1 frame → làm mượt khoảng cách cho phần xoay thân (đạn vẫn theo tia chính xác).
            bodyAimDist = bodyAimDist < 0f ? dist : Mathf.Lerp(bodyAimDist, dist, 1f - Mathf.Exp(-dt * 10f));
            // Thân bám theo hướng nhìn trễ hơn camera; điểm ngắm của thân = điểm trên tia camera "ảo" theo hướng trễ đó
            float lag = aiming ? bodyLagAiming : bodyLag;
            bodyLook.x = Mathf.SmoothDamp(bodyLook.x, yaw, ref bodyLookVel.x, lag);
            bodyLook.y = Mathf.SmoothDamp(bodyLook.y, pitch, ref bodyLookVel.y, lag);
            var bodyRot = Quaternion.Euler(-bodyLook.y, baseYaw + bodyLook.x, 0f);
            // (camera cung tiến qua đầu: điểm ngắm tính từ vị trí camera thật — khoảng cách đo từ đó)
            hunter.SetAimPoint(EyeFor(bodyLook, CamOffset) + bodyRot * Vector3.forward * bodyAimDist);
            ready = Mathf.MoveTowards(ready, aiming ? 0f : 1f, dt / (aiming ? aimBlendTime : readyBlendTime));
            float r = ready * ready * ready * (ready * (ready * 6f - 15f) + 10f);   // smootherstep: gia tốc 0 ở hai đầu → không giật
            hunter.aimOffset = (bow ? bowReadyOffset : rifleReadyOffset) * r;

            bool scoped = !bow && z > 0.6f && (!GameOver || KillCamActive);   // hết ván: vòng kính đã mờ theo HUD, không hiện lại
            if (scopeOverlay != null && scopeOverlay.activeSelf != scoped) scopeOverlay.SetActive(scoped);
            if (crosshair != null && crosshair.activeSelf == scoped) crosshair.SetActive(!scoped);
            // cung: khung ngắm riêng (BowSightUI) hiện theo mức zoom, tâm ngắm thường mờ dần
        }

        /// <summary>Thắng / thua: hết đạn (chờ mọi thứ đang bay / rơi xong), đếm giờ hiện bảng kết quả.</summary>
        void UpdateResult(float dt)
        {
            if (result == Result.Playing)
            {
                bool busy = following || queued || held || KillCamActive || LogTrap.AnyFalling || shotsInFlight > 0;
                quietTime = OutOfAmmo && !busy ? quietTime + dt : 0f;
                if (quietTime >= outOfAmmoDelay) Lose(IsBow ? "NO ARROWS LEFT!" : "NO BULLETS LEFT!");
            }
            else if (!KillCamActive) resultAge += dt;
        }

        void Win()
        {
            if (result != Result.Playing) return;
            result = Result.Won;
            resultAge = 0f;
            CancelAim();
            if (useLevels && !HuntLevels.IsTestRun)
            {
                LevelProgress.RecordWin(LevelIndex, Stars);   // sao tốt nhất, mở màn kế
                HuntLevels.GoTo(LevelIndex + 1);              // tắt game lúc này thì lần sau sảnh đã là màn kế tiếp
            }
        }

        void Lose(string reason)
        {
            if (result != Result.Playing) return;
            result = Result.Lost;
            loseReason = reason;
            resultAge = 0f;
            CancelAim();
        }

        /// <summary>Đang ngắm + ngón giữ trong dải mép: lia yaw về phía đó, càng sát mép càng nhanh (tối đa ở 60% bề rộng dải).</summary>
        void UpdateEdgePan(bool aiming, float dt)
        {
            float want = 0f;
            if (aiming && holdPointer.HasValue && edgePanZone > 0f)
            {
                float x = holdPointer.Value.x / Mathf.Max(1, Screen.width);
                if (x < edgePanZone) want = -Mathf.Clamp01((edgePanZone - x) / (edgePanZone * 0.6f));
                else if (x > 1f - edgePanZone) want = Mathf.Clamp01((x - (1f - edgePanZone)) / (edgePanZone * 0.6f));
                if ((want < 0f && yaw <= -yawRange + 0.01f) || (want > 0f && yaw >= yawRange - 0.01f)) want = 0f;   // hết tầm quay
            }
            edgePan = Mathf.MoveTowards(edgePan, want, dt / Mathf.Max(edgePanRamp, 1e-3f));
            if (edgePan == 0f) return;
            float hFov = Camera.VerticalToHorizontalFieldOfView(cam.fieldOfView, cam.aspect);
            SetLook(yaw + edgePan * edgePanSpeed * hFov * dt, pitch);
        }

        /// <summary>Đường cong giật 0 → 1 → 0: nảy lên nhanh (ease-out) rồi hồi về êm (smootherstep), kết thúc đúng 0.</summary>
        float RecoilCurve(float age)
        {
            if (age < 0f) return 0f;
            if (age < recoilRiseTime)
            {
                float u = age / Mathf.Max(recoilRiseTime, 1e-4f);
                return 1f - (1f - u) * (1f - u);
            }
            float v = (age - recoilRiseTime) / Mathf.Max(recoilReturnTime, 1e-4f);
            if (v >= 1f) return 0f;
            return 1f - v * v * v * (v * (v * 6f - 15f) + 10f);
        }

        void PlaceCamera()
        {
            var r = RecoilOffset;   // giật chỉ lệch camera tạm thời: yaw / pitch ngắm thật giữ nguyên → hồi đúng tâm cũ
            if (killCam != null) r += killCam.Shake;   // bẫy gỗ đập xuống trong kill cam kiểu Scope
            var rot = Quaternion.Euler(-(pitch + r.y), baseYaw + yaw + r.x, 0f);
            cam.transform.SetPositionAndRotation(hunter.transform.position + pivotOffset + rot * CamOffset, rot);
        }

        // ------------------------------------------------------------ Bắn
        /// <summary>
        /// Tia tâm ngắm lúc bắn + khoảng cách tới vật nó chạm (không chạm gì = maxRange). Đạn / tên bay thẳng dọc tia này
        /// (<see cref="ShotPath"/>): trúng gì xét lúc tới, theo chỗ con thú đứng lúc đó.
        /// </summary>
        Ray AimRay(out float aimDist, out bool hasHit)
        {
            Physics.SyncTransforms();   // collider gắn xương thú: cập nhật theo pose animation mới nhất trước khi bắn tia
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            hasHit = Physics.Raycast(ray, out var hit, maxRange, hitMask, QueryTriggerInteraction.Ignore);
            aimDist = hasHit ? hit.distance : maxRange;
            return ray;
        }

        /// <summary>Callback "tới đích" của projectile; phát có mục tiêu lúc bắn được đếm là đang bay (chưa tính thua hết đạn).</summary>
        System.Action Landing(int id, bool counted)
        {
            if (counted) shotsInFlight++;
            bool done = false;
            return () =>
            {
                if (done) return;
                done = true;
                if (counted) shotsInFlight--;
                OnShotLanded(id);
            };
        }

        void FireBullet(int id)
        {
            var ray = AimRay(out float aimDist, out bool hasHit);
            var danger = hunter.transform.position;
            // Đạn bay thẳng dọc đường ngắm; tới đâu xét trúng tới đó (thú đã đi khỏi thì trượt) + tiếng động (thú gần đó bỏ chạy)
            var bullet = BulletProjectile.Spawn(tracerMaterial, cam, ray, aimDist, hunter.ShotOrigin, maxRange, hitMask, bulletSpeed,
                                                bulletImpactNoise, danger, Landing(id, hasHit));
            bullet.judge = Judge;
            bullet.cine = killCam;
            bullet.power = ShotPower;
            if (!hasHit) OnShotLanded(id);   // bắn lên trời: không có gì để chờ
            ShotNoise.Emit(danger, muzzleNoise, danger);
            Tracer.SpawnFlash(tracerMaterial, hunter.ShotOrigin, ray.direction);
            Sfx.Play(SoundId.GunShot);
            float kick = Mathf.Lerp(recoilKick, scopeRecoilKick, ZoomAmount);   // trong ống ngắm nhẹ hơn → vẫn thấy mục tiêu
            recoilAmp = new Vector2(kick * recoilSideways * (id % 2 == 0 ? 1f : -1f), kick);
            recoilAge = 0f;
        }

        void FireArrow(int id)
        {
            var nocked = weapons.NockedArrow;
            if (nocked == null || weapons.arrowPrefab == null) { OnShotLanded(id); return; }
            var ray = AimRay(out float aimDist, out bool hasHit);
            var go = Instantiate(weapons.arrowPrefab);
            var arrow = go.AddComponent<ArrowProjectile>();
            arrow.impactNoise = arrowImpactNoise;
            arrow.danger = hunter.transform.position;
            arrow.landed = Landing(id, hasHit);
            arrow.judge = Judge;
            arrow.cine = killCam;
            arrow.power = ShotPower;
            arrow.trailMaterial = tracerMaterial;   // vệt gió sau tên (cùng material vệt đạn, màu trắng ngà)
            arrow.viewCam = cam;
            if (!hasHit) OnShotLanded(id);
            arrow.Launch(ray, aimDist, nocked.position, ArrowSpeed, maxRange, hitMask);
            nocked.gameObject.SetActive(false);
            weapons.stringReleased = true;   // dây bật về ngay, tay phải ở lại rồi đưa về sau
            Sfx.Play(SoundId.BowShot);
        }

        /// <summary>Tốc độ mũi tên nếu thả dây lúc này (m/s, theo mức kéo).</summary>
        public float ArrowSpeed => Mathf.Lerp(arrowSpeedMin, arrowSpeedMax, weapons != null ? weapons.bowDraw : 1f);

        /// <summary>Thời gian đạn / tên (cung kéo đủ) bay từ camera tới điểm p (s) — để ngắm đón đầu thú đang chạy.</summary>
        public float FlightTime(Vector3 p) =>
            Vector3.Distance(cam.transform.position, p) / Mathf.Max(1f, IsBow ? arrowSpeedMax : bulletSpeed);

        /// <summary>
        /// Đạn / tên vừa chạm <paramref name="col"/> (gọi TRƯỚC khi tính trúng): trúng thú (không phải thú non) / dây bẫy thì tính là
        /// trúng (sao cuối màn); phát này hạ gục (thú đủ máu / trúng đầu, hoặc dây bẫy có thú bên dưới), là con cuối và kill cam
        /// được phép → true (projectile gọi KillCam.Begin ngay sau khi tính trúng).
        /// </summary>
        bool Judge(Collider col)
        {
            var beast = col != null ? col.GetComponentInParent<BeastTarget>() : null;
            var trap = beast == null && col != null ? col.GetComponentInParent<LogTrap>() : null;
            if (trap != null && !trap.IsRope(col)) trap = null;
            if ((beast != null && !beast.isProtected) || (trap != null && !trap.IsSprung)) shotsHit++;
            bool kill = beast != null ? !beast.isProtected && beast.WouldKill(col, ShotPower) : trap != null && trap.WouldKill();
            if (!kill || killCam == null) return false;
            int after = kills + (trap != null ? Mathf.Max(1, trap.Under().Count) : 1);
            bool last = after >= total && (level == null || !level.HasBoss || bossKilled || (beast != null && beast.isBoss));
            return killCam.ShouldPlay(last);
        }

        /// <summary>Kill cam bắt đầu (lúc đạn / tên trúng): thôi ngắm. Kiểu Scope: giữ nguyên ống ngắm (vòng kính mờ theo HUD).
        /// Kiểu Cinematic: đóng ống ngắm — camera giao cho KillCam.</summary>
        public void OnKillCamStart()
        {
            held = false;
            holdPointer = null;
            queued = false;
            edgePan = 0f;
            if (killCam != null && killCam.style == KillCam.Style.Scope) return;
            zoom = 0f;           // camera kill cam thấy cả nhân vật (không ẩn như trong ống ngắm)
            recoilAge = -1f;
            edgePan = 0f;
            if (scopeOverlay != null) scopeOverlay.SetActive(false);
            if (scopeUI != null) scopeUI.punch = 0f;
        }

        void OnKilled(BeastTarget t)
        {
            if (t.isProtected)
            {
                Lose(t.LastCause == BeastTarget.KillCause.Predator ? "THE BOAR GOT THE BABY!" : "THE LOG HIT A BABY!");
                return;
            }
            if (t.LastCause == BeastTarget.KillCause.Predator)   // gấu cướp mồi: thua ngay (màn Bear Thief)
            {
                Stolen++;
                Lose("THE BEAR GOT YOUR PREY!");
                return;
            }
            kills++;
            if (t.isBoss) bossKilled = true;
            UpdateKillText();
            if (kills >= total && (level == null || !level.HasBoss || bossKilled)) Win();
        }

        /// <summary>Số con bị thú săn mồi (gấu) giết mất trong màn.</summary>
        public int Stolen { get; private set; }

        void OnHit(BeastTarget t, bool killed)
        {
            if (t.LastCause == BeastTarget.KillCause.Predator) return;
            if (hitMarker != null) hitMarker.alpha = killed ? 1f : 0.6f;
            if (t.isProtected && !killed) Lose("YOU HIT A BABY!");
        }

        void UpdateKillText()
        {
            if (killText != null) killText.text = $"{kills}/{total}";
        }
    }
}

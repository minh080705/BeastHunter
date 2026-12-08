using System;
using System.Collections;
using System.Collections.Generic;
using BeastHunter.Game;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace BeastHunter.Animals
{
    public enum AnimalState { Walk, Graze, Leave, Flee, Dead, Hunt, Attack }

    /// <summary>
    /// AI con thú. AnimalSpawner đặt nó ở chỗ camera không thấy (trong rừng sau hàng bụi bìa rừng, sau cụm cây giữa bãi)
    /// rồi gọi <see cref="Begin"/>:
    ///  - Walk: đi chậm ra đồng cỏ (clip walk), dừng gặm cỏ / đứng nghỉ (Graze), đi tiếp vài chặng;
    ///  - Leave: hết chặng thì đi vào lại rừng (bãi có bìa rừng; không thì vào chỗ khuất gần) và biến mất khi đã khuất trong rừng;
    ///  - Flee: bị bắn trúng mà chưa chết, hoặc đạn rơi gần (ShotNoise) → chạy (clip run) vào rừng ra xa thợ săn rồi biến mất
    ///    (con bị thương có ghim vị trí trên HUD — người chơi còn vài giây bắn tiếp trước khi nó vào tới rừng);
    ///  - Dead: trúng đầu hoặc đủ số phát → đổ nghiêng (thú có clip chết — lợn lòi, gấu — chơi clip), nằm vài giây rồi lún xuống đất.
    ///  - Hunt / Attack (thú săn mồi, <see cref="preys"/>): lợn lòi săn thú non, gấu săn thú trưởng thành (ưu tiên con đã trúng
    ///    đạn — "cướp" con mồi của người chơi). Chạy lúp xúp tới gần rồi lao tới, con mồi thấy thì chạy; tới tầm thì vồ / húc
    ///    (clip Attack). Con bị vồ trúng bị làm chậm (chạy bằng <see cref="slowMul"/> tốc độ chạy), lần thứ
    ///    <see cref="predatorHitsToKill"/> (con đã trúng đạn: lần đầu) thì chết — BeastTarget.Kill(…, Predator). Gấu ăn xác vài giây.
    ///    Thú săn mồi không sợ tiếng súng, trúng đạn chỉ khựng lại (clip Hurt), không rời bãi.
    /// Di chuyển theo path NavMesh (bake sẵn) nhưng tự lái kiểu "đi về phía trước + xoay dần" để không trượt ngang;
    /// thân nghiêng theo dốc. Animator: float Speed (m/s) → Idle / Walk / Run (ngưỡng = tốc độ thật nên chân không trượt).
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class AnimalAI : MonoBehaviour
    {
        [Header("Tham chiếu (menu Setup Animals gán sẵn)")]
        public string species = "Animal";
        public Animator animator;
        [Tooltip("Con của gốc, chứa model + xương: nghiêng theo dốc và diễn cảnh chết.")]
        public Transform model;
        public BeastTarget target;

        [Header("Hộp bao (m, ở scale 1) — kiểm tra khuất tầm nhìn")]
        public Vector3 boxCenter = new Vector3(0f, 0.9f, 0f);
        public Vector3 boxSize = new Vector3(0.8f, 1.8f, 1.8f);
        [Tooltip("Bề ngang thân (m): điểm tựa khi đổ nghiêng lúc chết, độ nghiêng ngang theo dốc.")]
        public float bodyWidth = 0.4f;

        [Header("Di chuyển (m/s ở scale 1 — bằng ngưỡng blend trong Animator)")]
        public float walkSpeed = 1f;
        public float runSpeed = 6f;
        public float walkTurn = 90f, runTurn = 220f;     // độ/giây
        public float walkAccel = 1.2f, runAccel = 9f;    // m/s²

        [Header("Hành vi")]
        public Vector2 grazeTime = new Vector2(2.5f, 6f);
        public Vector2Int wanderLegs = new Vector2Int(2, 4);
        [Tooltip("Nhân với bán kính tiếng động của phát bắn: > 1 = nhát hơn.")]
        public float skittish = 1f;
        [Tooltip("Đang rời bãi / chạy trốn mà khuất hẳn tầm nhìn camera liên tục bao lâu (s) thì biến mất.")]
        public float vanishAfterHidden = 1.2f;
        [Tooltip("Chạy trốn quá bao lâu (s) thì biến mất khi gần khuất (chỉ còn lộ ≤ 25%).")]
        public float maxFleeTime = 20f;
        [Tooltip("Chạy trốn ít nhất bao lâu (s) mới được biến mất — người chơi còn kịp bắn thêm 2–3 phát.")]
        public float minFleeTime = 5f;
        [Tooltip("Xác nằm lại bao lâu (s) rồi lún xuống đất.")]
        public float corpseTime = 6f;
        [Tooltip("Animator có trạng thái Special (gặm cỏ, vươn vai) để chơi lúc dừng nghỉ.")]
        public bool hasSpecial;
        [Tooltip("Không bao giờ rời bãi / biến mất (Hổ Chúa): đi dạo mãi, bị bắn chỉ chạy sang chỗ khác trong tầm nhìn.")]
        public bool neverLeave;
        [Tooltip("Không tự rời bãi (đi dạo mãi), nhưng bị bắn / giật mình vẫn chạy trốn vào rừng như thường (màn dễ).")]
        public bool stayOnField;
        [Tooltip("Hệ số tốc độ lúc chạy trốn (màn dễ < 1): thân đi chậm, clip chạy vẫn phát đúng nhịp bình thường.")]
        [Range(0.1f, 1f)] public float fleeSpeedMul = 1f;

        public enum PreyKind { None, Babies, Adults }

        [Header("Thú săn mồi (lợn lòi → thú non, gấu → thú trưởng thành)")]
        public PreyKind preys;
        [Tooltip("Animator có trigger Attack / Hurt / Die (clip của pack).")]
        public bool hasAttack, hasHurt, hasDeathClip;
        [Tooltip("Độ dài clip tấn công (s) và thời điểm trúng (phần của clip).")]
        public float attackTime = 1f;
        [Range(0f, 1f)] public float attackHitAt = 0.45f;
        [Tooltip("Còn xa hơn chừng này (m) thì chạy lúp xúp (approachMul × tốc độ chạy), gần hơn thì lao hết tốc.")]
        public float chargeDistance = 25f;
        public float approachMul = 0.7f;
        [Tooltip("Thú săn mồi lao tới trong khoảng này (m) thì con mồi mới thấy và bỏ chạy.")]
        public float alarmDistance = 7f;
        [Tooltip("Gấu ăn xác con mồi bao lâu (s).")]
        public float feedTime = 6f;
        [Tooltip("Đuổi quá lâu (s) mà chưa vồ được thì bỏ, tìm con khác.")]
        public float giveUpTime = 30f;
        [Tooltip("Vồ trúng mà con mồi chưa chết: đứng thêm chừng này (s) mới đuổi tiếp — người chơi còn kịp cứu.")]
        public float recoverTime = 0.9f;
        [Tooltip("Trúng đạn khựng lại bao lâu (s).")]
        public float staggerTime = 0.6f;

        [Header("Con mồi")]
        [Tooltip("Bị thú săn mồi vồ trúng thì chạy chậm lại còn chừng này lần tốc độ chạy.")]
        public float slowMul = 0.5f;
        [Tooltip("Bị vồ trúng chừng này lần thì chết (con đã trúng đạn của người chơi: lần đầu là chết).")]
        public int predatorHitsToKill = 2;

        public AnimalState State { get; private set; }
        public AnimalSpawner Spawner { get; private set; }
        public float Speed => speed;
        public float Scale => transform.lossyScale.x;
        public Vector3 Velocity => transform.forward * speed;
        public Vector3 Destination => destination;
        public Vector3 BoxCenterWorld => transform.TransformPoint(boxCenter);
        public bool IsPredator => preys != PreyKind.None;
        /// <summary>Đã bị thú săn mồi vồ trúng: chạy chậm (<see cref="slowMul"/>).</summary>
        public bool Slowed { get; private set; }
        /// <summary>Con mồi đang bị đuổi / vồ (thú săn mồi), null = chưa có.</summary>
        public AnimalAI Prey => State == AnimalState.Hunt || State == AnimalState.Attack ? prey : null;
        /// <summary>Thú săn mồi vồ trúng: (kẻ săn, con mồi, con mồi chết chưa).</summary>
        public static event Action<AnimalAI, AnimalAI, bool> PredatorStrike;
        /// <summary>Thú săn mồi bắt đầu lao tới con mồi (lần đầu trong một cuộc săn): (kẻ săn, con mồi).</summary>
        public static event Action<AnimalAI, AnimalAI> HuntStarted;

        /// <summary>Các con đang sống (chưa chết, chưa biến mất).</summary>
        public static readonly List<AnimalAI> Active = new List<AnimalAI>();
        /// <summary>Chết (lúc bắt đầu ngã) hoặc biến mất — gọi đúng 1 lần.</summary>
        public event Action<AnimalAI> Removed;
        public event Action<AnimalAI, AnimalState> StateChanged;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int SpecialId = Animator.StringToHash("Special");
        static readonly int AttackId = Animator.StringToHash("Attack");
        static readonly int HurtId = Animator.StringToHash("Hurt");
        static readonly int DieId = Animator.StringToHash("Die");

        NavMeshPath path;
        readonly Vector3[] corners = new Vector3[64];
        int cornerCount, cornerIndex;
        Vector3 destination, danger;
        float speed, targetSpeed, yaw, pitch, roll, timer, stateTime;
        float blockedTime;   // thời gian liên tục bị mép NavMesh chặn (đang trượt dọc mép)
        int repaths;         // số lần tính lại đường vì kẹt (từ lúc nhận đích mới)
        float hiddenSince = -1f;
        int vanishCheck, deeper;
        int legsLeft;
        bool removed;
        // thú săn mồi
        AnimalAI prey;
        bool charging, alarmed, struck, feeding, announced;
        float repathTimer, scanTimer, stagger, feedClock;
        int predatorWounds;

        void Awake()
        {
            if (target == null) target = GetComponent<BeastTarget>();
            if (target != null)
            {
                target.builtinFall = false;
                target.Damaged += OnDamaged;
                target.Killed += OnKilled;
            }
            if (animator != null) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // collider gắn xương phải luôn cập nhật
            yaw = transform.eulerAngles.y;
        }

        void OnEnable()
        {
            ShotNoise.Emitted += OnNoise;
            if (State != AnimalState.Dead && !Active.Contains(this)) Active.Add(this);
        }

        void OnDisable()
        {
            ShotNoise.Emitted -= OnNoise;
            Active.Remove(this);
        }

        /// <summary>Bắt đầu đi tới điểm đầu tiên (thường là ra khỏi chỗ nấp vào vùng nhìn thấy).</summary>
        public void Begin(AnimalSpawner spawner, Vector3 firstDestination)
        {
            Spawner = spawner;
            yaw = transform.eulerAngles.y;
            legsLeft = Random.Range(wanderLegs.x, wanderLegs.y + 1);
            if (NavMesh.SamplePosition(transform.position, out var h, 2f, NavMesh.AllAreas))
            {
                var p = h.position;
                p.y = AnimalVision.GroundY(p);
                transform.position = p;
            }
            SetState(AnimalState.Walk);
            if (!GoTo(firstDestination)) Wander();
        }

        // ------------------------------------------------------------ Vòng lặp
        void Update()
        {
            if (State == AnimalState.Dead) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            stateTime += dt;

            if (stagger > 0f)   // thú săn mồi trúng đạn: khựng lại tại chỗ
            {
                stagger -= dt;
                targetSpeed = 0f;
            }
            else if (State == AnimalState.Hunt) UpdateHunt(dt);
            else if (State == AnimalState.Attack) UpdateAttack(dt);
            else if (State == AnimalState.Graze)
            {
                targetSpeed = 0f;
                if (feeding) UpdateFeed(dt);
                else if (IsPredator && (scanTimer -= dt) <= 0f && TryHunt()) { }
                else if ((timer -= dt) <= 0f) Wander();
            }
            else if (IsPredator && State == AnimalState.Walk && (scanTimer -= dt) <= 0f && TryHunt()) { }
            else if (Steer(dt))
            {
                Arrive();
                if (removed) return;   // vừa biến mất
            }

            if (CheckVanish()) return;
            Move(dt);
        }

        /// <summary>Lái theo góc path. Trả về true khi tới đích.</summary>
        bool Steer(float dt)
        {
            if (cornerCount < 2)
            {
                targetSpeed = 0f;
                return speed < 0.05f;
            }
            bool run = Running;
            var pos = transform.position;
            float reach = (run ? 0.9f : 0.45f) * Scale;
            // Sang góc kế khi đã tới góc, hoặc khi đã nhìn thẳng thấy góc kế (đường thẳng tới đó nằm trọn trên NavMesh):
            // không bao giờ cắt ngang qua chỗ đá / bụi mà path đang đi vòng.
            while (cornerIndex < cornerCount - 1 &&
                   (AnimalVision.FlatDist(pos, corners[cornerIndex]) < reach ||
                    !NavMesh.Raycast(pos, corners[cornerIndex + 1], out _, NavMesh.AllAreas)))
                cornerIndex++;
            var to = AnimalVision.Flat(corners[cornerIndex] - pos);
            float dist = to.magnitude;
            bool last = cornerIndex == cornerCount - 1;
            if (last && dist < (run ? 1.5f : 0.5f) * Scale) return true;
            if (dist < 1e-3f) return false;

            float want = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float delta = Mathf.DeltaAngle(yaw, want);
            float turn = (run ? runTurn : walkTurn) * dt;
            yaw += Mathf.Clamp(delta, -turn, turn);
            float align = Mathf.Clamp01(1f - Mathf.Abs(delta) / 110f);    // quay gắt thì đi chậm lại (vòng cung hẹp)
            float baseSpeed = (run ? RunSpeedNow : walkSpeed) * Scale;
            targetSpeed = baseSpeed * Mathf.Max(run ? 0.45f : 0.3f, align);
            if (last && !run) targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0.35f * baseSpeed, dist * 0.8f));   // chậm dần trước khi dừng
            return false;
        }

        void Move(float dt)
        {
            bool run = Running || State == AnimalState.Attack;
            float accel = (run ? runAccel : walkAccel) * Scale;
            speed = Mathf.MoveTowards(speed, targetSpeed, (targetSpeed < speed ? accel * 1.5f : accel) * dt);

            var pos = transform.position;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var step = rot * Vector3.forward * (speed * dt);
            var next = pos + step;
            if (speed > 0.01f && NavMesh.Raycast(pos, next, out var nh, NavMesh.AllAreas))
            {
                // Không bước ra khỏi NavMesh (xuyên đá, cây): phần còn lại của bước trượt dọc mép
                var n = AnimalVision.Flat(nh.normal);
                if (n.sqrMagnitude > 1e-6f)
                {
                    n.Normalize();
                    float stepLen = step.magnitude;
                    var rest = step * Mathf.Clamp01(1f - nh.distance / Mathf.Max(stepLen, 1e-5f));
                    rest -= Vector3.Dot(rest, n) * n;
                    var inward = Vector3.Dot(step, n) > 0f ? -n : n;   // phía trong NavMesh (ngược chiều bước đâm vào mép)
                    var from = nh.position + inward * 0.02f;
                    next = from + rest;
                    if (NavMesh.Raycast(from, next, out var nh2, NavMesh.AllAreas)) next = nh2.position;
                }
                else next = nh.position;
                blockedTime += dt;
            }
            else blockedTime = 0f;
            if (blockedTime > 0.6f) Unstick();
            next.y = AnimalVision.GroundY(next);
            transform.SetPositionAndRotation(next, rot);
            Tilt(dt);

            if (animator != null)
            {
                // chạy trốn chậm (fleeSpeedMul < 1): vẫn chọn clip run theo tốc độ "gốc" và phát đúng nhịp chạy bình thường
                // (thân đi chậm hơn chân — chấp nhận chân trượt, nhìn tự nhiên hơn chạy slow-motion)
                float mul = FleeMul;
                float walk = walkSpeed * Scale * mul;
                animator.SetFloat(SpeedId, speed / (Scale * mul));
                // dưới tốc độ walk (lúc tăng / giảm tốc) clip walk vẫn chạy nhịp gốc → chậm nhịp lại cho đỡ trượt chân
                animator.speed = speed > 0.02f && speed < walk ? Mathf.Lerp(0.55f, 1f, speed / walk) : 1f;
            }
        }

        void Tilt(float dt)
        {
            if (model == null) return;
            float s = Scale;
            float half = boxSize.z * 0.4f * s, side = Mathf.Max(0.15f, bodyWidth) * s;
            var p = transform.position;
            var f = transform.forward;
            var r = transform.right;
            float hf = AnimalVision.GroundY(p + f * half), hb = AnimalVision.GroundY(p - f * half);
            float hr = AnimalVision.GroundY(p + r * side), hl = AnimalVision.GroundY(p - r * side);
            float pitchWant = -Mathf.Atan2(hf - hb, 2f * half) * Mathf.Rad2Deg;
            float rollWant = 0.5f * Mathf.Atan2(hr - hl, 2f * side) * Mathf.Rad2Deg;
            float k = 1f - Mathf.Exp(-dt * 8f);
            pitch = Mathf.Lerp(pitch, Mathf.Clamp(pitchWant, -25f, 25f), k);
            roll = Mathf.Lerp(roll, Mathf.Clamp(rollWant, -12f, 12f), k);
            model.localRotation = Quaternion.Euler(pitch, 0f, roll);
        }

        /// <summary>
        /// Rời bãi / chạy trốn: khuất hẳn tầm nhìn camera liên tục <see cref="vanishAfterHidden"/> giây (đã khuất sau cây, bụi,
        /// vào rừng) thì biến mất luôn, không cần đi tới đích. Kiểm tra mỗi 5 frame (27 tia khi khuất, 1 tia khi lộ).
        /// </summary>
        bool CheckVanish()
        {
            if (Spawner == null || neverLeave || (State != AnimalState.Leave && State != AnimalState.Flee)) { hiddenSince = -1f; return false; }
            if (++vanishCheck % 5 != 0) return false;
            // bãi có bìa rừng: chỉ biến mất khi đã vào rừng (qua hàng bụi bìa rừng) — khuất sau bụi giữa đồng cỏ thì đi tiếp
            if (Spawner.HasEdge && Spawner.ForestDepth(transform.position) < 1.5f) { hiddenSince = -1f; return false; }
            if (State == AnimalState.Flee && stateTime < minFleeTime) { hiddenSince = -1f; return false; }   // còn trong 5 s đầu
            if (State == AnimalState.Flee && stateTime > maxFleeTime && Spawner.VisibleFraction(this) <= 0.25f)
            {
                Despawn();
                return true;
            }
            if (!Spawner.IsHidden(this)) { hiddenSince = -1f; return false; }
            if (hiddenSince < 0f) hiddenSince = Time.time;
            if (Time.time - hiddenSince < vanishAfterHidden || stateTime < 1.5f) return false;
            Despawn();
            return true;
        }

        /// <summary>Bị mép NavMesh chặn quá lâu: tính lại đường từ chỗ đang đứng; vẫn kẹt thì đổi đích.</summary>
        void Unstick()
        {
            blockedTime = 0f;
            if (++repaths <= 2 && Recalc(destination)) return;
            repaths = 0;
            if (NavMesh.SamplePosition(transform.position, out var h, 2f, NavMesh.AllAreas))   // lỡ lệch khỏi NavMesh: kéo về
            {
                var p = h.position;
                p.y = AnimalVision.GroundY(p);
                transform.position = p;
            }
            switch (State)
            {
                case AnimalState.Walk: Wander(); break;
                case AnimalState.Leave: Leave(); break;
                case AnimalState.Flee: FleeOn(); break;
                case AnimalState.Hunt: repathTimer = 0f; break;
            }
        }

        /// <summary>Tính đường tới điểm gần nhất trên NavMesh quanh <paramref name="p"/> (đích ngoài NavMesh thì CalculatePath hỏng).</summary>
        bool HuntPath(Vector3 p)
        {
            if (NavMesh.SamplePosition(p, out var h, 4f, NavMesh.AllAreas)) p = h.position;
            return GoTo(p);
        }

        bool GoTo(Vector3 dest)
        {
            repaths = 0;
            return Recalc(dest);
        }

        bool Recalc(Vector3 dest)
        {
            destination = dest;
            path ??= new NavMeshPath();
            if (!NavMesh.CalculatePath(transform.position, dest, NavMesh.AllAreas, path) ||
                path.status == NavMeshPathStatus.PathInvalid)
            {
                cornerCount = 0;
                return false;
            }
            cornerCount = path.GetCornersNonAlloc(corners);
            cornerIndex = 1;
            return cornerCount >= 2;
        }

        // ------------------------------------------------------------ Thú săn mồi
        bool Running => State == AnimalState.Flee || State == AnimalState.Hunt;

        /// <summary>Tốc độ chạy hiện tại (m/s ở scale 1): bị vồ trúng thì chậm còn slowMul; thú săn mồi còn xa thì chạy lúp xúp.</summary>
        float RunSpeedNow => runSpeed * (Slowed ? slowMul : 1f) * (State == AnimalState.Hunt && !charging ? approachMul : 1f) * FleeMul;

        /// <summary>Hệ số tốc độ chạy trốn đang áp dụng (1 khi không chạy trốn).</summary>
        float FleeMul => State == AnimalState.Flee ? Mathf.Clamp(fleeSpeedMul, 0.1f, 1f) : 1f;

        /// <summary>Mõm (giữa mép trước hộp bao) — điểm vồ.</summary>
        Vector3 Mouth => transform.position + transform.forward * ((boxCenter.z + boxSize.z * 0.5f) * Scale);

        /// <summary>Khoảng (m) từ mõm tới tâm con mồi thì vồ tới: nửa thân con mồi + 0.6 m.</summary>
        float StrikeReach(AnimalAI p) => 0.6f * Scale + 0.5f * Mathf.Max(p.boxSize.z * 0.8f, p.bodyWidth) * p.Scale;

        AnimalAI giveUpOn;
        float giveUpUntil;
        float chaseStart;       // lúc bắt đầu đuổi con mồi hiện tại (không reset khi chọn lại đúng con đó)
        float pathFailTime;     // bao lâu liền không tính được đường tới con mồi

        AnimalAI PickPrey()
        {
            AnimalAI best = null;
            float bestScore = float.MaxValue;
            foreach (var a in Active)
            {
                if (a == null || a == this || a.IsPredator || a.State == AnimalState.Dead || a.target == null || a.target.Dead ||
                    a.target.isBoss) continue;
                if (preys == PreyKind.Babies ? !a.target.isProtected : a.target.isProtected) continue;
                if (a == giveUpOn && Time.time < giveUpUntil) continue;
                if (Spawner != null && Spawner.HasEdge && Spawner.ForestDepth(a.transform.position) > 1f) continue;   // đã vào rừng
                float d = AnimalVision.FlatDist(a.transform.position, transform.position);
                // con đã trúng đạn (gấu "cướp" mồi của người chơi) / đã bị vồ được ưu tiên
                float score = d - (a.target.Damage > 0 ? 40f : 0f) - (a.Slowed ? 20f : 0f);
                if (score < bestScore) { bestScore = score; best = a; }
            }
            return best;
        }

        /// <summary>Tìm con mồi và bắt đầu đuổi. Trả về true nếu đã có con mồi.</summary>
        bool TryHunt()
        {
            scanTimer = 0.5f;
            if (!IsPredator || State == AnimalState.Dead) return false;
            var p = PickPrey();
            if (p == null) return false;
            if (p != prey) { chaseStart = Time.time; pathFailTime = 0f; }
            prey = p;
            charging = alarmed = announced = false;
            feeding = false;
            repathTimer = 0f;
            SetState(AnimalState.Hunt);
            return true;
        }

        void LostPrey()
        {
            prey = null;
            charging = false;
            if (!TryHunt()) Wander();
        }

        void UpdateHunt(float dt)
        {
            if (prey == null || prey.State == AnimalState.Dead || prey.removed) { LostPrey(); return; }
            if (Time.time - chaseStart > giveUpTime)   // đuổi mãi không kịp: bỏ con này một lúc
            {
                giveUpOn = prey;
                giveUpUntil = Time.time + 15f;
                LostPrey();
                return;
            }
            var center = prey.BoxCenterWorld;
            float dist = AnimalVision.FlatDist(transform.position, prey.transform.position);
            if (!charging && dist < chargeDistance * Mathf.Max(0.6f, Spawner != null ? Spawner.rangeScale : 1f))
            {
                charging = true;
                if (!announced) { announced = true; HuntStarted?.Invoke(this, prey); }
            }
            if (!alarmed && dist < alarmDistance + prey.boxSize.z * 0.5f * prey.Scale)
            {
                alarmed = true;
                prey.Alarm(transform.position);   // con mồi thấy kẻ săn lao tới: bỏ chạy
            }
            if (AnimalVision.FlatDist(Mouth, center) < StrikeReach(prey)) { StartAttack(); return; }
            if ((repathTimer -= dt) <= 0f)
            {
                repathTimer = 0.35f;
                var lead = prey.transform.position + prey.Velocity * 0.4f;   // đón đầu một chút
                // Điểm đích phải nằm trên NavMesh: con mồi chạy sát tháp săn (NavMesh chừa trống quanh bệ) / sát mép thì điểm
                // đón đầu rơi ra ngoài → CalculatePath hỏng. Trước đây hỏng là LostPrey → chọn lại đúng con đó → đứng im mãi.
                if (HuntPath(lead) || HuntPath(prey.transform.position)) pathFailTime = 0f;
                else cornerCount = 0;   // chưa có đường: lái thẳng vào con mồi (bên dưới), thử lại lần sau
            }
            if (cornerCount < 2 && (pathFailTime += dt) > 2.5f)   // mãi không có đường: bỏ con này một lúc, săn con khác
            {
                giveUpOn = prey;
                giveUpUntil = Time.time + 6f;
                LostPrey();
                return;
            }
            if (cornerCount >= 2 && Steer(dt)) repathTimer = 0f;
            // sát con mồi (path đã hết góc): lái thẳng vào nó
            if (cornerCount < 2 || dist < 4f * Scale)
            {
                var to = AnimalVision.Flat(prey.transform.position - transform.position);
                if (to.sqrMagnitude > 1e-4f)
                {
                    float want = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    yaw += Mathf.Clamp(Mathf.DeltaAngle(yaw, want), -runTurn * dt, runTurn * dt);
                    targetSpeed = RunSpeedNow * Scale;
                }
            }
        }

        float attackClock;

        bool landed;

        void StartAttack()
        {
            SetState(AnimalState.Attack);
            attackClock = 0f;
            struck = landed = false;
            if (hasAttack && animator != null) animator.SetTrigger(AttackId);
        }

        void UpdateAttack(float dt)
        {
            attackClock += dt;
            float hitAt = attackTime * attackHitAt;
            bool preyOk = prey != null && prey.State != AnimalState.Dead && !prey.removed;
            if (preyOk)
            {
                var to = AnimalVision.Flat(prey.transform.position - transform.position);
                if (to.sqrMagnitude > 1e-4f)
                {
                    float want = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    yaw += Mathf.Clamp(Mathf.DeltaAngle(yaw, want), -runTurn * dt, runTurn * dt);
                }
            }
            // lao theo con mồi tới lúc vồ trúng, rồi đứng lại
            targetSpeed = !struck && preyOk ? Mathf.Min(prey.speed + 1f * Scale, runSpeed * Scale) : 0f;
            if (!struck && attackClock >= hitAt)
            {
                struck = true;
                if (preyOk && AnimalVision.FlatDist(Mouth, prey.BoxCenterWorld) < StrikeReach(prey) * 1.8f)
                {
                    prey.TakePredatorHit(this);
                    landed = true;
                }
            }
            bool preyDead = prey != null && prey.State == AnimalState.Dead;
            if (attackClock < attackTime * 0.92f + (landed && !preyDead ? recoverTime : 0f)) return;
            if (prey != null && prey.State == AnimalState.Dead)
            {
                if (hasSpecial) { Feed(); return; }   // gấu: ăn xác
                prey = null;
                if (!TryHunt()) Wander();
                return;
            }
            if (prey != null && !prey.removed) { SetState(AnimalState.Hunt); repathTimer = 0f; chaseStart = Time.time; return; }   // chưa chết: đuổi tiếp
            LostPrey();
        }

        void Feed()
        {
            SetState(AnimalState.Graze);
            feeding = true;
            timer = feedTime;
            feedClock = 0f;
            targetSpeed = 0f;
            if (animator != null) animator.SetTrigger(SpecialId);
        }

        void UpdateFeed(float dt)
        {
            feedClock += dt;
            if (feedClock > 4.3f && timer > 2f)   // clip ăn 4.8 s: hết một lượt thì cúi ăn tiếp
            {
                feedClock = 0f;
                if (animator != null) animator.SetTrigger(SpecialId);
            }
            if ((timer -= dt) > 0f) return;
            feeding = false;
            prey = null;
            if (!TryHunt()) Wander();
        }

        /// <summary>Con mồi thấy thú săn mồi lao tới / bị vồ: chạy trốn khỏi nó.</summary>
        public void Alarm(Vector3 from)
        {
            if (State == AnimalState.Dead || IsPredator) return;
            if (State == AnimalState.Flee && (danger - from).sqrMagnitude < 25f) return;
            danger = from;
            deeper = 0;
            SetState(AnimalState.Flee);
            if (animator != null && hasSpecial) animator.ResetTrigger(SpecialId);
            FleeOn();
        }

        /// <summary>Bị thú săn mồi vồ / húc trúng: chậm lại; đủ số lần (hoặc đã trúng đạn) thì chết — không tính cho người chơi.</summary>
        public void TakePredatorHit(AnimalAI predator)
        {
            if (State == AnimalState.Dead || target == null || target.Dead) return;
            predatorWounds++;
            Slowed = true;
            var dir = AnimalVision.Flat(transform.position - predator.transform.position).normalized;
            bool kill = predatorWounds >= predatorHitsToKill || target.Damage > 0;
            HitFlash.Play(target, kill);
            var point = BoxCenterWorld - dir * (0.3f * Scale);
            ImpactFx.HitAnimal(point, -dir, dir, target, 0.9f * Mathf.Max(0.6f, Scale), kill, false);
            PredatorStrike?.Invoke(predator, this, kill);
            if (kill) target.Kill(dir, BeastTarget.KillCause.Predator);
            else Alarm(predator.transform.position);
        }

        // ------------------------------------------------------------ Trạng thái
        void SetState(AnimalState s)
        {
            if (State == s && stateTime > 0f) return;
            State = s;
            stateTime = 0f;
            StateChanged?.Invoke(this, s);
        }

        void Arrive()
        {
            switch (State)
            {
                case AnimalState.Walk:
                    if (legsLeft-- > 0 || neverLeave || stayOnField)
                    {
                        SetState(AnimalState.Graze);
                        timer = Random.Range(grazeTime.x, grazeTime.y);
                        if (Spawner != null && Spawner.AtBait(transform.position)) timer *= Spawner.baitGrazeMul;   // ụ cỏ dưới bẫy
                        targetSpeed = 0f;
                        if (hasSpecial && animator != null && Random.value < 0.5f) animator.SetTrigger(SpecialId);
                    }
                    else Leave();
                    break;
                case AnimalState.Leave:
                case AnimalState.Flee:
                    if (State == AnimalState.Flee && neverLeave) { Wander(); break; }   // trùm: chạy xong lại đi dạo trong bãi
                    if (Spawner == null || Spawner.IsFar(this)) { Despawn(); break; }
                    if (Spawner.HasEdge)
                    {
                        // tới điểm trong rừng: khuất (hoặc đã vào sâu thêm 1 lần) thì biến mất; chưa tới rừng (đích hỏng) thì chọn lại
                        if (Spawner.ForestDepth(transform.position) < 1.5f) { if (State == AnimalState.Leave) Leave(); else FleeOn(); }
                        else if (State == AnimalState.Flee && stateTime < minFleeTime) GoTo(Spawner.Deeper(transform.position, 6f));   // chưa đủ 5 s: chạy tiếp
                        else if (Spawner.IsHidden(this) || deeper > 0) Despawn();
                        else if (deeper++ < 1 && GoTo(Spawner.Deeper(transform.position, 8f))) { }   // vào sâu thêm giữa hàng cây
                        else Despawn();
                        break;
                    }
                    if (Spawner.IsHidden(this)) Despawn();
                    else if (State == AnimalState.Flee) FleeOn();
                    else if (deeper++ < 1 && GoTo(Spawner.Deeper(transform.position))) { }   // lùi sâu thêm sau vật che
                    else Leave();   // vẫn lộ: tìm chỗ khác
                    break;
            }
        }

        void Wander()
        {
            SetState(AnimalState.Walk);
            var dest = Spawner != null ? Spawner.PickWanderPoint(this) : transform.position + transform.forward * 10f;
            if (!GoTo(dest))
            {
                SetState(AnimalState.Graze);
                timer = 1.5f;   // thử lại sau
            }
        }

        void Leave()
        {
            deeper = 0;
            SetState(AnimalState.Leave);
            if (Spawner == null || !GoTo(Spawner.PickExitPoint(this)))
            {
                legsLeft = 0;
                SetState(AnimalState.Graze);
                timer = 2f;
            }
        }

        /// <summary>Chạy trốn khỏi <paramref name="dangerPos"/> (thợ săn).</summary>
        public void Flee(Vector3 dangerPos)
        {
            if (State == AnimalState.Dead || State == AnimalState.Flee) return;
            danger = dangerPos;
            deeper = 0;
            SetState(AnimalState.Flee);
            if (animator != null && hasSpecial) animator.ResetTrigger(SpecialId);
            FleeOn();
        }

        void FleeOn()
        {
            var away = AnimalVision.Flat(transform.position - danger).normalized;
            var dest = Spawner == null ? transform.position + away * 40f
                     : neverLeave ? Spawner.PickWanderPoint(this)   // trùm: chạy sang chỗ khác vẫn trong tầm nhìn
                     : Spawner.PickFleePoint(this, danger);
            if (!GoTo(dest)) GoTo(transform.position + away * 25f);
        }

        void OnNoise(Vector3 point, float radius, Vector3 dangerPos)
        {
            if (State == AnimalState.Dead || State == AnimalState.Flee || IsPredator) return;   // thú săn mồi không sợ tiếng súng
            float r = radius * skittish;
            if ((point - transform.position).sqrMagnitude <= r * r) Flee(dangerPos);
        }

        void OnDamaged(BeastTarget t, Vector3 point, Vector3 dir)
        {
            if (IsPredator)   // trúng đạn: khựng lại (đang vồ dở thì hụt), rồi lại săn tiếp
            {
                if (hasHurt && animator != null) animator.SetTrigger(HurtId);
                stagger = staggerTime;
                if (State == AnimalState.Attack && !struck) { SetState(AnimalState.Hunt); repathTimer = 0f; }
                else if (State == AnimalState.Walk || (State == AnimalState.Graze && !feeding)) TryHunt();
                return;
            }
            Flee(Spawner != null ? Spawner.HunterPosition : transform.position - dir * 30f);
        }

        void OnKilled(BeastTarget t) => Die(t.LastHitDir);

        void NotifyRemoved()
        {
            if (removed) return;
            removed = true;
            Active.Remove(this);
            Removed?.Invoke(this);
        }

        /// <summary>Biến mất (đã khuất tầm nhìn hoặc chạy quá xa).</summary>
        public void Despawn()
        {
            NotifyRemoved();
            Destroy(gameObject);
        }

        void Die(Vector3 shotDir)
        {
            if (State == AnimalState.Dead) return;
            SetState(AnimalState.Dead);
            NotifyRemoved();
            StartCoroutine(DeathRoutine(shotDir));
        }

        IEnumerator DeathRoutine(Vector3 shotDir)
        {
            if (animator != null)
            {
                animator.SetFloat(SpeedId, 0f);   // về Idle trong lúc đổ (Animator chậm dần rồi dừng)
                if (hasSpecial) animator.ResetTrigger(SpecialId);
            }
            if (hasDeathClip && animator != null)   // clip chết thật (lợn lòi, gấu): chơi clip, trượt nốt đà
            {
                animator.speed = 1f;
                animator.ResetTrigger(AttackId);
                animator.ResetTrigger(HurtId);
                animator.SetTrigger(DieId);
                for (float u = 0f; u < 0.6f; u += Time.deltaTime)
                {
                    float dt = Time.deltaTime;
                    speed = Mathf.MoveTowards(speed, 0f, 9f * dt);
                    var q = transform.position + transform.forward * (speed * dt);
                    q.y = AnimalVision.GroundY(q);
                    transform.position = q;
                    yield return null;
                }
                yield return new WaitForSeconds(corpseTime + 2f);
                foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
                var start0 = model.localPosition;
                for (float s = 0f; s < 1f; s += Time.deltaTime / 2f)
                {
                    model.localPosition = start0 + Vector3.down * (1.5f * s);
                    yield return null;
                }
                Destroy(gameObject);
                yield break;
            }
            float side = Vector3.Dot(shotDir, transform.right) >= 0f ? 1f : -1f;   // đổ xuôi theo hướng đạn
            var pivot = new Vector3(side * bodyWidth * 0.5f, 0f, 0f);             // mép sườn chạm đất (toạ độ gốc)
            var baseRot = model.localRotation;
            var basePos = model.localPosition;
            const float fallTime = 0.55f, bounceTime = 0.22f;
            float t = 0f;
            while (t < fallTime + bounceTime)
            {
                float dt = Time.deltaTime;
                t += dt;
                speed = Mathf.MoveTowards(speed, 0f, 9f * dt);   // đà còn lại trượt tới trước một chút
                var p = transform.position + transform.forward * (speed * dt);
                p.y = AnimalVision.GroundY(p);
                transform.position = p;
                if (animator != null) animator.speed = Mathf.MoveTowards(animator.speed, 0f, dt / 0.45f);
                float ang;
                if (t < fallTime)
                {
                    float u = t / fallTime;
                    ang = 90f * u * u;                                              // rơi nhanh dần
                }
                else ang = 90f - 8f * Mathf.Sin(Mathf.Clamp01((t - fallTime) / bounceTime) * Mathf.PI);   // nảy nhẹ
                var q = Quaternion.AngleAxis(-side * ang, Vector3.forward);
                model.localRotation = q * baseRot;
                model.localPosition = pivot + q * (basePos - pivot);
                yield return null;
            }
            if (animator != null) animator.speed = 0f;
            yield return new WaitForSeconds(corpseTime);
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            var start = model.localPosition;
            for (float s = 0f; s < 1f; s += Time.deltaTime / 2f)
            {
                model.localPosition = start + Vector3.down * (1.2f * s);
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}

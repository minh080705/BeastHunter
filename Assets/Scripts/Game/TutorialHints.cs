using UnityEngine;
using UnityEngine.UI;

namespace BeastHunter.Game
{
    /// <summary>
    /// Hướng dẫn ngắm + bắn ở màn có <see cref="LevelDef.tutorial"/> (màn 1): sau khi vào trận, ngón tay mẫu chỉ lần lượt
    /// SWIPE TO LOOK (vuốt qua lại giữa màn hình — xong khi người chơi xoay tầm nhìn) → HOLD TO AIM (ấn vào nút bắn — xong khi
    /// giữ ngắm) → LET GO TO SHOOT (nhấc ngón — xong khi đã bắn phát đầu; thả mà không bắn / huỷ thì quay lại HOLD TO AIM).
    /// Ẩn khi tạm dừng, kill cam, bảng kết quả. Thời gian thật (không theo timeScale).
    /// </summary>
    public class TutorialHints : MonoBehaviour
    {
        public ShooterController shooter;
        public CanvasGroup group;
        public Text label;
        public RectTransform labelRect;
        public RectTransform finger;
        public CanvasGroup fingerGroup;
        public CanvasGroup pausePanel;
        [Tooltip("Tâm nút bắn (anchor dưới giữa, đơn vị canvas).")]
        public Vector2 firePos = new Vector2(0f, 245f);
        [Tooltip("Chỗ vuốt mẫu (anchor dưới giữa) và biên độ ngang.")]
        public Vector2 swipePos = new Vector2(0f, 880f);
        public float swipeAmp = 220f;

        enum Step { Look, Aim, Shoot, Done }
        Step step;
        float age, stepAge;
        bool began;
        Vector2 look0;

        void Start()
        {
            group.alpha = 0f;
            if (shooter == null || shooter.Level == null || !shooter.Level.tutorial) gameObject.SetActive(false);
        }

        void Go(Step s)
        {
            step = s;
            stepAge = 0f;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            age += dt;
            if (shooter.Started && !began)
            {
                began = true;
                look0 = new Vector2(shooter.Yaw, shooter.Pitch);
                Go(Step.Look);
            }
            if (began) stepAge += dt;
            switch (step)
            {
                case Step.Look:
                    bool moved = Mathf.Abs(Mathf.DeltaAngle(shooter.Yaw, look0.x)) > 6f || Mathf.Abs(shooter.Pitch - look0.y) > 4f;
                    if (began && (shooter.IsAiming || stepAge > 1.2f && moved)) Go(Step.Aim);
                    break;
                case Step.Aim:
                    if (shooter.IsAiming) Go(Step.Shoot);
                    break;
                case Step.Shoot:
                    if (shooter.ShotsFired > 0) Go(Step.Done);
                    else if (!shooter.IsAiming) Go(Step.Aim);
                    break;
            }
            if (shooter.ShotsFired > 0) step = Step.Done;

            bool show = began && step != Step.Done && !shooter.GameOver && !shooter.KillCamActive &&
                        (pausePanel == null || pausePanel.alpha < 0.1f);
            group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, dt * 5f);
            if (group.alpha <= 0f && step == Step.Done) { gameObject.SetActive(false); return; }

            float breathe = 1f + 0.04f * Mathf.Sin(age * 4f);
            labelRect.localScale = Vector3.one * breathe;
            switch (step)
            {
                case Step.Look:
                {
                    label.text = "SWIPE TO LOOK";
                    labelRect.anchoredPosition = swipePos + new Vector2(0f, -150f);
                    float x = Mathf.Sin(age * 2.4f) * swipeAmp;
                    finger.anchoredPosition = swipePos + new Vector2(x, 0f);
                    finger.localScale = Vector3.one * 0.9f;
                    fingerGroup.alpha = 1f;
                    break;
                }
                case Step.Aim:
                {
                    label.text = "HOLD TO AIM";
                    labelRect.anchoredPosition = firePos + new Vector2(0f, 250f);
                    float k = Mathf.Repeat(age, 1.2f) / 1.2f;   // ấn xuống — giữ — nhấc
                    float press = k < 0.25f ? k / 0.25f : k < 0.8f ? 1f : 1f - (k - 0.8f) / 0.2f;
                    finger.anchoredPosition = firePos + new Vector2(55f, -40f) + new Vector2(18f, -18f) * (1f - press);
                    finger.localScale = Vector3.one * Mathf.Lerp(1.05f, 0.85f, press);
                    fingerGroup.alpha = 1f;
                    break;
                }
                case Step.Shoot:
                {
                    label.text = "LET GO TO SHOOT";
                    labelRect.anchoredPosition = firePos + new Vector2(0f, 250f);
                    float k = Mathf.Repeat(age, 1f);   // nhấc lên, mờ dần
                    finger.anchoredPosition = firePos + new Vector2(55f, -40f + 120f * k);
                    finger.localScale = Vector3.one * Mathf.Lerp(0.9f, 1.1f, k);
                    fingerGroup.alpha = 1f - k;
                    break;
                }
            }
        }
    }
}

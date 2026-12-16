using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 答题界面的反馈（任务 9）。只订阅 QuizChallengeController 的事件、改界面，不改答题逻辑：
    /// - 每道题：进度点、未校核题目的「待校核」标签、选项下方的提示（开了倒计时则是倒计时条）；
    /// - 答对：选项变绿、打勾，播放特效和成功音效（数字人的 Win 由 GuideAvatarController.OnQuizAnswer 触发）；
    /// - 答错：选项变红并抖动，正确项变绿、加高亮框，右侧卡片显示讲解；倒计时超时同样处理，卡片标题是「时间到」；
    /// - 挑战结束：按正确率给 1～3 颗星（QuizBank.Stars），盖上该地标的印章；成绩由 TourProgress 记下，进度页的卡片显示同样的星级。
    /// 选项颜色用 Button 的禁用色给出：作答后控制器把选项设为不可点，这里把三个选项的 disabledColor 分别换成成功色、错误色和暗色，
    /// 下一题再换回主题的颜色。挂在常驻的 QuizChallengeManager 上（与 QuizChallengeController 同一物体）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QuizChallengeView : MonoBehaviour
    {
        [Serializable]
        public sealed class Option
        {
            public Button button;
            public TMP_Text label;
            [Tooltip("正确项的高亮框")]
            public Image ring;
            [Tooltip("选项右端的 ✓ / ✗")]
            public Image mark;
        }

        public QuizChallengeController quiz;
        public UITheme theme;
        public TourRouteConfig route;
        public Option[] options = new Option[3];

        [Header("题目区")]
        public Image[] dots = new Image[0];
        public GameObject tagRoot;
        public TMP_Text tagText;
        public TMP_Text footText;
        public GameObject countdownRoot;
        public RectTransform countdownFill;

        [Header("结果卡片")]
        public RawImage resultIcon;
        public TMP_Text resultTitle;
        public TMP_Text explanationText;
        public ParticleSystem correctEffect;
        [Tooltip("特效离 Canvas 平面的距离（Canvas 单位，负数朝向观众）")]
        public float effectDepth = -60f;

        [Header("结算")]
        public TMP_Text successTitle;
        public TMP_Text successText;
        public Image[] stars = new Image[3];
        public TMP_Text commentText;
        public Image stamp;
        public TMP_Text stampCaption;
        public Button progressButton;
        // 任务 12：盖章音效改由 AudioFeedback 播放（主题的 stampClip / stampVolume），原来的 stampClip、stampVolume 字段去掉了。

        [Header("文字")]
        public string hintText = "用手柄射线对准答案，按扳机作答";
        public string correctTitle = "回答正确！";
        public string wrongTitle = "回答错误";
        public string timeoutTitle = "时间到";
        public string unverifiedTag = "待校核";
        public string placeholderTag = "占位题";
        public string sourcePrefix = "出处：";
        public string placeholderSource = "占位题（题库为空时的验证题）";
        public string countdownFormat = "剩余 {0} 秒";
        public string completeTitle = "挑战完成";
        public string perfectComment = "全部答对，满分！";
        public string[] starComments = { "", "多听听讲解，再来挑战吧", "不错！再挑战一次争取三星", "太棒了！" };
        public string stampCaptionText = "已记入游览进度";

        [Header("动效")]
        public float shakeSeconds = 0.45f;
        public float shakeAmplitude = 14f;
        public float shakeCycles = 4f;
        public float popSeconds = 0.25f;
        public float starDelay = 0.25f;
        public float starInterval = 0.3f;
        public float stampDelay = 1.25f;

        // ---- 给一键回归用的计数
        public static int SuccessSoundCount { get; private set; }
        public static int ErrorSoundCount { get; private set; }
        public static int EffectPlayCount { get; private set; }
        public static int ShakeCount { get; private set; }
        public static int TimeoutCount { get; private set; }
        public static int StampSoundCount { get; private set; }

        /// <summary>最近一次结算的星级。</summary>
        public int LastStars { get; private set; }
        public bool IsShaking { get { return shaking >= 0; } }
        public bool CountdownRunning { get { return countdownStart >= 0f; } }
        /// <summary>结算的星星和印章动画是否已经播完。</summary>
        public bool SettleFinished { get { return settleStart >= 0f && Time.unscaledTime - settleStart >= stampDelay + popSeconds; } }

        readonly List<bool> results = new List<bool>();
        Vector2[] homes;
        ColorBlock[] baseColors;
        Color[] baseLabelColors;
        bool captured;

        int shaking = -1;
        float shakeStart;
        Image popMark;
        float popStart = -1f;
        float countdownStart = -1f;
        float countdownTotal;
        Vector2 countdownFullSize;
        float settleStart = -1f;
        int settleStars;
        bool stampDone;

        void Awake()
        {
            if (quiz == null) quiz = GetComponent<QuizChallengeController>();
            Capture();
            ResetOptions();
            HideSettle();
        }

        void OnEnable()
        {
            QuizChallengeController.QuestionShown += OnQuestionShown;
            QuizChallengeController.AnswerSelected += OnAnswerSelected;
            QuizChallengeController.ChallengeCompleted += OnChallengeCompleted;
            QuizChallengeController.ChallengeClosed += OnChallengeClosed;
        }

        void OnDisable()
        {
            QuizChallengeController.QuestionShown -= OnQuestionShown;
            QuizChallengeController.AnswerSelected -= OnAnswerSelected;
            QuizChallengeController.ChallengeCompleted -= OnChallengeCompleted;
            QuizChallengeController.ChallengeClosed -= OnChallengeClosed;
        }

        /// <summary>记下选项的原始位置、颜色（主题套用后的样子），复位时还原成它们。</summary>
        void Capture()
        {
            if (captured) return;
            captured = true;
            homes = new Vector2[options.Length];
            baseColors = new ColorBlock[options.Length];
            baseLabelColors = new Color[options.Length];
            for (int i = 0; i < options.Length; i++)
            {
                var option = options[i];
                if (option == null || option.button == null) continue;
                homes[i] = ((RectTransform)option.button.transform).anchoredPosition;
                baseColors[i] = option.button.colors;
                baseLabelColors[i] = option.label != null ? option.label.color : Color.white;
            }
            if (countdownFill != null) countdownFullSize = countdownFill.sizeDelta;
        }

        // ------------------------------------------------------------ 控制器事件

        void OnQuestionShown(int index, int total)
        {
            Capture();
            if (index == 0) results.Clear();
            ResetOptions();
            if (correctEffect != null) correctEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            HideSettle();
            if (resultTitle != null) resultTitle.text = "";
            RefreshDots(index, total);

            var question = quiz != null ? quiz.CurrentQuestion : null;
            bool placeholder = question != null && string.IsNullOrEmpty(question.source);
            if (tagRoot != null) tagRoot.SetActive(question != null && !question.verified);
            if (tagText != null) tagText.text = placeholder ? placeholderTag : unverifiedTag;

            var bank = QuizBank.Load();
            if (bank != null && bank.countdownEnabled && bank.countdownSeconds > 0f) StartCountdown(bank.countdownSeconds);
            else StopCountdown();
            if (footText != null)
            {
                footText.text = CountdownRunning ? string.Format(countdownFormat, Mathf.CeilToInt(countdownTotal)) : hintText;
                footText.color = theme != null ? theme.secondaryTextColor : Color.white;
            }
        }

        void OnAnswerSelected(int selected, int correct, bool isCorrect)
        {
            StopCountdown();
            results.Add(isCorrect);
            RefreshDots(results.Count - 1, quiz != null ? quiz.CurrentQuestionCount : results.Count);

            for (int i = 0; i < options.Length; i++)
            {
                var option = options[i];
                if (option == null || option.button == null) continue;
                bool isAnswer = i == correct;
                bool isPicked = i == selected;
                var block = baseColors[i];
                block.disabledColor = theme == null ? block.disabledColor
                    : isAnswer ? theme.successColor
                    : isPicked ? theme.errorColor
                    : theme.secondaryButton.disabled;
                option.button.colors = block;
                if (option.label != null)
                    option.label.color = theme == null ? option.label.color
                        : isAnswer || isPicked ? theme.onAccentTextColor
                        : WithAlpha(theme.secondaryTextColor, 0.6f);
                if (option.mark != null)
                {
                    option.mark.gameObject.SetActive(isAnswer || isPicked);
                    if (theme != null) option.mark.sprite = theme.FindIcon(isAnswer ? "check_circle" : "cancel");
                    option.mark.color = theme != null ? theme.onAccentTextColor : Color.white;
                    option.mark.rectTransform.localScale = Vector3.one;
                }
                // 答错（含超时）时给正确项加高亮框，让人一眼看到答案。
                if (option.ring != null)
                {
                    option.ring.gameObject.SetActive(isAnswer && !isCorrect);
                    if (theme != null) option.ring.color = theme.successColor;
                }
            }

            // 答对时正确项的勾弹一下；答错时正确项的勾弹一下，选中的那项抖动。
            if (correct >= 0 && correct < options.Length && options[correct] != null && options[correct].mark != null)
            {
                popMark = options[correct].mark;
                popStart = Time.unscaledTime;
            }
            if (!isCorrect && selected >= 0 && selected < options.Length)
            {
                shaking = selected;
                shakeStart = Time.unscaledTime;
                ShakeCount++;
            }

            if (theme != null)
            {
                // 任务 12：音效统一由 AudioFeedback 播放（音频和基础音量在主题里）。
                if (isCorrect) { if (AudioFeedback.Play(TourSound.Correct)) SuccessSoundCount++; }
                else if (AudioFeedback.Play(TourSound.Wrong)) ErrorSoundCount++;
            }
            // 特效放在选项右端的勾上，不挡住答案文字。
            if (isCorrect && selected >= 0 && selected < options.Length && options[selected] != null)
                PlayEffect(options[selected].mark != null ? options[selected].mark.transform : options[selected].button.transform);

            // 右侧卡片：标题 + 讲解（控制器写的是"标题 + 讲解 + 正确答案"的长文字，这里只留讲解：正确答案已经在选项上标出）。
            var question = quiz != null ? quiz.CurrentQuestion : null;
            if (resultTitle != null)
            {
                resultTitle.text = isCorrect ? correctTitle : selected < 0 ? timeoutTitle : wrongTitle;
                if (theme != null) resultTitle.color = isCorrect ? theme.successColor : theme.errorColor;
            }
            if (resultIcon != null && theme != null) resultIcon.color = isCorrect ? theme.successColor : theme.errorColor;
            if (explanationText != null && question != null) explanationText.text = question.explanation;
            if (footText != null)
            {
                bool placeholder = question == null || string.IsNullOrEmpty(question.source);
                footText.text = sourcePrefix + (placeholder ? placeholderSource : question.source);
            }
        }

        void OnChallengeCompleted(string locationId, int correct, int total)
        {
            StopCountdown();
            int count = QuizBank.Stars(correct, total);
            LastStars = count;
            string landmark = quiz != null ? quiz.ChallengeLandmarkName : "";
            if (string.IsNullOrEmpty(landmark) && route != null) landmark = route.NameOf(locationId);

            if (successTitle != null) successTitle.text = completeTitle;
            if (successText != null) successText.text = landmark + "：答对 " + correct + " / " + total + " 题";
            if (commentText != null) commentText.text = total > 0 && correct == total ? perfectComment : starComments[Mathf.Clamp(count, 0, starComments.Length - 1)];
            var stop = route != null ? route.Find(locationId) : null;
            if (stamp != null)
            {
                stamp.sprite = stop != null && stop.stamp != null ? stop.stamp : route != null ? route.emptyStamp : stamp.sprite;
                stamp.gameObject.SetActive(true);
                SetAlpha(stamp, 0f);
            }
            if (stampCaption != null)
            {
                stampCaption.text = stampCaptionText;
                stampCaption.gameObject.SetActive(true);
                stampCaption.alpha = 0f;
            }
            for (int i = 0; i < stars.Length; i++)
            {
                if (stars[i] == null) continue;
                stars[i].gameObject.SetActive(true);
                stars[i].color = theme != null ? DimStar() : Color.gray;
                stars[i].rectTransform.localScale = Vector3.one;
            }
            settleStars = count;
            settleStart = Time.unscaledTime;
            stampDone = false;
            if (count >= 3 && correctEffect != null && stars.Length > 1 && stars[1] != null) PlayEffect(stars[1].transform);
        }

        void OnChallengeClosed()
        {
            StopCountdown();
            ResetOptions();
            HideSettle();
            if (correctEffect != null) correctEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            // 题目超过 5 题的地标：下一轮重新随机抽题。
            if (quiz != null && GuideQuizDefaults.NeedsRedraw(QuizBank.Load())) GuideQuizDefaults.Reload(quiz);
        }

        /// <summary>结算页「查看进度」：打开进度页（与答题面板互斥，答题面板随之关闭）。</summary>
        public void OnProgressClicked()
        {
            if (PanelManager.Instance != null) PanelManager.Instance.Open(PanelManager.ProgressId);
        }

        // ------------------------------------------------------------ 界面

        void ResetOptions()
        {
            shaking = -1;
            popStart = -1f;
            popMark = null;
            for (int i = 0; i < options.Length; i++)
            {
                var option = options[i];
                if (option == null || option.button == null) continue;
                if (captured)
                {
                    PlaceAt((RectTransform)option.button.transform, homes[i]);
                    option.button.colors = baseColors[i];
                    if (option.label != null) option.label.color = baseLabelColors[i];
                }
                if (option.ring != null) option.ring.gameObject.SetActive(false);
                if (option.mark != null)
                {
                    option.mark.gameObject.SetActive(false);
                    option.mark.rectTransform.localScale = Vector3.one;
                }
            }
        }

        void HideSettle()
        {
            settleStart = -1f;
            stampDone = false;
            foreach (var star in stars)
                if (star != null) star.rectTransform.localScale = Vector3.one;
            if (stamp != null) SetAlpha(stamp, 0f);
            if (stampCaption != null) stampCaption.alpha = 0f;
        }

        /// <summary>进度点：答对绿、答错红、当前题金色、还没到的暗色。</summary>
        void RefreshDots(int current, int total)
        {
            for (int i = 0; i < dots.Length; i++)
            {
                var dot = dots[i];
                if (dot == null) continue;
                bool used = i < total;
                dot.gameObject.SetActive(used);
                if (!used || theme == null) continue;
                Color color;
                if (i < results.Count) color = results[i] ? theme.successColor : theme.errorColor;
                else if (i == current) color = theme.accentColor;
                else color = WithAlpha(theme.secondaryTextColor, 0.35f);
                dot.color = color;
                dot.rectTransform.localScale = Vector3.one * (i == current && i >= results.Count ? 1.25f : 1f);
            }
        }

        void PlayEffect(Transform anchor)
        {
            if (correctEffect == null || anchor == null) return;
            var effect = correctEffect.transform;
            var parent = effect.parent;
            Vector3 local = parent != null ? parent.InverseTransformPoint(anchor.position) : anchor.position;
            local.z = effectDepth;
            effect.localPosition = local;
            correctEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            correctEffect.Play(true);
            EffectPlayCount++;
        }

        void StartCountdown(float seconds)
        {
            countdownTotal = Mathf.Max(1f, seconds);
            countdownStart = Time.unscaledTime;
            if (countdownRoot != null) countdownRoot.SetActive(true);
            UpdateCountdown(0f);
        }

        void StopCountdown()
        {
            countdownStart = -1f;
            if (countdownRoot != null) countdownRoot.SetActive(false);
        }

        void UpdateCountdown(float elapsed)
        {
            float remaining = Mathf.Max(0f, countdownTotal - elapsed);
            if (countdownFill != null)
            {
                countdownFill.sizeDelta = new Vector2(countdownFullSize.x * remaining / countdownTotal, countdownFullSize.y);
                var image = countdownFill.GetComponent<Image>();
                if (image != null && theme != null) image.color = remaining <= 5f ? theme.errorColor : theme.accentColor;
            }
            if (footText != null) footText.text = string.Format(countdownFormat, Mathf.CeilToInt(remaining));
        }

        void Update()
        {
            float now = Time.unscaledTime;

            if (shaking >= 0 && shaking < options.Length && options[shaking] != null && options[shaking].button != null)
            {
                float t = (now - shakeStart) / Mathf.Max(0.01f, shakeSeconds);
                var rect = (RectTransform)options[shaking].button.transform;
                if (t >= 1f)
                {
                    PlaceAt(rect, homes[shaking]);
                    shaking = -1;
                }
                else rect.anchoredPosition = homes[shaking] + new Vector2(shakeAmplitude * (1f - t) * Mathf.Sin(t * shakeCycles * 2f * Mathf.PI), 0f);
            }

            if (popMark != null && popStart >= 0f)
            {
                float t = (now - popStart) / Mathf.Max(0.01f, popSeconds);
                popMark.rectTransform.localScale = Vector3.one * (t >= 1f ? 1f : Pop(t));
                if (t >= 1f) { popStart = -1f; popMark = null; }
            }

            if (countdownStart >= 0f)
            {
                bool running = quiz != null && quiz.quizChallengeRoot != null && quiz.quizChallengeRoot.activeInHierarchy && !quiz.HasAnswered && quiz.CurrentQuestion != null;
                if (!running) StopCountdown();
                else
                {
                    float elapsed = now - countdownStart;
                    UpdateCountdown(elapsed);
                    if (elapsed >= countdownTotal)
                    {
                        StopCountdown();
                        TimeoutCount++;
                        quiz.SelectAnswer(-1);
                    }
                }
            }

            if (settleStart >= 0f) AnimateSettle(now - settleStart);
        }

        /// <summary>结算：星星依次"弹"出来（点亮的从 1.6 倍缩回 1 倍），然后印章盖下去。</summary>
        void AnimateSettle(float elapsed)
        {
            for (int i = 0; i < stars.Length; i++)
            {
                var star = stars[i];
                if (star == null || i >= settleStars || theme == null) continue;
                float t = (elapsed - starDelay - i * starInterval) / Mathf.Max(0.01f, popSeconds);
                if (t < 0f) continue;
                t = Mathf.Clamp01(t);
                star.color = Color.Lerp(DimStar(), theme.accentColor, t);
                star.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.6f, 1f, EaseOut(t));
            }

            float s = Mathf.Clamp01((elapsed - stampDelay) / Mathf.Max(0.01f, popSeconds));
            if (elapsed >= stampDelay)
            {
                if (!stampDone)
                {
                    stampDone = true;
                    if (AudioFeedback.Play(TourSound.Stamp)) StampSoundCount++;
                }
                if (stamp != null)
                {
                    SetAlpha(stamp, s);
                    stamp.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.5f, 1f, EaseOut(s));
                }
                if (stampCaption != null) stampCaption.alpha = s;
            }
        }

        Color DimStar()
        {
            return WithAlpha(theme.secondaryTextColor, 0.3f);
        }

        static float Pop(float t)
        {
            // 0 → 1.25 → 1
            return t < 0.6f ? Mathf.Lerp(0.4f, 1.25f, t / 0.6f) : Mathf.Lerp(1.25f, 1f, (t - 0.6f) / 0.4f);
        }

        static float EaseOut(float t) { return 1f - (1f - t) * (1f - t); }

        /// <summary>
        /// 把选项放回原位，保证逐位相等。RectTransform.anchoredPosition 的赋值会忽略与当前值相差极小的改动
        /// （2026-10-19 实测：x = -176 时差 1e-4 被忽略、差 2e-4 生效）。抖动最后一帧落在结束前不到 1 ms 时，
        /// 选项只偏 1e-5 量级，直接赋原位不生效，选项就一直停在原位旁边。这时先挪开再放回。
        /// </summary>
        static void PlaceAt(RectTransform rect, Vector2 position)
        {
            rect.anchoredPosition = position;
            var now = rect.anchoredPosition;
            if (now.x == position.x && now.y == position.y) return;
            rect.anchoredPosition = position + Vector2.one;
            rect.anchoredPosition = position;
        }

        static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }

        static void SetAlpha(Graphic graphic, float alpha)
        {
            var color = graphic.color;
            color.a = alpha;
            graphic.color = color;
        }
    }
}

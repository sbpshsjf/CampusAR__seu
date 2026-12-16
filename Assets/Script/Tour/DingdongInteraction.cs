using System.Collections.Generic;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour
{
    /// <summary>
    /// 叮东和游客的互动（2026-10-24，用户要求）。运行时由 [RuntimeInitializeOnLoadMethod] 加到 AvatarPresenter 上，不改场景：
    /// - 提示：叮东出现 hintDelaySeconds 后，没在说话时头顶说「点击我可以摸摸我哦～」（hintCooldownSeconds 内只说一次，刚摸过不说）；
    /// - 摸摸：手柄射线点叮东（DingdongClickTarget + 触发器碰撞体）→ 从害羞 / 转圈 / 跳舞里挑一个（不连续重复），边做边说一句；
    ///   做完问「想做点什么呢？」并在主界面卡片区弹出选项（听讲解、问问题、答题挑战、看展品、看影像里当前能用的前 3 个，加「不用了」）；
    /// - 长时间没操作：idleSeconds 内没按过手柄、没点过按钮、叮东没在说话 → 挥手问要不要带你做点什么，同样弹出选项（两次之间至少 idleRepeatSeconds）；
    /// - 选项卡：点选项 = 照点导航栏同名按钮（PanelManager.OnNavClicked）；choiceSeconds 不选自动收起；打开面板、出现推荐问题卡或续播提示条时让开。
    ///   有面板开着、推荐问题卡显示着或者没有可选的操作时只说话、不弹卡；迎接（开始页 / 选择卡）时只提示先选地点。
    /// 研究日志：mascot_pet（反应）、mascot_offer（触发、选项）、mascot_choice（选了什么 / dismiss / timeout / hidden）。没有会话时不记。
    /// 说话有声音（2026-10-24）：每句都经 DingdongVoice 用阿里云龙铃说出来，气泡和声音同时出现；讲解或回答朗读正在出声时叮东不说话
    /// （只做动作、照样弹选项卡），免得两个声音叠在一起、或者出现没有声音的气泡。
    /// </summary>
    [DefaultExecutionOrder(1100)]
    [DisallowMultipleComponent]
    public sealed class DingdongInteraction : MonoBehaviour
    {
        public const string HintLine = "点击我可以摸摸我哦～";
        public const string PetAskLine = "想做点什么呢？我带你去～";
        public const string IdleAskLine = "好一会儿没动啦，要不要我带你做点什么？";
        public const string GreetLine = "先选一个地点吧，我带你出发！";
        public const string LaterLine = "有想做的，随时点我哦～";
        public const string GoLine = "好嘞，走起！";
        public const string ChoiceTitle = "想让叮东带你做什么？";
        public const string DismissLabel = "不用了";

        static readonly string[] ReactionLines = { "嘿嘿，被摸得有点害羞～", "好开心！给你转个圈～", "跳支舞给你看！" };
        static readonly KeyValuePair<string, string>[] Options =
        {
            new KeyValuePair<string, string>(PanelManager.NarrationId, "听讲解"),
            new KeyValuePair<string, string>(PanelManager.QaId, "问问题"),
            new KeyValuePair<string, string>(PanelManager.QuizId, "答题挑战"),
            new KeyValuePair<string, string>(PanelManager.ExhibitId, "看展品"),
            new KeyValuePair<string, string>(PanelManager.MediaId, "看影像"),
        };
        const int MaxOptions = 3;

        public static readonly Vector2 CardPosition = new Vector2(0f, -455f), CardSize = new Vector2(1040f, 200f);

        public float hintDelaySeconds = 2.5f;
        public float hintCooldownSeconds = 60f;
        public float idleSeconds = 45f;
        public float idleRepeatSeconds = 90f;
        public float choiceSeconds = 20f;
        public float lineSeconds = 3.5f;
        public float fadeSeconds = 0.25f;

        public AvatarPresenter presenter;
        public DingdongGuide dingdong;
        public DingdongVoice voice;

        /// <summary>叮东的全部台词（启动后先合成好）。</summary>
        public static IEnumerable<string> AllLines
        {
            get
            {
                foreach (var l in new[] { HintLine, PetAskLine, IdleAskLine, GreetLine, LaterLine, GoLine }) yield return l;
                foreach (var l in ReactionLines) yield return l;
                yield return SRTP.Tour.UI.ChatModeView.GreetLine; // 叮东对话问答（2026-10-25）
                yield return SRTP.Tour.UI.ChatModeView.NoSpeechLine;
                yield return SRTP.Tour.UI.ChatModeView.NoVoiceLine;
                yield return ObservationLine;
            }
        }

        /// <summary>编辑器回归时为 true：不主动提示、不在没操作时搭话（摸摸照常，回归不会去点叮东）。</summary>
        public static bool SuppressForTests;

        // 给排查用
        public bool ChoicesShowing { get { return card != null && card.activeSelf; } }
        public int PetCount { get; private set; }
        public int OfferCount { get; private set; }

        BoxCollider hitBox;
        int seenPresent = -1;
        float presentedAt;
        bool hintPending;
        float lastHintAt = -1000f, lastPetAt = -1000f, lastIdleOfferAt = -1000f, lastActivity;
        float seenPress = -1f;
        bool askAfterReaction;
        int lastReaction = -1;
        GameObject card;
        TMP_Text cardTitle;
        ResearchSession observationSession;
        const string QianId = "seu_qian_01";
        const string ObservationTrigger = "qian_observation";
        const string ObservationLine = "抬头看看，连接南北两栋楼的连廊在哪里？";
        CanvasGroup group;
        float cardShownAt;
        string cardTrigger = "";
        readonly List<Button> optionButtons = new List<Button>();
        Button dismissButton;
        InvitationCard invitation;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (FindObjectOfType<DingdongInteraction>() != null) return;
            var p = AvatarPresenter.Instance != null ? AvatarPresenter.Instance : FindObjectOfType<AvatarPresenter>();
            if (p == null || p.dingdong == null) return; // 旧的 Character1 数字人没有这些动作
            p.gameObject.AddComponent<DingdongInteraction>();
        }

        void Start()
        {
            if (presenter == null) presenter = GetComponent<AvatarPresenter>();
            if (dingdong == null && presenter != null) dingdong = presenter.dingdong;
            if (dingdong == null) { enabled = false; return; }
            invitation = FindObjectOfType<InvitationCard>(true);
            hitBox = dingdong.GetComponent<BoxCollider>();
            if (hitBox == null) hitBox = dingdong.gameObject.AddComponent<BoxCollider>();
            float h = presenter != null ? presenter.modelHeight : 1.1f; // 叮东面朝 +Z、脚底在原点
            hitBox.isTrigger = true;
            hitBox.center = new Vector3(0f, h * 0.5f, 0f);
            hitBox.size = new Vector3(h * 0.75f, h, h * 0.65f);
            var target = dingdong.GetComponent<DingdongClickTarget>();
            if (target == null) target = dingdong.gameObject.AddComponent<DingdongClickTarget>();
            target.owner = this;
            if (voice == null) voice = GetComponent<DingdongVoice>();
            if (voice == null) voice = gameObject.AddComponent<DingdongVoice>();
            voice.bubble = presenter != null ? presenter.bubble : null;
            voice.Prewarm(AllLines);
            lastActivity = Time.unscaledTime;
        }

        void OnEnable()
        {
            UIFeedback.Clicked += OnUiClicked;
        }

        void OnDisable()
        {
            UIFeedback.Clicked -= OnUiClicked;
            HideChoices("hidden");
        }

        void OnUiClicked(string buttonName) { lastActivity = Time.unscaledTime; }

        AvatarSpeechBubble Bubble { get { return presenter != null ? presenter.bubble : null; } }

        /// <summary>说一句（有声音）。讲解或回答朗读正在出声时不说。</summary>
        void Say(string line, float seconds)
        {
            if (OtherVoicePlaying()) return;
            if (voice != null) voice.Say(line, seconds);
            else if (Bubble != null) Bubble.Say(line, seconds);
        }

        static bool OtherVoicePlaying()
        {
            return NarrationPlayback.State == NarrationState.Playing || QAAnswerSpeech.AnySpeaking;
        }

        bool VoiceBusy { get { return voice != null && voice.Speaking; } }

        // ------------------------------------------------------------ 每帧

        void Update()
        {
            float now = Time.unscaledTime;
            bool shown = presenter != null && presenter.Shown && !AvatarPresenter.SuppressedByCinema;
            if (hitBox != null && hitBox.enabled != shown) hitBox.enabled = shown;
            TrackActivity(now);
            if (SuppressForTests) { lastActivity = now; hintPending = false; seenPresent = presenter != null ? presenter.PresentCount : -1; }
            if (!shown)
            {
                askAfterReaction = false;
                HideChoices("hidden");
                return;
            }

            if (presenter.InChat) // 叮东对话问答：对话中不提示「摸摸我」、不主动问、不弹选项卡（摸了照样做反应）
            {
                hintPending = false;
                askAfterReaction = false;
                lastActivity = now;
                HideChoices("hidden");
                return;
            }

            if (presenter.PresentCount != seenPresent)
            {
                seenPresent = presenter.PresentCount;
                presentedAt = now;
                hintPending = true;
            }
            var session = ResearchSession.Current;
            bool atQian = session != null && session.Condition == TourMode.Demo &&
                AppContext.I != null && AppContext.I.CurrentLocationId == QianId;
            if (ChoicesShowing && cardTrigger == ObservationTrigger && !atQian)
                HideChoices("left");
            if (atQian && observationSession != session && !SuppressForTests && !Blocked() &&
                !presenter.GreetMode && !ChoicesShowing && PanelManager.Instance != null &&
                PanelManager.Instance.IsAvailable(PanelManager.ExhibitId))
            {
                var options = new List<KeyValuePair<string, string>>
                {
                    new KeyValuePair<string, string>(PanelManager.ExhibitId, "看看老前工院")
                };
                if (ShowChoices(options, ObservationTrigger))
                {
                    observationSession = session;
                    hintPending = false;
                    lastActivity = now;
                    Say(ObservationLine, lineSeconds);
                }
            }
            if (hintPending && now - presentedAt >= hintDelaySeconds)
            {
                hintPending = false;
                if (now - lastHintAt >= hintCooldownSeconds && now - lastPetAt >= hintCooldownSeconds && Quiet())
                {
                    lastHintAt = now;
                    Say(HintLine, lineSeconds);
                }
            }

            if (askAfterReaction && !dingdong.Reacting && !VoiceBusy)   // 反应那句说完再问
            {
                askAfterReaction = false;
                Offer("pet");
            }

            if (!ChoicesShowing && now - lastActivity >= idleSeconds && now - lastIdleOfferAt >= idleRepeatSeconds && Quiet() && !PanelOpen())
            {
                lastIdleOfferAt = now;
                lastActivity = now;
                if (dingdong.Animator != null) dingdong.Animator.SetTrigger(DingdongGuide.WaveParam);
                Offer("idle");
            }

            if (ChoicesShowing)
            {
                if (Blocked()) HideChoices("hidden");
                else if (now - cardShownAt >= choiceSeconds) HideChoices("timeout");
                else if (group != null) group.alpha = fadeSeconds > 0f ? Mathf.Clamp01((now - cardShownAt) / fadeSeconds) : 1f;
            }
        }

        /// <summary>按过手柄、点过按钮、鼠标键盘（编辑器）、叮东在讲解或朗读（游客在听）都算有操作。</summary>
        void TrackActivity(float now)
        {
            if (PicoRuntimeBridge.LastPressTime > seenPress)
            {
                seenPress = PicoRuntimeBridge.LastPressTime;
                lastActivity = now;
            }
            if (dingdong.Talking) lastActivity = now;
#if UNITY_EDITOR
            try { if (Input.anyKeyDown) lastActivity = now; }
            catch (System.InvalidOperationException) { } // 只开了新输入系统
#endif
        }

        /// <summary>叮东现在可以开口：没在讲解 / 朗读、没在做反应、头顶没有别的话。</summary>
        bool Quiet()
        {
            var b = Bubble;
            return !dingdong.Talking && !dingdong.Reacting && (b == null || !b.Saying);
        }

        static bool PanelOpen()
        {
            var manager = PanelManager.Instance;
            return manager != null && manager.CurrentId.Length > 0;
        }

        /// <summary>选项卡要让开：有面板开着、推荐问题卡或续播提示条显示着（它们在同一块区域）。</summary>
        bool Blocked()
        {
            return PanelOpen() || (invitation != null && invitation.Showing) || NarrationResumePrompt.Showing;
        }

        // ------------------------------------------------------------ 摸摸

        /// <summary>游客点了叮东：做一个反应，做完再问想做什么。</summary>
        public void Pet()
        {
            if (!enabled || presenter == null || !presenter.Shown || dingdong == null || dingdong.Reacting) return;
            int next = lastReaction < 0 ? Random.Range(0, 3) : (lastReaction + 1 + Random.Range(0, 2)) % 3; // 三选一，不与上一个相同
            var kind = (DingdongGuide.Reaction)next;
            if (!dingdong.PlayReaction(kind)) return;
            lastReaction = next;
            float now = Time.unscaledTime;
            lastPetAt = now;
            lastActivity = now;
            hintPending = false;
            PetCount++;
            HideChoices("pet");
            Say(ReactionLines[next], (kind == DingdongGuide.Reaction.Shy ? dingdong.shySeconds : kind == DingdongGuide.Reaction.Spin ? dingdong.spinSeconds : dingdong.danceSeconds) + 0.3f);
            askAfterReaction = true;
            ResearchLog.Write("mascot_pet", "reaction", kind.ToString().ToLowerInvariant());
        }

        // ------------------------------------------------------------ 问想做什么

        void Offer(string trigger)
        {
            OfferCount++;
            if (presenter.GreetMode)
            {
                Say(GreetLine, lineSeconds);
                ResearchLog.Write("mascot_offer", "trigger", trigger, "options", "", "card", "false");
                return;
            }
            var options = AvailableOptions();
            if (options.Count == 0 || Blocked() || !ShowChoices(options, trigger))
            {
                Say(trigger == "pet" ? LaterLine : IdleAskLine, lineSeconds);
                ResearchLog.Write("mascot_offer", "trigger", trigger, "options", "", "card", "false");
                return;
            }
            Say(trigger == "pet" ? PetAskLine : IdleAskLine, choiceSeconds);
            var ids = new List<string>();
            foreach (var o in options) ids.Add(o.Key);
            ResearchLog.Write("mascot_offer", "trigger", trigger, "options", string.Join("|", ids.ToArray()), "card", "true");
        }

        /// <summary>当前能用的操作：导航栏上有（没被组别隐藏）、可用；讲解正在播时不推「听讲解」。最多 MaxOptions 个。公开给回归检查（B 组详情资料卡）。</summary>
        public static List<KeyValuePair<string, string>> AvailableOptions()
        {
            var list = new List<KeyValuePair<string, string>>();
            var manager = PanelManager.Instance;
            if (manager == null) return list;
            foreach (var o in Options)
            {
                if (list.Count >= MaxOptions) break;
                if (PanelManager.NavFilter != null && !PanelManager.NavFilter(o.Key)) continue;
                if (!manager.IsAvailable(o.Key)) continue;
                if (o.Key == PanelManager.NarrationId && NarrationPlayback.State == NarrationState.Playing) continue;
                list.Add(o);
            }
            return list;
        }

        void OnOptionClicked(string id)
        {
            if (cardTrigger == ObservationTrigger && (ResearchSession.Current != observationSession ||
                AppContext.I == null || AppContext.I.CurrentLocationId != QianId))
            {
                HideChoices("left");
                return;
            }
            HideChoices(id);
            if (dingdong != null && dingdong.Animator != null) dingdong.Animator.SetTrigger(DingdongGuide.NodParam);
            Say(GoLine, 1.5f);
            if (PanelManager.Instance != null) PanelManager.Instance.OnNavClicked(id);
        }

        void OnDismissClicked()
        {
            HideChoices("dismiss");
            Say(LaterLine, lineSeconds);
        }

        void HideChoices(string outcome)
        {
            if (!ChoicesShowing) return;
            card.SetActive(false);
            ResearchLog.Write("mascot_choice", "trigger", cardTrigger, "choice", outcome ?? "");
        }

        // ------------------------------------------------------------ 选项卡（运行时搭，样式取 UITheme）

        bool ShowChoices(List<KeyValuePair<string, string>> options, string trigger)
        {
            if (card == null && !BuildCard()) return false;
            bool observation = trigger == ObservationTrigger;
            cardTitle.text = observation ? ObservationLine : ChoiceTitle;
            float optionWidth = observation ? 320f : 220f, dismissWidth = 160f, gap = 16f;
            float total = options.Count * optionWidth + dismissWidth + options.Count * gap;
            float x = -total / 2f;
            for (int i = 0; i < optionButtons.Count; i++)
            {
                var b = optionButtons[i];
                bool on = i < options.Count;
                b.gameObject.SetActive(on);
                if (!on) continue;
                string id = options[i].Key;
                b.onClick.RemoveAllListeners();
                b.onClick.AddListener(() => OnOptionClicked(id));
                SetLabel(b, options[i].Value);
                Place(b.transform, new Vector2(x + optionWidth / 2f, -40f), new Vector2(optionWidth, 72f));
                x += optionWidth + gap;
            }
            Place(dismissButton.transform, new Vector2(x + dismissWidth / 2f, -40f), new Vector2(dismissWidth, 72f));
            card.transform.SetAsLastSibling(); // 画在面板之上
            card.SetActive(true);
            if (!card.activeInHierarchy) { card.SetActive(false); return false; }
            cardShownAt = Time.unscaledTime;
            cardTrigger = trigger;
            if (group != null) group.alpha = fadeSeconds > 0f ? 0f : 1f;
            return true;
        }

        bool BuildCard()
        {
            var manager = PanelManager.Instance;
            var canvas = manager != null ? manager.GetComponentInParent<Canvas>() : null;
            if (canvas != null) canvas = canvas.rootCanvas;
            if (canvas == null) canvas = FindObjectOfType<Canvas>();
            if (canvas == null) return false;
            var theme = manager != null ? manager.theme : null;
            var anyText = canvas.GetComponentInChildren<TMP_Text>(true);
            var font = theme != null && theme.bodyFont != null ? theme.bodyFont : anyText != null ? anyText.font : null;

            card = new GameObject("DingdongChoiceCard", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            card.layer = canvas.gameObject.layer;
            card.transform.SetParent(canvas.transform, false);
            Place(card.transform, CardPosition, CardSize);
            var image = card.GetComponent<Image>();
            if (theme != null && theme.panelSprite != null) { image.sprite = theme.panelSprite; image.type = Image.Type.Sliced; image.color = Color.white; }
            else image.color = new Color32(0x0F, 0x1E, 0x33, 217);
            image.raycastTarget = false;
            group = card.GetComponent<CanvasGroup>();

            cardTitle = NewText(card.transform, "Title", ChoiceTitle, font, theme != null ? theme.bodySize : 32f, theme != null ? theme.textColor : Color.white, FontStyles.Normal);
            Place(cardTitle.transform, new Vector2(0f, 50f), new Vector2(980f, 56f));

            for (int i = 0; i < MaxOptions; i++) optionButtons.Add(NewButton(card.transform, "DingdongOption" + (i + 1), "", font, theme, true));
            dismissButton = NewButton(card.transform, "DingdongDismiss", DismissLabel, font, theme, false);
            dismissButton.onClick.AddListener(OnDismissClicked);
            card.SetActive(false);
            return true;
        }

        static TMP_Text NewText(Transform parent, string name, string text, TMP_FontAsset font, float size, Color color, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = style;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        static Button NewButton(Transform parent, string name, string label, TMP_FontAsset font, UITheme theme, bool primary)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            if (theme != null && theme.roundSprite != null) { image.sprite = theme.roundSprite; image.type = Image.Type.Sliced; }
            image.color = Color.white;
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            if (theme != null) button.colors = theme.MakeColorBlock(primary ? theme.primaryButton : theme.secondaryButton, button.colors);
            var text = NewText(go.transform, "Label", label, font, theme != null ? theme.buttonLabelSize : 32f,
                theme != null ? (primary ? theme.primaryButton.label : theme.secondaryButton.label) : Color.white, FontStyles.Bold);
            var rt = (RectTransform)text.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            if (theme != null) go.AddComponent<UIFeedback>().theme = theme;
            return button;
        }

        static void SetLabel(Button button, string text)
        {
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = text;
        }

        static void Place(Transform t, Vector2 position, Vector2 size)
        {
            var rt = t as RectTransform;
            if (rt == null) return;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }
    }
}

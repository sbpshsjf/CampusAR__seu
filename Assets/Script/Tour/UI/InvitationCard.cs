using System;
using System.Collections.Generic;
using SRTP.Tour.Research;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// C 组的推荐问题卡（A/B/C 2026-10-17，方案 §6.2–6.5，草图 ④⑤⑥⑦）。同一个卡片物体，两种内容、两种位置：
    /// - 起始问题（只在主界面）：第 1 步「想从哪方面了解「X」？」+ 类别按钮；点类别进第 2 步，显示该类别的具体问题和「问这个」「换一类」。
    ///   每点一次类别或「换一类」截止时间重新开始。
    /// - 追问：「接着问」+ 问句 +「问这个」「跳过此问」「关闭」；问答面板开着时贴在面板下方（两行），否则在主界面（三行）。
    /// 两种都有「暂停本站邀请」「全程安静」。终态只有一个：accept / skip / close / timeout / cancel（第一次有效，之后的点击都忽略），
    /// 由 Closed 事件告诉 SupportController；点「问这个」时已到截止时间按超时处理。卡片只管显示和终态，后续动作由 SupportController 做。
    /// 2026-10-24：追问卡的截止时间是无穷大（不超时），面板开关时用 Move 换位置。
    /// 叮东对话问答（2026-10-25）：和叮东对话时追问卡在叮东右侧。
    /// 追问卡换一个（2026-10-28）：按钮只有「问这个 / 换一个 / 不用了」（对话时竖排的竖长卡，主界面 / 面板下方横排）；去掉「暂停本站邀请」「全程安静」，
    /// 起始卡的「跳过」改叫「不用了」。「换一个」先以 swap 结束当前卡，再进入思考中（Showing 仍为真、InvitationId 为空）并发 SwapRequested；
    /// SupportController 用 ShowSwapResult 显示新题或恢复上一题。思考中被取消只收起卡片，不再触发 Closed。
    /// </summary>
    public sealed class InvitationCard : MonoBehaviour
    {
        public const string OutcomeAccept = "accept", OutcomeSkip = "skip", OutcomeClose = "close", OutcomeTimeout = "timeout", OutcomeCancel = "cancel", OutcomeSwap = "swap";
        public const string ReasonSitePause = "site_pause", ReasonGlobalQuiet = "global_quiet", ReasonPanelOpened = "panel_opened", ReasonPanelClosed = "panel_closed";
        public const string FollowupTag = "接着问", SkipStarterLabel = "不用了";
        public const string AcceptLabel = "问这个", SwapLabel = "换一个", DeclineLabel = "不用了", ThinkingText = "叮东在想下一个问题...", RestoredNote = "没想到别的，先看看这个吧", SwapsLeftFormat = "还能换 {0} 次";

        public enum Placement { Main, Panel, Chat }
        public enum Kind { Starter, Followup }

        public static readonly Vector2 MainPosition = new Vector2(0f, -455f), MainSize = new Vector2(1040f, 240f);
        public static readonly Vector2 StarterStep2Position = new Vector2(0f, -440f), StarterStep2Size = new Vector2(1040f, 290f);
        public static readonly Vector2 PanelPosition = new Vector2(0f, -522f), PanelSize = new Vector2(1040f, 176f);
        /// <summary>追问卡换一个（草稿 2 08A）：对话时竖长卡的中心（Canvas 坐标 = Question 本地 (600, −110) + (0, −100)）和尺寸，不缩放。</summary>
        public static readonly Vector2 ChatPosition = new Vector2(600f, -210f), ChatSize = new Vector2(480f, 560f);

        public GameObject card;
        public CanvasGroup group;
        [Tooltip("卡片的底板（位置和尺寸随内容、位置变化）")]
        public RectTransform frame;
        public GameObject tagRoot;
        public TMP_Text tagText;
        [Tooltip("第一行：起始卡的题头、第 2 步的问句、追问的问句")]
        public TMP_Text headText;
        public Image headIcon;
        [Tooltip("起始卡的类别按钮（3 个）")]
        public Button[] categoryButtons = new Button[0];
        public Button acceptButton, backButton, skipButton, closeButton, pauseSiteButton, quietButton;
        [Header("追问卡换一个（2026-10-28）")]
        public Button swapButton;
        [Tooltip("「换一个」按钮里的「还能换 N 次」（只在对话时显示）")]
        public TMP_Text swapCountText;
        [Tooltip("思考中的三个金点（只在对话时显示）")]
        public GameObject thinkingDots;
        public TMP_Text noteText;
        public float fadeSeconds = 0.3f;

        /// <summary>终态：invitationId、outcome、reason。</summary>
        public event Action<string, string, string> Closed;
        /// <summary>起始卡上点了一个类别：invitationId、entryId。</summary>
        public event Action<string, string> CategoryBrowsed;
        /// <summary>追问卡点了「换一个」：被换掉的 invitationId（它已以 swap 结束）。</summary>
        public event Action<string> SwapRequested;

        /// <summary>点了「换一个」、新题还没回来。</summary>
        public bool Thinking { get; private set; }
        /// <summary>本轮还能换几次。</summary>
        public int SwapsLeft { get; private set; }
        /// <summary>换题失败，恢复了上一题。</summary>
        public bool Restored { get; private set; }

        public bool Showing { get; private set; }
        public string InvitationId { get; private set; } = "";
        public Kind CurrentKind { get; private set; }
        public Placement CurrentPlacement { get; private set; }
        /// <summary>起始卡：1 = 选类别，2 = 看具体问题；追问卡恒为 1。</summary>
        public int Step { get; private set; } = 1;
        public string SelectedEntryId { get; private set; } = "";
        public IList<StarterDef> Starters { get; private set; } = new List<StarterDef>();
        public string PlaceName { get; private set; } = "";
        public string FollowupQuestion { get; private set; } = "";
        public double Deadline { get; private set; } = double.PositiveInfinity;
        /// <summary>最近一张卡的终态（回归检查用）；显示中为空串。</summary>
        public string LastOutcome { get; private set; } = "";
        public string LastReason { get; private set; } = "";

        double timeoutSeconds;
        float shownAt;

        void Awake()
        {
            if (card != null) card.SetActive(false);
        }

        void OnDisable()
        {
            ResearchChannel.InvitationCardShowing = false;
        }

        void Update()
        {
            if (Showing && group != null) group.alpha = fadeSeconds > 0f ? Mathf.Clamp01((Time.unscaledTime - shownAt) / fadeSeconds) : 1f;
        }

        // ------------------------------------------------------------ 显示

        /// <summary>起始问题卡（只在主界面）。没有可推的问题或卡片物体没能真正显示时返回 false、不算显示。</summary>
        public bool ShowStarter(IList<StarterDef> starters, string placeName, string invitationId, double deadline)
        {
            if (card == null || Showing || starters == null || starters.Count == 0) return false;
            CurrentKind = Kind.Starter;
            CurrentPlacement = Placement.Main;
            Starters = new List<StarterDef>(starters);
            PlaceName = placeName ?? "";
            FollowupQuestion = "";
            return Open(invitationId, deadline);
        }

        /// <summary>追问卡（主界面或问答面板下方）。</summary>
        public bool ShowFollowup(string question, string invitationId, double deadline, Placement placement, int swapsLeft = 0)
        {
            if (card == null || Showing || string.IsNullOrEmpty(question)) return false;
            CurrentKind = Kind.Followup;
            CurrentPlacement = placement;
            Starters = new List<StarterDef>();
            FollowupQuestion = question;
            SwapsLeft = Math.Max(0, swapsLeft);
            return Open(invitationId, deadline);
        }

        /// <summary>
        /// 进入问答（和叮东对话）时的起始问题卡（2026-10-28）：对话位置的竖长卡，显示 entryId 那一条（标签是它的分类），
        /// 按钮「问这个 / 换一个 / 不用了」（「不用了」= skipButton，终态 skip）。不超时。
        /// </summary>
        public bool ShowChatStarter(IList<StarterDef> starters, string entryId, string placeName, string invitationId, int swapsLeft)
        {
            if (card == null || Showing || starters == null || starters.Count == 0) return false;
            CurrentKind = Kind.Starter;
            CurrentPlacement = Placement.Chat;
            Starters = new List<StarterDef>(starters);
            PlaceName = placeName ?? "";
            FollowupQuestion = "";
            SwapsLeft = Math.Max(0, swapsLeft);
            if (!Open(invitationId, double.PositiveInfinity)) return false;
            Step = 2;
            SelectedEntryId = entryId ?? "";
            Layout();
            SetButtons(true);
            return true;
        }

        /// <summary>对话位置的起始问题卡。</summary>
        public bool ChatStarter { get { return CurrentKind == Kind.Starter && CurrentPlacement == Placement.Chat; } }

        /// <summary>换题结果（只在思考中有效）：显示新题（restored = false）或恢复上一题（restored = true，不能再换），新的 invitationId。起始问题卡另给 entryId。</summary>
        public bool ShowSwapResult(string question, string invitationId, int swapsLeft, bool restored, string entryId = null)
        {
            if (!Showing || !Thinking || string.IsNullOrEmpty(question)) return false;
            if (entryId != null) SelectedEntryId = entryId;
            Thinking = false;
            Restored = restored;
            SwapsLeft = restored ? 0 : Math.Max(0, swapsLeft);
            FollowupQuestion = question;
            InvitationId = invitationId ?? "";
            LastOutcome = "";
            LastReason = "";
            Layout();
            SetButtons(true);
            return true;
        }

        bool Open(string invitationId, double deadline)
        {
            Step = 1;
            SelectedEntryId = "";
            Thinking = false;
            Restored = false;
            card.SetActive(true);
            if (!card.activeInHierarchy)
            {
                card.SetActive(false);
                return false;
            }
            Layout(); // 显示后再排：隐藏时 TMP 量不出文字宽度，图标和文字会叠在一起
            Showing = true;
            InvitationId = invitationId ?? "";
            Deadline = deadline;
            timeoutSeconds = Math.Max(0.0, deadline - ResearchClock.Now);
            LastOutcome = "";
            LastReason = "";
            shownAt = Time.unscaledTime;
            if (group != null) group.alpha = fadeSeconds > 0f ? 0f : 1f;
            SetButtons(true);
            ResearchChannel.InvitationCardShowing = true;
            return true;
        }

        public void ExtendDeadline(double deadline)
        {
            if (Showing) Deadline = deadline;
        }

        /// <summary>追问卡换位置（面板开关时：主界面 ↔ 面板下方），不算终态、不重新淡入。起始问题卡只在主界面，不动。</summary>
        public void Move(Placement placement)
        {
            if (!Showing || CurrentKind != Kind.Followup || CurrentPlacement == placement) return;
            CurrentPlacement = placement;
            Layout();
        }

        // ------------------------------------------------------------ 终态

        public void Timeout() { Close(OutcomeTimeout, OutcomeTimeout); }
        public void Cancel(string reason) { Close(OutcomeCancel, string.IsNullOrEmpty(reason) ? "cancel" : reason); }

        void Close(string outcome, string reason)
        {
            if (!Showing) return; // 终态唯一
            bool thinking = Thinking;
            Showing = false;
            Thinking = false;
            LastOutcome = outcome;
            LastReason = reason;
            SetButtons(false);
            if (card != null) card.SetActive(false);
            ResearchChannel.InvitationCardShowing = false;
            if (thinking) return; // 思考中：旧卡已以 swap 结束，只收起
            if (Closed != null)
            {
                try { Closed(InvitationId, outcome, reason); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        void SetButtons(bool on)
        {
            foreach (var b in AllButtons())
                if (b != null) b.interactable = on && !Thinking;
            if (swapButton != null) swapButton.interactable = on && !Thinking && SwapsLeft > 0 && !Restored;
        }

        IEnumerable<Button> AllButtons()
        {
            foreach (var b in categoryButtons) yield return b;
            yield return acceptButton;
            yield return backButton;
            yield return skipButton;
            yield return closeButton;
            yield return pauseSiteButton;
            yield return quietButton;
            yield return swapButton;
        }

        // ------------------------------------------------------------ 按钮

        /// <summary>起始卡第 1 步的类别按钮（参数是按钮序号 0、1、2）：进第 2 步，截止时间重新开始。连点只算一次。</summary>
        public void OnCategoryClicked(string index)
        {
            int i;
            if (!Showing || CurrentKind != Kind.Starter || Step != 1 || !int.TryParse(index, out i) || i < 0 || i >= Starters.Count) return;
            SelectedEntryId = Starters[i].entryId;
            Step = 2;
            Deadline = ResearchClock.Now + timeoutSeconds;
            Layout();
            if (CategoryBrowsed != null)
            {
                try { CategoryBrowsed(InvitationId, SelectedEntryId); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        /// <summary>第 2 步的「换一类」：回到第 1 步，截止时间重新开始。</summary>
        public void OnBackClicked()
        {
            if (!Showing || CurrentKind != Kind.Starter || Step != 2) return;
            Step = 1;
            SelectedEntryId = "";
            Deadline = ResearchClock.Now + timeoutSeconds;
            Layout();
        }

        public void OnAcceptClicked()
        {
            if (!Showing || Thinking) return;
            if (ResearchClock.Now >= Deadline) { Timeout(); return; } // 点击时已到截止时间按超时处理
            if (CurrentKind == Kind.Starter && Step != 2) return;
            Close(OutcomeAccept, OutcomeAccept);
        }

        public void OnSkipClicked() { if (!Thinking) Close(OutcomeSkip, OutcomeSkip); }
        public void OnCloseClicked() { if (!Thinking) Close(OutcomeClose, OutcomeClose); }

        /// <summary>「换一个」：先以 swap 结束当前卡（Closed），再进入思考中，最后发 SwapRequested（参数是被换掉的卡）。</summary>
        public void OnSwapClicked()
        {
            if (!Showing || Thinking || (CurrentKind != Kind.Followup && !ChatStarter) || SwapsLeft <= 0 || Restored) return;
            string old = InvitationId;
            LastOutcome = OutcomeSwap;
            LastReason = OutcomeSwap;
            if (Closed != null)
            {
                try { Closed(old, OutcomeSwap, OutcomeSwap); }
                catch (Exception e) { Debug.LogException(e); }
            }
            if (!Showing) return; // 订阅方已经收起了卡片
            Thinking = true;
            InvitationId = "";
            Layout();
            SetButtons(true);
            if (SwapRequested != null)
            {
                try { SwapRequested(old); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
        public void OnPauseSiteClicked() { Cancel(ReasonSitePause); }
        public void OnQuietClicked() { Cancel(ReasonGlobalQuiet); }

        /// <summary>当前选中的起始问题（第 2 步）；没有时为 null。</summary>
        public StarterDef SelectedStarter
        {
            get
            {
                foreach (var s in Starters)
                    if (s != null && s.entryId == SelectedEntryId) return s;
                return null;
            }
        }

        // ------------------------------------------------------------ 排版（设计单位；底板中心为原点）

        void Layout()
        {
            bool starter = CurrentKind == Kind.Starter;
            bool chat = CurrentPlacement == Placement.Chat; // 追问卡，或进入问答时的起始问题卡（ShowChatStarter）
            bool panel = !starter && CurrentPlacement == Placement.Panel;
            if (frame != null)
            {
                if (chat) { frame.anchoredPosition = ChatPosition; frame.sizeDelta = ChatSize; }
                else if (starter && Step == 2) { frame.anchoredPosition = StarterStep2Position; frame.sizeDelta = StarterStep2Size; }
                else if (panel) { frame.anchoredPosition = PanelPosition; frame.sizeDelta = PanelSize; }
                else { frame.anchoredPosition = MainPosition; frame.sizeDelta = MainSize; }
                frame.localScale = Vector3.one;
            }
            // 题头 / 问句、标签、图标
            bool tag = !starter || Step == 2;
            if (tagRoot != null) tagRoot.SetActive(tag);
            if (tagText != null) tagText.text = starter ? (SelectedStarter != null ? SelectedStarter.category : "") : FollowupTag;
            if (headIcon != null) headIcon.gameObject.SetActive(starter && Step == 1);
            if (headText != null)
                headText.text = starter ? (Step == 1 ? "想从哪方面了解「" + PlaceName + "」？" : (SelectedStarter != null ? SelectedStarter.question : "")) : Thinking ? ThinkingText : FollowupQuestion;
            float headY = panel ? 44f : starter && Step == 2 ? 54f : 82f;
            if (tagRoot != null)
            {
                if (chat) Place(tagRoot.transform, new Vector2(-152f, 230f), new Vector2(120f, 44f));
                else Place(tagRoot.transform, new Vector2(starter ? -400f : -440f, starter && Step == 2 ? 108f : headY), new Vector2(starter ? 150f : 120f, 44f));
            }
            // 问句最长 40 字：字号 36 放不下时自动缩小、最多两行（场景里开了 autoSize 和换行）。Full 字体行高约 1.45 倍字号，
            // 两行要 80 高；文字上下居中，一行时位置不变
            if (headText != null)
            {
                if (chat) Place(headText.transform, new Vector2(0f, 130f), new Vector2(424f, 120f)); // 最多 3 行
                else if (starter && Step == 1) Place(headText.transform, new Vector2(30f, headY), new Vector2(920f, 80f));
                else if (starter) Place(headText.transform, new Vector2(0f, headY), new Vector2(980f, 80f));
                else Place(headText.transform, new Vector2(74f, headY), new Vector2(860f, 80f));
            }
            if (headIcon != null) Place(headIcon.transform, new Vector2(-478f, headY), new Vector2(44f, 44f));

            // 类别按钮（起始卡第 1 步）：可推几条就显示几个，居中排
            int n = starter && Step == 1 ? Mathf.Min(Starters.Count, categoryButtons.Length) : 0;
            for (int i = 0; i < categoryButtons.Length; i++)
            {
                var b = categoryButtons[i];
                if (b == null) continue;
                bool on = i < n;
                if (b.gameObject.activeSelf != on) b.gameObject.SetActive(on);
                if (!on) continue;
                Place(b.transform, new Vector2((i - (n - 1) / 2f) * 260f, 8f), new Vector2(240f, 72f));
                SetLabel(b, Starters[i].category);
            }

            // 按钮（追问卡换一个 2026-10-28：没有暂停本站邀请 / 全程安静；追问卡只有问这个 / 换一个 / 不用了）
            Show(acceptButton, (starter && Step == 2) || !starter);
            Show(backButton, starter && Step == 2 && !chat); // 对话位置的起始问题卡用「换一个」，没有「换一类」
            Show(skipButton, starter);
            Show(closeButton, !starter);
            Show(swapButton, !starter || chat);
            Show(pauseSiteButton, false);
            Show(quietButton, false);
            bool note = !starter && Restored && !panel;
            if (noteText != null)
            {
                noteText.gameObject.SetActive(note);
                if (note) noteText.text = RestoredNote;
            }
            if (thinkingDots != null) thinkingDots.SetActive(chat && Thinking);
            if (swapCountText != null)
            {
                bool count = chat && !Thinking && SwapsLeft > 0 && !Restored;
                swapCountText.gameObject.SetActive(count);
                if (count) swapCountText.text = string.Format(SwapsLeftFormat, SwapsLeft);
            }
            if (starter && !chat)
            {
                // 第 2 步主行与「不用了」同一行左对齐，上下隔 18
                float rowY = Step == 2 ? -104f : -76f;
                if (Step == 2) { Place(acceptButton, new Vector2(-314f, -18f), new Vector2(240f, 72f)); Place(backButton, new Vector2(-58f, -18f), new Vector2(240f, 72f)); }
                Place(skipButton, new Vector2(-354f, rowY), new Vector2(160f, 64f));
                SetLabel(skipButton, SkipStarterLabel);
            }
            else
            {
                if (chat)
                {
                    // 叮东右侧竖长卡（草稿 2）：三个 424×72 竖排、间距 16
                    Place(acceptButton, new Vector2(0f, -40f), new Vector2(424f, 72f));
                    Place(swapButton, new Vector2(0f, -128f), new Vector2(424f, 72f));
                    Place(starter ? skipButton : closeButton, new Vector2(0f, -216f), new Vector2(424f, 72f)); // 起始问题卡的「不用了」记 skip
                    if (noteText != null) Place(noteText.transform, new Vector2(0f, 40f), new Vector2(424f, 40f));
                    if (thinkingDots != null) Place(thinkingDots.transform, new Vector2(0f, 180f), new Vector2(140f, 32f));
                    if (swapCountText != null) Place(swapCountText.transform, new Vector2(140f, -128f), new Vector2(120f, 40f)); // 卡片下、盖在「换一个」右侧
                }
                else if (panel)
                {
                    // 一行三个 200×64、间距 16（-360～272）
                    Place(acceptButton, new Vector2(-260f, -42f), new Vector2(200f, 64f));
                    Place(swapButton, new Vector2(-44f, -42f), new Vector2(200f, 64f));
                    Place(closeButton, new Vector2(172f, -42f), new Vector2(200f, 64f));
                }
                else
                {
                    Place(acceptButton, new Vector2(-330f, 8f), new Vector2(240f, 72f));
                    Place(swapButton, new Vector2(-74f, 8f), new Vector2(240f, 72f));
                    Place(closeButton, new Vector2(182f, 8f), new Vector2(240f, 72f));
                    if (noteText != null) Place(noteText.transform, new Vector2(0f, -76f), new Vector2(640f, 52f));
                }
                SetLabel(acceptButton, AcceptLabel);
                SetLabel(swapButton, SwapLabel);
                SetLabel(closeButton, DeclineLabel);
                SetLabel(skipButton, DeclineLabel);
            }
            foreach (var b in AllButtons()) CenterIconLabel(b);
        }

        static void Show(Button button, bool on)
        {
            if (button != null && button.gameObject.activeSelf != on) button.gameObject.SetActive(on);
        }

        static void Place(Button button, Vector2 position, Vector2 size)
        {
            if (button != null) Place(button.transform, position, size);
        }

        static void Place(Transform t, Vector2 position, Vector2 size)
        {
            var rt = t as RectTransform;
            if (rt == null) return;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        /// <summary>按钮上的文字（按钮下名为 Label 的 TMP，没有就取第一个 TMP）。图标的居中在 Layout 最后统一做。</summary>
        static void SetLabel(Button button, string text)
        {
            if (button == null) return;
            var t = button.transform.Find("Label");
            var label = t != null ? t.GetComponent<TMP_Text>() : button.GetComponentInChildren<TMP_Text>(true);
            if (label != null && label.text != text) label.text = text;
        }

        /// <summary>有图标（子物体 Icon）和 Label 的按钮：按文字实际宽度把图标和文字整体居中（图标与文字隔 12）。</summary>
        static void CenterIconLabel(Button button)
        {
            if (button == null || !button.gameObject.activeInHierarchy) return;
            var icon = button.transform.Find("Icon") as RectTransform;
            var t = button.transform.Find("Label");
            var label = t != null ? t.GetComponent<TMP_Text>() : null;
            if (icon == null || label == null) return;
            var labelRect = label.rectTransform;
            float iconWidth = icon.sizeDelta.x;
            float labelWidth = label.GetPreferredValues(label.text).x;
            float content = iconWidth + 12f + labelWidth;
            icon.anchoredPosition = new Vector2(-content / 2f + iconWidth / 2f, 0f);
            labelRect.anchoredPosition = new Vector2(content / 2f - labelWidth / 2f, 0f);
            labelRect.sizeDelta = new Vector2(labelWidth + 8f, labelRect.sizeDelta.y);
        }
    }
}

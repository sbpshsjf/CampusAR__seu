using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 主界面的面板管理：底部导航按钮的可用状态和高亮、中央面板的互斥、关闭按钮。
    ///
    /// 不复制业务逻辑：打开和关闭一律通过既有按钮的 onClick（例如"开始问答挑战""播放影像""结束播放"）
    /// 或 NarrationManager 的公开方法（经 NarrationPlayback）完成。既有脚本仍然可以自己用 SetActive 开关面板，
    /// 这里每帧根据面板的激活状态同步高亮，并关掉多余的面板。
    /// A/C 实验（2026-10-16）：面板实际打开 / 关闭时触发 PanelOpened / PanelClosed，关闭带原因（user_close = 面板的「关闭」按钮，
    /// user_nav = 再点导航栏同一个按钮，exclusive = 打开别的面板被互斥关掉，其他原因由调用方给出，例如 leave；面板自己关掉的记 external）。
    /// 导览会话里问答也要先选地点（没有地点时禁用，提示「请先选择地点」）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PanelManager : MonoBehaviour
    {
        public const string NarrationId = "narration";
        public const string DetailId = "detail"; // 任务 6：地标详情
        public const string QaId = "qa";
        public const string QuizId = "quiz";
        public const string MediaId = "media";
        public const string ProgressId = "progress";
        public const string HelpId = "help";
        public const string SummaryId = "summary"; // 任务 8：完成总结，不在导航栏上，只参与面板互斥
        // 任务 12：导航栏「帮助」换成「设置」；新手引导（help）不在导航栏上了，从设置面板的「新手引导」打开。
        public const string SettingsId = "settings";
        public const string ExhibitId = "exhibit"; // 地标互动展品（2026-10-19）：底部导航「互动」

        public enum Availability
        {
            Always,         // 始终可用（实际能否打开由既有逻辑决定）
            NeedsLocation,  // 识别到地标才可用
            NeedsNarration, // 识别到地标且有讲解音频；讲解在播或暂停着、或讲解面板开着时也可用
            NeedsVideo,     // 识别到地标且该地标有视频
            Never,          // 占位，后续任务实现
        }

        [Serializable]
        public sealed class Entry
        {
            public string id;
            public Button navButton;
            public Graphic icon;
            public TMP_Text label;
            public Availability availability;
            [Tooltip("这个入口对应的面板根物体；没有面板的入口留空")]
            public GameObject panel;
            [Tooltip("打开时调用这个既有按钮的 onClick；留空则直接显示 panel")]
            public Button openButton;
            [Tooltip("关闭时调用这个既有按钮的 onClick；留空则直接隐藏 panel")]
            public Button closeButton;

            [NonSerialized] public bool wasOpen;
            [NonSerialized] public int visual = -1;
            [NonSerialized] public bool openSounded; // 任务 12：这次打开已经播过「打开面板」音效
            [NonSerialized] public bool reportedOpen; // A/C 实验：上一次报告的开关状态
            [NonSerialized] public string closeReason; // A/C 实验：最近一次 Close 记下的原因
        }

        public static PanelManager Instance { get; private set; }

        public UITheme theme;
        public Entry[] entries = new Entry[0];
        public TMP_Text hintText;
        public PlayMediaEntry mediaEntry;

        [Header("提示文字")]
        public string needLocationHint = "请先选择地标";
        public string noVideoHint = "当前地标暂无影像";
        public string cannotOpenHint = "暂时无法打开";
        [Tooltip("任务 9：当前地标可用的题目不足 3 题（例如题目还没校核）时，点「挑战」显示这句")]
        public string quizPendingHint = "该地标的题目还在校核中";
        public float messageSeconds = 2.5f;

        string message;
        float messageUntil;
        string shownHint;
        bool hadLocation;

        /// <summary>当前打开的面板对应的入口 id；没有面板打开时为空字符串。</summary>
        public string CurrentId
        {
            get
            {
                foreach (var entry in entries)
                    if (IsOpen(entry)) return entry.id;
                return "";
            }
        }

        /// <summary>提示栏当前显示的文字。</summary>
        public string CurrentHint { get { return shownHint ?? ""; } }

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[PanelManager] 场景里有多个 PanelManager，使用最后一个。");
            Instance = this;
            CaptureNavLayout();
        }

        // ------------------------------------------------------------ A/B/C（2026-10-17）：按组别隐藏导航按钮

        public const float NavButtonWidth = 160f, NavButtonGap = 16f, NavBarPadding = 17f;

        /// <summary>导航按钮过滤：返回 false 的入口 id 隐藏（A 组隐藏「问答」，练习只留讲解 / 问答 / 设置）；为 null 时全部显示，位置与场景里完全一样。</summary>
        public static Func<string, bool> NavFilter;

        Vector2[] navOriginal = new Vector2[0];
        Vector2 barOriginal;
        bool navCaptured;
        string appliedNav = "";

        /// <summary>记下场景里每个导航按钮的位置和底板尺寸（过滤取消时原样恢复）。</summary>
        void CaptureNavLayout()
        {
            navOriginal = new Vector2[entries.Length];
            for (int i = 0; i < entries.Length; i++)
                if (entries[i] != null && entries[i].navButton != null) navOriginal[i] = ((RectTransform)entries[i].navButton.transform).anchoredPosition;
            barOriginal = ((RectTransform)transform).sizeDelta;
            navCaptured = true;
        }

        bool NavVisible(Entry entry)
        {
            return NavFilter == null || NavFilter(entry.id);
        }

        /// <summary>过滤结果变了才重排：可见按钮按原来的左右顺序居中排（宽 160、间距 16），底板宽 = n×160 + (n−1)×16 + 34；过滤为 null 时恢复原样。</summary>
        void ApplyNavFilter()
        {
            if (!navCaptured) return;
            var visible = new List<int>();
            for (int i = 0; i < entries.Length; i++)
                if (entries[i] != null && entries[i].navButton != null && NavVisible(entries[i])) visible.Add(i);
            string key = NavFilter == null ? "*" : string.Join(",", visible.ConvertAll(i => i.ToString()).ToArray());
            if (key == appliedNav) return;
            appliedNav = key;
            var bar = (RectTransform)transform;
            if (NavFilter == null)
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    if (entries[i] == null || entries[i].navButton == null) continue;
                    entries[i].navButton.gameObject.SetActive(true);
                    ((RectTransform)entries[i].navButton.transform).anchoredPosition = navOriginal[i];
                }
                bar.sizeDelta = barOriginal;
                return;
            }
            visible.Sort((a, b) => navOriginal[a].x.CompareTo(navOriginal[b].x));
            int n = visible.Count;
            float total = n * NavButtonWidth + Mathf.Max(0, n - 1) * NavButtonGap;
            for (int i = 0; i < entries.Length; i++)
                if (entries[i] != null && entries[i].navButton != null && !visible.Contains(i)) entries[i].navButton.gameObject.SetActive(false);
            for (int k = 0; k < n; k++)
            {
                var rt = (RectTransform)entries[visible[k]].navButton.transform;
                entries[visible[k]].navButton.gameObject.SetActive(true);
                rt.anchoredPosition = new Vector2(-total / 2f + NavButtonWidth / 2f + k * (NavButtonWidth + NavButtonGap), navOriginal[visible[k]].y);
            }
            bar.sizeDelta = new Vector2(total + 2f * NavBarPadding, barOriginal.y);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------ A/C 实验：开 / 关事件和关闭原因

        public const string CloseUser = "user_close", CloseNav = "user_nav", CloseExclusive = "exclusive", CloseExternal = "external";
        public const string TourNeedLocationHint = "请先选择地点";

        /// <summary>面板实际打开时触发（id）。订阅方的异常只记日志。</summary>
        public static event Action<string> PanelOpened;
        /// <summary>面板实际关闭时触发（id、原因）。</summary>
        public static event Action<string, string> PanelClosed;
        /// <summary>叮东对话问答（2026-10-25）：导航栏入口点过之后触发（id、是否生效：打开 / 关上了面板、讲解切换了为 true，被组别挡住、不可用、打不开为 false）。菜单据此决定收不收起。</summary>
        public static event Action<string, bool> NavHandled;

        /// <summary>带原因关掉当前打开的面板（例如离开当前地点、结束参观、讲解自然播完）。</summary>
        public void CloseCurrentFor(string reason)
        {
            foreach (var entry in entries)
                if (IsOpen(entry)) Close(entry, reason);
            ReportTransitions();
        }

        string NeedLocationText
        {
            get { return SRTP.Tour.Research.ResearchSession.TourRulesActive ? TourNeedLocationHint : needLocationHint; }
        }

        /// <summary>按面板的实际状态报告开 / 关（同一帧里先报关、再报开）。</summary>
        void ReportTransitions()
        {
            foreach (var entry in entries)
            {
                if (entry == null || entry.panel == null) continue;
                bool open = IsOpen(entry);
                if (!open && entry.reportedOpen)
                {
                    entry.reportedOpen = false;
                    string reason = string.IsNullOrEmpty(entry.closeReason) ? CloseExternal : entry.closeReason;
                    entry.closeReason = null;
                    RaiseClosed(entry.id, reason);
                }
            }
            foreach (var entry in entries)
            {
                if (entry == null || entry.panel == null) continue;
                if (IsOpen(entry) && !entry.reportedOpen)
                {
                    entry.reportedOpen = true;
                    entry.closeReason = null;
                    RaiseOpened(entry.id);
                }
            }
        }

        static void RaiseOpened(string id)
        {
            var handler = PanelOpened;
            if (handler == null) return;
            foreach (Action<string> h in handler.GetInvocationList())
            {
                try { h(id); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        static void RaiseClosed(string id, string reason)
        {
            var handler = PanelClosed;
            if (handler == null) return;
            foreach (Action<string, string> h in handler.GetInvocationList())
            {
                try { h(id, reason); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        void Update()
        {
            ApplyNavFilter();
            EnforceExclusive();
            ReportTransitions();
            PlayOpenSounds();
            RefreshNav();
            RefreshHint();
        }

        // ------------------------------------------------------------ 对外接口

        /// <summary>导航按钮的 onClick 入口。</summary>
        public void OnNavClicked(string id)
        {
            var entry = Find(id);
            if (entry == null) { Debug.LogWarning("[PanelManager] 未知的入口：" + id); return; }
            if (!NavVisible(entry)) { SRTP.Tour.Research.ResearchLog.Write("panel_blocked_by_condition", "panel", id); RaiseNavHandled(id, false); return; }
            if (!IsAvailable(entry))
            {
                ShowMessage(UnavailableReason(entry));
                RaiseNavHandled(id, false);
                return;
            }
            if (entry.panel == null)
            {
                if (entry.id == NarrationId) ToggleNarration();
                RaiseNavHandled(id, entry.id == NarrationId);
                return;
            }
            bool worked;
            if (IsOpen(entry)) { Close(entry, CloseNav); worked = true; }
            else worked = Open(entry);
            ReportTransitions();
            RaiseNavHandled(id, worked);
        }

        static void RaiseNavHandled(string id, bool worked)
        {
            var handler = NavHandled;
            if (handler == null) return;
            foreach (Action<string, bool> h in handler.GetInvocationList())
            {
                try { h(id, worked); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        public bool Open(string id)
        {
            var entry = Find(id);
            if (entry != null && !NavVisible(entry)) { SRTP.Tour.Research.ResearchLog.Write("panel_blocked_by_condition", "panel", id); return false; }
            bool opened = entry != null && entry.panel != null && Open(entry);
            ReportTransitions();
            return opened;
        }

        /// <summary>关闭当前打开的面板。新增面板的关闭按钮接到这里。</summary>
        public void CloseCurrent()
        {
            foreach (var entry in entries)
                if (IsOpen(entry)) Close(entry, CloseUser);
            ReportTransitions();
        }

        public bool IsOpen(string id)
        {
            var entry = Find(id);
            return entry != null && IsOpen(entry);
        }

        public bool IsAvailable(string id)
        {
            var entry = Find(id);
            return entry != null && IsAvailable(entry);
        }

        /// <summary>在提示栏显示一条几秒后消失的消息。</summary>
        public void ShowMessage(string text)
        {
            message = text;
            messageUntil = Time.unscaledTime + messageSeconds;
            RefreshHint();
        }

        // ------------------------------------------------------------ 面板

        Entry Find(string id)
        {
            foreach (var entry in entries)
                if (entry != null && entry.id == id) return entry;
            return null;
        }

        static bool IsOpen(Entry entry)
        {
            if (entry == null || entry.panel == null || !entry.panel.activeSelf) return false;
            var animator = entry.panel.GetComponent<UIPanelAnimator>();
            return animator == null || !animator.IsHiding;
        }

        bool Open(Entry entry)
        {
            // 任务 9：当前地标可用的题目不足 3 题（例如还没校核）时，不去调用既有的"开始问答挑战"
            // （它找不到题组时会记一条 Error），直接提示；正开着的面板保持不变。
            if (entry.id == QuizId && HasLocation() && !QuizReady())
            {
                ShowMessage(quizPendingHint);
                entry.wasOpen = false;
                return false;
            }

            foreach (var other in entries)
                if (other != entry && IsOpen(other)) Close(other, CloseExclusive);

            // 视频有自己的声音：任务 10 起由影像面板（MediaPanel）在视频开始播放时暂停讲解，
            // 只看图册（例如四牌楼大门没有视频）不打断讲解。

            if (entry.openButton != null) entry.openButton.onClick.Invoke();
            else
            {
                var animator = entry.panel.GetComponent<UIPanelAnimator>();
                if (animator != null) animator.Show();
                else entry.panel.SetActive(true);
            }

            bool open = IsOpen(entry);
            // 既有逻辑拒绝打开（例如没有识别到地标时点"挑战"）：给出提示，而不是没有反应。
            if (!open) ShowMessage(!HasLocation() ? NeedLocationText : entry.id == QuizId && !QuizReady() ? quizPendingHint : cannotOpenHint);
            entry.wasOpen = open;
            return open;
        }

        /// <summary>任务 9：当前地标在题库里有没有足够的题目。没有题库资源或题库为空（用占位题）时算有。</summary>
        static bool QuizReady()
        {
            var bank = QuizBank.Load();
            if (bank == null || bank.IsEmpty) return true;
            string id = AppContext.I != null ? AppContext.I.CurrentLocationId : "";
            return bank.Playable(bank.Find(id)).Count >= QuizChallengeController.MinQuestionCount;
        }

        void Close(Entry entry, string reason)
        {
            entry.closeReason = reason;
            if (entry.closeButton != null) entry.closeButton.onClick.Invoke();
            if (entry.panel.activeSelf)
            {
                var animator = entry.panel.GetComponent<UIPanelAnimator>();
                if (entry.closeButton == null && animator != null) animator.Hide();
                else entry.panel.SetActive(false);
            }
            entry.wasOpen = false;
        }

        /// <summary>同一时间只显示一个面板。既有脚本绕过这里直接打开面板时，保留刚打开的那个。</summary>
        void EnforceExclusive()
        {
            Entry keep = null;
            int open = 0;
            foreach (var entry in entries)
            {
                if (!IsOpen(entry)) continue;
                open++;
                if (keep == null || (!entry.wasOpen && keep.wasOpen)) keep = entry;
            }
            foreach (var entry in entries)
            {
                bool isOpen = IsOpen(entry);
                if (isOpen && open > 1 && entry != keep)
                {
                    Close(entry, CloseExclusive);
                    isOpen = false;
                }
                entry.wasOpen = isOpen;
            }
        }

        /// <summary>
        /// 任务 12：任何一个面板从关着变成打开时播放一次「打开面板」音效（同一帧最多一次）。
        /// 按面板的实际状态判断，所以既有脚本自己 SetActive 打开的面板、首次启动自动弹出的新手引导也都有音效。
        /// </summary>
        void PlayOpenSounds()
        {
            bool played = false;
            foreach (var entry in entries)
            {
                if (entry == null) continue;
                bool open = IsOpen(entry);
                if (open && !entry.openSounded && !played)
                {
                    played = true;
                    OpenSoundCount++;
                    AudioFeedback.Play(TourSound.PanelOpen);
                }
                entry.openSounded = open;
            }
        }

        /// <summary>播放「打开面板」音效的次数，给一键回归用。</summary>
        public static int OpenSoundCount { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            OpenSoundCount = 0;
            NavFilter = null;
            NavHandled = null;
        }

        // ------------------------------------------------------------ 讲解

        /// <summary>
        /// "讲解"入口没有接面板时的退路：导航按钮直接在播放和暂停之间切换（任务 4 的做法）。
        /// 任务 5 起入口接了讲解面板，播放控制在面板里（NarrationPlayerUI）。
        /// </summary>
        void ToggleNarration()
        {
            if (NarrationPlayback.State == NarrationState.Playing)
            {
                NarrationPlayback.Pause();
                return;
            }

            // 讲解和视频不同时出声。
            var media = Find(MediaId);
            if (media != null && IsOpen(media)) Close(media, CloseExclusive);
            NarrationPlayback.PlayOrResume();
        }

        // ------------------------------------------------------------ 可用状态

        static bool HasLocation()
        {
            var context = AppContext.I;
            return context != null && !(string.IsNullOrEmpty(context.CurrentLocationId) && string.IsNullOrEmpty(context.CurrentLandmarkName));
        }

        bool HasVideo()
        {
            return mediaEntry != null && mediaEntry.CurrentData != null && mediaEntry.CurrentData.videoClip != null;
        }

        bool IsAvailable(Entry entry)
        {
            switch (entry.availability)
            {
                case Availability.Always:
                    // A/C 实验：导览会话里问答要先选地点（不能问全校问题）。
                    if (entry.id == QaId && SRTP.Tour.Research.ResearchSession.TourRulesActive) return HasLocation() || IsOpen(entry);
                    return true;
                case Availability.NeedsLocation: return HasLocation() || IsOpen(entry);
                case Availability.NeedsNarration:
                    // 面板开着时一直可用（用来关面板）；讲解在播或暂停着时也可用，这样目标丢失后还能回到面板去暂停、继续。
                    if (IsOpen(entry)) return true;
                    var state = NarrationPlayback.State;
                    if (state == NarrationState.Playing || state == NarrationState.Paused) return true;
                    return HasLocation() && state != NarrationState.None;
                case Availability.NeedsVideo: return (HasLocation() && HasVideo()) || IsOpen(entry);
                default: return false;
            }
        }

        string UnavailableReason(Entry entry)
        {
            if (entry.availability == Availability.Never) return "";
            if (!HasLocation()) return NeedLocationText;
            return entry.availability == Availability.NeedsVideo ? noVideoHint : cannotOpenHint;
        }

        void RefreshNav()
        {
            foreach (var entry in entries)
            {
                if (entry == null || entry.navButton == null) continue;
                bool available = IsAvailable(entry);
                bool active = entry.panel != null ? IsOpen(entry) : entry.id == NarrationId && NarrationPlayback.State == NarrationState.Playing;
                int visual = !available ? 0 : active ? 2 : 1;
                if (visual == entry.visual) continue;
                entry.visual = visual;

                entry.navButton.interactable = available;
                if (theme == null) continue;
                var colors = active ? theme.primaryButton : theme.secondaryButton;
                entry.navButton.colors = theme.MakeColorBlock(colors, entry.navButton.colors);
                Color content = colors.label;
                if (!available)
                {
                    content = theme.secondaryTextColor;
                    content.a = 0.45f;
                }
                if (entry.label != null) entry.label.color = content;
                if (entry.icon != null) entry.icon.color = content;
            }
        }

        void RefreshHint()
        {
            // 识别状态一变，上一条临时消息（例如"请先选择地标"）就过时了。
            bool hasLocation = HasLocation();
            if (hasLocation != hadLocation)
            {
                hadLocation = hasLocation;
                message = null;
            }

            string text;
            if (!string.IsNullOrEmpty(message) && Time.unscaledTime < messageUntil) text = message;
            else if (!HasLocation()) text = NeedLocationText;
            else
            {
                var media = Find(MediaId);
                text = media != null && media.availability == Availability.NeedsVideo && !IsAvailable(media) ? noVideoHint : "";
            }
            if (text == shownHint) return;
            shownHint = text;
            if (hintText != null) hintText.text = text;
        }
    }
}

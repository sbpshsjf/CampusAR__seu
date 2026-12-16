using SRTP.Tour.Research;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>菜单的展开 / 收起规则（叮东对话问答 2026-10-25，设计 §4），纯逻辑，时间由调用方给（Time.unscaledTime）。</summary>
    public sealed class NavMenuState
    {
        public const float AutoCloseSeconds = 10f;

        public bool Expanded { get; private set; }
        float lastTouch;

        public void Open(float now) { Expanded = true; lastTouch = now; }
        public void Close() { Expanded = false; }

        public void Toggle(float now)
        {
            if (Expanded) Close();
            else Open(now);
        }

        /// <summary>点过别的按钮：展开着就从现在重新计时。</summary>
        public void Touch(float now)
        {
            if (Expanded) lastTouch = now;
        }

        /// <summary>点了导航栏的入口：能用（打开面板、讲解播放 / 暂停）就收起，不能用（出提示）保持展开、重新计时。</summary>
        public void OnNavHandled(bool worked, float now)
        {
            if (worked) Close();
            else Touch(now);
        }

        /// <summary>展开后 AutoCloseSeconds 秒没点按钮就收起；这一帧收起了返回 true。</summary>
        public bool Tick(float now)
        {
            if (!Expanded || now - lastTouch < AutoCloseSeconds) return false;
            Close();
            return true;
        }
    }

    /// <summary>
    /// 叮东对话问答（2026-10-25，设计 §4）：底部导航栏收起成一个圆形「菜单」按钮。挂在 Canvas/MenuButton 上（由 ApplyNavMenu 生成）：
    /// - 收起时导航栏（BottomNav）只把 CanvasGroup 透明度降到 0、射线穿过（blocksRaycasts false，interactable 不动），物体保持激活，PanelManager 照常每帧运行；
    /// - 点「菜单」0.2 s 淡入导航栏，右端外 16 是圆形「✕」；点了能用的入口马上收起，不能用的保持展开（提示看得见），10 s 没点按钮自动收起；
    /// - 开始页隐藏导航栏（ResearchFlow 停用 BottomNav）时圆形菜单也不显示；对话模式（Hidden）时全部不显示。
    /// 研究日志：两个按钮的点击由 UIFeedback 照常记 ui_click（MenuButton / MenuClose），自动收起另记 ui_click menu_auto_close（只在会话里）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NavMenu : MonoBehaviour
    {
        public const string AutoCloseLog = "menu_auto_close";
        public const float CloseGap = 16f;

        public static NavMenu Instance { get; private set; }

        [Tooltip("导航栏 BottomNav 上的 CanvasGroup")]
        public CanvasGroup barGroup;
        public Button menuButton;
        public Button closeButton;
        public float fadeSeconds = 0.2f;

        public readonly NavMenuState State = new NavMenuState();

        /// <summary>对话模式中为 true：圆形菜单、导航栏、「✕」都不显示。</summary>
        public bool Hidden
        {
            get { return hidden; }
            set { hidden = value; if (value) State.Close(); }
        }

        bool hidden;
        CanvasGroup menuGroup, closeGroup;

        void Awake()
        {
            Instance = this;
            menuGroup = Group(gameObject);
            if (closeButton != null) closeGroup = Group(closeButton.gameObject);
            if (barGroup != null) { barGroup.alpha = 0f; barGroup.blocksRaycasts = false; barGroup.interactable = true; }
        }

        static CanvasGroup Group(GameObject go)
        {
            var group = go.GetComponent<CanvasGroup>();
            return group != null ? group : go.AddComponent<CanvasGroup>();
        }

        void OnEnable()
        {
            PanelManager.NavHandled += OnNavHandled;
            UIFeedback.Clicked += OnClicked;
        }

        void OnDisable()
        {
            PanelManager.NavHandled -= OnNavHandled;
            UIFeedback.Clicked -= OnClicked;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void OnMenuClicked()
        {
            if (!hidden) State.Open(Time.unscaledTime);
        }

        public void OnCloseClicked()
        {
            State.Close();
        }

        void OnNavHandled(string id, bool worked)
        {
            State.OnNavHandled(worked, Time.unscaledTime);
        }

        void OnClicked(string button)
        {
            State.Touch(Time.unscaledTime);
        }

        void Update()
        {
            if (State.Tick(Time.unscaledTime) && ResearchSession.Logging) ResearchLog.Write("ui_click", "button", AutoCloseLog);
            bool barActive = barGroup != null && barGroup.gameObject.activeInHierarchy;
            bool expanded = State.Expanded && !hidden && barActive;
            float step = fadeSeconds > 0f ? Time.unscaledDeltaTime / fadeSeconds : 1f;
            if (barGroup != null)
            {
                barGroup.alpha = Mathf.MoveTowards(barGroup.alpha, expanded ? 1f : 0f, step);
                barGroup.blocksRaycasts = expanded; // 收起时射线点不到；interactable 保持 true：按钮自己的可用状态和点击逻辑不变（PanelManager、叮东选项卡照常调用）
                barGroup.interactable = true;
            }
            Show(menuGroup, !expanded && !hidden && barActive, step);
            Show(closeGroup, expanded, step);
            PlaceClose();
        }

        static void Show(CanvasGroup group, bool on, float step)
        {
            if (group == null) return;
            group.alpha = Mathf.MoveTowards(group.alpha, on ? 1f : 0f, step);
            group.blocksRaycasts = group.interactable = on;
        }

        /// <summary>「✕」放在导航栏右沿外 CloseGap（导航栏宽度随组别过滤变化）。</summary>
        void PlaceClose()
        {
            if (closeButton == null || barGroup == null) return;
            var bar = (RectTransform)barGroup.transform;
            var rect = (RectTransform)closeButton.transform;
            float x = bar.anchoredPosition.x + bar.sizeDelta.x / 2f + CloseGap + rect.sizeDelta.x / 2f;
            var target = new Vector2(x, bar.anchoredPosition.y);
            if (rect.anchoredPosition != target) rect.anchoredPosition = target;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }
    }
}

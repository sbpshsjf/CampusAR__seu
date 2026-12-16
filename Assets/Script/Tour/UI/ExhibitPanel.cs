using System.Globalization;
using SRTP.Tour.Exhibits;
using SRTP.Tour.Research;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 地标互动展品的展台面板（2026-10-19，spec §5.2）：底部导航「互动」打开。
    /// - 打开时让舞台显示当前地标的展品，背景音乐压低；关闭（任何原因）时舞台收起、展品复位、音乐恢复；
    /// - 标题条：站名 +「重来」（完成后才出现）+「关闭」；模型下方一行提示语，再下面是动作按钮（最多 8 个，每行 4 个）和左右「转」；
    /// - 动作按钮按展品的 Actions 刷新：文字、能否点（动画中统一置灰）、推荐的那个用金色主按钮配色；
    /// - 当前地标变了（或被清除）时自己关掉面板；
    /// - 面板关闭有淡出：PanelManager 一报「关」（PanelClosed）就收起舞台，不等 SetActive(false)；淡出中再打开（PanelOpened）也能重新显示。
    /// 研究日志（任务 10；普通导览和没有会话时 ResearchLog 自己不写）：
    /// exhibit_action（locationId、action、step = 本次打开内第几步；转动记 rotate_left / rotate_right、「重来」记 reset）、
    /// exhibit_complete（locationId、ms = 打开到完成、actions = 动作数）、exhibit_reset（locationId、reason = user（「重来」）或面板关闭的原因）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExhibitPanel : MonoBehaviour
    {
        public const int MaxActions = 8, PerRow = 4;
        public static readonly Vector2 ActionSize = new Vector2(160f, 76f);
        /// <summary>
        /// 动作按钮实际宽 172（按钮文字按视觉规范固定 32 号、不自动缩放，「1929 成形」在 160 宽里放不下）；
        /// 一行 4 个 = 4×172 + 3×16 = 736，两端离左右「转」（中心 ±453、宽 160）还有 5 单位。
        /// </summary>
        public const float ActionWidth = 172f;
        public const float ActionGap = 16f, OneRowY = -330f, TwoRowY1 = -296f, TwoRowY2 = -380f, RotateX = 453f;

        public UITheme theme;
        public TMP_Text titleText, hintText;
        public Button[] actionButtons = new Button[MaxActions];
        public Button rotateLeft, rotateRight, resetButton, closeButton;

        ExhibitStage stage;
        TourExhibit exhibit;
        ExhibitCatalog.Entry entry;
        string shownLocation = "";
        double openedAt;

        public TourExhibit Exhibit { get { return exhibit; } }

        void Awake()
        {
            for (int i = 0; i < actionButtons.Length; i++)
            {
                int index = i;
                if (actionButtons[i] == null) continue;
                actionButtons[i].onClick.AddListener(() => OnAction(index));
            }
            if (rotateLeft != null) rotateLeft.onClick.AddListener(() => OnRotate(-1));
            if (rotateRight != null) rotateRight.onClick.AddListener(() => OnRotate(1));
            if (resetButton != null) resetButton.onClick.AddListener(OnReset);
            PanelManager.PanelOpened += OnPanelOpened;
            PanelManager.PanelClosed += OnPanelClosed;
        }

        void OnDestroy()
        {
            PanelManager.PanelOpened -= OnPanelOpened;
            PanelManager.PanelClosed -= OnPanelClosed;
        }

        void OnPanelOpened(string id)
        {
            if (id == PanelManager.ExhibitId) ShowStage();
        }

        void OnPanelClosed(string id, string reason)
        {
            if (id != PanelManager.ExhibitId) return;
            if (exhibit != null) ResearchLog.Write("exhibit_reset", "locationId", shownLocation, "reason", reason ?? "");
            HideStage();
        }

        void OnEnable()
        {
            ShowStage();
        }

        void OnDisable()
        {
            HideStage();
        }

        /// <summary>让舞台显示当前地标的展品（已经在显示同一个时只刷新）。</summary>
        void ShowStage()
        {
            string location = AppContext.I != null ? AppContext.I.CurrentLocationId ?? "" : "";
            if (exhibit != null && stage != null && stage.Current == exhibit && location == shownLocation)
            {
                Refresh();
                return;
            }
            HideStage();
            stage = ExhibitStage.Instance;
            shownLocation = location;
            entry = stage != null && stage.catalog != null ? stage.catalog.Find(shownLocation) : null;
            exhibit = stage != null ? stage.Show(shownLocation) : null;
            if (exhibit != null)
            {
                exhibit.Changed += OnChanged;
                exhibit.Performed += OnPerformed;
                exhibit.Completed += OnCompleted;
            }
            openedAt = ResearchClock.Now;
            AudioFeedback.ExhibitDucking = true;
            if (titleText != null) titleText.text = entry != null ? entry.title : "互动";
            Refresh();
        }

        /// <summary>收起舞台（展品复位）、恢复背景音乐。重复调用无副作用。</summary>
        void HideStage()
        {
            if (exhibit != null)
            {
                exhibit.Changed -= OnChanged;
                exhibit.Performed -= OnPerformed;
                exhibit.Completed -= OnCompleted;
            }
            if (stage != null) stage.Hide();
            exhibit = null;
            entry = null;
            AudioFeedback.ExhibitDucking = false;
        }

        void Update()
        {
            string now = AppContext.I != null ? AppContext.I.CurrentLocationId ?? "" : "";
            if (now != shownLocation && PanelManager.Instance != null && PanelManager.Instance.IsOpen(PanelManager.ExhibitId))
                PanelManager.Instance.CloseCurrentFor(PanelManager.CloseExternal);
        }

        void OnChanged(TourExhibit source)
        {
            Refresh();
        }

        void OnPerformed(TourExhibit source, string actionId, int step)
        {
            ResearchLog.Write("exhibit_action", "locationId", shownLocation, "action", actionId, "step", step.ToString(CultureInfo.InvariantCulture));
        }

        void OnCompleted(TourExhibit source)
        {
            long ms = (long)System.Math.Round((ResearchClock.Now - openedAt) * 1000.0);
            ResearchLog.Write("exhibit_complete", "locationId", shownLocation, "ms", ms.ToString(CultureInfo.InvariantCulture), "actions", source.Step.ToString(CultureInfo.InvariantCulture));
        }

        void OnAction(int index)
        {
            if (exhibit == null || index >= exhibit.Actions.Count) return;
            exhibit.Perform(exhibit.Actions[index].id);
        }

        void OnRotate(int direction)
        {
            if (stage != null && stage.Rotate(direction) && exhibit != null)
                ResearchLog.Write("exhibit_action", "locationId", shownLocation, "action", direction < 0 ? "rotate_left" : "rotate_right", "step", exhibit.Step.ToString(CultureInfo.InvariantCulture));
            Refresh();
        }

        void OnReset()
        {
            if (exhibit == null) return;
            ResearchLog.Write("exhibit_action", "locationId", shownLocation, "action", "reset", "step", exhibit.Step.ToString(CultureInfo.InvariantCulture));
            ResearchLog.Write("exhibit_reset", "locationId", shownLocation, "reason", "user");
            exhibit.ResetExhibit();
            openedAt = ResearchClock.Now; // 重来后完成时间从这里重新算
        }

        /// <summary>按展品当前状态刷新提示语、按钮文字 / 状态 / 配色和布局。</summary>
        public void Refresh()
        {
            bool complete = exhibit != null && exhibit.HasCompleted; // 完成后再玩时（动画中）说明和「重来」不消失
            if (hintText != null) hintText.text = exhibit == null ? "这里暂时没有互动展品" : complete && entry != null ? entry.caption : exhibit.Hint;
            if (resetButton != null) resetButton.gameObject.SetActive(complete);

            int count = exhibit != null ? Mathf.Min(exhibit.Actions.Count, MaxActions) : 0;
            int rows = count > PerRow ? 2 : 1;
            for (int i = 0; i < actionButtons.Length; i++)
            {
                var button = actionButtons[i];
                if (button == null) continue;
                bool used = i < count;
                button.gameObject.SetActive(used);
                if (!used) continue;
                var action = exhibit.Actions[i];
                var label = button.GetComponentInChildren<TMP_Text>(true);
                if (label != null) label.text = action.label;
                button.interactable = action.enabled;
                if (theme != null)
                {
                    var colors = action.primary ? theme.primaryButton : theme.secondaryButton;
                    button.colors = theme.MakeColorBlock(colors, button.colors);
                    if (label != null) label.color = colors.label;
                }
                int row = i / PerRow, inRow = rows == 1 ? count : (row == 0 ? PerRow : count - PerRow), col = i % PerRow;
                float width = inRow * ActionWidth + (inRow - 1) * ActionGap;
                float x = -width / 2f + ActionWidth / 2f + col * (ActionWidth + ActionGap);
                ((RectTransform)button.transform).sizeDelta = new Vector2(ActionWidth, ActionSize.y);
                float y = rows == 1 ? OneRowY : (row == 0 ? TwoRowY1 : TwoRowY2);
                ((RectTransform)button.transform).anchoredPosition = new Vector2(x, y);
            }
            float rotateY = rows == 1 ? OneRowY : TwoRowY1;
            if (rotateLeft != null)
            {
                ((RectTransform)rotateLeft.transform).anchoredPosition = new Vector2(-RotateX, rotateY);
                rotateLeft.interactable = stage != null && stage.Current != null && stage.Yaw > -ExhibitStage.MaxYaw + 0.01f;
            }
            if (rotateRight != null)
            {
                ((RectTransform)rotateRight.transform).anchoredPosition = new Vector2(RotateX, rotateY);
                rotateRight.interactable = stage != null && stage.Current != null && stage.Yaw < ExhibitStage.MaxYaw - 0.01f;
            }
        }
    }
}

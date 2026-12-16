using SRTP.Tour.Research;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 练习点选择卡（A/B/C 实验，2026-10-17，方案 §5、草图 ⑧）：练习会话里代替地点选择卡（SearchHint），只有一张「练习点」卡。
    /// 显示条件同 SearchHint（没有地点、没有面板、续播提示条不在、没有压下弹窗、讲解不在播放、开始页没显示），另加「当前是练习会话」。
    /// 点卡进入练习点（RegionController.Activate）。位置与 SearchHint 相同，按钮接线由 ApplyResearchUI 写进场景。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PracticePicker : MonoBehaviour
    {
        public GameObject card;
        public CanvasGroup group;
        public Button pickButton;
        public float fadeSeconds = 0.3f;

        public bool IsShowing { get { return card != null && card.activeSelf; } }

        float shownAt;

        void Awake()
        {
            if (card != null) card.SetActive(false);
        }

        void Update()
        {
            var session = ResearchSession.Current;
            var context = AppContext.I;
            var manager = PanelManager.Instance;
            bool want = card != null && session != null && session.Running && session.IsPractice
                && (context == null || string.IsNullOrEmpty(context.CurrentLocationId))
                && (manager == null || manager.CurrentId == "")
                && !NarrationResumePrompt.Showing
                && !TourProgress.SuppressPopups
                && NarrationPlayback.State != NarrationState.Playing
                && ResearchFlow.PickerAllowed;
            if (want && !IsShowing)
            {
                shownAt = Time.unscaledTime;
                if (group != null) group.alpha = fadeSeconds > 0f ? 0f : 1f;
                card.SetActive(true);
            }
            else if (!want && IsShowing) card.SetActive(false);
            if (IsShowing && group != null) group.alpha = fadeSeconds > 0f ? Mathf.Clamp01((Time.unscaledTime - shownAt) / fadeSeconds) : 1f;
        }

        public void OnPickClicked()
        {
            if (RegionController.Instance != null) RegionController.Instance.Activate(ResearchFlow.PracticePlaceId, "picker");
        }
    }
}

using SRTP.Tour.Research;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 邀请限制提示条（A/C 实验 C 组，草图 ⑥）：本站暂停或全程安静时，在面板区下沿（0, -380）显示，可随时恢复。
    /// 只在 C 组会话、有地点、没有面板、没有邀请卡、没有续播提示条时出现（续播提示条在下面一点，两行时会叠上）。
    /// 一行：760×64；两行（两个都开着）：1000×160（草图是 120；按钮至少 64 高、上下间距 ≥ 16，两行中心要隔 80）。「恢复本站邀请」= 一次合法事件；「取消安静」只解除限制，不检查（D07）。
    /// </summary>
    public sealed class InvitationControls : MonoBehaviour
    {
        public static readonly Vector2 OneRowSize = new Vector2(760f, 64f);
        public static readonly Vector2 TwoRowSize = new Vector2(1000f, 160f);
        public const float RowOffset = 40f;

        public RectTransform bar;
        public RectTransform siteRow, quietRow;
        public Button resumeSiteButton, unquietButton;

        public bool Showing { get { return bar != null && bar.gameObject.activeSelf; } }
        public bool SiteRowShowing { get { return Showing && siteRow != null && siteRow.gameObject.activeSelf; } }
        public bool QuietRowShowing { get { return Showing && quietRow != null && quietRow.gameObject.activeSelf; } }

        void Awake()
        {
            if (bar != null) bar.gameObject.SetActive(false);
        }

        void Update()
        {
            bool site = false, quiet = false;
            var session = ResearchSession.Current;
            var region = RegionController.Instance;
            var manager = PanelManager.Instance;
            var card = SupportController.Instance != null ? SupportController.Instance.card : null;
            if (session != null && session.Running && session.Condition == TourMode.C && region != null && region.CurrentPlaceId.Length > 0
                && (manager == null || manager.CurrentId == "") && (card == null || !card.Showing) && !NarrationResumePrompt.Showing)
            {
                site = session.Places.Get(region.CurrentPlaceId).SitePaused;
                quiet = session.GlobalQuiet;
            }
            Layout(site, quiet);
        }

        void Layout(bool site, bool quiet)
        {
            if (bar == null) return;
            bool show = site || quiet;
            if (bar.gameObject.activeSelf != show) bar.gameObject.SetActive(show);
            if (!show) return;
            if (siteRow != null && siteRow.gameObject.activeSelf != site) siteRow.gameObject.SetActive(site);
            if (quietRow != null && quietRow.gameObject.activeSelf != quiet) quietRow.gameObject.SetActive(quiet);
            bool both = site && quiet;
            var size = both ? TwoRowSize : OneRowSize;
            if (bar.sizeDelta != size) bar.sizeDelta = size;
            if (siteRow != null) siteRow.anchoredPosition = new Vector2(0f, both ? RowOffset : 0f);
            if (quietRow != null) quietRow.anchoredPosition = new Vector2(0f, both ? -RowOffset : 0f);
            if (siteRow != null) siteRow.sizeDelta = new Vector2(size.x - 16f, 56f);
            if (quietRow != null) quietRow.sizeDelta = new Vector2(size.x - 16f, 56f);
        }

        public void OnResumeSiteClicked()
        {
            if (SupportController.Instance != null) SupportController.Instance.ResumeSite();
        }

        public void OnUnquietClicked()
        {
            if (SupportController.Instance != null) SupportController.Instance.SetQuiet(false);
        }
    }
}

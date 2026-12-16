using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 新手引导（任务 8）：3 页，每页一张示意图和两行文字，按钮「跳过」「下一步」（最后一页是「开始游览」）。
    /// 首次启动由 TourProgress 经 PanelManager 打开；之后从导航栏「帮助」重看（PanelManager 的 help 入口）。
    /// 看完或跳过都记进 PlayerPrefs，下次启动不再自动弹出。
    /// A/C 实验（2026-10-16）：导览会话里用另一套页，每位参与者开始时由 ResearchFlow 打开一次；没有会话时仍是原来的 3 页。
    /// A/B/C（2026-10-17，方案 §10、草图 ⑨）：按组三套页——A：原 3 页（功能一览不提问答）+「讲解和停止」；
    /// B 和普通导览：原 3 页 +「提问和停止」；C：B 的 4 页 +「推荐问题卡」。措辞中性，不提别的组。
    /// B 组详情资料卡（2026-10-28）：B 没有问答，改为 A 的 4 页 +「看详情资料」；C 再加「看详情资料」（6 页）；
    /// 普通导览单独一套（原 3 页 +「提问和停止」+「看详情资料」）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnboardingPanel : MonoBehaviour
    {
        public const string SeenKey = "tour.onboardingSeen";

        [Serializable]
        public sealed class Page
        {
            public string title;
            [Tooltip("这一页的示意图（图片或图标组合），只在这一页显示")]
            public GameObject illustration;
            public string line1;
            public string line2;
        }

        public Page[] pages = new Page[0];
        [Tooltip("A/B/C 实验：A 组会话里用的页（4 页）")]
        public Page[] tourPagesA = new Page[0];
        [Tooltip("A/B/C 实验：B 组会话里用的页（5 页，B 组详情资料卡起）")]
        public Page[] tourPagesB = new Page[0];
        [Tooltip("A/B/C 实验：C 组会话里用的页（6 页，B 组详情资料卡起）")]
        public Page[] tourPagesC = new Page[0];
        [Tooltip("B 组详情资料卡（2026-10-28）：普通导览用的页（5 页）")]
        public Page[] tourPagesDemo = new Page[0];
        public TMP_Text titleText;
        public TMP_Text line1Text;
        public TMP_Text line2Text;
        public TMP_Text pageText;
        public Button skipButton;
        public Button nextButton;
        public TMP_Text nextLabel;
        public string nextText = "下一步";
        public string finishText = "开始游览";

        public static bool HasSeen { get { return PlayerPrefs.GetInt(SeenKey, 0) != 0; } }

        public static void MarkSeen()
        {
            PlayerPrefs.SetInt(SeenKey, 1);
            PlayerPrefs.Save();
        }

        public int PageIndex { get; private set; }
        public int PageCount { get { return Active != null ? Active.Length : 0; } }

        /// <summary>当前用的页：按会话的组别（普通导览有自己的一套）；没有会话或那一组没配好时是原来的 pages。</summary>
        public Page[] ActivePages { get { return Active; } }

        Page[] Active
        {
            get
            {
                Page[] set = null;
                switch (SRTP.Tour.Research.ResearchSession.Mode)
                {
                    case SRTP.Tour.Research.TourMode.A: set = tourPagesA; break;
                    case SRTP.Tour.Research.TourMode.B: set = tourPagesB; break;
                    case SRTP.Tour.Research.TourMode.Demo: set = tourPagesDemo; break;
                    case SRTP.Tour.Research.TourMode.C: set = tourPagesC; break;
                }
                return set != null && set.Length > 0 ? set : pages;
            }
        }

        void OnEnable()
        {
            SetPage(0); // 每次打开（首次启动或「帮助」）都从第 1 页开始
            PanelManager.PanelOpened += OnPanelOpened;
        }

        void OnDisable()
        {
            PanelManager.PanelOpened -= OnPanelOpened;
        }

        /// <summary>关上后马上又打开（淡出还没结束、没走 OnEnable，例如下一位参与者开始时）也从第 1 页开始，并按新会话的组别取页。</summary>
        void OnPanelOpened(string id)
        {
            if (id == PanelManager.HelpId) SetPage(0);
        }

        public void OnNextClicked()
        {
            if (PageIndex < PageCount - 1) SetPage(PageIndex + 1);
            else Finish();
        }

        public void OnSkipClicked()
        {
            Finish();
        }

        void Finish()
        {
            MarkSeen();
            if (PanelManager.Instance != null && PanelManager.Instance.IsOpen(PanelManager.HelpId)) PanelManager.Instance.CloseCurrent();
            else gameObject.SetActive(false);
        }

        void SetPage(int index)
        {
            if (PageCount == 0) return;
            PageIndex = Mathf.Clamp(index, 0, PageCount - 1);
            var active = Active;
            var page = active[PageIndex];
            // 几套页共用示意图：先全部关掉，再打开当前页的。
            foreach (var set in new[] { pages, tourPagesA, tourPagesB, tourPagesC })
                if (set != null)
                    foreach (var p in set)
                        if (p != null && p.illustration != null && p.illustration != page.illustration) p.illustration.SetActive(false);
            if (page.illustration != null) page.illustration.SetActive(true);
            if (titleText != null) titleText.text = page.title;
            if (line1Text != null) line1Text.text = page.line1;
            if (line2Text != null) line2Text.text = page.line2;
            if (pageText != null) pageText.text = (PageIndex + 1) + " / " + PageCount;
            bool last = PageIndex == PageCount - 1;
            if (nextLabel != null) nextLabel.text = last ? finishText : nextText;
            // 最后一页「跳过」没有意义，藏起来。
            if (skipButton != null) skipButton.gameObject.SetActive(!last);
        }
    }
}

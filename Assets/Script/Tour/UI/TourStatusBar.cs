using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 顶部状态条：左边是当前地点（Location_Intro，由 DebugLocationUI 写入）。右边没有地标时是提示文字，
    /// 有地标时换成「切换地标」按钮（地标手动选择，2026-10-15；按钮接 LandmarkSelector.Clear，由 ApplyTourLayout 写进场景）。
    /// 只轮询 AppContext，不改动识别链路。
    /// A/C 实验（2026-10-16）：导览会话里有地点时右边是「停止」「离开当前地点」（两组相同，ApplyResearchUI 写进场景）；
    /// 没有地点时左边显示「当前地点：未选择」，右边「请在下方选择地点」。没有会话时完全是原来的样子。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TourStatusBar : MonoBehaviour
    {
        public UITheme theme;
        public TMP_Text statusText;
        public Graphic statusIcon;
        [Tooltip("没有地标时显示在当前地点位置上的占位文字")]
        public GameObject locationPlaceholder;
        [Tooltip("有地标时显示在右边的「切换地标」按钮")]
        public Button switchButton;

        public string searchingText = "请在下方选择地标";

        [Header("A/C 实验：导览会话")]
        public Button stopButton;
        public Button leaveButton;
        public string tourSearchingText = "请在下方选择地点";
        public string tourPlaceholderText = "当前地点：未选择";

        [Header("A/B/C 实验：练习")]
        [Tooltip("左边的当前地点文字（DebugLocationUI 每帧写「当前地点：…」，练习时在 LateUpdate 里换成「练习中：练习点」）")]
        public TMP_Text locationText;
        public string practiceIconName = "school";
        Sprite normalIcon;
        bool practiceShown;

        string shownName;
        int shownTour = -1;
        string legacyPlaceholder;

        void OnEnable()
        {
            shownName = null;
            shownTour = -1;
        }

        void Update()
        {
            string landmark = AppContext.I != null ? AppContext.I.CurrentLandmarkName ?? "" : "";
            int tour = SRTP.Tour.Research.ResearchSession.TourRulesActive ? 1 : 0;
            var qa = SRTP.Tour.Research.SharedQaService.Instance;
            bool answering = QAAnswerSpeech.AnySpeaking || (qa != null && qa.controller != null &&
                qa.controller.State == QAPanelController.QaState.Sending);
            bool showAnswerStop = tour == 1 && landmark.Length > 0 && answering;
            if (stopButton != null && stopButton.gameObject.activeSelf != showAnswerStop)
                stopButton.gameObject.SetActive(showAnswerStop);
            if (landmark == shownName && tour == shownTour) return;
            shownName = landmark;
            shownTour = tour;

            bool found = landmark.Length > 0;
            if (locationPlaceholder != null)
            {
                locationPlaceholder.SetActive(!found);
                var placeholder = locationPlaceholder.GetComponent<TMP_Text>();
                if (placeholder != null)
                {
                    if (legacyPlaceholder == null) legacyPlaceholder = placeholder.text;
                    placeholder.text = tour == 1 ? tourPlaceholderText : legacyPlaceholder;
                }
            }
            if (switchButton != null) switchButton.gameObject.SetActive(found && tour == 0);
            if (leaveButton != null) leaveButton.gameObject.SetActive(found && tour == 1);
            if (statusText != null)
            {
                statusText.text = tour == 1 ? tourSearchingText : searchingText;
                statusText.gameObject.SetActive(!found);
            }
            if (theme == null) return;
            if (statusText != null) statusText.color = theme.secondaryTextColor;
            if (statusIcon != null) statusIcon.color = found ? theme.successColor : theme.accentColor;
        }

        /// <summary>练习点：左边写「练习中：练习点」、图标换成 school；离开练习点换回原图标。</summary>
        void LateUpdate()
        {
            var session = SRTP.Tour.Research.ResearchSession.Current;
            bool practice = session != null && session.IsPractice && AppContext.I != null && AppContext.I.CurrentLocationId == SRTP.Tour.Research.ResearchConfig.PracticePlaceId;
            if (practice && locationText != null)
            {
                var config = SRTP.Tour.Research.ResearchConfig.Load();
                string text = "练习中：" + (config != null ? config.PlaceName(SRTP.Tour.Research.ResearchConfig.PracticePlaceId) : "练习点");
                if (locationText.text != text) locationText.text = text;
            }
            if (practice == practiceShown) return;
            practiceShown = practice;
            var image = statusIcon as Image;
            if (image == null || theme == null) return;
            if (practice)
            {
                normalIcon = image.sprite;
                var sprite = theme.FindIcon(practiceIconName);
                if (sprite != null) image.sprite = sprite;
            }
            else if (normalIcon != null) image.sprite = normalIcon;
        }
    }
}

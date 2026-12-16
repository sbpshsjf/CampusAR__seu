using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 地标选择卡（地标手动选择，2026-10-15；原任务 8 的寻找提示）：头显上不再用相机识别地标，
    /// 用户在这里点地标照片，选择自己所在的地标。
    ///
    /// 没有当前地点、没有面板打开（新手引导也是面板）、「继续讲解」提示条不在、没有压下弹窗、讲解不在播放时，
    /// 立即在视野中心下方显示 4 格（每个地标一格，固定显示代表目标的缩略图）。每格是一个按钮，
    /// 点击调用 LandmarkSelector.SelectById（接线由 ApplyTourProgress 写进场景）。
    /// 选中地标或打开面板就隐藏；顶部「切换地标」清除地标后重新出现。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SearchHint : MonoBehaviour
    {
        public const string ThumbnailFolder = "TourThumbnails";

        public TourRouteConfig route;
        public GameObject card;
        public CanvasGroup group;
        public RawImage[] thumbnails = new RawImage[0];
        public TMP_Text[] names = new TMP_Text[0];
        [Tooltip("每格的按钮，顺序同路线 route.stops")]
        public Button[] pickButtons = new Button[0];
        public float fadeSeconds = 0.3f;

        public bool IsShowing { get { return card != null && card.activeSelf; } }

        /// <summary>每一格显示的目标名（代表目标，即该站缩略图的文件名），给一键回归用。</summary>
        public string[] CurrentTargets { get; private set; }

        float shownAt;

        TMP_Text statusLine;

        /// <summary>地标识别（2026-10-22）：卡片按钮下方的识别状态行；还没显示过时为 null。</summary>
        public TMP_Text RecognitionStatusLine { get { return statusLine; } }

        /// <summary>
        /// 识别状态文字（RecognitionController 每帧设置）；空串时隐藏。状态行在第一次有文字时运行时生成（不改场景）：
        /// 挂在卡片下、放在卡片上沿之上，字体、字号、颜色照地标名文字，不挡手柄射线。
        /// </summary>
        public void SetRecognitionStatus(string text)
        {
            if (card == null) return;
            text = text ?? "";
            if (statusLine == null)
            {
                if (text.Length == 0) return;
                statusLine = CreateStatusLine();
            }
            if (statusLine.text != text) statusLine.text = text;
            if (statusLine.gameObject.activeSelf != (text.Length > 0)) statusLine.gameObject.SetActive(text.Length > 0);
        }

        TMP_Text CreateStatusLine()
        {
            var go = new GameObject("RecognitionStatus", typeof(RectTransform));
            go.transform.SetParent(card.transform, false);
            var line = go.AddComponent<TextMeshProUGUI>();
            var style = names.Length > 0 ? names[0] : null;
            if (style != null)
            {
                line.font = style.font;
                line.fontSharedMaterial = style.fontSharedMaterial;
                line.fontSize = style.fontSize;
                line.color = style.color;
            }
            line.alignment = TextAlignmentOptions.Center;
            line.enableWordWrapping = false;
            line.raycastTarget = false;
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            // 卡片上沿再往上 8：卡片里标题与按钮之间没有空位，卡片下方是 PanelManager 的提示（「请先选择地点」）
            float top = ((RectTransform)card.transform).rect.height / 2f;
            rect.sizeDelta = new Vector2(960f, 40f);
            rect.anchoredPosition = new Vector2(0f, top + 8f + 20f);
            return line;
        }

        void Awake()
        {
            if (card != null) card.SetActive(false);
            CurrentTargets = new string[0];
        }

        void Update()
        {
            var context = AppContext.I;
            var manager = PanelManager.Instance;
            bool want = route != null && card != null
                && (context == null || string.IsNullOrEmpty(context.CurrentLocationId))
                && (manager == null || manager.CurrentId == "")
                && !NarrationResumePrompt.Showing // 任务 10：「继续讲解」提示条在同一块区域，等它消失再出现
                && !TourProgress.SuppressPopups
                && NarrationPlayback.State != NarrationState.Playing
                && SRTP.Tour.Research.ResearchFlow.PickerAllowed // A/C 实验：开始页显示时不出现
                && !(SRTP.Tour.Research.ResearchSession.Current != null && SRTP.Tour.Research.ResearchSession.Current.IsPractice); // A/B/C：练习时换成 PracticePicker
            if (want && !IsShowing) Show();
            else if (!want && IsShowing) card.SetActive(false);
            if (IsShowing && group != null) group.alpha = fadeSeconds > 0f ? Mathf.Clamp01((Time.unscaledTime - shownAt) / fadeSeconds) : 1f;
        }

        void Show()
        {
            CurrentTargets = new string[route.Count];
            for (int i = 0; i < route.Count; i++)
            {
                var stop = route.stops[i];
                CurrentTargets[i] = stop != null && !string.IsNullOrEmpty(stop.thumbnail) ? Path.GetFileNameWithoutExtension(stop.thumbnail) : "";
                if (i < names.Length && names[i] != null && stop != null) names[i].text = route.NameOf(stop.locationId);
            }
            shownAt = Time.unscaledTime;
            if (group != null) group.alpha = 0f;
            card.SetActive(true);
        }
    }
}

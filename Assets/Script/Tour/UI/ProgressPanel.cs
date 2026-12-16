using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// "进度"面板（任务 8），由导航栏「进度」打开（PanelManager 的 progress 入口）。两个标签页：
    /// - 进度：4 张地标卡片（缩略图、名称、状态、印章、挑战星标），「已点亮 x / 4」，「重置进度」（原地二次确认），集齐后「查看总结」；
    /// - 地图：校园示意图 + 图钉（已到访金色、当前地点呼吸光环、未到访灰色）+ 推荐路线清单。
    /// 只读 TourProgress 和 AppContext，不改动其他面板。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProgressPanel : MonoBehaviour
    {
        [Serializable]
        public sealed class Card
        {
            public RawImage thumbnail;
            public TMP_Text nameText;
            public TMP_Text statusText;
            public Image stamp;
            [Tooltip("挑战星级的底板：做过挑战才显示")]
            public Image star;
            [Tooltip("任务 9：底板上的 3 颗星，按最好一次的正确率点亮（QuizBank.Stars）")]
            public Image[] stars = new Image[0];
            public Image highlight;
        }

        [Serializable]
        public sealed class Pin
        {
            public RectTransform root;
            public Image fill;
            public Image outline;
            public Image ring;
            public TMP_Text number;
            public TMP_Text label;
        }

        [Serializable]
        public sealed class Row
        {
            public Image highlight;
            public Image badge;
            public Image badgeRing;
            public TMP_Text number;
            public TMP_Text nameText;
            public TMP_Text statusText;
        }

        public UITheme theme;
        public TourRouteConfig route;

        [Header("标签页")]
        public Button progressTab;
        public Button mapTab;
        public GameObject progressPage;
        public GameObject mapPage;

        [Header("进度页")]
        public Card[] cards = new Card[0];
        public TMP_Text countText;
        public Button resetButton;
        public Button summaryButton;
        public GameObject confirmGroup;
        public Button confirmButton;
        public Button cancelButton;

        [Header("地图页")]
        public Pin[] pins = new Pin[0];
        public Row[] rows = new Row[0];
        public TMP_Text routeCountText;

        [Header("文字")]
        public string unvisitedText = "未到访";
        public string visitedText = "已到访";
        public string challengeText = "已完成挑战";
        public string currentPrefix = "当前位置，";
        public string nextText = "下一站";

        [Tooltip("「重置进度」之后多久不确认就自动取消")]
        public float confirmSeconds = 5f;
        [Tooltip("当前地点光环的呼吸周期（秒），频率要低于 3 Hz")]
        public float pulsePeriod = 1.6f;

        public bool ShowingMap { get; private set; }
        public bool Confirming { get; private set; }
        /// <summary>当前高亮的地点（AppContext 的当前地点）；没有时为空字符串。</summary>
        public string HighlightedId { get; private set; }

        readonly Dictionary<string, Texture2D> thumbnails = new Dictionary<string, Texture2D>();
        float confirmUntil;

        void OnEnable()
        {
            TourProgress.Changed += Refresh;
            ShowTab(false); // 每次打开都先看进度页
            CancelConfirm();
            Refresh();
        }

        void OnDisable()
        {
            TourProgress.Changed -= Refresh;
        }

        void Update()
        {
            if (CurrentLocation() != HighlightedId) Refresh();
            if (Confirming && Time.unscaledTime >= confirmUntil) CancelConfirm();

            float t = pulsePeriod > 0f ? Time.unscaledTime % pulsePeriod / pulsePeriod : 0f;
            foreach (var pin in pins)
            {
                if (pin == null || pin.ring == null || !pin.ring.gameObject.activeSelf) continue;
                pin.ring.rectTransform.localScale = Vector3.one * (1f + 0.35f * t);
                var color = pin.ring.color;
                color.a = 0.9f * (1f - t);
                pin.ring.color = color;
            }
        }

        // ------------------------------------------------------------ 按钮

        public void OnProgressTabClicked() { ShowTab(false); }

        public void OnMapTabClicked() { ShowTab(true); }

        public void OnResetClicked()
        {
            Confirming = true;
            confirmUntil = Time.unscaledTime + confirmSeconds;
            ApplyConfirm();
        }

        public void OnConfirmResetClicked()
        {
            if (TourProgress.Instance != null) TourProgress.Instance.ResetProgress();
            CancelConfirm();
            Refresh();
        }

        public void OnCancelResetClicked() { CancelConfirm(); }

        public void OnSummaryClicked()
        {
            if (PanelManager.Instance != null) PanelManager.Instance.Open(PanelManager.SummaryId);
        }

        // ------------------------------------------------------------ 显示

        void ShowTab(bool map)
        {
            ShowingMap = map;
            if (progressPage != null) progressPage.SetActive(!map);
            if (mapPage != null) mapPage.SetActive(map);
            StyleTab(progressTab, !map);
            StyleTab(mapTab, map);
            if (map) CancelConfirm();
        }

        void StyleTab(Button tab, bool active)
        {
            if (tab == null || theme == null) return;
            var colors = active ? theme.primaryButton : theme.secondaryButton;
            tab.colors = theme.MakeColorBlock(colors, tab.colors);
            foreach (var label in tab.GetComponentsInChildren<TMP_Text>(true)) label.color = colors.label;
        }

        void CancelConfirm()
        {
            Confirming = false;
            ApplyConfirm();
        }

        void ApplyConfirm()
        {
            if (confirmGroup != null) confirmGroup.SetActive(Confirming);
            if (resetButton != null) resetButton.gameObject.SetActive(!Confirming);
            if (countText != null) countText.gameObject.SetActive(!Confirming);
            bool all = TourProgress.Instance != null && TourProgress.Instance.AllVisited;
            if (summaryButton != null) summaryButton.gameObject.SetActive(!Confirming && all);
        }

        static string CurrentLocation()
        {
            var context = AppContext.I;
            return context != null && !string.IsNullOrEmpty(context.CurrentLocationId) ? context.CurrentLocationId : "";
        }

        public void Refresh()
        {
            HighlightedId = CurrentLocation();
            if (route == null) return;
            var progress = TourProgress.Instance;
            int total = route.Count;
            int visitedCount = progress != null ? progress.VisitedCount : 0;
            string nextId = "";
            for (int i = 0; i < total; i++)
            {
                var landmark = progress != null ? progress.Get(route.stops[i].locationId) : null;
                if (landmark == null || !landmark.visited) { nextId = route.stops[i].locationId; break; }
            }

            for (int i = 0; i < total; i++)
            {
                var stop = route.stops[i];
                var landmark = progress != null ? progress.Get(stop.locationId) : null;
                bool visited = landmark != null && landmark.visited;
                bool challenge = landmark != null && landmark.ChallengeDone;
                int starCount = challenge ? QuizBank.Stars(landmark.bestCorrect, landmark.bestTotal) : 0;
                bool current = stop.locationId == HighlightedId;
                string name = route.NameOf(stop.locationId);
                string status = visited ? (challenge ? challengeText : visitedText) : unvisitedText;

                if (i < cards.Length && cards[i] != null) RefreshCard(cards[i], stop, name, status, visited, challenge, starCount, current);
                if (i < pins.Length && pins[i] != null) RefreshPin(pins[i], i, name, visited, current);
                if (i < rows.Length && rows[i] != null)
                {
                    string rowStatus = visited ? status : stop.locationId == nextId && !current ? nextText : unvisitedText;
                    RefreshRow(rows[i], i, name, current ? currentPrefix + rowStatus : rowStatus, visited, current);
                }
            }

            string count = "已点亮 " + visitedCount + " / " + total;
            if (countText != null) countText.text = count;
            if (routeCountText != null) routeCountText.text = count;
            ApplyConfirm();
        }

        void RefreshCard(Card card, TourRouteConfig.Stop stop, string name, string status, bool visited, bool challenge, int starCount, bool current)
        {
            if (card.thumbnail != null)
            {
                var texture = Thumbnail(stop.thumbnail);
                card.thumbnail.texture = texture;
                card.thumbnail.uvRect = Cover(texture, card.thumbnail.rectTransform.rect.size);
                card.thumbnail.color = visited ? Color.white : new Color(0.62f, 0.66f, 0.72f, 1f); // 未到访的照片压暗一点
            }
            if (card.nameText != null) card.nameText.text = name;
            if (card.statusText != null)
            {
                card.statusText.text = status;
                card.statusText.color = theme == null ? Color.white : visited ? theme.successColor : theme.secondaryTextColor;
            }
            if (card.stamp != null)
            {
                card.stamp.sprite = visited ? stop.stamp : route.emptyStamp;
                card.stamp.color = visited || theme == null ? Color.white : WithAlpha(theme.secondaryTextColor, 0.7f);
            }
            if (card.star != null) card.star.gameObject.SetActive(challenge);
            if (card.stars != null && theme != null)
                for (int i = 0; i < card.stars.Length; i++)
                    if (card.stars[i] != null) card.stars[i].color = i < starCount ? theme.accentColor : WithAlpha(theme.secondaryTextColor, 0.35f);
            if (card.highlight != null) card.highlight.gameObject.SetActive(current);
        }

        void RefreshPin(Pin pin, int index, string name, bool visited, bool current)
        {
            if (theme == null) return;
            if (pin.fill != null) pin.fill.color = visited ? theme.accentColor : WithAlpha(theme.panelColor, 1f);
            if (pin.outline != null) pin.outline.color = visited ? WithAlpha(theme.panelColor, 1f) : theme.secondaryTextColor;
            if (pin.number != null)
            {
                pin.number.text = (index + 1).ToString();
                pin.number.color = visited ? theme.onAccentTextColor : theme.secondaryTextColor;
            }
            if (pin.label != null) pin.label.text = name;
            if (pin.ring != null)
            {
                pin.ring.gameObject.SetActive(current);
                if (!current) pin.ring.rectTransform.localScale = Vector3.one;
            }
        }

        void RefreshRow(Row row, int index, string name, string status, bool visited, bool current)
        {
            if (theme == null) return;
            if (row.highlight != null) row.highlight.gameObject.SetActive(current);
            if (row.badge != null) row.badge.color = visited ? theme.accentColor : WithAlpha(theme.panelColor, 1f);
            if (row.badgeRing != null) row.badgeRing.gameObject.SetActive(!visited);
            if (row.number != null)
            {
                row.number.text = (index + 1).ToString();
                row.number.color = visited ? theme.onAccentTextColor : theme.secondaryTextColor;
            }
            if (row.nameText != null)
            {
                row.nameText.text = name;
                row.nameText.color = visited || current ? theme.textColor : theme.secondaryTextColor;
            }
            if (row.statusText != null)
            {
                row.statusText.text = status;
                row.statusText.color = current ? theme.accentColor : visited ? theme.successColor : theme.secondaryTextColor;
            }
        }

        Texture2D Thumbnail(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            Texture2D texture;
            if (!thumbnails.TryGetValue(path, out texture))
            {
                texture = Resources.Load<Texture2D>(path);
                thumbnails[path] = texture;
            }
            return texture;
        }

        /// <summary>按"铺满并居中裁切"算 RawImage 的 uvRect。</summary>
        public static Rect Cover(Texture texture, Vector2 size)
        {
            if (texture == null || size.x <= 0f || size.y <= 0f) return new Rect(0f, 0f, 1f, 1f);
            float textureAspect = (float)texture.width / texture.height;
            float targetAspect = size.x / size.y;
            if (textureAspect > targetAspect)
            {
                float w = targetAspect / textureAspect;
                return new Rect((1f - w) / 2f, 0f, w, 1f);
            }
            float h = textureAspect / targetAspect;
            return new Rect(0f, (1f - h) / 2f, 1f, h);
        }

        static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}

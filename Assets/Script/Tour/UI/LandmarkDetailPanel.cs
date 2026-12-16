using System;
using System.Collections.Generic;
using SRTP.Tour.Research;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// "地标详情"面板（任务 6）：地标名、年代和完整介绍，用"上一页 / 下一页"按钮翻页，不滚动。
    ///
    /// - 完整介绍取自该地标的 LandmarkNarration.narrationText（任务 5 确认的讲解稿，也就是原来 3D 长文本的内容），
    ///   年代取自 TourLandmarkCatalog；
    /// - 按句子分页：一页放得下就继续往后接，放不下的句子从下一页开始；段落之间保留换行；
    /// - 内容跟随当前识别到的地标；目标丢失后保留上一次的内容（与讲解面板一致）；每次打开从第 1 页开始。
    /// 由导航栏的「详情」打开（PanelManager 的 detail 入口），关闭按钮接 PanelManager.CloseCurrent。
    /// 任务 12：字号「大」时正文从 36 号放大到 largeBodySize（44 号），重新分页并回到第 1 页。
    ///
    /// B 组详情资料卡（2026-10-28）：普通导览、B、C 组打开时先显示类目页（4 个类目），点一个进入这一类的资料卡
    /// （DetailCardLibrary，正文区和翻页与原来相同，标题「地标名 · 类目名」，年代行换成「返回类目」）。
    /// A 组、没有会话、或这一站没有资料卡时仍是原来的单卡（讲解原文）。资料卡的打开、翻页、离开写研究日志
    /// （detail_category_open / detail_page / detail_category_close；只有写日志的会话才落盘）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LandmarkDetailPanel : MonoBehaviour
    {
        public enum View { Single, Categories, Card }

        public const string PromptLine = "想了解哪方面？点一个类目查看资料卡";
        public const string BackLabel = "返回类目";
        public const string TitleSeparator = " · ";

        public TourLandmarkCatalog catalog;
        public TMP_Text titleText;
        public TMP_Text eraText;
        public TMP_Text bodyText;
        public TMP_Text pageText;
        public Button prevButton;
        public Button nextButton;
        [Tooltip("还没有识别过任何地标时正文显示的提示")]
        public string emptyText = "请先选择地标";
        [Tooltip("任务 12：设置里字号选「大」时的正文字号")]
        public float largeBodySize = 44f;

        [Header("资料卡（B 组详情资料卡 2026-10-28）")]
        public UITheme theme;
        public GameObject categoryRoot;
        public TMP_Text promptText;
        public Button[] categoryButtons = new Button[0];
        public TMP_Text[] categoryTitles = new TMP_Text[0];
        public TMP_Text[] categoryHints = new TMP_Text[0];
        public Image[] categoryIcons = new Image[0];
        public Button backButton;
        [Tooltip("正文卡片（DetailCard）：类目页上隐藏")]
        public GameObject bodyCard;

        readonly List<string> pages = new List<string>();
        Dictionary<string, LandmarkNarration> narrations;

        /// <summary>当前显示的地标；没有内容时为空字符串。</summary>
        public string LocationId { get; private set; } = "";
        public int PageIndex { get; private set; }
        public int PageCount { get { return pages.Count; } }
        public IList<string> Pages { get { return pages.AsReadOnly(); } }
        public View CurrentView { get; private set; }
        /// <summary>资料卡视图里是这张卡的类目 id，其他视图为空字符串。</summary>
        public string CategoryId { get; private set; } = "";

        /// <summary>普通导览、B、C 组用类目页和资料卡；A 组和没有会话用讲解原文单卡。</summary>
        public static bool UsesCards
        {
            get { var m = ResearchSession.Mode; return m == TourMode.Demo || m == TourMode.B || m == TourMode.C; }
        }

        // 要显示的地标（"" 表示空内容）；null 表示没有待办。分页要量正文的排版，放到 LateUpdate 里做：
        // 面板第一次打开时，OnEnable 早于正文 TMP 自己的 Awake，这时量出来的尺寸不可靠。LateUpdate 仍在本帧渲染之前。
        string pending;
        bool repaginateCard; // 资料卡里改了字号：停在这张卡，重新分页回到第 1 页
        float standardBodySize = -1f;
        float standardHintSize = -1f;

        string landmarkName = "";
        DetailPlace cardPlace;
        DetailCard card;
        // 资料卡的研究日志：打开时刻、看过的页
        bool cardOpen;
        double cardOpenedAt;
        readonly HashSet<int> pagesSeen = new HashSet<int>();

        void OnEnable()
        {
            ApplyTextSize();
            TourSettings.Changed += OnSettingsChanged;
            ResearchSession.Ending += OnSessionEnding;
            string id = CurrentLocation();
            pending = id.Length > 0 ? id : LocationId; // 目标丢失后再打开：仍然是上一个地标；每次打开都从第 1 页（类目页）开始
        }

        void OnDisable()
        {
            TourSettings.Changed -= OnSettingsChanged;
            ResearchSession.Ending -= OnSessionEnding;
            CloseCard("close");
        }

        void OnSettingsChanged()
        {
            if (!ApplyTextSize()) return;
            if (CurrentView == View.Card) repaginateCard = true;
            else pending = LocationId; // 字号变了：按新的排版重新分页（回到第 1 页）
        }

        void OnSessionEnding(ResearchSession session)
        {
            CloseCard("session_end");
        }

        /// <summary>按设置里的字号设置正文字号；字号有变化时返回 true。</summary>
        bool ApplyTextSize()
        {
            if (bodyText == null) return false;
            if (standardBodySize < 0f) standardBodySize = bodyText.fontSize;
            float size = TourSettings.LargeText ? largeBodySize : standardBodySize;
            if (Mathf.Approximately(bodyText.fontSize, size)) return false;
            bodyText.fontSize = size;
            return true;
        }

        void Update()
        {
            string id = CurrentLocation();
            if (id.Length > 0 && id != LocationId) pending = id;
        }

        void LateUpdate()
        {
            if (pending != null)
            {
                string id = pending;
                pending = null;
                repaginateCard = false;
                if (id != LocationId) CloseCard("place_change");
                if (id.Length > 0) Show(id);
                else ShowEmpty();
            }
            else if (repaginateCard)
            {
                repaginateCard = false;
                pagesSeen.Clear(); // 换了分页，旧页码对不上新页码：看过的页按新分页重新算（终审）
                FillCardPages();
                SetPage(0);
            }
        }

        public void OnPrevClicked() { SetPage(PageIndex - 1); }

        public void OnNextClicked() { SetPage(PageIndex + 1); }

        static string CurrentLocation()
        {
            var context = AppContext.I;
            return context != null && !string.IsNullOrEmpty(context.CurrentLocationId) ? context.CurrentLocationId : "";
        }

        /// <summary>显示某个地标的详情：用资料卡时是类目页，否则是讲解原文单卡的第 1 页。</summary>
        public void Show(string locationId)
        {
            CloseCard("place_change");
            LocationId = locationId ?? "";
            var narration = FindNarration(LocationId);
            var entry = catalog != null ? catalog.Find(LocationId) : null;
            landmarkName = entry != null && !string.IsNullOrEmpty(entry.landmarkName) ? entry.landmarkName
                : narration != null ? narration.landmarkName : LocationId;
            if (titleText != null) titleText.text = landmarkName;
            if (eraText != null) eraText.text = entry != null ? entry.era ?? "" : "";

            cardPlace = null;
            if (UsesCards && LocationId.Length > 0)
            {
                var library = DetailCardLibrary.Load();
                cardPlace = library != null ? library.Find(LocationId) : null;
                if (cardPlace == null && library != null) Debug.LogWarning("[Detail] " + LocationId + " 没有资料卡，详情显示讲解原文");
            }
            if (cardPlace != null)
            {
                ShowCategories();
                return;
            }

            SetView(View.Single);
            pages.Clear();
            string text = narration != null ? narration.narrationText : "";
            if (string.IsNullOrEmpty(text)) pages.Add("暂无详细介绍");
            else if (bodyText == null) pages.Add(text);
            else pages.AddRange(Paginate(text, Fits));
            SetPage(0);
        }

        void ShowEmpty()
        {
            CloseCard("place_change");
            LocationId = "";
            cardPlace = null;
            SetView(View.Single);
            pages.Clear();
            pages.Add(emptyText);
            if (titleText != null) titleText.text = "地标详情";
            if (eraText != null) eraText.text = "";
            SetPage(0);
        }

        /// <summary>类目页：4 个类目按钮（图标、类目名、这一站的提示）。</summary>
        void ShowCategories()
        {
            SetView(View.Categories);
            if (titleText != null) titleText.text = landmarkName;
            if (promptText != null) promptText.text = PromptLine;
            var library = DetailCardLibrary.Load();
            var categories = library != null ? library.Categories : null;
            for (int i = 0; i < categoryButtons.Length; i++)
            {
                var category = categories != null && i < categories.Count ? categories[i] : null;
                var data = cardPlace != null && i < cardPlace.cards.Length ? cardPlace.cards[i] : null;
                if (categoryButtons[i] != null) categoryButtons[i].gameObject.SetActive(category != null && data != null);
                if (category == null || data == null) continue;
                if (i < categoryTitles.Length && categoryTitles[i] != null) categoryTitles[i].text = category.title;
                if (i < categoryHints.Length && categoryHints[i] != null) categoryHints[i].text = data.hint;
                if (i < categoryIcons.Length && categoryIcons[i] != null && theme != null) categoryIcons[i].sprite = theme.FindIcon(category.icon);
            }
            ApplyHintSize();
        }

        /// <summary>字号「大」时类目提示也放大（36 → 44 的比例）；4 条里有一条在提示区放不下就都保持标准字号（同一页字号一致）。</summary>
        void ApplyHintSize()
        {
            foreach (var hint in categoryHints)
                if (hint != null && standardHintSize < 0f) standardHintSize = hint.fontSize;
            if (standardHintSize < 0f) return;
            float size = standardHintSize;
            if (TourSettings.LargeText && standardBodySize > 0f)
            {
                float large = standardHintSize * largeBodySize / standardBodySize;
                bool fits = true;
                foreach (var hint in categoryHints)
                {
                    if (hint == null || !hint.gameObject.activeInHierarchy) continue;
                    hint.fontSize = large;
                    var rect = hint.rectTransform.rect;
                    fits &= hint.GetPreferredValues(hint.text, rect.width - hint.margin.x - hint.margin.z, 0f).y <= rect.height + 0.5f;
                }
                if (fits) size = large;
            }
            foreach (var hint in categoryHints)
                if (hint != null) hint.fontSize = size;
        }

        /// <summary>点类目按钮（index 0–3）：进入这一类的资料卡，从第 1 页开始。</summary>
        public void OnCategoryClicked(int index)
        {
            if (CurrentView != View.Categories || cardPlace == null || index < 0 || index >= cardPlace.cards.Length) return;
            var library = DetailCardLibrary.Load();
            if (library == null || index >= library.Categories.Count) return;
            card = cardPlace.cards[index];
            CategoryId = card.category;
            SetView(View.Card);
            if (titleText != null) titleText.text = landmarkName + TitleSeparator + library.Categories[index].title;
            cardOpen = true;
            cardOpenedAt = ResearchClock.Now;
            pagesSeen.Clear();
            ResearchLog.Write("detail_category_open", "place", LocationId, "category", CategoryId, "index", (index + 1).ToString());
            FillCardPages();
            SetPage(0);
        }

        /// <summary>「返回类目」。</summary>
        public void OnBackClicked()
        {
            if (CurrentView != View.Card) return;
            CloseCard("back");
            ShowCategories();
        }

        void FillCardPages()
        {
            pages.Clear();
            string text = card != null ? card.text : "";
            if (bodyText == null) pages.Add(text);
            else pages.AddRange(Paginate(text, Fits));
        }

        /// <summary>离开资料卡时写一次 detail_category_close（back / close / place_change / session_end），之后不再重复写。</summary>
        void CloseCard(string reason)
        {
            if (!cardOpen) return;
            cardOpen = false;
            long ms = (long)Math.Round(Math.Max(0.0, ResearchClock.Now - cardOpenedAt) * 1000.0);
            ResearchLog.Write("detail_category_close", "place", LocationId, "category", CategoryId, "durationMs", ms.ToString(),
                "pagesSeen", pagesSeen.Count.ToString(), "pageCount", pages.Count.ToString(), "reason", reason);
        }

        void SetView(View view)
        {
            CurrentView = view;
            if (view != View.Card) { CategoryId = ""; card = null; }
            bool categories = view == View.Categories;
            if (categoryRoot != null) categoryRoot.SetActive(categories);
            if (backButton != null) backButton.gameObject.SetActive(view == View.Card);
            if (eraText != null) eraText.gameObject.SetActive(view != View.Card);
            if (bodyCard != null) bodyCard.SetActive(!categories);
            if (prevButton != null) prevButton.gameObject.SetActive(!categories);
            if (nextButton != null) nextButton.gameObject.SetActive(!categories);
            if (pageText != null) pageText.gameObject.SetActive(!categories);
        }

        void SetPage(int index)
        {
            if (pages.Count == 0) return;
            PageIndex = Mathf.Clamp(index, 0, pages.Count - 1);
            if (bodyText != null) bodyText.text = pages[PageIndex];
            if (pageText != null) pageText.text = (PageIndex + 1) + " / " + pages.Count;
            if (prevButton != null) prevButton.interactable = PageIndex > 0;
            if (nextButton != null) nextButton.interactable = PageIndex < pages.Count - 1;
            if (CurrentView == View.Card && cardOpen)
            {
                pagesSeen.Add(PageIndex);
                ResearchLog.Write("detail_page", "place", LocationId, "category", CategoryId, "page", (PageIndex + 1).ToString(), "pageCount", pages.Count.ToString());
            }
        }

        /// <summary>这段文字按正文区的宽度排版后，高度放得进正文区。</summary>
        public bool Fits(string text)
        {
            if (bodyText == null) return true;
            var rect = bodyText.rectTransform.rect;
            var margin = bodyText.margin; // 左、上、右、下
            float width = rect.width - margin.x - margin.z;
            float height = rect.height - margin.y - margin.w;
            return bodyText.GetPreferredValues(text, width, 0f).y <= height + 0.5f;
        }

        LandmarkNarration FindNarration(string locationId)
        {
            if (narrations == null)
            {
                narrations = new Dictionary<string, LandmarkNarration>(StringComparer.Ordinal);
                // 同一地标的所有对象讲解稿一致（任务 5 的回归有检查），取第一个有文字的。
                foreach (var narration in FindObjectsOfType<LandmarkNarration>(true))
                {
                    if (narration == null || string.IsNullOrEmpty(narration.locationId) || string.IsNullOrEmpty(narration.narrationText)) continue;
                    if (!narrations.ContainsKey(narration.locationId)) narrations[narration.locationId] = narration;
                }
            }
            LandmarkNarration found;
            return narrations.TryGetValue(locationId ?? "", out found) ? found : null;
        }

        /// <summary>
        /// 分页：先按换行分段，再用字幕的分句规则（SubtitleTrack.SplitSentences）分句；
        /// 依次往当前页里加句子，fits 判断放不下时另起一页。单独一句也放不下时仍然单独成页（不截断）。
        /// </summary>
        public static List<string> Paginate(string text, Func<string, bool> fits)
        {
            var result = new List<string>();
            string current = "";
            foreach (string rawParagraph in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string paragraph = rawParagraph.Trim();
                if (paragraph.Length == 0) continue;
                bool firstInParagraph = true;
                foreach (string sentence in SubtitleTrack.SplitSentences(paragraph))
                {
                    string candidate = current.Length == 0 ? sentence : current + (firstInParagraph ? "\n" : "") + sentence;
                    if (current.Length == 0 || fits(candidate)) current = candidate;
                    else
                    {
                        result.Add(current);
                        current = sentence;
                    }
                    firstInParagraph = false;
                }
            }
            if (current.Length > 0) result.Add(current);
            if (result.Count == 0) result.Add("");
            return result;
        }
    }
}

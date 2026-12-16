using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 今昔对比图册（任务 10 / 影院放映厅升级）：影像面板里的「图册」页。
    /// 照片原生贴图由 CinemaStage 直接投到前方 7.2 m 巨幕（无 CinemaStage 时回退到面板 RawImage）；
    /// 底部播控台信息条显示昔 / 今、年代、时期或依据、说明和出处，以及缩略图指示条和左右切换按钮。
    ///
    /// 照片来自 GalleryBank（Resources/Gallery/&lt;locationId&gt;/），打开时把这个地标的照片全部读进来（缩略图要用），
    /// 关闭面板时 MediaPanel 调用 <see cref="Unload"/> 全部卸载，反复开关贴图内存不累积。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GalleryView : MonoBehaviour
    {
        public UITheme theme;

        [Header("照片")]
        [Tooltip("照片的显示区（巨幕模式下仅保留比例计算与无舞台回退）")]
        public RectTransform photoArea;
        public RawImage photo;
        public TMP_Text emptyText;
        public float photoPadding = 8f;
        [Tooltip("为 true 时照片由 3D 影院巨幕渲染，关闭面板上的 RawImage 免得多画一层")]
        public bool renderOnCinemaScreen = true;

        [Header("信息卡")]
        public Image eraBadge;
        public TMP_Text eraText;
        public TMP_Text pageText;
        [Tooltip("年代（金色 40）、时期或依据（灰色）、说明（米白）合在一段富文本里，自动换行")]
        public TMP_Text infoText;
        public TMP_Text sourceText;
        public Color historicColor = new Color32(0xC2, 0x3B, 0x22, 255); // 与任务 8 的印章同一种朱红
        public Color modernColor = new Color32(0x4C, 0xAF, 0x7A, 255);

        [Header("翻页")]
        public Button prevButton;
        public Button nextButton;
        public RawImage[] thumbnails = new RawImage[0];
        public RectTransform thumbnailHighlight;
        public Vector2 thumbnailSize = new Vector2(98f, 62f);
        public float thumbnailGap = 14f;
        [Range(0f, 1f)] public float dimmedThumbnail = 0.55f;

        [Header("文字")]
        public string historicLabel = "昔";
        public string modernLabel = "今";
        public string sourcePrefix = "出处：";
        public string emptyMessage = "该地标暂无图片";

        /// <summary>有视频的地标在第 1 张照片点「上一个」可切回视频页。</summary>
        [NonSerialized] public bool allowPrevBeforeFirst;
        public event Action PrevFromFirstRequested;
        public event Action Changed;

        readonly List<GalleryBank.Photo> photos = new List<GalleryBank.Photo>();
        readonly List<Texture2D> textures = new List<Texture2D>();

        /// <summary>当前显示的地标；没有内容时为空字符串。</summary>
        public string LocationId { get; private set; } = "";
        public int PageIndex { get; private set; }
        public int PageCount { get { return photos.Count; } }
        public GalleryBank.Photo CurrentPhoto { get { return PageIndex < photos.Count ? photos[PageIndex] : null; } }
        public Texture2D CurrentTexture { get { return PageIndex < textures.Count ? textures[PageIndex] : null; } }

        /// <summary>当前读进内存、还没卸载的照片数。</summary>
        public int LoadedCount
        {
            get
            {
                int count = 0;
                foreach (var texture in textures)
                    if (texture != null) count++;
                return count;
            }
        }

        /// <summary>累计读取 / 卸载的照片张数，给一键回归用。</summary>
        public static int LoadTotal { get; private set; }
        public static int UnloadTotal { get; private set; }

        /// <summary>显示某个地标的图册，回到第 1 张。已经在显示这个地标时不重新读取。</summary>
        public void Show(string locationId, int startIndex = 0)
        {
            locationId = locationId ?? "";
            if (locationId.Length == 0 || locationId != LocationId || textures.Count == 0)
            {
                Unload();
                LocationId = locationId;

                var bank = GalleryBank.Load();
                var album = bank != null ? bank.Find(locationId) : null;
                if (album != null && album.photos != null)
                    foreach (var item in album.photos)
                    {
                        if (item == null) continue;
                        var texture = Resources.Load<Texture2D>(GalleryBank.PhotoPath(album.locationId, item));
                        if (texture == null)
                        {
                            Debug.LogWarning("[GalleryView] 找不到照片 " + GalleryBank.PhotoPath(album.locationId, item));
                            continue;
                        }
                        photos.Add(item);
                        textures.Add(texture);
                        LoadTotal++;
                    }

                LayoutThumbnails();
            }
            SetPage(startIndex);
        }

        /// <summary>卸载读进来的照片，清空显示。关闭面板时调用。</summary>
        public void Unload()
        {
            if (photo != null)
            {
                photo.texture = null;
                photo.enabled = false;
            }
            foreach (var thumbnail in thumbnails)
                if (thumbnail != null) thumbnail.texture = null;
            var changed = Changed;
            texturesForUnloadTrigger = true;
            if (changed != null) changed(); // 先让巨幕解除引用，再 UnloadAsset
            texturesForUnloadTrigger = false;

            foreach (var texture in textures)
            {
                if (texture == null) continue;
                Resources.UnloadAsset(texture);
                UnloadTotal++;
            }
            textures.Clear();
            photos.Clear();
            LocationId = "";
            PageIndex = 0;
        }

        bool texturesForUnloadTrigger;
        public bool IsUnloading { get { return texturesForUnloadTrigger; } }

        public void OnPrevClicked()
        {
            if (PageIndex <= 0 && allowPrevBeforeFirst)
            {
                var req = PrevFromFirstRequested;
                if (req != null) req();
                return;
            }
            SetPage(PageIndex - 1);
        }

        public void OnNextClicked()
        {
            SetPage(PageIndex + 1);
        }

        public void RefreshNavButtons()
        {
            bool empty = photos.Count == 0;
            if (prevButton != null) prevButton.interactable = (!empty && PageIndex > 0) || allowPrevBeforeFirst;
            if (nextButton != null) nextButton.interactable = !empty && PageIndex < photos.Count - 1;
        }

        void SetPage(int index)
        {
            bool empty = photos.Count == 0;
            PageIndex = empty ? 0 : Mathf.Clamp(index, 0, photos.Count - 1);
            var item = CurrentPhoto;
            var texture = CurrentTexture;

            if (photo != null)
            {
                photo.texture = texture;
                photo.enabled = texture != null && !renderOnCinemaScreen;
                if (texture != null) photo.rectTransform.sizeDelta = Fit(texture, photoArea != null ? photoArea.rect.size : photo.rectTransform.rect.size, photoPadding);
            }
            if (emptyText != null) emptyText.gameObject.SetActive(empty);

            if (eraBadge != null)
            {
                eraBadge.gameObject.SetActive(!empty);
                if (item != null) eraBadge.color = item.historic ? historicColor : modernColor;
            }
            if (eraText != null) eraText.text = item == null ? "" : item.historic ? historicLabel : modernLabel;
            if (pageText != null) pageText.text = empty ? "" : (PageIndex + 1) + " / " + photos.Count;
            if (infoText != null) infoText.text = item == null ? emptyMessage : InfoText(item, theme);
            if (sourceText != null) sourceText.text = item == null ? "" : sourcePrefix + (string.IsNullOrEmpty(item.source) ? "待补充" : item.source);
            RefreshNavButtons();

            for (int i = 0; i < thumbnails.Length; i++)
            {
                if (thumbnails[i] == null || i >= photos.Count) continue;
                float k = i == PageIndex ? 1f : dimmedThumbnail;
                thumbnails[i].color = new Color(k, k, k, 1f);
            }
            if (thumbnailHighlight != null)
            {
                bool show = !empty && PageIndex < thumbnails.Length && thumbnails[PageIndex] != null;
                thumbnailHighlight.gameObject.SetActive(show);
                if (show) thumbnailHighlight.anchoredPosition = thumbnails[PageIndex].rectTransform.anchoredPosition;
            }

            var changed = Changed;
            if (changed != null) changed();
        }

        /// <summary>缩略图按张数居中排成一行，多余的格子隐藏；每格铺满裁切。</summary>
        void LayoutThumbnails()
        {
            int count = Mathf.Min(photos.Count, thumbnails.Length);
            float total = count * thumbnailSize.x + Mathf.Max(0, count - 1) * thumbnailGap;
            for (int i = 0; i < thumbnails.Length; i++)
            {
                var thumbnail = thumbnails[i];
                if (thumbnail == null) continue;
                bool used = i < count;
                thumbnail.gameObject.SetActive(used);
                if (!used) continue;
                var rect = thumbnail.rectTransform;
                rect.sizeDelta = thumbnailSize;
                rect.anchoredPosition = new Vector2(-total / 2f + thumbnailSize.x / 2f + i * (thumbnailSize.x + thumbnailGap), 0f);
                thumbnail.texture = textures[i];
                thumbnail.uvRect = ProgressPanel.Cover(textures[i], thumbnailSize);
            }
        }

        /// <summary>按原比例放进 area，四周留 padding。</summary>
        public static Vector2 Fit(Texture texture, Vector2 area, float padding)
        {
            var room = new Vector2(Mathf.Max(1f, area.x - 2f * padding), Mathf.Max(1f, area.y - 2f * padding));
            if (texture == null || texture.width <= 0 || texture.height <= 0) return room;
            float scale = Mathf.Min(room.x / texture.width, room.y / texture.height);
            return new Vector2(texture.width * scale, texture.height * scale);
        }

        /// <summary>信息卡正文：金色年代（40 号粗体）、灰色的时期或依据、米白的说明，各占一段。</summary>
        public static string InfoText(GalleryBank.Photo item, UITheme theme)
        {
            if (item == null) return "";
            string gold = "#" + ColorUtility.ToHtmlStringRGB(theme != null ? theme.accentColor : new Color32(0xD9, 0xA4, 0x41, 255));
            string grey = "#" + ColorUtility.ToHtmlStringRGB(theme != null ? theme.secondaryTextColor : new Color32(0xA9, 0xB8, 0xC9, 255));
            float yearSize = theme != null ? theme.subtitleSize : 40f;
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(item.year)) parts.Add("<size=" + yearSize.ToString("0") + "><b><color=" + gold + ">" + item.year + "</color></b></size>");
            if (!string.IsNullOrEmpty(item.note)) parts.Add("<color=" + grey + ">" + item.note + "</color>");
            if (!string.IsNullOrEmpty(item.caption)) parts.Add(item.caption);
            return string.Join("\n", parts.ToArray());
        }
    }
}

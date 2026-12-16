#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SRTP.Tour.Cinema;
using SRTP.Tour.Editor.Cinema;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using static SRTP.Tour.Editor.ApplyTourLayout;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 10 / VR 影院放映厅升级：
    /// - 构建 3D 影院舞台 TourCinemaStage（7.2 m 处 7.68×4.32 m 巨幕 + 全封闭影厅环境）；
    /// - 将 VideoPanel 布局为位于巨幕下沿以下的前排悬浮播控台（1360×396，Canvas 中心 (0, -636)），不遮挡巨幕；
    /// - 图册照片导入上限提升至 4096（保持原比例、高阶各向异性过滤），杜绝任何分辨率降采样；
    /// - 提供独立菜单「SRTP/内容/只重建影像放映厅」，可在不动对话模式与可收起菜单的前提下单独重建影像放映厅。
    /// </summary>
    public static class ApplyMediaPanel
    {
        public const string GalleryRoot = "Assets/Resources/" + GalleryBank.Folder;
        public const string BankPath = "Assets/Resources/" + GalleryBank.ResourcePath + ".asset";
        public const int MaxPhotoSize = 4096;
        const string CircleSprite = ApplyTourProgress.Root + "/Sprites/tour_circle_fill.png";

        // 前排悬浮播控台（PanelArea 在 Canvas (0, -100)，故本地 y = -536 对应 Canvas y = -636，范围 [-834, -438]，完全在巨幕下沿 -428 以下）。
        public static readonly Vector2 PanelSize = new Vector2(1360f, 396f);
        public static readonly Vector2 ConsoleCanvasPosition = new Vector2(0f, -636f);
        public static readonly Vector2 ConsoleLocalPosition = new Vector2(0f, ConsoleCanvasPosition.y - PanelAreaPosition.y);
        const float HeaderY = 148f;
        const float MiddleY = 4f;
        const float BottomY = -146f;

        // 保留 16:9 备用尺寸供无舞台回退与比例计算
        public static readonly Vector2 VideoPosition = new Vector2(0f, 16f);
        public static readonly Vector2 VideoSize = new Vector2(924f, 520f);
        public static readonly Vector2 PhotoAreaPosition = new Vector2(0f, 16f);
        public static readonly Vector2 PhotoAreaSize = new Vector2(696f, 520f);
        public static readonly Vector2 InfoCardPosition = new Vector2(0f, MiddleY);
        public static readonly Vector2 InfoCardSize = new Vector2(1304f, 184f);
        public static readonly Vector2 ThumbnailSize = new Vector2(98f, 62f);

        // 「继续讲解」提示条：面板区下沿与提示文字之间（Canvas 坐标），不进视野中心 ±350。
        public static readonly Vector2 PromptPosition = new Vector2(0f, -476f);
        public static readonly Vector2 PromptSize = new Vector2(800f, 104f);
        static readonly Color PhotoBackground = new Color32(0x08, 0x10, 0x1C, 255);

        // ---------------------------------------------------------------- 用户 2026-10-06 确认的图册

        sealed class Seed
        {
            public readonly string File, Original, Year, Note, Caption, Source;
            public readonly bool Historic;
            public Seed(string file, string original, bool historic, string year, string note, string caption, string source)
            {
                File = file; Original = original; Historic = historic; Year = year; Note = note; Caption = caption; Source = source;
            }
        }

        sealed class SeedAlbum
        {
            public readonly string LocationId, LandmarkName;
            public readonly Seed[] Photos;
            public SeedAlbum(string locationId, string landmarkName, params Seed[] photos)
            {
                LocationId = locationId; LandmarkName = landmarkName; Photos = photos;
            }
        }

        const string Pending = "待补充";
        const string Vcg = "视觉中国";
        const bool Old = true;
        const bool Now = false;

        static readonly SeedAlbum[] Seeds =
        {
            new SeedAlbum("seu_door_01", "四牌楼大门",
                new Seed("door_1", "大门/大门4.png", Old, "清末", "两江师范学堂时期", "门额「两江师范学堂」，东大的前身之一", Pending),
                new Seed("door_2", "大门/大门1.png", Old, "1933～1949 年", "国立中央大学时期", "门额「国立中央大学」，门后可见大礼堂的穹顶", Pending),
                new Seed("door_3", "大门/大门3.png", Old, "1952～1988 年", "南京工学院时期", "门额「南京工学院」", Pending),
                new Seed("door_4", "大门/大门2.jpg", Now, "1988 年以后", "东南大学", "门额「东南大学」，门前挂起红灯笼", Pending)),
            new SeedAlbum("seu_dlt_01", "大礼堂",
                new Seed("hall_1", "大礼堂/大礼堂5.jpg", Old, "民国时期", "国立中央大学，具体年份待校核", "礼堂前搭起「统一建设」牌楼，门前停满汽车", Pending),
                new Seed("hall_2", "大礼堂/大礼堂3.jpg", Now, "2016 年", "据照片的拍摄信息", "早春的大礼堂与喷水池", Vcg),
                new Seed("hall_3", "大礼堂/大礼堂1.jpg", Now, "近年", "", "夏日，喷泉与大礼堂", Vcg),
                new Seed("hall_4", "大礼堂/大礼堂2.jpg", Now, "近年", "", "夜色中的大礼堂倒映在水池里", Vcg),
                new Seed("hall_5", "大礼堂/大礼堂4.jpg", Old, "年份待校核", "东南大学时期", "礼堂内景：中共东南大学第十次代表大会会场", Pending),
                new Seed("hall_6", "大礼堂/大礼堂6.jpg", Now, "近年", "", "礼堂内景：大会会场全景", Pending)),
            new SeedAlbum("seu_mei_01", "梅庵",
                new Seed("mei_1", "梅庵/梅庵1.png", Old, "1916 年", "据原图说明", "梅庵最初的三间草舍", Pending),
                new Seed("mei_2", "梅庵/梅庵2.png", Old, "民国时期", "1933 年改建后，待校核", "改建后的梅庵旧照", Pending),
                new Seed("mei_3", "梅庵/梅庵3.jpg", Now, "近年", "", "梅庵现貌，墙上悬「梅庵」匾", Pending),
                new Seed("mei_4", "梅庵/梅庵4.png", Now, "近年", "", "室内：中国社会主义青年团第二次全国代表大会史料展", Pending)),
            new SeedAlbum("seu_qian_01", "前工院",
                new Seed("qian_1", "前工院/前工院1.jpg", Old, "民国时期", "1929 年始建的原楼，待校核", "前工院原楼旧照", Pending),
                new Seed("qian_2", "前工院/前工院2.jpg", Now, "近年", "1987 年原地重建的现楼", "秋冬时节的前工院", Pending),
                new Seed("qian_3", "前工院/前工院3.jpg", Now, "近年", "1987 年原地重建的现楼", "夏日绿荫下的前工院", Pending)),
        };

        public static int SeedPhotoCount { get { return Seeds.Sum(a => a.Photos.Length); } }

        // ---------------------------------------------------------------- 菜单

        [MenuItem("SRTP/内容/只重建影像放映厅")]
        public static void ApplyCinemaOnlyMenu()
        {
            Debug.Log("[ApplyMediaPanel]\n" + ApplyCinemaOnly());
        }

        [MenuItem("SRTP/内容/套用影像面板与图册（任务 10）")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyMediaPanel]\n" + ApplyCinemaOnly());
        }

        [MenuItem("SRTP/内容/按登记重写今昔图册（任务 10）")]
        public static void RewriteBankMenu()
        {
            var log = new StringBuilder();
            WriteBank(EnsureBankAsset(log), log);
            Debug.Log("[ApplyMediaPanel]\n" + log);
        }

        [MenuItem("SRTP/内容/图册照片导入设置（任务 10）")]
        public static void ImportMenu()
        {
            var log = new StringBuilder();
            ImportPhotos(log);
            Debug.Log("[ApplyMediaPanel]\n" + log);
        }

        /// <summary>只重建影像放映厅（VideoPanel + TourCinemaStage + 继续讲解提示条），不改动对话模式和可收起菜单。</summary>
        public static string ApplyCinemaOnly()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var canvases = Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) return "场景里的 Canvas 数量是 " + canvases.Length + "，应为 1，未执行。";
            var canvas = canvases[0].transform;
            var videoPanel = Find(canvas, "VideoPanel");
            if (videoPanel == null) return "找不到 VideoPanel，未执行。";

            var log = new StringBuilder();
            var theme = ApplyTourTheme.EnsureAssets(log);
            Undo.SetCurrentGroupName("Apply Cinema Mode");
            int group = Undo.GetCurrentGroup();
            Build(canvas, videoPanel, theme, log);
            Undo.CollapseUndoOperations(group);
            return log.ToString();
        }

        // ---------------------------------------------------------------- 资源

        /// <summary>
        /// 图册照片的导入设置：最大 4096（100% 保留全部原图像素不降采样）、保持原尺寸比例（不缩放到 2 的幂）、
        /// 生成 mipmap + 负偏移与高阶各向异性过滤（巨幕直出采样 Mip 0 锐利清晰，缩略图不闪烁）、不要 alpha、不可读。
        /// 不改压缩格式和 Android 平台覆盖设置。
        /// </summary>
        public static int ImportPhotos(StringBuilder log)
        {
            int changed = 0, total = 0;
            if (!AssetDatabase.IsValidFolder(GalleryRoot)) return 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { GalleryRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                total++;
                bool dirty = false;
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
                if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
                if (importer.alphaSource != TextureImporterAlphaSource.None) { importer.alphaSource = TextureImporterAlphaSource.None; dirty = true; }
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                if (importer.filterMode != FilterMode.Trilinear) { importer.filterMode = FilterMode.Trilinear; dirty = true; }
                if (importer.anisoLevel != 9) { importer.anisoLevel = 9; dirty = true; }
                if (Mathf.Abs(importer.mipMapBias - (-0.35f)) > 0.01f) { importer.mipMapBias = -0.35f; dirty = true; }
                if (importer.maxTextureSize != MaxPhotoSize) { importer.maxTextureSize = MaxPhotoSize; dirty = true; }
                if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                if (importer.isReadable) { importer.isReadable = false; dirty = true; }
                if (!dirty) continue;
                importer.SaveAndReimport();
                changed++;
            }
            log.AppendLine("图册照片 " + total + " 张，更新导入设置的 " + changed + " 张（最大 " + MaxPhotoSize + "，原分辨率保留，aniso=9）。");
            return changed;
        }

        public static GalleryBank EnsureBank(StringBuilder log)
        {
            bool existed = AssetDatabase.LoadAssetAtPath<GalleryBank>(BankPath) != null;
            var bank = EnsureBankAsset(log);
            if (!existed) WriteBank(bank, log);
            return bank;
        }

        static GalleryBank EnsureBankAsset(StringBuilder log)
        {
            var bank = AssetDatabase.LoadAssetAtPath<GalleryBank>(BankPath);
            if (bank != null) return bank;
            if (!AssetDatabase.IsValidFolder(GalleryRoot)) AssetDatabase.CreateFolder("Assets/Resources", GalleryBank.Folder);
            bank = ScriptableObject.CreateInstance<GalleryBank>();
            AssetDatabase.CreateAsset(bank, BankPath);
            log.AppendLine("创建图册资源 " + BankPath);
            return bank;
        }

        static void WriteBank(GalleryBank bank, StringBuilder log)
        {
            Undo.RecordObject(bank, "Write Gallery Bank");
            bank.albums = Seeds.Select(a => new GalleryBank.Album
            {
                locationId = a.LocationId,
                landmarkName = a.LandmarkName,
                photos = a.Photos.Select(p => new GalleryBank.Photo
                {
                    file = p.File,
                    historic = p.Historic,
                    year = p.Year,
                    note = p.Note,
                    caption = p.Caption,
                    source = p.Source,
                    originalFile = p.Original,
                }).ToList(),
            }).ToList();
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            log.AppendLine("图册写入 " + bank.albums.Count + " 个地标、" + SeedPhotoCount + " 张照片。");
        }

        // ---------------------------------------------------------------- 界面与 3D 影厅

        public static MediaPanel Build(Transform canvas, Transform panel, UITheme theme, StringBuilder log)
        {
            ImportPhotos(log);
            EnsureBank(log);
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;

            // 1. 3D 影院放映厅舞台
            var stage = BuildCinemaStage.EnsureStage(canvas.gameObject.scene, canvas, log);

            // 2. 前排悬浮播控台（位于巨幕下沿以下，不遮挡巨幕）
            Place(panel, ConsoleLocalPosition, PanelSize);
            StyleConsolePanel(panel, theme);

            // ---- 第 1 行：标签（「视频 / 图册」）或图标、地标标题、「回正视角」、「退出影院」
            var tabs = Ensure(panel, "MediaTabs");
            Stretch(tabs);
            var videoTab = IconButton(tabs, "VideoTab", new Vector2(-572f, HeaderY), new Vector2(160f, 64f), "movie", "视频", theme, false, false);
            var galleryTab = IconButton(tabs, "GalleryTab", new Vector2(-394f, HeaderY), new Vector2(160f, 64f), "photo_library", "图册", theme, false, false);
            var icon = Ensure(panel, "MediaIcon", typeof(Image));
            Place(icon, new Vector2(-626f, HeaderY), new Vector2(48f, 48f));
            SetIcon(icon, theme, "photo_library", theme.accentColor);

            var title = Ensure(panel, "MediaTitle", typeof(TextMeshProUGUI));
            SetLabel(title, titleFont, "影像", theme.subtitleSize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);

            var recenter = IconButton(panel, "CinemaRecenterButton", new Vector2(332f, HeaderY), new Vector2(196f, 64f), "center_focus_strong", "回正视角", theme, false, false);

            var close = Find(panel, "Button(close)");
            Place(close, new Vector2(550f, HeaderY), new Vector2(196f, 64f));
            var closeButton = close.GetComponent<Button>();
            StyleExistingButton(closeButton, theme, theme.secondaryButton, true);
            var closeLabel = close.GetComponentInChildren<TMP_Text>(true);
            if (closeLabel != null)
            {
                Undo.RecordObject(closeLabel, UndoName);
                closeLabel.text = "退出影院";
                closeLabel.font = theme.bodyFont;
                closeLabel.fontSize = theme.buttonLabelSize;
                closeLabel.fontStyle = FontStyles.Bold;
                closeLabel.color = theme.secondaryButton.label;
                closeLabel.alignment = TextAlignmentOptions.Center;
                closeLabel.raycastTarget = false;
            }

            // ---- 第 3 行两侧共用按钮：统一「上一个 / 下一个」（视频与图册连续切换）
            var prevItem = IconButton(panel, "MediaPrevButton", new Vector2(-554f, BottomY), new Vector2(196f, 68f), "chevron_left", "上一个", theme, false, false);
            var nextItem = IconButton(panel, "MediaNextButton", new Vector2(554f, BottomY), new Vector2(196f, 68f), "chevron_right", "下一个", theme, true, false);

            // ---- 视频页（第 2 行进度状态 + 第 3 行中央播放/重播）
            var videoPage = Ensure(panel, "VideoPage");
            Stretch(videoPage);
            var frame = Ensure(videoPage, "VideoFrame", typeof(Image));
            Place(frame, VideoPosition, VideoSize);
            SetSolid(frame, Color.black);
            var frameImg = frame.GetComponent<Image>();
            Undo.RecordObject(frameImg, UndoName);
            frameImg.enabled = false; // 画面在 3D 巨幕上，底板隐藏

            var raw = Find(panel, "RawImage");
            Reparent(raw, videoPage);
            Place(raw, VideoPosition, VideoSize);
            var rawImage = raw.GetComponent<RawImage>();
            Undo.RecordObject(rawImage, UndoName);
            rawImage.texture = null;
            rawImage.color = Color.white;
            rawImage.raycastTarget = false;
            rawImage.enabled = false;

            var status = Ensure(videoPage, "VideoStatus", typeof(TextMeshProUGUI));
            Place(status, new Vector2(0f, 38f), new Vector2(760f, 48f));
            SetLabel(status, theme.bodyFont, "", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);

            var track = Ensure(videoPage, "MediaProgressTrack", typeof(Image));
            Place(track, new Vector2(-96f, -20f), new Vector2(860f, 18f));
            SetBar(track, theme, theme.cardColor);
            var fill = Ensure(track, "MediaProgressFill", typeof(Image));
            var fillRect = (RectTransform)fill;
            Undo.RecordObject(fillRect, UndoName);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.pivot = new Vector2(0f, 0.5f);
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            fillRect.anchoredPosition3D = Vector3.zero;
            fillRect.localRotation = Quaternion.identity;
            fillRect.localScale = Vector3.one;
            SetBar(fill, theme, theme.accentColor);

            var time = Ensure(videoPage, "MediaTime", typeof(TextMeshProUGUI));
            Place(time, new Vector2(460f, -20f), new Vector2(220f, 44f));
            SetLabel(time, theme.bodyFont, "0:00 / 0:00", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineRight, FontStyles.Normal);

            var play = IconButton(videoPage, "MediaPlayButton", new Vector2(-112f, BottomY), new Vector2(200f, 68f), "play_arrow", "播放", theme, false, true);
            var replay = IconButton(videoPage, "MediaReplayButton", new Vector2(112f, BottomY), new Vector2(200f, 68f), "replay", "重播", theme, false, false);

            // ---- 图册页（第 2 行今昔信息铭牌 + 第 3 行中央缩略图条）
            var galleryPage = Ensure(panel, "GalleryPage");
            Stretch(galleryPage);

            // 旧版独立翻页按钮若存在则停用（已统一到 MediaPrevButton / MediaNextButton）
            foreach (string oldBtn in new[] { "GalleryPrevButton", "GalleryNextButton" })
            {
                var old = galleryPage.Find(oldBtn);
                if (old != null) SetActive(old.gameObject, false);
            }

            var photoFrame = Ensure(galleryPage, "GalleryPhotoFrame", typeof(Image));
            Place(photoFrame, PhotoAreaPosition, PhotoAreaSize);
            SetCard(photoFrame, theme, PhotoBackground);
            var pfImg = photoFrame.GetComponent<Image>();
            Undo.RecordObject(pfImg, UndoName);
            pfImg.enabled = false;

            var photo = Ensure(photoFrame, "GalleryPhoto", typeof(RawImage));
            Place(photo, Vector2.zero, PhotoAreaSize - new Vector2(16f, 16f));
            var photoImage = photo.GetComponent<RawImage>();
            Undo.RecordObject(photoImage, UndoName);
            photoImage.texture = null;
            photoImage.raycastTarget = false;
            photoImage.enabled = false;

            var empty = Ensure(galleryPage, "GalleryEmpty", typeof(TextMeshProUGUI));
            Place(empty, new Vector2(0f, MiddleY), new Vector2(600f, 52f));
            SetLabel(empty, theme.bodyFont, "该地标暂无图片", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);
            SetActive(empty.gameObject, false);

            var card = Ensure(galleryPage, "GalleryInfoCard", typeof(Image));
            Place(card, InfoCardPosition, InfoCardSize);
            SetCard(card, theme, new Color32(0x11, 0x19, 0x28, 238));
            var badge = Ensure(card, "EraBadge", typeof(Image));
            Place(badge, new Vector2(-596f, 34f), new Vector2(68f, 68f));
            ApplyTourProgress.SetPicture(badge, CircleSprite, new Color32(0xC2, 0x3B, 0x22, 255));
            var badgeText = Ensure(badge, "EraBadgeText", typeof(TextMeshProUGUI));
            Stretch(badgeText);
            SetLabel(badgeText, titleFont, "昔", 42f, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);

            var pageText = Ensure(card, "GalleryPageText", typeof(TextMeshProUGUI));
            Place(pageText, new Vector2(-596f, -44f), new Vector2(116f, 42f));
            SetLabel(pageText, theme.bodyFont, "1 / 4", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);

            var info = Ensure(card, "GalleryInfoText", typeof(TextMeshProUGUI));
            Place(info, new Vector2(-96f, 0f), new Vector2(850f, 168f));
            SetLabel(info, theme.bodyFont, "", theme.bodySize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var infoText = info.GetComponent<TMP_Text>();
            Undo.RecordObject(infoText, UndoName);
            infoText.enableWordWrapping = true;
            infoText.richText = true;
            infoText.paragraphSpacing = 6f;

            var source = Ensure(card, "GallerySource", typeof(TextMeshProUGUI));
            Place(source, new Vector2(492f, -52f), new Vector2(300f, 44f));
            SetLabel(source, theme.bodyFont, "出处：待补充", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineRight, FontStyles.Normal);

            var strip = Ensure(galleryPage, "GalleryStrip");
            Place(strip, new Vector2(0f, BottomY), new Vector2(660f, 68f));
            var thumbnails = new List<RawImage>();
            for (int i = 0; i < GalleryBank.MaxPhotos; i++)
            {
                var thumb = Ensure(strip, "Thumb" + (i + 1), typeof(RawImage));
                Place(thumb, Vector2.zero, ThumbnailSize);
                var thumbImage = thumb.GetComponent<RawImage>();
                Undo.RecordObject(thumbImage, UndoName);
                thumbImage.texture = null;
                thumbImage.raycastTarget = false;
                thumbnails.Add(thumbImage);
            }
            var highlight = Ensure(strip, "ThumbHighlight", typeof(Image));
            Place(highlight, Vector2.zero, ThumbnailSize + new Vector2(8f, 8f));
            ApplyTourProgress.SetRing(highlight, theme);
            highlight.SetAsLastSibling();

            var gallery = galleryPage.GetComponent<GalleryView>();
            if (gallery == null) gallery = Undo.AddComponent<GalleryView>(galleryPage.gameObject);
            Undo.RecordObject(gallery, UndoName);
            gallery.theme = theme;
            gallery.photoArea = (RectTransform)photoFrame;
            gallery.photo = photoImage;
            gallery.renderOnCinemaScreen = true;
            gallery.emptyText = empty.GetComponent<TMP_Text>();
            gallery.eraBadge = badge.GetComponent<Image>();
            gallery.eraText = badgeText.GetComponent<TMP_Text>();
            gallery.pageText = pageText.GetComponent<TMP_Text>();
            gallery.infoText = infoText;
            gallery.sourceText = source.GetComponent<TMP_Text>();
            gallery.historicColor = new Color32(0xC2, 0x3B, 0x22, 255);
            gallery.modernColor = theme.successColor;
            gallery.prevButton = prevItem;
            gallery.nextButton = nextItem;
            gallery.thumbnails = thumbnails.ToArray();
            gallery.thumbnailHighlight = (RectTransform)highlight;
            gallery.thumbnailSize = ThumbnailSize;

            // ---- 「继续讲解」提示条
            var prompt = BuildPrompt(canvas, theme);

            // ---- 面板组件接线
            var media = panel.GetComponent<MediaPanel>();
            if (media == null) media = Undo.AddComponent<MediaPanel>(panel.gameObject);
            Undo.RecordObject(media, UndoName);
            media.theme = theme;
            media.mediaEntry = Object.FindObjectsOfType<PlayMediaEntry>(true).FirstOrDefault();
            media.resumePrompt = prompt;
            media.cinemaStage = stage;
            media.tabs = tabs.gameObject;
            media.videoTab = videoTab;
            media.galleryTab = galleryTab;
            media.headerIcon = icon.GetComponent<Image>();
            media.titleText = title.GetComponent<TMP_Text>();
            BuildBackgroundSwitch(media);
            media.recenterButton = recenter;
            media.prevItemButton = prevItem;
            media.prevItemIcon = prevItem.transform.Find("Icon").GetComponent<Image>();
            media.prevItemLabel = prevItem.transform.Find("Label").GetComponent<TMP_Text>();
            media.nextItemButton = nextItem;
            media.nextItemIcon = nextItem.transform.Find("Icon").GetComponent<Image>();
            media.nextItemLabel = nextItem.transform.Find("Label").GetComponent<TMP_Text>();
            media.videoPage = videoPage.gameObject;
            media.videoImage = rawImage;
            media.videoStatusText = status.GetComponent<TMP_Text>();
            media.playButton = play;
            media.playIcon = play.transform.Find("Icon").GetComponent<Image>();
            media.playLabel = play.transform.Find("Label").GetComponent<TMP_Text>();
            media.replayButton = replay;
            media.replayIcon = replay.transform.Find("Icon").GetComponent<Image>();
            media.replayLabel = replay.transform.Find("Label").GetComponent<TMP_Text>();
            media.progressFill = fillRect;
            media.timeText = time.GetComponent<TMP_Text>();
            media.galleryPage = galleryPage.gameObject;
            media.gallery = gallery;

            SetClick(videoTab, media.OnVideoTabClicked);
            SetClick(galleryTab, media.OnGalleryTabClicked);
            SetClick(recenter, media.OnRecenterClicked);
            SetClick(prevItem, media.OnPrevItemClicked);
            SetClick(nextItem, media.OnNextItemClicked);
            SetClick(play, media.OnPlayClicked);
            SetClick(replay, media.OnReplayClicked);

            if (media.mediaEntry != null && media.mediaEntry.videoPlayer != null)
            {
                var player = media.mediaEntry.videoPlayer;
                Undo.RecordObject(player, UndoName);
                player.renderMode = VideoRenderMode.RenderTexture;
                player.targetTexture = null;
                player.playOnAwake = false;
            }
            else log.AppendLine("WARN 没有找到 PlayMediaEntry / VideoPlayer。");

            SetActive(tabs.gameObject, true);
            SetActive(icon.gameObject, false);
            SetActive(videoPage.gameObject, true);
            SetActive(galleryPage.gameObject, false);
            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            log.AppendLine("影像放映厅：巨幕 " + CinemaStage.ScreenWidth + "×" + CinemaStage.ScreenHeight + " m，播控台 "
                + PanelSize.x + "×" + PanelSize.y + "；图册 " + SeedPhotoCount + " 张。");
            return media;
        }

        public static void BuildBackgroundSwitch(MediaPanel media)
        {
            Undo.RecordObject(media, UndoName);
            media.titlePositionWithTabs = new Vector2(-131f, HeaderY);
            media.titleSizeWithTabs = new Vector2(314f, 64f);
            media.titlePositionAlone = new Vector2(-274f, HeaderY);
            media.titleSizeAlone = new Vector2(600f, 64f);
            Place(media.titleText.transform, media.titlePositionWithTabs, media.titleSizeWithTabs);
            Undo.RecordObject(media.titleText, UndoName);
            media.titleText.enableAutoSizing = true;
            media.titleText.fontSizeMax = media.theme.subtitleSize;
            media.titleText.fontSizeMin = 28f;
            var button = ApplyTourProgress.TextButton(media.transform, "CinemaBackgroundButton",
                new Vector2(134f, HeaderY), new Vector2(176f, 64f), "透视模式", media.theme);
            StyleExistingButton(button, media.theme, media.theme.secondaryButton, false);
            media.backgroundModeLabel = button.GetComponentInChildren<TMP_Text>(true);
            SetClick(button, media.OnBackgroundModeClicked);
            EditorUtility.SetDirty(media);
        }

        static void StyleConsolePanel(Transform panel, UITheme theme)
        {
            var image = panel.GetComponent<Image>();
            if (image == null) image = Undo.AddComponent<Image>(panel.gameObject);
            Undo.RecordObject(image, UndoName);
            image.sprite = theme.panelSprite;
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.pixelsPerUnitMultiplier = 1f;
            image.color = new Color(0.66f, 0.70f, 0.78f, 0.94f);
            image.raycastTarget = true;

            var group = panel.GetComponent<CanvasGroup>();
            if (group == null) group = Undo.AddComponent<CanvasGroup>(panel.gameObject);
            var animator = panel.GetComponent<UIPanelAnimator>();
            if (animator == null) animator = Undo.AddComponent<UIPanelAnimator>(panel.gameObject);
            Undo.RecordObject(animator, UndoName);
            animator.theme = theme;
            animator.fadeInOnEnable = true;
            animator.playSounds = false;
        }

        static NarrationResumePrompt BuildPrompt(Transform canvas, UITheme theme)
        {
            var root = Ensure(canvas, "NarrationResumePrompt");
            Stretch(root);
            var card = Ensure(root, "ResumePromptCard", typeof(Image), typeof(CanvasGroup));
            Place(card, PromptPosition, PromptSize);
            var cardImage = card.GetComponent<Image>();
            Undo.RecordObject(cardImage, UndoName);
            cardImage.sprite = theme.panelSprite;
            cardImage.type = Image.Type.Sliced;
            cardImage.fillCenter = true;
            cardImage.color = Color.white;
            cardImage.raycastTarget = false;
            var icon = Ensure(card, "ResumeIcon", typeof(Image));
            Place(icon, new Vector2(-348f, 0f), new Vector2(44f, 44f));
            SetIcon(icon, theme, "record_voice_over", theme.accentColor);
            var text = Ensure(card, "ResumeText", typeof(TextMeshProUGUI));
            Place(text, new Vector2(-186f, 0f), new Vector2(260f, 56f));
            SetLabel(text, theme.bodyFont, "讲解已暂停", theme.bodySize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var resume = IconButton(card, "ResumeNarrationButton", new Vector2(90f, 0f), new Vector2(220f, 72f), "play_arrow", "继续讲解", theme, false, true);
            var dismiss = ApplyTourProgress.TextButton(card, "ResumeDismissButton", new Vector2(296f, 0f), new Vector2(160f, 72f), "不用了", theme);
            StyleExistingButton(dismiss, theme, theme.secondaryButton, true);

            var prompt = root.GetComponent<NarrationResumePrompt>();
            if (prompt == null) prompt = Undo.AddComponent<NarrationResumePrompt>(root.gameObject);
            Undo.RecordObject(prompt, UndoName);
            prompt.card = card.gameObject;
            prompt.group = card.GetComponent<CanvasGroup>();
            prompt.resumeButton = resume;
            prompt.dismissButton = dismiss;
            SetClick(resume, prompt.OnResumeClicked);
            SetClick(dismiss, prompt.OnDismissClicked);
            SetActive(card.gameObject, false);
            return prompt;
        }

        static Button IconButton(Transform parent, string name, Vector2 position, Vector2 size, string iconName, string text, UITheme theme, bool iconRight, bool primary)
        {
            var palette = primary ? theme.primaryButton : theme.secondaryButton;
            var button = Ensure(parent, name, typeof(Image), typeof(Button), typeof(UIFeedback));
            Place(button, position, size);
            float iconSize = size.y <= 64f ? 40f : 44f;
            float labelWidth = text.Length * theme.buttonLabelSize;
            float content = iconSize + 12f + labelWidth;
            float iconX = iconRight ? content / 2f - iconSize / 2f : -content / 2f + iconSize / 2f;
            float labelX = iconRight ? -content / 2f + labelWidth / 2f : content / 2f - labelWidth / 2f;
            var icon = Ensure(button, "Icon", typeof(Image));
            Place(icon, new Vector2(iconX, 0f), new Vector2(iconSize, iconSize));
            SetIcon(icon, theme, iconName, palette.label);
            var label = Ensure(button, "Label", typeof(TextMeshProUGUI));
            Place(label, new Vector2(labelX, 0f), new Vector2(labelWidth + 12f, 64f));
            SetLabel(label, theme.bodyFont, text, theme.buttonLabelSize, palette.label, TextAlignmentOptions.Center, FontStyles.Bold);
            var tmp = label.GetComponent<TMP_Text>();
            Undo.RecordObject(tmp, UndoName);
            tmp.margin = Vector4.zero;
            tmp.raycastTarget = false;
            SetTarget(button);
            var btn = button.GetComponent<Button>();
            StyleExistingButton(btn, theme, palette, false);
            return btn;
        }

        static void StyleExistingButton(Button btn, UITheme theme, UITheme.ButtonColors palette, bool isBack)
        {
            if (btn == null || theme == null) return;
            var img = btn.GetComponent<Image>();
            if (img != null)
            {
                Undo.RecordObject(img, UndoName);
                img.sprite = theme.roundSprite;
                img.type = Image.Type.Sliced;
                img.fillCenter = true;
                img.pixelsPerUnitMultiplier = 1f;
                img.color = Color.white;
                img.raycastTarget = true;
            }
            Undo.RecordObject(btn, UndoName);
            btn.transition = Selectable.Transition.ColorTint;
            btn.colors = theme.MakeColorBlock(palette, btn.colors);
            if (img != null) btn.targetGraphic = img;
            var feedback = btn.GetComponent<UIFeedback>();
            if (feedback == null) feedback = Undo.AddComponent<UIFeedback>(btn.gameObject);
            Undo.RecordObject(feedback, UndoName);
            feedback.theme = theme;
            feedback.scaleOnHover = true;
            feedback.clickClipOverride = isBack ? theme.backClip : null;
        }

        static void SetSolid(Transform target, Color color)
        {
            var image = target.GetComponent<Image>();
            Undo.RecordObject(image, UndoName);
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
        }

        static void SetCard(Transform target, UITheme theme, Color color)
        {
            var image = target.GetComponent<Image>();
            Undo.RecordObject(image, UndoName);
            image.sprite = theme.roundSprite;
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.pixelsPerUnitMultiplier = 1f;
            image.color = color;
            image.raycastTarget = false;
        }
    }
}
#endif

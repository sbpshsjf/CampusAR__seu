#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static SRTP.Tour.Editor.ApplyTourLayout;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 8：新手引导、游览进度（集章）与校园地图的界面和资源。
    /// 由 ApplyTourLayout.Apply() 调用（菜单 SRTP/UI 主题/套用主界面布局），也可以用菜单 SRTP/内容/套用新手引导与游览进度（任务 8）单独执行，
    /// 后者同样走一遍完整的布局和主题。可以重复执行：对象按名字"有则复用、无则创建"，数值每次写入同样的值。
    ///
    /// 贴图（地图、图钉、印章、引导示意图）由 Python 脚本生成后放在 Assets/Tour/Progress/，脚本存在任务 8 备份的实施记录里；
    /// 缩略图由这里从 Assets/Editor/Vuforia/ImageTargetTextures/SEU_AR/ 读原图生成（只读，不移动原图）。
    /// </summary>
    public static class ApplyTourProgress
    {
        public const string Root = "Assets/Tour/Progress";
        public const string RouteConfigPath = Root + "/TourRouteConfig.asset";
        public const string MapPath = Root + "/Map/tour_campus_map.png";
        public const string ThumbnailRoot = "Assets/Resources/" + SearchHint.ThumbnailFolder;
        const string TargetImageRoot = "Assets/Editor/Vuforia/ImageTargetTextures/SEU_AR/";
        const string VisitClipPath = "Assets/ThirdParty/KenneyInterfaceSounds/Audio/maximize_006.ogg";
        public const int ThumbnailSize = 256;

        /// <summary>推荐路线（2026-10-04 用户确认）：大门 → 前工院 → 大礼堂 → 梅庵。图钉位置来自地图生成脚本（地图像素坐标）。</summary>
        sealed class StopSpec
        {
            public string LocationId, Thumbnail, Stamp;
            public Vector2 MapPixel;
            public bool PinBelow, LabelLeft;
        }

        static readonly StopSpec[] Stops =
        {
            new StopSpec { LocationId = "seu_door_01", Thumbnail = "door8", Stamp = "door", MapPixel = new Vector2(693.7f, 960.2f), LabelLeft = true },
            new StopSpec { LocationId = "seu_qian_01", Thumbnail = "qian11", Stamp = "qian", MapPixel = new Vector2(965.1f, 703.9f), LabelLeft = true },
            new StopSpec { LocationId = "seu_dlt_01", Thumbnail = "hall11", Stamp = "hall", MapPixel = new Vector2(678.6f, 372.8f) },
            new StopSpec { LocationId = "seu_mei_01", Thumbnail = "mei11", Stamp = "mei", MapPixel = new Vector2(59.1f, 58.7f), PinBelow = true },
        };

        /// <summary>新手引导三页（2026-10-04 用户确认的文案；任务 12 导航栏「帮助」换成「设置」，第 3 页跟着改，2026-10-07 用户选定）。</summary>
        public static readonly string[][] OnboardingPages =
        {
            new[] { "用手柄点按钮", "把手柄射线对准按钮，按下扳机就是点击", "左右手都能用，按 A 或 X 键也可以" },
            new[] { "选择地标", "在画面下方点一下地标照片，也可以看向建筑稍停自动识别", "选中后会出现金色框，并有提示音" }, // 地标手动选择（2026-10-15）；地标识别回归加「看向建筑」（2026-10-22 用户选定）
            new[] { "功能一览", "点「菜单」：讲解、详情、问答、挑战、影像、互动、进度、设置", "走完 4 个地标，集齐全部印章" }, // 地标互动展品（2026-10-19）加「互动」
        };

        static readonly string[,] NavTiles =
        {
            { "record_voice_over", "讲解" }, { "menu_book", "详情" }, { "question_answer", "问答" }, { "emoji_events", "挑战" },
            { "movie", "影像" }, { "touch_app", "互动" }, { "flag", "进度" }, { "settings", "设置" }, // 任务 12：「帮助」→「设置」；2026-10-19 加「互动」
        };

        // 卡片、路线清单、统计卡片的位置（PanelArea 坐标，中心为原点，面板 1100×640）
        static readonly float[] CardX = { -393f, -131f, 131f, 393f };
        static readonly float[] SlotX = { -366f, -122f, 122f, 366f };
        const float MapSide = 516f;
        static readonly Vector2 MapCenter = new Vector2(-268f, -40f);

        public sealed class Result
        {
            public GameObject Onboarding, Progress, Summary;
            public LandmarkSelector Selector; // 地标手动选择（2026-10-15）：挂在 SearchHint 上，「切换地标」按钮接它的 Clear
        }

        [MenuItem("SRTP/内容/套用新手引导与游览进度（任务 8）")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyTourProgress]\n" + ApplyTourLayout.Apply());
        }

        [MenuItem("SRTP/内容/重新生成目标图缩略图（任务 8）")]
        public static void ThumbnailsMenu()
        {
            var log = new StringBuilder();
            GenerateThumbnails(log);
            Debug.Log("[ApplyTourProgress]\n" + log);
        }

        /// <summary>建好任务 8 的界面（由 ApplyTourLayout.Apply 在建导航栏之后调用）。返回三个面板，供 PanelManager 接线。</summary>
        public static Result Build(Transform canvas, Transform area, UITheme theme, PanelManager manager, StringBuilder log)
        {
            GenerateThumbnails(log);
            ImportArt();
            var route = EnsureRouteConfig(log);
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ApplyTourTheme.TitleOutlineMaterialPath);

            var result = new Result
            {
                Onboarding = BuildOnboarding(area, theme, titleFont, manager).gameObject,
                Progress = BuildProgress(area, theme, titleFont, outline, route, manager).gameObject,
                Summary = BuildSummary(area, theme, titleFont, route, manager).gameObject,
            };
            BuildToast(canvas, theme, route);
            result.Selector = BuildSearchHint(canvas, theme, route);

            var progressRoot = EnsureRoot(canvas.gameObject.scene, "TourProgress", typeof(TourProgress));
            var progress = progressRoot.GetComponent<TourProgress>();
            Undo.RecordObject(progress, UndoName);
            progress.route = route;

            foreach (var panel in new[] { result.Onboarding, result.Progress, result.Summary }) SetActive(panel, false);
            log.AppendLine("任务 8 界面：新手引导、进度（含地图）、完成总结、到访提示、寻找提示。");
            return result;
        }

        // ---------------------------------------------------------------- 新手引导

        static OnboardingPanel BuildOnboarding(Transform area, UITheme theme, TMP_FontAsset titleFont, PanelManager manager)
        {
            var panel = Ensure(area, "OnboardingPanel", typeof(Image));
            Stretch(panel);
            var icon = Ensure(panel, "OnboardingIcon", typeof(Image));
            Place(icon, new Vector2(-494f, 264f), new Vector2(52f, 52f));
            SetIcon(icon, theme, "help_outline", theme.accentColor);
            var title = Ensure(panel, "OnboardingTitle", typeof(TextMeshProUGUI));
            Place(title, new Vector2(-55f, 264f), new Vector2(790f, 72f));
            SetLabel(title, titleFont, OnboardingPages[0][0], theme.titleSize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var page = Ensure(panel, "OnboardingPageText", typeof(TextMeshProUGUI));
            Place(page, ClosePosition, CloseSize);
            SetLabel(page, theme.bodyFont, "1 / 3", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);

            var art = Ensure(panel, "OnboardingArt", typeof(Image));
            Place(art, new Vector2(0f, 52f), new Vector2(760f, 300f));
            var trigger = Ensure(art, "ArtTrigger", typeof(Image));
            Place(trigger, Vector2.zero, new Vector2(720f, 300f));
            SetPicture(trigger, Root + "/Onboarding/tour_onboarding_trigger.png");
            var aim = Ensure(art, "ArtAim", typeof(Image));
            Place(aim, Vector2.zero, new Vector2(720f, 300f));
            SetPicture(aim, Root + "/Onboarding/tour_onboarding_aim.png");
            var nav = Ensure(art, "ArtNav");
            Place(nav, Vector2.zero, new Vector2(720f, 300f));
            for (int i = 0; i < NavTiles.GetLength(0); i++)
            {
                var tile = Ensure(nav, "Tile" + (i + 1), typeof(Image));
                Place(tile, new Vector2(-(NavTiles.GetLength(0) - 1) * 51f + i * 102f, 0f), new Vector2(92f, 120f)); // 按格数居中
                SetBar(tile, theme, theme.secondaryButton.normal);
                var tileIcon = Ensure(tile, "Icon", typeof(Image));
                Place(tileIcon, new Vector2(0f, 22f), new Vector2(48f, 48f));
                SetIcon(tileIcon, theme, NavTiles[i, 0], theme.textColor);
                var tileLabel = Ensure(tile, "Label", typeof(TextMeshProUGUI));
                Place(tileLabel, new Vector2(0f, -32f), new Vector2(92f, 44f));
                SetLabel(tileLabel, theme.bodyFont, NavTiles[i, 1], theme.bodySize, theme.textColor, TextAlignmentOptions.Center, FontStyles.Bold);
            }

            var line1 = Ensure(panel, "OnboardingLine1", typeof(TextMeshProUGUI));
            Place(line1, new Vector2(0f, -138f), new Vector2(1060f, 48f)); // 2026-10-19：导航说明 28 个字，36 号要 1008 宽
            SetLabel(line1, theme.bodyFont, OnboardingPages[0][1], 36f, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var line2 = Ensure(panel, "OnboardingLine2", typeof(TextMeshProUGUI));
            Place(line2, new Vector2(0f, -188f), new Vector2(1000f, 48f));
            SetLabel(line2, theme.bodyFont, OnboardingPages[0][2], 36f, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);

            var skip = TextButton(panel, "OnboardingSkipButton", new Vector2(-410f, -262f), new Vector2(200f, 72f), "跳过", theme);
            var next = TextButton(panel, "OnboardingNextButton", new Vector2(390f, -262f), new Vector2(240f, 72f), "下一步", theme);

            var component = panel.GetComponent<OnboardingPanel>();
            if (component == null) component = Undo.AddComponent<OnboardingPanel>(panel.gameObject);
            Undo.RecordObject(component, UndoName);
            var arts = new[] { trigger.gameObject, aim.gameObject, nav.gameObject };
            component.pages = OnboardingPages.Select((p, i) => new OnboardingPanel.Page { title = p[0], line1 = p[1], line2 = p[2], illustration = arts[i] }).ToArray();
            component.titleText = title.GetComponent<TMP_Text>();
            component.line1Text = line1.GetComponent<TMP_Text>();
            component.line2Text = line2.GetComponent<TMP_Text>();
            component.pageText = page.GetComponent<TMP_Text>();
            component.skipButton = skip;
            component.nextButton = next;
            component.nextLabel = next.GetComponentInChildren<TMP_Text>(true);
            SetClick(skip, component.OnSkipClicked);
            SetClick(next, component.OnNextClicked);
            SetActive(aim.gameObject, false);
            SetActive(nav.gameObject, false);
            return component;
        }

        // ---------------------------------------------------------------- 进度 + 地图

        static ProgressPanel BuildProgress(Transform area, UITheme theme, TMP_FontAsset titleFont, Material outline, TourRouteConfig route, PanelManager manager)
        {
            var panel = Ensure(area, "ProgressPanel", typeof(Image));
            Stretch(panel);
            var progressTab = TextButton(panel, "ProgressTabButton", new Vector2(-446f, 264f), CloseSize, "进度", theme);
            var mapTab = TextButton(panel, "MapTabButton", new Vector2(-270f, 264f), CloseSize, "地图", theme);
            var close = TextButton(panel, "ProgressCloseButton", ClosePosition, CloseSize, "关闭", theme);
            SetClick(close, manager.CloseCurrent);

            // ---- 进度页
            var page = Ensure(panel, "ProgressPage");
            Stretch(page);
            var cards = new List<ProgressPanel.Card>();
            for (int i = 0; i < Stops.Length; i++)
            {
                var card = Ensure(page, "ProgressCard" + (i + 1), typeof(Image));
                Place(card, new Vector2(CardX[i], 22f), new Vector2(248f, 400f));
                var thumb = Ensure(card, "Thumbnail", typeof(RawImage));
                Place(thumb, new Vector2(0f, 100f), new Vector2(224f, 168f));
                var raw = thumb.GetComponent<RawImage>();
                Undo.RecordObject(raw, UndoName);
                raw.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(ThumbnailRoot + "/" + Stops[i].Thumbnail + ".jpg");
                raw.uvRect = ProgressPanel.Cover(raw.texture, new Vector2(224f, 168f));
                raw.raycastTarget = false;
                // 挑战星级（任务 9 由 1 颗星标改为 3 颗，按最好一次的正确率点亮）：照片左上角的深蓝胶囊。
                var starBadge = Ensure(card, "StarBadge", typeof(Image));
                Place(starBadge, new Vector2(-46f, 158f), new Vector2(124f, 44f));
                SetBar(starBadge, theme, new Color(theme.panelColor.r, theme.panelColor.g, theme.panelColor.b, 1f));
                var cardStars = new Image[3];
                for (int s = 0; s < 3; s++)
                {
                    var star = Ensure(starBadge, s == 0 ? "Star" : "Star" + (s + 1), typeof(Image));
                    Place(star, new Vector2((s - 1) * 38f, 0f), new Vector2(34f, 34f));
                    SetIcon(star, theme, "star", theme.accentColor);
                    cardStars[s] = star.GetComponent<Image>();
                }
                var stamp = Ensure(card, "Stamp", typeof(Image));
                Place(stamp, new Vector2(0f, -136f), new Vector2(110f, 110f));
                SetPicture(stamp, Root + "/Stamps/tour_stamp_empty.png");
                Rotate(stamp, -10f);
                var name = Ensure(card, "Name", typeof(TextMeshProUGUI));
                Place(name, new Vector2(0f, -8f), new Vector2(232f, 52f));
                SetLabel(name, titleFont, "", theme.subtitleSize, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);
                var status = Ensure(card, "Status", typeof(TextMeshProUGUI));
                Place(status, new Vector2(0f, -54f), new Vector2(232f, 44f));
                SetLabel(status, theme.bodyFont, "未到访", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);
                var highlight = Ensure(card, "Highlight", typeof(Image));
                Stretch(highlight);
                SetRing(highlight, theme);
                cards.Add(new ProgressPanel.Card
                {
                    thumbnail = raw,
                    nameText = name.GetComponent<TMP_Text>(),
                    statusText = status.GetComponent<TMP_Text>(),
                    stamp = stamp.GetComponent<Image>(),
                    star = starBadge.GetComponent<Image>(),
                    stars = cardStars,
                    highlight = highlight.GetComponent<Image>(),
                });
            }
            var count = Ensure(page, "CountText", typeof(TextMeshProUGUI));
            Place(count, new Vector2(-300f, -262f), new Vector2(440f, 56f));
            SetLabel(count, titleFont, "已点亮 0 / 4", theme.subtitleSize, theme.accentColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var summaryButton = TextButton(page, "SummaryButton", new Vector2(190f, -262f), new Vector2(200f, 72f), "查看总结", theme);
            var reset = TextButton(page, "ResetButton", new Vector2(410f, -262f), new Vector2(200f, 72f), "重置进度", theme);
            var confirmGroup = Ensure(page, "ConfirmGroup");
            Stretch(confirmGroup);
            var confirmText = Ensure(confirmGroup, "ConfirmText", typeof(TextMeshProUGUI));
            Place(confirmText, new Vector2(-210f, -262f), new Vector2(600f, 56f));
            SetLabel(confirmText, theme.bodyFont, "确定清空全部到访记录？", theme.bodySize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var confirm = TextButton(confirmGroup, "ConfirmResetButton", new Vector2(190f, -262f), new Vector2(200f, 72f), "确认重置", theme);
            var cancel = TextButton(confirmGroup, "CancelResetButton", new Vector2(410f, -262f), new Vector2(200f, 72f), "取消", theme);

            // ---- 地图页
            var mapPage = Ensure(panel, "MapPage");
            Stretch(mapPage);
            var map = Ensure(mapPage, "MapImage", typeof(Image));
            Place(map, MapCenter, new Vector2(MapSide, MapSide));
            SetPicture(map, MapPath);
            var pins = new List<ProgressPanel.Pin>();
            for (int i = 0; i < Stops.Length; i++) pins.Add(BuildPin(map, i, Stops[i], theme, titleFont, outline));
            var badge = Ensure(map, "MapBadge", typeof(Image));
            Place(badge, new Vector2(-186f, -222f), new Vector2(128f, 52f));
            SetBar(badge, theme, new Color(theme.panelColor.r, theme.panelColor.g, theme.panelColor.b, 0.85f));
            var badgeText = Ensure(badge, "Label", typeof(TextMeshProUGUI));
            Stretch(badgeText);
            SetLabel(badgeText, theme.bodyFont, "示意图", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var north = Ensure(map, "NorthArrow", typeof(Image));
            Place(north, new Vector2(222f, 222f), new Vector2(44f, 44f));
            SetIcon(north, theme, "arrow_forward", theme.textColor);
            Rotate(north, 90f);
            var northText = Ensure(map, "NorthText", typeof(TextMeshProUGUI));
            Place(northText, new Vector2(222f, 184f), new Vector2(60f, 44f));
            SetLabel(northText, titleFont, "北", theme.bodySize, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);
            SetOutline(northText, outline);

            var routeTitle = Ensure(mapPage, "RouteTitle", typeof(TextMeshProUGUI));
            Place(routeTitle, new Vector2(268f, 196f), new Vector2(500f, 56f));
            SetLabel(routeTitle, titleFont, "推荐路线", theme.subtitleSize, theme.accentColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var routeCount = Ensure(mapPage, "RouteCount", typeof(TextMeshProUGUI));
            Place(routeCount, new Vector2(268f, 196f), new Vector2(500f, 56f));
            SetLabel(routeCount, theme.bodyFont, "已点亮 0 / 4", theme.bodySize, theme.textColor, TextAlignmentOptions.MidlineRight, FontStyles.Normal);
            var rows = new List<ProgressPanel.Row>();
            for (int i = 0; i < Stops.Length; i++)
            {
                var row = Ensure(mapPage, "RouteRow" + (i + 1), typeof(Image));
                Place(row, new Vector2(268f, 112f - i * 104f), new Vector2(500f, 92f));
                var rowBadge = Ensure(row, "Badge", typeof(Image));
                Place(rowBadge, new Vector2(-210f, 0f), new Vector2(52f, 52f));
                SetPicture(rowBadge, Root + "/Sprites/tour_circle_fill.png", theme.accentColor);
                var rowRing = Ensure(row, "BadgeRing", typeof(Image));
                Place(rowRing, new Vector2(-210f, 0f), new Vector2(52f, 52f));
                SetPicture(rowRing, Root + "/Sprites/tour_ring_circle.png", theme.secondaryTextColor);
                var number = Ensure(row, "Number", typeof(TextMeshProUGUI));
                Place(number, new Vector2(-210f, 0f), new Vector2(52f, 52f));
                SetLabel(number, theme.bodyFont, (i + 1).ToString(), theme.bodySize, theme.onAccentTextColor, TextAlignmentOptions.Center, FontStyles.Bold);
                var rowName = Ensure(row, "Name", typeof(TextMeshProUGUI));
                Place(rowName, new Vector2(10f, 20f), new Vector2(350f, 44f));
                SetLabel(rowName, theme.bodyFont, "", theme.bodySize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                var rowStatus = Ensure(row, "Status", typeof(TextMeshProUGUI));
                Place(rowStatus, new Vector2(10f, -22f), new Vector2(350f, 40f));
                SetLabel(rowStatus, theme.bodyFont, "", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                var rowHighlight = Ensure(row, "Highlight", typeof(Image));
                Stretch(rowHighlight);
                SetRing(rowHighlight, theme);
                rows.Add(new ProgressPanel.Row
                {
                    highlight = rowHighlight.GetComponent<Image>(),
                    badge = rowBadge.GetComponent<Image>(),
                    badgeRing = rowRing.GetComponent<Image>(),
                    number = number.GetComponent<TMP_Text>(),
                    nameText = rowName.GetComponent<TMP_Text>(),
                    statusText = rowStatus.GetComponent<TMP_Text>(),
                });
            }

            var component = panel.GetComponent<ProgressPanel>();
            if (component == null) component = Undo.AddComponent<ProgressPanel>(panel.gameObject);
            Undo.RecordObject(component, UndoName);
            component.theme = theme;
            component.route = route;
            component.progressTab = progressTab;
            component.mapTab = mapTab;
            component.progressPage = page.gameObject;
            component.mapPage = mapPage.gameObject;
            component.cards = cards.ToArray();
            component.countText = count.GetComponent<TMP_Text>();
            component.resetButton = reset;
            component.summaryButton = summaryButton;
            component.confirmGroup = confirmGroup.gameObject;
            component.confirmButton = confirm;
            component.cancelButton = cancel;
            component.pins = pins.ToArray();
            component.rows = rows.ToArray();
            component.routeCountText = routeCount.GetComponent<TMP_Text>();
            SetClick(progressTab, component.OnProgressTabClicked);
            SetClick(mapTab, component.OnMapTabClicked);
            SetClick(reset, component.OnResetClicked);
            SetClick(confirm, component.OnConfirmResetClicked);
            SetClick(cancel, component.OnCancelResetClicked);
            SetClick(summaryButton, component.OnSummaryClicked);
            SetActive(mapPage.gameObject, false);
            SetActive(confirmGroup.gameObject, false);
            SetActive(summaryButton.gameObject, false);
            foreach (var card in cards)
            {
                SetActive(card.star.gameObject, false);
                SetActive(card.highlight.gameObject, false);
            }
            return component;
        }

        /// <summary>
        /// 图钉：根物体放在地标位置（图钉尖端），水滴形图钉的头在正上方（pinBelow 时倒过来在正下方），
        /// 头上是序号；地标名在头的一侧；当前地点时头外面一圈呼吸光环。全部只显示、不接收射线。
        /// </summary>
        static ProgressPanel.Pin BuildPin(Transform map, int index, StopSpec stop, UITheme theme, TMP_FontAsset titleFont, Material outline)
        {
            var root = Ensure(map, "Pin" + (index + 1));
            var position = new Vector2(stop.MapPixel.x / 1024f * MapSide - MapSide / 2f, MapSide / 2f - stop.MapPixel.y / 1024f * MapSide);
            Place(root, position, Vector2.zero);
            const float pinWidth = 56f, pinHeight = 77f;
            float headY = (stop.PinBelow ? -1f : 1f) * pinHeight * (112f / 176f);
            var ring = Ensure(root, "Ring", typeof(Image));
            Place(ring, new Vector2(0f, headY), new Vector2(84f, 84f));
            SetPicture(ring, Root + "/Sprites/tour_ring_circle.png", new Color32(0xF0, 0xBF, 0x5E, 255));
            var fill = Ensure(root, "Fill", typeof(Image));
            PlacePin(fill, pinWidth, pinHeight, stop.PinBelow);
            SetPicture(fill, Root + "/Sprites/tour_pin_fill.png", theme.accentColor);
            var edge = Ensure(root, "Outline", typeof(Image));
            PlacePin(edge, pinWidth, pinHeight, stop.PinBelow);
            SetPicture(edge, Root + "/Sprites/tour_pin_outline.png", theme.panelColor);
            var number = Ensure(root, "Number", typeof(TextMeshProUGUI));
            Place(number, new Vector2(0f, headY), new Vector2(48f, 48f));
            SetLabel(number, theme.bodyFont, (index + 1).ToString(), theme.bodySize, theme.onAccentTextColor, TextAlignmentOptions.Center, FontStyles.Bold);
            var label = Ensure(root, "Label", typeof(TextMeshProUGUI));
            float side = stop.LabelLeft ? -1f : 1f;
            Place(label, new Vector2(side * (34f + 110f), headY), new Vector2(220f, 48f));
            SetLabel(label, titleFont, "", theme.bodySize, theme.textColor, stop.LabelLeft ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            SetOutline(label, outline);
            SetActive(ring.gameObject, false);
            return new ProgressPanel.Pin
            {
                root = root,
                fill = fill.GetComponent<Image>(),
                outline = edge.GetComponent<Image>(),
                ring = ring.GetComponent<Image>(),
                number = number.GetComponent<TMP_Text>(),
                label = label.GetComponent<TMP_Text>(),
            };
        }

        /// <summary>水滴形图钉：轴心在尖端；倒过来时绕尖端转 180°。</summary>
        static void PlacePin(Transform target, float width, float height, bool below)
        {
            var rect = (RectTransform)target;
            Undo.RecordObject(rect, UndoName);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition3D = Vector3.zero;
            rect.localRotation = below ? Quaternion.Euler(0f, 0f, 180f) : Quaternion.identity;
            rect.localScale = Vector3.one;
        }

        // ---------------------------------------------------------------- 完成总结

        static TourSummaryPanel BuildSummary(Transform area, UITheme theme, TMP_FontAsset titleFont, TourRouteConfig route, PanelManager manager)
        {
            var panel = Ensure(area, "TourSummaryPanel", typeof(Image));
            Stretch(panel);
            var icon = Ensure(panel, "SummaryIcon", typeof(Image));
            Place(icon, new Vector2(-494f, 264f), new Vector2(52f, 52f));
            SetIcon(icon, theme, "military_tech", theme.accentColor);
            var title = Ensure(panel, "SummaryTitle", typeof(TextMeshProUGUI));
            Place(title, new Vector2(-55f, 264f), new Vector2(790f, 72f));
            SetLabel(title, titleFont, "游览完成", theme.titleSize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var close = TextButton(panel, "SummaryCloseButton", ClosePosition, CloseSize, "关闭", theme);
            SetClick(close, manager.CloseCurrent);
            var subtitle = Ensure(panel, "SummarySubtitle", typeof(TextMeshProUGUI));
            Place(subtitle, new Vector2(0f, 186f), new Vector2(1000f, 52f));
            SetLabel(subtitle, theme.bodyFont, "四牌楼校区的 4 个地标已全部点亮", 36f, theme.accentColor, TextAlignmentOptions.Center, FontStyles.Normal);

            var stamps = new List<Image>();
            var names = new List<TMP_Text>();
            for (int i = 0; i < Stops.Length; i++)
            {
                var stamp = Ensure(panel, "SummaryStamp" + (i + 1), typeof(Image));
                Place(stamp, new Vector2(CardX[i] * 0.99f, 64f), new Vector2(150f, 150f));
                SetPicture(stamp, Root + "/Stamps/tour_stamp_" + Stops[i].Stamp + ".png");
                Rotate(stamp, i % 2 == 0 ? -10f : 8f);
                var name = Ensure(panel, "SummaryStampName" + (i + 1), typeof(TextMeshProUGUI));
                Place(name, new Vector2(CardX[i] * 0.99f, -36f), new Vector2(240f, 44f));
                SetLabel(name, titleFont, "", theme.bodySize, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);
                stamps.Add(stamp.GetComponent<Image>());
                names.Add(name.GetComponent<TMP_Text>());
            }

            var captions = new[] { "到访地标", "听完讲解", "挑战正确率" };
            var values = new List<TMP_Text>();
            for (int i = 0; i < captions.Length; i++)
            {
                var stat = Ensure(panel, "SummaryStat" + (i + 1), typeof(Image));
                Place(stat, new Vector2(-350f + i * 350f, -150f), new Vector2(320f, 110f));
                var value = Ensure(stat, "Value", typeof(TextMeshProUGUI));
                Place(value, new Vector2(0f, 20f), new Vector2(300f, 56f));
                SetLabel(value, titleFont, "", theme.titleSize, theme.accentColor, TextAlignmentOptions.Center, FontStyles.Normal);
                var caption = Ensure(stat, "Caption", typeof(TextMeshProUGUI));
                Place(caption, new Vector2(0f, -30f), new Vector2(300f, 40f));
                SetLabel(caption, theme.bodyFont, captions[i], theme.bodySize, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);
                values.Add(value.GetComponent<TMP_Text>());
            }

            var restart = TextButton(panel, "SummaryRestartButton", new Vector2(410f, -262f), new Vector2(200f, 72f), "重新开始", theme);
            var confirmGroup = Ensure(panel, "SummaryConfirmGroup");
            Stretch(confirmGroup);
            var confirmText = Ensure(confirmGroup, "SummaryConfirmText", typeof(TextMeshProUGUI));
            Place(confirmText, new Vector2(-210f, -262f), new Vector2(600f, 56f));
            SetLabel(confirmText, theme.bodyFont, "重新开始会清空全部到访记录", theme.bodySize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var confirm = TextButton(confirmGroup, "SummaryConfirmButton", new Vector2(190f, -262f), new Vector2(200f, 72f), "确认", theme);
            var cancel = TextButton(confirmGroup, "SummaryCancelButton", new Vector2(410f, -262f), new Vector2(200f, 72f), "取消", theme);

            var component = panel.GetComponent<TourSummaryPanel>();
            if (component == null) component = Undo.AddComponent<TourSummaryPanel>(panel.gameObject);
            Undo.RecordObject(component, UndoName);
            component.theme = theme;
            component.route = route;
            component.stamps = stamps.ToArray();
            component.stampNames = names.ToArray();
            component.visitedValue = values[0];
            component.narrationValue = values[1];
            component.challengeValue = values[2];
            component.restartButton = restart;
            component.confirmGroup = confirmGroup.gameObject;
            component.confirmButton = confirm;
            component.cancelButton = cancel;
            SetClick(restart, component.OnRestartClicked);
            SetClick(confirm, component.OnConfirmRestartClicked);
            SetClick(cancel, component.OnCancelRestartClicked);
            SetActive(confirmGroup.gameObject, false);
            return component;
        }

        // ---------------------------------------------------------------- 到访提示、寻找提示

        static void BuildToast(Transform canvas, UITheme theme, TourRouteConfig route)
        {
            var root = Ensure(canvas, "VisitToast");
            Place(root, new Vector2(0f, 400f), new Vector2(600f, 96f));
            var card = Ensure(root, "VisitToastCard", typeof(Image), typeof(CanvasGroup));
            Stretch(card);
            SetGroup(card);
            var stamp = Ensure(card, "Stamp", typeof(Image));
            Place(stamp, new Vector2(-246f, 0f), new Vector2(84f, 84f));
            SetPicture(stamp, Root + "/Stamps/tour_stamp_door.png");
            Rotate(stamp, -10f);
            var message = Ensure(card, "Message", typeof(TextMeshProUGUI));
            Place(message, new Vector2(40f, 0f), new Vector2(480f, 56f));
            SetLabel(message, theme.bodyFont, "已点亮：四牌楼大门 1 / 4", 36f, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);

            var toast = root.GetComponent<VisitToast>();
            if (toast == null) toast = Undo.AddComponent<VisitToast>(root.gameObject);
            Undo.RecordObject(toast, UndoName);
            toast.route = route;
            toast.card = card.gameObject;
            toast.group = card.GetComponent<CanvasGroup>();
            toast.stamp = stamp.GetComponent<Image>();
            toast.messageText = message.GetComponent<TMP_Text>();
            // 任务 12：集章音效统一放进主题（stampClip），由 AudioFeedback 播放。
            if (theme.stampClip == null)
            {
                Undo.RecordObject(theme, UndoName);
                theme.stampClip = AssetDatabase.LoadAssetAtPath<AudioClip>(VisitClipPath);
                EditorUtility.SetDirty(theme);
            }
            SetActive(card.gameObject, false);
        }

        /// <summary>
        /// 地标选择卡（地标手动选择，2026-10-15 起；原寻找提示）：每格一个按钮 PickButton1～4，缩略图和地标名是按钮的子物体，
        /// 点击接到 LandmarkSelector.SelectById。按钮宽 224（计划写 232，但同一行按钮间距要 ≥ 16：格距 244 − 224 = 20）。
        /// </summary>
        static LandmarkSelector BuildSearchHint(Transform canvas, UITheme theme, TourRouteConfig route)
        {
            var root = Ensure(canvas, "SearchHint");
            Place(root, new Vector2(0f, -470f), new Vector2(1000f, 210f));
            // 选择器挂在 SearchHint 根物体上（卡片隐藏时根物体仍启用）。
            var selector = root.GetComponent<LandmarkSelector>();
            if (selector == null) selector = Undo.AddComponent<LandmarkSelector>(root.gameObject);
            Undo.RecordObject(selector, UndoName);
            selector.route = route;

            var card = Ensure(root, "SearchHintCard", typeof(Image), typeof(CanvasGroup));
            Stretch(card);
            // 卡片上有按钮：要接收射线（SetGroup 是给只显示的提示用的）。
            var group = card.GetComponent<CanvasGroup>();
            Undo.RecordObject(group, UndoName);
            group.interactable = true;
            group.blocksRaycasts = true;
            group.alpha = 1f;
            var title = Ensure(card, "Title", typeof(TextMeshProUGUI));
            Place(title, new Vector2(0f, 74f), new Vector2(960f, 44f));
            SetLabel(title, theme.bodyFont, "选择你所在的地标", theme.bodySize, theme.accentColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var thumbs = new List<RawImage>();
            var names = new List<TMP_Text>();
            var buttons = new List<Button>();
            for (int i = 0; i < Stops.Length; i++)
            {
                var button = Ensure(card, "PickButton" + (i + 1), typeof(Image), typeof(Button));
                Place(button, new Vector2(SlotX[i], -27f), new Vector2(224f, 150f));
                SetTarget(button);
                var thumb = EnsureMoved(card, button, "Thumbnail" + (i + 1), typeof(RawImage));
                Place(thumb, new Vector2(0f, 17f), new Vector2(200f, 112f));
                var raw = thumb.GetComponent<RawImage>();
                Undo.RecordObject(raw, UndoName);
                raw.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(ThumbnailRoot + "/" + Stops[i].Thumbnail + ".jpg");
                raw.uvRect = ProgressPanel.Cover(raw.texture, new Vector2(200f, 112f));
                raw.raycastTarget = false;
                var name = EnsureMoved(card, button, "Name" + (i + 1), typeof(TextMeshProUGUI));
                Place(name, new Vector2(0f, -55f), new Vector2(224f, 40f));
                SetLabel(name, theme.bodyFont, route.NameOf(Stops[i].LocationId), theme.bodySize, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);
                var pick = button.GetComponent<Button>();
                SetClick(pick, selector.SelectById, Stops[i].LocationId);
                thumbs.Add(raw);
                names.Add(name.GetComponent<TMP_Text>());
                buttons.Add(pick);
            }
            var hint = root.GetComponent<SearchHint>();
            if (hint == null) hint = Undo.AddComponent<SearchHint>(root.gameObject);
            Undo.RecordObject(hint, UndoName);
            hint.route = route;
            hint.card = card.gameObject;
            hint.group = group;
            hint.thumbnails = thumbs.ToArray();
            hint.names = names.ToArray();
            hint.pickButtons = buttons.ToArray();
            SetActive(card.gameObject, false);
            return selector;
        }

        /// <summary>按名字取 parent 下的子物体；还在 oldParent 下（旧布局）就移进来，不新建重复物体。</summary>
        static RectTransform EnsureMoved(Transform oldParent, Transform parent, string name, params Type[] components)
        {
            var old = oldParent.Cast<Transform>().FirstOrDefault(t => t.name == name);
            if (old != null) Reparent(old, parent);
            return Ensure(parent, name, components);
        }

        // ---------------------------------------------------------------- 资源

        static TourRouteConfig EnsureRouteConfig(StringBuilder log)
        {
            var config = AssetDatabase.LoadAssetAtPath<TourRouteConfig>(RouteConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<TourRouteConfig>();
                AssetDatabase.CreateAsset(config, RouteConfigPath);
            }
            config.catalog = ApplyLandmarkContent.EnsureCatalog();
            config.map = AssetDatabase.LoadAssetAtPath<Sprite>(MapPath);
            config.mapSize = new Vector2(1024f, 1024f);
            config.emptyStamp = AssetDatabase.LoadAssetAtPath<Sprite>(Root + "/Stamps/tour_stamp_empty.png");
            config.stops = Stops.Select(s => new TourRouteConfig.Stop
            {
                locationId = s.LocationId,
                thumbnail = SearchHint.ThumbnailFolder + "/" + s.Thumbnail,
                stamp = AssetDatabase.LoadAssetAtPath<Sprite>(Root + "/Stamps/tour_stamp_" + s.Stamp + ".png"),
                mapPixel = s.MapPixel,
                pinBelow = s.PinBelow,
            }).ToArray();
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            foreach (var stop in config.stops)
                if (stop.stamp == null || config.catalog.Find(stop.locationId) == null) log.AppendLine("WARN 路线配置不完整：" + stop.locationId);
            return config;
        }

        static void ImportArt()
        {
            foreach (string path in Directory.GetFiles(Root, "*.png", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')))
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                bool changed = false;
                if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; changed = true; }
                if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; changed = true; }
                if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; changed = true; }
                if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; changed = true; } // 世界空间的界面离得远，开 mipmap 减少闪烁
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; changed = true; }
                if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; changed = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; changed = true; }
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                if (settings.spriteMeshType != SpriteMeshType.FullRect) { settings.spriteMeshType = SpriteMeshType.FullRect; importer.SetTextureSettings(settings); changed = true; }
                if (changed) importer.SaveAndReimport();
            }
        }

        /// <summary>
        /// 缩略图：数据库 SEU_AR 里每个目标的原图（只读）缩到长边 256，存成 JPG 放进 Resources/TourThumbnails/。
        /// 内容没变的文件不重写，免得触发重新导入。
        /// </summary>
        public static int GenerateThumbnails(StringBuilder log)
        {
            Directory.CreateDirectory(ThumbnailRoot);
            int written = 0, total = 0;
            foreach (string target in TourLandmarkRules.ReadDatabaseTargets().Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                string source = TargetImageRoot + target + "_scaled.jpg";
                if (!File.Exists(source)) { log.AppendLine("WARN 找不到目标原图：" + source); continue; }
                total++;
                byte[] bytes = Downscale(File.ReadAllBytes(source), ThumbnailSize);
                string path = ThumbnailRoot + "/" + target + ".jpg";
                if (File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(bytes)) continue;
                File.WriteAllBytes(path, bytes);
                written++;
            }
            AssetDatabase.Refresh();
            foreach (string path in Directory.GetFiles(ThumbnailRoot, "*.jpg").Select(p => p.Replace('\\', '/')))
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                bool changed = false;
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; changed = true; }
                if (importer.maxTextureSize != ThumbnailSize) { importer.maxTextureSize = ThumbnailSize; changed = true; }
                if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; changed = true; }
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; changed = true; }
                if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; changed = true; }
                if (changed) importer.SaveAndReimport();
            }
            log.AppendLine("缩略图：" + total + " 张（新写入 " + written + " 张）→ " + ThumbnailRoot);
            return total;
        }

        /// <summary>按面积平均缩小（每个输出像素取覆盖到的原图像素的平均值），长边不超过 longEdge。</summary>
        public static byte[] Downscale(byte[] image, int longEdge)
        {
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            source.LoadImage(image);
            int sw = source.width, sh = source.height;
            float scale = Mathf.Min(1f, (float)longEdge / Mathf.Max(sw, sh));
            int w = Mathf.Max(1, Mathf.RoundToInt(sw * scale)), h = Mathf.Max(1, Mathf.RoundToInt(sh * scale));
            var pixels = source.GetPixels32();
            var result = new Color32[w * h];
            float fx = (float)sw / w, fy = (float)sh / h;
            for (int y = 0; y < h; y++)
            {
                int y0 = Mathf.FloorToInt(y * fy), y1 = Mathf.Max(y0 + 1, Mathf.Min(sh, Mathf.CeilToInt((y + 1) * fy)));
                for (int x = 0; x < w; x++)
                {
                    int x0 = Mathf.FloorToInt(x * fx), x1 = Mathf.Max(x0 + 1, Mathf.Min(sw, Mathf.CeilToInt((x + 1) * fx)));
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int yy = y0; yy < y1; yy++)
                        for (int xx = x0; xx < x1; xx++)
                        {
                            var p = pixels[yy * sw + xx];
                            r += p.r; g += p.g; b += p.b; n++;
                        }
                    result[y * w + x] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
                }
            }
            var output = new Texture2D(w, h, TextureFormat.RGB24, false);
            output.SetPixels32(result);
            output.Apply();
            byte[] jpg = output.EncodeToJPG(90);
            UnityEngine.Object.DestroyImmediate(source);
            UnityEngine.Object.DestroyImmediate(output);
            return jpg;
        }

        // ---------------------------------------------------------------- 工具函数

        /// <summary>只有文字的按钮（底图和颜色由主题工具统一设置）。</summary>
        internal static Button TextButton(Transform parent, string name, Vector2 position, Vector2 size, string text, UITheme theme)
        {
            var button = Ensure(parent, name, typeof(Image), typeof(Button));
            Place(button, position, size);
            var label = Ensure(button, "Label", typeof(TextMeshProUGUI));
            Stretch(label);
            SetLabel(label, theme.bodyFont, text, theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(button);
            return button.GetComponent<Button>();
        }

        internal static void SetPicture(Transform target, string spritePath, Color? color = null)
        {
            var image = target.GetComponent<Image>();
            Undo.RecordObject(image, UndoName);
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.color = color ?? Color.white;
            image.raycastTarget = false;
        }

        internal static void SetRing(Transform target, UITheme theme)
        {
            var image = target.GetComponent<Image>();
            Undo.RecordObject(image, UndoName);
            image.sprite = theme.ringSprite;
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.color = theme.accentColor;
            image.raycastTarget = false;
        }

        static void SetGroup(Transform target)
        {
            var group = target.GetComponent<CanvasGroup>();
            Undo.RecordObject(group, UndoName);
            group.interactable = false;
            group.blocksRaycasts = false;
            group.alpha = 1f;
        }

        static void SetOutline(Transform target, Material outline)
        {
            var text = target.GetComponent<TMP_Text>();
            if (text == null || outline == null) return;
            Undo.RecordObject(text, UndoName);
            text.fontSharedMaterial = outline;
        }

        /// <summary>装饰性图形的旋转（不能点击的元素才允许旋转，见路线第 1.4 节）。</summary>
        internal static void Rotate(Transform target, float degrees)
        {
            Undo.RecordObject(target, UndoName);
            target.localRotation = Quaternion.Euler(0f, 0f, degrees);
        }
    }
}
#endif

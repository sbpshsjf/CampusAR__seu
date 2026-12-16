#if UNITY_EDITOR
using System.Linq;
using System.Reflection;
using System.Text;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using static SRTP.Tour.Editor.ApplyTourLayout;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 叮东对话问答（2026-10-25，设计 §4、草稿 1）：底部导航栏收起成圆形「菜单」。
    /// 建 Canvas/MenuButton（圆形「☰ 菜单」，挂 NavMenu）和 Canvas/MenuClose（圆形「✕」），紧跟在 BottomNav 后面；给 BottomNav 加 CanvasGroup；
    /// 把场景里游客看得到的「导航栏「详情」」「底部导航：」改成「菜单」；重新生成标题字体子集（只加字，不重新套主题）。
    /// 可以重复执行；只在 Edit Mode 下执行，场景只标记为已修改，不自动保存。
    /// </summary>
    public static class ApplyNavMenu
    {
        public const string MenuButtonName = "MenuButton", MenuCloseName = "MenuClose";
        public static readonly Vector2 MenuPosition = new Vector2(0f, -700f); // 原导航栏的位置（Canvas 坐标）
        public const float MenuDiameter = 96f, CloseDiameter = 72f;
        public const string MenuLabel = "菜单";
        /// <summary>标题字体里要有的新字（标题牌「完整介绍：菜单「详情」」）。</summary>
        public const string TitleGlyphs = "菜单";

        [MenuItem("SRTP/界面/生成可收起菜单")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyNavMenu]\n" + Apply());
        }

        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var canvases = Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) return "场景里的 Canvas 数量是 " + canvases.Length + "，应为 1，未执行。";
            var canvas = canvases[0].transform;
            var bar = canvas.Find("BottomNav");
            if (bar == null || bar.GetComponent<PanelManager>() == null) return "找不到 Canvas/BottomNav（PanelManager），未执行。";
            var log = new StringBuilder();
            var theme = ApplyTourTheme.EnsureAssets(log);

            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();

            var barGroup = bar.GetComponent<CanvasGroup>();
            if (barGroup == null) barGroup = Undo.AddComponent<CanvasGroup>(bar.gameObject);

            var menu = RoundButton(canvas, MenuButtonName, MenuDiameter, theme);
            Place(menu.transform, MenuPosition, Vector2.one * MenuDiameter);
            var icon = Ensure(menu.transform, "Icon", typeof(Image));
            Place(icon, new Vector2(0f, 13f), new Vector2(40f, 40f));
            SetIcon(icon, theme, "menu", theme.secondaryButton.label);
            var label = Ensure(menu.transform, "Label", typeof(TextMeshProUGUI));
            Place(label, new Vector2(0f, -24f), new Vector2(MenuDiameter, 28f));
            SetLabel(label, theme.bodyFont, MenuLabel, ApplyTourTheme.RoundLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);

            var close = RoundButton(canvas, MenuCloseName, CloseDiameter, theme);
            Place(close.transform, MenuPosition + new Vector2(713f + NavMenu.CloseGap + CloseDiameter / 2f, 0f), Vector2.one * CloseDiameter);
            var closeIcon = Ensure(close.transform, "Icon", typeof(Image));
            Place(closeIcon, Vector2.zero, new Vector2(40f, 40f));
            SetIcon(closeIcon, theme, "close", theme.secondaryButton.label);

            var nav = menu.GetComponent<NavMenu>();
            if (nav == null) nav = Undo.AddComponent<NavMenu>(menu.gameObject);
            Undo.RecordObject(nav, UndoName);
            nav.barGroup = barGroup;
            nav.menuButton = menu;
            nav.closeButton = close;
            SetClick(menu, nav.OnMenuClicked);
            SetClick(close, nav.OnCloseClicked);
            foreach (var go in new[] { menu.gameObject, close.gameObject })
                if (go.GetComponent<CanvasGroup>() == null) Undo.AddComponent<CanvasGroup>(go);

            // 紧跟在 BottomNav 后面（只在顺序不对时挪：SetSiblingIndex 不幂等）
            if (menu.transform.GetSiblingIndex() != bar.GetSiblingIndex() + 1)
            {
                Undo.SetTransformParent(menu.transform, canvas, UndoName);
                menu.transform.SetSiblingIndex(bar.GetSiblingIndex() + 1);
            }
            if (close.transform.GetSiblingIndex() != menu.transform.GetSiblingIndex() + 1)
            {
                Undo.SetTransformParent(close.transform, canvas, UndoName);
                close.transform.SetSiblingIndex(menu.transform.GetSiblingIndex() + 1);
            }

            int replaced = ReplaceVisitorTexts(log);
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            RebuildTitleFont(theme, log);
            log.AppendLine("菜单：MenuButton（直径 " + MenuDiameter + "）、MenuClose（直径 " + CloseDiameter + "）、BottomNav 加 CanvasGroup；改了 " + replaced + " 处文字。");
            return log.ToString();
        }

        /// <summary>正圆按钮：圆角贴图、按钮配色、UIFeedback（与 ApplyTourTheme.StyleButton 的圆形按钮写法相同）。</summary>
        static Button RoundButton(Transform canvas, string name, float diameter, UITheme theme)
        {
            var rect = Ensure(canvas, name, typeof(Image), typeof(Button), typeof(UIFeedback));
            var image = rect.GetComponent<Image>();
            Undo.RecordObject(image, UndoName);
            image.sprite = theme.roundSprite;
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.pixelsPerUnitMultiplier = ApplyTourTheme.RoundMultiplier(diameter);
            image.color = Color.white;
            image.raycastTarget = true;
            var button = rect.GetComponent<Button>();
            Undo.RecordObject(button, UndoName);
            button.transition = Selectable.Transition.ColorTint;
            button.colors = theme.MakeColorBlock(theme.secondaryButton, button.colors);
            SetTarget(rect);
            var feedback = rect.GetComponent<UIFeedback>();
            Undo.RecordObject(feedback, UndoName);
            feedback.theme = theme;
            feedback.scaleOnHover = true;
            return button;
        }

        /// <summary>场景里游客看得到的「导航栏「详情」」「底部导航：」改成「菜单」（标题牌、新手引导）。返回改了几处。</summary>
        static int ReplaceVisitorTexts(StringBuilder log)
        {
            int count = 0;
            foreach (var text in Object.FindObjectsOfType<TMP_Text>(true))
            {
                if (!text.gameObject.scene.IsValid() || EditorUtility.IsPersistent(text)) continue;
                string updated = text.text.Replace("导航栏「详情」", "菜单「详情」").Replace("底部导航：", "点「菜单」：").Replace("底部「菜单」：", "点「菜单」：");
                if (updated == text.text) continue;
                Undo.RecordObject(text, UndoName);
                text.text = updated;
                count++;
                log.AppendLine("文字：" + text.name + " → " + updated.Replace("\n", " / "));
            }
            foreach (var panel in Object.FindObjectsOfType<OnboardingPanel>(true)) // 新手引导的文字在面板的序列化字段里
            {
                bool changed = false;
                foreach (var pages in new[] { panel.pages, panel.tourPagesA, panel.tourPagesB, panel.tourPagesC, panel.tourPagesDemo })
                    foreach (var page in pages ?? new OnboardingPanel.Page[0])
                        foreach (var field in new[] { "title", "line1", "line2" })
                        {
                            var info = typeof(OnboardingPanel.Page).GetField(field);
                            string value = (string)info.GetValue(page) ?? "";
                            string updated = value.Replace("导航栏「详情」", "菜单「详情」").Replace("底部导航：", "点「菜单」：").Replace("底部「菜单」：", "点「菜单」：");
                            if (updated == value) continue;
                            if (!changed) { Undo.RecordObject(panel, UndoName); changed = true; }
                            info.SetValue(page, updated);
                            count++;
                            log.AppendLine("新手引导：" + updated);
                        }
                if (changed) EditorUtility.SetDirty(panel);
            }
            var catalog = AssetDatabase.LoadAssetAtPath<TourLandmarkCatalog>(ApplyLandmarkContent.CatalogPath);
            if (catalog != null && catalog.detailHint != ApplyLandmarkContent.DetailHint)
            {
                Undo.RecordObject(catalog, UndoName);
                catalog.detailHint = ApplyLandmarkContent.DetailHint;
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();
                count++;
                log.AppendLine("地标目录：detailHint → " + catalog.detailHint);
            }
            return count;
        }

        /// <summary>只重新生成标题字体子集（ApplyTourTheme.EnsureTitleFont 是私有的，用反射调用，不重新套主题）。</summary>
        static void RebuildTitleFont(UITheme theme, StringBuilder log)
        {
            var method = typeof(ApplyTourTheme).GetMethod("EnsureTitleFont", BindingFlags.Static | BindingFlags.NonPublic);
            if (method == null) { log.AppendLine("WARN 找不到 ApplyTourTheme.EnsureTitleFont"); return; }
            var font = (TMP_FontAsset)method.Invoke(null, new object[] { theme.bodyFont, log });
            if (font != null && theme.titleFont != font)
            {
                theme.titleFont = font;
                EditorUtility.SetDirty(theme);
                AssetDatabase.SaveAssets();
            }
            log.AppendLine("标题字体：" + (font != null && TitleGlyphs.All(c => font.HasCharacter(c, false)) ? "已含「" + TitleGlyphs + "」" : "缺字"));
        }
    }
}
#endif

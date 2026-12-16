#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.Editor
{
    /// <summary>叮东对话问答 · 任务 6：可收起的菜单（NavMenuState 纯逻辑、场景对象、文案、Play Mode 里的收起 / 展开）。</summary>
    static partial class TourChatModeChecks
    {
        static string MenuRules()
        {
            var problems = new List<string>();
            var s = new NavMenuState();
            if (s.Expanded) problems.Add("初始应收起");
            s.Toggle(0f);
            if (!s.Expanded) problems.Add("Toggle 应展开");
            s.OnNavHandled(true, 1f);
            if (s.Expanded) problems.Add("点了能用的入口应收起");
            s.Open(2f);
            s.OnNavHandled(false, 5f);
            if (!s.Expanded) problems.Add("点了不能用的入口应保持展开");
            if (s.Tick(14.9f)) problems.Add("不能用的点击后计时应从那一刻重新开始（14.9 s 不该收）");
            if (!s.Tick(15.0f) || s.Expanded) problems.Add("展开后 10 s 没点按钮应自动收起");
            if (s.Tick(30f)) problems.Add("收起状态下 Tick 应恒为 false");
            s.Open(40f); s.Touch(45f);
            if (s.Tick(54.9f)) problems.Add("点过别的按钮后计时应重新开始");
            s.Close();
            if (s.Expanded) problems.Add("Close 应收起");
            if (Math.Abs(NavMenuState.AutoCloseSeconds - 10f) > 1e-6) problems.Add("自动收起应为 10 s");
            return Line(problems.Count == 0, "菜单：默认收起、Toggle、点了能用的入口收起、不能用的保持展开、10 s 没点自动收起", problems);
        }

        static string MenuScene()
        {
            var problems = new List<string>();
            var canvas = UnityEngine.Object.FindObjectsOfType<Canvas>(true).FirstOrDefault();
            if (canvas == null) return Line(false, "菜单：场景对象", new[] { "没有 Canvas" });
            var all = canvas.GetComponentsInChildren<Transform>(true);
            var menu = all.Where(t => t.name == ApplyNavMenu.MenuButtonName).ToList();
            var close = all.Where(t => t.name == ApplyNavMenu.MenuCloseName).ToList();
            if (menu.Count != 1 || close.Count != 1) problems.Add("MenuButton " + menu.Count + " 个、MenuClose " + close.Count + " 个（应各 1 个）");
            else
            {
                var m = (RectTransform)menu[0];
                if (m.parent != canvas.transform || m.anchoredPosition != ApplyNavMenu.MenuPosition || m.sizeDelta != Vector2.one * ApplyNavMenu.MenuDiameter) problems.Add("MenuButton 位置 / 尺寸 " + m.anchoredPosition + " " + m.sizeDelta);
                var nav = m.GetComponent<NavMenu>();
                if (nav == null || nav.barGroup == null || nav.barGroup.name != "BottomNav" || nav.menuButton == null || nav.closeButton == null) problems.Add("NavMenu 没接好");
                if (((RectTransform)close[0]).sizeDelta != Vector2.one * ApplyNavMenu.CloseDiameter) problems.Add("MenuClose 尺寸 " + ((RectTransform)close[0]).sizeDelta);
                var img = m.GetComponent<Image>();
                if (img == null || img.type != Image.Type.Sliced || Mathf.Abs(img.pixelsPerUnitMultiplier - 0.5f) > 1e-3f) problems.Add("MenuButton 不是正圆（pixelsPerUnitMultiplier " + (img != null ? img.pixelsPerUnitMultiplier : -1) + "）");
                var bar = canvas.transform.Find("BottomNav");
                if (bar == null || m.GetSiblingIndex() != bar.GetSiblingIndex() + 1 || close[0].GetSiblingIndex() != bar.GetSiblingIndex() + 2) problems.Add("MenuButton / MenuClose 应紧跟在 BottomNav 后面");
            }
            // 文案：游客能看到的字不再有「导航栏 / 底部导航」
            foreach (var text in UnityEngine.Object.FindObjectsOfType<TMP_Text>(true))
                if (text.gameObject.scene.IsValid() && (text.text.Contains("导航栏") || text.text.Contains("底部导航"))) problems.Add("场景文字：" + text.name + "「" + text.text + "」");
            foreach (var panel in UnityEngine.Object.FindObjectsOfType<OnboardingPanel>(true))
                foreach (var pages in new[] { panel.pages, panel.tourPagesA, panel.tourPagesB, panel.tourPagesC, panel.tourPagesDemo })
                    foreach (var page in pages ?? new OnboardingPanel.Page[0])
                        foreach (var t in new[] { page.title, page.line1, page.line2 })
                            if ((t ?? "").Contains("导航栏") || (t ?? "").Contains("底部导航")) problems.Add("新手引导：" + t);
            var catalog = AssetDatabase.LoadAssetAtPath<TourLandmarkCatalog>(ApplyLandmarkContent.CatalogPath);
            var fresh = ScriptableObject.CreateInstance<TourLandmarkCatalog>();
            var lines = new List<string> { ApplyLandmarkContent.DetailHint, ApplyResearchUI.NavPageLineA, fresh.detailHint };
            UnityEngine.Object.DestroyImmediate(fresh);
            if (catalog != null) lines.Add(catalog.detailHint); else problems.Add("找不到地标目录资源");
            foreach (var page in ApplyTourProgress.OnboardingPages) lines.AddRange(page);
            foreach (var line in lines)
                if (line.Contains("导航栏") || line.Contains("底部导航")) problems.Add("常量：" + line);
            // 新短语的字形都在标题字体里
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            if (theme != null && theme.titleFont != null)
                foreach (char c in ApplyNavMenu.TitleGlyphs)
                    if (!theme.titleFont.HasCharacter(c, false)) problems.Add("标题字体缺「" + c + "」");
            return Line(problems.Count == 0, "菜单：场景里一个圆形「菜单」和一个「✕」，紧跟导航栏；游客文案改成「菜单」，标题字体有新字", problems);
        }

        static IEnumerator RunMenu(List<string> report)
        {
            ResearchTestKit.ResetAll();
            var nav = NavMenu.Instance;
            var manager = PanelManager.Instance;
            if (nav == null || manager == null) { report.Add(Line(false, "菜单 准备", new[] { "没有 NavMenu / PanelManager" })); yield break; }
            var menuGroup = nav.GetComponent<CanvasGroup>();
            var closeGroup = nav.closeButton.GetComponent<CanvasGroup>();
            var bar = (RectTransform)nav.barGroup.transform;
            try
            {
                // 1. 选好地点：默认收起
                var p = new List<string>();
                LandmarkSelector.Instance.Select("seu_dlt_01");
                nav.State.Close();
                yield return TourEditorRegression.Seconds(0.4);
                if (nav.barGroup.alpha > 0.01f || nav.barGroup.blocksRaycasts) p.Add("导航栏应收起：alpha " + nav.barGroup.alpha);
                if (menuGroup.alpha < 0.99f || !menuGroup.blocksRaycasts) p.Add("菜单按钮应可见");
                if (closeGroup.alpha > 0.01f) p.Add("「✕」收起时应隐藏");
                report.Add(Line(p.Count == 0, "菜单：平时收起，只有圆形「菜单」", p));

                // 2. 点菜单展开；「✕」在导航栏右侧
                p = new List<string>();
                nav.menuButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(6);
                yield return TourEditorRegression.Seconds(0.35);
                if (nav.barGroup.alpha < 0.99f || !nav.barGroup.blocksRaycasts) p.Add("0.35 s 后导航栏应完全显示：" + nav.barGroup.alpha);
                if (menuGroup.alpha > 0.01f) p.Add("展开时圆形「菜单」应隐藏");
                var closeRect = (RectTransform)nav.closeButton.transform;
                float barRight = bar.anchoredPosition.x + bar.sizeDelta.x / 2f;
                if (closeGroup.alpha < 0.99f || Mathf.Abs(closeRect.anchoredPosition.x - (barRight + 16f + ApplyNavMenu.CloseDiameter / 2f)) > 0.5f) p.Add("「✕」位置 " + closeRect.anchoredPosition.x + "（应为 " + (barRight + 16f + ApplyNavMenu.CloseDiameter / 2f) + "）");
                report.Add(Line(p.Count == 0, "菜单：点「菜单」0.2 s 内展开成导航栏，「✕」在右端外 16", p));
                // 收起时导航按钮不参与各状态的 E3c；展开时把整排按钮（含「✕」）按 E3c 查一遍：能点中、间距、在视野里
                report.AddRange(TourEditorRegression.CheckButtons("菜单展开"));

                // 3. 点能用的入口：面板打开、菜单收起
                p = new List<string>();
                manager.OnNavClicked(PanelManager.DetailId);
                yield return TourEditorRegression.Frames(6);
                yield return TourEditorRegression.Seconds(0.35);
                if (!manager.IsOpen(PanelManager.DetailId)) p.Add("详情没打开");
                if (nav.State.Expanded || nav.barGroup.alpha > 0.01f) p.Add("点了能用的入口应收起");
                manager.CloseCurrent();
                report.Add(Line(p.Count == 0, "菜单：点「详情」打开面板并自动收起", p));

                // 4. 点不能用的入口：保持展开，提示看得见
                p = new List<string>();
                LandmarkSelector.Instance.Clear();
                yield return TourEditorRegression.Frames(3);
                nav.menuButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.3);
                manager.OnNavClicked(PanelManager.QuizId);
                yield return TourEditorRegression.Frames(3);
                if (!nav.State.Expanded) p.Add("没有地点时点「挑战」应保持展开");
                if (manager.CurrentHint.Length == 0) p.Add("应有提示");
                report.Add(Line(p.Count == 0, "菜单：点了不能用的入口保持展开，提示「" + manager.CurrentHint + "」", p));

                // 5. 10 s 没点按钮自动收起，记 menu_auto_close（会话里）
                p = new List<string>();
                nav.State.Open(Time.unscaledTime - 9.8f); // 等价于展开 9.8 s 前
                yield return TourEditorRegression.Seconds(0.5);
                if (nav.State.Expanded) p.Add("10 s 后应自动收起");
                report.Add(Line(p.Count == 0, "菜单：展开后 10 s 没点按钮自动收起", p));

                // 6. 对话模式中整个菜单都不显示
                p = new List<string>();
                nav.Hidden = true;
                nav.menuButton.onClick.Invoke();
                var trace = new List<string>(); // 回归里编辑器时间走着、游戏帧有时停着：先等够帧数再等时间
                for (int f = 0; f < 6; f++) { yield return TourEditorRegression.Frames(1); trace.Add(menuGroup.alpha.ToString("0.00") + "/" + menuGroup.blocksRaycasts); }
                yield return TourEditorRegression.Seconds(0.3);
                if (menuGroup.alpha > 0.01f || menuGroup.blocksRaycasts || nav.barGroup.alpha > 0.01f || closeGroup.alpha > 0.01f) p.Add("Hidden 时菜单还看得见：菜单 " + menuGroup.alpha + "/" + menuGroup.blocksRaycasts + "，导航栏 " + nav.barGroup.alpha + "，✕ " + closeGroup.alpha + "，展开 " + nav.State.Expanded + "，Hidden " + nav.Hidden + "，同一个 " + (nav == NavMenu.Instance) + "，启用 " + nav.isActiveAndEnabled + "，Time.timeScale " + Time.timeScale + "，dt " + Time.unscaledDeltaTime + "，轨迹 " + string.Join(" ", trace.ToArray()));
                nav.Hidden = false;
                yield return TourEditorRegression.Frames(6);
                yield return TourEditorRegression.Seconds(0.3);
                if (menuGroup.alpha < 0.99f) p.Add("取消 Hidden 后圆形「菜单」应回来");
                report.Add(Line(p.Count == 0, "菜单：Hidden（对话中）时圆形菜单、导航栏、「✕」都不显示", p));

                // 7. 会话里的日志；A 组导航栏变窄，「✕」跟着走
                p = new List<string>();
                int mark = ResearchLog.Mark;
                ResearchFlow.Instance.StartSession(TourMode.A, "P001");
                manager.CloseCurrent();
                yield return TourEditorRegression.Frames(3);
                TourABCChecks.ClickButton(nav.menuButton); // 走 UIFeedback 的点击，才有 ui_click
                yield return TourEditorRegression.Seconds(0.3);
                barRight = bar.anchoredPosition.x + bar.sizeDelta.x / 2f;
                if (Mathf.Abs(closeRect.anchoredPosition.x - (barRight + 16f + ApplyNavMenu.CloseDiameter / 2f)) > 0.5f) p.Add("A 组「✕」位置 " + closeRect.anchoredPosition.x + " / 导航栏右沿 " + barRight);
                TourABCChecks.ClickButton(nav.closeButton);
                yield return TourEditorRegression.Frames(2);
                if (nav.State.Expanded) p.Add("点「✕」应收起");
                nav.State.Open(Time.unscaledTime - 10.5f);
                yield return TourEditorRegression.Frames(3);
                var lines = ResearchLog.Since(mark).Where(l => l.Contains("\"type\":\"ui_click\"")).ToList();
                foreach (var name in new[] { ApplyNavMenu.MenuButtonName, ApplyNavMenu.MenuCloseName, NavMenu.AutoCloseLog })
                    if (!lines.Any(l => TourABCChecks.FieldValue(l, "button") == name)) p.Add("没有 ui_click " + name);
                ResearchFlow.Instance.EndSession("test");
                yield return TourEditorRegression.Frames(2);
                report.Add(Line(p.Count == 0, "菜单：A 组导航栏变窄时「✕」跟着走；会话里记 ui_click（MenuButton / MenuClose / menu_auto_close）", p));
            }
            finally
            {
                nav.Hidden = false;
                nav.State.Close();
                if (ResearchSession.Current != null) ResearchFlow.Instance.EndSession("test");
                if (LandmarkSelector.Instance != null) LandmarkSelector.Instance.Clear();
                ResearchTestKit.ResetAll();
            }
            yield return TourEditorRegression.Frames(2);
        }
    }
}
#endif

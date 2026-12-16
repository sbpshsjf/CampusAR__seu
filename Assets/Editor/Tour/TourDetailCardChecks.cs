#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// B 组去掉问答 + 「详情」资料卡（2026-10-28，计划 docs/superpowers/plans/2026-10-28-B组详情资料卡.md）的回归检查。
    /// 例程名都以「详情卡」开头。
    /// </summary>
    static class TourDetailCardChecks
    {
        const string FullFontPath = "Assets/TextMesh Pro/Fonts/Full.asset";
        static readonly string[] PlaceIds = { "seu_door_01", "seu_dlt_01", "seu_mei_01", "seu_qian_01" };
        static readonly string[] CategoryIds = { "history", "architecture", "people", "today" };
        static readonly string[] CategoryTitles = { "历史沿革", "建筑特色", "人物与故事", "今天的它" };
        static readonly string[] CategoryIcons = { "history", "account_balance", "people", "place" };

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("详情卡 数据", RunDetailData);
            TourEditorRegression.RegisterRoutine("详情卡 B 组没有问答", RunBGroupNoQa);
            TourEditorRegression.RegisterRoutine("详情卡 视图", RunDetailViews);
            TourEditorRegression.RegisterRoutine("详情卡 日志", RunDetailEvents);
            TourEditorRegression.RegisterRoutine("详情卡 新手引导", RunOnboardingDetail);
            TourEditorRegression.RegisterRoutine("详情卡 截图", RunDetailShots);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "详情卡 " + title, problems);
        }

        /// <summary>Full 字体里缺的字。</summary>
        static List<string> MissingGlyphs(IEnumerable<string> texts)
        {
            var missing = new List<string>();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FullFontPath);
            if (font == null) { missing.Add("找不到 " + FullFontPath); return missing; }
            foreach (string raw in texts)
                foreach (char c in raw ?? "")
                    if (!char.IsWhiteSpace(c) && !font.HasCharacter(c, true) && !missing.Contains("「" + c + "」")) missing.Add("「" + c + "」");
            return missing;
        }

        // ---------------------------------------------------------------- Task 1：数据

        static IEnumerator RunDetailData(List<string> report)
        {
            DetailCardLibrary.OverrideForTests = null;
            var problems = new List<string>();
            var library = DetailCardLibrary.Load();
            if (library == null) problems.Add("Load() 返回 null");
            else
            {
                if (library.Version != "2026-10-28.1") problems.Add("Version = " + library.Version);
                var cats = library.Categories;
                if (cats == null || cats.Count != 4) problems.Add("类目数 " + (cats == null ? 0 : cats.Count));
                else
                    for (int i = 0; i < 4; i++)
                        if (cats[i].id != CategoryIds[i] || cats[i].title != CategoryTitles[i] || cats[i].icon != CategoryIcons[i])
                            problems.Add("第 " + (i + 1) + " 类是 " + cats[i].id + "/" + cats[i].title + "/" + cats[i].icon);
                foreach (string id in PlaceIds)
                {
                    var place = library.Find(id);
                    if (place == null) { problems.Add(id + " Find 为 null"); continue; }
                    if (place.cards == null || place.cards.Length != 4) { problems.Add(id + " 卡片数不是 4"); continue; }
                    for (int i = 0; i < 4; i++)
                        if (place.cards[i].category != CategoryIds[i] || string.IsNullOrEmpty(place.cards[i].text) || string.IsNullOrEmpty(place.cards[i].hint))
                            problems.Add(id + " 第 " + (i + 1) + " 张卡不对");
                }
                if (library.Find("practice") != null) problems.Add("练习点不应有资料卡");
                var missing = MissingGlyphs(PlaceIds.Select(library.Find).Where(p => p != null).SelectMany(p => p.cards).SelectMany(c => new[] { c.hint, c.text }));
                if (missing.Count > 0) problems.Add("Full 字体缺字：" + string.Join("", missing.ToArray()));
            }
            report.Add(Line(problems.Count == 0, "数据：4 站 × 4 类齐全，类目 id / 标题 / 图标依次正确，练习点没有卡，文字都在 Full 字体里", problems));

            problems = new List<string>();
            if (DetailCardLibrary.FromJson("{") != null) problems.Add("FromJson(\"{\") 不是 null");
            if (DetailCardLibrary.FromJson("") != null) problems.Add("FromJson(\"\") 不是 null");
            var asset = Resources.Load<TextAsset>(DetailCardLibrary.ResourcePath);
            if (asset == null) problems.Add("找不到 Resources/" + DetailCardLibrary.ResourcePath);
            else
            {
                var data = JsonUtility.FromJson<DetailCardData>(asset.text);
                var mei = data.places.First(p => p.locationId == "seu_mei_01");
                mei.cards = mei.cards.Take(3).ToArray();
                var broken = DetailCardLibrary.FromJson(JsonUtility.ToJson(data));
                if (broken == null) problems.Add("少一张卡的数据整份读不出来（应只让梅庵 Find 为 null）");
                else
                {
                    if (broken.Find("seu_mei_01") != null) problems.Add("梅庵少一张卡时 Find 不是 null");
                    if (broken.Find("seu_dlt_01") == null) problems.Add("梅庵少卡连带大礼堂 Find 为 null");
                }
                DetailCardLibrary.OverrideForTests = broken;
                if (DetailCardLibrary.Load() != broken) problems.Add("OverrideForTests 没生效");
                DetailCardLibrary.OverrideForTests = null;
            }
            report.Add(Line(problems.Count == 0, "数据：坏 JSON 返回 null；某站少卡时只有这一站 Find 为 null；OverrideForTests 生效", problems));
            yield break;
        }

        // ---------------------------------------------------------------- Task 2：B 组去掉问答

        static readonly string[] AllPanels = { PanelManager.NarrationId, PanelManager.DetailId, PanelManager.QaId, PanelManager.QuizId, PanelManager.MediaId,
                                               PanelManager.ProgressId, PanelManager.HelpId, PanelManager.SummaryId, PanelManager.SettingsId, PanelManager.ExhibitId };

        static IEnumerator RunBGroupNoQa(List<string> report)
        {
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            var problems = new List<string>();
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            var nav = PanelManager.Instance.transform.Find("NavQA");
            if (nav != null && nav.gameObject.activeSelf) problems.Add("NavQA 还显示");
            if (PanelManager.Instance.Open(PanelManager.QaId) || PanelManager.Instance.IsOpen(PanelManager.QaId)) problems.Add("Open(qa) 应返回 false、面板不开");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            var options = DingdongInteraction.AvailableOptions();
            if (options.Any(o => o.Key == PanelManager.QaId)) problems.Add("叮东选项里还有「问问题」");
            if (options.Count == 0) problems.Add("叮东选项为空（检查本身没走到）");
            if (ResearchSession.QaEnabled) problems.Add("B 组 QaEnabled 应为 false（共享问答服务据此不发请求）");
            if (SupportController.Instance != null) problems.Add("B 组不该有 SupportController");
            report.Add(Line(problems.Count == 0, "B 组正式会话：菜单没有「问答」、问答面板打不开、叮东不推「问问题」、QaEnabled 为 false", problems));
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);

            problems = new List<string>();
            foreach (var cond in new[] { TourMode.C, TourMode.Demo })
            {
                ResearchTestKit.AllowPopups();
                ResearchFlow.Instance.StartSession(cond, cond == TourMode.Demo ? "" : "P003");
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Frames(3);
                RegionController.Instance.Activate("seu_dlt_01", "test");
                yield return TourEditorRegression.Frames(2);
                if (!ResearchSession.QaEnabled) problems.Add(cond + "：QaEnabled 应为 true");
                if (!PanelManager.Instance.Open(PanelManager.QaId)) problems.Add(cond + "：问答应能打开");
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Frames(2);
                ResearchFlow.Instance.EndSession("test");
                yield return TourEditorRegression.Frames(2);
            }
            report.Add(Line(problems.Count == 0, "C 组和普通导览：问答照旧能用", problems));

            problems = new List<string>();
            var practiceFilters = new Dictionary<TourMode, Dictionary<string, bool>>();
            foreach (var cond in new[] { TourMode.A, TourMode.B, TourMode.C })
            {
                ResearchTestKit.ResetAll();
                yield return TourEditorRegression.Frames(1);
                var session = ResearchSession.Start(cond, "P00" + (int)cond, new SessionOptions { Practice = true });
                var filter = ResearchFlow.NavFilterFor(session);
                practiceFilters[cond] = AllPanels.ToDictionary(id => id, id => filter == null || filter(id));
                session.End("test");
            }
            foreach (string id in AllPanels)
                if (practiceFilters[TourMode.B][id] != practiceFilters[TourMode.A][id]) problems.Add("练习 B 与 A 不同：" + id);
            if (practiceFilters[TourMode.B][PanelManager.QaId]) problems.Add("练习 B 还有问答");
            if (!practiceFilters[TourMode.C][PanelManager.QaId]) problems.Add("练习 C 应有问答");
            report.Add(Line(problems.Count == 0, "练习会话：B 组与 A 组相同（只有讲解、设置），C 组有问答", problems));

            problems = new List<string>();
            var table = TourABCChecks.TestTableV2();
            var offline = new QaServerStatus { State = QaServerState.Offline, Host = "h", Detail = "连不上" };
            var va = StartGuard.Evaluate("001", table, null, offline, null);
            var vb = StartGuard.Evaluate("002", table, null, offline, null);
            var vc = StartGuard.Evaluate("003", table, null, offline, null);
            if (va.Condition != TourMode.A || vb.Condition != TourMode.B || vc.Condition != TourMode.C) problems.Add("测试分组表不是 001 A / 002 B / 003 C");
            if (va.Warnings.Contains("qa_offline") || va.Message.Contains("问答服务器")) problems.Add("A 组不该提醒问答服务器：" + va.Message);
            if (vb.Warnings.Contains("qa_offline") || vb.Message.Contains("问答服务器")) problems.Add("B 组不该提醒问答服务器：" + vb.Message);
            if (!vc.Warnings.Contains("qa_offline") || !vc.Message.Contains("问答服务器离线")) problems.Add("C 组应提醒问答服务器离线：" + vc.Message);
            report.Add(Line(problems.Count == 0, "开始页：问答服务器离线的提醒只在 C 组出现", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- Task 3：类目页和资料卡

        static LandmarkDetailPanel DetailPanel()
        {
            return Object.FindObjectOfType<LandmarkDetailPanel>(true);
        }

        static IEnumerator OpenDetail(TourMode mode, string code, string place)
        {
            ResearchTestKit.AllowPopups();
            if (mode != TourMode.None) ResearchFlow.Instance.StartSession(mode, code);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            if (mode == TourMode.None) LandmarkSelector.Instance.Select(place); // 没有会话时没有地点规则，直接选
            else RegionController.Instance.Activate(place, "test");
            yield return TourEditorRegression.Seconds(0.3);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4); // 面板淡出结束后再开详情
            PanelManager.Instance.Open(PanelManager.DetailId);
            yield return TourEditorRegression.Seconds(0.4);
        }

        /// <summary>回归的例程运行器不展开嵌套的 IEnumerator：子步骤用 foreach (var w in Steps(...)) yield return w; 逐步转交。</summary>
        static IEnumerable<object> Steps(IEnumerator steps)
        {
            while (steps.MoveNext()) yield return steps.Current;
        }

        static IEnumerator EndAndReset()
        {
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            if (ResearchSession.Current != null) ResearchFlow.Instance.EndSession("test");
            ResearchTestKit.ResetAll();
            if (LandmarkSelector.Instance != null) LandmarkSelector.Instance.Clear(); // 没有会话时 OpenDetail 直接选了地标，ResetAll 只离开 RegionController 的地点
            yield return TourEditorRegression.Seconds(0.3);
        }

        static string NarrationOf(string locationId)
        {
            foreach (var n in Object.FindObjectsOfType<LandmarkNarration>(true))
                if (n != null && n.locationId == locationId && !string.IsNullOrEmpty(n.narrationText)) return n.narrationText;
            return "";
        }

        /// <summary>正文前 n 个字（去掉换行），比较分页结果用。</summary>
        static string Head(string text, int n)
        {
            string flat = (text ?? "").Replace("\n", "");
            return flat.Length > n ? flat.Substring(0, n) : flat;
        }

        static IEnumerator RunDetailViews(List<string> report)
        {
            DetailCardLibrary.OverrideForTests = null;
            TourSettings.LargeText = false;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            var library = DetailCardLibrary.Load();
            var problems = new List<string>();

            // 1. 各模式用哪种视图
            foreach (var mode in new[] { TourMode.None, TourMode.A })
            {
                foreach (var w in Steps(OpenDetail(mode, "P001", "seu_dlt_01"))) yield return w;
                var p = DetailPanel();
                if (p.CurrentView != LandmarkDetailPanel.View.Single) problems.Add(mode + "：视图 " + p.CurrentView + "，应为 Single");
                if (Head(p.bodyText.text, 20) != Head(NarrationOf("seu_dlt_01"), 20)) problems.Add(mode + "：正文不是讲解原文");
                if (p.categoryRoot.activeSelf || p.backButton.gameObject.activeSelf) problems.Add(mode + "：类目或返回按钮显示了");
                foreach (var w in Steps(EndAndReset())) yield return w;
            }
            foreach (var mode in new[] { TourMode.Demo, TourMode.B, TourMode.C })
            {
                foreach (var w in Steps(OpenDetail(mode, mode == TourMode.Demo ? "" : (mode == TourMode.B ? "P002" : "P003"), "seu_dlt_01"))) yield return w;
                var p = DetailPanel();
                var place = library.Find("seu_dlt_01");
                if (p.CurrentView != LandmarkDetailPanel.View.Categories) problems.Add(mode + "：视图 " + p.CurrentView + "，应为 Categories");
                if (!p.categoryRoot.activeSelf || p.backButton.gameObject.activeSelf) problems.Add(mode + "：类目页没显示或返回按钮显示了");
                if (p.promptText.text != LandmarkDetailPanel.PromptLine) problems.Add(mode + "：提示行 " + p.promptText.text);
                if (p.titleText.text != "大礼堂") problems.Add(mode + "：标题 " + p.titleText.text);
                for (int i = 0; i < 4; i++)
                {
                    if (p.categoryTitles[i].text != library.Categories[i].title) problems.Add(mode + "：第 " + (i + 1) + " 类标题 " + p.categoryTitles[i].text);
                    if (p.categoryHints[i].text != place.cards[i].hint) problems.Add(mode + "：第 " + (i + 1) + " 类提示 " + p.categoryHints[i].text);
                    if (p.categoryIcons[i].sprite == null || p.categoryIcons[i].sprite != p.theme.FindIcon(library.Categories[i].icon)) problems.Add(mode + "：第 " + (i + 1) + " 类图标不对");
                }
                if (p.bodyText.transform.parent.gameObject.activeSelf || p.prevButton.gameObject.activeSelf) problems.Add(mode + "：类目页上正文区或翻页还显示");
                if (mode == TourMode.B) TourEditorRegression.PanelShot("330_详情卡_类目页_大礼堂");
                foreach (var w in Steps(EndAndReset())) yield return w;
            }
            report.Add(Line(problems.Count == 0, "视图：没有会话和 A 组是讲解原文单卡；普通导览、B、C 打开详情是类目页，4 个类目的标题 / 提示 / 图标与资料一致", problems));

            // 2. 进卡、翻页
            problems = new List<string>();
            foreach (var w in Steps(OpenDetail(TourMode.B, "P002", "seu_dlt_01"))) yield return w;
            var panel = DetailPanel();
            var dlt = library.Find("seu_dlt_01");
            panel.categoryButtons[1].onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            if (panel.CurrentView != LandmarkDetailPanel.View.Card || panel.CategoryId != "architecture") problems.Add("点第 2 类后：" + panel.CurrentView + " / " + panel.CategoryId);
            if (panel.titleText.text != "大礼堂 · 建筑特色") problems.Add("标题 " + panel.titleText.text);
            if (Head(panel.bodyText.text, 20) != Head(dlt.cards[1].text, 20)) problems.Add("第 1 页不是资料卡开头：" + Head(panel.bodyText.text, 20));
            if (panel.categoryRoot.activeSelf || !panel.backButton.gameObject.activeSelf || panel.eraText.gameObject.activeSelf) problems.Add("资料卡视图：类目页没藏 / 返回按钮没显示 / 年代行没藏");
            if (panel.PageIndex != 0 || panel.PageCount < 1) problems.Add("页码 " + panel.PageIndex + "/" + panel.PageCount);
            TourEditorRegression.PanelShot("331_详情卡_资料卡_大礼堂_建筑特色");
            for (int i = 0; i < 10 && panel.nextButton.interactable; i++) panel.nextButton.onClick.Invoke();
            if (panel.PageIndex != panel.PageCount - 1 || panel.nextButton.interactable) problems.Add("翻到最后一页后「下一页」还能点");
            string joined = string.Join("", panel.Pages.ToArray()).Replace("\n", "");
            if (joined != dlt.cards[1].text.Replace("\n", "")) problems.Add("各页连起来不等于资料卡正文");
            report.Add(Line(problems.Count == 0, "资料卡：点「建筑特色」进卡，标题「大礼堂 · 建筑特色」，正文从第 1 页开始、翻到最后一页「下一页」不可点、各页连起来就是原文", problems));

            // 3. 返回、关闭再开
            problems = new List<string>();
            panel.backButton.onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            if (panel.CurrentView != LandmarkDetailPanel.View.Categories || panel.CategoryId != "") problems.Add("返回后：" + panel.CurrentView + " / " + panel.CategoryId);
            if (panel.titleText.text != "大礼堂" || !panel.eraText.gameObject.activeSelf) problems.Add("返回后标题 / 年代行不对");
            panel.categoryButtons[0].onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            PanelManager.Instance.Open(PanelManager.DetailId);
            yield return TourEditorRegression.Seconds(0.4);
            if (panel.CurrentView != LandmarkDetailPanel.View.Categories) problems.Add("关闭再打开：" + panel.CurrentView);
            panel.categoryButtons[1].onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            if (panel.PageIndex != 0) problems.Add("再进同一类没从第 1 页开始");
            report.Add(Line(problems.Count == 0, "资料卡：「返回类目」回到类目页；关闭再打开是类目页；再进同一类从第 1 页开始", problems));

            // 4. 资料卡第 2 页时换地点（Review Focus 1）
            problems = new List<string>();
            if (panel.PageCount > 1) panel.nextButton.onClick.Invoke();
            RegionController.Instance.Activate("seu_mei_01", "test");
            yield return TourEditorRegression.Frames(3);
            if (!PanelManager.Instance.IsOpen(PanelManager.DetailId)) PanelManager.Instance.Open(PanelManager.DetailId);
            yield return TourEditorRegression.Frames(3);
            if (panel.CurrentView != LandmarkDetailPanel.View.Categories || panel.LocationId != "seu_mei_01" || panel.titleText.text != "梅庵") problems.Add("换地点后：" + panel.CurrentView + " " + panel.LocationId + " " + panel.titleText.text);
            report.Add(Line(problems.Count == 0, "资料卡开着时换地点：显示新地点的类目页", problems));

            // 5. 资料卡里改字号（Review Focus 3）
            problems = new List<string>();
            panel.categoryButtons[2].onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            if (panel.PageCount > 1) panel.nextButton.onClick.Invoke();
            int before = panel.PageCount;
            float hintBefore = panel.categoryHints[0].fontSize;
            TourSettings.LargeText = true;
            yield return TourEditorRegression.Seconds(2.0); // 等换地点的识别特效放完再截图
            if (panel.CurrentView != LandmarkDetailPanel.View.Card || panel.CategoryId != "people") problems.Add("改字号后离开了资料卡：" + panel.CurrentView + " / " + panel.CategoryId);
            if (panel.PageIndex != 0 || panel.PageCount < before) problems.Add("改字号后页码 " + panel.PageIndex + "/" + panel.PageCount + "（改前共 " + before + " 页）");
            if (!Mathf.Approximately(panel.bodyText.fontSize, panel.largeBodySize)) problems.Add("正文字号 " + panel.bodyText.fontSize);
            TourEditorRegression.PanelShot("332_详情卡_资料卡_大字号");
            panel.backButton.onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            if (panel.categoryHints[0].fontSize < hintBefore) problems.Add("大字号时类目提示变小了");
            foreach (var hint in panel.categoryHints)
            {
                if (hint.GetPreferredValues(hint.text, hint.rectTransform.rect.width, 0f).y > hint.rectTransform.rect.height + 0.5f) problems.Add("大字号时提示放不下：" + hint.text);
                if (hint.fontSize < 32f) problems.Add("提示字号 " + hint.fontSize + " 小于按钮文字下限 32");
            }
            TourSettings.LargeText = false;
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "资料卡里改字号「大」：仍是这张卡、回到第 1 页、重新分页；类目提示放得下", problems));
            foreach (var w in Steps(EndAndReset())) yield return w;

            // 6. A 组之后开 B 组（Review Focus 4）
            problems = new List<string>();
            foreach (var w in Steps(OpenDetail(TourMode.A, "P001", "seu_dlt_01"))) yield return w;
            if (DetailPanel().CurrentView != LandmarkDetailPanel.View.Single) problems.Add("A 组不是 Single");
            foreach (var w in Steps(EndAndReset())) yield return w;
            foreach (var w in Steps(OpenDetail(TourMode.B, "P002", "seu_dlt_01"))) yield return w;
            if (DetailPanel().CurrentView != LandmarkDetailPanel.View.Categories) problems.Add("A 组之后的 B 组：" + DetailPanel().CurrentView);
            foreach (var w in Steps(EndAndReset())) yield return w;
            report.Add(Line(problems.Count == 0, "A 组会话结束后开 B 组：详情是类目页，不残留 A 组的单卡", problems));

            // 7. 缺数据退回单卡（Review Focus 5）
            problems = new List<string>();
            var asset = Resources.Load<TextAsset>(DetailCardLibrary.ResourcePath);
            var data = JsonUtility.FromJson<DetailCardData>(asset.text);
            data.places = data.places.Where(p => p.locationId != "seu_mei_01").ToArray();
            DetailCardLibrary.OverrideForTests = DetailCardLibrary.FromJson(JsonUtility.ToJson(data));
            int warnings = 0;
            Application.LogCallback onLog = (msg, stack, type) => { if (type == LogType.Warning && msg.StartsWith("[Detail]")) warnings++; };
            Application.logMessageReceived += onLog;
            foreach (var w in Steps(OpenDetail(TourMode.B, "P002", "seu_mei_01"))) yield return w;
            Application.logMessageReceived -= onLog;
            var mp = DetailPanel();
            if (mp.CurrentView != LandmarkDetailPanel.View.Single) problems.Add("缺梅庵数据时视图 " + mp.CurrentView);
            if (Head(mp.bodyText.text, 20) != Head(NarrationOf("seu_mei_01"), 20)) problems.Add("缺数据时正文不是讲解原文");
            if (warnings == 0) problems.Add("没有 [Detail] Warning");
            DetailCardLibrary.OverrideForTests = null;
            foreach (var w in Steps(EndAndReset())) yield return w;
            report.Add(Line(problems.Count == 0, "缺某站资料时：退回讲解原文单卡，打一条 [Detail] Warning", problems));

            // 8. 布局和标题字体
            problems = new List<string>();
            var lp = DetailPanel();
            var panelRect = ((RectTransform)lp.transform).rect;
            var rects = lp.categoryButtons.Select(b => (RectTransform)b.transform).ToList();
            for (int i = 0; i < rects.Count; i++)
            {
                var r = LocalRect(rects[i], lp.transform);
                if (!panelRect.Contains(r.min) || !panelRect.Contains(r.max)) problems.Add(rects[i].name + " 出了面板");
                if (r.width < 160f || r.height < 72f) problems.Add(rects[i].name + " 太小");
                for (int j = i + 1; j < rects.Count; j++)
                    if (r.Overlaps(LocalRect(rects[j], lp.transform))) problems.Add(rects[i].name + " 与 " + rects[j].name + " 重叠");
            }
            var back = LocalRect((RectTransform)lp.backButton.transform, lp.transform);
            foreach (var other in new[] { lp.titleText.rectTransform, (RectTransform)lp.transform.Find("DetailCloseButton") })
                if (back.Overlaps(LocalRect(other, lp.transform))) problems.Add("返回按钮与 " + other.name + " 重叠");
            var titleFont = lp.titleText.font;
            string needed = "历史沿革建筑特色人物与故事今天的它返回类目·四牌楼大门大礼堂梅庵前工院";
            var missing = needed.Where(c => !titleFont.HasCharacter(c, false)).Distinct().ToArray();
            if (missing.Length > 0) problems.Add("标题字体子集缺：" + new string(missing));
            report.Add(Line(problems.Count == 0, "布局：4 个类目按钮在面板内、不重叠、不小于规范；返回按钮不压标题和关闭；标题字体子集里有类目名和地名", problems));
        }

        /// <summary>rect 在 root 本地坐标里的矩形。</summary>
        static Rect LocalRect(RectTransform rect, Transform root)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var a = root.InverseTransformPoint(corners[0]);
            var b = root.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        // ---------------------------------------------------------------- Task 4：研究日志

        static string Field(string line, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(line ?? "", "\"" + key + "\":\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        static List<string> DetailLines(int mark)
        {
            return ResearchLog.Since(mark).Where(l => l.Contains("\"type\":\"detail_")).ToList();
        }

        static string Describe(IEnumerable<string> lines)
        {
            return string.Join(" | ", lines.Select(l => Field(l, "type").Replace("detail_", "") + "(" + Field(l, "place") + "," + Field(l, "category") + ",p" + Field(l, "page")
                + ",seen" + Field(l, "pagesSeen") + "/" + Field(l, "pageCount") + "," + Field(l, "reason") + ")").ToArray());
        }

        static IEnumerator RunDetailEvents(List<string> report)
        {
            DetailCardLibrary.OverrideForTests = null;
            TourSettings.LargeText = false;
            ResearchTestKit.ResetAll();
            var problems = new List<string>();
            foreach (var w in Steps(OpenDetail(TourMode.B, "P002", "seu_dlt_01"))) yield return w;
            var panel = DetailPanel();
            // 找一张至少 2 页的卡（这一步的日志不算）
            int k = -1;
            for (int i = 0; i < 4 && k < 0; i++)
            {
                panel.categoryButtons[i].onClick.Invoke();
                yield return TourEditorRegression.Frames(2);
                if (panel.PageCount >= 2) k = i;
                panel.backButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(2);
            }
            if (k < 0) { report.Add(Line(false, "日志", new[] { "大礼堂没有 2 页以上的资料卡（前置条件）" })); yield break; }

            int mark = ResearchLog.Mark;
            panel.categoryButtons[k].onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            var lines = DetailLines(mark);
            if (lines.Count != 2 || Field(lines[0], "type") != "detail_category_open" || Field(lines[0], "index") != (k + 1).ToString()
                || Field(lines[0], "place") != "seu_dlt_01" || Field(lines[0], "category") != panel.CategoryId
                || Field(lines[1], "type") != "detail_page" || Field(lines[1], "page") != "1" || Field(lines[1], "pageCount") != panel.PageCount.ToString())
                problems.Add("进卡：" + Describe(lines));
            panel.nextButton.onClick.Invoke();
            panel.prevButton.onClick.Invoke();
            yield return TourEditorRegression.Seconds(0.2);
            panel.backButton.onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            lines = DetailLines(mark);
            var pagesLogged = lines.Where(l => Field(l, "type") == "detail_page").Select(l => Field(l, "page")).ToArray();
            if (string.Join(",", pagesLogged) != "1,2,1") problems.Add("翻页记录 " + string.Join(",", pagesLogged));
            var close = lines.LastOrDefault();
            long ms;
            if (close == null || Field(close, "type") != "detail_category_close" || Field(close, "reason") != "back" || Field(close, "pagesSeen") != "2"
                || !long.TryParse(Field(close, "durationMs"), out ms) || ms < 0 || ms > 60000)
                problems.Add("返回：" + Describe(lines));
            report.Add(Line(problems.Count == 0, "日志：进卡记 detail_category_open（index 从 1 起）和第 1 页；翻页每次记 detail_page；「返回类目」记 close reason=back、pagesSeen=2、durationMs", problems));

            problems = new List<string>();
            mark = ResearchLog.Mark;
            panel.categoryButtons[0].onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            lines = DetailLines(mark);
            if (lines.Count(l => Field(l, "type") == "detail_category_close") != 1 || Field(lines.Last(), "reason") != "close") problems.Add("关面板：" + Describe(lines));

            PanelManager.Instance.Open(PanelManager.DetailId);
            yield return TourEditorRegression.Seconds(0.4);
            mark = ResearchLog.Mark;
            panel.categoryButtons[1].onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_mei_01", "test");
            yield return TourEditorRegression.Seconds(0.4);
            lines = DetailLines(mark);
            var pc = lines.Where(l => Field(l, "type") == "detail_category_close").ToList();
            if (pc.Count != 1 || Field(pc[0], "reason") != "place_change" || Field(pc[0], "place") != "seu_dlt_01" || Field(pc[0], "category") != "architecture") problems.Add("换地点：" + Describe(lines));
            report.Add(Line(problems.Count == 0, "日志：资料卡开着时关面板记 reason=close；换地点记 reason=place_change（place 是旧地点）", problems));

            problems = new List<string>();
            if (!PanelManager.Instance.IsOpen(PanelManager.DetailId)) { PanelManager.Instance.Open(PanelManager.DetailId); yield return TourEditorRegression.Seconds(0.4); }
            panel.categoryButtons[2].onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            if (panel.PageCount > 1) { panel.nextButton.onClick.Invoke(); yield return TourEditorRegression.Frames(1); }
            mark = ResearchLog.Mark;
            TourSettings.LargeText = true;
            yield return TourEditorRegression.Frames(3);
            lines = DetailLines(mark);
            if (lines.Count != 1 || Field(lines[0], "type") != "detail_page" || Field(lines[0], "page") != "1") problems.Add("改字号：" + Describe(lines));
            // 终审：大字号下看完所有页再改回标准（页数变少），离开时 pagesSeen 不能超过 pageCount
            for (int i = 0; i < 10 && panel.nextButton.interactable; i++) panel.nextButton.onClick.Invoke();
            TourSettings.LargeText = false;
            yield return TourEditorRegression.Frames(3);
            mark = ResearchLog.Mark;
            panel.backButton.onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            var shrink = DetailLines(mark).LastOrDefault();
            int seen, total;
            if (shrink == null || !int.TryParse(Field(shrink, "pagesSeen"), out seen) || !int.TryParse(Field(shrink, "pageCount"), out total) || seen > total)
                problems.Add("改字号后看过的页数超过总页数：" + Describe(DetailLines(mark)));
            panel.categoryButtons[2].onClick.Invoke();
            yield return TourEditorRegression.Frames(2);
            mark = ResearchLog.Mark;
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            var all = ResearchLog.Since(mark);
            lines = all.Where(l => l.Contains("\"type\":\"detail_")).ToList();
            var se = lines.Where(l => Field(l, "type") == "detail_category_close").ToList();
            if (se.Count != 1 || Field(se[0], "reason") != "session_end") problems.Add("结束参观：" + Describe(lines));
            int closeAt = all.FindIndex(l => l.Contains("\"reason\":\"session_end\"") && l.Contains("detail_category_close"));
            int endAt = all.FindIndex(l => l.Contains("\"type\":\"session_end\""));
            if (closeAt < 0 || endAt < 0 || closeAt > endAt) problems.Add("session_end 的 close 应在 session_end 之前（" + closeAt + " / " + endAt + "）");
            report.Add(Line(problems.Count == 0, "日志：资料卡里改字号只多记一条 detail_page page=1、不记 close，改字号后 pagesSeen 不超过 pageCount；结束参观只记一条 reason=session_end，在 session_end 之前", problems));
            foreach (var w in Steps(EndAndReset())) yield return w;

            problems = new List<string>();
            foreach (var mode in new[] { TourMode.A, TourMode.Demo })
            {
                mark = ResearchLog.Mark;
                foreach (var w in Steps(OpenDetail(mode, mode == TourMode.A ? "P001" : "", "seu_dlt_01"))) yield return w;
                var p = DetailPanel();
                if (p.CurrentView == LandmarkDetailPanel.View.Categories) { p.categoryButtons[0].onClick.Invoke(); yield return TourEditorRegression.Frames(2); }
                if (DetailLines(mark).Count != 0) problems.Add(mode + "：有 detail_* 事件 " + Describe(DetailLines(mark)));
                foreach (var w in Steps(EndAndReset())) yield return w;
            }
            report.Add(Line(problems.Count == 0, "日志：A 组（讲解原文、没有类目）和普通导览（不写日志）都没有 detail_* 事件", problems));
        }

        // ---------------------------------------------------------------- Task 5：新手引导

        const string DetailPageTitleText = "看详情资料";
        const string DetailPageLine1Text = "点「菜单」里的「详情」，先选一个类目";
        const string DetailPageLine2Text = "看完一类，点「返回类目」再换一类";

        static IEnumerator RunOnboardingDetail(List<string> report)
        {
            var onboarding = Object.FindObjectsOfType<OnboardingPanel>(true).FirstOrDefault();
            if (onboarding == null) { report.Add(Line(false, "新手引导", new[] { "没有 OnboardingPanel" })); yield break; }
            var problems = new List<string>();
            var cases = new[]
            {
                new KeyValuePair<TourMode, int>(TourMode.A, 4), new KeyValuePair<TourMode, int>(TourMode.B, 5),
                new KeyValuePair<TourMode, int>(TourMode.C, 6), new KeyValuePair<TourMode, int>(TourMode.Demo, 5),
            };
            foreach (var c in cases)
            {
                ResearchTestKit.ResetAll();
                ResearchTestKit.AllowPopups();
                yield return TourEditorRegression.Frames(2);
                ResearchFlow.Instance.StartSession(c.Key, c.Key == TourMode.Demo ? "" : "P901");
                yield return TourEditorRegression.Seconds(0.3);
                var pages = onboarding.ActivePages;
                string who = c.Key == TourMode.Demo ? "普通导览" : c.Key + " 组";
                if (pages == null || pages.Length != c.Value) { problems.Add(who + "：" + (pages == null ? 0 : pages.Length) + " 页，应为 " + c.Value); }
                else
                {
                    var last = pages[pages.Length - 1];
                    bool wantDetail = c.Key != TourMode.A;
                    if (wantDetail && (last.title != DetailPageTitleText || last.line1 != DetailPageLine1Text || last.line2 != DetailPageLine2Text))
                        problems.Add(who + "：最后一页不是「看详情资料」（" + last.title + " / " + last.line1 + " / " + last.line2 + "）");
                    if (!wantDetail && pages.Any(p => p.title == DetailPageTitleText)) problems.Add("A 组不该有「看详情资料」页");
                    if (c.Key == TourMode.B)
                        foreach (var p in pages)
                            foreach (var t in new[] { p.title, p.line1, p.line2 })
                                if ((t ?? "").Contains("问答") || (t ?? "").Contains("提问")) problems.Add("B 组引导提到了问答：" + p.title + "「" + t + "」");
                    if (c.Key == TourMode.Demo && !ReferenceEquals(pages, onboarding.tourPagesDemo)) problems.Add("普通导览没有用 tourPagesDemo");
                    if (wantDetail && c.Key != TourMode.Demo)
                    {
                        // 翻到最后一页：示意图显示且在引导面板内，三行文字放得下、都在字体里
                        if (!onboarding.gameObject.activeInHierarchy) PanelManager.Instance.Open(PanelManager.HelpId);
                        yield return TourEditorRegression.Frames(2);
                        for (int i = 0; i < pages.Length - 1; i++) { onboarding.OnNextClicked(); yield return TourEditorRegression.Frames(1); }
                        yield return TourEditorRegression.Frames(2);
                        if (onboarding.titleText.text != DetailPageTitleText) problems.Add(who + "：翻到最后一页标题是 " + onboarding.titleText.text);
                        var art = last.illustration;
                        if (art == null || !art.activeInHierarchy) problems.Add(who + "：「看详情资料」示意图没显示");
                        else
                        {
                            var panelRect = ((RectTransform)onboarding.transform).rect;
                            var r = LocalRect((RectTransform)art.transform, onboarding.transform);
                            foreach (RectTransform child in art.GetComponentsInChildren<RectTransform>(true))
                            {
                                var cr = LocalRect(child, onboarding.transform);
                                if (!panelRect.Contains(cr.min) || !panelRect.Contains(cr.max)) { problems.Add(who + "：示意图 " + child.name + " 出了引导面板"); break; }
                            }
                            foreach (var label in art.GetComponentsInChildren<TMP_Text>(true))
                                if (label.GetPreferredValues(label.text).x > label.rectTransform.rect.width + 0.5f) problems.Add(who + "：示意图文字放不下「" + label.text + "」");
                        }
                        foreach (var t in new[] { onboarding.line1Text, onboarding.line2Text })
                            if (t.GetPreferredValues(t.text).x > t.rectTransform.rect.width + 0.5f) problems.Add(who + "：一行放不下「" + t.text + "」");
                        if (onboarding.titleText.font != null && !onboarding.titleText.font.HasCharacters(onboarding.titleText.text)) problems.Add("标题字体缺字：" + onboarding.titleText.text);
                        var missing = MissingGlyphs(new[] { onboarding.line1Text.text, onboarding.line2Text.text });
                        if (missing.Count > 0) problems.Add("正文字体缺字：" + string.Join("", missing.ToArray()));
                        if (c.Key == TourMode.B) TourEditorRegression.PanelShot("333_详情卡_新手引导_B组看详情资料");
                    }
                }
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.3);
                ResearchFlow.Instance.EndSession("test");
                yield return TourEditorRegression.Frames(2);
            }

            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartPractice(TourMode.B, "P902", false);
            yield return TourEditorRegression.Seconds(0.3);
            if (!ReferenceEquals(onboarding.ActivePages, onboarding.tourPagesB)) problems.Add("B 组练习没有用 B 组的引导页");
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Seconds(0.3);
            report.Add(Line(problems.Count == 0, "新手引导：A 4 页、B 5 页、C 6 页、普通导览 5 页；B、C、普通导览最后一页「看详情资料」（文字逐字、示意图在面板内）；B 组不提问答；B 组练习用 B 组的页", problems));
        }

        // ---------------------------------------------------------------- Task 7：截图（带截图运行时才出图；平时只查状态）

        static IEnumerator RunDetailShots(List<string> report)
        {
            DetailCardLibrary.OverrideForTests = null;
            TourSettings.LargeText = false;
            ResearchTestKit.ResetAll();
            var problems = new List<string>();
            string[] places = { "seu_door_01", "seu_dlt_01", "seu_mei_01", "seu_qian_01" };
            string[] names = { "四牌楼大门", "大礼堂", "梅庵", "前工院" };
            int shot = 340;
            for (int i = 0; i < places.Length; i++)
            {
                foreach (var w in Steps(OpenDetail(TourMode.B, "P002", places[i]))) yield return w;
                yield return TourEditorRegression.Seconds(1.6); // 等识别特效放完
                var panel = DetailPanel();
                if (panel.CurrentView != LandmarkDetailPanel.View.Categories || panel.LocationId != places[i]) problems.Add(names[i] + "：没有显示类目页");
                TourEditorRegression.PanelShot((shot++) + "_详情卡_类目页_" + names[i]);
                // 大礼堂四类都截；其他三站截「历史沿革」
                int count = places[i] == "seu_dlt_01" ? 4 : 1;
                for (int k = 0; k < count; k++)
                {
                    panel.categoryButtons[k].onClick.Invoke();
                    yield return TourEditorRegression.Frames(3);
                    if (panel.CurrentView != LandmarkDetailPanel.View.Card) problems.Add(names[i] + " 第 " + (k + 1) + " 类没进卡");
                    TourEditorRegression.PanelShot((shot++) + "_详情卡_资料卡_" + names[i] + "_" + panel.categoryTitles[k].text);
                    panel.backButton.onClick.Invoke();
                    yield return TourEditorRegression.Frames(2);
                }
                foreach (var w in Steps(EndAndReset())) yield return w;
            }

            // B 组：菜单展开、叮东的选项里没有「问问题」
            foreach (var w in Steps(OpenDetail(TourMode.B, "P002", "seu_dlt_01"))) yield return w;
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(1.6);
            var nav = NavMenu.Instance;
            if (nav != null)
            {
                nav.menuButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.5);
                if (nav.barGroup.alpha < 0.99f) problems.Add("B 组菜单没展开");
                TourEditorRegression.PanelShot((shot++) + "_详情卡_B组菜单展开");
                nav.State.Close();
                yield return TourEditorRegression.Seconds(0.4);
            }
            // 叮东选项卡不在这里弹：它运行时才建、会排到 Canvas 最后，摸叮东的反应动作也会留给后面的检查（站位、Canvas 顺序）。
            // B 组叮东选项没有「问问题」由「详情卡 B 组没有问答」用 AvailableOptions 检查。
            if (DingdongInteraction.AvailableOptions().Any(o => o.Key == PanelManager.QaId)) problems.Add("B 组叮东选项有「问问题」");
            foreach (var w in Steps(EndAndReset())) yield return w;

            // C 组引导最后一页、A 组详情（讲解原文）
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.C, "P901");
            yield return TourEditorRegression.Seconds(0.4);
            var onboarding = Object.FindObjectsOfType<OnboardingPanel>(true).FirstOrDefault();
            if (onboarding != null && onboarding.gameObject.activeInHierarchy)
            {
                for (int i = 0; i < onboarding.PageCount - 1; i++) { onboarding.OnNextClicked(); yield return TourEditorRegression.Frames(1); }
                yield return TourEditorRegression.Frames(2);
                if (onboarding.titleText.text != DetailPageTitleText) problems.Add("C 组引导最后一页是 " + onboarding.titleText.text);
                TourEditorRegression.PanelShot((shot++) + "_详情卡_新手引导_C组看详情资料");
            }
            foreach (var w in Steps(EndAndReset())) yield return w;
            foreach (var w in Steps(OpenDetail(TourMode.A, "P001", "seu_dlt_01"))) yield return w;
            yield return TourEditorRegression.Seconds(1.6);
            if (DetailPanel().CurrentView != LandmarkDetailPanel.View.Single) problems.Add("A 组详情不是讲解原文单卡");
            TourEditorRegression.PanelShot((shot++) + "_详情卡_A组详情_讲解原文");
            foreach (var w in Steps(EndAndReset())) yield return w;
            report.Add(Line(problems.Count == 0, "截图：四站类目页、大礼堂四类 + 其他三站各一类资料卡、B 组菜单展开、叮东选项里没有「问问题」、C 组引导「看详情资料」、A 组讲解原文", problems));
        }
    }
}
#endif

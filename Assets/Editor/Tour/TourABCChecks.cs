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
    /// <summary>
    /// A/B/C 三组实验（2026-10-17 起，计划 docs/superpowers/plans/2026-10-17-ABC三组实验.md）新功能的回归检查。
    /// 静态检查（run.py --static --type=SRTP.Tour.Editor.TourABCChecks）不进 Play Mode；例程名都以「ABC」开头，
    /// 开头和结尾用 ResearchTestKit.ResetAll() 复位。旧的 A/C 检查在 TourResearchChecks 里，只做迁移。
    /// </summary>
    static partial class TourABCChecks
    {
        public static readonly string[] PlaceIds = { "seu_door_01", "seu_qian_01", "seu_dlt_01", "seu_mei_01" };
        const string FullFontPath = "Assets/TextMesh Pro/Fonts/Full.asset";

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("ABC 静态规则", RunStatic);
            TourEditorRegression.RegisterRoutine("ABC 三组功能开关", RunGroups);
            TourEditorRegression.RegisterRoutine("ABC 开始页（三组、额外内容保存、追问助手）", RunStartPageABC);
            TourEditorRegression.RegisterRoutine("ABC 问答面板没有话题", RunNoCatalog);
            TourEditorRegression.RegisterRoutine("ABC 对话记录与已呈现", RunDialogPresented);
            TourEditorRegression.RegisterRoutine("ABC 本轮结束", RunRoundEnd);
            TourEditorRegression.RegisterRoutine("ABC 带上下文提问", RunHistory);
            TourEditorRegression.RegisterRoutine("ABC 同意与日志、同义匹配", RunConsent);
            TourEditorRegression.RegisterRoutine("ABC 追问客户端", RunFollowupClient);
            TourEditorRegression.RegisterRoutine("ABC 起始问题路径", RunStarterPath);
            TourEditorRegression.RegisterRoutine("ABC 追问路径", RunFollowupPath);
            TourEditorRegression.RegisterRoutine("ABC 显示检查原因", RunDisplayReasons);
            TourEditorRegression.RegisterRoutine("ABC A、B 组没有提示", RunNoSupportAB);
            TourEditorRegression.RegisterRoutine("ABC 卡片界面", RunCardUI);
            TourEditorRegression.RegisterRoutine("ABC 卡片操作", RunCardActions);
            TourEditorRegression.RegisterRoutine("ABC 作废与迟到", RunCancelLate);
            TourEditorRegression.RegisterRoutine("ABC 重访与人员隔离", RunRevisitIsolation);
            TourEditorRegression.RegisterRoutine("ABC 练习", RunPractice);
            TourEditorRegression.RegisterRoutine("ABC 新手引导", RunOnboarding);
            TourEditorRegression.RegisterRoutine("ABC 终审修复", RunFinalFixes);
            TourEditorRegression.RegisterRoutine("ABC 活动与设备记录", RunActivity);
            TourEditorRegression.RegisterRoutine("ABC DeepSeek 追问客户端", RunDeepseekClient);
            TourEditorRegression.RegisterRoutine("ABC DeepSeek 追问路径", RunDeepseekPath);
            TourEditorRegression.RegisterRoutine("ABC DeepSeek 开始页", RunDeepseekStartPage);
            TourEditorRegression.RegisterRoutine("ABC 上线前清理", RunLaunchCleanup);
            TourEditorRegression.RegisterRoutine("ABC 追问卡排版", RunSwapCardUI); // 追问卡换一个（2026-10-28）
            TourEditorRegression.RegisterRoutine("ABC 换一个", RunSwapFlow);
            TourEditorRegression.RegisterRoutine("ABC 进入问答出起始问题", RunChatStarter); // 2026-10-28 用户在头显上提出
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "ABC " + title, problems);
        }

        static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.AddRange(ConfigRules());
            lines.AddRange(AllocationRules());
            lines.AddRange(SessionRules());
            lines.AddRange(StartPageRules());
            lines.AddRange(RuleChecks());
            lines.AddRange(ProbeFormatRule());
            lines.AddRange(KnowledgeRules());
            lines.AddRange(DeepseekConfigRules());
            lines.AddRange(DeepseekProtocolRules());
            lines.AddRange(DeepseekVerifyRules());
            lines.AddRange(StartDeepseekRules());
            lines.AddRange(NotFoundRules());
            lines.AddRange(CommentRules());
            lines.AddRange(ProbeSystemRule());
            lines.AddRange(LaunchCopyRules());
            return lines;
        }

        static IEnumerator RunStatic(List<string> report)
        {
            report.AddRange(StaticChecks());
            yield break;
        }

        /// <summary>Full 字体里缺的字（先去掉 TMP 富文本标签）。</summary>
        static List<string> MissingGlyphs(IEnumerable<string> texts)
        {
            var missing = new List<string>();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FullFontPath);
            if (font == null) { missing.Add("找不到 " + FullFontPath); return missing; }
            foreach (string raw in texts)
                foreach (char c in System.Text.RegularExpressions.Regex.Replace(raw ?? "", "<[^>]+>", ""))
                    if (!char.IsWhiteSpace(c) && !font.HasCharacter(c, true) && !missing.Contains("「" + c + "」")) missing.Add("「" + c + "」");
            return missing;
        }

        // ---------------------------------------------------------------- 任务 1：研究配置 0.2

        static List<string> ConfigRules()
        {
            var lines = new List<string>();
            var asset = Resources.Load<TextAsset>(ResearchConfig.ResourcePath);
            if (asset == null)
            {
                lines.Add(Line(false, "研究配置存在（Resources/Research/research_config.json）", new[] { "找不到" }));
                return lines;
            }
            ResearchConfig.Reload();
            var config = ResearchConfig.Load();
            if (config == null || config.Data == null)
            {
                lines.Add(Line(false, "研究配置能读出来", new[] { "Load() 返回空" }));
                return lines;
            }

            // 结构：4 个地点、每站 3 条、类别不重复且在类别表里、同义问法 1～3 个、文档前缀不为空
            var problems = new List<string>(config.Validate());
            var places = (config.Data.places ?? new PlaceDef[0]).Select(p => p.placeId).ToArray();
            if (!places.SequenceEqual(PlaceIds)) problems.Add("地点是 " + string.Join(",", places) + "，应为 " + string.Join(",", PlaceIds));
            var categories = config.Data.categories ?? new string[0];
            if (!categories.SequenceEqual(new[] { "历史趣事", "文化", "建筑风格", "细节" })) problems.Add("类别表是 " + string.Join(",", categories));
            foreach (string id in PlaceIds)
            {
                var starters = config.StartersOf(id);
                if (starters.Count != 3) problems.Add(id + " 有 " + starters.Count + " 条起始问题");
                if (starters.Select(s => s.category).Distinct().Count() != starters.Count) problems.Add(id + " 的类别有重复");
                foreach (var s in starters)
                {
                    if (!categories.Contains(s.category)) problems.Add(s.entryId + " 的类别「" + s.category + "」不在类别表里");
                    int n = s.synonyms != null ? s.synonyms.Length : 0;
                    if (n < 1 || n > 3) problems.Add(s.entryId + " 有 " + n + " 个同义问法");
                    if (config.Starter(s.entryId) != s) problems.Add("Starter(" + s.entryId + ") 找不到它");
                }
                var place = config.Place(id);
                if (place == null || place.docPrefixes == null || place.docPrefixes.Length == 0 || place.docPrefixes.Any(string.IsNullOrEmpty)) problems.Add(id + " 没有文档前缀");
            }
            if (config.Starter("nope") != null) problems.Add("Starter(nope) 应为 null");
            lines.Add(Line(problems.Count == 0, "研究配置 0.2：4 个地点、每站 3 条起始问题（类别不重复、都在类别表里、同义问法 1～3 个）、文档前缀不为空，Validate() 没有问题", problems));

            // 参数默认值、审核状态、SHA-256
            problems = new List<string>();
            var p0 = config.Data.parameters;
            if (p0 == null) problems.Add("没有 parameters");
            else
            {
                var expected = new Dictionary<string, double>
                {
                    { "starterDelaySeconds", 5 }, { "cardTimeoutSeconds", 10 }, { "panelCardTimeoutSeconds", 10 }, { "followupMinDelaySeconds", 1 },
                    { "silentRoundSeconds", 10 }, { "displayWaitSeconds", 0 }, { "followupTimeoutSeconds", 30 }, { "followupDialogTurns", 4 },
                    { "followupAnswerChars", 400 }, { "historyTurns", 3 }, { "historyAnswerChars", 300 }, { "duplicateThreshold", 0.75 },
                    { "minQuestionChars", 4 }, { "maxQuestionChars", 40 },
                };
                foreach (var pair in expected)
                {
                    var field = typeof(ResearchParameters).GetField(pair.Key);
                    if (field == null) { problems.Add("ResearchParameters 没有 " + pair.Key); continue; }
                    double actual = Convert.ToDouble(field.GetValue(p0));
                    if (Math.Abs(actual - pair.Value) > 1e-6) problems.Add(pair.Key + " = " + actual + "，应为 " + pair.Value);
                    double fresh = Convert.ToDouble(field.GetValue(new ResearchParameters()));
                    if (Math.Abs(fresh - pair.Value) > 1e-6) problems.Add(pair.Key + " 的代码默认值 = " + fresh + "，应为 " + pair.Value);
                }
            }
            if (config.Data.contentStatus == "草稿·待审核" && config.AllReviewed) problems.Add("内容是草稿，AllReviewed 却为 true");
            if (config.Data.configVersion != "0.2" || config.Data.contentVersion != "0.2-draft") problems.Add("版本 " + config.Data.configVersion + " / " + config.Data.contentVersion);
            string sha;
            using (var hasher = System.Security.Cryptography.SHA256.Create())
                sha = BitConverter.ToString(hasher.ComputeHash(asset.bytes)).Replace("-", "").ToLowerInvariant();
            if (config.Sha256 != sha) problems.Add("Sha256 = " + config.Sha256 + "，文件字节的 SHA-256 = " + sha);
            lines.Add(Line(problems.Count == 0, "研究配置 0.2：参数默认值与计划一致（配置和代码默认都是）、草稿不算已审核、SHA-256 按文件字节算", problems));

            // 练习点、文档归属
            problems = new List<string>();
            var practice = config.Data.practice;
            if (!config.IsPractice("practice") || config.IsPractice("seu_dlt_01")) problems.Add("IsPractice 判断不对");
            if (practice == null) problems.Add("没有 practice");
            else
            {
                if (config.StartersOf("practice").Count != 2) problems.Add("练习点有 " + config.StartersOf("practice").Count + " 条起始问题，应为 2");
                if (string.IsNullOrEmpty(practice.narrationText) || string.IsNullOrEmpty(practice.suggestedQuestion) || string.IsNullOrEmpty(practice.followupQuestion))
                    problems.Add("练习点缺讲解文字 / 建议问题 / 固定追问");
                if (practice.name != "练习点" || practice.qaLandmarkName != "东南大学") problems.Add("练习点名字 " + practice.name + " / 问答地标名 " + practice.qaLandmarkName);
            }
            if (config.PlaceName("practice") != "练习点") problems.Add("PlaceName(practice) = " + config.PlaceName("practice"));
            if (!config.DocBelongsTo("seu_dlt_01", "hall_01_history.md")) problems.Add("hall_01_history.md 应属于大礼堂");
            if (!config.DocBelongsTo("seu_dlt_01", "HALL_02_function.md")) problems.Add("前缀比较应忽略大小写");
            if (config.DocBelongsTo("seu_dlt_01", "mei_10_function.md")) problems.Add("mei_10_function.md 不该属于大礼堂");
            if (config.DocBelongsTo("seu_dlt_01", "") || config.DocBelongsTo("nope", "hall_01.md")) problems.Add("空文档名 / 不存在的地点应为 false");
            lines.Add(Line(problems.Count == 0, "研究配置 0.2：练习点 2 条起始问题和讲解、建议问题、固定追问都有；文档按前缀归属地点（忽略大小写）", problems));

            // 坏配置：每一种都要被 Validate 报出来
            problems = new List<string>();
            Func<Action<ResearchConfigData>, List<string>> broken = mutate =>
            {
                var copy = ResearchConfig.FromJson(asset.text);
                mutate(copy.Data);
                return copy.Validate();
            };
            Action<string, List<string>, string> expect = (name, found, keyword) =>
            {
                if (!found.Any(s => s.Contains(keyword))) problems.Add(name + "：Validate 没有报「" + keyword + "」（实际 " + string.Join("；", found) + "）");
            };
            expect("一站只有 2 条", broken(d => d.starters = d.starters.Where(e => e.entryId != "mei_li").ToArray()), "条起始问题");
            expect("同站类别重复", broken(d => d.starters.First(e => e.entryId == "dlt_build").category = "建筑风格"), "类别重复");
            expect("类别不在表里", broken(d => d.starters[0].category = "趣闻"), "不在类别表");
            expect("同义问法 0 个", broken(d => d.starters[0].synonyms = new string[0]), "同义问法");
            expect("entryId 重复", broken(d => d.starters[1].entryId = d.starters[0].entryId), "重复");
            expect("问句字数上下限颠倒", broken(d => d.parameters.maxQuestionChars = 2), "参数");
            expect("地点没有文档前缀", broken(d => d.places[0].docPrefixes = new string[0]), "文档前缀");
            expect("练习点没有讲解", broken(d => d.practice.narrationText = ""), "练习点");
            lines.Add(Line(problems.Count == 0, "研究配置 0.2：坏配置（少一条、类别重复、类别不在表里、没有同义问法、entryId 重复、参数不合法、没有文档前缀、练习点缺讲解）都被 Validate 报出", problems));

            // 缺字
            var texts = new List<string>(categories);
            foreach (var place in config.Data.places) texts.Add(place.name);
            foreach (var s in config.Data.starters) { texts.Add(s.category); texts.Add(s.question); texts.AddRange(s.synonyms ?? new string[0]); }
            if (practice != null)
            {
                texts.AddRange(new[] { practice.name, practice.narrationText, practice.suggestedQuestion, practice.followupQuestion });
                foreach (var s in practice.starters ?? new StarterDef[0]) { texts.Add(s.category); texts.Add(s.question); texts.AddRange(s.synonyms ?? new string[0]); }
            }
            var missing = MissingGlyphs(texts);
            lines.Add(Line(missing.Count == 0, "研究配置 0.2：地点名、类别、问句、同义问法、练习文字的字都在 Full 字体里", missing));
            return lines;
        }

        // ---------------------------------------------------------------- 任务 2：三组分组表

        /// <summary>10-16 的旧表（version 1，只有 A / C）的片段：仍能读，标为旧版。</summary>
        const string LegacyAllocationJson = "{\"version\":1,\"seed\":\"old\",\"blockSize\":4,\"codeWidth\":3,\"generated\":\"2026-10-16\",\"generator\":\"test\",\"entries\":["
            + "{\"code\":\"P001\",\"condition\":\"C\",\"block\":1,\"order\":1},{\"code\":\"P002\",\"condition\":\"C\",\"block\":1,\"order\":2},"
            + "{\"code\":\"P003\",\"condition\":\"A\",\"block\":1,\"order\":3},{\"code\":\"P004\",\"condition\":\"A\",\"block\":1,\"order\":4}]}";

        /// <summary>拼一张 version 3（固定分段）的小表：conditions 依次给 P001、P002…；extra 是额外追加的编号（条件 A）。</summary>
        internal static string FixedJson(int manualFrom, string conditions, string extra = null)
        {
            var rows = new List<string>();
            for (int i = 0; i < conditions.Length; i++)
                rows.Add("{\"code\":\"P" + (i + 1).ToString("D3") + "\",\"condition\":\"" + conditions[i] + "\",\"block\":" + (i + 1) + ",\"order\":1,\"pilot\":false}");
            if (extra != null) rows.Add("{\"code\":\"" + extra + "\",\"condition\":\"A\",\"block\":1,\"order\":2,\"pilot\":false}");
            return "{\"version\":3,\"seed\":\"\",\"groups\":\"ABC\",\"codeWidth\":3,\"manualFrom\":" + manualFrom + ",\"generated\":\"2026-10-31\",\"generator\":\"test\",\"entries\":["
                + string.Join(",", rows.ToArray()) + "]}";
        }

        /// <summary>拼一张 version 2 的表：blocks 每项是一个区组的条件串（例如 "ABC"），pilot 是预试区组（空串 = 没有）。</summary>
        static string AllocationJsonV2(string mix, string pilot, params string[] blocks)
        {
            var rows = new List<string>();
            int n = 1, block = 0;
            foreach (string b in blocks)
            {
                block++;
                for (int i = 0; i < b.Length; i++, n++)
                    rows.Add("{\"code\":\"P" + n.ToString("D3") + "\",\"condition\":\"" + b[i] + "\",\"block\":" + block + ",\"order\":" + (i + 1) + ",\"pilot\":false}");
            }
            if (!string.IsNullOrEmpty(pilot))
            {
                block++;
                for (int i = 0; i < pilot.Length; i++)
                    rows.Add("{\"code\":\"P" + (901 + i) + "\",\"condition\":\"" + pilot[i] + "\",\"block\":" + block + ",\"order\":" + (i + 1) + ",\"pilot\":true}");
            }
            return "{\"version\":2,\"seed\":\"t\",\"groups\":\"ABC\",\"blockSizes\":[3,6],\"pilotMix\":\"" + mix + "\",\"codeWidth\":3,\"generated\":\"2026-10-17\",\"generator\":\"test\",\"entries\":["
                + string.Join(",", rows.ToArray()) + "]}";
        }

        static List<string> AllocationRules()
        {
            var lines = new List<string>();
            var saved = ResearchAllocation.TestOverride;
            ResearchAllocation.TestOverride = null;
            ResearchAllocation.Reload();
            try
            {
                var problems = new List<string>();
                var table = ResearchAllocation.Load();
                if (table == null) problems.Add("读不到 Resources/Research/allocation.json");
                else
                {
                    problems.AddRange(table.Validate());
                    // 2026-10-31 用户决定：固定分段 P001～P016 A、P017～P032 B、P033～P048 C（version 3），P049 起手动选组
                    if (table.Version != 3 || !table.IsFixedRanges || table.IsLegacy || table.ManualFrom != 49) problems.Add("Version = " + table.Version + "，ManualFrom = " + table.ManualFrom);
                    string csvPath = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "ResearchTools/allocation.csv");
                    if (!System.IO.File.Exists(csvPath)) problems.Add("找不到 ResearchTools/allocation.csv");
                    else
                    {
                        var rows = System.IO.File.ReadAllLines(csvPath, System.Text.Encoding.UTF8).Skip(1).Where(l => l.Trim().Length > 0).ToList();
                        if (rows.Count != 48) problems.Add("CSV 有 " + rows.Count + " 行（应为 48）");
                        foreach (string row in rows)
                        {
                            var cells = row.Split(',');
                            var want = cells[1] == "A" ? TourMode.A : cells[1] == "B" ? TourMode.B : cells[1] == "C" ? TourMode.C : TourMode.None;
                            if (table.Lookup(cells[0]) != want) { problems.Add(cells[0] + "：表里 " + table.Lookup(cells[0]) + "，CSV " + cells[1]); break; }
                        }
                    }
                    foreach (string code in new[] { "P049", "P900", "P901", "P1", "" })
                        if (table.Lookup(code) != TourMode.None) problems.Add("表外编号 " + code + " 应为 None");
                    for (int n = 1; n <= 48; n++)
                    {
                        var want = n <= 16 ? TourMode.A : n <= 32 ? TourMode.B : TourMode.C;
                        if (table.Lookup("P" + n.ToString("D3")) != want) { problems.Add("P" + n.ToString("D3") + " = " + table.Lookup("P" + n.ToString("D3")) + "，应为 " + want); break; }
                    }
                    if (table.Count != 48 || table.Data.entries.Any(e => e.pilot)) problems.Add("表里 " + table.Count + " 个编号（应为 48、没有预试）");
                    foreach (string digits in new[] { "049", "050", "099", "100", "901" })
                        if (!table.IsManualCode(digits)) problems.Add("P" + digits + " 应能手动选组");
                    foreach (string digits in new[] { "001", "048", "49", "0049", "000", "" })
                        if (table.IsManualCode(digits)) problems.Add("P" + digits + " 不应能手动选组");
                }
                lines.Add(Line(problems.Count == 0, "分组表（固定分段，2026-10-31）：version 3、Validate 没有问题，P001～P016 A、P017～P032 B、P033～P048 C，与 allocation.csv 逐条一致；P049 起（P049、P100、P901）能手动选组，P49 / P0049 / 表内编号不能", problems));

                problems = new List<string>();
                Action<string, string, string> expect = (name, json, keyword) =>
                {
                    var found = ResearchAllocation.FromJson(json, null).Validate();
                    if (!found.Any(s => s.Contains(keyword))) problems.Add(name + "：没有报「" + keyword + "」（实际 " + string.Join("；", found.ToArray()) + "）");
                };
                var good = ResearchAllocation.FromJson(AllocationJsonV2("A2B2C4", "CABCACBC", "ABC", "CBACAB"), null);
                if (good.Validate().Count != 0) problems.Add("合格的小表报了问题：" + string.Join("；", good.Validate().ToArray()));
                if (good.Lookup("P002") != TourMode.B || good.Lookup("P901") != TourMode.C || good.Lookup("P902") != TourMode.A) problems.Add("合格小表的 Lookup 不对");
                expect("区组只有两组", AllocationJsonV2("A2B2C4", "", "AAB"), "不平衡");
                expect("区组 4 人", AllocationJsonV2("A2B2C4", "", "ABCA", "BC"), "3 或 6");
                expect("条件写成 D", AllocationJsonV2("A2B2C4", "", "ABD"), "条件");
                expect("预试数量与配比不符", AllocationJsonV2("A2B2C4", "AABBCCCA", "ABC"), "预试");
                lines.Add(Line(problems.Count == 0, "分组表（三组）：坏表（区组只有两组、区组 4 人、条件 D、预试与 A2B2C4 不符）都被 Validate 报出", problems));

                problems = new List<string>();
                var legacy = ResearchAllocation.FromJson(LegacyAllocationJson, null);
                if (!legacy.IsLegacy || legacy.Version != 1) problems.Add("旧表 IsLegacy = " + legacy.IsLegacy + "，Version = " + legacy.Version);
                if (legacy.Validate().Count != 0) problems.Add("旧表报了问题：" + string.Join("；", legacy.Validate().ToArray()));
                if (legacy.Lookup("P001") != TourMode.C || legacy.Lookup("P003") != TourMode.A) problems.Add("旧表 Lookup 不对");
                lines.Add(Line(problems.Count == 0, "分组表（三组）：10-16 的旧表（只有 A / C）仍能读，IsLegacy 为 true", problems));

                problems = new List<string>();
                expect("固定分段条件写成 D", FixedJson(49, "ABD"), "条件");
                expect("手动起点落在表内", FixedJson(3, "ABC"), "手动选组起点");
                expect("固定分段编号重复", FixedJson(49, "AB", "P001"), "重复");
                var fixedOk = ResearchAllocation.FromJson(FixedJson(49, "ABC"), null);
                if (fixedOk.Validate().Count != 0) problems.Add("合格的固定分段小表报了问题：" + string.Join("；", fixedOk.Validate().ToArray()));
                var noManual = ResearchAllocation.FromJson(FixedJson(0, "ABC"), null);
                if (noManual.ManualFrom != 0 || noManual.IsManualCode("049")) problems.Add("manualFrom = 0 时不应能手动选组");
                if (ResearchAllocation.FromJson(AllocationJsonV2("A2B2C4", "", "ABC"), null).IsManualCode("049")) problems.Add("version 2 的表不应能手动选组");
                lines.Add(Line(problems.Count == 0, "分组表（固定分段）：条件 D、手动起点落在表内、编号重复都被 Validate 报出；manualFrom = 0 或随机表都不能手动选组", problems));
            }
            finally
            {
                ResearchAllocation.TestOverride = saved;
            }
            return lines;
        }

        // ---------------------------------------------------------------- 任务 3：三组运行状态、A 组不显示问答、普通导览按 B

        static List<string> SessionRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var savedClock = ResearchClock.Current;
            var savedRoot = ResearchLog.RootOverride;
            ResearchLog.RootOverride = ResearchTestKit.TestLogRoot;
            ResearchClock.Current = new FakeClock { Now = 100 };
            try
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                // 真值表：QaEnabled、InvitationsEnabled、Logging、TourRulesActive
                var table = new[]
                {
                    new { mode = TourMode.A, qa = false, invite = false, log = true },
                    new { mode = TourMode.B, qa = false, invite = false, log = true }, // B 组详情资料卡（2026-10-28）：B 组没有问答
                    new { mode = TourMode.C, qa = true, invite = true, log = true },
                    new { mode = TourMode.Demo, qa = true, invite = false, log = false },
                };
                if (ResearchSession.QaEnabled || ResearchSession.InvitationsEnabled || ResearchSession.Logging || ResearchSession.TourRulesActive) problems.Add("没有会话时四个开关都应为 false");
                foreach (var row in table)
                    foreach (bool practice in new[] { false, true })
                    {
                        if (row.mode == TourMode.Demo && practice) continue;
                        int mark = ResearchLog.Mark;
                        var s = ResearchSession.Start(row.mode, row.mode == TourMode.Demo ? "" : "P001", new SessionOptions { Practice = practice, ExtraConsent = practice });
                        string label = row.mode + (practice ? "（练习）" : "");
                        if (ResearchSession.QaEnabled != row.qa || ResearchSession.InvitationsEnabled != row.invite || ResearchSession.Logging != row.log || !ResearchSession.TourRulesActive)
                            problems.Add(label + "：QaEnabled=" + ResearchSession.QaEnabled + " InvitationsEnabled=" + ResearchSession.InvitationsEnabled + " Logging=" + ResearchSession.Logging);
                        if (s.IsPractice != practice || s.ExtraConsent != practice) problems.Add(label + "：会话选项没记住");
                        string start = ResearchLog.Since(mark).FirstOrDefault(l => l.Contains("\"type\":\"session_start\"")) ?? "";
                        if (row.log && (!start.Contains("\"practice\":\"" + (practice ? "true" : "false") + "\"") || !start.Contains("\"extraConsent\":\"" + (practice ? "true" : "false") + "\"")))
                            problems.Add(label + "：session_start 缺 practice / extraConsent：" + start);
                        if (!row.log && start.Length > 0) problems.Add(label + "：不该写日志");
                        string snapshot = ResearchLog.SnapshotJson(s, null, null);
                        if (row.log && (!snapshot.Contains("\"practice\":" + (practice ? "true" : "false")) || !snapshot.Contains("\"extraConsent\":" + (practice ? "true" : "false")))) problems.Add(label + "：快照缺 practice / extraConsent");
                        if (row.log && !snapshot.Contains("\"followupAssistant\":{\"status\":\"")) problems.Add(label + "：快照缺 followupAssistant");
                        if (row.log)
                        {
                            // 还没查到时记 pending。Play Mode 里 AssistantSnapshot 在 OfflineForTests 时会在会话开始的同一帧写 offline_for_tests，所以先清掉再看默认值。
                            ResearchLog.SetFollowupSnapshot(null);
                            if (!ResearchLog.SnapshotJson(s, null, null).Contains("\"followupAssistant\":{\"status\":\"pending\"}")) problems.Add(label + "：还没查时 followupAssistant 应为 pending");
                        }
                        string dir = ResearchLog.SessionDirectory(s).Replace('\\', '/');
                        if (row.log && practice != dir.Contains("/practice/")) problems.Add(label + "：日志目录 " + dir);
                        s.End("test");
                    }
                var old = ResearchSession.Start(TourMode.B, "P002");
                if (old.IsPractice || old.ExtraConsent) problems.Add("旧的 Start(mode, code) 应等于不练习、不同意");
                old.End("test");
            }
            catch (Exception e)
            {
                problems.Add("异常：" + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                ResearchClock.Current = savedClock;
                ResearchLog.RootOverride = savedRoot;
            }
            lines.Add(Line(problems.Count == 0, "三组开关：A、B 没有问答（B 组 2026-10-28 起）、C 有问答和邀请、普通导览按 B 不记日志；练习和同意记进会话、session_start、快照，练习写到 practice/ 目录", problems));
            return lines;
        }

        /// <summary>导航栏每个按钮（Canvas/BottomNav 下的 Nav*）：名字 → (是否显示, anchoredPosition)，以及底板宽度。</summary>
        static Dictionary<string, KeyValuePair<bool, Vector2>> NavLayout(out float barWidth)
        {
            var result = new Dictionary<string, KeyValuePair<bool, Vector2>>();
            barWidth = 0f;
            var manager = PanelManager.Instance;
            if (manager == null) return result;
            barWidth = ((RectTransform)manager.transform).sizeDelta.x;
            foreach (Transform child in manager.transform)
                if (child.name.StartsWith("Nav"))
                    result[child.name] = new KeyValuePair<bool, Vector2>(child.gameObject.activeSelf, ((RectTransform)child).anchoredPosition);
            return result;
        }

        static IEnumerator RunGroups(List<string> report)
        {
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            float baseWidth;
            var baseline = NavLayout(out baseWidth);
            var problems = new List<string>();
            // 地标互动展品（2026-10-19）加了第 8 个按钮「互动」：原来 7 个、A 组 6 个、底板 1074。
            if (baseline.Count != 8) problems.Add("没有会话时导航栏应有 8 个按钮，实际 " + baseline.Count);

            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.A, "P001");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            float widthA;
            var a = NavLayout(out widthA);
            var visibleA = a.Where(x => x.Value.Key).OrderBy(x => x.Value.Value.x).ToList();
            if (a.ContainsKey("NavQA") && a["NavQA"].Key) problems.Add("A 组：NavQA 应隐藏");
            if (visibleA.Count != 7) problems.Add("A 组：应显示 7 个按钮，实际 " + visibleA.Count);
            for (int i = 1; i < visibleA.Count; i++)
                if (Mathf.Abs(visibleA[i].Value.Value.x - visibleA[i - 1].Value.Value.x - 176f) > 0.5f) { problems.Add("A 组：按钮间距不是 176"); break; }
            if (visibleA.Count == 7 && Mathf.Abs(visibleA[0].Value.Value.x + visibleA[6].Value.Value.x) > 0.5f) problems.Add("A 组：按钮没有居中");
            if (Mathf.Abs(widthA - 1250f) > 0.5f) problems.Add("A 组：底板宽 " + widthA + "，应为 1250");
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            if (PanelManager.Instance.Open(PanelManager.QaId) || PanelManager.Instance.IsOpen(PanelManager.QaId)) problems.Add("A 组：Open(qa) 应返回 false、面板不开");
            if (SupportController.Instance != null) problems.Add("A 组：不该有 SupportController");
            report.Add(Line(problems.Count == 0, "A 组：导航栏隐藏「问答」，其余 7 个按钮居中重排（间距 176、底板 1250），问答面板打不开", problems));
            TourEditorRegression.PanelShot("301_ABC_A组导航栏");
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);

            problems = new List<string>();
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            float widthB;
            var b = NavLayout(out widthB);
            // B 组详情资料卡（2026-10-28）：B 组没有问答，导航栏与 A 组完全一致（原来与没有会话时一致）
            foreach (var pair in a)
                if (!b.ContainsKey(pair.Key) || b[pair.Key].Key != pair.Value.Key || (b[pair.Key].Value - pair.Value.Value).sqrMagnitude > 0.01f) problems.Add("B 组：" + pair.Key + " 与 A 组不同");
            if (Mathf.Abs(widthB - widthA) > 0.5f) problems.Add("B 组：底板宽 " + widthB + "，应为 " + widthA);
            if (SupportController.Instance != null) problems.Add("B 组：不该有 SupportController"); // 问答面板打不开：详情卡「B 组没有问答」检查
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(3);
            // B 组详情资料卡（2026-10-28）：B 组现在也隐藏「问答」；没有会话时导航栏停用（开始页），Update 不跑，
            // 要到下一次会话导航栏重新启用时才复原——用一个普通导览会话看复原
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.Demo, "");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            float widthEnd;
            var end = NavLayout(out widthEnd);
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            foreach (var pair in baseline)
                if (!end.ContainsKey(pair.Key) || end[pair.Key].Key != pair.Value.Key || (end[pair.Key].Value - pair.Value.Value).sqrMagnitude > 0.01f) problems.Add("结束后：" + pair.Key + " 没复原");
            if (Mathf.Abs(widthEnd - baseWidth) > 0.5f) problems.Add("结束后：底板宽没复原");
            report.Add(Line(problems.Count == 0, "B 组：导航栏与 A 组相同（隐藏「问答」、7 个按钮）；结束后下一个普通导览会话的导航栏复原", problems));

            problems = new List<string>();
            int mark = ResearchLog.Mark;
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.Demo, "");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            if (!PanelManager.Instance.Open(PanelManager.QaId)) problems.Add("普通导览：问答应能打开");
            if (SupportController.Instance != null) problems.Add("普通导览：不该有 SupportController");
            if (ResearchLog.Mark != mark) problems.Add("普通导览写了日志");
            report.Add(Line(problems.Count == 0, "普通导览：有问答、没有提示支持、不记日志", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 4：开始页——三组、额外内容保存、追问助手检查

        /// <summary>回归用的三组小表：P001 A、P002 B、P003 C、P004 C、P005 B、P006 A；预试 P901 C、P902 A、P903 B …</summary>
        internal static ResearchAllocation TestTableV2()
        {
            return ResearchAllocation.FromJson(AllocationJsonV2("A2B2C4", "CABCACBC", "ABC", "CBACAB"), "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789");
        }

        internal static void ClickButton(Button button)
        {
            if (button == null) return;
            UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject, new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { pointerId = SRTP.Tour.UI.UIFeedback.RightPointerId }, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
        }

        internal static void TypeDigits(ResearchStartPanel panel, string digits)
        {
            ClickButton(panel.clearButton);
            foreach (char d in digits)
                ClickButton(panel.keyButtons.FirstOrDefault(b => b != null && b.GetComponentInChildren<TMP_Text>(true) != null && b.GetComponentInChildren<TMP_Text>(true).text == d.ToString()));
        }

        static Color DrawnColor(Button button)
        {
            var g = button != null ? button.targetGraphic : null;
            return g != null ? g.color * g.canvasRenderer.GetColor() : Color.clear;
        }

        static bool ColorIs(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.02f && Mathf.Abs(a.g - b.g) < 0.02f && Mathf.Abs(a.b - b.b) < 0.02f && Mathf.Abs(a.a - b.a) < 0.02f;
        }

        static List<string> StartPageRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var ok = UnityEngine.Networking.UnityWebRequest.Result.Success;
            var f = StartGuard.ClassifyFollowup(ok, 200, "{\"code\":0,\"data\":{\"total\":1,\"chats\":[{\"id\":\"f1\",\"name\":\"AR追问\"}]}}");
            if (f.State != FollowupState.Ready || f.LogValue != "ready") problems.Add("正常列表：" + f.State + " / " + f.LogValue);
            f = StartGuard.ClassifyFollowup(UnityEngine.Networking.UnityWebRequest.Result.ProtocolError, 401, "{\"code\":401,\"message\":\"Invalid access token\"}");
            if (f.State != FollowupState.BadKey || f.LogValue != "bad_key") problems.Add("401：" + f.State + " / " + f.LogValue);
            f = StartGuard.ClassifyFollowup(ok, 200, "{\"code\":0,\"data\":{\"total\":0,\"chats\":[]}}");
            if (f.State != FollowupState.NotFound || f.LogValue != "not_found") problems.Add("空列表：" + f.State + " / " + f.LogValue);
            f = StartGuard.ClassifyFollowup(UnityEngine.Networking.UnityWebRequest.Result.ConnectionError, 0, "");
            if (f.State != FollowupState.Offline || f.LogValue != "offline") problems.Add("连不上：" + f.State + " / " + f.LogValue);
            if (new FollowupStatus { State = FollowupState.NotSet }.LogValue != "unset" || new FollowupStatus { State = FollowupState.Checking }.LogValue != "checking") problems.Add("LogValue：unset / checking");
            lines.Add(Line(problems.Count == 0, "追问助手状态：chats 接口正常列表 = 就绪、401 = Key 不对、空列表 = 找不到、连不上 = 离线（只读，不调用大模型）", problems));

            problems = new List<string>();
            var table = TestTableV2();
            var online = new QaServerStatus { State = QaServerState.Online, Host = "h" };
            var ready = new FollowupStatus { State = FollowupState.Ready };
            var missing = new FollowupStatus { State = FollowupState.NotFound };
            var vc = StartGuard.Evaluate("003", table, null, online, missing);
            if (vc.Condition != TourMode.C || !vc.CanStart || !vc.NeedsConfirm || !vc.Warnings.Contains("followup_not_found") || !vc.Message.Contains("追问助手未就绪")) problems.Add("C + 助手找不到：" + vc.Condition + " " + vc.NeedsConfirm + " " + string.Join("+", vc.Warnings.ToArray()) + " " + vc.Message);
            var vb = StartGuard.Evaluate("002", table, null, online, missing);
            if (vb.Condition != TourMode.B || vb.NeedsConfirm || vb.Warnings.Count != 0 || !vb.Message.Contains("条件 B")) problems.Add("B 不受追问助手影响：" + vb.Condition + " " + vb.NeedsConfirm + " " + vb.Message);
            var va = StartGuard.Evaluate("001", table, null, online, missing);
            if (va.Condition != TourMode.A || va.NeedsConfirm) problems.Add("A：" + va.Condition + " " + va.NeedsConfirm);
            if (StartGuard.Evaluate("003", table, null, online, ready).NeedsConfirm) problems.Add("C + 助手就绪不该要确认");
            if (StartGuard.Evaluate("003", table, null, online, null).NeedsConfirm) problems.Add("不查追问助手（null）时不该要确认");
            var legacy = StartGuard.Evaluate("001", ResearchAllocation.FromJson(LegacyAllocationJson, null), null, online, ready);
            if (!legacy.CanStart || !legacy.NeedsConfirm || !legacy.Warnings.Contains("legacy_table") || !legacy.Message.Contains("旧版")) problems.Add("旧表：" + legacy.NeedsConfirm + " " + string.Join("+", legacy.Warnings.ToArray()) + " " + legacy.Message);
            if (legacy.Message.Split('\n').Length > 3 || vc.Message.Split('\n').Length > 3) problems.Add("提示超过 3 行");
            var fields = StartGuard.StartFields(vc, table, online, missing);
            int at = Array.IndexOf(fields, "followupAssistant");
            if (at < 0 || at + 1 >= fields.Length || fields[at + 1] != "not_found") problems.Add("session_start 没有 followupAssistant=not_found");
            lines.Add(Line(problems.Count == 0, "开始页判定：C 组且追问助手不是就绪 → 要再点一次（followup_*），B / A 不受影响；旧版分组表（只有 A/C）要再点一次（legacy_table）；session_start 记 followupAssistant", problems));

            problems = new List<string>();
            var fixedTable = ResearchAllocation.FromJson(FixedJson(49, "ABC"), "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210");
            var inTable = StartGuard.Evaluate("002", fixedTable, null, online, ready, TourMode.C);
            if (inTable.Condition != TourMode.B || !inTable.CanStart || inTable.ManualAllowed || inTable.Source != "range" || inTable.Message.Contains("区组") || !inTable.Message.Contains("不能手动改"))
                problems.Add("表内 P002（手动点了 C 也不变）：" + inTable.Condition + " manual=" + inTable.ManualAllowed + " " + inTable.Source + " 「" + inTable.Message + "」");
            var unpicked = StartGuard.Evaluate("049", fixedTable, null, online, ready, TourMode.None);
            if (unpicked.CanStart || !unpicked.ManualAllowed || unpicked.Condition != TourMode.None || !unpicked.Message.Contains(StartGuard.ManualPickLine) || unpicked.Tone == StartGuard.Tone.Error)
                problems.Add("P049 还没选：可以开始 " + unpicked.CanStart + " manual=" + unpicked.ManualAllowed + " 「" + unpicked.Message + "」");
            var pickedB = StartGuard.Evaluate("049", fixedTable, null, online, ready, TourMode.B);
            if (!pickedB.CanStart || pickedB.Condition != TourMode.B || pickedB.NeedsConfirm || pickedB.Source != "manual" || pickedB.Block != 0 || !pickedB.Message.Contains("手动选组：条件 B"))
                problems.Add("P049 选 B：" + pickedB.CanStart + " " + pickedB.Condition + " " + pickedB.Source + " 「" + pickedB.Message + "」");
            var pickedC = StartGuard.Evaluate("100", fixedTable, null, online, missing, TourMode.C);
            if (!pickedC.CanStart || !pickedC.NeedsConfirm || !pickedC.Warnings.Contains("followup_not_found")) problems.Add("P100 手动选 C、助手找不到时应要再点一次");
            var shortCode = StartGuard.Evaluate("49", fixedTable, null, online, ready, TourMode.A);
            if (shortCode.CanStart || shortCode.Tone != StartGuard.Tone.Error || !shortCode.Message.Contains("P049 起手动选组")) problems.Add("P49（位数不够）：可以开始 " + shortCode.CanStart + " 「" + shortCode.Message + "」");
            if (!StartGuard.Evaluate("", fixedTable, null, online, ready).Message.Contains("P049 起手动选组")) problems.Add("空编号的提示没写 P049 起手动选组");
            if (StartGuard.Evaluate("049", table, null, online, ready, TourMode.A).CanStart) problems.Add("随机表（version 2）上表外编号手动选了也不该能开始");
            var manualFields = StartGuard.StartFields(pickedB, fixedTable, online, ready);
            int src = Array.IndexOf(manualFields, "allocation");
            if (src < 0 || manualFields[src + 1] != "manual") problems.Add("手动选组的 session_start allocation 应为 manual");
            var rangeFields = StartGuard.StartFields(inTable, fixedTable, online, ready);
            src = Array.IndexOf(rangeFields, "allocation");
            if (src < 0 || rangeFields[src + 1] != "range") problems.Add("固定分段表内编号的 session_start allocation 应为 range");
            if (pickedB.Message.Split('\n').Length > 3 || unpicked.Message.Split('\n').Length > 3 || shortCode.Message.Split('\n').Length > 3) problems.Add("提示超过 3 行");
            lines.Add(Line(problems.Count == 0, "开始页判定（固定分段 + 手动选组，2026-10-31）：表内编号按表、手动点了也不变（allocation=range）；P049 起没选组不能开始、选了按所选开始（allocation=manual），C 组照样查追问助手；P49 位数不够不能开始", problems));
            var manualGlyphs = MissingGlyphs(new[] { pickedB.Message, unpicked.Message, shortCode.Message, inTable.Message });
            lines.Add(Line(manualGlyphs.Count == 0, "开始页判定（手动选组）：提示文字都在 Full 字体里", manualGlyphs));

            problems = new List<string>();
            var r = QAServerConfig.Resolve("http://h:1", 60, 0, QAPanelController.QaProtocol.Ragflow, "chat", "{\"followupChatId\":\" abc_123-x \"}");
            if (r.followupChatId != "abc_123-x" || !r.applied.Contains("followupChatId")) problems.Add("读不出 followupChatId：「" + r.followupChatId + "」");
            r = QAServerConfig.Resolve("http://h:1", 60, 0, QAPanelController.QaProtocol.Ragflow, "chat", "{\"followupChatId\":\"a b\"}");
            if (r.followupChatId != "" || !r.problems.Any(p => p.Contains("followupChatId"))) problems.Add("非法的 followupChatId 应报出并忽略");
            string merged = QAServerConfig.WithFollowupChatId("{\"qaApiUrl\":\"http://h:1\",\"chatId\":\"c1\",\"apiKey\":\"k-test\"}", "f9");
            var back = QAServerConfig.Resolve("", 60, 0, QAPanelController.QaProtocol.Legacy, "", merged);
            if (back.url != "http://h:1" || back.chatId != "c1" || back.apiKey != "k-test" || back.followupChatId != "f9") problems.Add("WithFollowupChatId 没保留其他项：" + merged.Replace("\n", " "));
            lines.Add(Line(problems.Count == 0, "qa_config.json：followupChatId 能读能写（只改这一项，其他原样保留），写错的报出并忽略", problems));

            var missingGlyphs = MissingGlyphs(new[] { "额外内容保存（按知情同意书）", "不同意", "同意", "条件 A", "条件 B", "条件 C", vc.Message, legacy.Message, "实验条件（按分组表自动选）" });
            lines.Add(Line(missingGlyphs.Count == 0, "开始页新增文字都在 Full 字体里", missingGlyphs));
            return lines;
        }

        static IEnumerator RunStartPageABC(List<string> report)
        {
            ResearchTestKit.ResetAll();
            // 用全新的日志目录：前面的例程用同样的编号开过会话，会被当成「本机已有同编号会话」而要求再点一次。
            ResearchLog.RootOverride = "Library/TourResearchTestStart/abc_" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
            ResearchAllocation.TestOverride = TestTableV2();
            ResearchStartPanel.FollowupStatusForTests = new FollowupStatus { State = FollowupState.Ready };
            var flow = ResearchFlow.Instance;
            var panel = flow != null ? flow.startPanel : null;
            if (panel == null || panel.conditionBButton == null || panel.consentNoButton == null || panel.consentYesButton == null)
            {
                report.Add(Line(false, "开始页（三组）", new[] { "缺少开始页 / 条件 B 按钮 / 同意按钮" }));
                ResearchAllocation.TestOverride = null;
                ResearchStartPanel.FollowupStatusForTests = null;
                yield break;
            }
            flow.ShowStartPage();
            yield return TourEditorRegression.Frames(2);
            var problems = new List<string>();
            foreach (var pair in new[] { new KeyValuePair<string, TourMode>("001", TourMode.A), new KeyValuePair<string, TourMode>("002", TourMode.B), new KeyValuePair<string, TourMode>("003", TourMode.C) })
            {
                TypeDigits(panel, pair.Key);
                yield return TourEditorRegression.Seconds(0.3);
                if (panel.Selected != pair.Value) problems.Add("P" + pair.Key + " 带出 " + panel.Selected + "，应为 " + pair.Value);
                var shown = new[] { panel.conditionAButton, panel.conditionBButton, panel.conditionCButton };
                for (int i = 0; i < 3; i++)
                {
                    bool selected = (i == 0 && pair.Value == TourMode.A) || (i == 1 && pair.Value == TourMode.B) || (i == 2 && pair.Value == TourMode.C);
                    if (shown[i].interactable) problems.Add("条件按钮能点");
                    var want = selected ? panel.theme.primaryButton.normal : panel.theme.secondaryButton.disabled;
                    if (!ColorIs(DrawnColor(shown[i]), want)) problems.Add("P" + pair.Key + "：第 " + (i + 1) + " 个条件按钮颜色不对");
                }
            }
            report.Add(Line(problems.Count == 0, "开始页：P001 / P002 / P003 按分组表带出 A / B / C，三个条件按钮只显示、只有带出的那个是主色", problems));

            problems = new List<string>();
            TypeDigits(panel, "002");
            yield return TourEditorRegression.Seconds(0.3);
            if (panel.ExtraConsent) problems.Add("默认应为不同意");
            if (!ColorIs(DrawnColor(panel.consentNoButton), panel.theme.primaryButton.normal)) problems.Add("默认时「不同意」应是主色");
            ClickButton(panel.consentYesButton);
            yield return TourEditorRegression.Seconds(0.3);
            if (!panel.ExtraConsent || !ColorIs(DrawnColor(panel.consentYesButton), panel.theme.primaryButton.normal)) problems.Add("点「同意」后没变");
            TourEditorRegression.PanelShot("300_ABC_开始页_同意");
            report.AddRange(TourEditorRegression.CheckButtons("ABC 开始页", panel.transform));
            ClickButton(panel.keyButtons[5]);
            yield return TourEditorRegression.Frames(2);
            if (panel.ExtraConsent) problems.Add("改了编号后同意应复位为不同意");
            TypeDigits(panel, "002");
            ClickButton(panel.consentYesButton);
            yield return TourEditorRegression.Frames(2);
            int mark = ResearchLog.Mark;
            ClickButton(panel.startButton);
            yield return TourEditorRegression.Frames(3);
            var session = ResearchSession.Current;
            if (session == null || session.Condition != TourMode.B || !session.ExtraConsent) problems.Add("开始后会话：" + (session == null ? "没有" : session.Condition + " consent=" + session.ExtraConsent));
            string start = ResearchLog.Since(mark).FirstOrDefault(l => l.Contains("\"type\":\"session_start\"")) ?? "";
            if (!start.Contains("\"extraConsent\":\"true\"") || !start.Contains("\"followupAssistant\":\"ready\"")) problems.Add("session_start：" + start);
            flow.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            if (panel.ExtraConsent) problems.Add("结束后回到开始页，同意没复位（Review Focus 5）");
            report.Add(Line(problems.Count == 0, "开始页：额外内容保存默认不同意，选同意后开始会话记 extraConsent=true；改编号或下一位参与者都复位为不同意", problems));

            problems = new List<string>();
            ResearchStartPanel.FollowupStatusForTests = new FollowupStatus { State = FollowupState.NotFound };
            flow.ShowStartPage();
            yield return TourEditorRegression.Frames(2);
            TypeDigits(panel, "003");
            yield return TourEditorRegression.Frames(2);
            ClickButton(panel.startButton);
            yield return TourEditorRegression.Frames(2);
            if (ResearchSession.Current != null || !panel.Confirming) problems.Add("C 组追问助手找不到时第一次点应只进入确认");
            mark = ResearchLog.Mark;
            ClickButton(panel.startButton);
            yield return TourEditorRegression.Frames(3);
            if (ResearchSession.Current == null || ResearchSession.Current.Condition != TourMode.C) problems.Add("确认后应开始 C 组会话");
            start = ResearchLog.Since(mark).FirstOrDefault(l => l.Contains("\"type\":\"session_start\"")) ?? "";
            if (!start.Contains("followup_not_found") || !start.Contains("\"followupAssistant\":\"not_found\"")) problems.Add("session_start：" + start);
            report.Add(Line(problems.Count == 0, "开始页：C 组追问助手未就绪时要再点一次才开始，session_start 记 followupAssistant 和 warnings", problems));

            // 固定分段 + 手动选组（2026-10-31）：表内编号按钮不能点；P049 起三个按钮能点、不预选，点了才能开始
            problems = new List<string>();
            if (ResearchSession.Current != null) flow.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            ResearchAllocation.TestOverride = ResearchAllocation.FromJson(FixedJson(49, "ABC"), "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210");
            ResearchStartPanel.FollowupStatusForTests = new FollowupStatus { State = FollowupState.Ready };
            flow.ShowStartPage();
            yield return TourEditorRegression.Frames(2);
            var conditionButtons = new[] { panel.conditionAButton, panel.conditionBButton, panel.conditionCButton };
            TypeDigits(panel, "002");
            yield return TourEditorRegression.Seconds(0.3);
            ClickButton(panel.conditionCButton);
            yield return TourEditorRegression.Frames(2);
            if (panel.Selected != TourMode.B || conditionButtons.Any(b => b.interactable)) problems.Add("表内 P002：带出 " + panel.Selected + "，按钮能点 " + conditionButtons.Count(b => b.interactable));
            TypeDigits(panel, "049");
            yield return TourEditorRegression.Seconds(0.3);
            if (panel.Selected != TourMode.None || panel.startButton.interactable || panel.practiceButton.interactable) problems.Add("P049 没选组时：带出 " + panel.Selected + "，开始能点 " + panel.startButton.interactable);
            if (!conditionButtons.All(b => b.interactable)) problems.Add("P049 的条件按钮不能点");
            if (conditionButtons.Any(b => ColorIs(DrawnColor(b), panel.theme.primaryButton.normal))) problems.Add("P049 没选组时有按钮是主色（不该预选）");
            if (!panel.checkText.text.Contains(StartGuard.ManualPickLine)) problems.Add("P049 的提示「" + panel.checkText.text + "」");
            TourEditorRegression.PanelShot("301_ABC_开始页_手动选组_未选");
            ClickButton(panel.conditionBButton);
            yield return TourEditorRegression.Seconds(0.3);
            if (panel.Selected != TourMode.B || !panel.startButton.interactable) problems.Add("点 B 后：带出 " + panel.Selected + "，开始能点 " + panel.startButton.interactable);
            if (!ColorIs(DrawnColor(panel.conditionBButton), panel.theme.primaryButton.normal) || ColorIs(DrawnColor(panel.conditionAButton), panel.theme.primaryButton.normal)) problems.Add("点 B 后只有 B 应是主色");
            TourEditorRegression.PanelShot("302_ABC_开始页_手动选组_B");
            report.AddRange(TourEditorRegression.CheckButtons("ABC 开始页手动选组", panel.transform));
            ClickButton(panel.keyButtons[0]);
            yield return TourEditorRegression.Frames(2);
            if (panel.ManualPick != TourMode.None) problems.Add("改编号后手动选择没清掉");
            TypeDigits(panel, "049");
            ClickButton(panel.conditionCButton);
            yield return TourEditorRegression.Frames(2);
            mark = ResearchLog.Mark;
            ClickButton(panel.startButton);
            yield return TourEditorRegression.Frames(3);
            session = ResearchSession.Current;
            if (session == null || session.Condition != TourMode.C || session.ParticipantCode != "P049") problems.Add("开始后会话：" + (session == null ? "没有" : session.ParticipantCode + " " + session.Condition));
            start = ResearchLog.Since(mark).FirstOrDefault(l => l.Contains("\"type\":\"session_start\"")) ?? "";
            if (!start.Contains("\"allocation\":\"manual\"") || !start.Contains("\"allocationBlock\":\"0\"")) problems.Add("session_start：" + start);
            flow.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            if (panel.ManualPick != TourMode.None || panel.Selected != TourMode.None) problems.Add("下一位参与者的开始页还留着手动选择 " + panel.ManualPick);
            report.Add(Line(problems.Count == 0, "开始页（固定分段 + 手动选组）：表内编号按表、按钮不能点；P049 起三个按钮能点、不预选、没选不能开始；选 C 后开始 C 组会话、session_start 记 allocation=manual；改编号和下一位都清掉选择", problems));
            ResearchAllocation.TestOverride = null;
            ResearchStartPanel.FollowupStatusForTests = null;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 5：去掉话题目录（B、C 都没有，方案 Q2）

        static IEnumerator RunNoCatalog(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.5);
            var problems = new List<string>();
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            foreach (var t in canvas.GetComponentsInChildren<Transform>(true))
                if (t.name == "QATopicsButton" || t.name == "QACatalog") problems.Add("场景里还有 " + t.name);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            Func<string> texts = () => string.Join("|", view.GetComponentsInChildren<TMP_Text>(false).Where(x => x.gameObject.activeInHierarchy).Select(x => x.text).ToArray());
            if (texts().Contains("看看话题")) problems.Add("默认页出现「看看话题」");
            TourEditorRegression.PanelShot("303_ABC_问答默认页");
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            bool mock = qa.useMockResponse;
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            qa.questionInput.text = "大礼堂是什么时候建的";
            qa.SendQuestion();
            yield return TourEditorRegression.Seconds(1.0);
            if (texts().Contains("看看话题")) problems.Add("回答页出现「看看话题」");
            qa.Cancel("test");
            qa.useMockResponse = mock;
            report.Add(Line(problems.Count == 0, "问答面板（B 组）：场景里没有话题按钮和目录视图，默认页、回答页都没有「看看话题」", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 6：纯规则（SupportRules、FollowupProtocol、DialogRules）

        static DialogTurn Turn(PlaceState state, string question, string outcome, string answer, int presented, params string[] docs)
        {
            var t = state.AddTurn(state.Turns.Count + 1, "free", question, "", "");
            t.Outcome = outcome;
            t.Answer = answer ?? "";
            t.PresentedChars = presented;
            t.SourceDocs = docs;
            return t;
        }

        static RagflowProtocol.Source[] FixtureSources(string fixture, out string content)
        {
            string path = "Assets/Editor/Tour/Fixtures/" + fixture;
            string body = System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8);
            var parsed = RagflowProtocol.Parse(body, 200);
            content = parsed.rawAnswer;
            return parsed.sources;
        }

        static List<string> RuleChecks()
        {
            var lines = new List<string>();
            var config = ResearchConfig.Load();
            var p = config != null ? config.Data.parameters : new ResearchParameters();

            // 主要原因：方案 §9.2 的固定顺序
            var problems = new List<string>();
            if (SupportRules.MainReason(new[] { "global_quiet", "channel_tts" }) != "channel_tts") problems.Add("安静 + 朗读 → " + SupportRules.MainReason(new[] { "global_quiet", "channel_tts" }));
            if (SupportRules.MainReason(new[] { "stale", "no_new_content" }) != "no_new_content") problems.Add("过期 + 无新内容 → " + SupportRules.MainReason(new[] { "stale", "no_new_content" }));
            if (SupportRules.MainReason(new[] { "channel_panel", "channel_tts" }) != "channel_panel") problems.Add("同类取最先出现的");
            if (SupportRules.MainReason(new string[0]) != "") problems.Add("没有原因应为空串");
            var categoryOf = new Dictionary<string, string>
            {
                { SupportRules.RequestFailed, "准备失败" }, { SupportRules.ParseError, "准备失败" }, { SupportRules.SourceCheckFailed, "准备失败" }, { SupportRules.IdentityCheckFailed, "准备失败" },
                { SupportRules.NoNewContent, "无新内容" }, { SupportRules.DuplicateRisk, "重复风险" },
                { SupportRules.ChannelPanel, "正在输入或播放" }, { SupportRules.ChannelNarration, "正在输入或播放" }, { SupportRules.ChannelTts, "正在输入或播放" }, { SupportRules.ChannelVoice, "正在输入或播放" },
                { SupportRules.ChannelSending, "正在输入或播放" }, { SupportRules.ChannelTyping, "正在输入或播放" }, { SupportRules.ChannelPrompt, "正在输入或播放" }, { SupportRules.ChannelCard, "正在输入或播放" },
                { SupportRules.SitePaused, "暂停或安静" }, { SupportRules.GlobalQuiet, "暂停或安静" },
                { SupportRules.Stale, "切站" }, { SupportRules.ContextInvalid, "切站" }, { SupportRules.Left, "切站" }, { SupportRules.Stopped, "切站" },
                { SupportRules.CardNotVisible, "显示故障" }, { SupportRules.NotInteractive, "显示故障" }, { "something_else", "显示故障" },
            };
            foreach (var pair in categoryOf)
                if (SupportRules.CategoryOf(pair.Key) != pair.Value) problems.Add(pair.Key + " 的类别是 " + SupportRules.CategoryOf(pair.Key) + "，应为 " + pair.Value);
            if (!SupportRules.MainOrder.SequenceEqual(new[] { "准备失败", "无新内容", "重复风险", "正在输入或播放", "暂停或安静", "切站", "显示故障" })) problems.Add("MainOrder 顺序不对");
            lines.Add(Line(problems.Count == 0, "纯规则：未显示的细分原因按方案 §9.2 归类，主要原因按固定顺序取（同类取最先出现的）", problems));

            // 明显重复
            problems = new List<string>();
            double th = p.duplicateThreshold;
            if (!SupportRules.IsDuplicate("大礼堂是谁设计的？", new[] { "请问大礼堂是谁设计的" }, th)) problems.Add("「请问」+ 去标点后相同，应判重");
            if (SupportRules.IsDuplicate("大礼堂的穹顶有什么特点", new[] { "为什么采用这种风格" }, th)) problems.Add("同主题不同问题不该判重");
            // 新稿把「谁设计这座楼」与「设计者是谁」当作同一问题的改写；程序只挡明显改写，这一对交给模型和人工核查。
            if (SupportRules.IsDuplicate("谁设计这座楼？", new[] { "设计者是谁" }, th)) problems.Add("「谁设计这座楼」与「设计者是谁」按字面不该判重（留给模型）");
            if (SupportRules.IsDuplicate("", new[] { "" }, th) || SupportRules.IsDuplicate("大礼堂", new string[0], th)) problems.Add("空串、空列表不该判重");
            if (SupportRules.Normalize(" 请问，大礼堂 是谁设计的？ ") != "大礼堂是谁设计的") problems.Add("Normalize = " + SupportRules.Normalize(" 请问，大礼堂 是谁设计的？ "));
            if (Math.Abs(SupportRules.Dice("大礼堂", "大礼堂") - 1.0) > 1e-9 || SupportRules.Dice("大", "小") != 0.0 || Math.Abs(SupportRules.Dice("大", "大") - 1.0) > 1e-9) problems.Add("Dice 的边界不对");
            lines.Add(Line(problems.Count == 0, "纯规则：明显重复（归一化 + 字二元组 Dice ≥ 0.75）挡住加「请问」、去标点的改写，不挡同主题的不同问题", problems));

            // 起始问题：同义匹配、筛选、路径
            problems = new List<string>();
            if (config == null) problems.Add("没有研究配置");
            else
            {
                var dlt = config.StartersOf("seu_dlt_01");
                if (SupportRules.MatchStarter("大礼堂的穹顶和柱子有什么特点？", dlt, th) != "dlt_dome") problems.Add("同义问法没命中 dlt_dome");
                if (SupportRules.MatchStarter("大礼堂的铜质穹顶、爱奥尼柱和山花各有什么特点", dlt, th) != "dlt_dome") problems.Add("原问句（去问号）没命中 dlt_dome");
                if (SupportRules.MatchStarter("梅庵现在开放吗", dlt, th) != "") problems.Add("无关问题不该命中");
                var state = new PlaceState("seu_dlt_01");
                if (SupportRules.EligibleStarters(config, state, "seu_dlt_01").Count != 3) problems.Add("一开始应有 3 条可用");
                state.Add(state.StarterAsked, "dlt_dome");
                state.Add(state.StarterExpanded, "dlt_build");
                state.Add(state.StarterSkipped, "dlt_events");
                if (SupportRules.EligibleStarters(config, state, "seu_dlt_01").Count != 0) problems.Add("已问、已展开、已跳过各去掉一条后应剩 0");
                var order = new PlaceState("seu_dlt_01");
                order.Add(order.StarterSkipped, "dlt_build");
                var left = SupportRules.EligibleStarters(config, order, "seu_dlt_01").Select(s => s.entryId).ToArray();
                if (!left.SequenceEqual(new[] { "dlt_dome", "dlt_events" })) problems.Add("剩下的应保持配置顺序：" + string.Join(",", left));
                if (SupportRules.EligibleStarters(config, new PlaceState("practice"), "practice").Count != 2) problems.Add("练习点应有 2 条可用");
                var branch = new PlaceState("seu_dlt_01");
                if (SupportRules.Branch(branch) != "starter") problems.Add("0 轮应走起始问题");
                Turn(branch, "q1", "failed", "", 0);
                if (SupportRules.Branch(branch) != "followup") problems.Add("1 轮失败也算已问，应走追问");
            }
            lines.Add(Line(problems.Count == 0, "纯规则：同义问法命中起始问题；起始问题去掉已问 / 已展开 / 已跳过并保持顺序；本站还没提问走起始问题，失败的提问也算已问", problems));

            // 带上下文提问的 messages
            problems = new List<string>();
            var dialog = new PlaceState("seu_dlt_01");
            string longAnswer = new string('答', 500);
            Turn(dialog, "第一问", "answered", "回答一", 3);
            Turn(dialog, "第二问", "failed", "", 0);
            Turn(dialog, "第三问", "answered", "回答三没呈现", 0);
            Turn(dialog, "第四问", "answered", longAnswer, 500);
            Turn(dialog, "第五问", "answered", "回答五很长只呈现了一半", 5);
            var history = DialogRules.History(dialog.Turns, "大礼堂", 3, 300);
            if (history.Count != 6) problems.Add("应取最近 3 轮成功且已呈现的（6 条），实际 " + history.Count);
            else
            {
                if (history[0].Key != "user" || history[0].Value != RagflowProtocol.Question("大礼堂", "第一问")) problems.Add("第 1 条：" + history[0].Key + " " + history[0].Value);
                if (history[1].Value != "回答一") problems.Add("assistant 应为已呈现部分：" + history[1].Value);
                if (history[3].Value.Length != 300) problems.Add("assistant 应截到 300 字：" + history[3].Value.Length);
                if (history[5].Value != "回答五很长") problems.Add("只带已呈现的 5 字：" + history[5].Value);
                if (history.Any(h => h.Value.Contains("第二问") || h.Value.Contains("第三问"))) problems.Add("失败或没呈现的轮不该带");
            }
            var messages = new List<KeyValuePair<string, string>>(history);
            messages.Add(new KeyValuePair<string, string>("user", RagflowProtocol.Question("大礼堂", "第六问")));
            string json = RagflowProtocol.RequestJson(messages);
            if (System.Text.RegularExpressions.Regex.Matches(json, "\"role\"").Count != 7 || !json.Contains("\"stream\":false") || !json.Contains("\"reference\":true")) problems.Add("请求体：" + json.Substring(0, Math.Min(200, json.Length)));
            bool threw = false;
            try { RagflowProtocol.RequestJson(history); }
            catch (ArgumentException) { threw = true; }
            if (!threw) problems.Add("最后一条是 assistant 时应抛 ArgumentException");
            if (DialogRules.History(dialog.Turns, "大礼堂", 0, 300).Count != 0) problems.Add("maxTurns = 0 应不带历史");
            lines.Add(Line(problems.Count == 0, "纯规则：带上下文提问只带最近 3 轮成功且已呈现的对话，回答截到 300 字；请求体 7 条 messages、最后一条必须是游客的问题", problems));

            // 追问返回的解析（Review Focus 2）
            problems = new List<string>();
            string okContent, messyContent, noneContent;
            var okSources = FixtureSources("followup_ok.json", out okContent);
            FixtureSources("followup_messy.json", out messyContent);
            FixtureSources("followup_none.json", out noneContent);
            string okJson = "{\"status\":\"ok\",\"question\":\"大礼堂的穹顶为什么用铜来做\",\"continues\":\"T1\",\"newPoints\":[\"穹顶材料的选择原因\"],\"sources\":[1,3]}";
            var variants = new Dictionary<string, string>
            {
                { "fixture ok", okContent },
                { "fixture messy（think + 说明文字 + 代码块 + [ID:n] + 字符串编号）", messyContent },
                { "前后有说明文字", "好的，结果如下：" + okJson + "\n希望有帮助。" },
                { "```json 包裹", "```json\n" + okJson + "\n```" },
                { "字符串里有 [ID:2]", okJson.Replace("用铜来做", "用铜来做[ID:2]") },
                { "sources 写成字符串", okJson.Replace("[1,3]", "[\"1\",\"ID:3\"]") },
                { "带 think", "<think>先想一想 {\"status\":\"none\"}</think>" + okJson },
            };
            foreach (var v in variants)
            {
                FollowupProtocol.Result r;
                string error;
                if (!FollowupProtocol.TryParse(v.Value, out r, out error)) { problems.Add(v.Key + "：解析失败 " + error); continue; }
                if (r.Status != "ok" || r.Question != "大礼堂的穹顶为什么用铜来做" || r.Sources == null || !r.Sources.SequenceEqual(new[] { 1, 3 }) || r.Continues != "T1")
                    problems.Add(v.Key + "：status=" + r.Status + " question=" + r.Question + " sources=" + (r.Sources != null ? string.Join(",", r.Sources.Select(x => x.ToString()).ToArray()) : "null"));
            }
            FollowupProtocol.Result bad;
            string badError;
            if (FollowupProtocol.TryParse("{\"status\":\"ok\",\"question\":\"大礼堂", out bad, out badError) || string.IsNullOrEmpty(badError)) problems.Add("截断的 JSON 应解析失败并给出原因");
            if (FollowupProtocol.TryParse("", out bad, out badError)) problems.Add("空内容应解析失败");
            FollowupProtocol.Result none;
            if (!FollowupProtocol.TryParse(noneContent, out none, out badError) || none.Status != "none" || none.Reason != "资料不足") problems.Add("none 样例：" + badError);
            if (okSources.Length != 4) problems.Add("ok 样例应有 4 条 reference，实际 " + okSources.Length);
            lines.Add(Line(problems.Count == 0, "纯规则：追问返回宽松解析（说明文字、```json、[ID:n]、字符串编号、<think> 都能处理），截断或空内容明确失败", problems));

            // 追问核对（方案 §6.3.4）
            problems = new List<string>();
            if (config != null)
            {
                var place = new PlaceState("seu_dlt_01");
                Turn(place, "大礼堂是谁设计的", "answered", "（测试回答）", 6, "hall_01_history.md");
                Func<string, FollowupProtocol.Result> parse = text => { FollowupProtocol.Result r; string e; FollowupProtocol.TryParse(text, out r, out e); return r; };
                var empty = new string[0];
                var good = FollowupProtocol.Verify(parse(okJson), okSources, config, "seu_dlt_01", place.Turns, empty, p);
                if (!good.Qualified || good.Question != "大礼堂的穹顶为什么用铜来做？" || !good.SourceDocs.SequenceEqual(new[] { "hall_02_function.md", "hall_03_dome.md" }))
                    problems.Add("正常应合格、补全角问号、SourceDocs 为文档名：" + good.Reason + " " + good.Question + " " + string.Join(",", good.SourceDocs ?? empty));
                Action<string, string, FollowupProtocol.Verdict> expect = (name, reason, v) => { if (v.Qualified || v.Reason != reason) problems.Add(name + "：Qualified=" + v.Qualified + " Reason=" + v.Reason); };
                expect("none 资料不足", SupportRules.NoNewContent, FollowupProtocol.Verify(parse("{\"status\":\"none\",\"reason\":\"资料不足\"}"), okSources, config, "seu_dlt_01", place.Turns, empty, p));
                expect("none 无相关新内容", SupportRules.NoNewContent, FollowupProtocol.Verify(parse("{\"status\":\"none\",\"reason\":\"无相关新内容\"}"), okSources, config, "seu_dlt_01", place.Turns, empty, p));
                expect("none 无法排除重复", SupportRules.DuplicateRisk, FollowupProtocol.Verify(parse("{\"status\":\"none\",\"reason\":\"无法排除重复\"}"), okSources, config, "seu_dlt_01", place.Turns, empty, p));
                expect("来源是梅庵的文档", SupportRules.SourceCheckFailed, FollowupProtocol.Verify(parse(okJson.Replace("[1,3]", "[2]")), okSources, config, "seu_dlt_01", place.Turns, empty, p));
                expect("没有来源", SupportRules.SourceCheckFailed, FollowupProtocol.Verify(parse(okJson.Replace("[1,3]", "[]")), okSources, config, "seu_dlt_01", place.Turns, empty, p));
                expect("接续 T9", SupportRules.IdentityCheckFailed, FollowupProtocol.Verify(parse(okJson.Replace("\"T1\"", "\"T9\"")), okSources, config, "seu_dlt_01", place.Turns, empty, p));
                expect("与已跳过问题重复", SupportRules.DuplicateRisk, FollowupProtocol.Verify(parse(okJson), okSources, config, "seu_dlt_01", place.Turns, new[] { "请问大礼堂的穹顶为什么用铜来做？" }, p));
                expect("问句 2 字", SupportRules.ParseError, FollowupProtocol.Verify(parse(okJson.Replace("大礼堂的穹顶为什么用铜来做", "为何")), okSources, config, "seu_dlt_01", place.Turns, empty, p));
                expect("问句 45 字", SupportRules.ParseError, FollowupProtocol.Verify(parse(okJson.Replace("大礼堂的穹顶为什么用铜来做", new string('问', 45))), okSources, config, "seu_dlt_01", place.Turns, empty, p));
                var oneBased = FollowupProtocol.Verify(parse(okJson.Replace("[1,3]", "[4]")), okSources, config, "seu_dlt_01", place.Turns, empty, p);
                if (!oneBased.Qualified || !oneBased.Reason.Contains("index_base_1") || !oneBased.SourceDocs.SequenceEqual(new[] { "hall_03_dome.md" })) problems.Add("全部越界时按 1 起再试：" + oneBased.Reason);
            }
            lines.Add(Line(problems.Count == 0, "纯规则：追问核对——none 按原因归类、来源必须属于本站、接续必须是已有轮次、与已跳过问题重复算重复风险、问句 4～40 字，通过时补「？」", problems));

            // 追问请求的用户消息
            problems = new List<string>();
            var input = new FollowupProtocol.Input
            {
                PlaceId = "seu_dlt_01", LandmarkName = "大礼堂", NarrationHeard = "（测试讲解）",
                Turns = new List<DialogTurn>(), Asked = new[] { "大礼堂是谁设计的" }, SkippedQuestions = new[] { "大礼堂有多大？" }, ShownNotAccepted = new string[0],
            };
            var msgPlace = new PlaceState("seu_dlt_01");
            Turn(msgPlace, "大礼堂是谁设计的", "answered", "已呈现部分未呈现部分", 5, "hall_01_history.md");
            Turn(msgPlace, "第二问", "answered", "回答二", 3);
            input.Turns = msgPlace.Turns;
            string message = FollowupProtocol.BuildUserMessage(input, 4, 400);
            foreach (string key in new[] { "当前地标：大礼堂（seu_dlt_01）", "固定讲解（已播放部分）：（测试讲解）", "[T1] 游客问：大礼堂是谁设计的", "已呈现的回答：已呈现部分", "已跳过的推荐问题：大礼堂有多大？", "请按系统提示只输出 JSON。" })
                if (!message.Contains(key)) problems.Add("消息里缺「" + key + "」");
            if (message.Contains("未呈现部分")) problems.Add("消息里不该有未呈现的回答");
            if (!message.TrimEnd().EndsWith("请按系统提示只输出 JSON。")) problems.Add("最后一行应为「请按系统提示只输出 JSON。」");
            string recent = FollowupProtocol.BuildUserMessage(input, 1, 400);
            if (recent.Contains("[T1]") || !recent.Contains("[T2]")) problems.Add("maxTurns = 1 时只留最近一轮");
            lines.Add(Line(problems.Count == 0, "纯规则：追问请求的用户消息含地标、已播放讲解、编号对话（只含已呈现的回答）、已问和已跳过的问题，轮数超出时只留最近的", problems));
            return lines;
        }

        // ---------------------------------------------------------------- 任务 7：本站对话记录、已呈现字数、本轮结束

        /// <summary>模拟回答会把问句原样带回来：问一个长问题就能得到分页的回答（测试文字，不是史实）。</summary>
        const string LongQuestion = "这是一段测试用的长问题，用来让模拟回答足够长、需要翻页显示。它不包含任何史实，只是重复的测试文字。"
            + "第二句测试文字，继续加长回答的长度，好让回答分成至少两页。第三句测试文字，再加长一点。第四句测试文字，仍然是为了分页。"
            + "第五句测试文字。第六句测试文字。第七句测试文字。第八句测试文字。第九句测试文字。第十句测试文字。";

        sealed class TtsSpeed : IDisposable
        {
            readonly float saved;
            readonly bool savedFails;
            public TtsSpeed(float secondsPerChar, bool fails)
            {
                var sim = QAAnswerSpeech.Simulation;
                saved = sim != null ? sim.secondsPerChar : 0f;
                savedFails = sim != null && sim.loadFails;
                if (sim != null) { sim.secondsPerChar = secondsPerChar; sim.loadFails = fails; }
            }
            public void Dispose()
            {
                var sim = QAAnswerSpeech.Simulation;
                if (sim != null) { sim.secondsPerChar = saved; sim.loadFails = savedFails; }
            }
        }

        static int RoundEnds(int mark, int requestId, string reason)
        {
            int n = 0;
            foreach (string line in ResearchLog.Since(mark))
                if (line.Contains("\"type\":\"round_end\"") && line.Contains("\"requestId\":\"" + requestId + "\"") && (reason == null || line.Contains("\"reason\":\"" + reason + "\""))) n++;
            return n;
        }

        static IEnumerator RunDialogPresented(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchTestKit.StartQaSession("P002"); // B 组详情资料卡（2026-10-28）：原来用 B 组测问答，B 组已没有问答，改用「C 组 + 不开提问支持」
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var shared = SharedQaService.Instance;
            var speech = view != null ? view.speech : null;
            if (qa == null || view == null || shared == null || speech == null || QAAnswerSpeech.Simulation == null)
            {
                report.Add(Line(false, "对话记录与已呈现", new[] { "缺少问答 / 面板 / 共享问答 / 朗读（编辑器模拟）" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            bool mock = qa.useMockResponse;
            var outcome = qa.mockOutcome;
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            var tts = new TtsSpeed(0.01f, false);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            var place = ResearchSession.Current.Places.Get("seu_dlt_01");
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);

            // 1. 翻页：停在第 1 页 = 第 1 页末尾；翻到第 2 页再翻回 = 两页的较大者，不再减小
            var problems = new List<string>();
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(3);
            int id1 = qa.RequestSerial;
            if (speech.Speaking) ClickButton(view.speechButton); // 先停掉朗读，只看翻页
            yield return TourEditorRegression.Frames(2);
            var r1 = shared.Find(id1);
            var t1 = place.TurnOfRequest(id1);
            if (r1 == null || t1 == null) problems.Add("没有请求记录或本站对话");
            else
            {
                if (t1.TurnId != "T1" || t1.Outcome != "answered" || place.Turns.Count != 1) problems.Add("第一轮：" + t1.TurnId + " " + t1.Outcome + "，共 " + place.Turns.Count + " 轮");
                if (view.PageCount < 2) problems.Add("回答只有 " + view.PageCount + " 页，测不了翻页");
                int answerLen = view.RenderedAnswer.Length;
                int page1 = Math.Min(answerLen, view.PageEnd(0));
                if (t1.PresentedChars < page1 || (view.PageCount >= 2 && t1.PresentedChars > Math.Max(page1, SpokenEnd(speech)))) problems.Add("第 1 页：已呈现 " + t1.PresentedChars + "，第 1 页末尾 " + page1);
                ClickButton(view.nextButton);
                yield return TourEditorRegression.Frames(2);
                int page2 = Math.Min(answerLen, view.PageEnd(1));
                if (t1.PresentedChars != Math.Max(page2, t1.PresentedChars) || t1.PresentedChars < page2) problems.Add("第 2 页：已呈现 " + t1.PresentedChars + "，第 2 页末尾 " + page2);
                int before = t1.PresentedChars;
                ClickButton(view.prevButton);
                yield return TourEditorRegression.Frames(2);
                if (t1.PresentedChars != before) problems.Add("翻回第 1 页后已呈现变成 " + t1.PresentedChars + "（应保持 " + before + "，Review Focus 3）");
                if (r1.PresentedChars != t1.PresentedChars) problems.Add("请求记录和本站对话的已呈现不一致");
                if (t1.Answer != view.RenderedAnswer) problems.Add("本站对话里的回答不是面板上显示的正文");
            }
            report.Add(Line(problems.Count == 0, "对话记录：每次提问记一轮（T1）；已呈现字数 = 翻到过的最大页末尾，翻回去不减小（Review Focus 3）", problems));

            // 2. 朗读：读到第 2 句时按停止 → 已呈现 ≥ max(第 2 句开头, 翻页)（正在读的那句不算，终审修复）；关掉跟读后朗读继续 → 随朗读增加
            problems = new List<string>();
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            int id2 = qa.RequestSerial;
            for (int i = 0; i < 600 && speech.SegmentIndex < 1; i++) yield return TourEditorRegression.Frames(1);
            int spoken = SpokenStart(speech);
            ClickButton(view.speechButton);
            yield return TourEditorRegression.Frames(2);
            var t2 = place.TurnOfRequest(id2);
            if (t2 == null || t2.TurnId != "T2") problems.Add("第二轮不是 T2");
            else if (t2.PresentedChars < spoken) problems.Add("朗读到第 2 句后停止：已呈现 " + t2.PresentedChars + "，朗读到 " + spoken);
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            int id3 = qa.RequestSerial;
            for (int i = 0; i < 600 && speech.SegmentIndex < 0; i++) yield return TourEditorRegression.Frames(1);
            view.OnPrevClicked(); // 用户自己点过翻页（停在第 1 页）：不再跟读，但朗读继续读到第 2 页
            yield return TourEditorRegression.Frames(2);
            var t3 = place.TurnOfRequest(id3);
            int at = t3 != null ? t3.PresentedChars : 0;
            for (int i = 0; i < 600 && speech.Speaking && SpokenStart(speech) <= at; i++) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(2);
            if (view.FollowingSpeech) problems.Add("翻过页后应不再跟读");
            if (t3 == null || t3.PresentedChars <= at) problems.Add("关掉跟读后朗读继续，已呈现没有增加：" + at + " → " + (t3 != null ? t3.PresentedChars : -1));
            if (speech.Speaking) ClickButton(view.speechButton);
            report.Add(Line(problems.Count == 0, "对话记录：已呈现也按朗读读到的句子累计（朗读中途停止只保留停止前的范围；关掉跟读后朗读继续也算）", problems));

            // 3. 失败的提问也算一轮
            problems = new List<string>();
            qa.mockOutcome = QAPanelController.MockOutcome.Failure;
            qa.questionInput.text = "测试：这次会失败";
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Failed; i++) yield return TourEditorRegression.Frames(1);
            var t4 = place.Turns.Count > 0 ? place.Turns[place.Turns.Count - 1] : null;
            if (t4 == null || t4.TurnId != "T4" || t4.Outcome != "failed") problems.Add("失败的提问：" + (t4 == null ? "没有" : t4.TurnId + " " + t4.Outcome));
            if (SupportRules.Branch(place) != SupportRules.BranchFollowup) problems.Add("已有提问后应走追问路径");
            report.Add(Line(problems.Count == 0, "对话记录：失败的提问也记一轮（已问），本站已有提问后走追问路径", problems));

            tts.Dispose();
            qa.mockOutcome = outcome;
            qa.useMockResponse = mock;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        /// <summary>朗读当前句的末尾（在朗读文字里的位置）；没在读时为 0。</summary>
        /// <summary>正在读的这句的开头（= 已读完的最后一句的末尾，方案 §4.2）。</summary>
        static int SpokenStart(QAAnswerSpeech speech)
        {
            if (speech == null || speech.SegmentIndex < 0 || speech.SegmentIndex >= speech.Segments.Count) return 0;
            return speech.Segments[speech.SegmentIndex].start;
        }

        static int SpokenEnd(QAAnswerSpeech speech)
        {
            if (speech == null || speech.SegmentIndex < 0 || speech.SegmentIndex >= speech.Segments.Count) return 0;
            var seg = speech.Segments[speech.SegmentIndex];
            return seg.start + seg.length;
        }

        static IEnumerator RunRoundEnd(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchTestKit.StartQaSession("P002"); // B 组详情资料卡（2026-10-28）：原来用 B 组测问答，B 组已没有问答，改用「C 组 + 不开提问支持」
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var speech = view != null ? view.speech : null;
            if (qa == null || view == null || speech == null || QAAnswerSpeech.Simulation == null)
            {
                report.Add(Line(false, "本轮结束", new[] { "缺少问答 / 面板 / 朗读（编辑器模拟）" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            bool mock = qa.useMockResponse;
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            var tts = new TtsSpeed(0.01f, false);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            int mark = ResearchLog.Mark;
            var results = new List<string>();
            var problems = new List<string>();

            // 读完
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            qa.questionInput.text = "测试：读完";
            qa.SendQuestion();
            int id = 0;
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            id = qa.RequestSerial;
            for (int i = 0; i < 900 && RoundEnds(mark, id, null) == 0; i++) yield return TourEditorRegression.Frames(1);
            if (RoundEnds(mark, id, "tts_finished") != 1) problems.Add("读完：" + RoundEnds(mark, id, null) + " 条 round_end，tts_finished " + RoundEnds(mark, id, "tts_finished"));

            // 按停止
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            id = qa.RequestSerial;
            for (int i = 0; i < 300 && !speech.Speaking; i++) yield return TourEditorRegression.Frames(1);
            ClickButton(view.speechButton);
            yield return TourEditorRegression.Frames(3);
            if (RoundEnds(mark, id, "tts_stopped") != 1) problems.Add("按停止：tts_stopped " + RoundEnds(mark, id, "tts_stopped"));

            // 朗读中按「关闭」
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            id = qa.RequestSerial;
            for (int i = 0; i < 300 && !speech.Speaking; i++) yield return TourEditorRegression.Frames(1);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.5);
            if (RoundEnds(mark, id, "panel_closed") != 1 || RoundEnds(mark, id, null) != 1) problems.Add("主动关闭：panel_closed " + RoundEnds(mark, id, "panel_closed") + "，共 " + RoundEnds(mark, id, null));

            // 打开详情把问答挤掉
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            id = qa.RequestSerial;
            yield return TourEditorRegression.Frames(3);
            PanelManager.Instance.Open(PanelManager.DetailId);
            yield return TourEditorRegression.Seconds(0.5);
            if (RoundEnds(mark, id, "panel_switched") != 1) problems.Add("被别的面板挤掉：panel_switched " + RoundEnds(mark, id, "panel_switched"));
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            report.Add(Line(problems.Count == 0, "本轮结束：朗读读完（tts_finished）、按停止（tts_stopped）、主动关面板（panel_closed）、被别的面板挤掉（panel_switched），每个请求最多一条", problems));

            // 没有朗读：显示后 10 s 算结束（假时钟）
            problems = new List<string>();
            tts.Dispose();
            var silent = new TtsSpeed(0.01f, true);
            var fake = new FakeClock { Now = ResearchClock.Now };
            ResearchClock.Current = fake;
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            qa.questionInput.text = "测试：没有朗读";
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            id = qa.RequestSerial;
            yield return TourEditorRegression.Frames(3);
            fake.Advance(9.9);
            yield return TourEditorRegression.Frames(2);
            if (RoundEnds(mark, id, null) != 0) problems.Add("没有朗读：9.9 s 就结束了");
            fake.Advance(0.2);
            yield return TourEditorRegression.Frames(2);
            if (RoundEnds(mark, id, "silent") != 1) problems.Add("没有朗读：10 s 后应有 silent，实际 " + RoundEnds(mark, id, null) + " 条");
            silent.Dispose();
            ResearchClock.Current = new StopwatchClock();
            report.Add(Line(problems.Count == 0, "本轮结束：朗读不可用时，回答显示后 10 s 算结束（silent）", problems));

            // 不算结束：离开地点、新提问、进后台
            problems = new List<string>();
            tts = new TtsSpeed(0.01f, false);
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            int newQ = qa.RequestSerial;
            for (int i = 0; i < 300 && !speech.Speaking; i++) yield return TourEditorRegression.Frames(1);
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion(); // 读到一半又提问
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            int background = qa.RequestSerial;
            for (int i = 0; i < 300 && !speech.Speaking; i++) yield return TourEditorRegression.Frames(1);
            ResearchFlow.Instance.SimulatePause(true);
            yield return TourEditorRegression.Frames(3);
            ResearchFlow.Instance.SimulatePause(false);
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            int leave = qa.RequestSerial;
            for (int i = 0; i < 300 && !speech.Speaking; i++) yield return TourEditorRegression.Frames(1);
            RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Seconds(0.5);
            if (RoundEnds(mark, newQ, null) != 0) problems.Add("读到一半又提问，上一轮不该算结束");
            if (RoundEnds(mark, background, null) != 0) problems.Add("进后台的那一轮不该算结束");
            if (RoundEnds(mark, leave, null) != 0) problems.Add("离开地点的那一轮不该算结束");
            tts.Dispose();
            report.Add(Line(problems.Count == 0, "本轮结束：读到一半又提问、进后台、离开地点都不算结束（作废）", problems));
            qa.useMockResponse = mock;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 8：带上下文提问、同义匹配、按同意记日志

        internal const string TestKey = "test-key-abc-not-real-91c2";
        internal const string TestChatId = "testchat";
        const string TestFollowupChatId = "testfollowup";

        /// <summary>
        /// 编辑器里的假 RAGFlow（HttpListener，127.0.0.1 随机端口）：记下每个请求（路径和请求体），问答接口回一段测试回答。
        /// 追问助手（TestFollowupChatId）的各种返回在任务 9 加。内容都是虚构的测试文字。
        /// </summary>
        internal sealed class FakeRagflowServer : IDisposable
        {
            public readonly int Port;
            public volatile string FollowupMode = "ok";
            public volatile int FollowupDelayMs;
            /// <summary>不为空时 ok 模式固定给这个问句（检查跳过 / 关闭后的再次推荐）。</summary>
            public volatile string FixedQuestion = "";
            /// <summary>DeepSeek 追问（2026-10-18）：/deepseek/chat/completions 的模式（ok_kb / ok_model / bad_index / garbled / empty / http400 / http401 / http402 / http429 / http500 / http503 / hang）。</summary>
            public volatile string DeepseekMode = "ok_kb";
            /// <summary>叮东对话问答（2026-10-25）：请求体含问答提示词标记时的模式（ok / ok_long / ok_markdown / empty / garbled / http401 / http402 / http429 / http500 / hang）。</summary>
            public volatile string QaMode = "ok";
            int qaCount;
            readonly List<System.Net.HttpListenerContext> heldQa = new List<System.Net.HttpListenerContext>();
            /// <summary>/deepseek/user/balance 的模式（ok / low / http401）。</summary>
            public volatile string BalanceMode = "ok";
            /// <summary>为 true 时问答回答「知识库中未找到您要的答案！」（RAGFlow 查不到时的固定回答）。</summary>
            public volatile bool AnswerNotFound;
            /// <summary>/deepseek 请求里 Authorization 不是「Bearer TestDeepseekKey」的次数（应为 0：追问要带 DeepSeek 的 Key，不是 RAGFlow 的）。</summary>
            public int DeepseekWrongAuth;
            readonly List<System.Net.HttpListenerContext> heldDeepseek = new List<System.Net.HttpListenerContext>();
            int deepseekCount;
            readonly System.Net.HttpListener listener = new System.Net.HttpListener();
            readonly List<KeyValuePair<string, string>> requests = new List<KeyValuePair<string, string>>();
            readonly List<System.Net.HttpListenerContext> held = new List<System.Net.HttpListenerContext>();
            readonly object gate = new object();
            int answers;

            public FakeRagflowServer()
            {
                var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                probe.Start();
                Port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();
                listener.Prefixes.Add("http://127.0.0.1:" + Port + "/");
                listener.Start();
                listener.BeginGetContext(OnContext, null);
            }

            public string Url { get { return "http://127.0.0.1:" + Port; } }

            /// <summary>收到的请求：(路径, 请求体)，按到达顺序。</summary>
            public List<KeyValuePair<string, string>> Requests { get { lock (gate) return new List<KeyValuePair<string, string>>(requests); } }

            public List<string> BodiesTo(string chatId)
            {
                var list = new List<string>();
                foreach (var r in Requests)
                    if (r.Key.Contains("/" + chatId + "/chat/completions")) list.Add(r.Value);
                return list;
            }

            /// <summary>收到的问答请求体（/deepseek/chat/completions 且含问答提示词标记）。</summary>
            public List<string> QaBodies()
            {
                var list = new List<string>();
                foreach (var r in Requests)
                    if (r.Key.StartsWith("/deepseek/chat/completions") && r.Value.Contains(QaDeepseekProtocol.PromptMarker)) list.Add(r.Value);
                return list;
            }

            /// <summary>假 DeepSeek 的问答返回（测试文字，不是史实）：answer / basis / sources 放在 content 里，外层格式同追问。</summary>
            public string QaBody(string mode)
            {
                string content;
                if (mode == "empty") content = "null";
                else if (mode == "garbled") content = "\"这不是 JSON，只是测试文字\"";
                else
                {
                    string answer = mode == "ok_long" ? new string('测', 150) : mode == "ok_markdown" ? "**加粗的测试回答**\\n- 列表项一\\n# 标题" : "（测试回答 " + System.Threading.Interlocked.Increment(ref qaCount) + "）这是假 DeepSeek 给的叮东回答，不是史实。";
                    string inner = "{\"answer\":\"" + answer + "\",\"basis\":\"kb\",\"sources\":[1]}";
                    content = "\"" + inner.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
                }
                return "{\"id\":\"chatcmpl-qa\",\"object\":\"chat.completion\",\"model\":\"deepseek-flash\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":" + content
                    + "},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":200,\"completion_tokens\":40,\"total_tokens\":240,\"prompt_cache_hit_tokens\":128,\"prompt_cache_miss_tokens\":72}}";
            }

            /// <summary>收到的 /deepseek/chat/completions 请求体。</summary>
            public List<string> DeepseekBodies()
            {
                var list = new List<string>();
                foreach (var r in Requests)
                    if (r.Key.StartsWith("/deepseek/chat/completions")) list.Add(r.Value);
                return list;
            }

            public void ReleaseHeld()
            {
                lock (gate)
                {
                    foreach (var c in held) Reply(c, FollowupBody("ok"));
                    held.Clear();
                    foreach (var c in heldDeepseek) Reply(c, DeepseekBody("ok_kb"));
                    heldDeepseek.Clear();
                    foreach (var c in heldQa) Reply(c, QaBody("ok"));
                    heldQa.Clear();
                }
            }

            static readonly string[] DeepseekQuestions = { "测试追问 DeepSeek 一号", "测试追问 DeepSeek 二号", "测试追问 DeepSeek 三号" };

            /// <summary>
            /// 假 DeepSeek 的返回（测试数据，不是史实）。usage 固定 10 / 5、缓存命中 3，finish_reason stop。
            /// ok_kb：basis kb、来源 [1]；ok_model：basis model、[]；bad_index：[99]（大礼堂有 16 个片段，9 不越界）；garbled：不是 JSON；empty：content 为 null、只有 reasoning_content。
            /// </summary>
            public string DeepseekBody(string mode)
            {
                string content;
                if (mode == "garbled") content = "\"这不是 JSON，只是测试文字\"";
                else if (mode == "empty") content = "null,\"reasoning_content\":\"测试：只有思考内容\"";
                else
                {
                    string fixedQuestion = FixedQuestion;
                    string question = !string.IsNullOrEmpty(fixedQuestion) ? fixedQuestion : DeepseekQuestions[System.Threading.Interlocked.Increment(ref deepseekCount) % DeepseekQuestions.Length];
                    string basis = mode == "ok_model" ? "model" : "kb";
                    string sources = mode == "ok_model" ? "[]" : mode == "bad_index" ? "[99]" : "[1]";
                    string inner = "{\"status\":\"ok\",\"question\":\"" + question + "\",\"continues\":\"T1\",\"basis\":\"" + basis + "\",\"newPoints\":[\"测试要点\"],\"sources\":" + sources + "}";
                    content = "\"" + inner.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
                }
                return "{\"id\":\"chatcmpl-test\",\"object\":\"chat.completion\",\"model\":\"deepseek-flash\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":" + content
                    + "},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":5,\"total_tokens\":15,\"prompt_cache_hit_tokens\":3,\"prompt_cache_miss_tokens\":7}}";
            }

            void OnDeepseek(System.Net.HttpListenerContext context, string path, string body)
            {
                if (context.Request.Headers["Authorization"] != "Bearer " + TestDeepseekKey) System.Threading.Interlocked.Increment(ref DeepseekWrongAuth);
                if (path == "/deepseek/user/balance")
                {
                    string bm = BalanceMode;
                    if (bm == "http401") { Reply(context, "{\"error\":{\"message\":\"Authentication Fails\",\"type\":\"authentication_error\"}}", 401); return; }
                    Reply(context, "{\"is_available\":" + (bm == "low" ? "false" : "true") + ",\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"" + (bm == "low" ? "0.00" : "10.00") + "\",\"granted_balance\":\"0.00\",\"topped_up_balance\":\"10.00\"}]}");
                    return;
                }
                if (path == "/deepseek/chat/completions" && (body ?? "").Contains(QaDeepseekProtocol.PromptMarker))
                {
                    string qm = QaMode;
                    if (qm == "hang") { lock (gate) heldQa.Add(context); return; }
                    if (qm.StartsWith("http"))
                    {
                        int qcode;
                        int.TryParse(qm.Substring(4), out qcode);
                        Reply(context, "{\"error\":{\"message\":\"测试：HTTP " + qcode + "\",\"type\":\"test\"}}", qcode > 0 ? qcode : 500);
                        return;
                    }
                    Reply(context, QaBody(qm));
                    return;
                }
                if (path == "/deepseek/chat/completions")
                {
                    string dm = DeepseekMode;
                    if (dm == "hang") { lock (gate) heldDeepseek.Add(context); return; }
                    if (dm.StartsWith("http"))
                    {
                        int code;
                        int.TryParse(dm.Substring(4), out code);
                        Reply(context, "{\"error\":{\"message\":\"测试：HTTP " + code + "\",\"type\":\"test\"}}", code > 0 ? code : 500);
                        return;
                    }
                    Reply(context, DeepseekBody(dm));
                    return;
                }
                Reply(context, "{\"error\":{\"message\":\"not found\"}}", 404);
            }

            void OnContext(IAsyncResult ar)
            {
                System.Net.HttpListenerContext context;
                try { context = listener.EndGetContext(ar); }
                catch (Exception) { return; }
                try { listener.BeginGetContext(OnContext, null); }
                catch (Exception) { }
                string body = "";
                try { using (var reader = new System.IO.StreamReader(context.Request.InputStream, System.Text.Encoding.UTF8)) body = reader.ReadToEnd(); }
                catch (Exception) { }
                string path = context.Request.Url.AbsolutePath;
                lock (gate) requests.Add(new KeyValuePair<string, string>(path + (string.IsNullOrEmpty(context.Request.Headers["Authorization"]) ? "" : " +Authorization"), body));
                if (path.EndsWith("/system/healthz")) { Reply(context, "{\"status\":\"ok\"}"); return; }
                if (path.StartsWith("/deepseek/")) { OnDeepseek(context, path, body); return; }
                if (path.Contains("/" + TestFollowupChatId + "/chat/completions"))
                {
                    string mode = FollowupMode;
                    if (mode == "hang") { lock (gate) held.Add(context); return; }
                    if (FollowupDelayMs > 0) System.Threading.Thread.Sleep(FollowupDelayMs);
                    if (mode == "http500") { Reply(context, "{\"code\":100,\"message\":\"测试：服务器错误\"}", 500); return; }
                    Reply(context, FollowupBody(mode));
                    return;
                }
                if (path.EndsWith("/chat/completions"))
                {
                    int n = System.Threading.Interlocked.Increment(ref answers);
                    string content = AnswerNotFound ? "知识库中未找到您要的答案！" : "（测试回答 " + n + "）这是假服务器给的回答，只用来检查带上下文的请求，不是史实。";
                    Reply(context, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"" + content + "\",\"reference\":[]}}]}");
                    return;
                }
                Reply(context, "{\"code\":102,\"message\":\"not found\"}", 404);
            }

            static readonly string[] OkQuestions = { "大礼堂的穹顶为什么用铜来做", "这几位建筑师各自负责了哪一部分", "测试追问三：礼堂里的座位是怎样排的", "测试追问四：外墙用的是什么石材", "测试追问五：门厅的柱子有几根" };
            int okCount;

            /// <summary>
            /// 追问助手的返回（测试数据，不是史实）。reference 固定 4 条：0 hall_01、1 hall_02、2 mei_10（梅庵）、3 hall_03。
            /// ok：轮流给不同的问句、接续 T1、来源 [1,3]；none_insufficient / none_dup；offsite（来源是梅庵的文档）；bad_continues（T9）；
            /// dup_question（问「测试问题 1」）；garbled（不是 JSON）。
            /// </summary>
            public string FollowupBody(string mode)
            {
                string inner;
                switch (mode)
                {
                    case "none_insufficient": inner = "{\"status\":\"none\",\"reason\":\"资料不足\"}"; break;
                    case "none_dup": inner = "{\"status\":\"none\",\"reason\":\"无法排除重复\"}"; break;
                    case "garbled": inner = "这不是 JSON，只是测试文字"; break;
                    default:
                        string fixedQuestion = FixedQuestion;
                        string question = mode == "dup_question" ? "测试问题 1" : !string.IsNullOrEmpty(fixedQuestion) ? fixedQuestion : OkQuestions[System.Threading.Interlocked.Increment(ref okCount) % OkQuestions.Length];
                        string continues = mode == "bad_continues" ? "T9" : "T1";
                        string sources = mode == "offsite" ? "[2]" : "[1,3]";
                        inner = "{\"status\":\"ok\",\"question\":\"" + question + "\",\"continues\":\"" + continues + "\",\"newPoints\":[\"测试要点\"],\"sources\":" + sources + "}";
                        break;
                }
                string content = inner.Replace("\\", "\\\\").Replace("\"", "\\\"");
                string refs = "[" + Ref("c0", "hall_01_history.md") + "," + Ref("c1", "hall_02_function.md") + "," + Ref("c2", "mei_10_function.md") + "," + Ref("c3", "hall_03_dome.md") + "]";
                return "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"" + content + "\",\"reference\":" + refs + "}}]}";
            }

            static string Ref(string id, string doc)
            {
                return "{\"id\":\"" + id + "\",\"document_id\":\"d" + id + "\",\"document_name\":\"" + doc + "\",\"dataset_id\":\"ds\",\"content\":\"（测试片段）\",\"similarity\":0.5}";
            }

            static void Reply(System.Net.HttpListenerContext context, string json, int status = 200)
            {
                try
                {
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
                    context.Response.StatusCode = status;
                    context.Response.ContentType = "application/json";
                    context.Response.ContentLength64 = bytes.Length;
                    context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                    context.Response.Close();
                }
                catch (Exception) { }
            }

            public void Dispose()
            {
                lock (gate)
                {
                    foreach (var c in held)
                        try { c.Response.Abort(); } catch (Exception) { }
                    held.Clear();
                    foreach (var c in heldDeepseek)
                        try { c.Response.Abort(); } catch (Exception) { }
                    heldDeepseek.Clear();
                    foreach (var c in heldQa)
                        try { c.Response.Abort(); } catch (Exception) { }
                    heldQa.Clear();
                }
                try { listener.Stop(); listener.Close(); } catch (Exception) { }
            }
        }

        /// <summary>让问答连到假服务器（qa_config.json 写到 Library 下的测试路径）；返回服务器。用完调 UseRealQaConfig。</summary>
        static FakeRagflowServer UseFakeRagflow(QAPanelController qa)
        {
            var server = new FakeRagflowServer();
            string path = System.IO.Path.GetFullPath("Library/TourResearchTest/qa_config_abc.json");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.WriteAllText(path, "{\n  \"qaApiUrl\": \"" + server.Url + "\",\n  \"protocol\": \"ragflow\",\n  \"qaBackend\": \"ragflow\",\n  \"chatId\": \"" + TestChatId + "\",\n  \"followupChatId\": \"" + TestFollowupChatId + "\",\n  \"followupBackend\": \"ragflow\",\n  \"apiKey\": \"" + TestKey + "\",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0\n}\n");
            QAServerConfig.PathOverride = path;
            QAServerConfig.Apply(true);
            if (qa != null) qa.useMockResponse = false;
            return server;
        }

        /// <summary>DeepSeek 追问：问答连假 RAGFlow，追问走假 DeepSeek（同一服务器的 /deepseek 前缀）。followupChatId 也写上，切回 RAGFlow 后端时可用。用完调 UseRealQaConfig。</summary>
        static FakeRagflowServer UseFakeDeepseek(QAPanelController qa)
        {
            var server = new FakeRagflowServer();
            string path = System.IO.Path.GetFullPath("Library/TourResearchTest/qa_config_deepseek.json");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.WriteAllText(path, "{\n  \"qaApiUrl\": \"" + server.Url + "\",\n  \"protocol\": \"ragflow\",\n  \"qaBackend\": \"ragflow\",\n  \"chatId\": \"" + TestChatId + "\",\n  \"followupChatId\": \"" + TestFollowupChatId
                + "\",\n  \"apiKey\": \"" + TestKey + "\",\n  \"followupBackend\": \"deepseek\",\n  \"deepseekBaseUrl\": \"" + server.Url + "/deepseek\",\n  \"deepseekApiKey\": \"" + TestDeepseekKey
                + "\",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0\n}\n");
            QAServerConfig.PathOverride = path;
            QAServerConfig.Apply(true);
            FollowupClient.DeepseekKeyForTests = null; // Key 用上面测试配置里的 TestDeepseekKey（ResetAll 默认是空串）
            if (qa != null) qa.useMockResponse = false;
            return server;
        }

        static void UseRealQaConfig(FakeRagflowServer server)
        {
            if (server != null) server.Dispose();
            QAServerConfig.PathOverride = null;
            QAServerConfig.Apply(true);
        }

        static int MessageCount(string body)
        {
            return System.Text.RegularExpressions.Regex.Matches(body ?? "", "\"role\"").Count;
        }

        static IEnumerator RunHistory(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            if (qa == null) { report.Add(Line(false, "带上下文提问", new[] { "没有 QAPanelController" })); yield break; }
            bool mock = qa.useMockResponse;
            var server = UseFakeRagflow(qa);
            var problems = new List<string>();
            int mark = ResearchLog.Mark;
            ResearchTestKit.StartQaSession("P002"); // B 组详情资料卡（2026-10-28）：原来用 B 组测问答，B 组已没有问答，改用「C 组 + 不开提问支持」
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            var place = ResearchSession.Current.Places.Get("seu_dlt_01");
            for (int k = 1; k <= 4; k++)
            {
                qa.questionInput.text = "测试问题 " + k;
                qa.SendQuestion();
                for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(3);
                if (qa.State != QAPanelController.QaState.Answered) problems.Add("第 " + k + " 问没有回答（" + qa.State + " " + qa.LastError + "）");
            }
            var bodies = server.BodiesTo(TestChatId);
            var counts = bodies.Select(MessageCount).ToArray();
            if (!counts.SequenceEqual(new[] { 1, 3, 5, 7 })) problems.Add("4 次请求的 messages 条数是 " + string.Join(",", counts.Select(c => c.ToString()).ToArray()) + "（应为 1,3,5,7）");
            if (bodies.Count == 4 && place.Turns.Count >= 3)
            {
                string presented = place.Turns[2].PresentedText;
                if (presented.Length == 0 || !bodies[3].Contains(presented.Substring(0, Math.Min(20, presented.Length)))) problems.Add("第 4 次请求里没有第 3 轮已呈现的回答");
                if (bodies[3].Contains("测试问题 1\"") && MessageCount(bodies[3]) != 7) problems.Add("第 4 次请求带了超过 3 轮");
                if (!bodies[0].Contains("当前地标：大礼堂。用户问题：测试问题 1")) problems.Add("第 1 次请求的问题拼法不对：" + bodies[0]);
            }
            var reqLines = ResearchLog.Since(mark).Where(l => l.Contains("\"type\":\"qa_request\"")).ToList();
            var historyTurns = reqLines.Select(l => FieldValue(l, "historyTurns")).ToArray();
            if (!historyTurns.SequenceEqual(new[] { "0", "1", "2", "3" })) problems.Add("qa_request 的 historyTurns 是 " + string.Join(",", historyTurns));
            report.Add(Line(problems.Count == 0, "带上下文提问（有问答、没有提问支持的会话）：连问 4 次，请求依次带 0 / 1 / 2 / 3 轮历史（1、3、5、7 条 messages），assistant 是上一轮已呈现的回答；qa_request 记 historyTurns", problems));

            problems = new List<string>();
            RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_mei_01", "test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            qa.questionInput.text = "梅庵的测试问题";
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(3);
            RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            qa.questionInput.text = "回到大礼堂的测试问题";
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(3);
            bodies = server.BodiesTo(TestChatId);
            if (bodies.Count != 6) problems.Add("请求数 " + bodies.Count + "（应为 6）");
            else
            {
                if (MessageCount(bodies[4]) != 1) problems.Add("梅庵第 1 问带了别站的历史：" + MessageCount(bodies[4]) + " 条");
                if (MessageCount(bodies[5]) != 7 || bodies[5].Contains("梅庵的测试问题")) problems.Add("回到大礼堂后应接着大礼堂的历史（7 条、不含梅庵）：" + MessageCount(bodies[5]) + " 条");
            }
            foreach (string line in ResearchLog.Since(mark))
                if (line.Contains(TestKey)) { problems.Add("日志里出现了 API Key"); break; }
            report.Add(Line(problems.Count == 0, "带上下文提问：各站上下文独立（换站后第一问不带别站历史，回到原站接着原站历史）；日志里没有 Key", problems));

            problems = new List<string>();
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            ResearchFlow.UseLegacyForTests();
            int before = server.BodiesTo(TestChatId).Count;
            qa.questionInput.text = "没有会话时的测试问题";
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            bodies = server.BodiesTo(TestChatId);
            if (bodies.Count != before + 1 || MessageCount(bodies[bodies.Count - 1]) != 1) problems.Add("没有会话时应是单轮（1 条 messages）");
            report.Add(Line(problems.Count == 0, "带上下文提问：没有会话时（旧行为）仍是单轮请求", problems));
            qa.Cancel("test");
            UseRealQaConfig(server);
            qa.useMockResponse = mock;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        internal static string FieldValue(string line, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(line ?? "", "\"" + key + "\":\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        static IEnumerator RunConsent(List<string> report)
        {
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            if (qa == null) { report.Add(Line(false, "同意与日志", new[] { "没有 QAPanelController" })); yield break; }
            bool mock = qa.useMockResponse;
            var problems = new List<string>();
            foreach (bool consent in new[] { false, true })
            {
                ResearchTestKit.ResetAll();
                ResearchTestKit.AllowPopups();
                qa.useMockResponse = true;
                qa.mockOutcome = QAPanelController.MockOutcome.Success;
                ResearchFlow.Instance.StartSession(TourMode.B, "P002", new SessionOptions { ExtraConsent = consent });
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Frames(3);
                RegionController.Instance.Activate("seu_dlt_01", "test");
                yield return TourEditorRegression.Frames(2);
                int mark = ResearchLog.Mark;
                qa.questionInput.text = "测试同意问题";
                qa.SendQuestion();
                yield return TourEditorRegression.Frames(2);
                string req = ResearchLog.Since(mark).LastOrDefault(l => l.Contains("\"type\":\"qa_request\"")) ?? "";
                bool hasText = req.Contains("\"text\":\"测试同意问题\"");
                if (hasText != consent) problems.Add((consent ? "同意" : "不同意") + "时 qa_request " + (hasText ? "有" : "没有") + "原文：" + req);
                yield return TourEditorRegression.Seconds(0.5);
                ResearchFlow.Instance.EndSession("test");
                yield return TourEditorRegression.Frames(2);
            }
            report.Add(Line(problems.Count == 0, "按同意记日志：不同意时 qa_request 没有问句原文，同意时有", problems));

            problems = new List<string>();
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            qa.useMockResponse = true;
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            int start = ResearchLog.Mark;
            qa.questionInput.text = "大礼堂的穹顶和柱子有什么特点？";
            qa.SendQuestion();
            yield return TourEditorRegression.Frames(2);
            string matched = ResearchLog.Since(start).LastOrDefault(l => l.Contains("\"type\":\"qa_request\"")) ?? "";
            var place = ResearchSession.Current.Places.Get("seu_dlt_01");
            if (FieldValue(matched, "matchedEntryId") != "dlt_dome") problems.Add("qa_request 没记 matchedEntryId=dlt_dome：" + matched);
            if (!place.StarterAsked.Contains("dlt_dome")) problems.Add("dlt_dome 没记为已问");
            if (SupportRules.EligibleStarters(ResearchConfig.Load(), place, "seu_dlt_01").Any(s => s.entryId == "dlt_dome")) problems.Add("dlt_dome 还在可推的起始问题里");
            report.Add(Line(problems.Count == 0, "同义匹配：自由提问命中起始问题的同义问法 → 记 matchedEntryId，这条起始问题以后不再推", problems));
            yield return TourEditorRegression.Seconds(0.5);
            qa.useMockResponse = mock;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 9：追问客户端、离线核查工具的消息格式

        [Serializable] sealed class ProbeTurn { public string turnId, question, outcome, answer; public int presentedChars; public string[] sourceDocs; }
        [Serializable] sealed class ProbeCase { public string id, kind, placeId, landmark, narrationHeard; public ProbeTurn[] turns; public string[] asked, skipped, shownNotAccepted; }
        [Serializable] sealed class ProbeFile { public int maxTurns, maxAnswerChars; public ProbeCase[] cases; }

        const string ProbeCasesPath = "ResearchTools/followup_cases.json";

        static FollowupProtocol.Input ProbeInput(ProbeCase c)
        {
            var turns = new List<DialogTurn>();
            foreach (var t in c.turns ?? new ProbeTurn[0])
                turns.Add(new DialogTurn { TurnId = t.turnId, Question = t.question, Outcome = t.outcome, Answer = t.answer ?? "", PresentedChars = t.presentedChars, SourceDocs = t.sourceDocs ?? new string[0] });
            return new FollowupProtocol.Input
            {
                PlaceId = c.placeId, LandmarkName = c.landmark, NarrationHeard = c.narrationHeard, Turns = turns,
                Asked = c.asked ?? new string[0], SkippedQuestions = c.skipped ?? new string[0], ShownNotAccepted = c.shownNotAccepted ?? new string[0],
            };
        }

        /// <summary>App 拼的追问消息与 followup_probe.py 拼的要逐字相同（同一个固定测试对话）。找不到 python 时记 SKIP，不算 PASS。</summary>
        static List<string> ProbeFormatRule()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            string root = System.IO.Directory.GetCurrentDirectory();
            string casesPath = System.IO.Path.Combine(root, ProbeCasesPath);
            if (!System.IO.File.Exists(casesPath)) { lines.Add(Line(false, "离线核查工具：固定测试对话", new[] { "找不到 " + ProbeCasesPath })); return lines; }
            var file = JsonUtility.FromJson<ProbeFile>(System.IO.File.ReadAllText(casesPath, System.Text.Encoding.UTF8));
            if (file == null || file.cases == null || file.cases.Length < 10) problems.Add("固定测试对话少于 10 个");
            else
            {
                var kinds = new[] { "尚未提问", "正常问答", "同义改写", "同主题不同问题", "回答失败", "部分呈现后停止", "内容耗尽", "资料不足", "跳过", "重访" };
                foreach (string k in kinds)
                    if (!file.cases.Any(c => c.kind == k)) problems.Add("没有「" + k + "」这一类");
                var places = file.cases.Select(c => c.placeId).Distinct().ToList();
                foreach (string id in PlaceIds) if (!places.Contains(id)) problems.Add("没有覆盖 " + id);
            }
            lines.Add(Line(problems.Count == 0, "离线核查工具：followup_cases.json 覆盖方案 §8.3 的 10 类固定对话和四个地点", problems));
            if (file == null || file.cases == null || file.cases.Length == 0) return lines;

            problems = new List<string>();
            string expected = FollowupProtocol.BuildUserMessage(ProbeInput(file.cases[1]), file.maxTurns, file.maxAnswerChars);
            string output = null, error = null;
            try
            {
                var info = new System.Diagnostics.ProcessStartInfo("python", "-I \"" + System.IO.Path.Combine(root, "ResearchTools/followup_probe.py") + "\" --dump-message 2 --cases \"" + casesPath + "\"")
                {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
                };
                info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                using (var process = System.Diagnostics.Process.Start(info))
                {
                    output = process.StandardOutput.ReadToEnd();
                    error = process.StandardError.ReadToEnd();
                    process.WaitForExit(20000);
                }
            }
            catch (Exception e)
            {
                lines.Add("SKIP ABC 离线核查工具：找不到 python，不能比对消息格式（" + e.Message + "）");
                return lines;
            }
            output = (output ?? "").Replace("\r\n", "\n").TrimEnd('\n');
            if (output != expected) problems.Add("不一致：\n--- App ---\n" + expected + "\n--- followup_probe.py ---\n" + output + (string.IsNullOrEmpty(error) ? "" : "\n--- stderr ---\n" + error));
            lines.Add(Line(problems.Count == 0, "离线核查工具：同一个固定对话，App（FollowupProtocol.BuildUserMessage）和 followup_probe.py 拼出的追问消息逐字相同", problems));
            return lines;
        }

        static IEnumerator RunFollowupClient(List<string> report)
        {
            ResearchTestKit.ResetAll();
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var client = UnityEngine.Object.FindObjectOfType<FollowupClient>(true);
            if (qa == null || client == null) { report.Add(Line(false, "追问客户端", new[] { "缺少 QAPanelController / FollowupClient（TourResearch 上）" })); yield break; }
            bool mock = qa.useMockResponse;
            var server = UseFakeRagflow(qa);
            var problems = new List<string>();
            int mark = ResearchLog.Mark;
            var results = new Dictionary<int, FollowupResponse>();
            Action<int, FollowupResponse> done = (id, r) => results[id] = r;

            if (client.ChatId != TestFollowupChatId) problems.Add("ChatId = " + client.ChatId + "（应来自 qa_config.json 的 followupChatId）");
            server.FollowupMode = "ok";
            int a = client.Send("测试消息", 5f, done);
            for (int i = 0; i < 600 && !results.ContainsKey(a); i++) yield return TourEditorRegression.Frames(1);
            FollowupProtocol.Result parsed;
            string error;
            if (!results.ContainsKey(a) || !results[a].Ok || !FollowupProtocol.TryParse(results[a].Content, out parsed, out error) || parsed.Status != "ok") problems.Add("ok：" + Describe(results, a));
            else if (results[a].Sources.Length != 4) problems.Add("ok：reference 应有 4 条，实际 " + results[a].Sources.Length);
            var bodies = server.BodiesTo(TestFollowupChatId);
            if (bodies.Count != 1 || !bodies[0].Contains("测试消息") || MessageCount(bodies[0]) != 1) problems.Add("请求体：" + (bodies.Count > 0 ? bodies[0] : "没有"));
            if (!server.Requests.Any(r => r.Key.Contains("/" + TestFollowupChatId + "/") && r.Key.EndsWith("+Authorization"))) problems.Add("请求没带 Authorization");

            server.FollowupMode = "http500";
            int b = client.Send("测试消息", 5f, done);
            for (int i = 0; i < 600 && !results.ContainsKey(b); i++) yield return TourEditorRegression.Frames(1);
            if (!results.ContainsKey(b) || results[b].Ok || results[b].Error != "http_500") problems.Add("http500：" + Describe(results, b));

            server.FollowupMode = "hang";
            int c = client.Send("测试消息", 2f, done);
            for (int i = 0; i < 1200 && !results.ContainsKey(c); i++) yield return TourEditorRegression.Frames(1);
            if (!results.ContainsKey(c) || results[c].Ok || results[c].Error != "timeout") problems.Add("超时：" + Describe(results, c));

            int d = client.Send("测试消息", 5f, done);
            yield return TourEditorRegression.Frames(3);
            client.Cancel(d);
            server.ReleaseHeld();
            yield return TourEditorRegression.Seconds(1.0);
            if (results.ContainsKey(d)) problems.Add("取消后还回调了");
            report.Add(Line(problems.Count == 0, "追问客户端：发到 followupChatId 助手（带 Key、一条 user 消息），ok 能解析；HTTP 500 → http_500；2 s 不回 → timeout；取消后不回调", problems));

            problems = new List<string>();
            FollowupClient.ChatIdForTests = "";
            int e2 = client.Send("测试消息", 5f, done);
            if (!results.ContainsKey(e2) || results[e2].Ok || results[e2].Error != "unset") problems.Add("没有 followupChatId：" + Describe(results, e2));
            FollowupClient.ChatIdForTests = null;
            foreach (string line in ResearchLog.Since(mark)) if (line.Contains(TestKey)) { problems.Add("日志里出现了 Key"); break; }
            report.Add(Line(problems.Count == 0, "追问客户端：没有 followupChatId 时立刻回 unset（不联网）；日志里没有 Key", problems));
            client.CancelAll();
            UseRealQaConfig(server);
            qa.useMockResponse = mock;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        static string Describe(Dictionary<int, FollowupResponse> results, int id)
        {
            FollowupResponse r;
            if (!results.TryGetValue(id, out r)) return "没有回调";
            return "Ok=" + r.Ok + " Error=" + r.Error + " Http=" + r.Http + " Content=" + (r.Content ?? "").Substring(0, Math.Min(80, (r.Content ?? "").Length));
        }

        // ---------------------------------------------------------------- 任务 10：SupportController（提示机会 → 准备 → 显示检查）

        /// <summary>开 C 组会话、换假时钟、问答连假服务器；关掉新手引导。返回假时钟。调用后 yield 几帧。</summary>
        static FakeClock StartC(string code, out FakeRagflowServer server)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            server = UseFakeRagflow(qa);
            ResearchFlow.Instance.StartSession(TourMode.C, code);
            PanelManager.Instance.CloseCurrent();
            var fake = new FakeClock { Now = ResearchClock.Now };
            ResearchClock.Current = fake;
            return fake;
        }

        static void EndC(FakeRagflowServer server)
        {
            UseRealQaConfig(server);
            ResearchTestKit.ResetAll();
        }

        static int CountType(int mark, string type)
        {
            int n = 0;
            foreach (string line in ResearchLog.Since(mark)) if (line.Contains("\"type\":\"" + type + "\"")) n++;
            return n;
        }

        static string LastOf(int mark, string type)
        {
            return ResearchLog.Since(mark).LastOrDefault(l => l.Contains("\"type\":\"" + type + "\"")) ?? "";
        }

        static IEnumerator RunStarterPath(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartC("P003", out server);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var narration = NarrationManager.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            if (support == null || support.card == null || narration == null || qa == null)
            {
                report.Add(Line(false, "起始问题路径", new[] { "缺少 SupportController / 卡片 / 讲解 / 问答" }));
                EndC(server);
                yield break;
            }
            var card = support.card;
            int mark = ResearchLog.Mark;
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
            yield return TourEditorRegression.Seconds(0.8);
            var problems = new List<string>();
            string opp = LastOf(mark, "support_opportunity");
            if (CountType(mark, "support_opportunity") != 1 || FieldValue(opp, "kind") != "narration_end" || FieldValue(opp, "branch") != "starter") problems.Add("讲解自然结束应产生 1 次起始问题机会：" + opp);
            if (!support.HasPendingStarter) problems.Add("没有安排起始问题的显示检查");
            double due = support.PendingStarterDue;
            fake.Now = due - 0.1;
            yield return TourEditorRegression.Frames(2);
            if (card.Showing) problems.Add("4.9 s 就出卡了");
            fake.Now = due;
            yield return TourEditorRegression.Frames(2);
            if (!card.Showing || card.CurrentKind != InvitationCard.Kind.Starter || card.CurrentPlacement != InvitationCard.Placement.Main) problems.Add("5.0 s 应出起始问题卡（主界面）：" + card.Showing + " " + card.CurrentKind);
            else
            {
                var ids = card.Starters.Select(s => s.entryId).ToArray();
                var cats = card.Starters.Select(s => s.category).ToArray();
                if (!ids.SequenceEqual(new[] { "dlt_dome", "dlt_build", "dlt_events" }) || !cats.SequenceEqual(new[] { "建筑风格", "历史趣事", "文化" })) problems.Add("卡上的起始问题：" + string.Join(",", ids));
            }
            string shown = LastOf(mark, "invitation_shown");
            if (FieldValue(shown, "branch") != "starter" || FieldValue(shown, "placement") != "main" || FieldValue(shown, "entryIds") != "dlt_dome|dlt_build|dlt_events") problems.Add("invitation_shown：" + shown);
            report.Add(Line(problems.Count == 0, "起始问题：本站还没提问、讲解自然播完 → 1 次机会，4.9 s 没卡、5.0 s 出卡（主界面），列出 3 个类别（建筑风格、历史趣事、文化）", problems));

            problems = new List<string>();
            var place = ResearchSession.Current.Places.Get("seu_dlt_01");
            fake.Now = card.Deadline;
            yield return TourEditorRegression.Frames(2);
            if (card.Showing || card.LastOutcome != InvitationCard.OutcomeTimeout) problems.Add("10 s 应超时：" + card.LastOutcome);
            if (FieldValue(LastOf(mark, "invitation_closed"), "outcome") != "timeout") problems.Add("invitation_closed：" + LastOf(mark, "invitation_closed"));
            if (place.StarterSkipped.Count != 0 || SupportRules.EligibleStarters(ResearchConfig.Load(), place, "seu_dlt_01").Count != 3) problems.Add("超时不该排除起始问题");
            // 再播一遍讲解（讲解面板「重播」）并自然结束 → 第 2 次机会
            NarrationTracker.Instance.PlayFromStart("test_replay");
            yield return TourEditorRegression.Frames(2);
            narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
            yield return TourEditorRegression.Seconds(0.8);
            fake.Advance(5.1);
            yield return TourEditorRegression.Frames(2);
            if (CountType(mark, "support_opportunity") != 2 || !card.Showing) problems.Add("重播讲解自然结束后应再出一次起始问题卡");
            card.OnCloseClicked();
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "起始问题：10 s 不理自动收起（timeout，不排除）；再播一遍讲解并自然结束 → 第 2 次机会，又出卡", problems));

            problems = new List<string>();
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            qa.questionInput.text = "大礼堂的穹顶和柱子有什么特点？";
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            server.FollowupMode = "none_insufficient";
            int before = CountType(mark, "support_opportunity");
            NarrationTracker.Instance.PlayFromStart("test_replay");
            yield return TourEditorRegression.Frames(2);
            narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
            yield return TourEditorRegression.Seconds(0.8);
            opp = LastOf(mark, "support_opportunity");
            if (CountType(mark, "support_opportunity") != before + 1 || FieldValue(opp, "branch") != "followup") problems.Add("本站已有提问后，讲解结束应走追问路径：" + opp);
            if (!place.StarterAsked.Contains("dlt_dome")) problems.Add("自由提问同义命中 dlt_dome 应记为已问");
            for (int i = 0; i < 300 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            report.Add(Line(problems.Count == 0, "起始问题：自由提问同义命中 dlt_dome 记为已问；本站已有提问后，讲解结束走追问路径", problems));
            EndC(server);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunFollowupPath(List<string> report)
        {
            FakeRagflowServer server;
            StartC("P003", out server);
            ResearchClock.Current = new StopwatchClock(); // 这个例程按真实时间走（朗读、网络都是真的）
            var tts = new TtsSpeed(0.01f, false);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            if (support == null || support.card == null || qa == null || view == null)
            {
                report.Add(Line(false, "追问路径", new[] { "缺少 SupportController / 卡片 / 问答" }));
                tts.Dispose();
                EndC(server);
                yield break;
            }
            var card = support.card;
            int mark = ResearchLog.Mark;
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            NarrationTracker.Instance.Stop("test"); // 不让讲解自然结束、也不让打开问答时暂停讲解（关面板后就不会有续播提示条）
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            var problems = new List<string>();
            qa.questionInput.text = "测试问题 1";
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            int id = qa.RequestSerial;
            for (int i = 0; i < 1200 && !card.Showing; i++) yield return TourEditorRegression.Frames(1);
            // 追问卡常驻（2026-10-24）：回答一显示就准备、合格立即出卡，不等本轮结束
            string firstOpp = LastOf(mark, "support_opportunity");
            if (FieldValue(firstOpp, "kind") != SupportController.KindAnswerShown || FieldValue(firstOpp, "requestId") != id.ToString()) problems.Add("回答显示应产生 answer_shown 机会：" + firstOpp);
            string prep = LastOf(mark, "support_prepare_start");
            if (prep.Length == 0) problems.Add("没有开始准备追问");
            var bodies = server.BodiesTo(TestFollowupChatId);
            if (bodies.Count != 1 || !bodies[0].Contains("[T1] 游客问：测试问题 1")) problems.Add("追问请求：" + (bodies.Count > 0 ? bodies[0] : "没有"));
            string prepResult = LastOf(mark, "support_prepare_result");
            if (FieldValue(prepResult, "result") != "qualified") problems.Add("准备结果：" + prepResult);
            if (FieldValue(prepResult, "backend") != "ragflow") problems.Add("RAGFlow 后端的准备日志应记 backend=ragflow（统计按它只把 DeepSeek 的依据算进依据表）：" + prepResult); // 终审小问题 1
            if (!card.Showing || card.CurrentKind != InvitationCard.Kind.Followup || card.CurrentPlacement != InvitationCard.Placement.Chat) problems.Add("问答（和叮东对话）开着时追问卡应在叮东右侧（叮东对话问答 2026-10-25，原为面板下方）：" + card.Showing + " " + card.CurrentKind + " " + card.CurrentPlacement);
            if (!(card.FollowupQuestion ?? "").EndsWith("？")) problems.Add("问句：" + card.FollowupQuestion);
            string shown = LastOf(mark, "invitation_shown");
            if (FieldValue(shown, "placement") != "chat" || FieldValue(shown, "branch") != "followup") problems.Add("invitation_shown：" + shown); // 叮东对话问答（2026-10-25）：问答开着时记 chat（原为 panel）
            report.Add(Line(problems.Count == 0, "追问：回答显示 → answer_shown 机会 → 准备（请求含「[T1] 游客问：」）→ 合格（准备日志记 backend=ragflow）→ 立即在面板下方出追问卡", problems));

            problems = new List<string>();
            if (!double.IsPositiveInfinity(card.Deadline)) problems.Add("追问卡不应有截止时间：" + card.Deadline);
            // 再问一个（问答一直开着）：新回答的追问顶替旧卡（旧卡 cancel replaced），新卡还在叮东右侧
            server.FollowupDelayMs = 1500;
            string oldQuestion = card.FollowupQuestion;
            int shownBefore = CountType(mark, "invitation_shown");
            qa.questionInput.text = "测试问题 2";
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            for (int i = 0; i < 1200 && CountType(mark, "invitation_shown") == shownBefore; i++) yield return TourEditorRegression.Frames(1);
            string replaced = LastOf(mark, "invitation_closed");
            if (FieldValue(replaced, "outcome") != InvitationCard.OutcomeCancel || FieldValue(replaced, "reason") != SupportController.ReasonReplaced) problems.Add("旧卡应被新卡顶替（cancel replaced）：" + replaced);
            if (!ResearchSession.Current.Places.Get("seu_dlt_01").ShownNotAccepted.Contains(oldQuestion)) problems.Add("被顶替的追问应记为显示过没接受");
            if (!card.Showing || card.CurrentPlacement != InvitationCard.Placement.Chat) problems.Add("问答开着时新追问卡应在叮东右侧：" + card.Showing + " " + card.CurrentPlacement + " " + LastOf(mark, "support_display_check"));
            server.FollowupDelayMs = 0;
            string question = card.FollowupQuestion;
            int requests = CountType(mark, "qa_request");
            card.OnAcceptClicked();
            card.OnAcceptClicked();
            yield return TourEditorRegression.Frames(3);
            string req = LastOf(mark, "qa_request");
            if (CountType(mark, "qa_request") != requests + 1) problems.Add("「问这个」连点两次应只发 1 次问答");
            if (FieldValue(req, "origin") != "followup" || FieldValue(req, "prepId").Length == 0) problems.Add("qa_request：" + req);
            if (!PanelManager.Instance.IsOpen(PanelManager.QaId)) problems.Add("「问这个」应打开问答面板");
            var place = ResearchSession.Current.Places.Get("seu_dlt_01");
            var last = place.Turns.LastOrDefault();
            if (last == null || last.Origin != "followup" || last.Question != question) problems.Add("本站对话最后一轮应是这条追问：" + (last == null ? "没有" : last.Origin + " " + last.Question));
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            report.Add(Line(problems.Count == 0, "追问：卡片不超时；新回答的追问顶替旧卡（记显示过没接受）；「问这个」只发 1 次、origin=followup 带 prepId，成为本站下一轮", problems));
            tts.Dispose();
            EndC(server);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunDisplayReasons(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartC("P003", out server);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            if (support == null || support.card == null || qa == null || view == null || view.voiceInput == null)
            {
                report.Add(Line(false, "显示检查原因", new[] { "缺少 SupportController / 卡片 / 问答 / 语音输入" }));
                EndC(server);
                yield break;
            }
            var session = ResearchSession.Current;
            var problems = new List<string>();
            RegionController.Instance.Activate("seu_mei_01", "test"); // 梅庵：还没提问，走起始问题
            yield return TourEditorRegression.Frames(2);
            var place = session.Places.Get("seu_mei_01");

            // 讲解在播
            NarrationTracker.Instance.PlayFromStart("test");
            yield return TourEditorRegression.Frames(2);
            support.OnOpportunity("narration_end", null);
            fake.Advance(5.1);
            yield return TourEditorRegression.Frames(2);
            if (support.LastMainReason != SupportRules.ChannelNarration) problems.Add("讲解在播：" + support.LastMainReason + " / " + string.Join(",", support.LastAllReasons.ToArray()));
            NarrationTracker.Instance.Stop("test");
            yield return TourEditorRegression.Frames(2);

            // 详情面板开着
            PanelManager.Instance.Open(PanelManager.DetailId);
            yield return TourEditorRegression.Seconds(0.3);
            support.OnOpportunity("narration_end", null);
            fake.Advance(5.1);
            yield return TourEditorRegression.Frames(2);
            if (support.LastMainReason != SupportRules.ChannelPanel) problems.Add("详情开着：" + support.LastMainReason);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);

            // 语音输入中（要先打开问答面板才有语音输入；叮东对话问答起要等叮东走到位，语音按钮才可点）
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            for (int i = 0; i < 600 && ChatModeView.Instance != null && !ChatModeView.Instance.Ready; i++) yield return TourEditorRegression.Frames(1);
            QALocalVoiceInput.Simulation.text = "测试语音";
            ClickButton(view.voiceButton);
            yield return TourEditorRegression.Frames(3);
            support.OnOpportunity("narration_end", null);
            fake.Advance(5.1);
            yield return TourEditorRegression.Frames(2);
            if (!support.LastAllReasons.Contains(SupportRules.ChannelVoice) || SupportRules.CategoryOf(support.LastMainReason) != "正在输入或播放") problems.Add("语音输入中：" + string.Join(",", support.LastAllReasons.ToArray()));
            view.voiceInput.Cancel();
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);

            // 本站暂停 / 全程安静：机会当场结束；暂停 + 讲解在播 → 主要原因是讲解
            place.SitePaused = true;
            support.OnOpportunity("narration_end", null);
            yield return TourEditorRegression.Frames(1);
            if (support.LastMainReason != SupportRules.SitePaused || support.HasPendingStarter) problems.Add("本站暂停：" + support.LastMainReason + " 待检查=" + support.HasPendingStarter);
            NarrationTracker.Instance.PlayFromStart("test");
            yield return TourEditorRegression.Frames(2);
            support.OnOpportunity("narration_end", null);
            yield return TourEditorRegression.Frames(1);
            if (support.LastMainReason != SupportRules.ChannelNarration || !support.LastAllReasons.Contains(SupportRules.SitePaused)) problems.Add("暂停 + 讲解在播：" + support.LastMainReason + " / " + string.Join(",", support.LastAllReasons.ToArray()));
            NarrationTracker.Instance.Stop("test");
            place.SitePaused = false;
            session.SetGlobalQuiet(true, "test");
            support.OnOpportunity("narration_end", null);
            yield return TourEditorRegression.Frames(1);
            if (support.LastMainReason != SupportRules.GlobalQuiet) problems.Add("全程安静：" + support.LastMainReason);
            session.SetGlobalQuiet(false, "test");
            report.Add(Line(problems.Count == 0, "显示检查：讲解在播 → channel_narration；详情开着 → channel_panel；语音输入 → channel_voice；本站暂停 / 全程安静当场结束；暂停 + 讲解在播时主要原因是讲解", problems));

            // 追问路径的准备结果：换到大礼堂（假服务器的来源 0、1、3 是大礼堂的文档，2 是梅庵的），先问一个问题，之后用讲解结束的机会走追问
            problems = new List<string>();
            RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            NarrationTracker.Instance.Stop("test");
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            qa.questionInput.text = "测试问题 1";
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            // 这一问读完后会准备一条合格追问（假服务器默认 ok）：等它准备完、到时间出卡，再收掉，后面的情况才从「没有卡」开始
            for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            fake.Advance(2.0);
            yield return TourEditorRegression.Frames(3);
            if (support.card.Showing) support.card.Cancel("test");
            yield return TourEditorRegression.Frames(1);
            var cases = new[]
            {
                new KeyValuePair<string, string>("none_insufficient", SupportRules.NoNewContent),
                new KeyValuePair<string, string>("dup_question", SupportRules.DuplicateRisk),
                new KeyValuePair<string, string>("offsite", SupportRules.SourceCheckFailed),
                new KeyValuePair<string, string>("bad_continues", SupportRules.IdentityCheckFailed),
                new KeyValuePair<string, string>("garbled", SupportRules.ParseError),
                new KeyValuePair<string, string>("http500", SupportRules.RequestFailed),
            };
            foreach (var c in cases)
            {
                server.FollowupMode = c.Key;
                support.OnOpportunity("narration_end", null);
                for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(2);
                if (support.LastMainReason != c.Value) problems.Add(c.Key + "：" + support.LastMainReason + "（应为 " + c.Value + "）");
            }
            FollowupClient.ChatIdForTests = "";
            support.OnOpportunity("narration_end", null);
            yield return TourEditorRegression.Frames(2);
            if (support.LastMainReason != SupportRules.RequestFailed || !support.LastDetail.Contains("unset")) problems.Add("没有 followupChatId：" + support.LastMainReason + " " + support.LastDetail);
            FollowupClient.ChatIdForTests = null;
            report.Add(Line(problems.Count == 0, "追问准备：none（资料不足）→ no_new_content，重复 → duplicate_risk，来源不属于本站 → source_check_failed，接续不存在 → identity_check_failed，坏 JSON → parse_error，HTTP 500 / 没设置助手 → request_failed", problems));

            problems = new List<string>();
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            qa.questionInput.text = "测试问题 9";
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            if (qa.State != QAPanelController.QaState.Answered) problems.Add("C 组问答应照常回答（" + qa.State + "）");
            report.Add(Line(problems.Count == 0, "追问助手出错时 C 组其余功能照常（问答正常回答）", problems));
            EndC(server);
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 11：卡片界面

        /// <summary>40 字的测试追问（检查两行自动缩字号不截断）。</summary>
        const string LongFollowup = "大礼堂穹顶下方的那一圈窗户，当初在设计的时候是怎样同时考虑到采光和通风问题的呢？";

        static IEnumerator RunCardUI(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartC("P003", out server);
            yield return TourEditorRegression.Frames(3);
            var card = SupportController.Instance != null ? SupportController.Instance.card : null;
            var config = ResearchConfig.Load();
            if (card == null || config == null || card.frame == null || card.categoryButtons.Length != 3)
            {
                report.Add(Line(false, "卡片界面", new[] { "缺少 SupportController / 卡片 / 配置，或类别按钮不是 3 个" }));
                EndC(server);
                yield break;
            }
            SupportController.Instance.enabled = false; // 停用后不再订阅卡片事件：这里直接调卡片，不提问
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Seconds(2.5); // 等进入地点的高亮效果过去（实际出卡时早已结束），截图才干净
            NarrationTracker.Instance.Stop("test");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            int closedCount = 0, browsed = 0;
            Action<string, string, string> onClosed = (id, outcome, reason) => closedCount++;
            Action<string, string> onBrowsed = (id, entry) => browsed++;
            card.Closed += onClosed;
            card.CategoryBrowsed += onBrowsed;
            var glyphTexts = new List<string>();
            var starters = config.StartersOf("seu_dlt_01");
            string placeName = config.PlaceName("seu_dlt_01");

            // 起始第 1 步：3 个类别；只有 2 条可推时只显示 2 个，居中排
            var problems = new List<string>();
            bool shown = card.ShowStarter(starters, placeName, "t11_a", fake.Now + 10.0);
            yield return TourEditorRegression.Seconds(0.4);
            if (!shown || !card.Showing || card.Step != 1) problems.Add("没出起始卡（shown=" + shown + "）");
            for (int i = 0; i < 3; i++)
                if (!card.categoryButtons[i].gameObject.activeSelf || LabelOf(card.categoryButtons[i]) != starters[i].category) problems.Add("类别按钮 " + i + "：" + LabelOf(card.categoryButtons[i]));
            if (card.tagRoot.activeSelf || !card.headIcon.gameObject.activeSelf || card.backButton.gameObject.activeSelf || card.acceptButton.gameObject.activeSelf) problems.Add("第 1 步不该有标签 / 问这个 / 换一类，应有题头图标");
            if (card.headText.text != "想从哪方面了解「" + placeName + "」？") problems.Add("题头：" + card.headText.text);
            problems.AddRange(FrameIs(card, InvitationCard.MainPosition, InvitationCard.MainSize, "起始第 1 步"));
            problems.AddRange(IconLabelProblems(card, "起始第 1 步"));
            glyphTexts.AddRange(CardTexts(card));
            report.AddRange(TourEditorRegression.CheckButtons("ABC 起始卡第 1 步"));
            TourEditorRegression.PanelShot("304_ABC_起始卡第1步");
            card.Cancel("test");
            card.ShowStarter(new List<StarterDef> { starters[0], starters[2] }, placeName, "t11_b", fake.Now + 10.0);
            yield return TourEditorRegression.Frames(2);
            var b0 = (RectTransform)card.categoryButtons[0].transform;
            var b1 = (RectTransform)card.categoryButtons[1].transform;
            if (!b0.gameObject.activeSelf || !b1.gameObject.activeSelf || card.categoryButtons[2].gameObject.activeSelf) problems.Add("2 条时应只显示前 2 个类别按钮");
            if (Mathf.Abs(b0.anchoredPosition.x + b1.anchoredPosition.x) > 0.5f || LabelOf(card.categoryButtons[1]) != starters[2].category) problems.Add("2 个类别按钮没有居中 / 文字不对：" + b0.anchoredPosition.x + "," + b1.anchoredPosition.x);
            card.Cancel("test");
            report.Add(Line(problems.Count == 0, "卡片界面：起始卡第 1 步题头「想从哪方面了解「大礼堂」？」、3 个类别按钮；只有 2 条可推时只显示 2 个并居中", problems));

            // 第 2 步：类别连点只进一次；标签、问句、截止时间顺延；「换一类」回第 1 步
            problems = new List<string>();
            var dome = config.Starter("dlt_dome");
            int domeIndex = starters.IndexOf(dome);
            closedCount = 0;
            browsed = 0;
            card.ShowStarter(starters, placeName, "t11_c", fake.Now + 10.0);
            yield return TourEditorRegression.Seconds(0.4);
            fake.Advance(4.0);
            ClickButton(card.categoryButtons[domeIndex]);
            ClickButton(card.categoryButtons[domeIndex]);
            yield return TourEditorRegression.Seconds(0.4);
            if (card.Step != 2 || browsed != 1 || card.SelectedEntryId != "dlt_dome") problems.Add("连点类别：Step=" + card.Step + " 浏览次数=" + browsed + " 选中=" + card.SelectedEntryId);
            if (!card.tagRoot.activeSelf || card.tagText.text != dome.category || card.headText.text != dome.question) problems.Add("第 2 步标签 / 问句：" + card.tagText.text + " / " + card.headText.text);
            if (Math.Abs(card.Deadline - (fake.Now + 10.0)) > 0.01) problems.Add("截止时间没有顺延：" + (card.Deadline - fake.Now).ToString("0.0") + " s");
            if (!card.acceptButton.gameObject.activeSelf || !card.backButton.gameObject.activeSelf || card.headIcon.gameObject.activeSelf) problems.Add("第 2 步应有「问这个」「换一类」、没有题头图标");
            problems.AddRange(FrameIs(card, InvitationCard.StarterStep2Position, InvitationCard.StarterStep2Size, "起始第 2 步"));
            problems.AddRange(IconLabelProblems(card, "起始第 2 步"));
            glyphTexts.AddRange(CardTexts(card));
            report.AddRange(TourEditorRegression.CheckButtons("ABC 起始卡第 2 步"));
            TourEditorRegression.PanelShot("305_ABC_起始卡第2步");
            fake.Advance(3.0);
            ClickButton(card.backButton);
            yield return TourEditorRegression.Frames(2);
            if (card.Step != 1 || card.SelectedEntryId != "" || Math.Abs(card.Deadline - (fake.Now + 10.0)) > 0.01) problems.Add("「换一类」：Step=" + card.Step + " 选中=" + card.SelectedEntryId);
            problems.AddRange(FrameIs(card, InvitationCard.MainPosition, InvitationCard.MainSize, "换一类后"));
            // 「问这个」连点：Closed 只触发 1 次；终态之后点「跳过」不变
            ClickButton(card.categoryButtons[0]);
            yield return TourEditorRegression.Frames(1);
            ClickButton(card.acceptButton);
            ClickButton(card.acceptButton);
            card.OnAcceptClicked();
            yield return TourEditorRegression.Frames(1);
            if (closedCount != 1 || card.LastOutcome != InvitationCard.OutcomeAccept || card.Showing) problems.Add("连点「问这个」：Closed " + closedCount + " 次，终态 " + card.LastOutcome);
            card.OnSkipClicked();
            card.OnCategoryClicked("1");
            if (closedCount != 1 || card.LastOutcome != InvitationCard.OutcomeAccept) problems.Add("终态之后点「跳过」改了终态：" + card.LastOutcome);
            report.Add(Line(problems.Count == 0, "卡片界面：类别连点只进第 2 步一次（标签、问句、截止时间顺延）；「换一类」回第 1 步；「问这个」连点只收一次；终态之后再点不生效", problems));

            // 追问卡：Panel（问答面板开着）和 Main 的位置、尺寸；40 字问句两行不截断；到截止时间点「问这个」按超时
            problems = new List<string>();
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            card.ShowFollowup(LongFollowup, "t11_d", fake.Now + 10.0, InvitationCard.Placement.Panel);
            yield return TourEditorRegression.Seconds(0.4);
            problems.AddRange(FrameIs(card, InvitationCard.PanelPosition, InvitationCard.PanelSize, "追问 Panel"));
            problems.AddRange(IconLabelProblems(card, "追问 Panel"));
            problems.AddRange(QuestionFits(card, "追问 Panel"));
            if (!card.tagRoot.activeSelf || card.tagText.text != InvitationCard.FollowupTag || card.noteText.gameObject.activeSelf) problems.Add("Panel 卡：应有「接着问」标签、没有说明文字");
            if (card.skipButton.gameObject.activeSelf || LabelOf(card.closeButton) != InvitationCard.DeclineLabel) problems.Add("Panel 卡：不该有「跳过」，关闭按钮应叫「不用了」：" + LabelOf(card.closeButton)); // 追问卡换一个（2026-10-28）
            glyphTexts.AddRange(CardTexts(card));
            var panelLines = view != null ? TourEditorRegression.CheckButtons("ABC 追问卡（问答面板下方）", view.transform) : new List<string> { "FAIL 找不到问答面板" };
            report.AddRange(panelLines);
            foreach (string l in panelLines)
                if (l.StartsWith("INFO") && l.Contains("Invite")) problems.Add("卡片按钮被问答面板挡住：" + l);
            TourEditorRegression.PanelShot("306_ABC_追问卡_面板下方");
            card.Cancel("test");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            card.ShowFollowup(LongFollowup, "t11_e", fake.Now + 10.0, InvitationCard.Placement.Main);
            yield return TourEditorRegression.Seconds(0.4);
            problems.AddRange(FrameIs(card, InvitationCard.MainPosition, InvitationCard.MainSize, "追问 Main"));
            problems.AddRange(IconLabelProblems(card, "追问 Main"));
            problems.AddRange(QuestionFits(card, "追问 Main"));
            if (card.noteText.gameObject.activeSelf || card.skipButton.gameObject.activeSelf) problems.Add("Main 卡：没恢复时不该有说明行、不该有「跳过」"); // 追问卡换一个（2026-10-28）
            glyphTexts.AddRange(CardTexts(card));
            report.AddRange(TourEditorRegression.CheckButtons("ABC 追问卡（主界面）"));
            TourEditorRegression.PanelShot("307_ABC_追问卡_主界面");
            fake.Advance(10.0);
            ClickButton(card.acceptButton);
            yield return TourEditorRegression.Frames(1);
            if (card.LastOutcome != InvitationCard.OutcomeTimeout) problems.Add("到截止时间点「问这个」应按超时：" + card.LastOutcome);
            report.Add(Line(problems.Count == 0, "卡片界面：追问卡在问答面板下方 (0,-522) 1040×176、主界面 (0,-455) 1040×240；40 字问句两行内显示完整；到截止时间点「问这个」按超时", problems));

            var missing = MissingGlyphs(glyphTexts);
            report.Add(Line(missing.Count == 0, "卡片界面：四种状态的文字都在 Full 字体里", missing));
            card.Closed -= onClosed;
            card.CategoryBrowsed -= onBrowsed;
            EndC(server);
            yield return TourEditorRegression.Frames(2);
        }

        static string LabelOf(Button button)
        {
            if (button == null) return "";
            var t = button.transform.Find("Label");
            var label = t != null ? t.GetComponent<TMP_Text>() : button.GetComponentInChildren<TMP_Text>(true);
            return label != null ? label.text : "";
        }

        static List<string> FrameIs(InvitationCard card, Vector2 position, Vector2 size, string state)
        {
            var problems = new List<string>();
            if (Vector2.Distance(card.frame.anchoredPosition, position) > 0.5f || Vector2.Distance(card.frame.sizeDelta, size) > 0.5f)
                problems.Add(state + "：位置 " + card.frame.anchoredPosition + " 尺寸 " + card.frame.sizeDelta + "（应为 " + position + "，" + size + "）");
            return problems;
        }

        static List<string> QuestionFits(InvitationCard card, string state)
        {
            var problems = new List<string>();
            var head = card.headText;
            head.ForceMeshUpdate();
            if (head.isTextTruncated || head.textInfo.lineCount > 2 || head.text != LongFollowup) problems.Add(state + "：40 字问句截断或超过两行（行数 " + head.textInfo.lineCount + "，字号 " + head.fontSize + "）");
            return problems;
        }

        /// <summary>带图标的按钮：图标与文字不重叠（隔 ≥ 8）、文字框放得下文字、整体不出按钮。</summary>
        static List<string> IconLabelProblems(InvitationCard card, string state)
        {
            var problems = new List<string>();
            foreach (var b in card.card.GetComponentsInChildren<Button>(false))
            {
                var icon = b.transform.Find("Icon") as RectTransform;
                var labelT = b.transform.Find("Label");
                if (icon == null || labelT == null) continue;
                var label = labelT.GetComponent<TMP_Text>();
                var lr = label.rectTransform;
                float textWidth = label.GetPreferredValues(label.text).x;
                float iconLeft = icon.anchoredPosition.x - icon.sizeDelta.x / 2f, iconRight = icon.anchoredPosition.x + icon.sizeDelta.x / 2f;
                float textLeft = lr.anchoredPosition.x - textWidth / 2f, textRight = lr.anchoredPosition.x + textWidth / 2f;
                float half = ((RectTransform)b.transform).sizeDelta.x / 2f;
                if (lr.sizeDelta.x + 0.5f < textWidth || textLeft - iconRight < 8f || iconLeft < -half || textRight > half)
                    problems.Add(state + " " + b.name + "「" + label.text + "」：图标 " + iconLeft.ToString("0") + "～" + iconRight.ToString("0") + "，文字 " + textLeft.ToString("0") + "～" + textRight.ToString("0") + "，文字框宽 " + lr.sizeDelta.x.ToString("0") + "，按钮半宽 " + half.ToString("0"));
            }
            return problems;
        }

        static IEnumerable<string> CardTexts(InvitationCard card)
        {
            return card.card.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text);
        }

        // ---------------------------------------------------------------- 任务 12：控制与作废路径

        /// <summary>
        /// 本站先问一个问题（问答面板里发送、等回答、关面板），之后的机会走追问路径。关面板算本轮结束会准备一条追问：
        /// 等它准备完、到时间出卡，再收掉（cancel 不记已跳过 / 没接受），让调用者从「没有卡」开始。
        /// </summary>
        static IEnumerable<object> AskOnce(QAPanelController qa, SupportController support, FakeClock fake, string text)
        {
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            qa.questionInput.text = text;
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            fake.Advance(2.0);
            yield return TourEditorRegression.Frames(3);
            if (support.card.Showing) support.card.Cancel("test");
            yield return TourEditorRegression.Frames(1);
        }

        /// <summary>直接给一次讲解结束的机会（本站已有提问 → 追问路径），等准备完、到时间（内容结束 + 1 s）后检查显示。</summary>
        static IEnumerable<object> FollowupOpportunity(SupportController support, FakeClock fake)
        {
            support.OnOpportunity(SupportController.KindNarrationEnd, null);
            yield return TourEditorRegression.Frames(1);
            for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            fake.Advance(2.0);
            yield return TourEditorRegression.Frames(3);
        }

        /// <summary>换到某个地点并停掉自动播放的讲解（不让它自然结束）。</summary>
        static IEnumerable<object> GoTo(string placeId)
        {
            if (RegionController.Instance.CurrentPlaceId.Length > 0) RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate(placeId, "test");
            yield return TourEditorRegression.Frames(2);
            NarrationTracker.Instance.Stop("test");
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunCardActions(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartC("P003", out server);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var controls = UnityEngine.Object.FindObjectOfType<InvitationControls>(true);
            if (support == null || support.card == null || qa == null || controls == null)
            {
                report.Add(Line(false, "卡片操作", new[] { "缺少 SupportController / 卡片 / 问答 / 限制提示条" }));
                EndC(server);
                yield break;
            }
            var card = support.card;
            var session = ResearchSession.Current;
            int mark = ResearchLog.Mark;

            // 跳过起始卡：3 条都记已跳过，本站以后不再有起始卡（no_new_content）
            var problems = new List<string>();
            foreach (var w in GoTo("seu_mei_01")) yield return w;
            var mei = session.Places.Get("seu_mei_01");
            support.OnOpportunity(SupportController.KindNarrationEnd, null);
            fake.Advance(5.1);
            yield return TourEditorRegression.Frames(2);
            if (!card.Showing || card.CurrentKind != InvitationCard.Kind.Starter) problems.Add("没出起始卡：" + support.LastMainReason);
            ClickButton(card.skipButton);
            yield return TourEditorRegression.Frames(1);
            if (card.Showing || card.LastOutcome != InvitationCard.OutcomeSkip || mei.StarterSkipped.Count != 3) problems.Add("跳过起始卡：终态 " + card.LastOutcome + "，已跳过 " + string.Join(",", mei.StarterSkipped.ToArray()));
            support.OnOpportunity(SupportController.KindNarrationEnd, null);
            fake.Advance(5.1);
            yield return TourEditorRegression.Frames(2);
            if (card.Showing || support.LastMainReason != SupportRules.NoNewContent) problems.Add("跳过后再有机会应是 no_new_content：" + support.LastMainReason + " 出卡=" + card.Showing);
            report.Add(Line(problems.Count == 0, "卡片操作：跳过起始卡 → 3 条都记已跳过，本站以后不再推起始问题（no_new_content）", problems));

            // 跳过追问卡 → 记已跳过；再给同一问句 → duplicate_risk
            problems = new List<string>();
            foreach (var w in GoTo("seu_dlt_01")) yield return w;
            var dlt = session.Places.Get("seu_dlt_01");
            foreach (var w in AskOnce(qa, support, fake, "测试问题 1")) yield return w;
            server.FixedQuestion = "测试固定追问一：穹顶的颜色有什么讲究";
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            string q1 = card.FollowupQuestion;
            if (!card.Showing || card.CurrentKind != InvitationCard.Kind.Followup || !q1.StartsWith("测试固定追问一")) problems.Add("没出追问卡：" + support.LastMainReason + " " + q1);
            card.OnSkipClicked(); // 追问卡换一个（2026-10-28）：追问卡上不再有「跳过」按钮，规则保留（「换一个」也把问句记进已跳过）
            yield return TourEditorRegression.Frames(1);
            if (!dlt.SkippedQuestions.Contains(q1)) problems.Add("跳过的追问没记进已跳过：" + string.Join(",", dlt.SkippedQuestions.ToArray()));
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            if (card.Showing || support.LastMainReason != SupportRules.DuplicateRisk) problems.Add("同一问句再来应是 duplicate_risk：" + support.LastMainReason);
            report.Add(Line(problems.Count == 0, "卡片操作：跳过追问卡（规则，按钮已去掉）→ 问句记已跳过；之后追问助手给同一问句 → duplicate_risk，不显示", problems));

            // 关闭追问卡 → 记显示过没接受，写进下一次请求；同一问句可以再显示
            problems = new List<string>();
            server.FixedQuestion = "测试固定追问二：礼堂的窗户朝向哪边";
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            string q2 = card.FollowupQuestion;
            ClickButton(card.closeButton);
            yield return TourEditorRegression.Frames(1);
            if (card.LastOutcome != InvitationCard.OutcomeClose || !dlt.ShownNotAccepted.Contains(q2) || dlt.SkippedQuestions.Contains(q2)) problems.Add("关闭：终态 " + card.LastOutcome + "，没接受 " + string.Join(",", dlt.ShownNotAccepted.ToArray()));
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            var bodies = server.BodiesTo(TestFollowupChatId);
            string lastBody = bodies.Count > 0 ? bodies[bodies.Count - 1] : "";
            if (!lastBody.Contains("显示过但游客没接受的推荐问题：") || !lastBody.Contains(q2.TrimEnd('？'))) problems.Add("下一次请求里没有「显示过但游客没接受」的这条问句");
            if (!card.Showing || card.FollowupQuestion != q2) problems.Add("关闭过的问句应能再显示：" + support.LastMainReason + " " + card.FollowupQuestion);
            report.Add(Line(problems.Count == 0, "卡片操作：关闭追问卡 → 记显示过没接受（不排除），写进下一次追问请求；同一问句可以再显示", problems));

            // 卡片上「暂停本站邀请」→ 本站暂停、限制提示条出现
            problems = new List<string>();
            card.OnPauseSiteClicked(); // 追问卡换一个（2026-10-28）：卡片上不再有这个按钮，方法和限制提示条保留
            yield return TourEditorRegression.Frames(3);
            if (card.Showing || card.LastReason != InvitationCard.ReasonSitePause || !dlt.SitePaused || LastOf(mark, "site_pause").Length == 0) problems.Add("暂停本站：卡 " + card.LastReason + "，暂停 " + dlt.SitePaused);
            if (!controls.Showing) problems.Add("限制提示条没出现");
            // 准备进行中暂停（直接调 PauseSite）：准备作废，假服务器晚到的回答不显示
            ClickButton(controls.resumeSiteButton);
            yield return TourEditorRegression.Frames(2);
            for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            fake.Advance(2.0);
            yield return TourEditorRegression.Frames(3);
            if (card.Showing) card.Cancel("test");
            server.FollowupMode = "hang";
            int before = ResearchLog.Mark;
            support.OnOpportunity(SupportController.KindNarrationEnd, null);
            yield return TourEditorRegression.Frames(2);
            bool wasPreparing = support.PreparingFollowup;
            support.PauseSite();
            yield return TourEditorRegression.Frames(1);
            server.ReleaseHeld();
            server.FollowupMode = "ok";
            yield return TourEditorRegression.Seconds(0.5);
            fake.Advance(3.0);
            yield return TourEditorRegression.Frames(3);
            if (!wasPreparing || FieldValue(LastOf(before, "support_cancelled"), "reason") != SupportRules.SitePaused) problems.Add("准备中暂停应作废准备：准备中=" + wasPreparing + " " + LastOf(before, "support_cancelled"));
            if (card.Showing || CountType(before, "invitation_shown") != 0) problems.Add("暂停后晚到的追问不应显示");
            report.Add(Line(problems.Count == 0, "卡片操作：「暂停本站邀请」（方法，按钮已去掉）→ 本站暂停、限制提示条出现；准备中暂停 → 准备作废（site_paused），晚到的回答不显示", problems));

            // 「恢复本站邀请」→ 1 次 site_resume 机会
            problems = new List<string>();
            int resumeMark = ResearchLog.Mark;
            ClickButton(controls.resumeSiteButton);
            ClickButton(controls.resumeSiteButton);
            yield return TourEditorRegression.Frames(2);
            int resumes = ResearchLog.Since(resumeMark).Count(l => l.Contains("\"type\":\"support_opportunity\"") && FieldValue(l, "kind") == SupportController.KindSiteResume);
            if (dlt.SitePaused || resumes != 1) problems.Add("恢复：暂停 " + dlt.SitePaused + "，site_resume 机会 " + resumes + " 次");
            for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            fake.Advance(2.0);
            yield return TourEditorRegression.Frames(3);
            if (!card.Showing) problems.Add("恢复后的机会应能出卡：" + support.LastMainReason);
            report.Add(Line(problems.Count == 0, "卡片操作：「恢复本站邀请」（连点两次）→ 只产生 1 次 site_resume 机会，可以出卡", problems));

            // 「全程安静」→ 换站后讲解结束也没有卡；「取消安静」不产生机会
            problems = new List<string>();
            card.OnQuietClicked(); // 追问卡换一个（2026-10-28）：卡片上不再有这个按钮，方法保留
            yield return TourEditorRegression.Frames(2);
            if (card.Showing || !session.GlobalQuiet || !controls.Showing) problems.Add("全程安静：安静 " + session.GlobalQuiet + "，提示条 " + controls.Showing);
            RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_qian_01", "test");
            yield return TourEditorRegression.Frames(2);
            var narration = NarrationManager.Instance;
            narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
            int quietMark = ResearchLog.Mark;
            yield return TourEditorRegression.Seconds(0.8);
            fake.Advance(6.0);
            yield return TourEditorRegression.Frames(3);
            string check = LastOf(quietMark, "support_display_check");
            if (CountType(quietMark, "support_opportunity") != 1 || FieldValue(check, "mainReason") != SupportRules.GlobalQuiet || card.Showing) problems.Add("换站后讲解结束：机会 " + CountType(quietMark, "support_opportunity") + " 次，" + check);
            int opportunities = CountType(quietMark, "support_opportunity");
            ClickButton(controls.unquietButton);
            yield return TourEditorRegression.Frames(2);
            fake.Advance(6.0);
            yield return TourEditorRegression.Frames(2);
            if (session.GlobalQuiet || CountType(quietMark, "support_opportunity") != opportunities || card.Showing) problems.Add("取消安静：安静 " + session.GlobalQuiet + "，不应产生机会");
            report.Add(Line(problems.Count == 0, "卡片操作：「全程安静」→ 换站后讲解自然结束也只记 global_quiet、不出卡；「取消安静」只解除限制，不产生机会", problems));
            EndC(server);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunCancelLate(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartC("P003", out server);
            var tts = new TtsSpeed(0.01f, false);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            if (support == null || support.card == null || qa == null || view == null || view.voiceInput == null)
            {
                report.Add(Line(false, "作废与迟到", new[] { "缺少 SupportController / 卡片 / 问答 / 语音输入" }));
                tts.Dispose();
                EndC(server);
                yield break;
            }
            var card = support.card;
            foreach (var w in GoTo("seu_dlt_01")) yield return w;
            foreach (var w in AskOnce(qa, support, fake, "测试问题 1")) yield return w;

            // 每种情况：假服务器挂起，准备进行中做一个动作 → 作废原因；放行后不显示（不回调或记 stale）
            var problems = new List<string>();
            // 追问卡常驻（2026-10-24）：点输入框、语音输入不再作废准备，只剩新提问、离开、停止、进后台
            var cases = new[] { "question_started", SupportRules.Left, SupportRules.Stopped, SupportRules.NotInteractive };
            foreach (string expected in cases)
            {
                server.FollowupMode = "hang";
                if (expected == "question_started")
                {
                    PanelManager.Instance.Open(PanelManager.QaId);
                    yield return TourEditorRegression.Seconds(0.3);
                }
                int caseMark = ResearchLog.Mark;
                support.OnOpportunity(SupportController.KindNarrationEnd, null);
                yield return TourEditorRegression.Frames(2);
                bool wasPreparing = support.PreparingFollowup;
                string prepId = FieldValue(LastOf(caseMark, "support_prepare_start"), "prepId");
                if (expected == "question_started") { qa.questionInput.text = "测试问题 2"; qa.SendQuestion(); }
                else if (expected == SupportRules.Left) RegionController.Instance.Leave("user_leave");
                else if (expected == SupportRules.Stopped) ResearchFlow.Instance.OnStopClicked();
                else if (expected == SupportRules.NotInteractive) ResearchFlow.Instance.SimulatePause(true);
                yield return TourEditorRegression.Frames(3);
                string cancelled = ResearchLog.Since(caseMark).FirstOrDefault(l => l.Contains("\"type\":\"support_cancelled\"") && FieldValue(l, "prepId") == prepId) ?? "";
                // question_started：新问题的回答一显示就会开始准备它自己的追问（answer_shown），所以只看原来那次准备是否作废
                bool stillPreparing = expected != "question_started" && support.PreparingFollowup;
                if (!wasPreparing || FieldValue(cancelled, "reason") != expected || stillPreparing) problems.Add(expected + "：准备中=" + wasPreparing + "，作废记录 " + (cancelled.Length > 0 ? FieldValue(cancelled, "reason") : "没有"));
                // 收尾：回到「在大礼堂、没有面板、没有准备」
                if (expected == SupportRules.NotInteractive) ResearchFlow.Instance.SimulatePause(false);
                if (expected == "question_started") for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
                if (PanelManager.Instance.CurrentId != "") PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
                support.CancelAll("test");
                server.ReleaseHeld();
                server.FollowupMode = "ok";
                yield return TourEditorRegression.Seconds(0.5);
                fake.Advance(3.0);
                yield return TourEditorRegression.Frames(3);
                string result = ResearchLog.Since(caseMark).FirstOrDefault(l => l.Contains("\"type\":\"support_prepare_result\"") && FieldValue(l, "prepId") == prepId) ?? "";
                if (card.Showing || CountType(caseMark, "invitation_shown") != 0 || (result.Length > 0 && FieldValue(result, "result") != "stale")) problems.Add(expected + "：放行后不应显示（准备结果 " + FieldValue(result, "result") + "）");
                if (RegionController.Instance.CurrentPlaceId != "seu_dlt_01") foreach (var w in GoTo("seu_dlt_01")) yield return w;
            }
            report.Add(Line(problems.Count == 0, "作废与迟到：准备中发新问题 / 离开地点 / 停止 / 进后台 → 各自的原因作废；假服务器放行后不显示", problems));

            // 卡片显示中（常驻）：主界面的卡打开详情 → 挪到面板下方；关掉 → 回主界面；点输入框 → 还在；新回答的追问顶替旧卡；结束对话 → 收起（10-30）
            problems = new List<string>();
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            if (!card.Showing || card.CurrentPlacement != InvitationCard.Placement.Main) problems.Add("没在主界面出卡：" + support.LastMainReason);
            PanelManager.Instance.Open(PanelManager.DetailId);
            yield return TourEditorRegression.Seconds(0.3);
            if (!card.Showing || card.CurrentPlacement != InvitationCard.Placement.Panel) problems.Add("打开详情：卡应留着并挪到面板下方：" + card.Showing + " " + card.CurrentPlacement + " " + card.LastReason);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            if (!card.Showing || card.CurrentPlacement != InvitationCard.Placement.Main) problems.Add("关掉详情：卡应回到主界面：" + card.Showing + " " + card.CurrentPlacement);
            fake.Advance(60.0);
            yield return TourEditorRegression.Frames(3);
            if (!card.Showing) problems.Add("60 s 后卡不应超时：" + card.LastOutcome);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            view.questionInput.onSelect.Invoke("");
            yield return TourEditorRegression.Frames(3);
            if (!card.Showing) problems.Add("点输入框后卡不应收起：" + card.LastReason);
            string oldInvitation = card.InvitationId;
            qa.questionInput.text = "测试问题 3";
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            for (int i = 0; i < 1200 && card.InvitationId == oldInvitation; i++)
            {
                if (i % 20 == 19) fake.Advance(1.0);
                yield return TourEditorRegression.Frames(1);
            }
            if (!card.Showing || card.InvitationId == oldInvitation || card.CurrentPlacement != InvitationCard.Placement.Chat) problems.Add("新回答的追问应顶替旧卡、在叮东右侧（叮东对话问答 2026-10-25，原为面板下方）：" + card.Showing + " " + card.CurrentPlacement + " " + support.LastMainReason);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            if (card.Showing || card.LastOutcome != InvitationCard.OutcomeCancel || card.LastReason != InvitationCard.ReasonPanelClosed) problems.Add("结束对话：卡应收起（cancel panel_closed，10-30）：" + card.Showing + " " + card.CurrentPlacement + " " + card.LastOutcome + "/" + card.LastReason);
            report.Add(Line(problems.Count == 0, "追问卡常驻：开关详情只换位置、点输入框不收起、不超时；新回答的追问顶替旧卡；结束对话收起（cancel panel_closed）", problems));
            tts.Dispose();
            EndC(server);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunRevisitIsolation(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartC("P003", out server);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var controls = UnityEngine.Object.FindObjectOfType<InvitationControls>(true);
            if (support == null || support.card == null || qa == null || controls == null)
            {
                report.Add(Line(false, "重访与人员隔离", new[] { "缺少 SupportController / 卡片 / 问答 / 限制提示条" }));
                EndC(server);
                yield break;
            }
            var card = support.card;
            var session = ResearchSession.Current;

            // 大礼堂问 2 轮 → 去梅庵 → 回大礼堂：对话保留、讲解重播；讲解自然结束走追问，请求含 T1、T2
            var problems = new List<string>();
            foreach (var w in GoTo("seu_dlt_01")) yield return w;
            foreach (var w in AskOnce(qa, support, fake, "测试问题 1")) yield return w;
            foreach (var w in AskOnce(qa, support, fake, "测试问题 2")) yield return w;
            foreach (var w in GoTo("seu_mei_01")) yield return w;
            RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Seconds(0.3);
            var dlt = session.Places.Get("seu_dlt_01");
            if (dlt.Turns.Count != 2 || dlt.VisitCount != 2) problems.Add("重访：对话 " + dlt.Turns.Count + " 轮，访问 " + dlt.VisitCount + " 次");
            if (NarrationPlayback.State != NarrationState.Playing) problems.Add("重访时讲解应重新播放：" + NarrationPlayback.State);
            int requests = server.BodiesTo(TestFollowupChatId).Count;
            int mark = ResearchLog.Mark;
            var narration = NarrationManager.Instance;
            narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
            yield return TourEditorRegression.Seconds(0.8);
            for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            var bodies = server.BodiesTo(TestFollowupChatId);
            string opp = LastOf(mark, "support_opportunity");
            if (FieldValue(opp, "kind") != SupportController.KindNarrationEnd || FieldValue(opp, "branch") != SupportRules.BranchFollowup) problems.Add("讲解自然结束应走追问路径：" + opp);
            if (bodies.Count != requests + 1 || !bodies[bodies.Count - 1].Contains("[T1] 游客问：测试问题 1") || !bodies[bodies.Count - 1].Contains("[T2] 游客问：测试问题 2")) problems.Add("追问请求应含 T1、T2（请求 " + (bodies.Count - requests) + " 次）");
            fake.Advance(2.0);
            yield return TourEditorRegression.Frames(3);
            if (!card.Showing) problems.Add("重访后的追问应能出卡：" + support.LastMainReason);
            if (card.Showing) card.Cancel("test");
            report.Add(Line(problems.Count == 0, "重访与人员隔离：大礼堂问 2 轮 → 去梅庵 → 回来，对话保留 2 轮、讲解重播；讲解自然结束走追问，请求含 T1、T2", problems));

            // 本站暂停跨重访保持
            problems = new List<string>();
            support.PauseSite();
            foreach (var w in GoTo("seu_mei_01")) yield return w;
            foreach (var w in GoTo("seu_dlt_01")) yield return w;
            yield return TourEditorRegression.Frames(2);
            if (!dlt.SitePaused || !controls.Showing) problems.Add("重访后本站暂停应保持：暂停 " + dlt.SitePaused + "，提示条 " + controls.Showing);
            support.OnOpportunity(SupportController.KindNarrationEnd, null);
            yield return TourEditorRegression.Frames(1);
            if (support.LastMainReason != SupportRules.SitePaused) problems.Add("暂停的站有机会应当场结束（site_paused）：" + support.LastMainReason);
            report.Add(Line(problems.Count == 0, "重访与人员隔离：本站暂停跨重访保持（提示条在、机会当场结束）", problems));

            // 结束会话后开新会话：所有地点没有对话、没有暂停，没有全程安静
            problems = new List<string>();
            support.SetQuiet(true);
            var old = session;
            EndC(server);
            yield return TourEditorRegression.Frames(2);
            fake = StartC("P007", out server);
            yield return TourEditorRegression.Frames(3);
            var fresh = ResearchSession.Current;
            if (fresh == null || fresh == old || fresh.Condition != TourMode.C) problems.Add("新会话没开起来");
            else
            {
                foreach (string placeId in new[] { "seu_dlt_01", "seu_mei_01" })
                {
                    var p = fresh.Places.Get(placeId);
                    if (p.Turns.Count != 0 || p.SitePaused || p.SkippedQuestions.Count != 0 || p.ShownNotAccepted.Count != 0 || p.StarterAsked.Count != 0) problems.Add(placeId + " 带进了上一位的状态");
                }
                if (fresh.GlobalQuiet) problems.Add("带进了上一位的全程安静");
                var s2 = SupportController.Instance;
                if (s2 == null || s2 == support || s2.HasPendingStarter || s2.PreparingFollowup) problems.Add("新会话的 SupportController 不是新的或有残留");
                foreach (var w in GoTo("seu_dlt_01")) yield return w;
                yield return TourEditorRegression.Frames(2);
                if (controls.Showing || (s2 != null && s2.card.Showing)) problems.Add("新会话里出现了限制提示条或卡片");
            }
            report.Add(Line(problems.Count == 0, "重访与人员隔离：结束会话后开新会话，所有地点没有对话、暂停、跳过记录，没有全程安静，SupportController 是新的", problems));
            EndC(server);
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 13：练习

        static string LocationText()
        {
            var ui = UnityEngine.Object.FindObjectOfType<DebugLocationUI>(true);
            return ui != null && ui.textUI != null ? ui.textUI.text : "";
        }

        static int VisibleNavCount()
        {
            float width;
            return NavLayout(out width).Values.Count(v => v.Key);
        }

        static IEnumerator RunPractice(List<string> report)
        {
            var config = ResearchConfig.Load();
            var flow = ResearchFlow.Instance;
            var panel = flow != null ? flow.startPanel : null;
            var picker = UnityEngine.Object.FindObjectOfType<PracticePicker>(true);
            var hint = UnityEngine.Object.FindObjectOfType<SearchHint>(true);
            var endRow = UnityEngine.Object.FindObjectOfType<EndTourRow>(true);
            var bar = UnityEngine.Object.FindObjectOfType<TourStatusBar>(true);
            if (config == null || panel == null || panel.practiceButton == null || picker == null || picker.pickButton == null || hint == null || endRow == null || endRow.endLabel == null || bar == null)
            {
                report.Add(Line(false, "练习", new[] { "缺少配置 / 开始页「开始练习」/ PracticePicker / SearchHint / EndTourRow（endLabel）/ 状态条" }));
                yield break;
            }
            var practice = config.Data.practice;
            foreach (var pair in new[] { new KeyValuePair<string, TourMode>("001", TourMode.A), new KeyValuePair<string, TourMode>("002", TourMode.B), new KeyValuePair<string, TourMode>("003", TourMode.C) })
            {
                TourMode mode = pair.Value;
                string tag = mode + " 组";
                ResearchTestKit.ResetAll();
                ResearchTestKit.AllowPopups();
                string root = "Library/TourResearchTestStart/practice_" + mode + "_" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
                ResearchLog.RootOverride = root;
                ResearchAllocation.TestOverride = TestTableV2();
                var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
                var server = UseFakeRagflow(qa);
                var fake = new FakeClock { Now = ResearchClock.Now };
                ResearchClock.Current = fake;
                flow.ShowStartPage();
                yield return TourEditorRegression.Frames(2);
                TypeDigits(panel, pair.Key);
                ClickButton(panel.consentYesButton);
                yield return TourEditorRegression.Frames(2);

                // 开始练习：练习会话、日志在 practice/ 下、按组的新手引导打开
                var problems = new List<string>();
                ClickButton(panel.practiceButton);
                yield return TourEditorRegression.Frames(3);
                var session = ResearchSession.Current;
                if (session == null || !session.IsPractice || session.Condition != mode || !session.ExtraConsent) problems.Add("练习会话：" + (session == null ? "没有" : session.Condition + " practice=" + session.IsPractice + " consent=" + session.ExtraConsent));
                else
                {
                    if (!System.IO.Directory.Exists(System.IO.Path.Combine(root, "practice", session.SessionId)) || System.IO.Directory.Exists(System.IO.Path.Combine(root, session.SessionId))) problems.Add("日志应只写在 practice/" + session.SessionId);
                    if (PanelManager.Instance.CurrentId != PanelManager.HelpId) problems.Add("新手引导没打开：" + PanelManager.Instance.CurrentId);
                    if (RegionController.Instance.CurrentPlaceId.Length != 0) problems.Add("新手引导开着时不该进入练习点（讲解会被错过）");
                }
                report.Add(Line(problems.Count == 0, tag + "练习：开始页点「开始练习」→ 练习会话（条件按分组表、同意照选），日志只写在 practice/ 下，先打开新手引导", problems));
                if (session == null) { UseRealQaConfig(server); continue; }

                // 关掉新手引导 → 自动进入练习点、讲解从头播；状态条「练习中：练习点」；导航栏 A 2 个、B / C 3 个
                problems = new List<string>();
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
                if (RegionController.Instance.CurrentPlaceId != practice.placeId) problems.Add("地点：" + RegionController.Instance.CurrentPlaceId);
                if (NarrationPlayback.State != NarrationState.Playing || NarrationManager.Instance.currentClip == null || NarrationManager.Instance.currentText != practice.narrationText) problems.Add("练习讲解没在播：" + NarrationPlayback.State);
                if (AppContext.I.CurrentLandmarkName != practice.qaLandmarkName) problems.Add("问答用的地标名：" + AppContext.I.CurrentLandmarkName);
                if (LocationText() != "练习中：" + practice.name) problems.Add("状态条：" + LocationText());
                var icon = bar.statusIcon as Image;
                if (icon == null || bar.theme == null || icon.sprite != bar.theme.FindIcon("school")) problems.Add("状态条图标不是 school");
                int nav = VisibleNavCount();
                if (nav != (mode == TourMode.C ? 3 : 2)) problems.Add("导航栏 " + nav + " 个按钮"); // B 组详情资料卡（2026-10-28）：B 组练习和 A 组一样只有讲解、设置
                if (mode == TourMode.C) TourEditorRegression.PanelShot("308_ABC_练习点_C组");
                report.Add(Line(problems.Count == 0, tag + "练习：关掉新手引导后自动进入练习点、从头播练习讲解，状态条「练习中：练习点」、图标 school，导航栏 " + (mode == TourMode.C ? "3" : "2") + " 个按钮", problems));

                // 离开后只有练习点选择卡（SearchHint 不出现）；点它回到练习点
                problems = new List<string>();
                RegionController.Instance.Leave("user_leave");
                yield return TourEditorRegression.Seconds(0.5);
                if (!picker.IsShowing || hint.IsShowing) problems.Add("离开后：练习点卡 " + picker.IsShowing + "，四站选择卡 " + hint.IsShowing);
                if (bar.statusIcon is Image && ((Image)bar.statusIcon).sprite == bar.theme.FindIcon("school")) problems.Add("离开后状态条图标没换回来");
                ClickButton(picker.pickButton);
                yield return TourEditorRegression.Seconds(0.3);
                if (RegionController.Instance.CurrentPlaceId != practice.placeId || picker.IsShowing) problems.Add("点练习点卡没进入练习点");
                bool entered = RegionController.Instance.Activate("seu_dlt_01", "test");
                if (entered || RegionController.Instance.CurrentPlaceId != practice.placeId) problems.Add("练习会话里不该能进入四站");
                report.Add(Line(problems.Count == 0, tag + "练习：离开后只出现「练习点」一张卡（四站选择卡不出现），点它回到练习点；练习会话里不能进入四站", problems));

                if (mode == TourMode.C)
                {
                    // C：讲解结束 5 s 后起始卡列出练习的 2 个类别；问一个问题、读完后出现固定练习追问卡，不请求追问助手
                    problems = new List<string>();
                    var support = SupportController.Instance;
                    var card = support != null ? support.card : null;
                    var narration = NarrationManager.Instance;
                    narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
                    yield return TourEditorRegression.Seconds(0.8);
                    fake.Advance(5.1);
                    yield return TourEditorRegression.Frames(3);
                    if (card == null || !card.Showing || card.CurrentKind != InvitationCard.Kind.Starter || card.Starters.Count != 2 || card.Starters[0].category != practice.starters[0].category || card.Starters[1].category != practice.starters[1].category)
                        problems.Add("起始卡：" + (card == null ? "没有" : card.Showing + " " + string.Join(",", card.Starters.Select(x => x.category).ToArray())) + " " + (support != null ? support.LastMainReason : ""));
                    if (card != null && card.Showing) card.Cancel("test");
                    int before = server.BodiesTo(TestFollowupChatId).Count;
                    int mark = ResearchLog.Mark;
                    foreach (var w in AskOnceKeep(qa, "测试练习问题")) yield return w;
                    for (int i = 0; i < 600 && support != null && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
                    fake.Advance(2.0);
                    yield return TourEditorRegression.Frames(3);
                    string result = LastOf(mark, "support_prepare_result");
                    if (card == null || !card.Showing || card.CurrentKind != InvitationCard.Kind.Followup || card.FollowupQuestion != practice.followupQuestion) problems.Add("固定练习追问卡：" + (card == null ? "没有" : card.Showing + " " + card.FollowupQuestion) + " " + (support != null ? support.LastMainReason : ""));
                    if (FieldValue(result, "scripted") != "true" || server.BodiesTo(TestFollowupChatId).Count != before) problems.Add("练习追问不该请求追问助手：" + result);
                    if (card != null && card.Showing) card.Cancel("test");
                    report.Add(Line(problems.Count == 0, "C 组练习：讲解结束 5 s 后起始卡列出练习的 2 个类别；问答读完后出现固定的练习追问卡（scripted=true），没有请求追问助手", problems));
                }

                // 「结束练习」→ 回到开始页，编号保留、同意复位
                problems = new List<string>();
                PanelManager.Instance.Open(PanelManager.SettingsId);
                yield return TourEditorRegression.Seconds(0.3);
                if (!endRow.gameObject.activeInHierarchy || endRow.endLabel.text != "结束练习") problems.Add("设置里应是「结束练习」：" + endRow.endLabel.text);
                ClickButton(endRow.endButton);
                yield return TourEditorRegression.Frames(2);
                if (endRow.confirmText == null || endRow.confirmText.text != "确定结束练习？") problems.Add("确认文字：" + (endRow.confirmText != null ? endRow.confirmText.text : "没有"));
                int endMark = ResearchLog.Mark;
                ClickButton(endRow.confirmButton);
                yield return TourEditorRegression.Frames(3);
                if (ResearchSession.Current != null || !flow.StartPageShowing) problems.Add("没回到开始页");
                if (panel.Code != pair.Key || panel.ExtraConsent) problems.Add("开始页：编号 " + panel.Code + "，同意 " + panel.ExtraConsent);
                if (!ResearchFlow.PracticedThisRun("P" + pair.Key)) problems.Add("PracticedThisRun 应为 true");
                report.Add(Line(problems.Count == 0, tag + "练习：「设置」里是「结束练习」（确认「确定结束练习？」），结束后回到开始页，编号保留、同意复位为不同意", problems));

                // 再点「开始参观」：正式会话，新手引导不再打开；正式会话里没有练习留下的对话、安静；session_start 记 practiceDone
                problems = new List<string>();
                int startMark = ResearchLog.Mark;
                ClickButton(panel.startButton);
                yield return TourEditorRegression.Frames(3);
                var formal = ResearchSession.Current;
                if (formal == null || formal.IsPractice || formal.Condition != mode) problems.Add("正式会话：" + (formal == null ? "没有" : formal.Condition + " practice=" + formal.IsPractice));
                else
                {
                    if (PanelManager.Instance.CurrentId == PanelManager.HelpId) problems.Add("练过的参与者不该再打开新手引导");
                    if (formal.GlobalQuiet || formal.Places.All.Any(p => p.Turns.Count > 0 || p.SitePaused)) problems.Add("正式会话带进了练习的状态");
                    string start = ResearchLog.Since(startMark).FirstOrDefault(l => l.Contains("\"type\":\"session_start\"")) ?? "";
                    if (FieldValue(start, "practiceDone") != "true") problems.Add("session_start 没记 practiceDone=true：" + start);
                    if (!System.IO.Directory.Exists(System.IO.Path.Combine(root, formal.SessionId))) problems.Add("正式会话日志不在正式目录");
                }
                report.Add(Line(problems.Count == 0, tag + "练习后开正式会话：新手引导不再打开，没有练习留下的对话 / 暂停 / 安静，session_start 记 practiceDone=true", problems));
                UseRealQaConfig(server);
            }
            ResearchAllocation.TestOverride = null;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        /// <summary>问答面板里问一个问题、等回答、关面板（关面板算本轮结束）。</summary>
        static IEnumerable<object> AskOnceKeep(QAPanelController qa, string text)
        {
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            qa.questionInput.text = text;
            qa.SendQuestion();
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
        }

        // ---------------------------------------------------------------- 任务 14：按组的新手引导

        static IEnumerator RunOnboarding(List<string> report)
        {
            var onboarding = UnityEngine.Object.FindObjectOfType<OnboardingPanel>(true);
            if (onboarding == null || onboarding.titleText == null || onboarding.line1Text == null || onboarding.line2Text == null)
            {
                report.Add(Line(false, "新手引导", new[] { "没有 OnboardingPanel 或文字引用" }));
                yield break;
            }
            string[] common = { "用手柄点按钮", "选择地标", "功能一览" };
            var cases = new[]
            {
                new KeyValuePair<TourMode, string[]>(TourMode.None, common),
                new KeyValuePair<TourMode, string[]>(TourMode.A, common.Concat(new[] { "讲解和停止" }).ToArray()),
                // B 组详情资料卡（2026-10-28）：B 组没有问答（与 A 组前 4 页相同），B、C、普通导览最后加「看详情资料」
                new KeyValuePair<TourMode, string[]>(TourMode.B, common.Concat(new[] { "讲解和停止", "看详情资料" }).ToArray()),
                new KeyValuePair<TourMode, string[]>(TourMode.C, common.Concat(new[] { "提问和停止", "推荐问题卡", "看详情资料" }).ToArray()),
                new KeyValuePair<TourMode, string[]>(TourMode.Demo, common.Concat(new[] { "提问和停止", "看详情资料" }).ToArray()),
            };
            var texts = new List<string>();
            foreach (var c in cases)
            {
                ResearchTestKit.ResetAll();
                ResearchTestKit.AllowPopups();
                yield return TourEditorRegression.Frames(2);
                if (c.Key == TourMode.None) PanelManager.Instance.Open(PanelManager.HelpId);
                else ResearchFlow.Instance.StartSession(c.Key, c.Key == TourMode.Demo ? "" : "P901");
                yield return TourEditorRegression.Seconds(0.3);
                var problems = new List<string>();
                if (!onboarding.gameObject.activeInHierarchy || PanelManager.Instance.CurrentId != PanelManager.HelpId) problems.Add("新手引导没打开");
                var titles = new List<string>();
                var allArts = new[] { onboarding.pages, onboarding.tourPagesA, onboarding.tourPagesB, onboarding.tourPagesC, onboarding.tourPagesDemo }
                    .Where(set => set != null).SelectMany(set => set).Where(p => p != null && p.illustration != null).Select(p => p.illustration).Distinct().ToList();
                int count = onboarding.PageCount;
                for (int i = 0; i < count; i++)
                {
                    var page = onboarding.ActivePages[i];
                    titles.Add(onboarding.titleText.text);
                    foreach (var t in new[] { onboarding.titleText, onboarding.line1Text, onboarding.line2Text })
                    {
                        texts.Add(t.text);
                        float width = t.GetPreferredValues(t.text).x;
                        if (t != onboarding.titleText && width > t.rectTransform.rect.width + 0.5f) problems.Add("第 " + (i + 1) + " 页一行放不下（" + width.ToString("0") + " > " + t.rectTransform.rect.width.ToString("0") + "）：" + t.text);
                        if (t == onboarding.titleText && t.font != null && !t.font.HasCharacters(t.text)) problems.Add("标题字体（静态子集）缺字：" + t.text);
                        if (t.text.Contains("看看话题")) problems.Add("第 " + (i + 1) + " 页还提「看看话题」");
                        if ((c.Key == TourMode.A || c.Key == TourMode.B) && t.text.Contains("问答")) problems.Add(c.Key + " 组第 " + (i + 1) + " 页提到了问答：" + t.text);
                        if (c.Key != TourMode.C && (t.text.Contains("推荐问题") || t.text.Contains("问这个"))) problems.Add(c.Key + " 第 " + (i + 1) + " 页提到了推荐问题卡");
                    }
                    if (page.illustration == null || !page.illustration.activeInHierarchy) problems.Add("第 " + (i + 1) + " 页示意图没显示");
                    int others = allArts.Count(a => a != page.illustration && a.activeInHierarchy);
                    if (others > 0) problems.Add("第 " + (i + 1) + " 页同时开着别的示意图 " + others + " 张");
                    if (c.Key == TourMode.C && i == count - 2) TourEditorRegression.PanelShot("309_ABC_新手引导_C组第5页");
                    if (c.Key == TourMode.A && i == count - 1) TourEditorRegression.PanelShot("310_ABC_新手引导_A组第4页");
                    if (c.Key == TourMode.B && i == count - 2) TourEditorRegression.PanelShot("311_ABC_新手引导_B组第4页");
                    if (c.Key == TourMode.A && i == 2) TourEditorRegression.PanelShot("312_ABC_新手引导_A组功能一览");
                    if (i < count - 1)
                    {
                        onboarding.OnNextClicked();
                        yield return TourEditorRegression.Frames(1);
                    }
                }
                if (!titles.SequenceEqual(c.Value)) problems.Add("页：" + string.Join(" / ", titles.ToArray()) + "（应为 " + string.Join(" / ", c.Value) + "）");
                string who = c.Key == TourMode.None ? "没有会话" : c.Key == TourMode.Demo ? "普通导览" : c.Key + " 组";
                report.Add(Line(problems.Count == 0, "新手引导：" + who + " " + c.Value.Length + " 页（" + string.Join(" / ", c.Value) + "），每行放得下、只显示当前页的示意图" + (c.Key == TourMode.A || c.Key == TourMode.B ? "、不提问答" : ""), problems));
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Frames(2);
            }
            var missing = MissingGlyphs(texts);
            report.Add(Line(missing.Count == 0, "新手引导：各组页面文字都在 Full 字体里", missing));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 终审修复（2026-10-17）

        static IEnumerator RunFinalFixes(List<string> report)
        {
            // ① 开机后第一次朗读：SharedQaService 的朗读计数基线在启用时就要对上，不能等第一个事件（那时 StartCount 已经加过 1）
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var shared = SharedQaService.Instance;
            var speech = view != null ? view.speech : null;
            if (qa == null || view == null || shared == null || speech == null || QAAnswerSpeech.Simulation == null)
            {
                report.Add(Line(false, "终审修复", new[] { "缺少问答 / 面板 / 共享问答 / 朗读（编辑器模拟）" }));
                yield break;
            }
            bool mock = qa.useMockResponse;
            var outcome = qa.mockOutcome;
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            var problems = new List<string>();
            var tts = new TtsSpeed(0.2f, false); // 读得慢：读完要十几秒
            ResearchTestKit.StartQaSession("P002"); // B 组详情资料卡（2026-10-28）：B 组已没有问答，改用「C 组 + 不开提问支持」
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            var fake = new FakeClock { Now = ResearchClock.Now };
            ResearchClock.Current = fake;
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            NarrationTracker.Instance.Stop("test");
            // 模拟刚启动：基线还没有（-1），组件重新启用
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(SharedQaService).GetField("seenStarts", flags).SetValue(shared, -1);
            typeof(SharedQaService).GetField("seenCompleted", flags).SetValue(shared, -1);
            shared.enabled = false;
            shared.enabled = true;
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            int mark = ResearchLog.Mark;
            qa.questionInput.text = "测试：开机后第一次朗读";
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            int id = qa.RequestSerial;
            for (int i = 0; i < 600 && !speech.Speaking; i++) yield return TourEditorRegression.Frames(1);
            fake.Advance(11.0);
            yield return TourEditorRegression.Frames(3);
            var record = shared.Find(id);
            if (record == null || !record.TtsStarted) problems.Add("朗读开始了，但请求记录没记 TtsStarted");
            if (RoundEnds(mark, id, "silent") != 0) problems.Add("朗读还在读，本轮却按 silent 结束了");
            if (CountType(mark, "qa_tts_start") != 1) problems.Add("qa_tts_start 应记 1 次，实际 " + CountType(mark, "qa_tts_start"));
            if (speech.Speaking) ClickButton(view.speechButton);
            yield return TourEditorRegression.Frames(2);
            tts.Dispose();
            report.Add(Line(problems.Count == 0, "终审修复：开机后第一次朗读也算朗读开始（记 qa_tts_start，读的时候不按 silent 提前结束本轮）", problems));

            // ③ 朗读停止时只算到已读完的句子：关掉跟读、停在第 1 页，朗读读到第 2 页某句刚开始时停止 → 已呈现 = 这句的开头
            problems = new List<string>();
            tts = new TtsSpeed(0.05f, false);
            var place = ResearchSession.Current.Places.Get("seu_dlt_01");
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            int id2 = qa.RequestSerial;
            for (int i = 0; i < 600 && speech.SegmentIndex < 0; i++) yield return TourEditorRegression.Frames(1);
            view.OnPrevClicked(); // 不再跟读，停在第 1 页
            yield return TourEditorRegression.Frames(1);
            int pageEnd = view.PageEnd(0);
            int k = -1;
            for (int i = 0; i < speech.Segments.Count; i++)
                if (speech.Segments[i].start >= pageEnd) { k = i; break; }
            if (view.PageCount < 2 || k < 0) problems.Add("回答没有第 2 页的句子，测不了");
            else
            {
                for (int i = 0; i < 1200 && speech.Speaking && speech.SegmentIndex < k; i++) yield return TourEditorRegression.Frames(1);
                int expected = speech.Segments[k].start;
                if (speech.SegmentIndex == k) ClickButton(view.speechButton);
                yield return TourEditorRegression.Frames(2);
                var turn = place.TurnOfRequest(id2);
                if (turn == null || turn.PresentedChars != expected) problems.Add("第 " + (k + 1) + " 句刚开始就停止：已呈现 " + (turn != null ? turn.PresentedChars : -1) + "（应为这句开头 " + expected + "，不含没读完的这句）");
            }
            // 朗读自然读完 → 整段都算已呈现
            tts.Dispose();
            tts = new TtsSpeed(0.005f, false);
            qa.questionInput.text = LongQuestion;
            qa.SendQuestion();
            for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
            int id3 = qa.RequestSerial;
            for (int i = 0; i < 600 && speech.SegmentIndex < 0; i++) yield return TourEditorRegression.Frames(1);
            view.OnPrevClicked();
            for (int i = 0; i < 1200 && speech.Speaking; i++) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(2);
            var turn3 = place.TurnOfRequest(id3);
            if (turn3 == null || turn3.PresentedChars != view.RenderedAnswer.Length) problems.Add("朗读读完后已呈现应为整段 " + view.RenderedAnswer.Length + "，实际 " + (turn3 != null ? turn3.PresentedChars : -1));
            tts.Dispose();
            report.Add(Line(problems.Count == 0, "终审修复：朗读中途停止只算到已读完的句子（正在读的那句不算）；读完才算整段（方案 §4.2、Review Focus 3）", problems));

            // 回归里暴露的旧缺陷（2026-10-19）：上面为模拟开机把 SharedQaService 关了再开，之后离开地点仍要取消在途问答、问答回到空闲、清输入框（D04）。
            // 以前 Leaving 只在 Start() 里订阅，重新启用后丢了，排在这个例程后面的 A/C「发送中离开」「迟到丢弃」就会失败。
            problems = new List<string>();
            int savedTimeout = qa.timeoutSeconds;
            qa.mockOutcome = QAPanelController.MockOutcome.Timeout; // 30 s 的模拟超时让请求一直在途
            qa.timeoutSeconds = 30;
            if (RegionController.Instance.CurrentPlaceId != "seu_dlt_01")
            {
                RegionController.Instance.Activate("seu_dlt_01", "test");
                yield return TourEditorRegression.Frames(2);
                NarrationTracker.Instance.Stop("test");
            }
            if (!PanelManager.Instance.IsOpen(PanelManager.QaId))
            {
                PanelManager.Instance.Open(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
            }
            qa.questionInput.text = "测试：组件关开之后离开";
            qa.SendQuestion();
            yield return TourEditorRegression.Frames(3);
            if (qa.State != QAPanelController.QaState.Sending) problems.Add("离开前问答应在途：" + qa.State);
            int leaveMark = ResearchLog.Mark;
            RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Seconds(0.3);
            string leaveCancel = LastOf(leaveMark, "qa_cancelled");
            if (FieldValue(leaveCancel, "reason") != "user_leave") problems.Add("离开后应记 qa_cancelled（user_leave）：" + (leaveCancel.Length > 0 ? leaveCancel : "没有"));
            if (qa.State != QAPanelController.QaState.Idle) problems.Add("离开后问答应回到空闲：" + qa.State);
            if (qa.questionInput.text != "") problems.Add("离开后输入框没清空");
            qa.timeoutSeconds = savedTimeout;
            report.Add(Line(problems.Count == 0, "终审修复：SharedQaService 关了再开之后，离开地点仍取消在途问答（qa_cancelled user_leave）、问答回到空闲、清输入框（D04）", problems));
            qa.mockOutcome = outcome;
            qa.useMockResponse = mock;

            // ② 练习：固定追问接受后不再出现（问过了，按明显重复处理）
            problems = new List<string>();
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var server = UseFakeRagflow(qa);
            fake = new FakeClock { Now = ResearchClock.Now };
            ResearchClock.Current = fake;
            ResearchFlow.Instance.StartPractice(TourMode.C, "P003", false);
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            NarrationTracker.Instance.Stop("test");
            var support = SupportController.Instance;
            var card = support != null ? support.card : null;
            var config = ResearchConfig.Load();
            string scripted = config.Data.practice.followupQuestion;
            if (support == null || card == null || RegionController.Instance.CurrentPlaceId != ResearchConfig.PracticePlaceId) problems.Add("练习会话没开起来");
            else
            {
                foreach (var w in AskOnceKeep(qa, "测试练习问题")) yield return w;
                for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
                fake.Advance(2.0);
                yield return TourEditorRegression.Frames(3);
                if (!card.Showing || card.FollowupQuestion != scripted) problems.Add("第一次没出固定练习追问：" + support.LastMainReason);
                else
                {
                    ClickButton(card.acceptButton);
                    for (int i = 0; i < 600 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
                    yield return TourEditorRegression.Frames(2);
                    PanelManager.Instance.CloseCurrent(); // 读完 / 关面板 → 本轮结束 → 又一次机会
                    yield return TourEditorRegression.Seconds(0.4);
                    fake.Advance(2.0);
                    yield return TourEditorRegression.Frames(3);
                    if (card.Showing && card.FollowupQuestion == scripted) problems.Add("接受过的固定练习追问又出现了");
                    if (support.LastMainReason != SupportRules.DuplicateRisk) problems.Add("问过之后应记 duplicate_risk：" + support.LastMainReason);
                }
            }
            if (card != null && card.Showing) card.Cancel("test");
            UseRealQaConfig(server);
            report.Add(Line(problems.Count == 0, "终审修复：练习的固定追问接受后（已问）不再出现，记 duplicate_risk", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 数据采集补充（2026-10-17 晚）：面板、语音输入、头部活动、点击、设备状态

        /// <summary>按固定步长喂一段合成的头部轨迹：每 0.2 s 一个样本，水平速度 speed（m/s，沿 x）、偏航角速度 yawRate（°/s）。</summary>
        static void FeedHead(ActivityLogger logger, ref Vector3 position, ref float yaw, float seconds, float speed, float yawRate)
        {
            const float dt = 0.2f;
            for (float t = 0f; t < seconds - 1e-4f; t += dt)
            {
                position += new Vector3(speed * dt, 0f, 0f);
                yaw += yawRate * dt;
                logger.Sample(dt, true, position, Quaternion.Euler(0f, yaw, 0f));
            }
        }

        static float NumberField(string line, string key)
        {
            float v;
            return float.TryParse(FieldValue(line, key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : float.NaN;
        }

        static IEnumerator RunActivity(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var logger = ActivityLogger.Instance;
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var navDetail = UnityEngine.Object.FindObjectsOfType<Button>(true).FirstOrDefault(b => b.name == "NavDetail");
            if (logger == null || view == null || view.voiceInput == null || navDetail == null)
            {
                report.Add(Line(false, "活动与设备记录", new[] { "缺少 ActivityLogger / 问答面板 / 语音输入 / 导航栏「详情」按钮" }));
                yield break;
            }
            ActivityLogger.AutoSample = false; // 编辑器里没有头显，头部样本由检查自己喂
            var server0 = UseFakeRagflow(UnityEngine.Object.FindObjectOfType<QAPanelController>(true)); // 语音识别后可能自动发问，不连真服务器
            int mark = ResearchLog.Mark;
            ResearchTestKit.StartQaSession("P003"); // B 组详情资料卡（2026-10-28）：B 组已没有问答，改用「C 组 + 不开提问支持」
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            var fake = new FakeClock { Now = ResearchClock.Now };
            ResearchClock.Current = fake;

            // 1. 会话开始记一次设备状态
            var problems = new List<string>();
            string start = LastOf(mark, "device_status");
            if (FieldValue(start, "reason") != "start" || FieldValue(start, "battery").Length == 0 || FieldValue(start, "fps").Length == 0) problems.Add("会话开始没有 device_status（start）：" + start);
            report.Add(Line(problems.Count == 0, "活动与设备记录：会话开始记设备状态（电量、是否充电、温度、帧率、卡顿帧）", problems));

            // 2. 面板：打开 / 关闭和停留时长；点按钮记 ui_click
            problems = new List<string>();
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            NarrationTracker.Instance.Stop("test");
            int panelMark = ResearchLog.Mark;
            ClickButton(navDetail);
            yield return TourEditorRegression.Seconds(0.3);
            fake.Advance(4.0);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            string open = LastOf(panelMark, "panel_open");
            string close = LastOf(panelMark, "panel_close");
            string click = LastOf(panelMark, "ui_click");
            if (FieldValue(open, "panel") != PanelManager.DetailId) problems.Add("panel_open：" + open);
            if (FieldValue(close, "panel") != PanelManager.DetailId || FieldValue(close, "durationMs") != "4000" || FieldValue(close, "reason").Length == 0) problems.Add("panel_close（应为 detail、4000 ms、带原因）：" + close);
            if (FieldValue(click, "button") != "NavDetail") problems.Add("ui_click：" + click);
            report.Add(Line(problems.Count == 0, "活动与设备记录：打开 / 关闭面板记 panel_open / panel_close（停留毫秒、关闭原因），点按钮记 ui_click（按钮名）", problems));

            // 3. 语音输入的结果：识别成功、没听到声音、中途取消
            problems = new List<string>();
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            for (int i = 0; i < 600 && ChatModeView.Instance != null && !ChatModeView.Instance.Ready; i++) yield return TourEditorRegression.Frames(1); // 叮东对话问答：叮东走到位前语音按钮不可点
            var sim = QALocalVoiceInput.Simulation;
            string savedText = sim.text;
            float savedPeak = sim.peak;
            var outcomes = new List<string>();
            foreach (var c in new[] { new KeyValuePair<string, float>("测试语音", 0.5f), new KeyValuePair<string, float>("测试语音", 0.0f), new KeyValuePair<string, float>("取消", 0.5f) })
            {
                int vm = ResearchLog.Mark;
                sim.text = c.Key;
                sim.peak = c.Value;
                ClickButton(view.voiceButton); // 开始录音
                yield return TourEditorRegression.Seconds(0.8);
                if (c.Key == "取消") view.voiceInput.Cancel();
                else ClickButton(view.voiceButton); // 再点一次结束录音、开始识别（与真人操作相同）
                for (int i = 0; i < 600 && view.voiceInput.Busy; i++) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(2);
                string r = LastOf(vm, "voice_input_result");
                outcomes.Add(FieldValue(r, "outcome") + "/" + FieldValue(r, "textLen"));
                view.voiceInput.Dismiss();
                qaSafeIdle(view);
                yield return TourEditorRegression.Frames(2);
            }
            sim.text = savedText;
            sim.peak = savedPeak;
            if (outcomes.Count != 3 || outcomes[0] != "recognized/4" || !outcomes[1].StartsWith("no_speech") || !outcomes[2].StartsWith("cancelled")) problems.Add("语音输入结果：" + string.Join("，", outcomes.ToArray()));
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            report.Add(Line(problems.Count == 0, "活动与设备记录：语音输入每次记结果（recognized / no_speech / cancelled 等）、录音秒数、识别文字长度", problems));

            // 4. 头部活动：走 2 s（1 m/s）、原地转头 2 s（45°/s）、站着 2 s → 离开地点时的本次访问汇总
            problems = new List<string>();
            var position = Vector3.zero;
            float yaw = 0f;
            logger.Sample(0.2f, true, position, Quaternion.Euler(0f, yaw, 0f)); // 第一个样本只当起点
            FeedHead(logger, ref position, ref yaw, 2f, 1.0f, 0f);
            if (logger.HeadState != ActivityLogger.StateMoving) problems.Add("走动时 HeadState 应为 moving：" + logger.HeadState);
            FeedHead(logger, ref position, ref yaw, 2f, 0f, 45f);
            if (logger.HeadState != ActivityLogger.StateLooking) problems.Add("原地转头时 HeadState 应为 looking：" + logger.HeadState);
            FeedHead(logger, ref position, ref yaw, 2f, 0f, 0f);
            if (logger.HeadState != ActivityLogger.StateStill) problems.Add("站着不动时 HeadState 应为 still：" + logger.HeadState);
            logger.Sample(0.2f, false, position, Quaternion.identity); // 一个跟踪丢失的样本
            int visitMark = ResearchLog.Mark;
            RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            string visit = LastOf(visitMark, "activity_summary");
            if (FieldValue(visit, "scope") != "visit" || FieldValue(visit, "placeId") != "seu_dlt_01") problems.Add("离开地点没有本次访问的 activity_summary：" + visit);
            else
            {
                if (Math.Abs(NumberField(visit, "movingSec") - 2f) > 0.21f || Math.Abs(NumberField(visit, "lookingSec") - 2f) > 0.21f || Math.Abs(NumberField(visit, "stillSec") - 2f) > 0.21f)
                    problems.Add("走动 / 转头 / 静止秒数应各约 2：" + visit);
                if (Math.Abs(NumberField(visit, "pathM") - 2f) > 0.15f || Math.Abs(NumberField(visit, "yawDeg") - 90f) > 5f) problems.Add("移动距离应约 2 m、转头约 90°：" + visit);
                if (Math.Abs(NumberField(visit, "untrackedSec") - 0.2f) > 0.05f) problems.Add("跟踪丢失应记 0.2 s：" + visit);
                if (NumberField(visit, "clicks") < 1f || FieldValue(visit, "panels").Length == 0) problems.Add("本次访问应带点击数和打开过的面板：" + visit);
            }
            report.Add(Line(problems.Count == 0, "活动与设备记录：头部活动按走动（≥ 0.35 m/s）、转头张望（≥ 25°/s）、静止分秒数，记移动距离和转头角度；离开地点时写本次访问汇总", problems));

            // 5. 结束会话：设备状态（end）和整个会话的汇总在 session_end 之前
            problems = new List<string>();
            int endMark = ResearchLog.Mark;
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            var tail = ResearchLog.Since(endMark).ToList();
            int iSummary = tail.FindIndex(l => l.Contains("\"type\":\"activity_summary\"") && l.Contains("\"scope\":\"session\""));
            int iDevice = tail.FindIndex(l => l.Contains("\"type\":\"device_status\"") && l.Contains("\"reason\":\"end\""));
            int iEnd = tail.FindIndex(l => l.Contains("\"type\":\"session_end\""));
            if (iSummary < 0 || iDevice < 0 || iEnd < 0 || iSummary > iEnd || iDevice > iEnd) problems.Add("结束时应有会话汇总和 device_status（end），且在 session_end 之前：" + iSummary + " / " + iDevice + " / " + iEnd);
            else if (Math.Abs(NumberField(tail[iSummary], "movingSec") - 2f) > 0.21f || NumberField(tail[iSummary], "voiceInputs") != 3f) problems.Add("会话汇总：" + tail[iSummary]);
            report.Add(Line(problems.Count == 0, "活动与设备记录：结束时写整个会话的汇总（含语音输入次数）和设备状态，都在 session_end 之前", problems));

            // 6. C 组：卡片显示时记当时的头部状态
            UseRealQaConfig(server0);
            problems = new List<string>();
            FakeRagflowServer server;
            fake = StartC("P001", out server);
            yield return TourEditorRegression.Frames(3);
            ActivityLogger.AutoSample = false;
            var support = SupportController.Instance;
            foreach (var w in GoTo("seu_mei_01")) yield return w;
            int cardMark = ResearchLog.Mark;
            support.OnOpportunity(SupportController.KindNarrationEnd, null);
            position = Vector3.zero;
            yaw = 0f;
            logger.Sample(0.2f, true, position, Quaternion.identity);
            FeedHead(logger, ref position, ref yaw, 2f, 1.2f, 0f);
            fake.Advance(5.1);
            yield return TourEditorRegression.Frames(2);
            string shown = LastOf(cardMark, "invitation_shown");
            if (FieldValue(shown, "headState") != ActivityLogger.StateMoving || NumberField(shown, "headSpeed") < 1.0f) problems.Add("invitation_shown 应带 headState=moving、headSpeed≈1.2：" + shown);
            if (support.card.Showing) support.card.Cancel("test");
            EndC(server);
            report.Add(Line(problems.Count == 0, "活动与设备记录：C 组卡片出现时记游客当时的头部状态（走动 / 张望 / 静止）和速度", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        /// <summary>语音输入之后问答面板可能已经自动发问：取消在途的问答，回到空闲。</summary>
        static void qaSafeIdle(QAPanelView view)
        {
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            if (qa != null && qa.State == QAPanelController.QaState.Sending) qa.Cancel("test");
        }

        static IEnumerator RunNoSupportAB(List<string> report)
        {
            var problems = new List<string>();
            foreach (var mode in new[] { TourMode.A, TourMode.B })
            {
                FakeRagflowServer server;
                ResearchTestKit.ResetAll();
                ResearchTestKit.AllowPopups();
                var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
                server = UseFakeRagflow(qa);
                var tts = new TtsSpeed(0.01f, false);
                ResearchFlow.Instance.StartSession(mode, "P00" + (mode == TourMode.A ? "1" : "2"));
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Frames(3);
                int mark = ResearchLog.Mark;
                var card = UnityEngine.Object.FindObjectOfType<InvitationCard>(true);
                var bar = UnityEngine.Object.FindObjectOfType<InvitationControls>(true);
                bool everShown = false;
                RegionController.Instance.Activate("seu_dlt_01", "test");
                yield return TourEditorRegression.Frames(2);
                var narration = NarrationManager.Instance;
                narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
                yield return TourEditorRegression.Seconds(0.8);
                for (int i = 0; i < 360; i++) { everShown |= (card != null && card.Showing) || (bar != null && bar.Showing); yield return TourEditorRegression.Frames(1); }
                // B 组详情资料卡（2026-10-28）：B 组没有问答（原来这里在 B 组问一句，查 round_end 照常记）
                if (PanelManager.Instance.Open(PanelManager.QaId)) problems.Add(mode + " 组：问答面板不该打开");
                if (SupportController.Instance != null) problems.Add(mode + " 组有 SupportController");
                if (everShown) problems.Add(mode + " 组出现过卡片或限制提示条");
                foreach (string line in ResearchLog.Since(mark))
                    if (line.Contains("\"type\":\"support_") || line.Contains("\"type\":\"invitation_")) { problems.Add(mode + " 组日志里有 " + FieldValue(line, "type")); break; }
                if (server.BodiesTo(TestFollowupChatId).Count != 0) problems.Add(mode + " 组请求了追问助手");
                tts.Dispose();
                UseRealQaConfig(server);
            }
            report.Add(Line(problems.Count == 0, "A、B 组：讲解结束、问答读完后都没有 SupportController、卡片、限制提示条和 support_ / invitation_ 日志，也不请求追问助手；两组都打不开问答", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }
    }
}
#endif

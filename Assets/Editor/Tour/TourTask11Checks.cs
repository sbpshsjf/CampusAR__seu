#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Vuforia;
using Object = UnityEngine.Object;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 11 的一键回归检查：问答功能（编辑器部分）和平台改动包①。
    /// - 静态：qa_config.json 的解析规则；回答分页、句子切分、文字整理（纯函数）；新文字不缺字；问答面板的布局（单 Canvas、按钮平贴
    ///   且 ≥ 160×64、装饰不接收射线、没有滚动 / 拖动控件、语音不可用时输入框与「发送」的间距）；平台改动包（开关关闭、Insecure HTTP
    ///   与基线一致、守护规则、Manifest 处理器在上次构建生成的 Manifest 副本上干跑）；运行时脚本没有用 UnityEngine.Microphone；
    ///   VoiceInputToQA 没有改动。
    /// - Play Mode：qa_config.json 的读取与"重新打开面板即生效"；语音可用 / 不可用两种界面；mock 的成功、失败（含自动重试和「重试」）、超时；
    ///   被拒绝的两种情形；长回答分页翻页；「服务器」信息；本机回环模拟服务器上的真实请求（成功、HTTP 502、超时、返回格式错误、空返回、连不上）；
    ///   每种状态的可点击性（E3c）和截图。检查前后保存、还原游览进度和问答设置。
    /// 菜单 SRTP/编辑器回归/问答功能检查（静态）可以在 Edit Mode 下单独跑静态部分。
    /// </summary>
    static class TourTask11Checks
    {
        const float SimDistance = 0.5f;
        const float SimWidth = 0.283f;
        /// <summary>任务 11 开工时 VoiceInputToQA.cs 的 SHA-256（本任务不改它）。</summary>
        const string VoiceInputSha256 = "68b234670844d49c41b84f40f60d3b5b6a64f07e9676d4b77c070824fe59dcaa";
        const string GeneratedManifest = "Library/Bee/Android/Prj/IL2CPP/Gradle/unityLibrary/src/main/AndroidManifest.xml";
        const string Question = "大礼堂是哪一年建成的？";

        static readonly string[] StateTitles =
        {
            // 叮东对话问答（2026-10-25）：气泡标题换成叮东的口吻
            "想问我什么呀？", "思考中...", "正在听...", "识别中...", "没听清", "哎呀，我想得太久了", "哎呀，我暂时连不上网络", "哎呀，我刚才走神了", "我的钥匙好像不对",
            "我今天说得太多啦", "问的人太多啦", "我现在还不能回答问题", "请先选择一个地标", "请先输入问题", "暂时无法提问",
        };

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务11 问答功能", Run);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务11 " + title, problems);
        }

        static void Click(Button button)
        {
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current) { pointerId = UIFeedback.RightPointerId }, ExecuteEvents.pointerClickHandler);
        }

        static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static string Squash(string text)
        {
            return Regex.Replace(text ?? "", @"\s+", "");
        }

        // ---------------------------------------------------------------- 静态检查

        [MenuItem("SRTP/编辑器回归/问答功能检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourTask11Checks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.AddRange(ConfigRules());
            lines.AddRange(TextRules());
            lines.AddRange(Glyphs());
            lines.AddRange(Layout());
            lines.AddRange(PlatformPackage());
            lines.AddRange(SourceRules());
            return lines;
        }

        /// <summary>qa_config.json 的解析：没有文件、完整、部分、https、地址 / 超时 / 重试不合法、JSON 写错。</summary>
        static List<string> ConfigRules()
        {
            var lines = new List<string>();
            const string def = "http://203.0.113.10:8000/api/qa";
            var problems = new List<string>();
            Action<string, QAServerConfig.Result, string, int, int, QAServerConfig.Source> expect = (name, r, url, timeout, retry, source) =>
            {
                if (r.url != url || r.timeoutSeconds != timeout || r.retryCount != retry || r.source != source)
                    problems.Add(name + "：得到 " + r.url + " / " + r.timeoutSeconds + " / " + r.retryCount + " / " + r.source + "，应为 " + url + " / " + timeout + " / " + retry + " / " + source);
            };
            expect("没有文件", QAServerConfig.Resolve(def, 60, 1, null), def, 60, 1, QAServerConfig.Source.SceneDefault);
            expect("完整", QAServerConfig.Resolve(def, 60, 1, "{\"qaApiUrl\":\"http://192.168.43.10:9000/api/qa\",\"timeoutSeconds\":20,\"retryCount\":0}"), "http://192.168.43.10:9000/api/qa", 20, 0, QAServerConfig.Source.File);
            expect("只写超时", QAServerConfig.Resolve(def, 60, 1, "{\"timeoutSeconds\":15}"), def, 15, 1, QAServerConfig.Source.File);
            expect("https", QAServerConfig.Resolve(def, 60, 1, "{\"qaApiUrl\":\"https://qa.example.edu.cn/api/qa\"}"), "https://qa.example.edu.cn/api/qa", 60, 1, QAServerConfig.Source.File);
            var badUrl = QAServerConfig.Resolve(def, 60, 1, "{\"qaApiUrl\":\"203.0.113.10:8000/api/qa\"}");
            expect("地址缺 http://", badUrl, def, 60, 1, QAServerConfig.Source.FileInvalid);
            if (badUrl.problems.Count != 1) problems.Add("地址缺 http:// 时应记 1 条问题，实际 " + badUrl.problems.Count);
            expect("ftp 地址", QAServerConfig.Resolve(def, 60, 1, "{\"qaApiUrl\":\"ftp://203.0.113.10/qa\"}"), def, 60, 1, QAServerConfig.Source.FileInvalid);
            var range = QAServerConfig.Resolve(def, 60, 1, "{\"qaApiUrl\":\"http://10.0.0.2:8000/api/qa\",\"timeoutSeconds\":1,\"retryCount\":9}");
            expect("超时 1 s、重试 9 次（超出范围，只用地址）", range, "http://10.0.0.2:8000/api/qa", 60, 1, QAServerConfig.Source.File);
            if (range.problems.Count != 2) problems.Add("超出范围时应记 2 条问题，实际 " + range.problems.Count);
            expect("JSON 写错", QAServerConfig.Resolve(def, 60, 1, "{\"qaApiUrl\": http://x"), def, 60, 1, QAServerConfig.Source.FileInvalid);
            expect("空文件", QAServerConfig.Resolve(def, 60, 1, ""), def, 60, 1, QAServerConfig.Source.FileInvalid);
            if (QAServerConfig.HostAndPort(def) != "203.0.113.10:8000") problems.Add("HostAndPort=" + QAServerConfig.HostAndPort(def));
            if (QAServerConfig.HostAndPort("https://qa.example.edu.cn/api/qa") != "qa.example.edu.cn") problems.Add("https 默认端口时 HostAndPort 应只有主机名");
            lines.Add(Line(problems.Count == 0, "qa_config.json 解析规则 11 种情形（没有文件用场景默认值；只覆盖写对的项）", problems));
            return lines;
        }

        /// <summary>分页、句子切分、文字整理的纯函数（用"字数 ≤ N"代替排版测量）。</summary>
        static List<string> TextRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();

            foreach (var paragraph in new[] { "第一句。第二句！第三句？", "Hello world. It works! OK", "没有句末标点的一段", "「引号里的句子。」后面接着。" })
            {
                var chunks = QAPanelView.SplitChunks(paragraph);
                if (string.Concat(chunks) != paragraph) problems.Add("切分后拼不回原文：" + paragraph + " → " + string.Join("|", chunks));
            }
            if (QAPanelView.SplitChunks("第一句。第二句！").Count != 2) problems.Add("「第一句。第二句！」应切成 2 句");
            if (QAPanelView.SplitChunks("「引号里的句子。」后面").First() != "「引号里的句子。」") problems.Add("句末的引号应留在前一句");

            Func<int, Func<string, bool>> fitsLength = n => s => s.Replace("\n", "").Length <= n;
            string text = "东南大学四牌楼校区大礼堂，是国立中央大学旧址核心地标。礼堂1931年竣工，正八边形主体配铜质穹窿顶。\n作为校园核心公共空间，这里至今仍是重大典礼的重要场所。";
            var pages = QAPanelView.Paginate(text, fitsLength(30));
            if (pages.Any(p => p.Replace("\n", "").Length > 30)) problems.Add("有一页超过 30 字：" + string.Join(" | ", pages));
            if (Squash(string.Concat(pages)) != Squash(text)) problems.Add("各页拼起来与原文不一致");
            if (pages.Count < 3) problems.Add("应分成至少 3 页，实际 " + pages.Count);
            var single = QAPanelView.Paginate(new string('东', 100), fitsLength(30));
            if (single.Count != 4 || single.Any(p => p.Length > 30) || string.Concat(single).Length != 100) problems.Add("100 字没有标点的长句应按字切成 30/30/30/10，实际 " + string.Join(",", single.Select(p => p.Length.ToString()).ToArray()));
            if (QAPanelView.Paginate("", fitsLength(30)).Count != 1) problems.Add("空回答应得到 1 页");
            if (QAPanelView.Paginate("短回答。", fitsLength(30)).Count != 1) problems.Add("短回答应只有 1 页");
            lines.Add(Line(problems.Count == 0, "回答分页与句子切分（纯函数：每页放得下、拼起来就是原文、长句按字切开）", problems));

            problems = new List<string>();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            var font = theme != null ? theme.bodyFont : null;
            Action<string, string> sanitize = (input, wanted) =>
            {
                string got = QAPanelView.Sanitize(input, font);
                if (got != wanted) problems.Add("「" + input.Replace("\n", "\\n") + "」→「" + got.Replace("\n", "\\n") + "」，应为「" + wanted.Replace("\n", "\\n") + "」");
            };
            sanitize("**大礼堂**建于1931年。", "大礼堂建于1931年。");
            sanitize("## 简介\r\n正文", "简介\n正文");
            sanitize("\u201C止于至善\u201D是校训", "「止于至善」是校训");
            sanitize("it\u2019s \u2018ok\u2019", "it's 『ok』");
            sanitize("好\uD83D\uDE00的", "好的");
            sanitize("未完\u2026", "未完...");
            sanitize("<b>不当成标签</b>", "<b>不当成标签</b>");
            sanitize("", "暂无回答");
            sanitize("\uD83D\uDE00", "暂无回答");
            lines.Add(Line(problems.Count == 0, "回答文字整理 9 种情形（Markdown 符号、弯引号、省略号、emoji、换行）", problems));
            return lines;
        }

        /// <summary>新文字不缺字：正文用 Full，状态标题用宋体子集（缺字会退回黑体，看起来不统一）。</summary>
        static List<string> Glyphs()
        {
            var lines = new List<string>();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            var body = theme != null ? theme.bodyFont : null;
            var title = theme != null ? theme.titleFont : null;
            var problems = new List<string>();
            if (body == null || title == null) problems.Add("主题里没有正文或标题字体");
            else
            {
                foreach (var text in QAPanelView.FixedTexts().Concat(new[] { "发送关闭" })) // D2 追加：按钮和占位文字已在 FixedTexts 里
                {
                    uint[] missing;
                    if (!body.HasCharacters(text, out missing)) problems.Add("Full 缺：" + string.Join(" ", missing.Select(c => ((char)c).ToString()).ToArray()) + "（" + text + "）");
                }
                foreach (var text in StateTitles)
                {
                    uint[] missing;
                    if (!title.HasCharacters(text, out missing)) problems.Add("宋体缺：" + string.Join(" ", missing.Select(c => ((char)c).ToString()).ToArray()) + "（" + text + "）");
                }
            }
            lines.Add(Line(problems.Count == 0, "问答面板的文字不缺字（Full " + QAPanelView.FixedTexts().Count() + " 段、宋体标题 " + StateTitles.Length + " 个）", problems));
            return lines;
        }

        static Transform FindQuestion()
        {
            var canvas = Object.FindObjectsOfType<Canvas>(true).FirstOrDefault();
            return canvas != null ? canvas.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Question" && t.parent != null && t.parent.name == "PanelArea") : null;
        }

        static List<string> Layout()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            int canvases = Object.FindObjectsOfType<Canvas>(true).Length;
            if (canvases != 1) problems.Add("Canvas 数量 " + canvases);
            var question = FindQuestion();
            if (question == null)
            {
                lines.Add(Line(false, "问答面板", new[] { "找不到 PanelArea/Question" }));
                return lines;
            }
            var view = question.GetComponent<QAPanelView>();
            if (view == null) problems.Add("Question 上没有 QAPanelView");
            else
            {
                var missing = new List<string>();
                if (view.theme == null) missing.Add("theme");
                if (view.controller == null) missing.Add("controller");
                if (view.content == null) missing.Add("content");
                if (view.stateGroup == null) missing.Add("stateGroup");
                if (view.stateIcon == null) missing.Add("stateIcon");
                if (view.thinkingDots == null || view.dots == null || view.dots.Length != 3 || view.dots.Any(d => d == null)) missing.Add("thinkingDots");
                if (view.stateTitle == null || view.stateMessage == null || view.stateDetail == null) missing.Add("状态文字");
                if (view.retryButton == null) missing.Add("retryButton");
                if (view.answerBody == null) missing.Add("answerBody");
                if (view.serverInfo == null || view.serverInfoText == null) missing.Add("serverInfo");
                if (view.serverButton == null || view.prevButton == null || view.nextButton == null || view.pageText == null) missing.Add("右列按钮");
                if (view.questionInput == null || view.voiceButton == null || view.sendButton == null) missing.Add("输入行");
                if (missing.Count > 0) problems.Add("QAPanelView 引用为空：" + string.Join("、", missing.ToArray()));
                if (view.answerBody != null && view.answerBody.richText) problems.Add("回答区要关掉富文本（回答原样显示）");
                if (view.stateTitle != null && !view.stateTitle.richText) problems.Add("状态标题要开富文本（「思考中...」用透明的点占位）");
            }
            var answerText = question.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "AnswerText");
            if (answerText == null) problems.Add("旧的 AnswerText 不在了（QAPanelController 还要写它）");
            else if (answerText.gameObject.activeSelf) problems.Add("旧的 AnswerText 应停用（不显示）");
            var autoSize = question.GetComponentInChildren<TMPBackgroundAutoSize>(true);
            if (autoSize != null && autoSize.enabled) problems.Add("TextCard 上的 TMPBackgroundAutoSize 应停用");
            var qa = Object.FindObjectsOfType<QAPanelController>(true).FirstOrDefault();
            if (qa == null) problems.Add("场景里没有 QAPanelController");
            else if (view != null && view.controller != qa) problems.Add("QAPanelView.controller 不是场景里的 QAPanelController");
            lines.Add(Line(problems.Count == 0, "问答面板：单 Canvas、QAPanelView 引用齐全、旧回答文字保留但停用", problems));

            // 按钮平贴、尺寸；没有滚动 / 拖动 / 下拉；装饰不接收射线
            problems = new List<string>();
            foreach (var button in question.GetComponentsInChildren<Button>(true))
            {
                var rect = (RectTransform)button.transform;
                bool compact = ApplyTourTheme.CompactButtons.Contains(button.name); // 叮东对话问答：气泡里的翻页、停止 / 朗读按草稿 1 做小
                if (!compact && (rect.rect.width < 160f - 0.01f || rect.rect.height < 64f - 0.01f)) problems.Add(button.name + " 尺寸 " + rect.rect.size);
                for (var t = button.transform; t != null && t != question.parent; t = t.parent)
                {
                    if (Mathf.Abs(t.localPosition.z) > 0.001f || Quaternion.Angle(t.localRotation, Quaternion.identity) > 0.01f) { problems.Add(button.name + " 或上级 " + t.name + " 不平贴（z / 旋转）"); break; }
                }
            }
            var forbidden = question.GetComponentsInChildren<Component>(true).Where(c => c is ScrollRect || c is Scrollbar || c is Slider || c is TMP_Dropdown || c is Dropdown).ToList();
            foreach (var c in forbidden) problems.Add("不允许的控件 " + c.GetType().Name + "：" + c.name);
            var input = question.GetComponentsInChildren<TMP_InputField>(true).FirstOrDefault();
            foreach (var graphic in question.GetComponentsInChildren<Graphic>(true))
            {
                if (!graphic.raycastTarget) continue;
                bool allowed = graphic.transform == question // 模态面板底图：挡住下层按钮
                    || graphic.GetComponent<Button>() != null
                    // 输入框自己的部件：Play Mode 下 TMP_InputField 会在 Text Area 里生成接收射线的 Caret，命中后的点击处理仍是输入框本身。
                    // （按层级判断：最近的上级 Selectable 就是输入框；不看激活状态，面板关着时也一样）
                    || (input != null && graphic.transform.IsChildOf(input.transform) && graphic.GetComponentsInParent<Selectable>(true).FirstOrDefault() == input);
                if (!allowed) problems.Add("装饰图形接收射线：" + TourLandmarkRules.PathOf(graphic.transform));
            }
            lines.Add(Line(problems.Count == 0, "问答面板：按钮平贴且 ≥ 160×64（气泡里的小按钮除外）、没有滚动 / 拖动 / 下拉控件、装饰不接收射线", problems));

            // 叮东对话问答（2026-10-25）：没有「发送」；输入框只在「打字提问」时出现，摆在语音按钮上方
            problems = new List<string>();
            var send = question.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "SendButton");
            if (send != null && send.gameObject.activeSelf) problems.Add("「发送」应隐藏");
            if (view != null && (view.inputPositionWithVoice != ApplyChatMode.InputPosition || view.inputPositionTextOnly != ApplyChatMode.InputPosition || view.inputSizeTextOnly != ApplyChatMode.InputSize))
                problems.Add("输入框位置 " + view.inputPositionTextOnly + " " + view.inputSizeTextOnly);
            lines.Add(Line(problems.Count == 0, "对话模式：没有「发送」，打字提问的输入框在语音按钮上方 " + ApplyChatMode.InputSize, problems));
            return lines;
        }

        /// <summary>平台改动包：开关、守护规则、Manifest 处理器干跑（不构建）。</summary>
        static List<string> PlatformPackage()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var asset = PlatformChangeSet.Load();
            if (asset == null) problems.Add("没有 " + PlatformChangeSet.AssetPath);
            else
            {
                // 任务 D1（2026-10-10）：第一阶段必须关闭；B 上的平台项目真机通过后用户同意正式启用，开关按守护基线（platformPackageExpected）核对。
                bool expected = TourGuardrails.PlatformPackageExpected();
                if (asset.packageEnabled != expected) problems.Add("开关是" + (asset.packageEnabled ? "打开" : "关闭") + "的（守护基线要求" + (expected ? "打开" : "关闭") + "）");
                if (!asset.packageEnabled && !string.IsNullOrEmpty(asset.savedInsecureHttpOption)) problems.Add("关闭状态下还记着启用前的值：" + asset.savedInsecureHttpOption);
            }
            bool on = PlatformChangeSet.IsEnabled;
            string baseline = PlatformChangeSet.BaselineInsecureHttp();
            string actual = PlayerSettings.insecureHttpOption.ToString();
            string wanted = on ? "AlwaysAllowed" : baseline;
            if (baseline != "DevelopmentOnly") problems.Add("基线里的 Insecure HTTP 是 " + baseline + "（应为 DevelopmentOnly）");
            if (actual != wanted) problems.Add("Insecure HTTP 现在是 " + actual + "，应为 " + wanted + "（改动包" + (on ? "打开" : "关闭") + "）");
            lines.Add(Line(problems.Count == 0, "平台改动包" + (on ? "打开（任务 D1 起正式启用）" : "关闭") + "，与守护基线要求一致；Insecure HTTP=" + actual, problems));

            problems = new List<string>();
            Func<string, string, bool, bool> pass = (b, a, on) => PlatformChangeSet.GuardLines(b, a, on).All(l => l.StartsWith("PASS"));
            if (!pass("DevelopmentOnly", "DevelopmentOnly", false)) problems.Add("关闭 + 与基线一致 应通过");
            if (pass("DevelopmentOnly", "AlwaysAllowed", false)) problems.Add("关闭 + AlwaysAllowed 应失败");
            if (!pass("DevelopmentOnly", "AlwaysAllowed", true)) problems.Add("打开 + AlwaysAllowed 应通过");
            if (pass("DevelopmentOnly", "DevelopmentOnly", true)) problems.Add("打开 + 没有改成 AlwaysAllowed 应失败");
            if (pass("DevelopmentOnly", "NotAllowed", true)) problems.Add("打开 + NotAllowed 应失败");
            var player = new PlayerBaseline { graphicsApis = "Vulkan", insecureHttpOption = "DevelopmentOnly", quality = "Ultra", minSdk = 32, targetSdk = 32 };
            var expectedOn = PlatformChangeSet.ExpectedPlayer(player, true);
            var expectedOff = PlatformChangeSet.ExpectedPlayer(player, false);
            if (JsonUtility.ToJson(expectedOff) != JsonUtility.ToJson(player)) problems.Add("关闭时允许的设置应与基线完全相同");
            expectedOn.insecureHttpOption = player.insecureHttpOption;
            if (JsonUtility.ToJson(expectedOn) != JsonUtility.ToJson(player)) problems.Add("打开时除 Insecure HTTP 外不应允许其他差异");
            lines.Add(Line(problems.Count == 0, "守护规则：关闭时必须与基线一致，打开时只允许改动包列出的差异（5 种组合）", problems));

            // Manifest 处理器：在上次 E6 生成的 Manifest 副本上干跑（没有就用内置样本），不构建
            problems = new List<string>();
            string temp = Path.Combine(Path.GetTempPath(), "SRTP_task11_manifest_" + Guid.NewGuid().ToString("N"));
            string library = Path.Combine(temp, "unityLibrary");
            string manifestPath = Path.Combine(library, "src", "main", "AndroidManifest.xml");
            // RAGFlow 接入（2026-10-08）：上次构建如果是改动包打开的测试包 B，生成的 Manifest 已经带着这 3 处，不能当"关闭时"的样本，改用内置样本。
            bool generatedExists = File.Exists(GeneratedManifest);
            string generatedText = generatedExists ? File.ReadAllText(GeneratedManifest) : "";
            bool builtWithPackage = generatedText.Contains(PlatformChangeSet.RecordAudio) || generatedText.Contains("usesCleartextTraffic");
            bool useGenerated = generatedExists && !builtWithPackage;
            string source = useGenerated ? GeneratedManifest : generatedExists ? "内置样本（上次构建是改动包打开的测试包，生成的 Manifest 已含这 3 处）" : "内置样本";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(manifestPath));
                if (useGenerated) File.Copy(GeneratedManifest, manifestPath);
                else File.WriteAllText(manifestPath, SampleManifest, new UTF8Encoding(false));
                byte[] original = File.ReadAllBytes(manifestPath);
                string originalText = File.ReadAllText(manifestPath);
                if (originalText.Contains(PlatformChangeSet.RecordAudio)) problems.Add("生成的 Manifest 原本就有 RECORD_AUDIO（与路线第 1.3 节的现状不符）");
                if (originalText.Contains("usesCleartextTraffic")) problems.Add("生成的 Manifest 原本就有 usesCleartextTraffic");

                // 开关关闭：处理器不改文件
                if (!PlatformChangeSet.IsEnabled)
                {
                    new PlatformChangeSetManifest().OnPostGenerateGradleAndroidProject(library);
                    if (!File.ReadAllBytes(manifestPath).SequenceEqual(original)) problems.Add("开关关闭时处理器改动了 Manifest");
                }

                var originalDoc = new XmlDocument();
                originalDoc.LoadXml(originalText.TrimStart('\uFEFF'));
                var doc = new XmlDocument();
                doc.LoadXml(originalText.TrimStart('\uFEFF'));
                var changes = PlatformChangeSetManifest.Apply(doc);
                if (changes.Count != 3) problems.Add("第一次应用应有 3 处改动，实际 " + changes.Count + "：" + string.Join("；", changes.ToArray()));
                if (PlatformChangeSetManifest.Apply(doc).Count != 0) problems.Add("第二次应用应没有改动（可以重复执行）");
                string xml = doc.OuterXml;
                if (!xml.Contains("android:name=\"" + PlatformChangeSet.RecordAudio + "\"")) problems.Add("没有 RECORD_AUDIO");
                if (!Regex.IsMatch(xml, "<queries>\\s*<intent>\\s*<action android:name=\"" + Regex.Escape(PlatformChangeSet.RecognitionService) + "\"\\s*/>")) problems.Add("没有 queries / intent / action RecognitionService");
                if (!Regex.IsMatch(xml, "<application[^>]*android:usesCleartextTraffic=\"true\"")) problems.Add("application 没有 android:usesCleartextTraffic=\"true\"");

                // 去掉这 3 处改动后与原文完全相同：没有碰其他节点（受保护的 ForcePicoAndroidManifest 改的 activity 等都还在）
                var root = doc.DocumentElement;
                foreach (var node in root.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "uses-permission" && e.GetAttribute("name", PlatformChangeSetManifest.AndroidNamespace) == PlatformChangeSet.RecordAudio).ToList()) root.RemoveChild(node);
                foreach (var node in root.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "queries").ToList()) root.RemoveChild(node);
                var app = root.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.Name == "application");
                if (app != null) app.RemoveAttribute("usesCleartextTraffic", PlatformChangeSetManifest.AndroidNamespace);
                if (doc.OuterXml != originalDoc.OuterXml) problems.Add("除了这 3 处，Manifest 还有别的变化");

                // 写文件的路径：属性带 android: 前缀
                var fileChanges = PlatformChangeSetManifest.ApplyToFile(manifestPath);
                string written = File.ReadAllText(manifestPath);
                if (fileChanges.Count != 3 || !written.Contains("android:usesCleartextTraffic=\"true\"") || !written.Contains("<action android:name=\"" + PlatformChangeSet.RecognitionService + "\"")) problems.Add("写回文件后的内容不对");
                lines.Add(Line(problems.Count == 0, "Manifest 处理器干跑（" + source + " 的副本，不构建）：关闭时不改；打开时只加 RECORD_AUDIO、queries、usesCleartextTraffic，可以重复执行", problems));
                lines.Add("INFO 任务11 改动包打开时生成的 Manifest 改动：" + string.Join("；", changes.ToArray()));
            }
            catch (Exception e)
            {
                problems.Add(e.GetType().Name + "：" + e.Message);
                lines.Add(Line(false, "Manifest 处理器干跑", problems));
            }
            finally
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception) { }
            }
            return lines;
        }

        const string SampleManifest =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" package=\"com.unity3d.player\">\n" +
            "  <uses-permission android:name=\"android.permission.INTERNET\" />\n" +
            "  <application android:extractNativeLibs=\"true\">\n" +
            "    <activity android:name=\"com.unity3d.player.UnityPlayerActivity\" android:exported=\"true\" />\n" +
            "  </application>\n" +
            "</manifest>\n";

        /// <summary>运行时脚本不直接用 UnityEngine.Microphone；VoiceInputToQA 没有改动。</summary>
        static List<string> SourceRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var pattern = new Regex(@"(?<!Permission\.)\bMicrophone\s*\.\s*(Start|End|IsRecording|GetPosition|GetDeviceCaps|devices)\b");
            int files = 0;
            foreach (var path in Directory.GetFiles("Assets/Script", "*.cs", SearchOption.AllDirectories))
            {
                files++;
                string text = File.ReadAllText(path);
                if (pattern.IsMatch(text)) problems.Add(path.Replace('\\', '/'));
            }
            lines.Add(Line(problems.Count == 0, "Assets/Script 下 " + files + " 个运行时脚本都没有直接用 UnityEngine.Microphone（D2 追加的语音输入经 sherpa-onnx 插件的 MicrophoneSource 录音，麦克风权限由平台改动包加在生成的 Manifest 里）", problems));

            string voice = "Assets/Script/VoiceInputToQA.cs";
            string hash = File.Exists(voice) ? Sha256(voice) : "MISSING";
            lines.Add(Line(hash == VoiceInputSha256, "VoiceInputToQA.cs 没有改动（Android 调用方式保持原样）", hash == VoiceInputSha256 ? null : new[] { "SHA-256 " + hash }));
            return lines;
        }

        // ---------------------------------------------------------------- Play Mode

        sealed class Context
        {
            public PanelManager Manager;
            public TourProgress Progress;
            public QAPanelController Qa;
            public QAPanelView View;
            public Transform Panel;
            public Button Nav;
            public ObserverBehaviour Hall;
            public LoopbackServer Server;
            public readonly List<string> States = new List<string>();
            public string TempDir;
        }

        static Context Find(List<string> report)
        {
            var question = FindQuestion();
            var c = new Context
            {
                Manager = PanelManager.Instance,
                Progress = TourProgress.Instance,
                Qa = Object.FindObjectOfType<QAPanelController>(true),
                View = question != null ? question.GetComponent<QAPanelView>() : null,
                Panel = question,
                Hall = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "hall11"),
            };
            if (c.Manager != null)
            {
                var entry = c.Manager.entries.FirstOrDefault(e => e.id == PanelManager.QaId);
                c.Nav = entry != null ? entry.navButton : null;
            }
            bool ok = c.Manager != null && c.Progress != null && c.Qa != null && c.View != null && c.Nav != null && c.Hall != null;
            if (!ok) report.Add(Line(false, "Play Mode 对象", new[] { "缺少 PanelManager / TourProgress / QAPanelController / QAPanelView / 「问答」导航按钮 / hall11" }));
            return ok ? c : null;
        }

        static IEnumerator Run(List<string> report)
        {
            report.AddRange(StaticChecks());
            var c = Find(report);
            if (c == null) yield break;

            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            c.Manager.CloseCurrent();
            TourTargetSimulator.SetStatus(c.Hall, Status.NO_POSE, SimDistance, SimWidth);
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            yield return TourEditorRegression.Seconds(0.5);
            // 其他任务（任务 8 的重启后检查）依赖进度存档：先保存，结束时原样还原。问答设置同样保存、还原。
            string snapshot = JsonUtility.ToJson(c.Progress.Data);
            var qa = c.Qa;
            bool savedMock = qa.useMockResponse;
            var savedOutcome = qa.mockOutcome;
            int savedTimeout = qa.timeoutSeconds, savedRetry = qa.retryCount;
            string savedUrl = qa.qaApiUrl;
            // RAGFlow 接入：场景默认改成了 RAGFlow；本检查的回环服务器是旧接口，测完还原接口、助手 ID 和 Key。
            var savedProtocol = qa.protocol;
            string savedChatId = qa.ragflowChatId, savedKey = qa.ApiKey;
            bool? savedVoice = QAVoiceAvailability.Simulated;
            string savedPath = QAServerConfig.PathOverride;
            // 任务 13：各任务检查的执行顺序取决于注册顺序，加了新的检查类后会变。RAGFlow、任务 12 的检查排在前面时已经提过问，
            // QAPanelController 停在回答 / 失败状态（它没有回到 Idle 的公开方法），下面"语音可用 / 不可用"要求打开后是空闲页。
            // 这里用反射把状态复位为 Idle：只在回归里用，不改 QAPanelController。
            if (qa.State != QAPanelController.QaState.Idle)
                typeof(QAPanelController).GetMethod("SetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(qa, new object[] { QAPanelController.QaState.Idle });
            Action<QAPanelController> record = source => { if (source == qa) c.States.Add(source.State + "#" + source.Attempt + (source.LastFailedAttempt == source.Attempt && source.State == QAPanelController.QaState.Sending ? "!" : "")); };
            QAPanelController.StateChanged += record;
            c.TempDir = Path.Combine(Path.GetTempPath(), "SRTP_task11_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(c.TempDir);

            try
            {
                var steps = Config(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                TourTargetSimulator.SetStatus(c.Hall, Status.TRACKED, SimDistance, SimWidth);
                foreach (var step in WaitEffect()) yield return step;
                steps = Voice(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Mock(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Paging(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = ServerView(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Rejected(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Loopback(c, report);
                while (steps.MoveNext()) yield return steps.Current;
            }
            finally
            {
                TourEditorRegression.EndExpectedErrors();
                if (c.Server != null) c.Server.Stop();
                QAPanelController.StateChanged -= record;
                qa.StopAllCoroutines();
                c.Manager.CloseCurrent();
                TourTargetSimulator.SetStatus(c.Hall, Status.NO_POSE, SimDistance, SimWidth);
                if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
                QAServerConfig.PathOverride = savedPath;
                QAServerConfig.Apply(true);
                qa.useMockResponse = savedMock;
                qa.mockOutcome = savedOutcome;
                qa.timeoutSeconds = savedTimeout;
                qa.retryCount = savedRetry;
                qa.qaApiUrl = savedUrl;
                qa.protocol = savedProtocol;
                qa.ragflowChatId = savedChatId;
                qa.ApiKey = savedKey;
                if (qa.questionInput != null) qa.questionInput.text = "";
                QAVoiceAvailability.Simulated = savedVoice;
                QAVoiceAvailability.Refresh();
                try { Directory.Delete(c.TempDir, true); } catch (Exception) { }
                File.WriteAllText(TourProgress.FilePath, snapshot);
                c.Progress.Load();
                TourProgress.SuppressPopups = suppressed;
            }
            report.Add(Line(JsonUtility.ToJson(c.Progress.Data) == snapshot, "检查结束后还原游览进度"));
            report.Add(Line(qa.qaApiUrl == savedUrl && qa.timeoutSeconds == savedTimeout && qa.retryCount == savedRetry && qa.useMockResponse == savedMock
                && qa.protocol == savedProtocol && qa.ragflowChatId == savedChatId && qa.ApiKey == savedKey, "检查结束后还原问答设置（地址、超时、重试、本地测试开关；RAGFlow 接入后加上接口、助手 ID、Key）"));
        }

        // 回归的运行器只认 Frames / Seconds，不会执行嵌套的 IEnumerator：辅助步骤返回 IEnumerable，调用处用 foreach 展开。
        static IEnumerable<object> OpenPanel(Context c)
        {
            if (!c.Manager.IsOpen(PanelManager.QaId)) Click(c.Nav);
            yield return TourEditorRegression.Seconds(0.35); // 0.2 s 打开动画
            // 叮东对话问答：叮东走到位（约 1.5 s）前语音按钮不可点
            double until = EditorApplication.timeSinceStartup + 4.0;
            while (ChatModeView.Instance != null && !ChatModeView.Instance.Ready && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerable<object> WaitFor(Func<bool> condition, double timeout)
        {
            double until = EditorApplication.timeSinceStartup + timeout;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(2); // 让 QAPanelView 在 LateUpdate 里画好
        }

        /// <summary>截图前等按钮的颜色过渡（0.08 s）和刚出现的状态排好；不截图时不等。</summary>
        static IEnumerable<object> Shot(string name)
        {
            if (TourEditorRegression.CurrentShotDir == null) yield break;
            yield return TourEditorRegression.Seconds(0.25);
            TourEditorRegression.PanelShot(name);
        }

        /// <summary>识别到地标时的特效（任务 6）约 1.2 s，会盖在面板前面：等它播完再截图和检查。</summary>
        static IEnumerable<object> WaitEffect()
        {
            yield return TourEditorRegression.Frames(2);
            foreach (var step in WaitFor(() => TargetFoundEffect.ActiveCount == 0, 4)) yield return step;
        }

        static void Send(Context c, string text)
        {
            c.States.Clear();
            c.View.questionInput.text = text;
            c.Qa.SendQuestion(); // 叮东对话问答：没有「发送」了（说完 / 输完自动发送）
        }

        static List<string> Buttons(Context c, string state)
        {
            return TourEditorRegression.CheckButtons("问答面板（" + state + "）", c.Panel);
        }

        // ---- qa_config.json：读取、改动后重新打开面板即生效、写错时用默认值
        static IEnumerator Config(Context c, List<string> report)
        {
            var qa = c.Qa;
            var problems = new List<string>();
            string defaultUrl;
            int defaultTimeout, defaultRetry;
            if (!QAServerConfig.TryGetSceneDefaults(qa, out defaultUrl, out defaultTimeout, out defaultRetry)) problems.Add("启动时没有应用配置（RuntimeInitializeOnLoadMethod 没执行）");
            report.Add("INFO 任务11 场景默认：" + defaultUrl + "，超时 " + defaultTimeout + " s，重试 " + defaultRetry + " 次；启动时来源：" + QAServerConfig.Describe(QAServerConfig.Current));

            string path = Path.Combine(c.TempDir, QAServerConfig.FileName);
            QAServerConfig.PathOverride = path;
            QAServerConfig.Apply(true);
            // 叮东对话问答（2026-10-25）：没有文件时问答走 DeepSeek（默认地址、超时 15 s、重试 1 次——终审：场景里的 0 不适用于 DeepSeek）
            if (qa.protocol != QAPanelController.QaProtocol.Deepseek || qa.qaApiUrl != QAServerConfig.DefaultDeepseekBaseUrl || qa.timeoutSeconds != QaDeepseekProtocol.DefaultTimeoutSeconds || qa.retryCount != QaDeepseekProtocol.DefaultRetryCount || QAServerConfig.Current.source != QAServerConfig.Source.SceneDefault)
                problems.Add("没有文件时应走 DeepSeek 默认：" + qa.protocol + " " + qa.qaApiUrl + " " + qa.timeoutSeconds + " s 重试 " + qa.retryCount);

            File.WriteAllText(path, "{\"qaApiUrl\":\"http://192.168.43.10:9000/api/qa\",\"qaBackend\":\"ragflow\",\"timeoutSeconds\":20,\"retryCount\":0}", new UTF8Encoding(false));
            // 现场换地址：不重启，重新打开问答面板即生效
            foreach (var step in OpenPanel(c)) yield return step;
            if (qa.qaApiUrl != "http://192.168.43.10:9000/api/qa" || qa.timeoutSeconds != 20 || qa.retryCount != 0 || QAServerConfig.Current.source != QAServerConfig.Source.File)
                problems.Add("写入 qa_config.json 后打开面板没有生效：" + qa.qaApiUrl + " / " + qa.timeoutSeconds + " / " + qa.retryCount);
            if (QAServerConfig.Apply(false)) problems.Add("文件没变时不应重新读取");
            // 叮东对话问答：对话里没有「服务器」信息页
            if (c.View.serverButton.gameObject.activeInHierarchy) problems.Add("对话里不该有「服务器」");
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);

            File.WriteAllText(path, "{\"qaApiUrl\": http://", new UTF8Encoding(false));
            yield return TourEditorRegression.Seconds(0.05); // 修改时间要变
            QAServerConfig.Apply(false);
            if (qa.qaApiUrl != QAServerConfig.DefaultDeepseekBaseUrl || QAServerConfig.Current.source != QAServerConfig.Source.FileInvalid || QAServerConfig.Current.problems.Count == 0)
                problems.Add("文件写错时应退回默认（DeepSeek）：" + qa.qaApiUrl + " / " + QAServerConfig.Current.source);

            File.Delete(path);
            QAServerConfig.Apply(false);
            if (qa.qaApiUrl != QAServerConfig.DefaultDeepseekBaseUrl || QAServerConfig.Current.source != QAServerConfig.Source.SceneDefault) problems.Add("删除文件后应回到默认（DeepSeek）");
            report.Add(Line(problems.Count == 0, "qa_config.json：没有文件时问答走 DeepSeek 默认；写入后重新打开问答面板即生效（不重启）；写错时退回默认；删除后恢复（叮东对话问答起默认 DeepSeek）", problems));
        }

        // ---- 语音可用 / 不可用两种界面
        static IEnumerator Voice(Context c, List<string> report)
        {
            foreach (bool available in new[] { true, false })
            {
                var problems = new List<string>();
                QAVoiceAvailability.Simulated = available;
                c.Manager.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.3);
                foreach (var step in OpenPanel(c)) yield return step; // OnEnable 里重新检测
                yield return TourEditorRegression.Frames(2);
                // 叮东对话问答（2026-10-25）：语音可用时只有「点我说话」，不可用时换成「打字提问」；平时没有输入框和「发送」
                if (QAVoiceAvailability.IsAvailable != available) problems.Add("检测结果 " + QAVoiceAvailability.IsAvailable);
                if (c.View.voiceButton.gameObject.activeInHierarchy != available) problems.Add("「" + QAPanelView.VoiceLabel + "」" + (available ? "没有显示" : "没有隐藏"));
                var type = ChatModeView.Instance != null ? ChatModeView.Instance.typeButton : null;
                if (type == null || type.gameObject.activeInHierarchy == available) problems.Add("「" + ChatModeView.TypeLabel + "」" + (available ? "不该显示" : "没有显示"));
                if (c.View.sendButton.gameObject.activeInHierarchy || c.View.questionInput.gameObject.activeInHierarchy) problems.Add("平时不该有输入框和「发送」");
                string hint = c.View.stateMessage != null ? c.View.stateMessage.text : "";
                if (c.View.Mode != QAPanelView.ModeIdle) problems.Add("打开后应是空闲页，实际 " + c.View.Mode);
                if (hint != QAPanelView.IdleMessage(available)) problems.Add("空闲页的说明不对：" + hint);
                string desc = QAVoiceAvailability.Description;
                report.Add(Line(problems.Count == 0, "语音" + (available ? "可用" : "不可用") + "（编辑器模拟）：" + (available ? "只有「点我说话」" : "换成「打字提问」") + "，没有输入框和「发送」；" + desc, problems));
                report.AddRange(Buttons(c, available ? "语音可用" : "语音不可用"));
                foreach (var step in Shot(available ? "101_任务11_空闲_语音可用" : "102_任务11_空闲_语音不可用")) yield return step;
            }
            QAVoiceAvailability.Simulated = true;
            QAVoiceAvailability.Refresh();
            c.View.ApplyVoiceLayout();
            yield return TourEditorRegression.Frames(2);
        }

        // ---- mock：成功、失败（自动重试 + 「重试」）、超时
        static IEnumerator Mock(Context c, List<string> report)
        {
            var qa = c.Qa;
            var view = c.View;
            qa.useMockResponse = true;
            qa.retryCount = 1;
            qa.timeoutSeconds = 2;
            foreach (var step in OpenPanel(c)) yield return step;

            // 成功
            var problems = new List<string>();
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            Send(c, Question);
            yield return TourEditorRegression.Frames(2);
            if (view.Mode != QAPanelView.ModeSending) problems.Add("点「发送」后没有进入思考中，实际 " + view.Mode);
            if (!view.thinkingDots.gameObject.activeInHierarchy) problems.Add("思考中没有显示圆点");
            if (!view.stateTitle.text.StartsWith("思考中")) problems.Add("标题 " + view.stateTitle.text);
            if (view.voiceButton.interactable) problems.Add("思考中「点我说话」应暂时不可点");
            foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Answered, 3)) yield return step;
            string answer = view.answerBody.text;
            if (view.Mode != QAPanelView.ModeAnswered || !answer.Contains("【本地测试成功】") || !answer.Contains(Question) || !answer.Contains("seu_dlt_01")) problems.Add("回答 " + view.Mode + "：" + answer.Replace("\n", " | "));
            if (view.prevButton.gameObject.activeSelf || view.nextButton.gameObject.activeSelf) problems.Add("短回答不应显示翻页");
            if (view.retryButton.gameObject.activeInHierarchy) problems.Add("成功时不应显示「重试」");
            if (!view.voiceButton.interactable) problems.Add("回答后「点我说话」没有恢复");
            if (string.Join(",", c.States.ToArray()) != "Sending#1,Answered#1") problems.Add("状态序列 " + string.Join(",", c.States.ToArray()));
            report.Add(Line(problems.Count == 0, "mock 成功：思考中（圆点 + 「思考中...」，录音暂停）→ 显示回答，状态 " + string.Join(" → ", c.States.ToArray()), problems));
            report.AddRange(Buttons(c, "mock 成功"));
            foreach (var step in Shot("103_任务11_mock成功")) yield return step;

            // 失败：两次都连不上（第 1 次后自动重试），然后点「重试」成功
            problems = new List<string>();
            qa.mockOutcome = QAPanelController.MockOutcome.Failure;
            Send(c, Question);
            foreach (var step in WaitFor(() => qa.LastFailedAttempt == 1, 3)) yield return step;
            foreach (var step in WaitFor(() => qa.Attempt == 2 || qa.State != QAPanelController.QaState.Sending, 3)) yield return step;
            string note = view.stateDetail.text;
            if (view.Mode != QAPanelView.ModeSending || !note.Contains("第 1 次连接失败") || !note.Contains("正在自动重试（第 2 次）")) problems.Add("自动重试时的提示：" + view.Mode + " " + note);
            foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Failed, 4)) yield return step;
            if (view.Mode != QAPanelView.ModeFailed || qa.LastFailureKind != QAPanelController.QaFailureKind.Network || qa.Attempt != 2) problems.Add("失败状态 " + view.Mode + " " + qa.LastFailureKind + " 第 " + qa.Attempt + " 次");
            if (view.stateTitle.text != "哎呀，我暂时连不上网络") problems.Add("标题 " + view.stateTitle.text);
            string host = QAServerConfig.HostAndPort(qa.qaApiUrl);
            if (!view.stateDetail.text.Contains(host) || !view.stateDetail.text.Contains("已尝试 2 次")) problems.Add("补充说明 " + view.stateDetail.text);
            if (!view.retryButton.gameObject.activeInHierarchy) problems.Add("没有「重试」");
            if (view.stateIcon.color != view.theme.errorColor) problems.Add("图标应为错误色");
            string sequence = string.Join(",", c.States.ToArray());
            if (sequence != "Sending#1,Sending#1!,Sending#2,Sending#2!,Failed#2") problems.Add("状态序列 " + sequence);
            report.Add(Line(problems.Count == 0, "mock 失败：第 1 次失败后提示并自动重试，第 2 次仍失败 → 「哎呀，我暂时连不上网络」+ 地址 + 「再试一次」，状态 " + sequence.Replace(",", " → "), problems));
            report.AddRange(Buttons(c, "mock 失败"));
            foreach (var step in Shot("104_任务11_mock失败")) yield return step;

            problems = new List<string>();
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            c.View.questionInput.text = "";
            c.States.Clear();
            Click(view.retryButton);
            foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Answered, 3)) yield return step;
            if (view.Mode != QAPanelView.ModeAnswered || !view.answerBody.text.Contains(Question)) problems.Add("「重试」后没有收到同一个问题的回答：" + view.answerBody.text.Replace("\n", " | "));
            if (c.View.questionInput.text != Question) problems.Add("「重试」应把问题填回输入框");
            report.Add(Line(problems.Count == 0, "「重试」重新发送同一个问题并收到回答", problems));

            // 超时：等满超时时间（2 s）才算失败，自动重试一次
            problems = new List<string>();
            qa.mockOutcome = QAPanelController.MockOutcome.Timeout;
            double started = EditorApplication.timeSinceStartup;
            Send(c, Question);
            yield return TourEditorRegression.Seconds(1.2);
            if (view.Mode != QAPanelView.ModeSending || view.stateMessage.text != QAPanelView.ThinkingMessage || !view.stateDetail.text.Contains("已等待")) problems.Add("思考中 " + view.Mode + " " + view.stateMessage.text + " / " + view.stateDetail.text); // 叮东对话问答：秒数在补充说明里（没有会话时）
            foreach (var step in Shot("105_任务11_思考中")) yield return step;
            report.Add(TourEditorRegression.PerfLine("任务11 问答面板思考中（识别大礼堂）"));
            foreach (var step in WaitFor(() => qa.Attempt == 2, 4)) yield return step;
            yield return TourEditorRegression.Seconds(0.3);
            if (!view.stateDetail.text.Contains("第 1 次请求超时，正在自动重试（第 2 次）")) problems.Add("重试提示 " + view.stateDetail.text);
            foreach (var step in Shot("106_任务11_自动重试")) yield return step;
            foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Failed, 5)) yield return step;
            double elapsed = EditorApplication.timeSinceStartup - started;
            if (view.Mode != QAPanelView.ModeFailed || qa.LastFailureKind != QAPanelController.QaFailureKind.Timeout) problems.Add("超时状态 " + view.Mode + " " + qa.LastFailureKind);
            if (view.stateTitle.text != "哎呀，我想得太久了") problems.Add("标题 " + view.stateTitle.text);
            if (elapsed < 2 * qa.timeoutSeconds) problems.Add("用时 " + elapsed.ToString("0.0") + " s，应不少于 2 × " + qa.timeoutSeconds + " s");
            report.Add(Line(problems.Count == 0, "mock 超时：思考中显示已等待秒数，第 1 次超时后自动重试，等满 2 × " + qa.timeoutSeconds + " s 后「哎呀，我想得太久了」（用时 " + elapsed.ToString("0.0") + " s）", problems));
            report.AddRange(Buttons(c, "mock 超时"));
            foreach (var step in Shot("107_任务11_mock超时")) yield return step;
        }

        // ---- 长回答分页
        static IEnumerator Paging(Context c, List<string> report)
        {
            var qa = c.Qa;
            var view = c.View;
            var problems = new List<string>();
            // 本地测试模式的回答会带上问题原文：用大礼堂讲解稿（224 字）当问题，得到一段放不下的长回答。
            string longText = Object.FindObjectsOfType<LandmarkNarration>(true).Where(n => n.locationId == "seu_dlt_01" && !string.IsNullOrEmpty(n.narrationText)).Select(n => n.narrationText).FirstOrDefault() ?? new string('东', 400);
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            Send(c, longText);
            foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Answered, 3)) yield return step;
            int count = view.PageCount;
            if (view.Mode != QAPanelView.ModeAnswered || count < 2) problems.Add("长回答应分页，实际 " + view.Mode + " " + count + " 页");
            for (int i = 0; i < count; i++)
                if (!view.Fits(view.Pages[i])) problems.Add("第 " + (i + 1) + " 页放不下");
            string sanitized = QAPanelView.Sanitize(qa.LastAnswer, view.answerBody.font);
            if (Squash(string.Concat(view.Pages)) != Squash(sanitized)) problems.Add("各页拼起来与回答不一致");
            if (!view.prevButton.gameObject.activeInHierarchy || !view.nextButton.gameObject.activeInHierarchy || !view.pageText.gameObject.activeInHierarchy) problems.Add("没有显示翻页");
            if (view.prevButton.interactable || !view.nextButton.interactable || view.pageText.text != "1 / " + count) problems.Add("第 1 页：上一页 " + view.prevButton.interactable + " 下一页 " + view.nextButton.interactable + " 页码 " + view.pageText.text);
            report.AddRange(Buttons(c, "回答第 1 页"));
            report.Add(TourEditorRegression.PerfLine("任务11 问答面板回答第 1 页（识别大礼堂）"));
            foreach (var step in Shot("108_任务11_回答第1页")) yield return step;
            for (int i = 1; i < count; i++)
            {
                Click(view.nextButton);
                yield return TourEditorRegression.Frames(1);
                if (view.PageIndex != i || view.answerBody.text != view.Pages[i] || view.pageText.text != (i + 1) + " / " + count) problems.Add("翻到第 " + (i + 1) + " 页不对：" + view.PageIndex);
            }
            if (view.nextButton.interactable || !view.prevButton.interactable) problems.Add("最后一页：下一页应禁用、上一页可用");
            Click(view.nextButton);
            yield return TourEditorRegression.Frames(1);
            if (view.PageIndex != count - 1) problems.Add("最后一页再点「下一页」不应翻页");
            report.AddRange(Buttons(c, "回答最后一页"));
            foreach (var step in Shot("109_任务11_回答第" + count + "页")) yield return step;
            Click(view.prevButton);
            yield return TourEditorRegression.Frames(1);
            if (view.PageIndex != count - 2) problems.Add("「上一页」没有翻回");

            // 一句话 600 字、没有标点：按字切开，每页都放得下
            var pages = QAPanelView.Paginate(string.Concat(Enumerable.Repeat("东南大学四牌楼校区大礼堂", 50)), view.Fits);
            if (pages.Count < 2 || pages.Any(p => !view.Fits(p)) || string.Concat(pages).Length != 600) problems.Add("600 字长句：" + pages.Count + " 页");
            report.Add(Line(problems.Count == 0, "长回答分页：" + count + " 页，每页放得下、拼起来就是回答，「上一页 / 下一页」和页码正确、到头禁用；600 字无标点长句按字切成 " + pages.Count + " 页", problems));
        }

        // ---- 「服务器」信息
        static IEnumerator ServerView(Context c, List<string> report)
        {
            var qa = c.Qa;
            var view = c.View;
            // 叮东对话问答（2026-10-25）：对话里没有「服务器」信息页（RAGFlow 备用时改地址用电脑窗口 + adb）
            var problems = new List<string>();
            view.OnServerClicked();
            yield return TourEditorRegression.Frames(2);
            if (view.serverButton.gameObject.activeInHierarchy || view.ServerViewOpen || view.Mode == QAPanelView.ModeServer) problems.Add("不该有服务器信息：按钮 " + view.serverButton.gameObject.activeInHierarchy + " 页 " + view.Mode);
            Send(c, Question);
            foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Answered, 3)) yield return step;
            if (view.Mode != QAPanelView.ModeAnswered) problems.Add("提问后应显示回答：" + view.Mode);
            report.Add(Line(problems.Count == 0, "对话里没有「服务器」信息页（点了也不打开），提问照常回答", problems));
        }

        // ---- 被拒绝：没有输入、没有识别到地标
        static IEnumerator Rejected(Context c, List<string> report)
        {
            var view = c.View;
            var problems = new List<string>();
            Send(c, "");
            yield return TourEditorRegression.Frames(2);
            if (view.Mode != QAPanelView.ModeRejected || view.stateTitle.text != "请先输入问题") problems.Add("没有输入：" + view.Mode + " " + view.stateTitle.text);
            if (view.retryButton.gameObject.activeInHierarchy) problems.Add("被拒绝时不应显示「重试」");

            TourTargetSimulator.SetStatus(c.Hall, Status.NO_POSE, SimDistance, SimWidth);
            yield return TourEditorRegression.Frames(3);
            // 任务 D1（2026-10-10，用户要求）：RAGFlow 接口没有识别到地标时也能提问（见 TourD1Checks），只有旧接口还要先对准地标。
            var savedProtocol = c.Qa.protocol;
            c.Qa.protocol = QAPanelController.QaProtocol.Legacy;
            Send(c, Question);
            yield return TourEditorRegression.Frames(3);
            if (view.Mode != QAPanelView.ModeRejected || view.stateTitle.text != "请先选择一个地标") problems.Add("没有地标：" + view.Mode + " " + view.stateTitle.text);
            report.Add(Line(problems.Count == 0, "没有输入时提示「请先输入问题」，旧接口没有选择地标时提示「请先选择一个地标」，都不显示「重试」", problems));
            report.AddRange(Buttons(c, "未识别地标"));
            foreach (var step in Shot("111_任务11_未识别地标")) yield return step;
            c.Qa.protocol = savedProtocol;
            TourTargetSimulator.SetStatus(c.Hall, Status.TRACKED, SimDistance, SimWidth);
            foreach (var step in WaitEffect()) yield return step;
        }

        // ---- 本机回环模拟服务器：真实的 UnityWebRequest、JSON 解析和失败分类
        static IEnumerator Loopback(Context c, List<string> report)
        {
            var qa = c.Qa;
            var view = c.View;
            c.Server = new LoopbackServer();
            try { c.Server.Start(); }
            catch (Exception e)
            {
                report.Add(Line(false, "本机回环模拟服务器启动", new[] { e.Message }));
                yield break;
            }
            qa.useMockResponse = false;
            qa.protocol = QAPanelController.QaProtocol.Legacy; // RAGFlow 接入：这台回环服务器是旧接口
            qa.timeoutSeconds = 2;
            qa.retryCount = 1;
            qa.qaApiUrl = "http://127.0.0.1:" + c.Server.Port + "/api/qa";
            report.Add("INFO 任务11 本机回环模拟服务器 " + qa.qaApiUrl);

            // 成功：长回答，检查请求内容
            var problems = new List<string>();
            c.Server.Answer = "这是本机测试服务器的回答。" + string.Concat(Enumerable.Repeat("四牌楼校区的大礼堂建于民国时期，是校园的标志性建筑。", 8));
            c.Server.Respond = LoopbackServer.Mode.Ok;
            Send(c, Question);
            foreach (var step in WaitFor(() => qa.State != QAPanelController.QaState.Sending && qa.State != QAPanelController.QaState.Idle, 5)) yield return step;
            if (qa.State != QAPanelController.QaState.Answered || qa.LastAnswer != c.Server.Answer) problems.Add("状态 " + qa.State + " 回答 " + qa.LastAnswer);
            if (view.Mode != QAPanelView.ModeAnswered || view.PageCount < 2) problems.Add("界面 " + view.Mode + " " + view.PageCount + " 页");
            var request = c.Server.LastRequest();
            QAPanelController.QaRequest parsed = null;
            try { parsed = JsonUtility.FromJson<QAPanelController.QaRequest>(request.Body); } catch (Exception) { }
            if (parsed == null || parsed.location_id != "seu_dlt_01" || parsed.text != Question) problems.Add("请求体 " + request.Body);
            if (request.Method != "POST" || !request.Path.StartsWith("/api/qa") || (request.ContentType ?? "").IndexOf("application/json", StringComparison.OrdinalIgnoreCase) < 0) problems.Add("请求 " + request.Method + " " + request.Path + " " + request.ContentType);
            report.Add(Line(problems.Count == 0, "真实请求（本机服务器）成功：POST /api/qa，location_id=seu_dlt_01，回答 " + c.Server.Answer.Length + " 字分 " + view.PageCount + " 页", problems));
            foreach (var step in Shot("112_任务11_本机服务器_回答")) yield return step;

            // 各种失败：被测代码每次失败记 1 条 "[QA] …" Error，只在这里计数
            var cases = new[]
            {
                new { Mode = LoopbackServer.Mode.Http502, Kind = QAPanelController.QaFailureKind.Http, Title = "哎呀，我刚才走神了", Name = "HTTP 502", Wait = 6.0 },
                new { Mode = LoopbackServer.Mode.Hang, Kind = QAPanelController.QaFailureKind.Timeout, Title = "哎呀，我想得太久了", Name = "不响应（超时 2 s）", Wait = 10.0 },
                new { Mode = LoopbackServer.Mode.BadJson, Kind = QAPanelController.QaFailureKind.ParseError, Title = "哎呀，我刚才走神了", Name = "返回不是 JSON", Wait = 6.0 },
                new { Mode = LoopbackServer.Mode.Empty, Kind = QAPanelController.QaFailureKind.EmptyResponse, Title = "哎呀，我刚才走神了", Name = "返回为空", Wait = 6.0 },
                new { Mode = LoopbackServer.Mode.Refused, Kind = QAPanelController.QaFailureKind.Network, Title = "哎呀，我暂时连不上网络", Name = "端口没有服务（连不上）", Wait = 16.0 },
            };
            foreach (var test in cases)
            {
                problems = new List<string>();
                // Windows 上连本机没人监听的端口，要重试约 2 s 才报「连不上」（Android 上立刻报）：这一项把超时放宽到 6 s，否则先算成超时。
                if (test.Mode == LoopbackServer.Mode.Refused)
                {
                    qa.qaApiUrl = "http://127.0.0.1:" + LoopbackServer.FreePort() + "/api/qa";
                    qa.timeoutSeconds = 6;
                }
                c.Server.Respond = test.Mode;
                TourEditorRegression.BeginExpectedErrors("[QA] ");
                double started = EditorApplication.timeSinceStartup;
                Send(c, Question);
                foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Failed || qa.State == QAPanelController.QaState.Answered, test.Wait)) yield return step;
                double elapsed = EditorApplication.timeSinceStartup - started;
                int errors = TourEditorRegression.EndExpectedErrors();
                if (qa.State != QAPanelController.QaState.Failed || qa.LastFailureKind != test.Kind || qa.Attempt != 2) problems.Add("状态 " + qa.State + " " + qa.LastFailureKind + " 第 " + qa.Attempt + " 次");
                if (view.Mode != QAPanelView.ModeFailed || view.stateTitle.text != test.Title || !view.retryButton.gameObject.activeInHierarchy) problems.Add("界面 " + view.Mode + " " + view.stateTitle.text);
                if (test.Mode == LoopbackServer.Mode.Http502 && (qa.LastHttpCode != 502 || !view.stateDetail.text.Contains("HTTP 502"))) problems.Add("HTTP 状态码 " + qa.LastHttpCode + " / " + view.stateDetail.text); // 上线前清理：状态码只在补充说明里（没有会话时）
                if (test.Mode == LoopbackServer.Mode.Hang && elapsed < 2 * qa.timeoutSeconds) problems.Add("用时 " + elapsed.ToString("0.0") + " s，应不少于 " + 2 * qa.timeoutSeconds + " s");
                if (errors != 2) problems.Add("被测代码记的 [QA] Error 应为 2 条（每次失败 1 条），实际 " + errors);
                report.Add(Line(problems.Count == 0, "真实请求失败（" + test.Name + "）：自动重试 1 次后显示「" + test.Title + "」和「再试一次」，用时 " + elapsed.ToString("0.0") + " s，[QA] Error " + errors + " 条（预期内）", problems));
                if (test.Mode == LoopbackServer.Mode.Http502) foreach (var step in Shot("113_任务11_本机服务器_HTTP502")) yield return step;
                if (test.Mode == LoopbackServer.Mode.Refused)
                {
                    qa.qaApiUrl = "http://127.0.0.1:" + c.Server.Port + "/api/qa";
                    qa.timeoutSeconds = 2;
                }
            }
            c.Server.Stop();
            c.Server = null;
        }

        /// <summary>
        /// 只监听 127.0.0.1 的最小 HTTP 服务器（后台线程），按 Respond 返回：正常 JSON、502、不响应、不是 JSON、空内容。
        /// Refused 时测试改用一个没人监听的端口。
        /// </summary>
        sealed class LoopbackServer
        {
            public enum Mode { Ok, Http502, Hang, BadJson, Empty, Refused }

            public sealed class Request { public string Method = "", Path = "", ContentType = "", Body = ""; }

            TcpListener listener;
            Thread thread;
            volatile bool stopping;
            readonly List<TcpClient> hanging = new List<TcpClient>();
            readonly List<Request> requests = new List<Request>();

            public int Port { get; private set; }
            public volatile Mode Respond = Mode.Ok;
            volatile string answerJson = "";
            string answer = "";

            /// <summary>正常返回的回答。JSON 在主线程里生成（后台线程只负责发送）。</summary>
            public string Answer
            {
                get { return answer; }
                set
                {
                    answer = value ?? "";
                    var response = new QAPanelController.QaResponse { answer_text = answer, should_tts = false, debug = new QAPanelController.QaDebug { request_id = "loopback", latency_ms = 1 } };
                    answerJson = JsonUtility.ToJson(response);
                }
            }

            public void Start()
            {
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                thread = new Thread(Loop) { IsBackground = true, Name = "SRTP task11 loopback" };
                thread.Start();
            }

            public void Stop()
            {
                stopping = true;
                try { listener.Stop(); } catch (Exception) { }
                lock (hanging)
                {
                    foreach (var client in hanging) try { client.Close(); } catch (Exception) { }
                    hanging.Clear();
                }
                if (thread != null) thread.Join(1000);
            }

            public Request LastRequest()
            {
                lock (requests) return requests.Count > 0 ? requests[requests.Count - 1] : new Request();
            }

            /// <summary>一个当前没有人监听的本机端口。</summary>
            public static int FreePort()
            {
                var probe = new TcpListener(IPAddress.Loopback, 0);
                probe.Start();
                int port = ((IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();
                return port;
            }

            void Loop()
            {
                while (!stopping)
                {
                    TcpClient client;
                    try { client = listener.AcceptTcpClient(); }
                    catch (Exception) { break; }
                    try { Handle(client); }
                    catch (Exception) { try { client.Close(); } catch (Exception) { } }
                }
            }

            void Handle(TcpClient client)
            {
                client.ReceiveTimeout = 3000;
                var stream = client.GetStream();
                var header = new List<byte>();
                while (header.Count < 65536)
                {
                    int b = stream.ReadByte();
                    if (b < 0) break;
                    header.Add((byte)b);
                    int n = header.Count;
                    if (n >= 4 && header[n - 4] == '\r' && header[n - 3] == '\n' && header[n - 2] == '\r' && header[n - 1] == '\n') break;
                }
                var lines = Encoding.ASCII.GetString(header.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
                var request = new Request();
                var first = lines[0].Split(' ');
                if (first.Length >= 2) { request.Method = first[0]; request.Path = first[1]; }
                int length = 0;
                bool expectContinue = false;
                foreach (var line in lines.Skip(1))
                {
                    int colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    string name = line.Substring(0, colon).Trim().ToLowerInvariant();
                    string value = line.Substring(colon + 1).Trim();
                    if (name == "content-length") int.TryParse(value, out length);
                    else if (name == "content-type") request.ContentType = value;
                    else if (name == "expect" && value.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0) expectContinue = true;
                }
                if (expectContinue) Write(stream, "HTTP/1.1 100 Continue\r\n\r\n");
                var body = new byte[Math.Max(0, length)];
                int read = 0;
                while (read < body.Length)
                {
                    int got = stream.Read(body, read, body.Length - read);
                    if (got <= 0) break;
                    read += got;
                }
                request.Body = Encoding.UTF8.GetString(body, 0, read);
                lock (requests) requests.Add(request);

                switch (Respond)
                {
                    case Mode.Hang:
                        lock (hanging) hanging.Add(client); // 不回应，等客户端超时
                        return;
                    case Mode.Http502:
                        Reply(stream, "502 Bad Gateway", "text/plain; charset=utf-8", "Bad Gateway");
                        break;
                    case Mode.BadJson:
                        Reply(stream, "200 OK", "application/json; charset=utf-8", "not json{");
                        break;
                    case Mode.Empty:
                        Reply(stream, "200 OK", "application/json; charset=utf-8", "");
                        break;
                    default:
                        Reply(stream, "200 OK", "application/json; charset=utf-8", answerJson);
                        break;
                }
                client.Close();
            }

            static void Reply(NetworkStream stream, string status, string contentType, string body)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                Write(stream, "HTTP/1.1 " + status + "\r\nContent-Type: " + contentType + "\r\nContent-Length: " + bytes.Length + "\r\nConnection: close\r\n\r\n");
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }

            static void Write(NetworkStream stream, string text)
            {
                byte[] bytes = Encoding.ASCII.GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
            }
        }
    }
}
#endif

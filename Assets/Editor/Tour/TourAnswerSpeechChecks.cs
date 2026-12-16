#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 回答朗读（2026-10-12，用户确认）的回归检查：QAAnswerSpeech 用离线语音合成把问答回答念出来。
    /// 编辑器里没有 sherpa-onnx 的 Windows 原生库，用 QAAnswerSpeech.Simulation 模拟模型加载和合成（安静的正弦波，时长按字数）。
    /// - 静态：模型文件和 tts-settings.json、规则文件拼绝对路径、切句、朗读前的文字整理；
    /// - RunFlow：临时物体上的 QAAnswerSpeech（不接问答面板）：顺序、音量、等模型、模型失败、合成失败、停止、长文、换一段朗读。
    /// </summary>
    static class TourAnswerSpeechChecks
    {
        const string Three = "前工院于1957年正式定名。它始建于1929年；最初是两层楼！";

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("回答朗读：朗读流程", RunFlow);
            TourEditorRegression.RegisterRoutine("回答朗读：问答面板", RunPanel);
            TourEditorRegression.RegisterRoutine("回答朗读：数字人和背景音乐", RunAvatar);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "回答朗读 " + title, problems);
        }

        // ---------------------------------------------------------------- 静态检查

        [MenuItem("SRTP/编辑器回归/回答朗读检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourAnswerSpeechChecks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.Add(ModelFiles());
            lines.Add(RuleFstPaths());
            lines.Add(Segments());
            lines.Add(Speakable());
            lines.Add(PageMapping());
            lines.Add(PanelWiring());
            return lines;
        }

        static string PageMapping()
        {
            var problems = new List<string>();
            string text = "第一段第一句。第一段第二句很长很长很长。\n\n第二段只有一句话但是也很长很长很长很长。\n第三段。最后一句话。";
            var pages = QAPanelView.Paginate(text, s => s.Length <= 25);
            var starts = QAPanelView.PageStarts(text, pages);
            if (pages.Count < 3) problems.Add("测试文字只分了 " + pages.Count + " 页");
            if (starts.Length != pages.Count) problems.Add("起点 " + starts.Length + " 个，页 " + pages.Count + " 页");
            for (int i = 0; i < Math.Min(starts.Length, pages.Count); i++)
            {
                if (i > 0 && starts[i] <= starts[i - 1]) problems.Add("第 " + (i + 1) + " 页起点没有递增：" + starts[i]);
                if (starts[i] < 0 || starts[i] >= text.Length || !Strip(text.Substring(starts[i])).StartsWith(Strip(pages[i]), StringComparison.Ordinal))
                    problems.Add("第 " + (i + 1) + " 页起点 " + starts[i] + " 对不上「" + pages[i].Replace("\n", "\\n") + "」");
                if (QAPanelView.PageOf(starts, starts[i]) != i) problems.Add("PageOf(第 " + (i + 1) + " 页起点) = " + QAPanelView.PageOf(starts, starts[i]));
                if (i > 0 && QAPanelView.PageOf(starts, starts[i] - 1) != i - 1) problems.Add("PageOf(第 " + (i + 1) + " 页起点 - 1) = " + QAPanelView.PageOf(starts, starts[i] - 1));
            }
            if (QAPanelView.PageOf(starts, 0) != 0) problems.Add("PageOf(0) = " + QAPanelView.PageOf(starts, 0));
            return Line(problems.Count == 0, "跟读翻页：每页在回答原文里的起点（跳过空行和页首页尾空白）和句子起点所在的页（" + pages.Count + " 页）", problems);
        }

        static string PanelWiring()
        {
            var problems = new List<string>();
            var view = Object.FindObjectOfType<QAPanelView>(true);
            var qa = Object.FindObjectOfType<QAPanelController>(true);
            var speech = view != null ? view.speech : null;
            if (view == null || speech == null || view.speechButton == null) return Line(false, "问答面板接线", new[] { "QAPanelView.speech / speechButton 没有设置" });
            if (speech.gameObject != view.gameObject) problems.Add("QAAnswerSpeech 应挂在问答面板 Question 上（面板关闭时停止朗读）");
            if (speech.controller != qa) problems.Add("controller 不是场景里的 QAPanelController");
            if (speech.voiceInput != view.voiceInput) problems.Add("voiceInput 不是面板的语音输入");
            if (speech.answerBody != view.answerBody) problems.Add("answerBody 不是回答正文");
            var click = view.speechButton.onClick;
            if (click.GetPersistentEventCount() != 1 || click.GetPersistentTarget(0) != speech || click.GetPersistentMethodName(0) != "OnButtonClicked")
                problems.Add("按钮应只调用 QAAnswerSpeech.OnButtonClicked，实际 " + click.GetPersistentEventCount() + " 个"
                    + (click.GetPersistentEventCount() > 0 ? "：" + click.GetPersistentTarget(0) + "." + click.GetPersistentMethodName(0) : ""));
            var rect = (RectTransform)view.speechButton.transform;
            if (rect.parent != view.transform) problems.Add("按钮应直接在 Question 下");
            // 叮东对话问答（2026-10-25）：按钮在回答气泡底行（草稿 1）
            if (Vector2.Distance(rect.anchoredPosition, ApplyChatMode.SpeechPosition) > 0.5f || Vector2.Distance(rect.rect.size, ApplyChatMode.SpeechSize) > 0.5f)
                problems.Add("位置 " + rect.anchoredPosition + " 尺寸 " + rect.rect.size);
            if (!Application.isPlaying && view.speechButton.gameObject.activeSelf) problems.Add("场景里按钮应初始不激活");
            // 任务 12 的规定：Assets/Script/Tour 下的脚本不自建 AudioSource（只有 AudioFeedback 例外）。朗读用场景里 Question 上的 2D 声源，与讲解（NarrationManager）的做法相同。
            var sources = view.GetComponents<AudioSource>();
            if (sources.Length != 1) problems.Add("Question 上应正好 1 个 AudioSource（场景里放好），实际 " + sources.Length + " 个");
            else
            {
                var source = sources[0];
                if (source.playOnAwake || source.loop || source.spatialBlend > 0f || source.spatialize) problems.Add("AudioSource 应 2D、不自动播放、不循环：playOnAwake=" + source.playOnAwake + " loop=" + source.loop + " spatialBlend=" + source.spatialBlend + " spatialize=" + source.spatialize);
                // Play Mode 下问答面板还没打开过时 QAAnswerSpeech 还没 Awake（Source 为空）；打开后由 RunPanel 核对。
                if (Application.isPlaying && speech.Source != null && speech.Source != source) problems.Add("QAAnswerSpeech 没有用 Question 上的这个 AudioSource");
            }
            return Line(problems.Count == 0, "问答面板接线：QAAnswerSpeech 和它的 2D AudioSource 在 Question 上，气泡底行「停止 / 朗读」按钮只调用 OnButtonClicked", problems);
        }

        static string ModelFiles()
        {
            var problems = new List<string>();
            string settingsPath = Path.Combine(Application.streamingAssetsPath, "SherpaOnnx/tts-settings.json");
            if (!File.Exists(settingsPath)) return Line(false, "模型文件和配置", new[] { "没有 " + settingsPath });
            var data = JsonUtility.FromJson<PonyuDev.SherpaOnnx.Tts.Data.TtsSettingsData>(File.ReadAllText(settingsPath));
            var profile = data != null && data.profiles != null && data.activeProfileIndex >= 0 && data.activeProfileIndex < data.profiles.Count ? data.profiles[data.activeProfileIndex] : null;
            if (profile == null) return Line(false, "模型文件和配置", new[] { "tts-settings.json 里没有当前配置" });
            if (profile.modelType != PonyuDev.SherpaOnnx.Tts.Data.TtsModelType.Matcha) problems.Add("modelType " + profile.modelType);
            if (profile.numThreads != 2) problems.Add("numThreads " + profile.numThreads);
            if (profile.maxNumSentences != 1) problems.Add("maxNumSentences " + profile.maxNumSentences);
            if (!string.IsNullOrEmpty(profile.matchaDictDir)) problems.Add("matchaDictDir 应为空：" + profile.matchaDictDir);
            if (data.cache == null || data.cache.offlineTtsPoolSize != 1) problems.Add("引擎池应为 1");
            string dir = Path.Combine(Application.streamingAssetsPath, "SherpaOnnx/tts-models", profile.profileName);
            foreach (string file in new[] { profile.matchaAcousticModel, profile.matchaVocoder, profile.matchaLexicon, profile.matchaTokens })
                if (string.IsNullOrEmpty(file) || !File.Exists(Path.Combine(dir, file))) problems.Add("缺文件 " + file);
            if (Directory.Exists(Path.Combine(dir, "dict"))) problems.Add("模型目录里不应有 dict/");
            var fsts = QAAnswerSpeech.AbsoluteRuleFsts(dir, profile.ruleFsts).Split(',');
            if (fsts.Length != 3) problems.Add("规则文件 " + fsts.Length + " 个（应为 3）");
            foreach (string fst in fsts)
                if (!Path.IsPathRooted(fst) || !File.Exists(fst)) problems.Add("规则文件不是已存在的绝对路径：" + fst);
            return Line(problems.Count == 0, "模型文件和配置：" + profile.profileName + "（Matcha、2 线程、引擎池 1、不打包 dict），规则文件拼成 3 个绝对路径", problems);
        }

        static string RuleFstPaths()
        {
            var problems = new List<string>();
            Expect(problems, QAAnswerSpeech.AbsoluteRuleFsts("D:/m", "phone.fst,date.fst"), Path.Combine("D:/m", "phone.fst") + "," + Path.Combine("D:/m", "date.fst"), "两个相对路径");
            Expect(problems, QAAnswerSpeech.AbsoluteRuleFsts("D:/m", " /abs/x.fst , y.fst ,, "), "/abs/x.fst," + Path.Combine("D:/m", "y.fst"), "绝对路径不变、去空白和空项");
            Expect(problems, QAAnswerSpeech.AbsoluteRuleFsts("D:/m", ""), "", "空串");
            Expect(problems, QAAnswerSpeech.AbsoluteRuleFsts("D:/m", null), "", "null");
            return Line(problems.Count == 0, "规则文件逐个拼绝对路径（插件只给第一个拼目录，sherpa-onnx 会拒绝整个配置）", problems);
        }

        static string Segments()
        {
            var problems = new List<string>();
            ExpectSegments(problems, "前工院于1957年正式定名。它始建于1929年；最初是两层楼！对吗？", "前工院于1957年正式定名。", "它始建于1929年；", "最初是两层楼！", "对吗？");
            ExpectSegments(problems, "他说：「好。」然后走了。", "他说：「好。」", "然后走了。");
            ExpectSegments(problems, "第一行\n\n第二行", "第一行", "第二行");

            string clause = new string('东', 19) + "，";
            string longSentence = clause + clause + new string('南', 21) + "。";
            var pieces = QAAnswerSpeech.SpeechSegments(longSentence);
            if (pieces.Count < 2 || pieces.Count > 3) problems.Add("62 字长句切成 " + pieces.Count + " 段（应为 2～3）");
            if (pieces.Any(s => s.length > QAAnswerSpeech.MaxSentenceChars)) problems.Add("长句切出超过 40 字的段");
            if (string.Concat(pieces.Select(s => longSentence.Substring(s.start, s.length)).ToArray()) != longSentence) problems.Add("长句的各段拼起来不等于原句");

            string run = "";
            while (run.Length < 170) run += "东南大学1902年建校四牌楼校区";
            run = run.Substring(0, 170);
            var cuts = QAAnswerSpeech.SpeechSegments(run);
            if (cuts.Any(s => s.length > QAAnswerSpeech.HardCutChars)) problems.Add("无标点长串切出超过 80 字的段");
            foreach (var s in cuts.Skip(1))
                if (char.IsDigit(run[s.start - 1]) && char.IsDigit(run[s.start])) problems.Add("硬切切在数字中间：第 " + s.start + " 字");

            foreach (string script in TourNarrationScripts.Scripts.Values)
            {
                var all = QAAnswerSpeech.SpeechSegments(script);
                int last = -1;
                foreach (var s in all)
                {
                    if (s.start < last) problems.Add("讲解稿的句子顺序或重叠不对：起点 " + s.start);
                    last = s.start + s.length;
                }
                string joined = Strip(string.Concat(all.Select(s => script.Substring(s.start, s.length)).ToArray()));
                if (joined != Strip(script)) problems.Add("讲解稿切句后内容不全：" + script.Substring(0, 12) + "…");
            }

            // 2026-10-14 整体审查：长句在逗号类标点后切开时，不能切在数字中间（「10,700」「22:00」）。
            foreach (string numeric in new[]
            {
                "前工院1987年拆除后在原地重建，总建筑面积达10,700平方米，是四牌楼校区最大的教学楼之一。",
                "校园上午8:30开放，下午17:30闭馆，晚上22:00以后不能进入校园参观，请游客合理安排参观时间。",
            })
            {
                var parts = QAAnswerSpeech.SpeechSegments(numeric);
                foreach (var p in parts.Skip(1))
                    if (p.start >= 2 && char.IsDigit(numeric[p.start]) && char.IsDigit(numeric[p.start - 2]) && ",，:：".IndexOf(numeric[p.start - 1]) >= 0)
                        problems.Add("长句切在数字中间：「" + numeric.Substring(0, p.start) + "|" + numeric.Substring(p.start) + "」");
            }
            if (!string.Concat(QAAnswerSpeech.SpeechSegments("前工院1987年拆除后在原地重建，总建筑面积达10,700平方米，是四牌楼校区最大的教学楼之一。").Select(x => x.speech).ToArray()).Contains("10700平方米"))
                problems.Add("「10,700平方米」读之前没有整理成「10700平方米」");
            foreach (string empty in new[] { "", "   ", "……" })
                if (QAAnswerSpeech.SpeechSegments(empty).Count != 0) problems.Add("「" + empty + "」应为 0 句");
            if (QAAnswerSpeech.SpeechSegments(null).Count != 0) problems.Add("null 应为 0 句");
            return Line(problems.Count == 0, "切句：按 。！？；!?; 和换行，引号括号跟前一句，长句在逗号后切、无标点长串 80 字硬切（不切开数字），讲解稿内容不丢", problems);
        }

        static string Speakable()
        {
            var problems = new List<string>();
            var cases = new[]
            {
                new[] { "礼堂建于1931年；后来扩建。", "礼堂建于1931年，后来扩建。" },
                // 2026-10-14 头显实测：「1929至1937年」的第一个年份后面没有「年」，规则文件把它读成「一千九百二十九」；后面跟着「年」时两头都补上「年」。
                new[] { "1929-1937年间建成。", "1929年至1937年间建成。" },
                new[] { "1929～1937年", "1929年至1937年" },
                new[] { "1929年-1937年间", "1929年至1937年间" },
                new[] { "1929-1937", "1929至1937" },
                // 2026-10-14 整体审查：千分位逗号、时刻（PC 上转写：「10,700」读成「十七百」，「8:30至22:00」读成「八三十至二十二零零零」）
                new[] { "总建筑面积达10,700平方米。", "总建筑面积达10700平方米。" },
                new[] { "共有1,234,567人。", "共有1234567人。" },
                new[] { "开放时间是上午8:30至晚上22:00。", "开放时间是上午8点30分至晚上22点。" },
                new[] { "08:05出发", "8点05分出发" },
                new[] { "1,2,3", "1,2,3" },
                new[] { "比赛3:2获胜", "比赛3:2获胜" },
                new[] { "约占50%的面积。", "约占百分之50的面积。" },
                new[] { "礼堂（大礼堂）建于1931年。", "礼堂，大礼堂，建于1931年。" },
                new[] { "「樱花教室」成为一景。", "樱花教室成为一景。" },
                new[] { "《东南大学校史》记载——", "东南大学校史记载。" },
                new[] { "1. 大礼堂", "1，大礼堂" },
                new[] { "- 大礼堂", "大礼堂" },
                new[] { "电话025-83792222。", "电话025，83792222。" },
                new[] { "OK!!!", "" },
                new[] { "……", "" },
            };
            foreach (var c in cases) Expect(problems, QAAnswerSpeech.SpeakableText(c[0]), c[1], c[0]);
            if (QAAnswerSpeech.SpeakableText(null) != "") problems.Add("null 应为空串");
            return Line(problems.Count == 0, "朗读前整理：分号括号破折号变停顿、年份区间读「至」、百分号读「百分之」、去掉引号书名号和列表符号、读不出的（纯英文、只有标点）为空（" + cases.Length + " 条）", problems);
        }

        static void Expect(List<string> problems, string actual, string expected, string what)
        {
            if (actual != expected) problems.Add(what + "：得到「" + actual + "」，应为「" + expected + "」");
        }

        static void ExpectSegments(List<string> problems, string text, params string[] expected)
        {
            var actual = QAAnswerSpeech.SpeechSegments(text);
            if (actual.Count != expected.Length)
            {
                problems.Add("「" + text.Replace("\n", "\\n") + "」切成 " + actual.Count + " 句：" + string.Join(" | ", actual.Select(s => text.Substring(s.start, s.length)).ToArray()));
                return;
            }
            for (int i = 0; i < expected.Length; i++)
            {
                var s = actual[i];
                if (s.start != text.IndexOf(expected[i], StringComparison.Ordinal) || text.Substring(s.start, s.length) != expected[i])
                    problems.Add("第 " + (i + 1) + " 句应为「" + expected[i] + "」（起点 " + text.IndexOf(expected[i], StringComparison.Ordinal) + "），得到「" + text.Substring(s.start, s.length) + "」（起点 " + s.start + "）");
                if (s.speech != QAAnswerSpeech.SpeakableText(expected[i])) problems.Add("第 " + (i + 1) + " 句的朗读文字「" + s.speech + "」");
            }
        }

        static string Strip(string text)
        {
            return new string((text ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
        }

        // ---------------------------------------------------------------- Play Mode：朗读流程（不接问答面板）

        static IEnumerator RunFlow(List<string> report)
        {
            report.AddRange(StaticChecks());
            var sim = QAAnswerSpeech.Simulation;
            var view = Object.FindObjectOfType<QAPanelView>(true);
            if (sim == null || view == null)
            {
                report.Add(Line(false, "准备", new[] { "不是编辑器模拟，或场景里没有 QAPanelView" }));
                yield break;
            }
            // 场景里问答面板上的 QAAnswerSpeech 只在面板打开时工作：先关掉面板，只让临时物体响应模拟引擎。
            var manager = PanelManager.Instance;
            if (manager != null && manager.IsOpen(PanelManager.QaId))
            {
                manager.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
            }

            var go = new GameObject("QATTS_Test");
            go.SetActive(false);
            var speech = go.AddComponent<QAAnswerSpeech>();
            speech.answerBody = view.answerBody;
            go.SetActive(true);
            int savedVolume = TourSettings.NarrationVolumeLevel;
            float savedRate = sim.secondsPerChar;
            float savedGap = speech.sentenceGap;
            try
            {
                Reset(sim);
                sim.secondsPerChar = 0.02f;
                var three = QAAnswerSpeech.SpeechSegments(Three).Select(s => s.speech).ToList();

                // ---- 1. 依次合成、依次播放、读完
                var problems = new List<string>();
                speech.PlayedLog.Clear();
                int completed = speech.CompletedCount;
                bool started = speech.Speak(Three);
                if (!started) problems.Add("Speak 返回 false");
                if (speech.State != QAAnswerSpeech.SpeechState.Waiting) problems.Add("Speak 之后应先等待，实际 " + speech.State);
                bool sawSpeaking = false;
                double until = EditorApplication.timeSinceStartup + 6;
                while (speech.State != QAAnswerSpeech.SpeechState.Idle && EditorApplication.timeSinceStartup < until)
                {
                    if (speech.State == QAAnswerSpeech.SpeechState.Speaking) sawSpeaking = true;
                    yield return TourEditorRegression.Frames(1);
                }
                if (!sawSpeaking) problems.Add("没有进入朗读中");
                if (!sim.synthesized.SequenceEqual(three)) problems.Add("合成的句子 " + string.Join(" | ", sim.synthesized.ToArray()));
                if (!speech.PlayedLog.SequenceEqual(three)) problems.Add("播放的句子 " + string.Join(" | ", speech.PlayedLog.ToArray()));
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.CompletedCount != completed + 1 || speech.LastStopReason != QAAnswerSpeech.ReasonFinished)
                    problems.Add("读完后 " + speech.State + "，读完次数 +" + (speech.CompletedCount - completed) + "，原因 " + speech.LastStopReason);
                if (speech.LiveClips != 0) problems.Add("读完还有 " + speech.LiveClips + " 个 AudioClip");
                report.Add(Line(problems.Count == 0, "三句话：先等待再朗读，按顺序合成和播放，读完回到空闲、释放所有 AudioClip", problems));

                // ---- 2. 音量跟随「讲解音量」，调到 0 继续读，调回立即恢复
                problems = new List<string>();
                sim.secondsPerChar = 0.08f;
                speech.Speak(Three);
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 2)) yield return step;
                TourSettings.NarrationVolumeLevel = 3;
                if (!Mathf.Approximately(speech.Source.volume, 0.3f)) problems.Add("调到 3 格后音量 " + speech.Source.volume);
                TourSettings.NarrationVolumeLevel = 0;
                if (!Mathf.Approximately(speech.Source.volume, 0f)) problems.Add("调到 0 后音量 " + speech.Source.volume);
                yield return TourEditorRegression.Frames(3);
                if (speech.State != QAAnswerSpeech.SpeechState.Speaking) problems.Add("音量 0 时朗读停了：" + speech.State);
                TourSettings.NarrationVolumeLevel = 10;
                if (!Mathf.Approximately(speech.Source.volume, 1f)) problems.Add("调回 10 格后音量 " + speech.Source.volume);
                speech.Stop("测试");
                TourSettings.NarrationVolumeLevel = savedVolume;
                report.Add(Line(problems.Count == 0, "音量跟随设置里的「讲解音量」，朗读中调整当帧生效；调到 0 继续读（静音）", problems));
                sim.secondsPerChar = 0.02f;

                // ---- 3. 模型还在加载：先等，加载好就开始
                problems = new List<string>();
                Reset(sim);
                sim.loading = true;
                speech.Speak(Three);
                yield return TourEditorRegression.Seconds(0.3);
                if (speech.State != QAAnswerSpeech.SpeechState.Waiting || sim.synthesized.Count != 0) problems.Add("加载中应等待且不合成：" + speech.State + "，已合成 " + sim.synthesized.Count);
                sim.loading = false;
                foreach (var step in WaitFor(() => sim.synthesized.Count > 0, 0.5)) yield return step;
                if (sim.synthesized.Count == 0) problems.Add("加载好 0.5 秒内没有开始合成");
                speech.Stop("测试");
                report.Add(Line(problems.Count == 0, "回答比模型先到：等模型加载好再读", problems));

                // ---- 4. 等模型时面板关掉：模型加载好后不会自己开始读
                problems = new List<string>();
                Reset(sim);
                speech.PlayedLog.Clear();
                sim.loading = true;
                speech.Speak(Three);
                go.SetActive(false);
                sim.loading = false;
                yield return TourEditorRegression.Seconds(0.5);
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.LastStopReason != QAAnswerSpeech.ReasonPanelClosed) problems.Add("面板关闭后 " + speech.State + "，原因 " + speech.LastStopReason);
                if (speech.PlayedLog.Count != 0 || sim.synthesized.Count != 0) problems.Add("关闭后仍合成 " + sim.synthesized.Count + " 句、播放 " + speech.PlayedLog.Count + " 句");
                go.SetActive(true);
                report.Add(Line(problems.Count == 0, "等模型时关掉面板：停止，模型加载好后也不会自己开始读", problems));

                // ---- 5. 模型加载失败
                problems = new List<string>();
                Reset(sim);
                sim.loadFails = true;
                bool startedWithoutEngine = speech.Speak(Three);
                if (startedWithoutEngine) problems.Add("模型失败时 Speak 返回 true");
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.LastStopReason != QAAnswerSpeech.ReasonEngine) problems.Add(speech.State + "，原因 " + speech.LastStopReason);
                if (!QAAnswerSpeech.EngineFailed || QAAnswerSpeech.EngineReady) problems.Add("EngineFailed=" + QAAnswerSpeech.EngineFailed + " EngineReady=" + QAAnswerSpeech.EngineReady);
                if (sim.synthesized.Count != 0) problems.Add("模型失败时仍合成了 " + sim.synthesized.Count + " 句");
                report.Add(Line(problems.Count == 0, "模型加载失败：不读，回到空闲（原因「" + QAAnswerSpeech.ReasonEngine + "」）", problems));
                sim.loadFails = false;

                // ---- 6. 合成失败：跳过一句继续；连续 3 句失败就停止
                problems = new List<string>();
                Reset(sim);
                speech.PlayedLog.Clear();
                completed = speech.CompletedCount;
                sim.failNext = 1;
                speech.Speak(Three);
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Idle, 6)) yield return step;
                if (!speech.PlayedLog.SequenceEqual(three.Skip(1))) problems.Add("失败 1 句后播放 " + string.Join(" | ", speech.PlayedLog.ToArray()));
                if (speech.CompletedCount != completed + 1 || speech.LastStopReason != QAAnswerSpeech.ReasonFinished) problems.Add("失败 1 句后没有读完：" + speech.LastStopReason);
                speech.PlayedLog.Clear();
                sim.failNext = 3;
                speech.Speak(Three + "对吗？");
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Idle, 6)) yield return step;
                if (speech.LastStopReason != QAAnswerSpeech.ReasonFailures || speech.PlayedLog.Count != 0) problems.Add("连续 3 句失败后：原因 " + speech.LastStopReason + "，播放 " + speech.PlayedLog.Count + " 句");
                report.Add(Line(problems.Count == 0, "合成失败：跳过这一句继续读；连续 3 句失败就停止", problems));

                // ---- 7. 朗读中停止
                problems = new List<string>();
                Reset(sim);
                sim.secondsPerChar = 0.08f;
                speech.Speak(Three);
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 2)) yield return step;
                speech.Stop("测试");
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.Source.isPlaying || speech.LiveClips != 0 || speech.LastStopReason != "测试")
                    problems.Add(speech.State + " isPlaying=" + speech.Source.isPlaying + " clips=" + speech.LiveClips + " 原因 " + speech.LastStopReason);
                report.Add(Line(problems.Count == 0, "朗读中 Stop：当帧停下、释放 AudioClip", problems));

                // ---- 8. 应用进后台
                problems = new List<string>();
                speech.Speak(Three);
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 2)) yield return step;
                go.SendMessage("OnApplicationPause", true);
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.LastStopReason != QAAnswerSpeech.ReasonPaused) problems.Add(speech.State + "，原因 " + speech.LastStopReason);
                report.Add(Line(problems.Count == 0, "应用进后台：停止", problems));
                sim.secondsPerChar = 0.02f;

                // ---- 9. 没有能读的字（Review Focus 1）
                problems = new List<string>();
                Reset(sim);
                if (speech.Speak("OK!!!")) problems.Add("纯英文时 Speak 返回 true");
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || sim.synthesized.Count != 0) problems.Add(speech.State + "，合成 " + sim.synthesized.Count);
                report.Add(Line(problems.Count == 0, "回答里没有能读的字（纯英文）：不读，保持空闲", problems));

                // ---- 10. 很长的回答（Review Focus 2）
                problems = new List<string>();
                Reset(sim);
                string all = string.Join("\n", TourNarrationScripts.Scripts.Values.ToArray());
                string longText = all;
                while (longText.Length < 1500) longText += "\n" + all;
                sim.secondsPerChar = 0.001f;
                speech.sentenceGap = 0f;
                completed = speech.CompletedCount;
                int maxClips = 0;
                speech.Speak(longText);
                until = EditorApplication.timeSinceStartup + 40;
                while (speech.State != QAAnswerSpeech.SpeechState.Idle && EditorApplication.timeSinceStartup < until)
                {
                    maxClips = Mathf.Max(maxClips, speech.LiveClips);
                    yield return TourEditorRegression.Frames(1);
                }
                if (speech.CompletedCount != completed + 1) problems.Add("长文没有读完：" + speech.State + "，原因 " + speech.LastStopReason);
                if (maxClips > 2) problems.Add("同时存在 " + maxClips + " 个 AudioClip");
                if (speech.LiveClips != 0) problems.Add("读完还有 " + speech.LiveClips + " 个 AudioClip");
                report.Add(Line(problems.Count == 0, "约 " + longText.Length + " 字的长回答（" + QAAnswerSpeech.SpeechSegments(longText).Count + " 句）：同时最多 " + maxClips + " 个 AudioClip，读完全部释放", problems));
                speech.sentenceGap = savedGap;
                sim.secondsPerChar = 0.02f;

                // ---- 11. 读到一半换一段（Review Focus 3）
                problems = new List<string>();
                Reset(sim);
                speech.PlayedLog.Clear();
                const string other = "梅庵坐落于六朝松旁。它建于1914年。";
                var otherSpeech = QAAnswerSpeech.SpeechSegments(other).Select(s => s.speech).ToList();
                sim.secondsPerChar = 0.08f;
                speech.Speak(Three);
                foreach (var step in WaitFor(() => speech.PlayedLog.Count == 1, 3)) yield return step;
                int mark = speech.PlayedLog.Count;
                speech.Speak(other);
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Idle, 6)) yield return step;
                var after = speech.PlayedLog.Skip(mark).ToList();
                if (!after.SequenceEqual(otherSpeech)) problems.Add("换段后播放 " + string.Join(" | ", after.ToArray()));
                report.Add(Line(problems.Count == 0, "读到一半来了新回答：旧回答的句子一句也不再播，新回答从头读完", problems));

                // ---- 12. 连点「停止 / 朗读」（2026-10-14 整体审查）：引擎一次只合成一句、合成中不能取消；停掉的会话还在排队的请求要取消，
                //      最后一次朗读的第一句最多多等正在合成的那一句（设计 4.5），不能每点一次多等一句
                problems = new List<string>();
                Reset(sim);
                sim.secondsPerChar = 0.02f;
                sim.synthSeconds = 0.6f;
                speech.Speak(Three);
                yield return TourEditorRegression.Seconds(0.1);
                for (int i = 0; i < 2; i++)
                {
                    speech.Stop("测试");
                    speech.Speak(Three);
                    yield return TourEditorRegression.Seconds(0.1);
                }
                speech.Stop("测试");
                double toggledAt = EditorApplication.timeSinceStartup;
                speech.Speak(Three);
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 5)) yield return step;
                double firstSound = EditorApplication.timeSinceStartup - toggledAt;
                if (speech.State != QAAnswerSpeech.SpeechState.Speaking) problems.Add("最后一次朗读没有出声：" + speech.State);
                else if (firstSound > 2 * sim.synthSeconds + 0.35) problems.Add("连点后第一句等了 " + firstSound.ToString("0.00") + " s（应不超过正在合成的一句加自己的一句，约 " + (2 * sim.synthSeconds).ToString("0.0") + " s）");
                speech.Stop("测试");
                yield return TourEditorRegression.Seconds(2 * sim.synthSeconds); // 等正在合成的那句结束，免得影响后面的检查
                report.Add(Line(problems.Count == 0, "连点「停止 / 朗读」：停掉的会话排队中的合成请求被取消，最后一次朗读第一句等 " + firstSound.ToString("0.00") + " s（每句合成 " + sim.synthSeconds + " s）", problems));
            }
            finally
            {
                Reset(sim);
                sim.secondsPerChar = savedRate;
                speech.sentenceGap = savedGap;
                TourSettings.NarrationVolumeLevel = savedVolume;
                Object.Destroy(go);
            }
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- Play Mode：问答面板

        const string ShortQuestion = "大礼堂是什么时候建的";

        static IEnumerator RunPanel(List<string> report)
        {
            var manager = PanelManager.Instance;
            var qa = Object.FindObjectOfType<QAPanelController>(true);
            var view = Object.FindObjectOfType<QAPanelView>(true);
            var speech = view != null ? view.speech : null;
            var voice = view != null ? view.voiceInput : null;
            var sim = QAAnswerSpeech.Simulation;
            var hall = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "hall11");
            if (manager == null || qa == null || view == null || speech == null || voice == null || sim == null || view.speechButton == null || hall == null)
            {
                report.Add(Line(false, "问答面板 准备", new[] { "缺少 PanelManager / QAPanelController / QAPanelView.speech / speechButton / 语音输入 / hall11，或不是编辑器模拟" }));
                yield break;
            }

            var savedState = qa.State;
            bool savedMock = qa.useMockResponse;
            var savedProtocol = qa.protocol;
            var savedOutcome = qa.mockOutcome;
            bool? savedVoice = QAVoiceAvailability.Simulated;
            float savedRate = sim.secondsPerChar;
            var font = view.answerBody.font;
            try
            {
                qa.useMockResponse = true;
                qa.mockOutcome = QAPanelController.MockOutcome.Success;
                qa.protocol = QAPanelController.QaProtocol.Ragflow; // 没识别地标也能提问
                QAVoiceAvailability.Simulated = true;
                Reset(sim);
                sim.secondsPerChar = 0.01f;
                SetIdle(qa); // 下面第一项要求打开面板时是空闲页；排在前面的检查提过问时状态会停在回答 / 失败

                // ---- 空闲页、思考中都不显示按钮
                var problems = new List<string>();
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                qa.questionInput.text = "";
                yield return TourEditorRegression.Frames(2);
                if (view.speechButton.gameObject.activeSelf) problems.Add("空闲页显示了按钮");
                if (speech.Source == null || speech.Source != view.GetComponent<AudioSource>()) problems.Add("打开面板后 QAAnswerSpeech 没有用 Question 上的 AudioSource");
                qa.questionInput.text = ShortQuestion;
                view.sendButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(2);
                if (qa.State != QAPanelController.QaState.Sending || view.speechButton.gameObject.activeSelf) problems.Add("思考中：" + qa.State + "，按钮显示=" + view.speechButton.gameObject.activeSelf);
                report.Add(Line(problems.Count == 0, "空闲页、思考中不显示「停止 / 朗读」", problems));

                // ---- 回答后开始读，按钮「停止」
                problems = new List<string>();
                foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Answered, 3)) yield return step;
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 2)) yield return step;
                yield return TourEditorRegression.Frames(2);
                if (speech.Text != QAPanelView.Sanitize(qa.LastAnswer, font)) problems.Add("读的文字和回答区不一致：「" + speech.Text + "」");
                if (speech.State != QAAnswerSpeech.SpeechState.Speaking) problems.Add("回答后没有开始读：" + speech.State);
                if (!view.speechButton.gameObject.activeInHierarchy || Label(view) != QAAnswerSpeech.StopLabel || Icon(view) != view.theme.FindIcon(QAAnswerSpeech.StopIcon))
                    problems.Add("按钮 显示=" + view.speechButton.gameObject.activeInHierarchy + "「" + Label(view) + "」图标 " + (Icon(view) != null ? Icon(view).name : "无"));
                report.Add(Line(problems.Count == 0, "回答后自动朗读（文字与回答区相同），按钮显示「停止」和停止图标", problems));
                foreach (var step in Shot("回答朗读_朗读中")) yield return step;

                // ---- 点「停止」→「朗读」；再点从第一句重读
                problems = new List<string>();
                view.speechButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(2);
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.LastStopReason != QAAnswerSpeech.ReasonButton) problems.Add("点「停止」后 " + speech.State + "，原因 " + speech.LastStopReason);
                if (Label(view) != QAAnswerSpeech.SpeakLabel || Icon(view) != view.theme.FindIcon(QAAnswerSpeech.SpeakIcon)) problems.Add("停止后按钮「" + Label(view) + "」");
                foreach (var step in Shot("回答朗读_已停止")) yield return step;
                int startCount = speech.StartCount;
                view.speechButton.onClick.Invoke();
                foreach (var step in WaitFor(() => speech.SegmentIndex == 0, 2)) yield return step;
                if (speech.StartCount != startCount + 1 || speech.SegmentIndex != 0) problems.Add("再点没有从第一句读：开始次数 +" + (speech.StartCount - startCount) + "，第 " + speech.SegmentIndex + " 句");
                speech.Stop("测试");
                report.Add(Line(problems.Count == 0, "点「停止」停下、按钮变「朗读」和喇叭图标；再点「朗读」从第一句重读", problems));

                // ---- 跟读翻页
                problems = new List<string>();
                string longQuestion = TourNarrationScripts.Scripts["seu_dlt_01"].Replace("\n", "") + TourNarrationScripts.Scripts["seu_qian_01"];
                qa.questionInput.text = longQuestion;
                view.sendButton.onClick.Invoke();
                foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Answered, 3)) yield return step;
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 2)) yield return step;
                var pageStarts = QAPanelView.PageStarts(QAPanelView.Sanitize(qa.LastAnswer, font), view.Pages);
                if (view.PageCount < 3) problems.Add("长回答只有 " + view.PageCount + " 页");
                var visited = new List<int>();
                int lastSegment = -1, sameFrames = 0, mismatches = 0;
                double until = EditorApplication.timeSinceStartup + 60;
                while (speech.State != QAAnswerSpeech.SpeechState.Idle && EditorApplication.timeSinceStartup < until)
                {
                    int segment = speech.SegmentIndex;
                    sameFrames = segment == lastSegment ? sameFrames + 1 : 0;
                    lastSegment = segment;
                    if (segment >= 0 && sameFrames == 3)
                    {
                        int expected = QAPanelView.PageOf(pageStarts, speech.Segments[segment].start);
                        if (view.PageIndex != expected) mismatches++;
                        if (visited.Count == 0 || visited[visited.Count - 1] != view.PageIndex) visited.Add(view.PageIndex);
                    }
                    yield return TourEditorRegression.Frames(1);
                }
                if (mismatches > 0) problems.Add(mismatches + " 句时页码不是这句所在的页");
                if (view.PageIndex != view.PageCount - 1) problems.Add("读完停在第 " + (view.PageIndex + 1) + "/" + view.PageCount + " 页");
                if (visited.Count < Math.Min(3, view.PageCount)) problems.Add("只经过了 " + visited.Count + " 页：" + string.Join(",", visited.Select(p => (p + 1).ToString()).ToArray()));
                report.Add(Line(problems.Count == 0, "跟读翻页：" + view.PageCount + " 页的长回答，读到哪句就翻到那句所在的页（经过 " + string.Join("→", visited.Select(p => (p + 1).ToString()).ToArray()) + "）", problems));

                // ---- 朗读中手动翻页后不再跟随；再点「朗读」恢复跟随并回到第 1 页
                problems = new List<string>();
                view.speechButton.onClick.Invoke();
                foreach (var step in WaitFor(() => speech.SegmentIndex == 0, 2)) yield return step;
                yield return TourEditorRegression.Frames(3);
                if (view.PageIndex != 0 || !view.FollowingSpeech) problems.Add("重读时 第 " + (view.PageIndex + 1) + " 页，跟随=" + view.FollowingSpeech);
                view.nextButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(2);
                if (view.FollowingSpeech || view.PageIndex != 1) problems.Add("手动翻页后 跟随=" + view.FollowingSpeech + "，第 " + (view.PageIndex + 1) + " 页");
                until = EditorApplication.timeSinceStartup + 20;
                while (speech.State != QAAnswerSpeech.SpeechState.Idle && EditorApplication.timeSinceStartup < until)
                {
                    if (view.PageIndex != 1) { problems.Add("手动翻页后又被自动翻到第 " + (view.PageIndex + 1) + " 页"); break; }
                    yield return TourEditorRegression.Frames(1);
                }
                view.speechButton.onClick.Invoke();
                foreach (var step in WaitFor(() => speech.SegmentIndex == 0, 2)) yield return step;
                yield return TourEditorRegression.Frames(3);
                if (!view.FollowingSpeech || view.PageIndex != 0) problems.Add("再点「朗读」后 跟随=" + view.FollowingSpeech + "，第 " + (view.PageIndex + 1) + " 页");
                speech.Stop("测试");
                report.Add(Line(problems.Count == 0, "朗读中手动翻页：本次不再自动翻页；再点「朗读」恢复跟随、回到第 1 页", problems));

                // ---- 停止条件
                problems = new List<string>();
                qa.questionInput.text = ShortQuestion;
                view.sendButton.onClick.Invoke();
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 3)) yield return step;
                qa.questionInput.text = "前工院什么时候命名的";
                view.sendButton.onClick.Invoke();
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.LastStopReason != QAAnswerSpeech.ReasonNewQuestion) problems.Add("发送新问题：" + speech.State + "，原因 " + speech.LastStopReason);
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 3)) yield return step;
                if (!speech.Text.Contains("前工院什么时候命名的")) problems.Add("没有读新回答：「" + speech.Text + "」");

                manager.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.LastStopReason != QAAnswerSpeech.ReasonPanelClosed) problems.Add("关闭面板：" + speech.State + "，原因 " + speech.LastStopReason);
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || Label(view) != QAAnswerSpeech.SpeakLabel || !view.speechButton.gameObject.activeInHierarchy)
                    problems.Add("重新打开面板应显示回答和「朗读」、不自动读：" + speech.State + "「" + Label(view) + "」");

                view.speechButton.onClick.Invoke();
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 2)) yield return step;
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(1);
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.LastStopReason != QAAnswerSpeech.ReasonVoiceInput) problems.Add("语音输入：" + speech.State + "，原因 " + speech.LastStopReason);
                voice.Cancel();
                yield return TourEditorRegression.Frames(2);

                // 叮东对话问答（2026-10-25）：对话里没有「服务器」，点了也不打开、不打断朗读
                view.speechButton.onClick.Invoke();
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 2)) yield return step;
                view.OnServerClicked();
                yield return TourEditorRegression.Frames(2);
                if (speech.State == QAAnswerSpeech.SpeechState.Idle || !view.speechButton.gameObject.activeSelf || view.ServerViewOpen) problems.Add("对话里点「服务器」：朗读 " + speech.State + "，按钮显示=" + view.speechButton.gameObject.activeSelf + "，服务器页=" + view.ServerViewOpen);

                TourTargetSimulator.SetStatus(hall, Vuforia.Status.TRACKED, 0.5f, 0.283f);
                yield return TourEditorRegression.Frames(2);
                foreach (var step in WaitFor(() => TargetFoundEffect.ActiveCount == 0, 4)) yield return step;
                if (speech.State == QAAnswerSpeech.SpeechState.Idle)
                {
                    view.speechButton.onClick.Invoke();
                    foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 2)) yield return step;
                }
                NarrationPlayback.PlayOrResume();
                yield return TourEditorRegression.Frames(2);
                if (NarrationPlayback.State != NarrationState.Playing) problems.Add("识别大礼堂后讲解没有播起来：" + NarrationPlayback.State);
                else if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.LastStopReason != QAAnswerSpeech.ReasonNarration) problems.Add("讲解开始：" + speech.State + "，原因 " + speech.LastStopReason);
                if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
                TourTargetSimulator.SetStatus(hall, Vuforia.Status.NO_POSE, 0.5f, 0.283f);
                yield return TourEditorRegression.Frames(2);
                report.Add(Line(problems.Count == 0, "停止：发送新问题（随后读新回答）、关闭面板（重新打开不自动读）、开始语音输入、讲解开始；对话里没有「服务器」，不打断朗读", problems));

                // ---- 失败不读；模型加载失败不读、按钮隐藏、服务器信息写原因
                problems = new List<string>();
                if (!manager.IsOpen(PanelManager.QaId))
                {
                    manager.OnNavClicked(PanelManager.QaId);
                    yield return TourEditorRegression.Seconds(0.4);
                }
                qa.mockOutcome = QAPanelController.MockOutcome.Failure;
                qa.questionInput.text = ShortQuestion;
                view.sendButton.onClick.Invoke();
                foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Failed, 8)) yield return step;
                yield return TourEditorRegression.Frames(2);
                if (qa.State != QAPanelController.QaState.Failed || speech.State != QAAnswerSpeech.SpeechState.Idle || view.speechButton.gameObject.activeSelf)
                    problems.Add("请求失败：" + qa.State + "，朗读 " + speech.State + "，按钮显示=" + view.speechButton.gameObject.activeSelf);
                qa.mockOutcome = QAPanelController.MockOutcome.Success;
                sim.loadFails = true;
                qa.questionInput.text = ShortQuestion;
                view.sendButton.onClick.Invoke();
                foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Answered, 3)) yield return step;
                yield return TourEditorRegression.Frames(3);
                if (speech.State != QAAnswerSpeech.SpeechState.Idle || speech.LastStopReason != QAAnswerSpeech.ReasonEngine || view.speechButton.gameObject.activeSelf)
                    problems.Add("模型失败：朗读 " + speech.State + "，原因 " + speech.LastStopReason + "，按钮显示=" + view.speechButton.gameObject.activeSelf);
                // 叮东对话问答：对话里没有服务器信息页，朗读状态的说明（原来写在那一页上）照样给得出
                if (!QAAnswerSpeech.Description.Contains("不可用（编辑器模拟）")) problems.Add("朗读说明里没有「不可用」：" + QAAnswerSpeech.Description);
                sim.loadFails = false;
                report.Add(Line(problems.Count == 0, "请求失败不读；模型加载失败时有回答也不读、按钮隐藏，朗读说明写「不可用」", problems));
            }
            finally
            {
                Reset(sim);
                sim.secondsPerChar = savedRate;
                speech.Stop("测试");
                voice.Cancel();
                qa.useMockResponse = savedMock;
                qa.protocol = savedProtocol;
                qa.mockOutcome = savedOutcome;
                if (qa.questionInput != null) qa.questionInput.text = "";
                QAVoiceAvailability.Simulated = savedVoice;
                QAVoiceAvailability.Refresh();
                if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
                TourTargetSimulator.SetStatus(hall, Vuforia.Status.NO_POSE, 0.5f, 0.283f);
                if (manager.IsOpen(PanelManager.QaId)) manager.CloseCurrent();
                RestoreState(qa, savedState);
            }
            yield return TourEditorRegression.Seconds(0.4);
            report.Add(Line(savedState != QAPanelController.QaState.Idle || qa.State == QAPanelController.QaState.Idle,
                "问答面板检查：开始时问答状态是空闲（Idle）就复位为空闲，不把提过问的状态留给后面的检查", new[] { "开始时 " + savedState + "，现在是 " + qa.State }));
        }

        // ---------------------------------------------------------------- Play Mode：数字人说话动作、背景音乐避让

        static IEnumerator RunAvatar(List<string> report)
        {
            var manager = PanelManager.Instance;
            var qa = Object.FindObjectOfType<QAPanelController>(true);
            var view = Object.FindObjectOfType<QAPanelView>(true);
            var speech = view != null ? view.speech : null;
            var audio = Object.FindObjectOfType<AudioFeedback>(true);
            var sim = QAAnswerSpeech.Simulation;
            var hall = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "hall11");
            if (manager == null || qa == null || view == null || speech == null || audio == null || sim == null || hall == null)
            {
                report.Add(Line(false, "数字人 准备", new[] { "缺少 PanelManager / QAPanelController / QAPanelView.speech / AudioFeedback / hall11，或不是编辑器模拟" }));
                yield break;
            }

            var savedState = qa.State;
            bool savedMock = qa.useMockResponse;
            var savedProtocol = qa.protocol;
            var savedOutcome = qa.mockOutcome;
            float savedRate = sim.secondsPerChar;
            try
            {
                qa.useMockResponse = true;
                qa.mockOutcome = QAPanelController.MockOutcome.Success;
                qa.protocol = QAPanelController.QaProtocol.Ragflow;
                Reset(sim);
                sim.secondsPerChar = 0.08f;

                var problems = new List<string>();
                TourTargetSimulator.SetStatus(hall, Vuforia.Status.TRACKED, 0.5f, 0.283f);
                yield return TourEditorRegression.Frames(2);
                foreach (var step in WaitFor(() => TargetFoundEffect.ActiveCount == 0, 4)) yield return step;
                var avatar = Object.FindObjectsOfType<DingdongGuide>(true).FirstOrDefault(a => a.isActiveAndEnabled);   // 叮东吉祥物（2026-10-20）起数字人是叮东
                if (avatar == null || avatar.Animator == null)
                {
                    report.Add(Line(false, "数字人 准备", new[] { "识别大礼堂后没有显示数字人" }));
                    yield break;
                }
                if (!manager.IsOpen(PanelManager.QaId))
                {
                    manager.OnNavClicked(PanelManager.QaId);
                    yield return TourEditorRegression.Seconds(0.4);
                }
                qa.questionInput.text = ShortQuestion;
                view.sendButton.onClick.Invoke();
                foreach (var step in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 3)) yield return step;
                yield return TourEditorRegression.Frames(3);
                bool talking = avatar.Talking, talkParam = avatar.Animator.GetBool(DingdongGuide.TalkParam), ducking = audio.IsDucking;
                if (speech.State != QAAnswerSpeech.SpeechState.Speaking) problems.Add("没有开始朗读：" + speech.State);
                if (!talking || !talkParam) problems.Add("朗读中数字人没有说话：Talking=" + talking + " Talk=" + talkParam);
                if (!ducking) problems.Add("朗读中背景音乐没有降低");
                // 用户 2026-10-14 确认：朗读、语音输入录音时背景音乐降到 2%（讲解、视频仍是 5%）。
                float speechLevel = TourSettings.MusicOn ? audio.speechMusicVolume : 0f;
                if (!Mathf.Approximately(audio.speechMusicVolume, 0.02f)) problems.Add("朗读 / 录音时的音乐音量应为 2%，实际 " + audio.speechMusicVolume);
                if (!Mathf.Approximately(audio.MusicTarget, speechLevel)) problems.Add("朗读中音乐目标音量 " + audio.MusicTarget + "（应为 " + speechLevel + "）");
                view.speechButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(3);
                if (NarrationPlayback.State == NarrationState.Playing) problems.Add("讲解在播，无法核对停止后的状态");
                if (avatar.Talking || avatar.Animator.GetBool(DingdongGuide.TalkParam) || audio.IsDucking)
                    problems.Add("停止后 Talking=" + avatar.Talking + " Talk=" + avatar.Animator.GetBool(DingdongGuide.TalkParam) + " 降低音乐=" + audio.IsDucking);
                report.Add(Line(problems.Count == 0, "朗读时数字人做说话动作、背景音乐降到 2%；停止后 3 帧内恢复", problems));

                // ---- 语音输入录音时背景音乐同样降到 2%，结束后恢复
                problems = new List<string>();
                var voice = view.voiceInput;
                voice.OnVoiceButtonClicked();
                foreach (var step in WaitFor(() => voice.State == QALocalVoiceInput.VoiceState.Listening, 2)) yield return step;
                yield return TourEditorRegression.Frames(2);
                if (voice.State != QALocalVoiceInput.VoiceState.Listening) problems.Add("没有进入录音：" + voice.State);
                if (!audio.IsDucking || !Mathf.Approximately(audio.MusicTarget, speechLevel)) problems.Add("录音时 降低音乐=" + audio.IsDucking + "，目标音量 " + audio.MusicTarget + "（应为 " + speechLevel + "）");
                voice.Cancel();
                yield return TourEditorRegression.Frames(3);
                float normal = TourSettings.MusicOn ? audio.musicVolume : 0f;
                if (audio.IsDucking || !Mathf.Approximately(audio.MusicTarget, normal)) problems.Add("录音结束后 降低音乐=" + audio.IsDucking + "，目标音量 " + audio.MusicTarget + "（应为 " + normal + "）");
                report.Add(Line(problems.Count == 0, "语音输入录音时背景音乐降到 2%，结束后恢复", problems));
            }
            finally
            {
                Reset(sim);
                sim.secondsPerChar = savedRate;
                speech.Stop("测试");
                if (view.voiceInput != null) view.voiceInput.Cancel();
                qa.useMockResponse = savedMock;
                qa.protocol = savedProtocol;
                qa.mockOutcome = savedOutcome;
                if (qa.questionInput != null) qa.questionInput.text = "";
                TourTargetSimulator.SetStatus(hall, Vuforia.Status.NO_POSE, 0.5f, 0.283f);
                if (manager.IsOpen(PanelManager.QaId)) manager.CloseCurrent();
                RestoreState(qa, savedState);
            }
            yield return TourEditorRegression.Seconds(0.4);
            report.Add(Line(savedState != QAPanelController.QaState.Idle || qa.State == QAPanelController.QaState.Idle,
                "数字人检查：开始时问答状态是空闲（Idle）就复位为空闲，不把提过问的状态留给后面的检查", new[] { "开始时 " + savedState + "，现在是 " + qa.State }));
        }

        /// <summary>
        /// 检查里提过问，QAPanelController 会停在回答 / 失败状态；它没有回到 Idle 的公开方法。开始时是 Idle 就用反射复位
        /// （同任务 11 的做法，只在回归里用），免得后面"打开面板应是空闲页"的检查（例如 D2 语音输入）受影响。
        /// </summary>
        static void RestoreState(QAPanelController qa, QAPanelController.QaState saved)
        {
            if (saved == QAPanelController.QaState.Idle) SetIdle(qa);
        }

        static void SetIdle(QAPanelController qa)
        {
            if (qa.State == QAPanelController.QaState.Idle) return;
            typeof(QAPanelController).GetMethod("SetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(qa, new object[] { QAPanelController.QaState.Idle });
        }

        static string Label(QAPanelView view)
        {
            var label = view.speechButton.transform.Find("Label");
            var text = label != null ? label.GetComponent<TMPro.TMP_Text>() : null;
            return text != null ? text.text : "";
        }

        static Sprite Icon(QAPanelView view)
        {
            var icon = view.speechButton.transform.Find("Icon");
            var image = icon != null ? icon.GetComponent<UnityEngine.UI.Image>() : null;
            return image != null ? image.sprite : null;
        }

        static IEnumerable<object> Shot(string name)
        {
            if (TourEditorRegression.CurrentShotDir == null) yield break;
            yield return TourEditorRegression.Seconds(0.25);
            TourEditorRegression.PanelShot(name);
        }

        static void Reset(QAAnswerSpeech.SimulatedEngine sim)
        {
            sim.loadFails = false;
            sim.loading = false;
            sim.failNext = 0;
            sim.synthSeconds = 0f;
            sim.synthesized.Clear();
            // 龙铃音色（2026-10-23）：这里的检查都按"没配阿里云 Key"跑
            sim.onlineEnabled = false;
            sim.onlineFailCount = 0;
            sim.onlineFailAfter = 0;
            sim.onlineSeconds = 0f;
            sim.onlineSynthesized.Clear();
            QAAnswerSpeech.ResetOnlineState();
        }

        static IEnumerable<object> WaitFor(Func<bool> condition, double timeout)
        {
            double until = EditorApplication.timeSinceStartup + timeout;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
        }
    }
}
#endif

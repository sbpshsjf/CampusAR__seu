#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 龙铃音色（2026-10-23）的检查：CosyVoice 协议（纯函数）、WebSocket 客户端（对本机假服务）。
    /// Unity 编辑器的 Mono 里 HttpListener 不支持 WebSocket（AcceptWebSocketAsync 未实现），假服务 FakeCosyVoice 用 TcpListener
    /// 自己做握手和收发帧（RFC 6455 的最小子集：文本、二进制、关闭，客户端帧带掩码）。
    /// 菜单「SRTP/龙铃/真服务试合成一句」只给人工用（读项目外的 Key 文件），不进回归。
    /// </summary>
    static class TourLonglingChecks
    {
        const string TestKey = "sk-test-longling-0123456789";

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("龙铃：协议与客户端", RunClient);
            TourEditorRegression.RegisterRoutine("龙铃：在线与退回", RunOnline);
            TourEditorRegression.RegisterRoutine("龙铃：研究记录", RunResearch);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "龙铃 " + title, problems);
        }

        // ---------------------------------------------------------------- 静态检查

        [MenuItem("SRTP/编辑器回归/龙铃检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourLonglingChecks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.Add(RunTaskJson());
            lines.Add(ContinueRoundTrip());
            lines.Add(ParseEvents());
            lines.Add(PcmSamples());
            lines.Add(ConfigFields());
            lines.Add(ConfigRejects());
            lines.Add(ConfigDescribe());
            lines.Add(ConfigRoundTrip());
            lines.Add(ConfigRecognitionRoundTrip());
            lines.Add(NarrationSubtitles());
            lines.Add(NarrationReferences());
            return lines;
        }

        const string WithRecognition = "{ \"qaApiUrl\": \"http://10.0.0.2:9380\", \"recognitionEnabled\": false, \"outlineDistance\": 12.5, \"recognitionAcceptScreens\": true, \"dashscopeApiKey\": \"sk-abc123\" }";

        /// <summary>2026-10-23 顺带修复：「改地址」等只改一项的写法、编辑器「服务器地址」窗口保存时，原文件里的识别三项和龙铃几项要原样保留，没写的不添。</summary>
        static string ConfigRecognitionRoundTrip()
        {
            var problems = new List<string>();
            Action<string, string> keeps = (what, json) =>
            {
                var r = Resolve(json);
                if (!r.applied.Contains("recognitionEnabled") || r.recognitionEnabled) problems.Add(what + "：recognitionEnabled 丢了");
                if (!r.applied.Contains("outlineDistance") || Mathf.Abs(r.outlineDistance - 12.5f) > 0.001f) problems.Add(what + "：outlineDistance 丢了");
                if (!r.applied.Contains("recognitionAcceptScreens") || !r.recognitionAcceptScreens) problems.Add(what + "：recognitionAcceptScreens 丢了");
                if (r.dashscopeApiKey != "sk-abc123") problems.Add(what + "：dashscopeApiKey 丢了");
            };
            keeps("改地址", QAServerConfig.WithUrl(WithRecognition, "http://10.0.0.9:9380"));
            keeps("改追问助手", QAServerConfig.WithFollowupChatId(WithRecognition, "abc"));
            keeps("改 DeepSeek", QAServerConfig.WithDeepseek(WithRecognition, "deepseek", "sk-ds", null));
            keeps("编辑器窗口", QAServerWindow.ComposeForFile(new QAServerConfig.FileData { qaApiUrl = "http://10.0.0.9:9380" }, WithRecognition));
            string masked = QAServerConfig.Masked(WithRecognition);
            if (!masked.Contains("recognitionAcceptScreens") || !masked.Contains("outlineDistance")) problems.Add("Masked 里没有识别几项");
            string plain = QAServerConfig.WithUrl("{ \"qaApiUrl\": \"http://10.0.0.2:9380\" }", "http://10.0.0.9:9380");
            if (plain.Contains("recognition") || plain.Contains("outlineDistance")) problems.Add("原文件没写识别几项时不该添：" + plain);
            string window = QAServerWindow.ComposeForFile(new QAServerConfig.FileData { qaApiUrl = "http://10.0.0.9:9380" }, "{ \"timeoutSeconds\": 30 }");
            if (window.Contains("recognition") || window.Contains("outlineDistance") || window.Contains("dashscope") || !window.Contains("\"timeoutSeconds\": 30")) problems.Add("编辑器窗口：" + window);
            string broken = QAServerConfig.WithUrl("{ \"recognitionEnabled\": false, 不是 JSON", "http://10.0.0.9:9380");
            if (broken.Contains("recognition")) problems.Add("原文件不合法时不该带出识别项：" + broken);
            return Line(problems.Count == 0, "配置：改地址 / 改追问助手 / 改 DeepSeek / 编辑器窗口保存时，识别三项和龙铃几项原样保留，原文件没写的不添", problems);
        }

        // ---------------------------------------------------------------- 讲解音频和字幕时间点（任务 7）

        static string NarrationSubtitles()
        {
            var problems = new List<string>();
            foreach (var entry in TourLonglingNarration.Entries())
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(entry.file);
                if (clip == null || clip.length <= 0f) { problems.Add(entry.locationId + "：音频 " + entry.file + " 加载不了"); continue; }
                string path = "Assets/Resources/" + SubtitleTrack.ResourceFolder + "/" + entry.locationId + ".json";
                if (!File.Exists(path)) { problems.Add(entry.locationId + "：没有 " + path); continue; }
                var sentences = SubtitleTrack.SplitSentences(entry.text, SubtitleTrack.DefaultDelimiters);
                List<SubtitleCue> cues;
                string error;
                if (!SubtitleTrack.TryBuildManual(File.ReadAllText(path), sentences, clip.length, out cues, out error)) { problems.Add(entry.locationId + "：" + error); continue; }
                if (cues.Count != sentences.Count) problems.Add(entry.locationId + "：" + cues.Count + " 条，分句 " + sentences.Count + " 句");
                for (int i = 0; i < Math.Min(cues.Count, sentences.Count); i++)
                    if (cues[i].text != sentences[i]) { problems.Add(entry.locationId + " 第 " + (i + 1) + " 条文字与分句不同"); break; }
                for (int i = 0; i + 1 < cues.Count; i++)
                    if (Mathf.Abs(cues[i].end - cues[i + 1].start) > 0.001f) { problems.Add(entry.locationId + " 第 " + (i + 1) + " 条和下一条之间有空档（字幕会闪空）"); break; }
                if (cues.Count > 0 && Mathf.Abs(cues[cues.Count - 1].end - clip.length) > 0.001f) problems.Add(entry.locationId + "：最后一条没有到片尾");
                if (cues.Count > 0)
                {
                    var last = cues[cues.Count - 1];
                    if (last.start >= clip.length - 0.5f) problems.Add(entry.locationId + "：最后一条 start " + last.start.ToString("0.00") + " ≥ 片长 - 0.5（" + clip.length.ToString("0.00") + "）");
                    if (last.end > clip.length + 0.001f) problems.Add(entry.locationId + "：最后一条 end 超出片长");
                }
            }
            return Line(problems.Count == 0, "讲解：5 段音频能加载，字幕手工时间点合法、条数和文字与分句一致，最后一条在片长内", problems);
        }

        static string NarrationReferences()
        {
            var problems = new List<string>();
            var expected = TourLonglingNarration.Entries().ToDictionary(e => e.locationId, e => e.file);
            var narrations = UnityEngine.Object.FindObjectsOfType<LandmarkNarration>(true);
            if (narrations.Length == 0) problems.Add("场景里没有 LandmarkNarration（场景没打开？）");
            foreach (var n in narrations)
            {
                string want;
                if (!expected.TryGetValue(n.locationId ?? "", out want)) continue;
                string have = n.narrationClip != null ? AssetDatabase.GetAssetPath(n.narrationClip) : "";
                if (have != want) problems.Add(n.name + "（" + n.locationId + "）引用 " + have + "，应为 " + want);
            }
            var region = UnityEngine.Object.FindObjectsOfType<SRTP.Tour.Research.RegionController>(true).FirstOrDefault();
            string practice = region != null && region.practiceNarration != null ? AssetDatabase.GetAssetPath(region.practiceNarration) : "";
            if (practice != ApplyResearchUI.PracticeAudioPath) problems.Add("练习讲解引用 " + practice);
            return Line(problems.Count == 0, "讲解：场景里各地标和练习点仍引用原来的 5 个音频文件", problems);
        }

        static QAServerConfig.Result Resolve(string json)
        {
            return QAServerConfig.Resolve("http://127.0.0.1:9380", 60, 1, QAPanelController.QaProtocol.Ragflow, "chat", json);
        }

        const string FullTts = "{ \"dashscopeApiKey\": \"  sk-abc123  \", \"ttsVoice\": \" longhuhu_v3 \", \"ttsModel\": \"cosyvoice-v2\", \"dashscopeWsUrl\": \"ws://127.0.0.1:5555/api-ws/v1/inference\" }";

        static string ConfigFields()
        {
            var problems = new List<string>();
            var r = Resolve(FullTts);
            foreach (string field in new[] { "dashscopeApiKey", "ttsVoice", "ttsModel", "dashscopeWsUrl" })
                if (!r.applied.Contains(field)) problems.Add("没生效：" + field);
            if (r.dashscopeApiKey != "sk-abc123") problems.Add("Key 没去空白");
            if (r.ttsVoice != "longhuhu_v3" || r.ttsModel != "cosyvoice-v2" || r.dashscopeWsUrl != "ws://127.0.0.1:5555/api-ws/v1/inference")
                problems.Add("值：" + r.ttsVoice + " / " + r.ttsModel + " / " + r.dashscopeWsUrl);
            var d = Resolve("{ \"qaApiUrl\": \"http://10.0.0.2:9380\" }");
            if (d.dashscopeApiKey != "" || d.ttsVoice != "longling_v3" || d.ttsModel != "cosyvoice-v3-flash" || d.dashscopeWsUrl != CosyVoiceProtocol.DefaultUrl)
                problems.Add("默认值：" + d.ttsVoice + " / " + d.ttsModel + " / " + d.dashscopeWsUrl);
            return Line(problems.Count == 0, "配置：dashscopeApiKey / ttsVoice / ttsModel / dashscopeWsUrl 生效（去首尾空白），没写时为龙铃、cosyvoice-v3-flash、默认地址、无 Key", problems);
        }

        static string ConfigRejects()
        {
            var problems = new List<string>();
            Action<string, string, string> reject = (json, field, secret) =>
            {
                var r = Resolve(json);
                if (r.applied.Contains(field)) problems.Add(field + " 不该生效：" + json);
                if (!r.problems.Any(p => p.StartsWith(field))) problems.Add(field + " 没进 problems：" + json);
                if (secret != null && r.problems.Any(p => p.Contains(secret))) problems.Add(field + " 的说明里有原值");
            };
            reject("{ \"dashscopeApiKey\": \"\" }", "dashscopeApiKey", null);
            reject("{ \"dashscopeApiKey\": \"sk-has space\" }", "dashscopeApiKey", "sk-has space");
            reject("{ \"dashscopeApiKey\": \"sk-quo\\\"te\" }", "dashscopeApiKey", "sk-quo");
            reject("{ \"ttsVoice\": \"longling v3\" }", "ttsVoice", null);
            reject("{ \"ttsVoice\": \"sk-0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0\" }", "ttsVoice", "sk-0123456789abcdef");
            reject("{ \"ttsModel\": \"cosy/voice\" }", "ttsModel", null);
            reject("{ \"dashscopeWsUrl\": \"https://dashscope.aliyuncs.com/api-ws/v1/inference\" }", "dashscopeWsUrl", null);
            reject("{ \"dashscopeWsUrl\": \"dashscope.aliyuncs.com\" }", "dashscopeWsUrl", null);
            reject("{ \"dashscopeWsUrl\": \"sk-secret-pasted-into-url\" }", "dashscopeWsUrl", "sk-secret");
            return Line(problems.Count == 0, "配置：空 Key、含空白或引号的 Key、不合法的音色 / 模型名、不是 ws(s):// 的地址都被忽略并说明，说明里不带 Key 和超长名字的原值", problems);
        }

        static string ConfigDescribe()
        {
            var problems = new List<string>();
            string none = QAServerConfig.DescribeTts(Resolve("{}"));
            if (none != "离线女声（未设置阿里云 Key）") problems.Add("无 Key：" + none);
            string with = QAServerConfig.DescribeTts(Resolve("{ \"dashscopeApiKey\": \"sk-abc123\" }"));
            if (with != "龙铃（在线）· 离线女声备用") problems.Add("有 Key：" + with);
            string other = QAServerConfig.DescribeTts(Resolve(FullTts));
            if (other != "longhuhu_v3（在线）· 离线女声备用") problems.Add("换了音色：" + other);
            if (with.Contains("sk-abc123") || other.Contains("sk-abc123") || none.Contains("sk-")) problems.Add("说明里有 Key");
            return Line(problems.Count == 0, "配置：DescribeTts 无 Key「离线女声（未设置阿里云 Key）」、有 Key「龙铃（在线）· 离线女声备用」", problems);
        }

        static string ConfigRoundTrip()
        {
            var problems = new List<string>();
            string saved = QAServerConfig.WithUrl(FullTts, "http://10.0.0.9:9380");
            var r = Resolve(saved);
            if (r.url != "http://10.0.0.9:9380") problems.Add("地址没改：" + r.url);
            if (r.dashscopeApiKey != "sk-abc123" || r.ttsVoice != "longhuhu_v3" || r.ttsModel != "cosyvoice-v2" || r.dashscopeWsUrl != "ws://127.0.0.1:5555/api-ws/v1/inference")
                problems.Add("「改地址」后龙铃几项丢了：" + saved.Replace("sk-abc123", "<key>"));
            string chat = QAServerConfig.WithFollowupChatId(FullTts, "abc");
            if (Resolve(chat).dashscopeApiKey != "sk-abc123") problems.Add("改追问助手后 Key 丢了");
            string masked = QAServerConfig.Masked(FullTts);
            if (masked.Contains("sk-abc123")) problems.Add("Masked 没打码 dashscopeApiKey");
            if (!masked.Contains("dashscopeApiKey")) problems.Add("Masked 里没有 dashscopeApiKey 这一项");
            return Line(problems.Count == 0, "配置：「改地址」（WithUrl）和改追问助手后龙铃几项原样保留，Masked 给 dashscopeApiKey 打码", problems);
        }

        [Serializable] sealed class Header { public string action; public string task_id; public string streaming; }
        [Serializable] sealed class Parameters { public string text_type; public string voice; public string format; public int sample_rate; public int volume; public float rate; public float pitch; }
        [Serializable] sealed class Input { public string text; }
        [Serializable] sealed class Payload { public string task_group; public string task; public string function; public string model; public Parameters parameters; public Input input; }
        [Serializable] sealed class Message { public Header header; public Payload payload; }

        static string RunTaskJson()
        {
            var problems = new List<string>();
            var m = JsonUtility.FromJson<Message>(CosyVoiceProtocol.RunTask("t1", CosyVoiceProtocol.DefaultModel, CosyVoiceProtocol.DefaultVoice));
            if (m == null || m.header == null || m.payload == null || m.payload.parameters == null) problems.Add("解析不出 header / payload / parameters");
            else
            {
                if (m.header.action != "run-task") problems.Add("action " + m.header.action);
                if (m.header.task_id != "t1") problems.Add("task_id " + m.header.task_id);
                if (m.header.streaming != "duplex") problems.Add("streaming " + m.header.streaming);
                if (m.payload.task_group != "audio" || m.payload.task != "tts" || m.payload.function != "SpeechSynthesizer")
                    problems.Add("task_group/task/function " + m.payload.task_group + "/" + m.payload.task + "/" + m.payload.function);
                if (m.payload.model != "cosyvoice-v3-flash") problems.Add("model " + m.payload.model);
                var p = m.payload.parameters;
                if (p.voice != "longling_v3") problems.Add("voice " + p.voice);
                if (p.format != "pcm") problems.Add("format " + p.format);
                if (p.sample_rate != 22050 || CosyVoiceProtocol.SampleRate != 22050) problems.Add("sample_rate " + p.sample_rate);
                if (p.text_type != "PlainText") problems.Add("text_type " + p.text_type);
                if (p.volume != 50 || p.rate != 1f || p.pitch != 1f) problems.Add("volume/rate/pitch " + p.volume + "/" + p.rate + "/" + p.pitch);
            }
            var f = JsonUtility.FromJson<Message>(CosyVoiceProtocol.FinishTask("t9"));
            if (f == null || f.header == null || f.header.action != "finish-task" || f.header.task_id != "t9" || f.header.streaming != "duplex") problems.Add("finish-task 不对");
            return Line(problems.Count == 0, "协议：run-task / finish-task 的字段（龙铃、cosyvoice-v3-flash、pcm 22050、duplex）", problems);
        }

        static string ContinueRoundTrip()
        {
            var problems = new List<string>();
            foreach (string text in new[] { "同学们好，我是叮东。", "引号\"和反斜杠\\", "换行\n制表\t回车\r", "emoji😀与\u0001控制字符" })
            {
                var m = JsonUtility.FromJson<Message>(CosyVoiceProtocol.ContinueTask("t2", text));
                if (m == null || m.header == null || m.header.action != "continue-task" || m.header.task_id != "t2") problems.Add("header 不对：" + text);
                else if (m.payload == null || m.payload.input == null || m.payload.input.text != text) problems.Add("文字往返不一致：" + text);
            }
            return Line(problems.Count == 0, "协议：continue-task 的文字（引号、反斜杠、换行、emoji、控制字符）往返不变", problems);
        }

        static string ParseEvents()
        {
            var problems = new List<string>();
            Action<string, CosyVoiceProtocol.EventKind, string> expect = (json, kind, what) =>
            {
                CosyVoiceProtocol.ServerEvent e;
                try { e = CosyVoiceProtocol.ParseEvent(json); }
                catch (Exception ex) { problems.Add(what + " 抛异常 " + ex.GetType().Name); return; }
                if (e.kind != kind) problems.Add(what + "：" + e.kind + "，应为 " + kind);
            };
            expect("{\"header\":{\"event\":\"task-started\",\"task_id\":\"a\"},\"payload\":{}}", CosyVoiceProtocol.EventKind.Started, "task-started");
            expect("{\"header\":{\"event\":\"result-generated\",\"task_id\":\"a\"},\"payload\":{}}", CosyVoiceProtocol.EventKind.Generated, "result-generated");
            expect("{\"header\":{\"event\":\"task-finished\",\"task_id\":\"a\"},\"payload\":{}}", CosyVoiceProtocol.EventKind.Finished, "task-finished");
            expect("{\"header\":{\"event\":\"something-new\"}}", CosyVoiceProtocol.EventKind.Unknown, "未知事件");
            expect("not json {", CosyVoiceProtocol.EventKind.Unknown, "不合法 JSON");
            expect("", CosyVoiceProtocol.EventKind.Unknown, "空串");
            expect(null, CosyVoiceProtocol.EventKind.Unknown, "null");
            var failed = CosyVoiceProtocol.ParseEvent("{\"header\":{\"event\":\"task-failed\",\"task_id\":\"b\",\"error_code\":\"InvalidParameter\",\"error_message\":\"bad voice\"},\"payload\":{}}");
            if (failed.kind != CosyVoiceProtocol.EventKind.Failed || failed.taskId != "b" || failed.errorCode != "InvalidParameter" || failed.errorMessage != "bad voice")
                problems.Add("task-failed：" + failed.kind + " " + failed.taskId + " " + failed.errorCode + " " + failed.errorMessage);
            return Line(problems.Count == 0, "协议：识别 task-started / result-generated / task-finished / task-failed（错误码、错误信息），其他一律 Unknown 不抛异常", problems);
        }

        static string PcmSamples()
        {
            var problems = new List<string>();
            var s = CosyVoiceProtocol.PcmToSamples(new byte[] { 0x00, 0x80, 0xFF, 0x7F, 0x00, 0x00, 0x01 }, 7);
            if (s == null || s.Length != 3) problems.Add("长度 " + (s == null ? "null" : s.Length.ToString()));
            else if (s[0] != -1f || s[1] != 32767f / 32768f || s[2] != 0f) problems.Add("值 " + s[0] + " " + s[1] + " " + s[2]);
            var part = CosyVoiceProtocol.PcmToSamples(new byte[] { 0x00, 0x40, 0x00, 0xC0, 0x11, 0x22 }, 4);
            if (part == null || part.Length != 2 || part[0] != 0.5f || part[1] != -0.5f) problems.Add("只取前 count 字节不对");
            return Line(problems.Count == 0, "协议：16 位小端 PCM → [-1, 1)，奇数尾字节丢弃，只用前 count 字节", problems);
        }

        // ---------------------------------------------------------------- 客户端（对假服务）

        /// <summary>例程里等任务：while (Pending(t, w, ms)) yield return null;（回归框架不展开嵌套的协程）。</summary>
        static bool Pending(Task task, Stopwatch watch, int timeoutMs)
        {
            return !task.IsCompleted && watch.ElapsedMilliseconds < timeoutMs;
        }

        static CosyVoiceClient NewClient(FakeCosyVoice fake, string key = TestKey)
        {
            return new CosyVoiceClient(fake.Url, key, CosyVoiceProtocol.DefaultModel, CosyVoiceProtocol.DefaultVoice);
        }

        static IEnumerator RunClient(List<string> report)
        {
            report.AddRange(StaticChecks());
            var logs = new List<string>();
            Application.LogCallback onLog = (condition, stack, type) => { lock (logs) logs.Add(condition + "\n" + stack); };
            Application.logMessageReceivedThreaded += onLog;
            try
            {
                // 5. 正常合成；同一客户端连读 3 句只握手 1 次
                using (var fake = new FakeCosyVoice())
                using (var client = NewClient(fake))
                {
                    var problems = new List<string>();
                    fake.BytesPerTask = 22050 * 2 / 2 + 1; // 0.5 s 加一个奇数字节
                    for (int i = 0; i < 3; i++)
                    {
                        var t = client.SynthesizeAsync("第" + (i + 1) + "句。", 3000, CancellationToken.None);
                        for (var aw1 = Stopwatch.StartNew(); Pending(t, aw1, 5000);) yield return null;
                        if (!t.IsCompleted) { problems.Add("第 " + (i + 1) + " 句 5 s 没返回"); break; }
                        if (t.IsFaulted) { problems.Add("第 " + (i + 1) + " 句异常 " + t.Exception.InnerException); break; }
                        var r = t.Result;
                        if (r.failure != CosyVoiceClient.Failure.None) problems.Add("第 " + (i + 1) + " 句 " + r.failure + " " + r.detail);
                        else if (r.rate != 22050 || r.samples == null || r.samples.Length != fake.BytesPerTask / 2) problems.Add("第 " + (i + 1) + " 句 rate " + r.rate + " 采样 " + (r.samples == null ? -1 : r.samples.Length));
                    }
                    if (fake.Handshakes != 1) problems.Add("握手 " + fake.Handshakes + " 次");
                    if (fake.Texts.Count != 3 || fake.Texts[0] != "第1句。") problems.Add("假服务收到的文字：" + string.Join("|", fake.Texts.ToArray()));
                    if (fake.LastAuthorization != "bearer " + TestKey) problems.Add("Authorization 不对（长度 " + (fake.LastAuthorization ?? "").Length + "）");
                    report.Add(Line(problems.Count == 0, "客户端：正常合成 3 句（22050 Hz、采样数 = 字节 / 2）、只握手 1 次、Authorization 为 bearer Key", problems));
                }

                // 6. 各种失败
                var failures = new List<string>();
                foreach (var mode in new[] { FakeCosyVoice.Mode.NoAudio, FakeCosyVoice.Mode.Fail, FakeCosyVoice.Mode.Unauthorized, FakeCosyVoice.Mode.FailInvalidKey, FakeCosyVoice.Mode.CloseAfterStarted, FakeCosyVoice.Mode.Silent })
                {
                    using (var fake = new FakeCosyVoice())
                    using (var client = NewClient(fake))
                    {
                        fake.TaskMode = mode;
                        var watch = Stopwatch.StartNew();
                        var t = client.SynthesizeAsync("一句话。", mode == FakeCosyVoice.Mode.Silent ? 300 : 3000, CancellationToken.None);
                        for (var aw2 = Stopwatch.StartNew(); Pending(t, aw2, 5000);) yield return null;
                        long ms = watch.ElapsedMilliseconds;
                        if (!t.IsCompleted) { failures.Add(mode + "：5 s 没返回"); continue; }
                        if (t.IsFaulted) { failures.Add(mode + "：异常 " + t.Exception.InnerException.GetType().Name); continue; }
                        var r = t.Result;
                        CosyVoiceClient.Failure want;
                        switch (mode)
                        {
                            case FakeCosyVoice.Mode.NoAudio: want = CosyVoiceClient.Failure.Empty; break;
                            case FakeCosyVoice.Mode.Fail: want = CosyVoiceClient.Failure.TaskFailed; break;
                            case FakeCosyVoice.Mode.CloseAfterStarted: want = CosyVoiceClient.Failure.Closed; break;
                            case FakeCosyVoice.Mode.Silent: want = CosyVoiceClient.Failure.Timeout; break;
                            default: want = CosyVoiceClient.Failure.Unauthorized; break;
                        }
                        if (r.failure != want) failures.Add(mode + "：" + r.failure + "，应为 " + want + "（" + r.detail + "）");
                        if (mode == FakeCosyVoice.Mode.Fail && (r.detail ?? "").IndexOf("InternalError", StringComparison.Ordinal) < 0) failures.Add("TaskFailed 的 detail 没有错误码：" + r.detail);
                        if (mode == FakeCosyVoice.Mode.Silent && ms >= 1000) failures.Add("超时 300 ms 用了 " + ms + " ms");
                        if ((r.detail ?? "").Contains(TestKey)) failures.Add(mode + "：detail 里有 Key");
                        if (r.samples != null && r.samples.Length > 0) failures.Add(mode + "：失败却有采样");
                    }
                }
                {
                    // 没人监听的端口 → Connect（不是 Unauthorized）
                    int deadPort;
                    var probe = new TcpListener(IPAddress.Loopback, 0);
                    probe.Start();
                    deadPort = ((IPEndPoint)probe.LocalEndpoint).Port;
                    probe.Stop();
                    using (var client = new CosyVoiceClient("ws://127.0.0.1:" + deadPort + "/api-ws/v1/inference", TestKey, CosyVoiceProtocol.DefaultModel, CosyVoiceProtocol.DefaultVoice))
                    {
                        var t = client.SynthesizeAsync("一句话。", 3000, CancellationToken.None);
                        for (var aw0 = Stopwatch.StartNew(); Pending(t, aw0, 5000);) yield return null;
                        if (!t.IsCompleted || t.IsFaulted || t.Result.failure != CosyVoiceClient.Failure.Connect)
                            failures.Add("连不上的端口：" + (t.IsCompleted && !t.IsFaulted ? t.Result.failure + " " + t.Result.detail : "未完成或异常"));
                    }
                }
                report.Add(Line(failures.Count == 0, "客户端：连不上 → Connect、没有音频 → Empty、task-failed → TaskFailed（带错误码）、握手 401 / InvalidApiKey → Unauthorized、对方关闭 → Closed、不回应 → Timeout（300 ms 内）", failures));

                // 6a. 长句：音频分几段慢慢到，每段间隔 < 超时、总用时 > 超时 → 成功（超时只管"多久没收到东西"）
                using (var fake = new FakeCosyVoice())
                using (var client = NewClient(fake))
                {
                    var problems = new List<string>();
                    fake.TaskMode = FakeCosyVoice.Mode.Slow;
                    fake.BytesPerTask = 8000;
                    var watch = Stopwatch.StartNew();
                    var t = client.SynthesizeAsync("这是一句很长很长的话。", 1000, CancellationToken.None);
                    for (var aw = Stopwatch.StartNew(); Pending(t, aw, 8000);) yield return null;
                    long ms = watch.ElapsedMilliseconds;
                    if (!t.IsCompleted || t.IsFaulted) problems.Add("没有正常返回");
                    else
                    {
                        if (t.Result.failure != CosyVoiceClient.Failure.None) problems.Add("结果 " + t.Result.failure + "，用时 " + ms + " ms");
                        else if (t.Result.samples.Length != 4000) problems.Add("采样 " + t.Result.samples.Length);
                        if (ms < 1500) problems.Add("假服务应慢于超时（用时 " + ms + " ms）");
                    }
                    report.Add(Line(problems.Count == 0, "客户端：长句音频分段慢慢到（总用时超过超时、每段间隔小于超时）照样成功；超时只算多久没收到东西", problems));
                }

                // 6b. 失败后同一客户端重连再合成
                using (var fake = new FakeCosyVoice())
                using (var client = NewClient(fake))
                {
                    var problems = new List<string>();
                    fake.TaskMode = FakeCosyVoice.Mode.CloseAfterStarted;
                    var t1 = client.SynthesizeAsync("第一句。", 3000, CancellationToken.None);
                    for (var aw3 = Stopwatch.StartNew(); Pending(t1, aw3, 5000);) yield return null;
                    fake.TaskMode = FakeCosyVoice.Mode.Normal;
                    var t2 = client.SynthesizeAsync("第二句。", 3000, CancellationToken.None);
                    for (var aw4 = Stopwatch.StartNew(); Pending(t2, aw4, 5000);) yield return null;
                    if (!t2.IsCompleted || t2.IsFaulted || t2.Result.failure != CosyVoiceClient.Failure.None) problems.Add("断开后第二句没合成成功：" + (t2.IsCompleted && !t2.IsFaulted ? t2.Result.failure.ToString() : "未完成或异常"));
                    if (fake.Handshakes != 2) problems.Add("握手 " + fake.Handshakes + " 次，应为 2");
                    report.Add(Line(problems.Count == 0, "客户端：连接断开后，下一句自动重新连接", problems));
                }

                // 7. 合成中 Dispose
                using (var fake = new FakeCosyVoice())
                {
                    var problems = new List<string>();
                    fake.TaskMode = FakeCosyVoice.Mode.Silent;
                    var client = NewClient(fake);
                    var t = client.SynthesizeAsync("一句话。", 3000, CancellationToken.None);
                    var w0 = Stopwatch.StartNew();
                    while (fake.Texts.Count == 0 && w0.ElapsedMilliseconds < 2000) yield return null;
                    var watch = Stopwatch.StartNew();
                    client.Dispose();
                    for (var aw5 = Stopwatch.StartNew(); Pending(t, aw5, 2000);) yield return null;
                    long ms = watch.ElapsedMilliseconds;
                    if (!t.IsCompleted) problems.Add("Dispose 后 2 s 没结束");
                    else
                    {
                        bool canceled = t.IsCanceled || (t.IsFaulted && t.Exception.InnerException is OperationCanceledException);
                        bool closed = !t.IsFaulted && !t.IsCanceled && t.Result.failure == CosyVoiceClient.Failure.Closed;
                        if (!canceled && !closed) problems.Add("结束方式：" + (t.IsFaulted ? t.Exception.InnerException.GetType().Name : t.Result.failure.ToString()));
                        if (ms > 200) problems.Add("用了 " + ms + " ms");
                    }
                    report.Add(Line(problems.Count == 0, "客户端：合成中 Dispose，200 ms 内以取消或 Closed 结束", problems));

                    // 取消令牌同样立即结束
                    var problems2 = new List<string>();
                    using (var client2 = NewClient(fake))
                    using (var cts = new CancellationTokenSource())
                    {
                        int before = fake.Texts.Count;
                        var t2 = client2.SynthesizeAsync("另一句。", 3000, cts.Token);
                        var w1 = Stopwatch.StartNew();
                        while (fake.Texts.Count == before && w1.ElapsedMilliseconds < 2000) yield return null;
                        var watch2 = Stopwatch.StartNew();
                        cts.Cancel();
                        for (var aw6 = Stopwatch.StartNew(); Pending(t2, aw6, 2000);) yield return null;
                        if (!t2.IsCompleted) problems2.Add("取消后 2 s 没结束");
                        else if (!(t2.IsCanceled || (t2.IsFaulted && t2.Exception.InnerException is OperationCanceledException))) problems2.Add("取消后的结束方式：" + (t2.IsFaulted ? t2.Exception.InnerException.GetType().Name : t2.Result.failure.ToString()));
                        if (watch2.ElapsedMilliseconds > 200) problems2.Add("用了 " + watch2.ElapsedMilliseconds + " ms");
                    }
                    report.Add(Line(problems2.Count == 0, "客户端：合成中取消令牌，200 ms 内抛 OperationCanceledException", problems2));
                }

                // 8. 日志里没有 Key
                string leaked;
                lock (logs) leaked = logs.FirstOrDefault(l => l.Contains(TestKey));
                report.Add(Line(leaked == null, "客户端：所有日志不含 Key", leaked == null ? null : new List<string> { leaked.Substring(0, Math.Min(120, leaked.Length)) }));
            }
            finally
            {
                Application.logMessageReceivedThreaded -= onLog;
            }
        }

        // ---------------------------------------------------------------- 朗读：在线优先、失败退回离线（任务 5）

        const string Five = "第一句话。第二句话。第三句话。第四句话。第五句话。";

        static void ResetOnline(QAAnswerSpeech.SimulatedEngine sim, bool online)
        {
            sim.loadFails = false;
            sim.loading = false;
            sim.failNext = 0;
            sim.synthSeconds = 0f;
            sim.secondsPerChar = 0.02f;
            sim.synthesized.Clear();
            sim.onlineEnabled = online;
            sim.onlineFailNext = CosyVoiceClient.Failure.None;
            sim.onlineFailCount = 0;
            sim.onlineFailAfter = 0;
            sim.onlineSeconds = 0f;
            sim.onlineSynthesized.Clear();
            QAAnswerSpeech.ResetOnlineState();
        }

        static IEnumerator RunOnline(List<string> report)
        {
            var sim = QAAnswerSpeech.Simulation;
            var view = UnityEngine.Object.FindObjectOfType<SRTP.Tour.UI.QAPanelView>(true);
            if (sim == null || view == null)
            {
                report.Add(Line(false, "在线与退回：准备", new[] { "不是编辑器模拟，或场景里没有 QAPanelView" }));
                yield break;
            }
            var manager = SRTP.Tour.UI.PanelManager.Instance;
            if (manager != null && manager.IsOpen(SRTP.Tour.UI.PanelManager.QaId))
            {
                manager.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
            }
            var go = new GameObject("QATTS_OnlineTest");
            go.SetActive(false);
            var speech = go.AddComponent<QAAnswerSpeech>();
            speech.answerBody = view.answerBody;
            speech.sentenceGap = 0.02f;
            go.SetActive(true);
            var five = QAAnswerSpeech.SpeechSegments(Five).Select(s => s.speech).ToList();
            Func<double, IEnumerable<object>> untilIdle = timeout => WaitIdle(speech, timeout);
            try
            {
                // ---- 1. 全程在线
                var problems = new List<string>();
                ResetOnline(sim, true);
                speech.PlayedLog.Clear();
                if (!speech.Speak(Five)) problems.Add("Speak 返回 false");
                foreach (var s in untilIdle(6)) yield return s;
                if (!sim.onlineSynthesized.SequenceEqual(five)) problems.Add("在线 " + sim.onlineSynthesized.Count + " 句");
                if (sim.synthesized.Count != 0) problems.Add("离线 " + sim.synthesized.Count + " 句");
                if (!speech.PlayedLog.SequenceEqual(five)) problems.Add("播放 " + string.Join("|", speech.PlayedLog.ToArray()));
                if (speech.SessionEngine != QAAnswerSpeech.Engine.Online || speech.FellBack || speech.FallbackReason != "") problems.Add("引擎 " + speech.SessionEngine + " 退回 " + speech.FellBack + " " + speech.FallbackReason);
                if (speech.LastStopReason != QAAnswerSpeech.ReasonFinished) problems.Add("结束原因 " + speech.LastStopReason);
                if (QAAnswerSpeech.OnlineOpenCount != 0) problems.Add("读完还开着 " + QAAnswerSpeech.OnlineOpenCount + " 条在线连接");
                report.Add(Line(problems.Count == 0, "在线与退回：有 Key 时 5 句全部在线合成、按顺序播完，读完关闭连接", problems));

                // ---- 2. 第 1 句超时：这句和后面都走离线
                problems = new List<string>();
                ResetOnline(sim, true);
                sim.onlineFailNext = CosyVoiceClient.Failure.Timeout;
                sim.onlineFailCount = 1;
                speech.PlayedLog.Clear();
                speech.Speak(Five);
                foreach (var s in untilIdle(6)) yield return s;
                if (sim.onlineSynthesized.Count != 1) problems.Add("在线尝试 " + sim.onlineSynthesized.Count + " 次，应为 1");
                if (!sim.synthesized.SequenceEqual(five)) problems.Add("离线 " + string.Join("|", sim.synthesized.ToArray()));
                if (!speech.PlayedLog.SequenceEqual(five)) problems.Add("播放 " + speech.PlayedLog.Count + " 句");
                if (!speech.FellBack || speech.FallbackReason != "Timeout" || speech.SessionEngine != QAAnswerSpeech.Engine.Offline) problems.Add("退回 " + speech.FellBack + " " + speech.FallbackReason + " " + speech.SessionEngine);
                report.Add(Line(problems.Count == 0, "在线与退回：第 1 句超时 → 这句用离线重合成，本段后面都走离线，5 句无缺", problems));

                // ---- 3. 第 3 句 TaskFailed；下一段又先试在线
                problems = new List<string>();
                ResetOnline(sim, true);
                sim.onlineFailAfter = 2;
                sim.onlineFailNext = CosyVoiceClient.Failure.TaskFailed;
                sim.onlineFailCount = 1;
                speech.PlayedLog.Clear();
                speech.Speak(Five);
                foreach (var s in untilIdle(6)) yield return s;
                if (!sim.onlineSynthesized.SequenceEqual(five.Take(3))) problems.Add("在线 " + string.Join("|", sim.onlineSynthesized.ToArray()));
                if (!sim.synthesized.SequenceEqual(five.Skip(2))) problems.Add("离线 " + string.Join("|", sim.synthesized.ToArray()));
                if (!speech.PlayedLog.SequenceEqual(five)) problems.Add("播放 " + speech.PlayedLog.Count + " 句");
                if (speech.FallbackReason != "TaskFailed") problems.Add("原因 " + speech.FallbackReason);
                int before = sim.onlineSynthesized.Count;
                speech.Speak(Five);
                foreach (var s in untilIdle(6)) yield return s;
                if (sim.onlineSynthesized.Count != before + 5) problems.Add("下一段在线 " + (sim.onlineSynthesized.Count - before) + " 句，应为 5");
                if (speech.FellBack || speech.SessionEngine != QAAnswerSpeech.Engine.Online) problems.Add("下一段 " + speech.SessionEngine + " 退回 " + speech.FellBack);
                report.Add(Line(problems.Count == 0, "在线与退回：第 3 句 task-failed → 前 2 句在线、后 3 句离线；下一段重新全部在线", problems));

                // ---- 4. 第 2 句断开（模拟断网）：不出现长静音
                problems = new List<string>();
                ResetOnline(sim, true);
                sim.onlineSeconds = 0.05f;
                sim.onlineFailAfter = 1;
                sim.onlineFailNext = CosyVoiceClient.Failure.Closed;
                sim.onlineFailCount = 1;
                speech.PlayedLog.Clear();
                speech.Speak(Five);
                double lastChange = EditorApplication.timeSinceStartup, longest = 0;
                int lastIndex = -2;
                double until = EditorApplication.timeSinceStartup + 6;
                while (speech.State != QAAnswerSpeech.SpeechState.Idle && EditorApplication.timeSinceStartup < until)
                {
                    if (speech.SegmentIndex != lastIndex)
                    {
                        longest = Math.Max(longest, EditorApplication.timeSinceStartup - lastChange);
                        lastChange = EditorApplication.timeSinceStartup;
                        lastIndex = speech.SegmentIndex;
                    }
                    yield return TourEditorRegression.Frames(1);
                }
                if (!speech.PlayedLog.SequenceEqual(five)) problems.Add("播放 " + speech.PlayedLog.Count + " 句");
                if (!sim.synthesized.SequenceEqual(five.Skip(1))) problems.Add("离线 " + string.Join("|", sim.synthesized.ToArray()));
                if (speech.FallbackReason != "Closed") problems.Add("原因 " + speech.FallbackReason);
                if (longest > QAAnswerSpeech.OnlineTimeoutMs / 1000.0 + 1.0) problems.Add("最长静音 " + longest.ToString("0.00") + " s");
                report.Add(Line(problems.Count == 0, "在线与退回：第 2 句连接断开 → 第 2 句起离线，没有超过 4 s 的静音", problems));

                // ---- 5. Key 无效：之后不再试在线
                problems = new List<string>();
                ResetOnline(sim, true);
                sim.onlineFailNext = CosyVoiceClient.Failure.Unauthorized;
                sim.onlineFailCount = 1;
                speech.PlayedLog.Clear();
                speech.Speak(Five);
                foreach (var s in untilIdle(6)) yield return s;
                if (speech.FallbackReason != "Unauthorized" || !QAAnswerSpeech.OnlineUnauthorized) problems.Add("原因 " + speech.FallbackReason + "，Unauthorized " + QAAnswerSpeech.OnlineUnauthorized);
                if (QAAnswerSpeech.OnlineAvailable) problems.Add("Key 无效后 OnlineAvailable 仍为 true");
                if (!speech.PlayedLog.SequenceEqual(five)) problems.Add("播放 " + speech.PlayedLog.Count + " 句");
                before = sim.onlineSynthesized.Count;
                sim.synthesized.Clear();
                speech.Speak(Five);
                foreach (var s in untilIdle(6)) yield return s;
                if (sim.onlineSynthesized.Count != before) problems.Add("Key 无效后又试了 " + (sim.onlineSynthesized.Count - before) + " 次在线");
                if (sim.synthesized.Count != 5) problems.Add("下一段离线 " + sim.synthesized.Count + " 句");
                if (speech.SessionEngine != QAAnswerSpeech.Engine.Offline) problems.Add("下一段引擎 " + speech.SessionEngine);
                if (!QAAnswerSpeech.Description.Contains("Key 无效")) problems.Add("信息页一行：" + QAAnswerSpeech.Description);
                report.Add(Line(problems.Count == 0, "在线与退回：Key 无效 → 本段退回离线，之后的回答不再试在线，信息页显示「Key 无效」", problems));

                // ---- 6. 连续换段 / 停止：旧会话的句子不再播，在线连接最多 1 条，停止后为 0
                problems = new List<string>();
                ResetOnline(sim, true);
                sim.onlineSeconds = 0.2f;
                speech.PlayedLog.Clear();
                int maxOpen = 0;
                foreach (string text in new[] { "甲一句。甲二句。甲三句。", "乙一句。乙二句。乙三句。" })
                {
                    speech.Speak(text);
                    for (int f = 0; f < 4; f++) { maxOpen = Math.Max(maxOpen, QAAnswerSpeech.OnlineOpenCount); yield return TourEditorRegression.Frames(1); }
                }
                int playedBeforeLast = speech.PlayedLog.Count;
                speech.Speak("丙一句。丙二句。丙三句。");
                double until6 = EditorApplication.timeSinceStartup + 6;
                while (speech.State != QAAnswerSpeech.SpeechState.Idle && EditorApplication.timeSinceStartup < until6)
                {
                    maxOpen = Math.Max(maxOpen, QAAnswerSpeech.OnlineOpenCount);
                    yield return TourEditorRegression.Frames(1);
                }
                var after = speech.PlayedLog.Skip(playedBeforeLast).ToList();
                if (after.Count != 3 || after.Any(t => !t.StartsWith("丙"))) problems.Add("换段后播放：" + string.Join("|", after.ToArray()));
                if (maxOpen > 1) problems.Add("同时开着 " + maxOpen + " 条在线连接");
                speech.Speak(Five);
                foreach (var s in WaitFor(() => speech.State == QAAnswerSpeech.SpeechState.Speaking, 3)) yield return s;
                speech.Stop("测试");
                if (QAAnswerSpeech.OnlineOpenCount != 0) problems.Add("停止后还开着 " + QAAnswerSpeech.OnlineOpenCount + " 条");
                int played = speech.PlayedLog.Count;
                yield return TourEditorRegression.Seconds(0.6);
                if (speech.PlayedLog.Count != played) problems.Add("停止后又播了 " + (speech.PlayedLog.Count - played) + " 句");
                report.Add(Line(problems.Count == 0, "在线与退回：连续换段时旧会话一句也不再播、在线连接最多 1 条；停止后连接为 0、不再出声", problems));

                // ---- 7. 在线返回空音频：退回离线，不播空声音
                problems = new List<string>();
                ResetOnline(sim, true);
                sim.onlineFailNext = CosyVoiceClient.Failure.Empty;
                sim.onlineFailCount = 1;
                speech.PlayedLog.Clear();
                speech.Speak(Five);
                foreach (var s in untilIdle(6)) yield return s;
                if (!sim.synthesized.SequenceEqual(five) || !speech.PlayedLog.SequenceEqual(five)) problems.Add("离线 " + sim.synthesized.Count + " 句，播放 " + speech.PlayedLog.Count + " 句");
                if (speech.FallbackReason != "Empty") problems.Add("原因 " + speech.FallbackReason);
                report.Add(Line(problems.Count == 0, "在线与退回：在线没有音频（Empty）→ 按失败退回离线，5 句都由离线读出", problems));

                // ---- 8. 离线模型失败 + 在线可用：照样读；两者都不可用：不读
                problems = new List<string>();
                ResetOnline(sim, true);
                sim.loadFails = true;
                if (!QAAnswerSpeech.CanSpeak) problems.Add("离线失败、在线可用时 CanSpeak 为 false");
                speech.PlayedLog.Clear();
                if (!speech.Speak(Five)) problems.Add("离线失败、在线可用时 Speak 返回 false");
                foreach (var s in untilIdle(6)) yield return s;
                if (!speech.PlayedLog.SequenceEqual(five)) problems.Add("在线可用时播放 " + speech.PlayedLog.Count + " 句");
                sim.onlineEnabled = false;
                if (QAAnswerSpeech.CanSpeak) problems.Add("两者都不可用时 CanSpeak 为 true");
                if (speech.Speak(Five)) problems.Add("两者都不可用时 Speak 返回 true");
                if (speech.State != QAAnswerSpeech.SpeechState.Idle) problems.Add("两者都不可用时状态 " + speech.State);
                ResetOnline(sim, true);
                sim.loadFails = true;
                sim.onlineFailNext = CosyVoiceClient.Failure.Timeout;
                sim.onlineFailCount = 5;
                speech.Speak(Five);
                foreach (var s in untilIdle(6)) yield return s;
                if (speech.LastStopReason != QAAnswerSpeech.ReasonFailures && speech.LastStopReason != QAAnswerSpeech.ReasonEngine) problems.Add("在线失败、离线也不可用时结束原因 " + speech.LastStopReason);
                report.Add(Line(problems.Count == 0, "在线与退回：离线模型失败但在线可用时照样朗读；两者都不可用时不朗读；在线失败且离线不可用时按失败停止", problems));

                // ---- 9. 没配 Key：只走离线
                problems = new List<string>();
                ResetOnline(sim, false);
                speech.PlayedLog.Clear();
                speech.Speak(Five);
                foreach (var s in untilIdle(6)) yield return s;
                if (sim.onlineSynthesized.Count != 0 || !sim.synthesized.SequenceEqual(five)) problems.Add("在线 " + sim.onlineSynthesized.Count + "，离线 " + sim.synthesized.Count);
                if (speech.SessionEngine != QAAnswerSpeech.Engine.Offline || speech.FellBack) problems.Add("引擎 " + speech.SessionEngine + " 退回 " + speech.FellBack);
                if (!QAAnswerSpeech.Description.Contains("未设置阿里云 Key")) problems.Add("信息页一行：" + QAAnswerSpeech.Description);
                report.Add(Line(problems.Count == 0, "在线与退回：没配 Key 时只走离线（与改动前相同），信息页显示「未设置阿里云 Key」", problems));
            }
            finally
            {
                ResetOnline(sim, false);
                UnityEngine.Object.Destroy(go);
            }
        }

        // ---------------------------------------------------------------- 研究记录（任务 6）

        /// <summary>日志里这个请求的 type 事件（第一条）；没有时为 null。</summary>
        static string Event(int mark, string type, int requestId)
        {
            foreach (string line in SRTP.Tour.Research.ResearchLog.Since(mark))
                if (line.Contains("\"type\":\"" + type + "\"") && line.Contains("\"requestId\":\"" + requestId + "\"")) return line;
            return null;
        }

        static void Expect(List<string> problems, string what, string line, string engine, string reason)
        {
            if (line == null) { problems.Add(what + "：没有这条日志"); return; }
            if (!line.Contains("\"engine\":\"" + engine + "\"")) problems.Add(what + " engine 应为 " + engine + "：" + line);
            if (reason != null && !line.Contains("\"fallbackReason\":\"" + reason + "\"")) problems.Add(what + " fallbackReason 应为 " + reason + "：" + line);
        }

        static IEnumerator RunResearch(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchTestKit.StartQaSession("P002"); // B 组详情资料卡（2026-10-28）：B 组已没有问答，改用「C 组 + 不开提问支持」
            SRTP.Tour.UI.PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<SRTP.Tour.UI.QAPanelView>(true);
            var sim = QAAnswerSpeech.Simulation;
            var shared = SRTP.Tour.Research.SharedQaService.Instance;
            if (qa == null || view == null || view.speech == null || sim == null || shared == null)
            {
                report.Add(Line(false, "研究记录：准备", new[] { "缺少问答 / 面板 / 朗读（编辑器模拟）/ SharedQaService" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            bool mock = qa.useMockResponse;
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            var problems = new List<string>();
            try
            {
                SRTP.Tour.Research.RegionController.Instance.Activate("seu_dlt_01", "test");
                yield return TourEditorRegression.Frames(2);
                SRTP.Tour.UI.PanelManager.Instance.Open(SRTP.Tour.UI.PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                foreach (var scenario in new[] { "longling", "fallback", "offline", "stopped", "early" })
                {
                    ResetOnline(sim, scenario != "offline");
                    sim.secondsPerChar = 0.005f;
                    if (scenario == "fallback") { sim.onlineFailNext = CosyVoiceClient.Failure.Timeout; sim.onlineFailCount = 1; }
                    if (scenario == "stopped") { sim.onlineSeconds = 0.3f; sim.secondsPerChar = 0.05f; }
                    if (scenario == "early") sim.onlineSeconds = 2f;
                    int mark = SRTP.Tour.Research.ResearchLog.Mark;
                    qa.questionInput.text = "测试：研究记录 " + scenario;
                    qa.SendQuestion();
                    for (int i = 0; i < 300 && qa.State != QAPanelController.QaState.Answered; i++) yield return TourEditorRegression.Frames(1);
                    int id = qa.RequestSerial;
                    if (scenario == "early")
                    {
                        // 第一句还没出声就按停止：没有用过任何声音，记 none（不是 offline）
                        for (int i = 0; i < 300 && view.speech.State != QAAnswerSpeech.SpeechState.Waiting; i++) yield return TourEditorRegression.Frames(1);
                        view.speech.OnButtonClicked();
                        yield return TourEditorRegression.Frames(3);
                        Expect(problems, "出声前停止 qa_tts_stopped", Event(mark, "qa_tts_stopped", id), "none", "");
                        var early = shared.Current;
                        if (early == null || early.TtsEngine != "none") problems.Add("出声前停止 记录 TtsEngine " + (early == null ? "null" : early.TtsEngine));
                        continue;
                    }
                    if (scenario == "stopped")
                    {
                        for (int i = 0; i < 300 && view.speech.State != QAAnswerSpeech.SpeechState.Speaking; i++) yield return TourEditorRegression.Frames(1);
                        view.speech.OnButtonClicked();
                        yield return TourEditorRegression.Frames(3);
                        Expect(problems, "按停止 qa_tts_start", Event(mark, "qa_tts_start", id), "longling", null);
                        Expect(problems, "按停止 qa_tts_stopped", Event(mark, "qa_tts_stopped", id), "longling", "");
                        var record = shared.Current;
                        if (record == null || record.TtsEngine != "longling") problems.Add("按停止 记录 TtsEngine " + (record == null ? "null" : record.TtsEngine));
                        continue;
                    }
                    for (int i = 0; i < 900 && Event(mark, "qa_tts_finished", id) == null; i++) yield return TourEditorRegression.Frames(1);
                    var rec = shared.Current;
                    switch (scenario)
                    {
                        case "longling":
                            Expect(problems, "全程龙铃 qa_tts_start", Event(mark, "qa_tts_start", id), "longling", null);
                            Expect(problems, "全程龙铃 qa_tts_finished", Event(mark, "qa_tts_finished", id), "longling", "");
                            if (rec == null || rec.TtsEngine != "longling" || rec.TtsFallbackReason != "") problems.Add("全程龙铃 记录 " + (rec == null ? "null" : rec.TtsEngine + "/" + rec.TtsFallbackReason));
                            break;
                        case "fallback":
                            Expect(problems, "第 1 句退回 qa_tts_start", Event(mark, "qa_tts_start", id), "longling", null);
                            Expect(problems, "第 1 句退回 qa_tts_finished", Event(mark, "qa_tts_finished", id), "fallback", "Timeout");
                            if (rec == null || rec.TtsEngine != "fallback" || rec.TtsFallbackReason != "Timeout") problems.Add("第 1 句退回 记录 " + (rec == null ? "null" : rec.TtsEngine + "/" + rec.TtsFallbackReason));
                            break;
                        default:
                            Expect(problems, "没配 Key qa_tts_start", Event(mark, "qa_tts_start", id), "offline", null);
                            Expect(problems, "没配 Key qa_tts_finished", Event(mark, "qa_tts_finished", id), "offline", "");
                            if (rec == null || rec.TtsEngine != "offline") problems.Add("没配 Key 记录 " + (rec == null ? "null" : rec.TtsEngine));
                            break;
                    }
                }
                report.Add(Line(problems.Count == 0, "研究记录：qa_tts_start 记计划用的声音（有 Key 为 longling，没 Key 为 offline），读完 / 停止记实际结果 longling / fallback（带原因）/ offline、出声前停止记 none，问答记录同步", problems));
            }
            finally
            {
                ResetOnline(sim, false);
                qa.useMockResponse = mock;
                SRTP.Tour.UI.PanelManager.Instance.CloseCurrent();
                ResearchTestKit.ResetAll();
            }
        }

        static IEnumerable<object> WaitIdle(QAAnswerSpeech speech, double timeout)
        {
            double until = EditorApplication.timeSinceStartup + timeout;
            yield return TourEditorRegression.Frames(1);
            while (speech.State != QAAnswerSpeech.SpeechState.Idle && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
        }

        static IEnumerable<object> WaitFor(Func<bool> condition, double timeout)
        {
            double until = EditorApplication.timeSinceStartup + timeout;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
        }

        // ---------------------------------------------------------------- 真服务试合成（人工）

        [MenuItem("SRTP/龙铃/真服务试合成一句")]
        static async void LiveMenu()
        {
            string keyFile = EditorUtility.OpenFilePanel("选择 dashscope_key.txt", "D:/SRTP_pico_backups", "txt");
            if (string.IsNullOrEmpty(keyFile)) return;
            await LiveSynthesize(keyFile, Path.Combine(Path.GetDirectoryName(keyFile), "真服务试合成.wav"), "同学们好，我是叮东。");
        }

        /// <summary>读 Key 文件合成一句写成 WAV；返回一行结果（不含 Key）。MCP 也直接调用它。</summary>
        public static async Task<string> LiveSynthesize(string keyFile, string wavPath, string text)
        {
            string key = File.ReadAllText(keyFile).Trim();
            using (var client = new CosyVoiceClient(CosyVoiceProtocol.DefaultUrl, key, CosyVoiceProtocol.DefaultModel, CosyVoiceProtocol.DefaultVoice))
            {
                var r = await client.SynthesizeAsync(text, 10000, CancellationToken.None);
                string line = "[TourLonglingChecks] 真服务：" + r.failure + "，用时 " + r.ms + " ms，" + (r.samples == null ? 0 : r.samples.Length) + " 采样 @ " + r.rate + " Hz " + (r.detail ?? "");
                if (r.failure == CosyVoiceClient.Failure.None) WriteWav(wavPath, r.samples, r.rate);
                Debug.Log(line);
                return line;
            }
        }

        public static void WriteWav(string path, float[] samples, int rate)
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int bytes = samples.Length * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (float s in samples) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32768f), -32768, 32767));
            }
        }
    }

    /// <summary>
    /// 编辑器里的假 CosyVoice 服务（TcpListener，127.0.0.1 随机端口）：握手、run-task → task-started、continue-task 记下文字、
    /// finish-task → 按 TaskMode 回应。客户端可以在一条连接上连做多个任务。
    /// </summary>
    sealed class FakeCosyVoice : IDisposable
    {
        public enum Mode { Normal, NoAudio, Fail, FailInvalidKey, Unauthorized, CloseAfterStarted, Silent, Slow }

        public volatile Mode TaskMode = Mode.Normal;
        public int BytesPerTask = 4410;
        public int Handshakes;
        public string LastAuthorization;
        public readonly List<string> Texts = new List<string>();
        public readonly int Port;
        public string Url { get { return "ws://127.0.0.1:" + Port + "/api-ws/v1/inference"; } }

        readonly TcpListener listener;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly List<TcpClient> clients = new List<TcpClient>();

        public FakeCosyVoice()
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Task.Run(AcceptLoop);
        }

        public void Dispose()
        {
            stop.Cancel();
            try { listener.Stop(); } catch { }
            lock (clients) foreach (var c in clients) { try { c.Close(); } catch { } }
        }

        async Task AcceptLoop()
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient c;
                try { c = await listener.AcceptTcpClientAsync(); }
                catch { return; }
                lock (clients) clients.Add(c);
                var ignored = Task.Run(() => Serve(c));
            }
        }

        async Task Serve(TcpClient c)
        {
            try
            {
                var stream = c.GetStream();
                string request = await ReadHeaders(stream);
                string key = HeaderValue(request, "Sec-WebSocket-Key");
                LastAuthorization = HeaderValue(request, "Authorization");
                if (TaskMode == Mode.Unauthorized)
                {
                    await Write(stream, Encoding.ASCII.GetBytes("HTTP/1.1 401 Unauthorized\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
                    c.Close();
                    return;
                }
                string accept;
                using (var sha = SHA1.Create()) accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                await Write(stream, Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n"));
                Interlocked.Increment(ref Handshakes);
                while (!stop.IsCancellationRequested)
                {
                    var frame = await ReadFrame(stream);
                    if (frame == null || frame.Item1 == 8) { c.Close(); return; }
                    if (frame.Item1 != 1) continue;
                    string json = Encoding.UTF8.GetString(frame.Item2);
                    string action = Field(json, "action"), taskId = Field(json, "task_id");
                    if (action == "run-task") await SendText(stream, Event("task-started", taskId, null, null));
                    else if (action == "continue-task")
                    {
                        var m = JsonUtility.FromJson<ContinueMsg>(json);
                        lock (Texts) Texts.Add(m != null && m.payload != null && m.payload.input != null ? m.payload.input.text : "");
                        if (TaskMode == Mode.CloseAfterStarted) { c.Close(); return; }
                    }
                    else if (action == "finish-task")
                    {
                        switch (TaskMode)
                        {
                            case Mode.Silent: break;
                            case Mode.Slow:
                                // 4 段，每段间隔 600 ms：总用时约 2.4 s
                                int quarter = BytesPerTask / 4;
                                for (int k = 0; k < 4; k++)
                                {
                                    await Task.Delay(600);
                                    await SendFrame(stream, 2, new byte[quarter]);
                                }
                                await SendText(stream, Event("task-finished", taskId, null, null));
                                break;
                            case Mode.Fail: await SendText(stream, Event("task-failed", taskId, "InternalError", "fake failure")); break;
                            case Mode.FailInvalidKey: await SendText(stream, Event("task-failed", taskId, "InvalidApiKey", "Invalid API-key provided.")); break;
                            case Mode.NoAudio: await SendText(stream, Event("task-finished", taskId, null, null)); break;
                            default:
                                var audio = new byte[BytesPerTask];
                                for (int i = 0; i + 1 < audio.Length; i += 2) { short v = (short)(3000 * Math.Sin(i * 0.01)); audio[i] = (byte)v; audio[i + 1] = (byte)(v >> 8); }
                                int half = audio.Length / 2;
                                await SendFrame(stream, 2, audio.Take(half).ToArray());
                                await SendText(stream, Event("result-generated", taskId, null, null));
                                await SendFrame(stream, 2, audio.Skip(half).ToArray());
                                await SendText(stream, Event("task-finished", taskId, null, null));
                                break;
                        }
                    }
                }
            }
            catch { }
        }

        [Serializable] sealed class ContinueInput { public string text; }
        [Serializable] sealed class ContinuePayload { public ContinueInput input; }
        [Serializable] sealed class ContinueMsg { public ContinuePayload payload; }

        static string Event(string name, string taskId, string code, string message)
        {
            return "{\"header\":{\"event\":\"" + name + "\",\"task_id\":\"" + taskId + "\"" + (code != null ? ",\"error_code\":\"" + code + "\",\"error_message\":\"" + message + "\"" : "") + "},\"payload\":{}}";
        }

        static string Field(string json, string name)
        {
            int i = json.IndexOf("\"" + name + "\":\"", StringComparison.Ordinal);
            if (i < 0) return "";
            i += name.Length + 4;
            int j = json.IndexOf('"', i);
            return j > i ? json.Substring(i, j - i) : "";
        }

        static string HeaderValue(string request, string name)
        {
            foreach (string line in request.Split(new[] { "\r\n" }, StringSplitOptions.None))
            {
                int colon = line.IndexOf(':');
                if (colon > 0 && string.Equals(line.Substring(0, colon).Trim(), name, StringComparison.OrdinalIgnoreCase)) return line.Substring(colon + 1).Trim();
            }
            return null;
        }

        static async Task<string> ReadHeaders(NetworkStream stream)
        {
            var bytes = new List<byte>();
            var one = new byte[1];
            while (true)
            {
                int n = await stream.ReadAsync(one, 0, 1);
                if (n == 0) throw new IOException("closed");
                bytes.Add(one[0]);
                int k = bytes.Count;
                if (k >= 4 && bytes[k - 4] == 13 && bytes[k - 3] == 10 && bytes[k - 2] == 13 && bytes[k - 1] == 10) return Encoding.ASCII.GetString(bytes.ToArray());
            }
        }

        static async Task ReadExactly(NetworkStream stream, byte[] buffer)
        {
            int read = 0;
            while (read < buffer.Length)
            {
                int n = await stream.ReadAsync(buffer, read, buffer.Length - read);
                if (n == 0) throw new IOException("closed");
                read += n;
            }
        }

        /// <summary>读一个完整消息（合并续帧），返回 (操作码, 负载)；连接断开返回 null。</summary>
        static async Task<Tuple<int, byte[]>> ReadFrame(NetworkStream stream)
        {
            int opcode = -1;
            var payload = new List<byte>();
            while (true)
            {
                var head = new byte[2];
                try { await ReadExactly(stream, head); } catch { return null; }
                bool fin = (head[0] & 0x80) != 0;
                int op = head[0] & 0x0F;
                bool masked = (head[1] & 0x80) != 0;
                long len = head[1] & 0x7F;
                if (len == 126) { var b = new byte[2]; await ReadExactly(stream, b); len = (b[0] << 8) | b[1]; }
                else if (len == 127) { var b = new byte[8]; await ReadExactly(stream, b); len = 0; for (int i = 0; i < 8; i++) len = (len << 8) | b[i]; }
                var mask = new byte[4];
                if (masked) await ReadExactly(stream, mask);
                var data = new byte[len];
                await ReadExactly(stream, data);
                if (masked) for (int i = 0; i < data.Length; i++) data[i] ^= mask[i % 4];
                if (op != 0) opcode = op;
                payload.AddRange(data);
                if (fin) return Tuple.Create(opcode, payload.ToArray());
            }
        }

        static Task SendText(NetworkStream stream, string text) { return SendFrame(stream, 1, Encoding.UTF8.GetBytes(text)); }

        static async Task SendFrame(NetworkStream stream, int opcode, byte[] data)
        {
            var head = new List<byte> { (byte)(0x80 | opcode) };
            if (data.Length < 126) head.Add((byte)data.Length);
            else if (data.Length <= 0xFFFF) { head.Add(126); head.Add((byte)(data.Length >> 8)); head.Add((byte)data.Length); }
            else { head.Add(127); for (int i = 7; i >= 0; i--) head.Add((byte)((long)data.Length >> (8 * i))); }
            await Write(stream, head.Concat(data).ToArray());
        }

        static Task Write(NetworkStream stream, byte[] bytes) { return stream.WriteAsync(bytes, 0, bytes.Length); }
    }
}
#endif

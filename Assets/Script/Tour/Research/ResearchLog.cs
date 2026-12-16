using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// 研究日志（A/C 实验，2026-10-16）：只在 A、C 会话里记，普通导览和没有会话时不记。
    /// 每个会话一个目录 Root/&lt;sessionId&gt;/：events.jsonl（每行一个 JSON 事件，UTF-8 无 BOM、LF）、snapshot.json（版本快照）、
    /// ended.flag（正常结束或已标记中断）。公共字段：eventId、seq、type、utc、elapsedMs（相对会话开始的单调时间）、sessionId、
    /// participant、condition、placeId、visitId、revision、app、cfg。不记 API Key；自由提问原文只有 logQuestionText 打开时才由调用方加。
    /// 刷盘：开始、结束、进出地点、进后台时立即写；其余每 FlushEvery 条或 FlushSeconds 秒写一次。写失败只记一条错误，不影响导览。
    /// 导出：adb pull /storage/emulated/0/Android/data/com.srtp.pico4/files/research/
    /// </summary>
    public static class ResearchLog
    {
        public const int RecentCapacity = 1000;
        public const int FlushEvery = 20;
        public const double FlushSeconds = 2.0;
        public const string EventsFile = "events.jsonl", SnapshotFile = "snapshot.json", EndedFlag = "ended.flag";
        static readonly HashSet<string> FlushNow = new HashSet<string> { "session_start", "session_end", "region_enter", "region_exit", "app_background", "app_foreground" };
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        /// <summary>日志根目录的替代路径（回归检查指向 Library 下的测试目录）；为空时用 persistentDataPath/research。</summary>
        public static string RootOverride;

        static readonly List<string> recent = new List<string>();
        static readonly List<string> buffer = new List<string>();
        static ResearchSession session;
        static string sessionDir;
        static int seq;
        static int written;
        static double lastFlush;

        /// <summary>最近写的日志行（最多 RecentCapacity 条），回归检查读它。</summary>
        public static IList<string> Recent { get { return recent.AsReadOnly(); } }

        /// <summary>本次运行累计写过的日志行数（只增不减）。回归检查用它当「从这里开始」的标记，不要用 Recent.Count（满了就不再增长）。</summary>
        public static int Mark { get { return written; } }

        /// <summary>标记之后写的日志行（按写入顺序；超过 RecentCapacity 的更早部分已丢弃）。</summary>
        public static List<string> Since(int mark)
        {
            int n = Math.Min(Math.Max(written - mark, 0), recent.Count);
            return recent.GetRange(recent.Count - n, n);
        }

        /// <summary>最近一次写文件失败的说明；没有失败时为空。</summary>
        public static string LastWriteError { get; private set; } = "";

        public static string Root
        {
            get { return string.IsNullOrEmpty(RootOverride) ? ExportDirectory : RootOverride; }
        }

        /// <summary>头显上的日志目录（persistentDataPath/research），开始页底部给出对应的 adb pull 命令。</summary>
        public static string ExportDirectory
        {
            get { return Path.Combine(Application.persistentDataPath, "research"); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            recent.Clear();
            buffer.Clear();
            session = null;
            sessionDir = null;
            seq = 0;
            written = 0;
        }

        static string followupJson;

        /// <summary>A/B/C：快照里的追问助手配置（AssistantSnapshot 查到后设置；会话开始时清空，没查时记 pending）。</summary>
        public static void SetFollowupSnapshot(string json)
        {
            followupJson = json;
        }

        internal static void BeginSession(ResearchSession s)
        {
            session = s;
            followupJson = null;
            seq = 0;
            buffer.Clear();
            lastFlush = ResearchClock.Now;
            sessionDir = null;
            if (!IsLogged(s)) return;
            sessionDir = SessionDirectory(s);
            try
            {
                Directory.CreateDirectory(sessionDir);
                WriteSnapshot(s, null);
            }
            catch (Exception e)
            {
                Fail("建会话目录", e);
            }
        }

        internal static void EndSession(ResearchSession s)
        {
            if (session != s) return;
            Flush();
            if (sessionDir != null)
            {
                try { File.WriteAllText(Path.Combine(sessionDir, EndedFlag), "ended " + (s.EndReason ?? "") + "\n", Utf8); }
                catch (Exception e) { Fail("写 ended.flag", e); }
            }
            session = null;
            sessionDir = null;
        }

        /// <summary>回归检查：模拟杀进程（刷盘后丢掉会话，不写结束标记）。</summary>
        internal static void AbandonForTests()
        {
            Flush();
            session = null;
            sessionDir = null;
        }

        static bool IsLogged(ResearchSession s)
        {
            return s != null && (s.Condition == TourMode.A || s.Condition == TourMode.B || s.Condition == TourMode.C);
        }

        /// <summary>会话的日志目录：正式会话 Root/&lt;sessionId&gt;，练习会话 Root/practice/&lt;sessionId&gt;（漏斗统计和开始页的同编号检查都不读练习目录）。</summary>
        public static string SessionDirectory(ResearchSession s)
        {
            return s.IsPractice ? Path.Combine(Root, "practice", s.SessionId) : Path.Combine(Root, s.SessionId);
        }

        /// <summary>写一条事件。keyValues 是成对的「键, 值」，值一律按字符串写。</summary>
        public static void Write(string eventType, params string[] keyValues)
        {
            var s = session;
            if (s == null || !s.Running || !IsLogged(s)) return;
            seq++;
            var sb = new StringBuilder(256);
            sb.Append('{');
            Field(sb, "eventId", "e" + seq.ToString("D6"), true);
            Number(sb, "seq", seq);
            Field(sb, "type", eventType ?? "");
            Field(sb, "utc", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
            Number(sb, "elapsedMs", (long)Math.Round((ResearchClock.Now - s.StartedAt) * 1000.0));
            Field(sb, "sessionId", s.SessionId);
            Field(sb, "participant", s.ParticipantCode);
            Field(sb, "condition", s.Condition.ToString());
            var region = RegionController.Instance;
            Field(sb, "placeId", region != null ? region.CurrentPlaceId : "");
            Number(sb, "visitId", region != null ? region.VisitId : 0);
            Number(sb, "revision", region != null ? region.Revision : 0);
            Field(sb, "app", Application.version);
            var config = ResearchConfig.Load();
            Field(sb, "cfg", config != null && config.Sha256 != null && config.Sha256.Length >= 12 ? config.Sha256.Substring(0, 12) : "");
            if (keyValues != null)
                for (int i = 0; i + 1 < keyValues.Length; i += 2)
                    Field(sb, keyValues[i], keyValues[i + 1]);
            sb.Append('}');
            string line = sb.ToString();
            recent.Add(line);
            written++;
            if (recent.Count > RecentCapacity) recent.RemoveRange(0, recent.Count - RecentCapacity);
            buffer.Add(line);
            if (FlushNow.Contains(eventType ?? "") || buffer.Count >= FlushEvery || ResearchClock.Now - lastFlush >= FlushSeconds) Flush();
        }

        /// <summary>把缓冲的事件追加到 events.jsonl。</summary>
        public static void Flush()
        {
            lastFlush = ResearchClock.Now;
            if (buffer.Count == 0 || sessionDir == null) { buffer.Clear(); return; }
            try
            {
                File.AppendAllText(Path.Combine(sessionDir, EventsFile), string.Join("\n", buffer.ToArray()) + "\n", Utf8);
                buffer.Clear();
            }
            catch (Exception e)
            {
                Fail("写 events.jsonl", e);
            }
        }

        static void Fail(string what, Exception e)
        {
            LastWriteError = what + "失败：" + e.Message;
            Debug.LogError("[ResearchLog] " + LastWriteError);
        }

        // ------------------------------------------------------------ 快照

        /// <summary>写（或重写）当前会话的 snapshot.json。assistantJson 为空时记 {"status":"pending"}。</summary>
        public static void WriteSnapshot(ResearchSession s, string assistantJson)
        {
            if (s == null || !IsLogged(s)) return;
            string dir = SessionDirectory(s);
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, SnapshotFile), SnapshotJson(s, UnityEngine.Object.FindObjectOfType<QAPanelController>(true), assistantJson), Utf8);
            }
            catch (Exception e)
            {
                Fail("写 snapshot.json", e);
            }
        }

        /// <summary>
        /// 快照内容：会话、App / Unity / 设备、研究配置（版本、SHA-256、审核状态、参数、隐私开关）、分组表（SHA-256、种子、编号数）、问答设置（主机、助手 ID、协议、超时、重试；
        /// 不含 Key）、朗读模型、RAGFlow 助手配置（assistantJson）。
        /// </summary>
        public static string SnapshotJson(ResearchSession s, QAPanelController qa, string assistantJson)
        {
            var config = ResearchConfig.Load();
            var sb = new StringBuilder(1024);
            sb.Append('{');
            Field(sb, "sessionId", s.SessionId, true);
            Field(sb, "participant", s.ParticipantCode);
            Field(sb, "condition", s.Condition.ToString());
            sb.Append(",\"practice\":").Append(s.IsPractice ? "true" : "false");
            sb.Append(",\"extraConsent\":").Append(s.ExtraConsent ? "true" : "false");
            Field(sb, "startedUtc", s.StartedUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
            sb.Append(",\"app\":{");
            Field(sb, "version", Application.version, true);
            Field(sb, "unity", Application.unityVersion);
            Field(sb, "platform", Application.platform.ToString());
            Field(sb, "device", SystemInfo.deviceModel);
            sb.Append('}');
            sb.Append(",\"config\":{");
            if (config != null)
            {
                var d = config.Data;
                Field(sb, "configVersion", d.configVersion, true);
                Field(sb, "contentVersion", d.contentVersion);
                Field(sb, "contentStatus", d.contentStatus);
                Field(sb, "sha256", config.Sha256);
                sb.Append(",\"allReviewed\":").Append(config.AllReviewed ? "true" : "false");
                sb.Append(",\"parameters\":").Append(JsonUtility.ToJson(d.parameters)); // A/B/C 研究配置 0.2：全部参数
                sb.Append(",\"starters\":").Append(d.starters.Length);
            }
            else Field(sb, "status", "missing", true);
            sb.Append('}');
            // 阶段 7：用的是哪张分组表（SHA-256、种子、编号数）
            var allocation = ResearchAllocation.Load();
            sb.Append(",\"allocation\":{");
            if (allocation != null)
            {
                Field(sb, "sha256", allocation.Sha256, true);
                Field(sb, "seed", allocation.Data.seed);
                sb.Append(",\"entries\":").Append(allocation.Count);
                sb.Append(",\"version\":").Append(allocation.Version); // 2026-10-31：3 = 固定分段
                sb.Append(",\"manualFrom\":").Append(allocation.ManualFrom);
            }
            else Field(sb, "status", "missing", true);
            sb.Append('}');
            sb.Append(",\"qa\":{");
            if (qa != null)
            {
                Field(sb, "protocol", qa.protocol.ToString(), true);
                Field(sb, "host", QAServerConfig.HostAndPort(qa.qaApiUrl));
                Field(sb, "chatId", qa.ragflowChatId);
                sb.Append(",\"timeoutSeconds\":").Append(qa.timeoutSeconds);
                sb.Append(",\"retryCount\":").Append(qa.retryCount);
                sb.Append(",\"keySet\":").Append(string.IsNullOrWhiteSpace(qa.ApiKey) ? "false" : "true");
            }
            else Field(sb, "status", "missing", true);
            sb.Append('}');
            sb.Append(",\"tts\":{");
            Field(sb, "model", "matcha-icefall-zh-baker + vocos-22khz-univ", true);
            sb.Append('}');
            sb.Append(",\"assistant\":").Append(string.IsNullOrEmpty(assistantJson) ? "{\"status\":\"pending\"}" : assistantJson);
            sb.Append(",\"followupAssistant\":").Append(string.IsNullOrEmpty(followupJson) ? "{\"status\":\"pending\"}" : followupJson);
            sb.Append("}\n");
            return sb.ToString();
        }

        static string Num(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------ 中断标记

        /// <summary>
        /// 启动时调用：有 snapshot.json、没有 ended.flag 的会话（上次没正常结束，例如杀进程、断电）补一行 session_interrupted，
        /// 写 ended.flag（interrupted）。返回这些会话的 sessionId；participants 带回对应的参与者编号。
        /// </summary>
        public static List<string> MarkInterrupted(List<string> participants)
        {
            var marked = new List<string>();
            if (!Directory.Exists(Root)) return marked;
            foreach (string dir in Directory.GetDirectories(Root))
            {
                string id = Path.GetFileName(dir);
                if (session != null && session.SessionId == id) continue;
                string snapshot = Path.Combine(dir, SnapshotFile);
                if (!File.Exists(snapshot) || File.Exists(Path.Combine(dir, EndedFlag))) continue;
                try
                {
                    string snap = File.ReadAllText(snapshot);
                    string participant = Extract(snap, "participant");
                    string condition = Extract(snap, "condition");
                    string events = Path.Combine(dir, EventsFile);
                    int lines = 0;
                    if (File.Exists(events))
                        foreach (string l in File.ReadAllText(events).Split('\n'))
                            if (l.Length > 0) lines++;
                    var sb = new StringBuilder("{");
                    Field(sb, "eventId", "e" + (lines + 1).ToString("D6"), true);
                    Number(sb, "seq", lines + 1);
                    Field(sb, "type", "session_interrupted");
                    Field(sb, "utc", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
                    Field(sb, "sessionId", id);
                    Field(sb, "participant", participant);
                    Field(sb, "condition", condition);
                    Field(sb, "reason", "not_ended_before_restart");
                    sb.Append('}');
                    File.AppendAllText(events, sb + "\n", Utf8);
                    File.WriteAllText(Path.Combine(dir, EndedFlag), "interrupted\n", Utf8);
                    marked.Add(id);
                    if (participants != null) participants.Add(participant);
                    Debug.Log("[ResearchLog] 会话 " + id + "（" + participant + "）上次没有正常结束，已记为中断");
                }
                catch (Exception e)
                {
                    Fail("标记中断 " + id, e);
                }
            }
            return marked;
        }

        static string Extract(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\":\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        /// <summary>本机已有的一个研究会话（开始页查重复编号用，阶段 7）。Status：ended（正常结束）/ interrupted（已记中断）/ open（没有 ended.flag）。</summary>
        public sealed class PriorSession
        {
            public string SessionId = "";
            public string Participant = "";
            public string Condition = "";
            public string Status = "";
        }

        /// <summary>
        /// 本机日志目录里已有的研究会话，按 snapshot.json 里的参与者编号分组，每组按 sessionId（即开始时间）排序。
        /// 没有 snapshot.json 的目录（普通导览的 demo、别的东西）不算；读不了的目录跳过。
        /// </summary>
        public static Dictionary<string, List<PriorSession>> SessionsByParticipant()
        {
            var map = new Dictionary<string, List<PriorSession>>(StringComparer.Ordinal);
            try
            {
                if (!Directory.Exists(Root)) return map;
                foreach (string dir in Directory.GetDirectories(Root))
                {
                    string snapshot = Path.Combine(dir, SnapshotFile);
                    if (!File.Exists(snapshot)) continue;
                    string snap, flag = null;
                    try
                    {
                        snap = File.ReadAllText(snapshot);
                        string flagPath = Path.Combine(dir, EndedFlag);
                        if (File.Exists(flagPath)) flag = File.ReadAllText(flagPath);
                    }
                    catch (Exception) { continue; }
                    string participant = Extract(snap, "participant");
                    if (participant.Length == 0) continue;
                    List<PriorSession> list;
                    if (!map.TryGetValue(participant, out list)) map.Add(participant, list = new List<PriorSession>());
                    list.Add(new PriorSession
                    {
                        SessionId = Path.GetFileName(dir),
                        Participant = participant,
                        Condition = Extract(snap, "condition"),
                        Status = flag == null ? "open" : flag.StartsWith("interrupted", StringComparison.Ordinal) ? "interrupted" : "ended",
                    });
                }
                foreach (var list in map.Values) list.Sort((x, y) => string.CompareOrdinal(x.SessionId, y.SessionId));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ResearchLog] 读已有会话失败：" + e.Message);
            }
            return map;
        }

        /// <summary>已有的会话目录数（开始页显示）。</summary>
        public static int SessionCount
        {
            get
            {
                try { return Directory.Exists(Root) ? Directory.GetDirectories(Root).Length : 0; }
                catch (Exception) { return 0; }
            }
        }

        // ------------------------------------------------------------ 查询（回归检查用）

        /// <summary>最近一条某类型的日志行；没有时为 null。</summary>
        public static string Last(string eventType)
        {
            string key = "\"type\":\"" + eventType + "\"";
            for (int i = recent.Count - 1; i >= 0; i--)
                if (recent[i].Contains(key)) return recent[i];
            return null;
        }

        /// <summary>某类型的日志行条数。</summary>
        public static int Count(string eventType)
        {
            string key = "\"type\":\"" + eventType + "\"";
            int n = 0;
            foreach (string line in recent)
                if (line.Contains(key)) n++;
            return n;
        }

        static void Field(StringBuilder sb, string key, string value, bool first = false)
        {
            if (!first) sb.Append(',');
            sb.Append('"').Append(Escape(key)).Append("\":\"").Append(Escape(value ?? "")).Append('"');
        }

        static void Number(StringBuilder sb, string key, long value)
        {
            sb.Append(",\"").Append(Escape(key)).Append("\":").Append(value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>JSON 字符串转义（引号、反斜杠、控制字符）。</summary>
        public static string Escape(string text)
        {
            var sb = new StringBuilder(text.Length + 8);
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}

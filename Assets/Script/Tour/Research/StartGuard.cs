using System;
using System.Collections.Generic;
using UnityEngine.Networking;

namespace SRTP.Tour.Research
{
    public enum QaServerState { Checking, Online, Offline, Unset }

    /// <summary>开始页上「AR追问」助手的状态（A/B/C 2026-10-17）：只读 GET /api/v1/chats?id=（要 Key，不调用大模型）。</summary>
    public enum FollowupState { Checking, Ready, NotSet, BadKey, NotFound, Offline, LowBalance }

    public sealed class FollowupStatus
    {
        public FollowupState State = FollowupState.Checking;
        public string Detail = "";

        /// <summary>写进 session_start 的值：checking / ready / unset / bad_key / not_found / offline / low_balance（DeepSeek 余额不足）。</summary>
        public string LogValue
        {
            get
            {
                switch (State)
                {
                    case FollowupState.Ready: return "ready";
                    case FollowupState.NotSet: return "unset";
                    case FollowupState.BadKey: return "bad_key";
                    case FollowupState.NotFound: return "not_found";
                    case FollowupState.Offline: return "offline";
                    case FollowupState.LowBalance: return "low_balance";
                    default: return "checking";
                }
            }
        }

        /// <summary>开始页状态栏的一行。</summary>
        public string Text
        {
            get
            {
                switch (State)
                {
                    case FollowupState.Ready: return "追问助手：就绪";
                    case FollowupState.NotSet: return "追问助手：未设置" + (Detail.Length > 0 ? "（" + Detail + "）" : "");
                    case FollowupState.BadKey: return "追问助手：Key 不对或没有权限";
                    case FollowupState.NotFound: return "追问助手：服务器上找不到这个助手";
                    case FollowupState.Offline: return "追问助手：连不上" + (Detail.Length > 0 ? "（" + Detail + "）" : "");
                    case FollowupState.LowBalance: return "追问助手：DeepSeek 余额不足";
                    default: return "追问助手：检查中";
                }
            }
        }
    }

    /// <summary>开始页上问答服务器的状态（一次 healthz 检查的结果）。</summary>
    public sealed class QaServerStatus
    {
        public QaServerState State = QaServerState.Checking;
        /// <summary>主机:端口（界面和日志显示，不含 Key）。</summary>
        public string Host = "";
        /// <summary>离线的原因（连不上、超时、HTTP 码、不是 RAGFlow）或未设置的原因。</summary>
        public string Detail = "";
        /// <summary>检查完成的本地时间；还没查完时为 default。</summary>
        public DateTime CheckedAt;

        /// <summary>写进 session_start 的值：checking / online / offline / unset。</summary>
        public string LogValue
        {
            get
            {
                switch (State)
                {
                    case QaServerState.Online: return "online";
                    case QaServerState.Offline: return "offline";
                    case QaServerState.Unset: return "unset";
                    default: return "checking";
                }
            }
        }
    }

    /// <summary>
    /// 开始页防错的判定（A/C 实验 2026-10-16 阶段 7，用户确认：分组表自动带出条件、表外编号不能开始、
    /// 本机已有同编号会话或问答服务器不在线时要再点一次、开始页出现时查一次服务器并可「重新检查」）。
    /// 纯函数：不读文件、不联网，界面（ResearchStartPanel）和回归检查都调用这里。提示最多 3 行；文字都要在 Full 字体里（回归检查）。
    /// </summary>
    public static class StartGuard
    {
        public const float ConfirmSeconds = 5f;
        public const int ProbeTimeoutSeconds = 5;
        public const string ConfirmLabel = "仍要开始（再点一次）";
        public const string StartLabel = "开始参观";

        public enum Tone { Info, Ok, Warn, Error }

        /// <summary>按当前编号能不能开始、要不要再点一次，以及右侧显示的提示。</summary>
        public sealed class Verdict
        {
            public TourMode Condition = TourMode.None;
            public bool CanStart;
            public bool NeedsConfirm;
            public string Message = "";
            public Tone Tone = Tone.Info;
            public int Block;
            public int PriorSessions;
            /// <summary>要再点一次的原因：prior_sessions、qa_offline、qa_checking、qa_unset。</summary>
            public readonly List<string> Warnings = new List<string>();
            /// <summary>编号不在表里、可以手动选组（2026-10-31：P049 起）。这时条件按钮能点。</summary>
            public bool ManualAllowed;
            /// <summary>session_start 的 allocation：table（随机表）、range（固定分段表）、manual（手动选组）。</summary>
            public string Source = "table";
        }

        /// <summary>不用联网就知道「未设置」时返回原因（旧接口、地址为空、没有 Key）；设置齐全要去检查时返回 null。</summary>
        public static string UnsetReason(QAPanelController.QaProtocol protocol, string url, string apiKey)
        {
            if (protocol == QAPanelController.QaProtocol.Deepseek) // 叮东对话问答（2026-10-25）：问答直连 DeepSeek
            {
                Uri ds;
                if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out ds) || (ds.Scheme != Uri.UriSchemeHttp && ds.Scheme != Uri.UriSchemeHttps))
                    return "地址为空或写错";
                return string.IsNullOrWhiteSpace(apiKey) ? "没有 DeepSeek API Key" : null;
            }
            if (protocol != QAPanelController.QaProtocol.Ragflow) return "不是 RAGFlow 接口";
            Uri uri;
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                return "地址为空或写错";
            if (string.IsNullOrWhiteSpace(apiKey)) return "没有 API Key";
            return null;
        }

        /// <summary>healthz 请求的结果 → 在线 / 离线（原因）。</summary>
        public static QaServerStatus Classify(UnityWebRequest.Result result, long code, string error, string body, string host)
        {
            var status = new QaServerStatus { Host = host ?? "", CheckedAt = DateTime.Now, State = QaServerState.Offline };
            error = error ?? "";
            switch (result)
            {
                case UnityWebRequest.Result.Success:
                    if (RagflowProtocol.IsHealthy(body)) status.State = QaServerState.Online;
                    else status.Detail = "不是 RAGFlow 服务器";
                    break;
                case UnityWebRequest.Result.ProtocolError:
                    status.Detail = "HTTP " + code;
                    break;
                case UnityWebRequest.Result.ConnectionError:
                    if (error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0) status.Detail = "超时（" + ProbeTimeoutSeconds + " s）";
                    else if (error.IndexOf("resolve", StringComparison.OrdinalIgnoreCase) >= 0) status.Detail = "找不到主机";
                    else status.Detail = "连不上";
                    break;
                default:
                    status.Detail = "回应读不了";
                    break;
            }
            return status;
        }

        public const string FollowupNotReadyLine = "追问助手未就绪，C 组不会出现 AI 追问";

        [Serializable] sealed class BalanceResponse { public bool is_available; }

        /// <summary>DeepSeek 追问（2026-10-18，方案 §6.3）：GET /user/balance 的结果 → 状态。余额金额不读、不记。</summary>
        public static FollowupStatus ClassifyDeepseekBalance(UnityWebRequest.Result result, long code, string body)
        {
            var status = new FollowupStatus();
            if (result == UnityWebRequest.Result.ConnectionError) { status.State = FollowupState.Offline; status.Detail = "连不上"; return status; }
            if (code == 401) { status.State = FollowupState.BadKey; return status; }
            if (code == 402) { status.State = FollowupState.LowBalance; return status; }
            BalanceResponse parsed = null;
            if (result == UnityWebRequest.Result.Success && (body ?? "").Contains("\"is_available\""))
                try { parsed = UnityEngine.JsonUtility.FromJson<BalanceResponse>(body); }
                catch (Exception) { }
            if (parsed != null) { status.State = parsed.is_available ? FollowupState.Ready : FollowupState.LowBalance; return status; }
            status.State = FollowupState.Offline;
            status.Detail = result == UnityWebRequest.Result.ProtocolError ? "HTTP " + code : "回应读不了";
            return status;
        }
        public const string LegacyTableLine = "分组表是旧版（只有 A / C），请换成三组的表";

        /// <summary>叮东对话问答（2026-10-25）：问答走 DeepSeek 时，开始页用 GET /user/balance 的结果判断问答服务在线 / 离线（余额不足、Key 无效、连不上）。不调用大模型。</summary>
        public static QaServerStatus ClassifyQaDeepseek(UnityWebRequest.Result result, long code, string body, string host)
        {
            var status = new QaServerStatus { Host = host ?? "", CheckedAt = DateTime.Now, State = QaServerState.Offline };
            if (result == UnityWebRequest.Result.ConnectionError)
            {
                status.Detail = Classify(result, code, "", body, host).Detail;
                return status;
            }
            var balance = ClassifyDeepseekBalance(result, code, body);
            switch (balance.State)
            {
                case FollowupState.Ready: status.State = QaServerState.Online; break;
                case FollowupState.LowBalance: status.Detail = "余额不足"; break;
                case FollowupState.BadKey: status.Detail = "Key 无效"; break;
                default: status.Detail = balance.Detail; break;
            }
            return status;
        }

        /// <summary>追问助手检查（GET /api/v1/chats?id=）的结果 → 状态。</summary>
        public static FollowupStatus ClassifyFollowup(UnityWebRequest.Result result, long code, string body)
        {
            var status = new FollowupStatus();
            string name, message;
            var check = RagflowProtocol.ParseChats(body, code, out name, out message);
            if (check == RagflowProtocol.ChatCheck.BadKey) status.State = FollowupState.BadKey;
            else if (result == UnityWebRequest.Result.ConnectionError) { status.State = FollowupState.Offline; status.Detail = "连不上"; }
            else if (check == RagflowProtocol.ChatCheck.Ok) status.State = FollowupState.Ready;
            else if (check == RagflowProtocol.ChatCheck.NoChat) status.State = FollowupState.NotFound;
            else { status.State = FollowupState.Offline; status.Detail = result == UnityWebRequest.Result.ProtocolError ? "HTTP " + code : "回应读不了"; }
            return status;
        }

        /// <summary>底部状态条的服务器一行（TMP 富文本，状态词着色；颜色写成 #RRGGBB）。</summary>
        public static string ServerLine(QaServerStatus status, string okHex, string badHex, string unsetHex)
        {
            if (status == null) status = new QaServerStatus();
            string time = status.CheckedAt == default(DateTime) ? "" : "（" + status.CheckedAt.ToString("HH:mm") + " 检查）";
            switch (status.State)
            {
                case QaServerState.Online:
                    return "问答服务器：<color=" + okHex + ">在线</color>  " + status.Host + time;
                case QaServerState.Offline:
                    return "问答服务器：<color=" + badHex + ">离线</color>  " + status.Host + " " + status.Detail + time;
                case QaServerState.Unset:
                    return "问答服务器：<color=" + unsetHex + ">未设置</color>  " + status.Detail;
                default:
                    return "问答服务器：检查中（最多 " + ProbeTimeoutSeconds + " s）  " + status.Host;
            }
        }

        /// <summary>
        /// 按编号（只有数字，显示为 P + 数字）、分组表、本机已有的同编号会话、服务器状态判定。
        /// 没有分组表 / 表有问题 / 空编号 / 表外编号：不能开始；表内：条件由表决定；有提醒（同编号会话、服务器不在线）时要再点一次。
        /// </summary>
        public static Verdict Evaluate(string digits, ResearchAllocation table, IList<ResearchLog.PriorSession> prior, QaServerStatus server)
        {
            return Evaluate(digits, table, prior, server, null);
        }

        /// <summary>
        /// 同上，另外（A/B/C 2026-10-17）：分组表是旧版（只有 A/C）时要再点一次（legacy_table）；条件是 C、追问助手不是就绪时要再点一次（followup_*）。
        /// followup 为 null 时不查追问助手。提示最多 3 行（超出的只留在 warnings 里）。
        /// </summary>
        public static Verdict Evaluate(string digits, ResearchAllocation table, IList<ResearchLog.PriorSession> prior, QaServerStatus server, FollowupStatus followup)
        {
            return Evaluate(digits, table, prior, server, followup, TourMode.None);
        }

        public const string ManualPickLine = "不在固定分组里，请点上面的 A / B / C 选组";

        /// <summary>
        /// 同上，另外（2026-10-31）：编号可以手动选组（ResearchAllocation.IsManualCode，P049 起）时，manual 是研究人员点的条件；
        /// 还没点（None）时不能开始，点了之后按这个条件开始，session_start 记 allocation=manual。
        /// </summary>
        public static Verdict Evaluate(string digits, ResearchAllocation table, IList<ResearchLog.PriorSession> prior, QaServerStatus server, FollowupStatus followup, TourMode manual)
        {
            var v = new Verdict();
            if (table == null)
            {
                v.Message = "找不到分组表，不能开始实验";
                v.Tone = Tone.Error;
                return v;
            }
            var problems = table.Validate();
            if (problems.Count > 0)
            {
                v.Message = "分组表有问题，不能开始实验\n" + problems[0];
                v.Tone = Tone.Error;
                return v;
            }
            string ranges = table.RangesText;
            int manualFrom = table.ManualFrom;
            string manualText = manualFrom > 0 ? "P" + manualFrom.ToString("D" + Math.Max(1, table.Data.codeWidth)) + " 起手动选组" : "";
            if (string.IsNullOrEmpty(digits))
            {
                v.Message = "输入编号后按分组表自动选条件\n分组表：" + ranges + (manualText.Length > 0 ? "\n" + manualText : "");
                return v;
            }
            string code = "P" + digits;
            var entry = table.Entry(code);
            v.Condition = table.Lookup(code);
            v.Source = table.IsFixedRanges ? "range" : "table";
            if (table.IsManualCode(digits))
            {
                v.ManualAllowed = true;
                v.Source = "manual";
                v.Condition = manual == TourMode.A || manual == TourMode.B || manual == TourMode.C ? manual : TourMode.None;
                if (v.Condition == TourMode.None)
                {
                    v.Message = code + " " + ManualPickLine + "\n分组表：" + ranges;
                    return v;
                }
            }
            else if (entry == null || v.Condition == TourMode.None)
            {
                v.Condition = TourMode.None;
                v.Message = code + " 不在分组表里，不能开始\n表里是 " + ranges + (manualText.Length > 0 ? "，" + manualText : "") + "\n请核对编号，或用「普通导览」";
                v.Tone = Tone.Error;
                return v;
            }
            v.Block = entry != null && !v.ManualAllowed ? entry.block : 0;
            v.CanStart = true;

            var lines = new List<string>();
            if (table.IsLegacy)
            {
                v.Warnings.Add("legacy_table");
                lines.Add(LegacyTableLine);
            }
            int n = prior != null ? prior.Count : 0;
            v.PriorSessions = n;
            if (n > 0)
            {
                v.Warnings.Add("prior_sessions");
                var last = prior[n - 1];
                lines.Add(code + " 本机已有 " + n + " 个会话");
                lines.Add("最近一次 " + SessionTime(last.SessionId) + "（" + StatusText(last.Status) + "）");
            }
            var state = server != null ? server.State : QaServerState.Checking;
            if (v.Condition == TourMode.C && state != QaServerState.Online) // 只有 C 组有问答（B 组 2026-10-28 起去掉）
            {
                v.Warnings.Add("qa_" + state.ToString().ToLowerInvariant());
                lines.Add(state == QaServerState.Offline ? "问答服务器离线，问答会失败" : state == QaServerState.Unset ? "问答服务器未设置，问答会失败" : "问答服务器还在检查");
            }
            if (v.Condition == TourMode.C && followup != null && followup.State != FollowupState.Ready)
            {
                v.Warnings.Add("followup_" + followup.LogValue);
                lines.Add(FollowupNotReadyLine);
            }
            if (lines.Count > 3) lines.RemoveRange(3, lines.Count - 3);
            string tableLine = v.ManualAllowed ? code + " 手动选组：条件 " + v.Condition
                : table.IsFixedRanges ? code + " 在分组表里：条件 " + v.Condition
                : code + " 在分组表里：条件 " + v.Condition + "（第 " + entry.block + " 区组）";
            if (lines.Count == 0)
            {
                lines.Add(tableLine);
                lines.Add(v.ManualAllowed ? "可以点上面的 A / B / C 改组" : "条件由分组表决定，不能手动改");
                v.Tone = Tone.Ok;
            }
            else
            {
                if (lines.Count < 3) lines.Insert(0, tableLine);
                v.NeedsConfirm = true;
                v.Tone = Tone.Warn;
            }
            v.Message = string.Join("\n", lines.ToArray());
            return v;
        }

        /// <summary>session_start 的附加字段：分组来源（table / range / manual）、分组表 SHA-256 前 12 位、区组、本机已有同编号会话数、服务器状态、确认过的提醒。</summary>
        public static string[] StartFields(Verdict verdict, ResearchAllocation table, QaServerStatus server)
        {
            return StartFields(verdict, table, server, null);
        }

        /// <summary>同上，另加 followupAssistant（追问助手状态；没查时为 unchecked）。</summary>
        public static string[] StartFields(Verdict verdict, ResearchAllocation table, QaServerStatus server, FollowupStatus followup)
        {
            string sha = table != null && table.Sha256 != null ? table.Sha256 : "";
            bool deepseek = FollowupClient.CurrentBackend == QAServerConfig.FollowupBackend.Deepseek;
            var kb = FollowupKnowledge.Load();
            return new[]
            {
                "followupAssistant", followup != null ? followup.LogValue : "unchecked",
                "allocation", verdict != null ? verdict.Source : "table",
                "allocationSha", sha.Length >= 12 ? sha.Substring(0, 12) : sha,
                "allocationBlock", verdict != null ? verdict.Block.ToString() : "0",
                "priorSessions", verdict != null ? verdict.PriorSessions.ToString() : "0",
                "qaServer", server != null ? server.LogValue : "checking",
                "warnings", verdict != null ? string.Join("+", verdict.Warnings.ToArray()) : "",
                // DeepSeek 追问（2026-10-18，方案 §7）：追问后端、模型、知识库与提示词版本
                "followupBackend", deepseek ? "deepseek" : "ragflow",
                "followupModel", deepseek ? FollowupClient.DeepseekModel : "",
                "kbVersion", kb != null ? kb.KbVersion : "",
                "kbSha", kb != null ? kb.Sha256 ?? "" : "",
                "promptVersion", DeepseekProtocol.PromptVersion,
            };
        }

        /// <summary>sessionId（yyyyMMdd-HHmmss-xxxx）→「10-16 17:52」；格式不对时原样返回。</summary>
        static string SessionTime(string sessionId)
        {
            if (sessionId == null || sessionId.Length < 13 || sessionId[8] != '-') return sessionId ?? "";
            return sessionId.Substring(4, 2) + "-" + sessionId.Substring(6, 2) + " " + sessionId.Substring(9, 2) + ":" + sessionId.Substring(11, 2);
        }

        static string StatusText(string status)
        {
            switch (status)
            {
                case "ended": return "已结束";
                case "interrupted": return "中断";
                case "open": return "未结束";
                default: return status ?? "";
            }
        }
    }
}

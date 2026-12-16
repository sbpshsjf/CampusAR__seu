using System;
using System.Collections;
using System.Collections.Generic;
using SRTP.Tour.Research;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 开始页（A/C 实验，2026-10-16，草图 ①；阶段 7 防错，草图 ⑪）：研究人员用数字键盘输入参与者编号（最多 6 位，显示为 P + 数字），
    /// 条件按分组表（ResearchAllocation）自动带出，A / C 两个按钮只显示、不能点；表外编号不能开始。
    /// 本机已有同编号的会话、或问答服务器不在线时，第一次点「开始参观」只把按钮变成「仍要开始（再点一次）」，5 s 内再点才开始。
    /// 每次显示时只读检查一次问答服务器（RAGFlow healthz，5 s 超时，不带 Key，不调用大模型），也可以点「重新检查」。
    /// 「普通导览（演示，不记录）」按 B 的功能运行，不建研究日志。由 ResearchFlow 显示和隐藏，按钮接线由 ApplyResearchUI 写进场景。
    /// A/B/C（2026-10-17，草图 ①）：条件按钮改为 A / B / C 三个；新增「额外内容保存：不同意 / 同意」（默认不同意，换编号或下一位参与者都复位）；
    /// 每次显示时另外只读检查「AR追问」助手（GET /api/v1/chats?id=，要 Key、不调用大模型），C 组编号且助手不是就绪时要再点一次。
    /// 固定分组 + 手动选组（2026-10-31）：P001～P048 按表自动带出、按钮不能点；P049 起（分组表的 manualFrom）三个条件按钮能点，
    /// 点了才能开始（不预选）；改编号、重新显示开始页都清掉手动选择。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResearchStartPanel : MonoBehaviour
    {
        public const int MaxDigits = 6;

        public UITheme theme;
        public TMP_Text codeText;
        [Tooltip("底部状态条的话题内容和记录（第 2、3 行）")]
        public TMP_Text statusText;
        [Tooltip("0～9 十个数字键（按钮文字就是数字）")]
        public Button[] keyButtons = new Button[0];
        public Button backspaceButton;
        public Button clearButton;
        [Tooltip("表内编号只显示分组表带出的条件；P049 起的编号可以点来手动选组")]
        public Button conditionAButton;
        public Button conditionBButton;
        public Button conditionCButton;
        [Tooltip("额外内容保存：不同意 / 同意（按知情同意书逐人选择）")]
        public Button consentNoButton;
        public Button consentYesButton;
        public Button startButton;
        [Tooltip("开始练习（A/B/C 实验：与四站无关的练习点，日志写到 research/practice/）")]
        public Button practiceButton;
        public Button demoButton;
        [Tooltip("右侧的编号核对结果（最多 3 行）")]
        public TMP_Text checkText;
        [Tooltip("底部状态条的问答服务器一行")]
        public TMP_Text serverText;
        public Button recheckButton;
        public QAPanelController controller;

        /// <summary>回归检查：不联网，服务器状态直接用这个（null = 真的去查）。</summary>
        public static QaServerStatus ServerStatusForTests;
        /// <summary>回归检查：不联网，追问助手状态直接用这个（null = 真的去查）。</summary>
        public static FollowupStatus FollowupStatusForTests;

        public string Code { get; private set; } = "";
        /// <summary>分组表带出的条件；编号不在表里时为 None。</summary>
        public TourMode Selected { get; private set; } = TourMode.None;
        public QaServerStatus Server { get; private set; }
        public FollowupStatus Followup { get; private set; }
        /// <summary>手动选组的编号上研究人员点的条件（换编号、重新显示开始页都清掉）；表内编号不用。</summary>
        public TourMode ManualPick { get; private set; } = TourMode.None;
        /// <summary>额外内容保存同意（默认不同意；换编号、重新显示开始页都复位）。</summary>
        public bool ExtraConsent { get; private set; }
        public StartGuard.Verdict Verdict { get; private set; }
        /// <summary>有提醒时点过一次「开始参观」，等 5 s 内再点一次。</summary>
        public bool Confirming { get; private set; }

        Dictionary<string, List<ResearchLog.PriorSession>> sessions = new Dictionary<string, List<ResearchLog.PriorSession>>();
        float confirmUntil;
        int probeSerial;
        readonly List<UnityWebRequest> inflight = new List<UnityWebRequest>();

        /// <summary>显示并清空上一次的输入；重新扫描本机已有的会话、检查一次问答服务器。</summary>
        public void Show()
        {
            Show(null);
        }

        /// <summary>显示；keepDigits 是数字时编号框保留它（练习结束回到开始页），同意照常复位为不同意。</summary>
        public void Show(string keepDigits)
        {
            Code = IsDigits(keepDigits) ? keepDigits : "";
            Confirming = false;
            ExtraConsent = false;
            ManualPick = TourMode.None;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            ScanSessions();
            CheckServer();
            CheckFollowup();
            Refresh();
        }

        /// <summary>条件按钮在运行时接线（2026-10-31，不改场景）：表内编号时 OnConditionClicked 什么都不做。</summary>
        void Awake()
        {
            if (conditionAButton != null) conditionAButton.onClick.AddListener(() => OnConditionClicked("A"));
            if (conditionBButton != null) conditionBButton.onClick.AddListener(() => OnConditionClicked("B"));
            if (conditionCButton != null) conditionCButton.onClick.AddListener(() => OnConditionClicked("C"));
        }

        void OnEnable()
        {
            Refresh();
        }

        void OnDisable()
        {
            // 隐藏时协程已停：没回来的检查请求在这里中止并释放。
            foreach (var request in inflight)
            {
                try { request.Abort(); } catch (Exception) { }
                request.Dispose();
            }
            inflight.Clear();
        }

        void Update()
        {
            if (Confirming && Time.unscaledTime >= confirmUntil)
            {
                Confirming = false;
                Refresh();
            }
        }

        public void OnKey(string digit)
        {
            if (string.IsNullOrEmpty(digit) || digit.Length != 1 || digit[0] < '0' || digit[0] > '9') return;
            if (Code.Length >= MaxDigits) return;
            Confirming = false;
            ExtraConsent = false;
            ManualPick = TourMode.None;
            Code += digit;
            Refresh();
        }

        public void OnBackspace()
        {
            Confirming = false;
            ExtraConsent = false;
            ManualPick = TourMode.None;
            if (Code.Length > 0) Code = Code.Substring(0, Code.Length - 1);
            Refresh();
        }

        public void OnClear()
        {
            Confirming = false;
            ExtraConsent = false;
            ManualPick = TourMode.None;
            Code = "";
            Refresh();
        }

        public void OnRecheckClicked()
        {
            CheckServer();
            CheckFollowup();
            Refresh();
        }

        /// <summary>条件按钮（"A" / "B" / "C"）：只在手动选组的编号上有用；表内编号点了不变。</summary>
        public void OnConditionClicked(string condition)
        {
            if (Verdict == null || !Verdict.ManualAllowed) return;
            var pick = condition == "A" ? TourMode.A : condition == "B" ? TourMode.B : condition == "C" ? TourMode.C : TourMode.None;
            if (pick == TourMode.None || pick == ManualPick) return;
            ManualPick = pick;
            Confirming = false;
            Refresh();
        }

        /// <summary>「不同意」（"0"）/「同意」（"1"）。</summary>
        public void OnConsentClicked(string yes)
        {
            ExtraConsent = yes == "1";
            Refresh();
        }

        public void OnStartClicked()
        {
            if (Confirming && Time.unscaledTime >= confirmUntil) Confirming = false;
            Refresh();
            if (Verdict == null || !Verdict.CanStart) return;
            if (Verdict.NeedsConfirm && !Confirming)
            {
                Confirming = true;
                confirmUntil = Time.unscaledTime + StartGuard.ConfirmSeconds;
                Refresh();
                return;
            }
            var fields = StartGuard.StartFields(Verdict, ResearchAllocation.Load(), Server, Followup);
            Confirming = false;
            bool consent = ExtraConsent;
            ExtraConsent = false;
            if (ResearchFlow.Instance != null) ResearchFlow.Instance.StartSession(Selected, "P" + Code, new SessionOptions { ExtraConsent = consent }, fields);
        }

        /// <summary>「开始练习」：编号在分组表里就能练（条件按表、同意照选），不需要再点一次确认（练习不进正式数据）。</summary>
        public void OnPracticeClicked()
        {
            Refresh();
            if (Verdict == null || !Verdict.CanStart) return;
            Confirming = false;
            bool consent = ExtraConsent;
            ExtraConsent = false;
            if (ResearchFlow.Instance != null) ResearchFlow.Instance.StartPractice(Selected, "P" + Code, consent);
        }

        static bool IsDigits(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > MaxDigits) return false;
            foreach (char c in s) if (c < '0' || c > '9') return false;
            return true;
        }

        public void OnDemoClicked()
        {
            if (ResearchFlow.Instance != null) ResearchFlow.Instance.StartSession(TourMode.Demo, "");
        }

        void ScanSessions()
        {
            sessions = ResearchLog.SessionsByParticipant();
        }

        /// <summary>只读检查一次问答服务器：设置不全时直接记「未设置」，不联网；否则 GET healthz（不带 Key）。</summary>
        void CheckServer()
        {
            probeSerial++; // 还没回来的旧请求回来后丢弃
            if (ServerStatusForTests != null)
            {
                var t = ServerStatusForTests;
                Server = new QaServerStatus { State = t.State, Host = t.Host, Detail = t.Detail, CheckedAt = DateTime.Now };
                return;
            }
            QAServerConfig.Apply(false); // qa_config.json 改过（例如 adb push）就重新读
            var qa = controller != null ? controller : FindObjectOfType<QAPanelController>(true);
            string url = qa != null ? qa.qaApiUrl : "";
            string host = QAServerConfig.HostAndPort(url);
            string reason = qa != null ? StartGuard.UnsetReason(qa.protocol, url, qa.ApiKey) : StartGuard.UnsetReason(QAPanelController.QaProtocol.Ragflow, "", "");
            if (reason != null)
            {
                if (qa != null && qa.protocol == QAPanelController.QaProtocol.Deepseek) host = DeepseekHost;
                Server = new QaServerStatus { State = QaServerState.Unset, Host = host, Detail = reason, CheckedAt = DateTime.Now };
                return;
            }
            if (qa.protocol == QAPanelController.QaProtocol.Deepseek) // 叮东对话问答：问答直连 DeepSeek，查余额接口（带 Key，不调用大模型）
            {
                Server = new QaServerStatus { State = QaServerState.Checking, Host = DeepseekHost };
                if (isActiveAndEnabled) StartCoroutine(ProbeQaDeepseek(url, qa.ApiKey, probeSerial));
                return;
            }
            Server = new QaServerStatus { State = QaServerState.Checking, Host = host };
            if (isActiveAndEnabled) StartCoroutine(Probe(url, host, probeSerial));
        }

        const string DeepseekHost = "DeepSeek";

        IEnumerator ProbeQaDeepseek(string baseUrl, string key, int serial)
        {
            var request = UnityWebRequest.Get(DeepseekProtocol.BalanceUrl(baseUrl));
            request.timeout = StartGuard.ProbeTimeoutSeconds;
            request.SetRequestHeader("Authorization", "Bearer " + (key ?? "").Trim());
            inflight.Add(request);
            yield return request.SendWebRequest();
            if (!inflight.Remove(request)) yield break;
            QaServerStatus status = null;
            if (serial == probeSerial)
                status = StartGuard.ClassifyQaDeepseek(request.result, request.responseCode, request.downloadHandler != null ? request.downloadHandler.text : "", DeepseekHost);
            request.Dispose();
            if (status == null) yield break;
            Server = status;
            Debug.Log("[ResearchStart] 问答服务（DeepSeek）：" + status.LogValue + (status.Detail.Length > 0 ? "（" + status.Detail + "）" : ""));
            Refresh();
        }

        int followupSerial;

        /// <summary>只读检查「AR追问」助手：qa_config.json 里没有 followupChatId 或问答服务器设置不全时记「未设置」，不联网；否则 GET /api/v1/chats?id=（带 Key）。</summary>
        void CheckFollowup()
        {
            followupSerial++;
            if (FollowupStatusForTests != null)
            {
                Followup = new FollowupStatus { State = FollowupStatusForTests.State, Detail = FollowupStatusForTests.Detail };
                return;
            }
            if (FollowupClient.CurrentBackend == QAServerConfig.FollowupBackend.Deepseek) // DeepSeek 追问：查余额接口（带 Key，不调用大模型）
            {
                string key = FollowupClient.DeepseekKey;
                if (string.IsNullOrWhiteSpace(key))
                {
                    Followup = new FollowupStatus { State = FollowupState.NotSet, Detail = "qa_config.json 里没有 deepseekApiKey" };
                    return;
                }
                Followup = new FollowupStatus { State = FollowupState.Checking };
                if (isActiveAndEnabled) StartCoroutine(ProbeDeepseek(FollowupClient.DeepseekBaseUrl, key, followupSerial));
                return;
            }
            var qa = controller != null ? controller : FindObjectOfType<QAPanelController>(true);
            string chatId = QAServerConfig.Current != null ? QAServerConfig.Current.followupChatId : "";
            string url = qa != null ? qa.qaApiUrl : "";
            string unset = string.IsNullOrEmpty(chatId) ? "qa_config.json 里没有 followupChatId"
                : qa != null ? StartGuard.UnsetReason(qa.protocol, url, qa.ApiKey) : "没有问答设置";
            if (unset != null)
            {
                Followup = new FollowupStatus { State = FollowupState.NotSet, Detail = unset };
                return;
            }
            Followup = new FollowupStatus { State = FollowupState.Checking };
            if (isActiveAndEnabled) StartCoroutine(ProbeFollowup(url, chatId, qa.ApiKey, followupSerial));
        }

        IEnumerator ProbeDeepseek(string baseUrl, string key, int serial)
        {
            var request = UnityWebRequest.Get(DeepseekProtocol.BalanceUrl(baseUrl));
            request.timeout = StartGuard.ProbeTimeoutSeconds;
            request.SetRequestHeader("Authorization", "Bearer " + (key ?? "").Trim());
            inflight.Add(request);
            yield return request.SendWebRequest();
            if (!inflight.Remove(request)) yield break;
            FollowupStatus status = null;
            if (serial == followupSerial)
                status = StartGuard.ClassifyDeepseekBalance(request.result, request.responseCode, request.downloadHandler != null ? request.downloadHandler.text : "");
            request.Dispose();
            if (status == null) yield break;
            Followup = status;
            Debug.Log("[ResearchStart] 追问助手（DeepSeek）：" + status.LogValue);
            Refresh();
        }

        IEnumerator ProbeFollowup(string url, string chatId, string key, int serial)
        {
            var request = UnityWebRequest.Get(RagflowProtocol.ChatsUrl(url, chatId));
            request.timeout = StartGuard.ProbeTimeoutSeconds;
            request.SetRequestHeader("Authorization", "Bearer " + (key ?? "").Trim());
            inflight.Add(request);
            yield return request.SendWebRequest();
            if (!inflight.Remove(request)) yield break;
            FollowupStatus status = null;
            if (serial == followupSerial)
                status = StartGuard.ClassifyFollowup(request.result, request.responseCode, request.downloadHandler != null ? request.downloadHandler.text : "");
            request.Dispose();
            if (status == null) yield break;
            Followup = status;
            Debug.Log("[ResearchStart] 追问助手：" + status.LogValue);
            Refresh();
        }

        IEnumerator Probe(string url, string host, int serial)
        {
            var request = UnityWebRequest.Get(RagflowProtocol.HealthUrl(url));
            request.timeout = StartGuard.ProbeTimeoutSeconds;
            inflight.Add(request);
            yield return request.SendWebRequest();
            if (!inflight.Remove(request)) yield break; // 已在 OnDisable 里中止
            QaServerStatus status = null;
            if (serial == probeSerial)
                status = StartGuard.Classify(request.result, request.responseCode, request.error, request.downloadHandler != null ? request.downloadHandler.text : "", host);
            request.Dispose();
            if (status == null) yield break;
            Server = status;
            Debug.Log("[ResearchStart] 问答服务器 " + host + "：" + status.LogValue + (status.Detail.Length > 0 ? "（" + status.Detail + "）" : ""));
            Refresh();
        }

        void Refresh()
        {
            List<ResearchLog.PriorSession> prior;
            sessions.TryGetValue("P" + Code, out prior);
            var server = Server ?? new QaServerStatus();
            Verdict = StartGuard.Evaluate(Code, ResearchAllocation.Load(), prior, server, Followup ?? new FollowupStatus(), ManualPick);
            Selected = Verdict.Condition;
            if (!Verdict.CanStart || !Verdict.NeedsConfirm) Confirming = false;
            if (codeText != null) codeText.text = "P" + Code; // 字距在场景里加宽（ApplyResearchUI）
            StyleStart();
            bool manual = Verdict.ManualAllowed;
            ShowCondition(conditionAButton, Selected == TourMode.A, manual);
            ShowCondition(conditionBButton, Selected == TourMode.B, manual);
            ShowCondition(conditionCButton, Selected == TourMode.C, manual);
            ShowChoice(consentNoButton, !ExtraConsent);
            ShowChoice(consentYesButton, ExtraConsent);
            if (checkText != null)
            {
                checkText.text = Verdict.Message;
                if (theme != null) checkText.color = Verdict.Tone == StartGuard.Tone.Ok ? theme.successColor : Verdict.Tone == StartGuard.Tone.Info ? theme.secondaryTextColor : theme.errorColor;
            }
            if (serverText != null && theme != null)
                serverText.text = StartGuard.ServerLine(server, Hex(theme.successColor), Hex(theme.errorColor), Hex(theme.accentColor));
            if (statusText != null) statusText.text = StatusText();
        }

        /// <summary>「开始参观」：能不能点按判定；确认中换成红底「仍要开始（再点一次）」。</summary>
        void StyleStart()
        {
            if (practiceButton != null) practiceButton.interactable = Verdict != null && Verdict.CanStart;
            if (startButton == null) return;
            startButton.interactable = Verdict != null && Verdict.CanStart;
            var label = startButton.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = Confirming ? StartGuard.ConfirmLabel : StartGuard.StartLabel;
            if (theme == null) return;
            var colors = theme.primaryButton;
            if (Confirming)
                colors = new UITheme.ButtonColors
                {
                    normal = theme.errorColor,
                    hover = Color.Lerp(theme.errorColor, Color.white, 0.15f),
                    pressed = Color.Lerp(theme.errorColor, Color.black, 0.2f),
                    disabled = theme.primaryButton.disabled,
                    label = theme.onAccentTextColor,
                };
            startButton.colors = theme.MakeColorBlock(colors, startButton.colors);
            if (label != null) label.color = startButton.interactable ? colors.label : theme.secondaryTextColor;
        }

        /// <summary>
        /// 条件按钮：表内编号只用来显示、不能点，分组表带出的那个用主按钮配色（金色），其余用不可点的暗色；
        /// 手动选组的编号（choosable）三个都能点，选中的用主按钮配色，没选中的用次按钮配色（ShowChoice）。
        /// </summary>
        void ShowCondition(Button button, bool selected, bool choosable)
        {
            if (button == null) return;
            if (choosable) { ShowChoice(button, selected); return; }
            button.interactable = false;
            if (theme == null) return;
            var colors = selected ? theme.primaryButton : theme.secondaryButton;
            var block = theme.MakeColorBlock(colors, button.colors);
            block.disabledColor = selected ? colors.normal : theme.secondaryButton.disabled;
            button.colors = block;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.color = selected ? colors.label : theme.secondaryTextColor;
        }

        /// <summary>二选一的按钮（额外内容保存）：都能点，选中的用主按钮配色。</summary>
        void ShowChoice(Button button, bool selected)
        {
            if (button == null) return;
            button.interactable = true;
            if (theme == null) return;
            var colors = selected ? theme.primaryButton : theme.secondaryButton;
            button.colors = theme.MakeColorBlock(colors, button.colors);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.color = colors.label;
        }

        static string Hex(Color color)
        {
            return "#" + ColorUtility.ToHtmlStringRGB(color);
        }

        string StatusText()
        {
            var flow = ResearchFlow.Instance;
            return StatusLines(ResearchConfig.Load() == null, Followup, flow != null ? (IList<string>)flow.InterruptedParticipants : new string[0], ResearchLog.LastWriteError);
        }

        /// <summary>
        /// 开始页状态条的文字（上线前清理 2026-10-19：去掉话题草稿提示、「C 组生成追问用」和「本机已有 N 个会话」）：
        /// 追问助手状态，以及要研究人员处理的提醒（找不到研究配置、上次没正常结束、记录写入失败）。
        /// </summary>
        public static string StatusLines(bool configMissing, FollowupStatus followup, IList<string> interrupted, string writeError)
        {
            var lines = new List<string>();
            if (configMissing) lines.Add("找不到研究配置，不能开始实验");
            lines.Add((followup ?? new FollowupStatus()).Text);
            if (interrupted != null && interrupted.Count > 0)
                lines.Add("上次 " + string.Join("、", new List<string>(interrupted).ToArray()) + " 未正常结束，已记中断");
            if (!string.IsNullOrEmpty(writeError)) lines.Add("上次记录写入失败：" + writeError);
            return string.Join("\n", lines.ToArray());
        }
    }
}

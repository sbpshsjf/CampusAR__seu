using System;
using System.Collections;
using System.Text;
using SRTP.Tour;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

public class QAPanelController : MonoBehaviour
{
    [Header("UI")]
    public TMP_InputField questionInput;
    public TMP_Text answerText;

    [Header("后端地址")]
    public string qaApiUrl = "";

    [Header("可选：视频入口控制（提问时关闭视频）")]
    public PlayMediaEntry playMediaEntry;

    [Header("测试选项")]
    public bool useMockResponse = false;

    [Header("网络设置")]
    public int timeoutSeconds = 60;

    [Header("失败自动重试次数")]
    public int retryCount = 1;

    [Serializable]
    public class QaRequest
    {
        public string location_id;
        public string text;
    }

    [Serializable]
    public class QaDebug
    {
        public string request_id;
        public int latency_ms;
    }

    [Serializable]
    public class QaResponse
    {
        public string answer_text;
        public bool should_tts;
        public QaDebug debug;
    }

    // ---------------- 任务 11 新增（向后兼容）：原有字段、请求、自动重试、日志和 answerText 的写法都不变 ----------------

    /// <summary>useMockResponse 打开时模拟的结果。默认 Success，与原来的本地测试模式完全相同。</summary>
    public enum MockOutcome { Success, Failure, Timeout }

    /// <summary>问答请求的状态，给界面（SRTP.Tour.UI.QAPanelView）显示用。</summary>
    public enum QaState { Idle, Sending, Answered, Failed, Rejected }

    /// <summary>失败的类型。Auth、ServerError 是 RAGFlow 接入新增的：Key 不对 / 服务器明确返回错误，这两种不自动重试。</summary>
    public enum QaFailureKind { None, Network, Timeout, Http, EmptyResponse, ParseError, Auth, ServerError, Balance, RateLimit }

    [Header("测试选项（任务 11）：useMockResponse 打开时模拟哪种结果")]
    [Tooltip("Success：与原来的本地测试相同；Failure：0.3 s 后模拟连接失败；Timeout：等满 timeoutSeconds 后模拟超时。失败和超时同样会按 retryCount 自动重试")]
    public MockOutcome mockOutcome = MockOutcome.Success;

    /// <summary>当前状态。</summary>
    public QaState State { get; private set; }
    /// <summary>最近一次发送的问题。</summary>
    public string LastQuestion { get; private set; }
    /// <summary>最近一次成功收到的回答（与 answerText 显示的相同）。</summary>
    public string LastAnswer { get; private set; }
    /// <summary>Rejected 时的原因（与写进 answerText 的文字相同）。</summary>
    public string RejectReason { get; private set; }
    /// <summary>本次提问里最近一次失败的类型、HTTP 状态码和错误信息。</summary>
    public QaFailureKind LastFailureKind { get; private set; }
    public long LastHttpCode { get; private set; }
    public string LastError { get; private set; }
    /// <summary>当前（或最后一次）是第几次尝试，从 1 开始。</summary>
    public int Attempt { get; private set; }
    /// <summary>本次提问里最近一次失败的是第几次尝试；还没有失败过时为 0。</summary>
    public int LastFailedAttempt { get; private set; }
    /// <summary>一次提问最多尝试几次（1 + retryCount）。</summary>
    public int MaxAttempts { get { return Mathf.Max(0, retryCount) + 1; } }
    /// <summary>本次提问开始的时间（Time.realtimeSinceStartup）。</summary>
    public float RequestStartTime { get; private set; }

    /// <summary>状态变化时触发（每次尝试开始、每次失败、收到回答、全部重试失败、被拒绝）。订阅方抛出的异常被接住、只记日志。</summary>
    public static event Action<QAPanelController> StateChanged;

    // ---------------- RAGFlow 接入（2026-10-08，向后兼容）：旧接口的请求、解析、重试和 answerText 的写法都不变 ----------------

    /// <summary>后端接口。Legacy：原来的 POST qaApiUrl {location_id, text} → {answer_text}；Ragflow：RAGFlow 的 OpenAI 兼容接口。</summary>
    public enum QaProtocol { Legacy, Ragflow, Deepseek }

    [Header("RAGFlow 接入：接口和助手 ID（API Key 不在这里，只从 qa_config.json 读取）")]
    [Tooltip("Ragflow 时 qaApiUrl 填 RAGFlow 服务器地址，例如 http://192.0.2.12:9380（也可以填 OpenAI Base URL 或完整的 …/chat/completions）")]
    public QaProtocol protocol = QaProtocol.Legacy;
    [Tooltip("RAGFlow 聊天助手的 Chat ID")]
    public string ragflowChatId = "";

    /// <summary>RAGFlow API Key。只由 QAServerConfig 从 qa_config.json 读入；属性不序列化，不会存进场景、打进安装包。</summary>
    public string ApiKey { get; set; }
    /// <summary>最近一次 RAGFlow 回答的原文（带 [ID:n] 引用标记）。</summary>
    public string LastRawAnswer { get; private set; }
    /// <summary>最近一次 RAGFlow 回答的来源（按接口顺序）。界面不显示，只写日志。</summary>
    public RagflowProtocol.Source[] LastSources { get; private set; }

    /// <summary>真实请求还缺的设置（给用户看的说明）；齐全时返回 null。本地测试模式不需要这些设置。</summary>
    public string MissingSetting()
    {
        if (string.IsNullOrWhiteSpace(qaApiUrl)) return protocol == QaProtocol.Deepseek ? "还没有设置 DeepSeek 地址" : "还没有设置问答服务器地址";
        if (protocol == QaProtocol.Deepseek)
            return string.IsNullOrWhiteSpace(ApiKey) ? "还没有设置 DeepSeek API Key" : null; // 叮东对话问答（2026-10-25）
        if (protocol != QaProtocol.Ragflow) return null;
        if (string.IsNullOrWhiteSpace(ragflowChatId)) return "还没有设置 RAGFlow 助手 ID（chatId）";
        if (string.IsNullOrWhiteSpace(ApiKey)) return "还没有设置 RAGFlow API Key";
        return null;
    }

    /// <summary>重新发送最近一次的问题（界面上的「重试」按钮）。</summary>
    public void Retry()
    {
        if (string.IsNullOrEmpty(LastQuestion)) return;
        if (questionInput != null) questionInput.text = LastQuestion;
        SendQuestion();
    }

    private void SetState(QaState state)
    {
        State = state;
        var handler = StateChanged;
        if (handler == null) return;
        try { handler(this); }
        catch (Exception e) { Debug.LogException(e); }
    }

    private void Reject(string reason)
    {
        RejectReason = reason;
        SetState(QaState.Rejected);
    }

    private void RecordFailure(QaFailureKind kind, long httpCode, string error)
    {
        LastFailureKind = kind;
        LastHttpCode = httpCode;
        LastError = error;
        LastFailedAttempt = Attempt;
        SetState(State); // 仍在 Sending：界面据此提示"第 n 次失败，正在重试"
    }

    private static QaFailureKind Classify(UnityWebRequest request, float elapsed, int timeout)
    {
        if (request.result == UnityWebRequest.Result.ProtocolError) return QaFailureKind.Http;
        string error = request.error ?? "";
        if (error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 || error.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0)
            return QaFailureKind.Timeout;
        if (timeout > 0 && elapsed >= timeout - 0.5f) return QaFailureKind.Timeout;
        return QaFailureKind.Network;
    }

    /// <summary>本地测试模式下的失败：answerText 的格式与真实请求失败相同（原有的重试逻辑据此判断），日志用 Warning。</summary>
    private void MockFailure(string question, int attemptNumber, string locationId, QaFailureKind kind, string error)
    {
        Debug.LogWarning("[QA] （本地测试）模拟请求失败: " + error);
        if (answerText != null)
        {
            answerText.text =
                "请求失败\n" +
                "第 " + attemptNumber + " 次\n" +
                "HTTP: 0\n" +
                "Error: " + error + "\n" +
                "Question: " + question + "\n" +
                "Location: " + locationId + "\n" +
                "Response: ";
        }
        RecordFailure(kind, 0, error);
    }

public void SendQuestion()
    {
        GuideQuizFeedback.Pulse(
            questionInput != null
                ? questionInput.gameObject
                : answerText != null ? answerText.gameObject : null,
            true
        );
        GuideAvatarController.OnQaStarted();

        Debug.Log("[QA] ===== 发送问题按钮 =====");

        if (questionInput == null)
        {
            Debug.LogError("[QA] questionInput 没有绑定");
            if (answerText != null)
                answerText.text = "错误：QuestionInput 未绑定";
            Reject("错误：QuestionInput 未绑定");
            return;
        }

        string question = questionInput.text;

        Debug.Log("[QA] 用户问题: " + question);

        if (string.IsNullOrWhiteSpace(question))
        {
            if (answerText != null)
                answerText.text = "请输入问题后再发送";
            Reject("请输入问题后再发送");
            return;
        }

        LastQuestion = question;
        LastAnswer = null;
        LastFailureKind = QaFailureKind.None;
        LastHttpCode = 0;
        LastError = null;
        LastFailedAttempt = 0;
        Attempt = 0;
        RequestStartTime = Time.realtimeSinceStartup;
        RequestSerial++; // A/C 实验：给这次提问编号
        StartCoroutine(SendQaRequestWithRetry(question));
    }

    private IEnumerator SendQaRequestWithRetry(string question)
    {
        int attempt = 0;

        while (attempt <= retryCount)
        {
            yield return StartCoroutine(SendQaRequest(question, attempt + 1));

            // 如果成功写入了正常回答，就不再重试
            if (answerText != null &&
                !string.IsNullOrEmpty(answerText.text) &&
                !answerText.text.StartsWith("请求失败") &&
                !answerText.text.StartsWith("返回数据解析失败") &&
                !answerText.text.StartsWith("后端返回为空"))
            {
                yield break;
            }

            // RAGFlow 接入：Key 不对、服务器明确返回错误时重试没有意义，直接算失败（旧接口不会出现这两种）。
            if (LastFailureKind == QaFailureKind.Auth || LastFailureKind == QaFailureKind.ServerError || LastFailureKind == QaFailureKind.Balance)
                break;

            attempt++;

            if (attempt <= retryCount)
            {
                Debug.LogWarning("[QA] 第 " + attempt + " 次失败，准备重试...");
                yield return new WaitForSeconds(1f);
            }
        }

        // 任务 11：每一次都失败了。
        SetState(QaState.Failed);
    }

    private IEnumerator SendQaRequest(string question, int attemptNumber)
    {
        StopCurrentMedia();

        if (answerText != null)
            answerText.text = "思考中...（第 " + attemptNumber + " 次）";

        // 从当前识别到的 LandmarkNarration 中取得 locationId。
        // 该值会作为 location_id 发送给后端，用于检索对应地标的知识库。
        string locationId = AppContext.I != null
            ? AppContext.I.CurrentLocationId
            : "";

        if (string.IsNullOrWhiteSpace(locationId))
        {
            // 任务 D1（2026-10-10，用户要求）：RAGFlow 接口在没有识别到地标时也可以提问——问题里不带地标名，
            // 由助手在它挂的全部知识库（含 seu_global）里查找；旧接口要按 location_id 检索知识库，仍然拒绝。
            if (protocol == QaProtocol.Ragflow || protocol == QaProtocol.Deepseek)
            {
                Debug.Log("[QA] 当前未识别到地标：按全校问题提问（RAGFlow 助手的全部知识库，含 seu_global）。");
            }
            else
            {
                Debug.LogWarning("[QA] 当前未识别到地标，无法确定要检索的知识库。");

                if (answerText != null)
                    answerText.text = "请先识别一个校园地标，再进行提问。";

                Reject("请先识别一个校园地标，再进行提问。");
                yield break;
            }
        }

        // RAGFlow 接入：地址、助手 ID、Key 不全时不发请求，提示去「服务器」里看（本地测试模式不需要）。
        string missing = useMockResponse ? null : MissingSetting();
        if (missing != null)
        {
            Debug.LogWarning("[QA] " + missing + "（接口 " + protocol + "，配置来源：" + QAServerConfig.Describe(QAServerConfig.Current) + "）");
            if (answerText != null)
                answerText.text = missing;
            Reject(missing);
            yield break;
        }

        Attempt = attemptNumber;
        SetState(QaState.Sending);

        Debug.Log("[QA] 当前 locationId: " + locationId);
        Debug.Log("[QA] useMockResponse: " + useMockResponse);
        Debug.Log("[QA] 请求地址: " + qaApiUrl);
        Debug.Log("[QA] 尝试次数: " + attemptNumber);

        if (useMockResponse)
        {
            Debug.Log("[QA] 当前为本地测试模式，不请求后端");
            if (mockOutcome == MockOutcome.Timeout)
            {
                // 任务 11：等满超时时间（与真实请求一样不受 Time.timeScale 影响）再算失败。
                yield return new WaitForSecondsRealtime(Mathf.Max(0, timeoutSeconds));
                MockFailure(question, attemptNumber, locationId, QaFailureKind.Timeout, "Request timeout（本地测试：模拟超时）");
                yield break;
            }
            yield return new WaitForSeconds(0.3f);

            if (mockOutcome == MockOutcome.Failure)
            {
                MockFailure(question, attemptNumber, locationId, QaFailureKind.Network, "Cannot connect to destination host（本地测试：模拟连接失败）");
                yield break;
            }

            if (answerText != null)
            {
                answerText.text =
                    "【本地测试成功】\n" +
                    "问题：" + question + "\n" +
                    "地标：" + (string.IsNullOrEmpty(locationId) ? "(空)" : locationId);
            }
            LastAnswer =
                "【本地测试成功】\n" +
                "问题：" + question + "\n" +
                "地标：" + (string.IsNullOrEmpty(locationId) ? "(空)" : locationId);
            SetState(QaState.Answered);
            yield break;
        }

        if (protocol == QaProtocol.Ragflow)
        {
            yield return StartCoroutine(SendRagflowRequest(question, attemptNumber, locationId));
            yield break;
        }

        if (protocol == QaProtocol.Deepseek) // 叮东对话问答（2026-10-25）
        {
            yield return StartCoroutine(SendDeepseekRequest(question, attemptNumber, locationId));
            yield break;
        }

        QaRequest req = new QaRequest
        {
            location_id = locationId,
            text = question
        };

        string json = JsonUtility.ToJson(req);
        Debug.Log("[QA] 请求 JSON: " + json);

        byte[] bodyRaw = Encoding.UTF8.GetBytes(json);

        using (UnityWebRequest request = new UnityWebRequest(qaApiUrl, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = timeoutSeconds;
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");

            Debug.Log("[QA] 开始发送请求...");
            float sentAt = Time.realtimeSinceStartup;
            activeRequest = request; // A/C 实验：在途时可以取消
            yield return request.SendWebRequest();
            activeRequest = null; // A/C 实验
            Debug.Log("[QA] 请求已返回");

            byte[] responseBytes = request.downloadHandler != null ? request.downloadHandler.data : null;
            string responseText = responseBytes != null ? Encoding.UTF8.GetString(responseBytes) : "";

            Debug.Log("[QA] HTTP result: " + request.result);
            Debug.Log("[QA] HTTP code: " + request.responseCode);
            Debug.Log("[QA] 原始响应: " + responseText);

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("[QA] 请求失败: " + request.error);

                if (answerText != null)
                {
                    answerText.text =
                        "请求失败\n" +
                        "第 " + attemptNumber + " 次\n" +
                        "HTTP: " + request.responseCode + "\n" +
                        "Error: " + request.error + "\n" +
                        "Question: " + question + "\n" +
                        "Location: " + locationId + "\n" +
                        "Response: " + responseText;
                }

                RecordFailure(Classify(request, Time.realtimeSinceStartup - sentAt, timeoutSeconds), request.responseCode, request.error);
                yield break;
            }

            if (string.IsNullOrEmpty(responseText))
            {
                Debug.LogError("[QA] 后端返回为空");
                if (answerText != null)
                    answerText.text = "后端返回为空";
                RecordFailure(QaFailureKind.EmptyResponse, request.responseCode, "后端返回为空");
                yield break;
            }

            QaResponse resp = null;

            try
            {
                resp = JsonUtility.FromJson<QaResponse>(responseText);
            }
            catch (Exception e)
            {
                Debug.LogError("[QA] JSON 解析异常: " + e.Message);
            }

            if (resp == null)
            {
                if (answerText != null)
                    answerText.text = "返回数据解析失败\n原始内容: " + responseText;
                RecordFailure(QaFailureKind.ParseError, request.responseCode, "返回数据解析失败");
                yield break;
            }

            Debug.Log("[QA] answer_text: " + resp.answer_text);
            Debug.Log("[QA] should_tts: " + resp.should_tts);

            if (resp.debug != null)
            {
                Debug.Log("[QA] request_id: " + resp.debug.request_id);
                Debug.Log("[QA] latency_ms: " + resp.debug.latency_ms);
            }

            if (answerText != null)
                answerText.text = string.IsNullOrEmpty(resp.answer_text) ? "暂无回答" : resp.answer_text;
            LastAnswer = string.IsNullOrEmpty(resp.answer_text) ? "暂无回答" : resp.answer_text;
            SetState(QaState.Answered);
        }
    }

    /// <summary>
    /// RAGFlow 接入：向 RAGFlow 的 OpenAI 兼容接口提一次问（不流式），地标中文名拼进问题。
    /// 失败时 answerText 的写法、日志（每次失败 1 条 [QA] Error）、状态与旧接口相同；回答里的 [ID:n] 去掉后显示，来源只写日志。
    /// </summary>
    private IEnumerator SendRagflowRequest(string question, int attemptNumber, string locationId)
    {
        LastRawAnswer = null;
        LastSources = new RagflowProtocol.Source[0];
        string landmark = AppContext.I != null ? AppContext.I.CurrentLandmarkName : "";
        string url = RagflowProtocol.CompletionsUrl(qaApiUrl, ragflowChatId);
        string json = (RagflowBodyOverride != null ? RagflowBodyOverride(landmark, question) : null) ?? RagflowProtocol.RequestJson(RagflowProtocol.Question(landmark, question)); // A/B/C：研究层可换成带上下文的请求体
        Debug.Log("[QA] RAGFlow 请求地址: " + url);
        Debug.Log("[QA] RAGFlow 请求 JSON: " + json);
        Debug.Log("[QA] RAGFlow API Key: " + RagflowProtocol.Mask(ApiKey));

        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = timeoutSeconds;
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            request.SetRequestHeader("Authorization", "Bearer " + (ApiKey ?? "").Trim());

            float sentAt = Time.realtimeSinceStartup;
            activeRequest = request; // A/C 实验：在途时可以取消
            yield return request.SendWebRequest();
            activeRequest = null; // A/C 实验
            float elapsed = Time.realtimeSinceStartup - sentAt;

            byte[] responseBytes = request.downloadHandler != null ? request.downloadHandler.data : null;
            string responseText = responseBytes != null ? Encoding.UTF8.GetString(responseBytes) : "";
            Debug.Log("[QA] HTTP result: " + request.result + "，HTTP code: " + request.responseCode + "，用时 " + elapsed.ToString("0.0") + " s");
            Debug.Log("[QA] 原始响应: " + RagflowProtocol.Clip(responseText, 2000));

            var parsed = RagflowProtocol.Parse(responseText, request.responseCode);
            string serverMessage = parsed.message.Length > 0 ? "（code " + parsed.code + "：" + parsed.message + "）" : "";

            if (request.result != UnityWebRequest.Result.Success)
            {
                bool auth = parsed.outcome == RagflowProtocol.Outcome.Auth;
                string error = request.error + serverMessage;
                Debug.LogError("[QA] 请求失败: " + error + (auth ? "；RAGFlow API Key 不对或没有权限" : ""));
                WriteFailure(question, attemptNumber, locationId, request.responseCode, error, responseText);
                RecordFailure(auth ? QaFailureKind.Auth : Classify(request, elapsed, timeoutSeconds), request.responseCode, error);
                yield break;
            }

            switch (parsed.outcome)
            {
                case RagflowProtocol.Outcome.Answer:
                    LastRawAnswer = parsed.rawAnswer;
                    LastSources = parsed.sources;
                    string sources = RagflowProtocol.SourceNames(parsed.sources);
                    Debug.Log("[QA] RAGFlow 回答 " + parsed.answer.Length + " 字，引用 " + parsed.sources.Length + " 条" + (sources.Length > 0 ? "，来源：" + sources : "，没有来源"));
                    if (answerText != null)
                        answerText.text = parsed.answer;
                    LastAnswer = parsed.answer;
                    SetState(QaState.Answered);
                    break;
                case RagflowProtocol.Outcome.Auth:
                case RagflowProtocol.Outcome.ServerError:
                    {
                        bool auth = parsed.outcome == RagflowProtocol.Outcome.Auth;
                        string error = "RAGFlow 返回错误" + serverMessage;
                        Debug.LogError("[QA] 请求失败: " + error + (auth ? "；RAGFlow API Key 不对或没有权限" : ""));
                        WriteFailure(question, attemptNumber, locationId, request.responseCode, error, responseText);
                        RecordFailure(auth ? QaFailureKind.Auth : QaFailureKind.ServerError, request.responseCode, error);
                        break;
                    }
                case RagflowProtocol.Outcome.Empty:
                    Debug.LogError("[QA] 后端返回为空");
                    if (answerText != null)
                        answerText.text = "后端返回为空";
                    RecordFailure(QaFailureKind.EmptyResponse, request.responseCode, "后端返回为空");
                    break;
                default:
                    Debug.LogError("[QA] JSON 解析异常: 返回内容不是 RAGFlow 的回答格式");
                    if (answerText != null)
                        answerText.text = "返回数据解析失败\n原始内容: " + RagflowProtocol.Clip(responseText, 500);
                    RecordFailure(QaFailureKind.ParseError, request.responseCode, "返回数据解析失败");
                    break;
            }
        }
    }

    /// <summary>与旧接口失败时相同的 answerText 写法（自动重试据此判断）。</summary>
    private void WriteFailure(string question, int attemptNumber, string locationId, long httpCode, string error, string responseText)
    {
        if (answerText == null) return;
        answerText.text =
            "请求失败\n" +
            "第 " + attemptNumber + " 次\n" +
            "HTTP: " + httpCode + "\n" +
            "Error: " + error + "\n" +
            "Question: " + question + "\n" +
            "Location: " + locationId + "\n" +
            "Response: " + RagflowProtocol.Clip(responseText, 500);
    }

    private void StopCurrentMedia()
    {
        if (NarrationManager.Instance != null)
        {
            // A/C 实验（D01）：导览会话里暂停讲解（关掉问答后由续播提示条询问），不再清回开头；没有会话时照旧停止。
            if (PauseNarrationInsteadOfStop != null && PauseNarrationInsteadOfStop()) NarrationManager.Instance.Pause("qa_send");
            else NarrationManager.Instance.Stop();
        }

        if (playMediaEntry != null)
            playMediaEntry.CloseVideo();
    }

    // ---------------- A/C 实验（2026-10-16，计划任务 4）新增：请求编号、取消、复位（向后兼容；原有的请求、重试和 answerText 写法都不变） ----------------

    /// <summary>每次真正开始一次提问（SendQuestion 通过检查、启动请求协程）时加一。共享问答用它给请求编号。</summary>
    public int RequestSerial { get; private set; }

    /// <summary>返回 true 时 StopCurrentMedia 暂停讲解而不是停止（导览会话里由研究层设置，D01）；为 null 或返回 false 时照旧停止。</summary>
    public static Func<bool> PauseNarrationInsteadOfStop;

    /// <summary>A/B/C（2026-10-17）：RAGFlow 请求体的替代（参数：地标名、问题；返回 JSON，返回 null 时用原来的单轮写法）。研究层用它带上本站最近几轮对话。</summary>
    public static Func<string, string, string> RagflowBodyOverride;

    private UnityWebRequest activeRequest;

    /// <summary>取消在途的请求：停掉请求协程、中止并释放网络请求、清掉回答、回到 Idle。离开地点、停止、结束参观时调用。</summary>
    public void Cancel(string reason)
    {
        bool busy = State == QaState.Sending;
        StopAllCoroutines();
        if (activeRequest != null)
        {
            try { activeRequest.Abort(); } catch (Exception) { }
            try { activeRequest.Dispose(); } catch (Exception) { }
            activeRequest = null;
        }
        if (busy) Debug.Log("[QA] 取消请求（" + reason + "）");
        LastAnswer = null;
        SetState(QaState.Idle);
    }

    /// <summary>清掉回答、回到空闲（不碰在途请求）。</summary>
    public void ResetToIdle()
    {
        LastAnswer = null;
        SetState(QaState.Idle);
    }

    // ---------------- 叮东对话问答（2026-10-25）新增：DeepSeek 问答（向后兼容；原有的请求、重试和 answerText 写法都不变） ----------------

    /// <summary>研究层的 DeepSeek 请求（参数：地标名、问题、locationId；返回 null 时用单轮写法）。SharedQaService 用它带上本站最近几轮对话。</summary>
    public static Func<string, string, string, QaDeepseekProtocol.Request> DeepseekRequestOverride;

    /// <summary>最近一次 DeepSeek 回答的解析结果（依据、来源编号、是否截断、用量）；不是 DeepSeek 或还没回答时为 null。</summary>
    public QaDeepseekProtocol.Parsed LastDeepseek { get; private set; }

    /// <summary>
    /// 向 DeepSeek 提一次问（不流式）。结构照 SendRagflowRequest：失败时 answerText 的写法、每次失败 1 条 [QA] Error、状态相同；
    /// 日志只写地址、请求字数、片段数和提示词版本，不写请求体（含资料正文）和 Key。
    /// </summary>
    private IEnumerator SendDeepseekRequest(string question, int attemptNumber, string locationId)
    {
        LastRawAnswer = null;
        LastSources = new RagflowProtocol.Source[0];
        LastDeepseek = null;
        string landmark = AppContext.I != null ? AppContext.I.CurrentLandmarkName : "";
        var config = QAServerConfig.Current;
        string model = config != null && !string.IsNullOrEmpty(config.deepseekModel) ? config.deepseekModel : QAServerConfig.DefaultDeepseekModel;
        var built = (DeepseekRequestOverride != null ? DeepseekRequestOverride(landmark, question, locationId) : null) ?? QaDeepseekProtocol.Build(model, locationId, landmark, question, null);
        string url = SRTP.Tour.Research.DeepseekProtocol.CompletionsUrl(qaApiUrl);
        Debug.Log("[QA] DeepSeek 请求地址: " + url + "，请求 " + built.json.Length + " 字，片段 " + built.chunks.Length + " 个，提示词 " + QaDeepseekProtocol.PromptVersion);

        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(built.json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = timeoutSeconds;
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            request.SetRequestHeader("Authorization", "Bearer " + (ApiKey ?? "").Trim());

            float sentAt = Time.realtimeSinceStartup;
            activeRequest = request;
            yield return request.SendWebRequest();
            activeRequest = null;
            float elapsed = Time.realtimeSinceStartup - sentAt;

            byte[] responseBytes = request.downloadHandler != null ? request.downloadHandler.data : null;
            string responseText = responseBytes != null ? Encoding.UTF8.GetString(responseBytes) : "";
            Debug.Log("[QA] HTTP result: " + request.result + "，HTTP code: " + request.responseCode + "，用时 " + elapsed.ToString("0.0") + " s");

            if (request.result != UnityWebRequest.Result.Success)
            {
                string kind = SRTP.Tour.Research.DeepseekProtocol.ErrorFor(request.result, request.responseCode, request.error);
                string error = request.error + "（" + kind + "）";
                Debug.LogError("[QA] 请求失败: " + error);
                WriteFailure(question, attemptNumber, locationId, request.responseCode, error, RagflowProtocol.Clip(responseText, 300));
                RecordFailure(QaDeepseekProtocol.FailureKind(kind), request.responseCode, error);
                yield break;
            }

            var parsed = QaDeepseekProtocol.Parse(responseText, built.chunks.Length);
            switch (parsed.outcome)
            {
                case QaDeepseekProtocol.Outcome.Answer:
                    LastRawAnswer = parsed.answer;
                    LastSources = QaDeepseekProtocol.SourcesFor(parsed.sources, built.chunks);
                    LastDeepseek = parsed;
                    Debug.Log("[QA] DeepSeek 回答 " + parsed.answer.Length + " 字" + (parsed.trimmed ? "（已截断）" : "") + "，依据 " + parsed.basis + "，来源 " + parsed.sources.Length + " 条，用量 " + parsed.promptTokens + "/" + parsed.completionTokens + "（缓存命中 " + parsed.cacheHitTokens + "）");
                    if (answerText != null)
                        answerText.text = parsed.answer;
                    LastAnswer = parsed.answer;
                    SetState(QaState.Answered);
                    break;
                case QaDeepseekProtocol.Outcome.Empty:
                    Debug.LogError("[QA] 后端返回为空");
                    if (answerText != null)
                        answerText.text = "后端返回为空";
                    RecordFailure(QaFailureKind.EmptyResponse, request.responseCode, "后端返回为空");
                    break;
                default:
                    Debug.LogError("[QA] JSON 解析异常: 返回内容不是 DeepSeek 的回答格式");
                    if (answerText != null)
                        answerText.text = "返回数据解析失败\n原始内容: " + RagflowProtocol.Clip(responseText, 300);
                    RecordFailure(QaFailureKind.ParseError, request.responseCode, "返回数据解析失败");
                    break;
            }
        }
    }
}
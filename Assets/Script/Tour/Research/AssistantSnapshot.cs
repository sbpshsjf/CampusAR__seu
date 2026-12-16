using System;
using System.Collections;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// 会话开始时只读查询 RAGFlow 助手的配置（D02 ③，A/C 实验 2026-10-16）：GET /api/v1/chats?id=…（不调用大模型），
    /// 把 llm_id、系统提示词、相似度阈值、向量权重、top_n、top_k、知识库名、更新时间写进会话快照；绝不写 Key。
    /// 取不到（服务器不在线、Key 不对）时快照里记 {"status":"unavailable", …}，第一次问答成功返回后再试一次。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AssistantSnapshot : MonoBehaviour
    {
        public const int TimeoutSeconds = 5;

        [Serializable] sealed class PromptConfig { public string system; public string empty_response; public bool quote; }
        [Serializable]
        sealed class Chat
        {
            public string id, name, llm_id, update_date, rerank_id, language;
            public float similarity_threshold = -1f, vector_similarity_weight = -1f;
            public int top_n = -1, top_k = -1;
            public string[] kb_names;
            public PromptConfig prompt_config;
        }
        [Serializable] sealed class Page { public Chat[] chats; }
        [Serializable] sealed class Response { public int code = int.MinValue; public string message; public Page data; }

        public QAPanelController controller;

        /// <summary>回归检查：不联网（编辑器回归会开很多会话，不去打扰队友的服务器），快照里记 unavailable。</summary>
        public static bool OfflineForTests;

        /// <summary>最近一次写进快照的助手配置 JSON（回归检查用）。</summary>
        public string LastJson { get; private set; } = "";
        /// <summary>A/B/C：最近一次写进快照的追问助手配置 JSON。</summary>
        public string LastFollowupJson { get; private set; } = "";
        bool done;
        bool retryAfterAnswer;
        bool retried;

        void Awake()
        {
            if (controller == null) controller = FindObjectOfType<QAPanelController>(true);
        }

        void OnEnable()
        {
            ResearchSession.Started += OnSessionStarted;
            QAPanelController.StateChanged += OnQaStateChanged;
        }

        void OnDisable()
        {
            ResearchSession.Started -= OnSessionStarted;
            QAPanelController.StateChanged -= OnQaStateChanged;
        }

        void OnSessionStarted(ResearchSession session)
        {
            done = false;
            retryAfterAnswer = false;
            retried = false;
            LastJson = "";
            if (!ResearchSession.Logging) return;
            StartCoroutine(Fetch(session));
        }

        void OnQaStateChanged(QAPanelController source)
        {
            if (!retryAfterAnswer || done || source.State != QAPanelController.QaState.Answered || !ResearchSession.Logging) return;
            retryAfterAnswer = false;
            retried = true;
            StartCoroutine(Fetch(ResearchSession.Current));
        }

        IEnumerator Fetch(ResearchSession session)
        {
            if (session == null) yield break;
            QAServerConfig.Apply(false);
            string json;
            if (OfflineForTests)
            {
                json = Unavailable("offline_for_tests");
            }
            else if (controller == null || controller.protocol != QAPanelController.QaProtocol.Ragflow || string.IsNullOrWhiteSpace(controller.ApiKey) || string.IsNullOrWhiteSpace(controller.qaApiUrl))
            {
                json = Unavailable("no_ragflow_settings");
            }
            else
            {
                using (var request = UnityWebRequest.Get(RagflowProtocol.ChatsUrl(controller.qaApiUrl, controller.ragflowChatId)))
                {
                    request.timeout = TimeoutSeconds;
                    request.SetRequestHeader("Authorization", "Bearer " + controller.ApiKey.Trim());
                    yield return request.SendWebRequest();
                    if (session != ResearchSession.Current) yield break;
                    if (request.result != UnityWebRequest.Result.Success) json = Unavailable("http " + request.responseCode + " " + request.error);
                    else json = Describe(request.downloadHandler != null ? request.downloadHandler.text : "");
                }
            }
            // A/B/C（2026-10-17）：同样只读查一次「AR追问」助手（qa_config.json 的 followupChatId），写进快照的 followupAssistant。
            string followup;
            string followupId = QAServerConfig.Current != null ? QAServerConfig.Current.followupChatId : "";
            if (FollowupClient.CurrentBackend == QAServerConfig.FollowupBackend.Deepseek) followup = DescribeDeepseek(QAServerConfig.Current, FollowupKnowledge.Load()); // 不联网
            else if (OfflineForTests) followup = Unavailable("offline_for_tests");
            else if (string.IsNullOrEmpty(followupId)) followup = Unavailable("no_followup_chat");
            else if (controller == null || string.IsNullOrWhiteSpace(controller.ApiKey) || string.IsNullOrWhiteSpace(controller.qaApiUrl)) followup = Unavailable("no_ragflow_settings");
            else
            {
                using (var request = UnityWebRequest.Get(RagflowProtocol.ChatsUrl(controller.qaApiUrl, followupId)))
                {
                    request.timeout = TimeoutSeconds;
                    request.SetRequestHeader("Authorization", "Bearer " + controller.ApiKey.Trim());
                    yield return request.SendWebRequest();
                    if (session != ResearchSession.Current) yield break;
                    followup = request.result != UnityWebRequest.Result.Success ? Unavailable("http " + request.responseCode + " " + request.error)
                        : Describe(request.downloadHandler != null ? request.downloadHandler.text : "");
                }
            }
            ResearchLog.SetFollowupSnapshot(followup);
            LastFollowupJson = followup;
            LastJson = json;
            done = json.StartsWith("{\"status\":\"ok\"", StringComparison.Ordinal);
            retryAfterAnswer = !done && !retried && !OfflineForTests; // 只在第一次回答成功后再试一次
            ResearchLog.WriteSnapshot(session, json);
            ResearchLog.Write("assistant_config", "status", done ? "ok" : "unavailable");
        }

        /// <summary>DeepSeek 追问（2026-10-18）：快照里的 followupAssistant（后端、模型、地址、提示词与知识库版本；Key 只记是否设置）。</summary>
        public static string DescribeDeepseek(QAServerConfig.Result config, FollowupKnowledge kb)
        {
            bool keySet = config != null && !string.IsNullOrEmpty(config.deepseekApiKey);
            var sb = new StringBuilder(keySet ? "{\"status\":\"ok\"" : "{\"status\":\"unavailable\",\"error\":\"no_deepseek_key\"");
            Str(sb, "backend", "deepseek");
            Str(sb, "model", config != null ? config.deepseekModel : QAServerConfig.DefaultDeepseekModel);
            Str(sb, "baseUrl", config != null ? config.deepseekBaseUrl : QAServerConfig.DefaultDeepseekBaseUrl);
            Str(sb, "promptVersion", DeepseekProtocol.PromptVersion);
            Str(sb, "promptSha", DeepseekProtocol.PromptSha256);
            Str(sb, "kbVersion", kb != null ? kb.KbVersion : "");
            Str(sb, "kbSha", kb != null ? kb.Sha256 : "");
            sb.Append(",\"keySet\":").Append(keySet ? "true" : "false").Append('}');
            return sb.ToString();
        }

        static string Unavailable(string error)
        {
            return "{\"status\":\"unavailable\",\"error\":\"" + ResearchLog.Escape(error ?? "") + "\"}";
        }

        /// <summary>把 chats 接口的返回整理成快照里的 assistant 对象（只取需要的字段，不含 Key）。</summary>
        public static string Describe(string body)
        {
            Response response = null;
            try { response = JsonUtility.FromJson<Response>(body ?? ""); }
            catch (Exception) { }
            var chat = response != null && response.code == 0 && response.data != null && response.data.chats != null && response.data.chats.Length > 0 ? response.data.chats[0] : null;
            if (chat == null) return Unavailable("unexpected response");
            var sb = new StringBuilder("{\"status\":\"ok\"");
            Str(sb, "id", chat.id);
            Str(sb, "name", chat.name);
            Str(sb, "llm_id", chat.llm_id);
            Str(sb, "system_prompt", chat.prompt_config != null ? chat.prompt_config.system : "");
            sb.Append(",\"similarity_threshold\":").Append(chat.similarity_threshold.ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(",\"vector_similarity_weight\":").Append(chat.vector_similarity_weight.ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(",\"top_n\":").Append(chat.top_n);
            sb.Append(",\"top_k\":").Append(chat.top_k);
            Str(sb, "rerank_id", chat.rerank_id);
            Str(sb, "update_date", chat.update_date);
            sb.Append(",\"kb_names\":[");
            if (chat.kb_names != null)
                for (int i = 0; i < chat.kb_names.Length; i++)
                    sb.Append(i > 0 ? "," : "").Append('"').Append(ResearchLog.Escape(chat.kb_names[i] ?? "")).Append('"');
            sb.Append("]}");
            return sb.ToString();
        }

        static void Str(StringBuilder sb, string key, string value)
        {
            sb.Append(",\"").Append(key).Append("\":\"").Append(ResearchLog.Escape(value ?? "")).Append('"');
        }
    }
}

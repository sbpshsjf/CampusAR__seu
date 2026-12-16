using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace SRTP.Tour.Research
{
    /// <summary>追问助手一次请求的结果。Error：unset / network / timeout / bad_request / auth / balance / rate_limit / server_error / http_&lt;码&gt; / empty / bad_response（bad_request、balance、rate_limit 只有 DeepSeek 后端会有）。</summary>
    public sealed class FollowupResponse
    {
        public bool Ok;
        public string Error = "";
        public long Http;
        /// <summary>助手回答的原文（带 [ID:n] 等标记，交给 FollowupProtocol.TryParse）。</summary>
        public string Content = "";
        public RagflowProtocol.Source[] Sources = new RagflowProtocol.Source[0];
        public long Ms;
        // DeepSeek 追问（2026-10-18）
        /// <summary>deepseek / ragflow。</summary>
        public string Backend = "ragflow";
        public string Model = "";
        public string FinishReason = "";
        /// <summary>发给 DeepSeek 的本站片段数（Sources 就是这些片段，下标 i 对应编号 i+1）。</summary>
        public int SentChunks;
        public int PromptTokens, CacheHitTokens, CompletionTokens;
    }

    /// <summary>
    /// 调 RAGFlow「AR追问」助手（A/B/C 2026-10-17，方案 §6.3、§8.1）：POST {服务器}/api/v1/openai/{followupChatId}/chat/completions，
    /// 一条 user 消息、stream:false、extra_body.reference:true；地址和 Key 与问答相同（来自 QAPanelController），followupChatId 只来自 qa_config.json。
    /// 每次请求有编号，可以取消（取消后不回调）；超时由调用方给，不重试。挂在场景物体 TourResearch 上，只有 C 组用。
    /// DeepSeek 追问（2026-10-18，方案 §3、§5）：qa_config.json 的 followupBackend 默认 deepseek，此时头显直连
    /// POST {deepseekBaseUrl}/chat/completions（system = 提示词 + 本站知识库片段，user = 上面同一条消息，带 deepseekApiKey），
    /// 不再用问答的地址和 Key；没有 deepseekApiKey 时立刻回调 unset，不联网。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FollowupClient : MonoBehaviour
    {
        public QAPanelController controller;

        /// <summary>回归检查：替代 qa_config.json 的 followupChatId（null = 用配置；空串 = 当作没设置）。</summary>
        public static string ChatIdForTests;
        /// <summary>回归检查：替代 qa_config.json 的 followupBackend（null = 用配置）。</summary>
        public static QAServerConfig.FollowupBackend? BackendForTests;
        /// <summary>回归检查：替代 qa_config.json 的 deepseekApiKey（null = 用配置；空串 = 当作没设置）。</summary>
        public static string DeepseekKeyForTests;

        /// <summary>当前的追问后端：测试钩子 → qa_config.json → 默认 DeepSeek。</summary>
        public static QAServerConfig.FollowupBackend CurrentBackend
        {
            get
            {
                if (BackendForTests.HasValue) return BackendForTests.Value;
                var current = QAServerConfig.Current;
                return current != null ? current.followupBackend : QAServerConfig.FollowupBackend.Deepseek;
            }
        }

        public static string DeepseekKey
        {
            get
            {
                if (DeepseekKeyForTests != null) return DeepseekKeyForTests;
                var current = QAServerConfig.Current;
                return current != null ? current.deepseekApiKey ?? "" : "";
            }
        }

        public static string DeepseekModel
        {
            get
            {
                var current = QAServerConfig.Current;
                return current != null && !string.IsNullOrEmpty(current.deepseekModel) ? current.deepseekModel : QAServerConfig.DefaultDeepseekModel;
            }
        }

        public static string DeepseekBaseUrl
        {
            get
            {
                var current = QAServerConfig.Current;
                return current != null && !string.IsNullOrEmpty(current.deepseekBaseUrl) ? current.deepseekBaseUrl : QAServerConfig.DefaultDeepseekBaseUrl;
            }
        }

        public string ChatId
        {
            get
            {
                if (ChatIdForTests != null) return ChatIdForTests;
                var current = QAServerConfig.Current;
                return current != null ? current.followupChatId ?? "" : "";
            }
        }

        sealed class Pending
        {
            public int Id;
            public UnityWebRequest Request;
            public Coroutine Routine;
            public Action<int, FollowupResponse> Done;
            public bool Deepseek;
            public string Model = "";
            public IList<KbChunk> Chunks;
        }

        readonly Dictionary<int, Pending> pending = new Dictionary<int, Pending>();
        int nextId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ChatIdForTests = null;
            BackendForTests = null;
            DeepseekKeyForTests = null;
        }

        void Awake()
        {
            if (controller == null) controller = FindObjectOfType<QAPanelController>(true);
        }

        void OnDisable()
        {
            CancelAll();
        }

        /// <summary>同 Send(userMessage, "", timeoutSeconds, done)（RAGFlow 后端不需要地点；DeepSeek 后端没有地点时不带片段）。</summary>
        public int Send(string userMessage, float timeoutSeconds, Action<int, FollowupResponse> done)
        {
            return Send(userMessage, "", timeoutSeconds, done);
        }

        /// <summary>
        /// 发一次请求，返回编号。DeepSeek 后端带上 placeId 这一站的知识库片段；没有 deepseekApiKey 时立刻回调 unset，不联网。
        /// RAGFlow 后端：没有设置 followupChatId（或地址、Key）时立刻回调 unset，不联网。
        /// </summary>
        public int Send(string userMessage, string placeId, float timeoutSeconds, Action<int, FollowupResponse> done)
        {
            if (CurrentBackend == QAServerConfig.FollowupBackend.Deepseek) return SendDeepseek(userMessage, placeId, timeoutSeconds, done);
            int id = ++nextId;
            string chatId = ChatId;
            string server = controller != null ? controller.qaApiUrl : "";
            string key = controller != null ? controller.ApiKey : "";
            if (string.IsNullOrEmpty(chatId) || string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(key) || !isActiveAndEnabled)
            {
                Finish(done, id, new FollowupResponse { Error = "unset" });
                return id;
            }
            var request = new UnityWebRequest(RagflowProtocol.CompletionsUrl(server, chatId), "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(RagflowProtocol.RequestJson(userMessage ?? "")));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = Mathf.Max(1, Mathf.CeilToInt(timeoutSeconds));
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            request.SetRequestHeader("Authorization", "Bearer " + key.Trim());
            var p = new Pending { Id = id, Request = request, Done = done };
            pending[id] = p;
            p.Routine = StartCoroutine(Run(p));
            return id;
        }

        int SendDeepseek(string userMessage, string placeId, float timeoutSeconds, Action<int, FollowupResponse> done)
        {
            int id = ++nextId;
            string key = DeepseekKey;
            string model = DeepseekModel;
            if (string.IsNullOrWhiteSpace(key) || !isActiveAndEnabled)
            {
                Finish(done, id, new FollowupResponse { Error = "unset", Backend = "deepseek", Model = model });
                return id;
            }
            var kb = FollowupKnowledge.Load();
            IList<KbChunk> chunks = kb != null ? kb.ChunksOf(placeId ?? "") : new KbChunk[0];
            string body = DeepseekProtocol.RequestJson(model, DeepseekProtocol.SystemPrompt(chunks), userMessage ?? "");
            var request = new UnityWebRequest(DeepseekProtocol.CompletionsUrl(DeepseekBaseUrl), "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = Mathf.Max(1, Mathf.CeilToInt(timeoutSeconds));
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            request.SetRequestHeader("Authorization", "Bearer " + key.Trim());
            var p = new Pending { Id = id, Request = request, Done = done, Deepseek = true, Model = model, Chunks = chunks };
            pending[id] = p;
            p.Routine = StartCoroutine(RunDeepseek(p));
            return id;
        }

        IEnumerator RunDeepseek(Pending p)
        {
            float started = Time.realtimeSinceStartup;
            yield return p.Request.SendWebRequest();
            if (!pending.Remove(p.Id)) yield break; // 已取消
            var request = p.Request;
            var response = new FollowupResponse
            {
                Http = request.responseCode, Ms = (long)Math.Round((Time.realtimeSinceStartup - started) * 1000.0),
                Backend = "deepseek", Model = p.Model, SentChunks = p.Chunks != null ? p.Chunks.Count : 0,
            };
            if (request.result != UnityWebRequest.Result.Success)
                response.Error = DeepseekProtocol.ErrorFor(request.result, request.responseCode, request.error);
            else
            {
                var parsed = DeepseekProtocol.Parse(request.downloadHandler != null ? request.downloadHandler.text : "");
                response.FinishReason = parsed.finishReason;
                response.PromptTokens = parsed.promptTokens;
                response.CacheHitTokens = parsed.cacheHitTokens;
                response.CompletionTokens = parsed.completionTokens;
                if (parsed.outcome == DeepseekProtocol.Outcome.Answer)
                {
                    response.Ok = true;
                    response.Content = parsed.content;
                    response.Sources = DeepseekProtocol.AsSources(p.Chunks);
                }
                else response.Error = parsed.outcome == DeepseekProtocol.Outcome.Empty ? "empty" : "bad_response";
            }
            request.Dispose();
            Finish(p.Done, p.Id, response);
        }

        IEnumerator Run(Pending p)
        {
            float started = Time.realtimeSinceStartup;
            yield return p.Request.SendWebRequest();
            if (!pending.Remove(p.Id)) yield break; // 已取消
            var request = p.Request;
            var response = new FollowupResponse { Http = request.responseCode, Ms = (long)Math.Round((Time.realtimeSinceStartup - started) * 1000.0) };
            string body = request.downloadHandler != null ? request.downloadHandler.text : "";
            var parsed = RagflowProtocol.Parse(body, request.responseCode);
            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                string error = request.error ?? "";
                response.Error = error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 ? "timeout" : "network";
            }
            else if (parsed.outcome == RagflowProtocol.Outcome.Auth) response.Error = "auth";
            else if (request.result == UnityWebRequest.Result.ProtocolError) response.Error = "http_" + request.responseCode;
            else if (parsed.outcome == RagflowProtocol.Outcome.Answer)
            {
                response.Ok = true;
                response.Content = parsed.rawAnswer ?? "";
                response.Sources = parsed.sources ?? new RagflowProtocol.Source[0];
            }
            else if (parsed.outcome == RagflowProtocol.Outcome.ServerError) response.Error = "server_error";
            else if (parsed.outcome == RagflowProtocol.Outcome.Empty) response.Error = "empty";
            else response.Error = "bad_response";
            request.Dispose();
            Finish(p.Done, p.Id, response);
        }

        static void Finish(Action<int, FollowupResponse> done, int id, FollowupResponse response)
        {
            if (done == null) return;
            try { done(id, response); }
            catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>取消一个请求：中止网络请求，之后不回调。</summary>
        public void Cancel(int id)
        {
            Pending p;
            if (!pending.TryGetValue(id, out p)) return;
            pending.Remove(id);
            if (p.Routine != null) StopCoroutine(p.Routine);
            try { p.Request.Abort(); } catch (Exception) { }
            try { p.Request.Dispose(); } catch (Exception) { }
        }

        public void CancelAll()
        {
            foreach (int id in new List<int>(pending.Keys)) Cancel(id);
        }
    }
}

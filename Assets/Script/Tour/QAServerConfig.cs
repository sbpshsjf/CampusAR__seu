using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 任务 11：问答服务器地址可配置。
    ///
    /// 读取 Application.persistentDataPath/qa_config.json（头显上是 /storage/emulated/0/Android/data/&lt;包名&gt;/files/qa_config.json），
    /// 文件里写了哪几项就覆盖哪几项，没写的、不合法的保持场景里 QAPanelController 的默认值；没有这个文件时全部用场景默认值。
    /// 现场换 IP 只要改这个文件，不用重新打包：启动时读一次，之后每次打开问答面板时如果文件变了（新建、修改、删除）再读一次。
    ///
    /// 文件格式（每一项都可以省略）：
    /// { "qaApiUrl": "http://203.0.113.10:8000/api/qa", "timeoutSeconds": 60, "retryCount": 1 }
    ///
    /// RAGFlow 接入（2026-10-08）新增三项，同样可以省略：
    /// { "qaApiUrl": "http://192.0.2.12:9380", "protocol": "ragflow", "chatId": "5390…", "apiKey": "ragflow-…" }
    /// - protocol：ragflow（RAGFlow 的 OpenAI 兼容接口）或 legacy（原来的 /api/qa）；
    /// - apiKey：RAGFlow API Key。<b>只放在这个文件里</b>，不进场景、不进安装包；日志和界面只显示是否已设置。
    /// 头显上的「改地址」（QAServerEditor）也写这个文件：只改 qaApiUrl，其他项原样保留。
    ///
    /// DeepSeek 追问（2026-10-18）新增四项，同样可以省略（问答的项不受影响）：
    /// { "followupBackend": "deepseek", "deepseekModel": "deepseek-flash", "deepseekApiKey": "sk-…" }
    /// - followupBackend：C 组追问由谁生成，deepseek（默认，头显直连 DeepSeek）或 ragflow（原「AR追问」助手，followupChatId）；
    /// - deepseekApiKey：DeepSeek API Key，同样<b>只放在这个文件里</b>；deepseekBaseUrl 只给测试指向本机假服务器。
    ///
    /// 龙铃音色（2026-10-23）新增四项，同样可以省略：
    /// { "dashscopeApiKey": "sk-…", "ttsVoice": "longling_v3", "ttsModel": "cosyvoice-v3-flash" }
    /// - dashscopeApiKey：阿里云百炼 API Key，问答朗读用龙铃在线合成；同样<b>只放在这个文件里</b>。没写时只用离线女声；
    /// - ttsVoice / ttsModel：音色和模型，默认龙铃和 cosyvoice-v3-flash；dashscopeWsUrl 只给测试指向本机假服务（ws:// 或 wss://）。
    ///
    /// 叮东对话问答（2026-10-25）新增一项，同样可以省略：
    /// { "qaBackend": "deepseek" }
    /// - qaBackend：自由问答由谁回答，deepseek（默认，没写也是；头显直连 DeepSeek，用上面的 deepseekApiKey / deepseekModel / deepseekBaseUrl）
    ///   或 ragflow（原来的 RAGFlow，qaApiUrl / chatId / apiKey）。DeepSeek 时超时默认 15 s（文件里写了 timeoutSeconds 就用文件的）。
    /// - 编辑器里 DeepSeek 问答只对本机地址（127.0.0.1 / localhost，回归的假服务器）带 Key，电脑上录了真 Key 也不会在回归里花钱。
    /// </summary>
    public static class QAServerConfig
    {
        public const string FileName = "qa_config.json";
        public const int MinTimeout = 3, MaxTimeout = 300;
        public const int MinRetry = 0, MaxRetry = 3;
        public const string DefaultDeepseekBaseUrl = "https://api.deepseek.com";
        public const string DefaultDeepseekModel = "deepseek-flash";

        /// <summary>DeepSeek 追问：C 组追问由谁生成。</summary>
        public enum FollowupBackend { Deepseek, Ragflow }

        /// <summary>叮东对话问答：自由问答由谁回答。</summary>
        public enum QaBackend { Deepseek, Ragflow }

        /// <summary>编辑器里手动试真 DeepSeek 问答时设为 true（默认 false：编辑器里只对本机地址带 Key）。</summary>
        public static bool AllowRealDeepseekInEditor;

        [Serializable]
        public sealed class FileData
        {
            public string qaApiUrl = null;
            public int timeoutSeconds = -1;
            public int retryCount = -1;
            // RAGFlow 接入
            public string protocol = null;
            public string chatId = null;
            public string apiKey = null;
            /// <summary>A/B/C（2026-10-17）：「AR追问」助手的 ID（C 组生成追问用）。</summary>
            public string followupChatId = null;
            /// <summary>叮东对话问答（2026-10-25）：deepseek / ragflow。</summary>
            public string qaBackend = null;
            // DeepSeek 追问（2026-10-18）
            public string followupBackend = null;
            public string deepseekApiKey = null;
            public string deepseekModel = null;
            public string deepseekBaseUrl = null;
            // 龙铃音色（2026-10-23）
            public string dashscopeApiKey = null;
            public string ttsVoice = null;
            public string ttsModel = null;
            public string dashscopeWsUrl = null;
            // 地标自动识别（2026-10-22）。JsonUtility 没有可空类型：是否写了这两项由 Present 按原文判断。
            public bool recognitionEnabled = true;
            public float outlineDistance = 0f;
            public bool recognitionAcceptScreens = false;
        }

        public enum Source { SceneDefault, File, FileInvalid }

        /// <summary>一次读取的结果。</summary>
        public sealed class Result
        {
            public string url;
            public int timeoutSeconds;
            public int retryCount;
            public Source source;
            public string path;
            // RAGFlow 接入
            public QAPanelController.QaProtocol protocol;
            public string chatId = "";
            public string apiKey = "";
            /// <summary>A/B/C：「AR追问」助手的 ID；没有设置时为空串（C 组不会出现 AI 追问）。</summary>
            public string followupChatId = "";
            /// <summary>叮东对话问答：没写时是 DeepSeek。</summary>
            public QaBackend qaBackend = QaBackend.Deepseek;
            // DeepSeek 追问：没写时后端是 DeepSeek、没有 Key（C 组追问记 unset，不联网）
            public FollowupBackend followupBackend = FollowupBackend.Deepseek;
            public string deepseekApiKey = "";
            public string deepseekModel = DefaultDeepseekModel;
            public string deepseekBaseUrl = DefaultDeepseekBaseUrl;
            // 龙铃音色：没写 Key 时只用离线女声
            public string dashscopeApiKey = "";
            public string ttsVoice = CosyVoiceProtocol.DefaultVoice;
            public string ttsModel = CosyVoiceProtocol.DefaultModel;
            public string dashscopeWsUrl = CosyVoiceProtocol.DefaultUrl;
            // 地标自动识别（2026-10-22）：没写时识别开启、描边距离按建筑宽度估计（0）
            public bool recognitionEnabled = true;
            public float outlineDistance = 0f;
            /// <summary>仅室内验收用（2026-10-22）：true 时识别提示词允许屏幕、照片上的地标；正式实验必须关闭。</summary>
            public bool recognitionAcceptScreens = false;
            /// <summary>文件里被忽略的项（写法不对或超出范围）。</summary>
            public readonly List<string> problems = new List<string>();
            /// <summary>文件里生效的项，例如 "qaApiUrl"。</summary>
            public readonly List<string> applied = new List<string>();
        }

        /// <summary>测试用：改读这个路径（null 表示用 persistentDataPath）。</summary>
        public static string PathOverride;

        public static string FilePath
        {
            get { return !string.IsNullOrEmpty(PathOverride) ? PathOverride : Path.Combine(Application.persistentDataPath, FileName); }
        }

        /// <summary>最近一次应用到场景的结果；还没应用过时为 null。</summary>
        public static Result Current { get; private set; }

        // 场景里的默认值：第一次应用前记下来，文件删除后据此恢复。API Key 不在场景里，默认为空。
        sealed class Defaults { public string url; public int timeout; public int retry; public QAPanelController.QaProtocol protocol; public string chatId; }
        static readonly Dictionary<QAPanelController, Defaults> SceneDefaults = new Dictionary<QAPanelController, Defaults>();
        static string loadedStamp;

        static readonly Regex ChatIdPattern = new Regex("^[A-Za-z0-9_-]{1,64}$");
        static readonly Regex ModelPattern = new Regex("^[A-Za-z0-9._-]{1,64}$");
        static readonly Regex NumberValue = new Regex(@"^-?[0-9]+(\.[0-9]+)?([eE][-+]?[0-9]+)?$");

        /// <summary>原文里这一项的值（去掉首尾空白，到逗号或右花括号为止）；没写这一项时返回 null。</summary>
        static string RawValue(string json, string field)
        {
            var m = Regex.Match(json, "\"" + field + @"""\s*:\s*([^,}]*)");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        /// <summary>Key 的写法：去掉首尾空白后 1～256 个字符，不含空白和引号。合格返回去掉空白后的 Key，否则返回 null。</summary>
        static string CleanKey(string raw)
        {
            string key = (raw ?? "").Trim();
            return key.Length > 0 && key.Length <= 256 && !Regex.IsMatch(key, "[\\s\"]") ? key : null;
        }

        static bool IsWebSocketUrl(string url)
        {
            Uri uri;
            return Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out uri) && (uri.Scheme == "ws" || uri.Scheme == "wss") && !string.IsNullOrEmpty(uri.Host);
        }

        static bool IsHttpUrl(string url)
        {
            Uri uri;
            return Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && !string.IsNullOrEmpty(uri.Host);
        }

        /// <summary>
        /// 纯函数：用场景默认值和文件内容（null 表示没有文件）算出最终配置。不读文件、不改场景，回归测试直接调用。
        /// （任务 11 的写法：接口按旧接口、没有助手 ID。）
        /// </summary>
        public static Result Resolve(string defaultUrl, int defaultTimeout, int defaultRetry, string json, string path = null)
        {
            return Resolve(defaultUrl, defaultTimeout, defaultRetry, QAPanelController.QaProtocol.Legacy, "", json, path);
        }

        /// <summary>RAGFlow 接入：同上，另外处理 protocol、chatId、apiKey 三项。</summary>
        public static Result Resolve(string defaultUrl, int defaultTimeout, int defaultRetry, QAPanelController.QaProtocol defaultProtocol, string defaultChatId, string json, string path = null)
        {
            var result = new Result
            {
                url = defaultUrl, timeoutSeconds = defaultTimeout, retryCount = defaultRetry, source = Source.SceneDefault, path = path,
                protocol = defaultProtocol, chatId = defaultChatId ?? "", apiKey = "",
            };
            if (json == null) return result;

            var data = new FileData();
            try
            {
                if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("文件是空的");
                JsonUtility.FromJsonOverwrite(json, data);
            }
            catch (Exception e)
            {
                result.source = Source.FileInvalid;
                result.problems.Add("不是合法的 JSON（" + e.Message + "）");
                return result;
            }

            if (data.qaApiUrl != null)
            {
                string url = data.qaApiUrl.Trim();
                Uri uri;
                if (Uri.TryCreate(url, UriKind.Absolute, out uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && !string.IsNullOrEmpty(uri.Host))
                {
                    result.url = url;
                    result.applied.Add("qaApiUrl");
                }
                else result.problems.Add("qaApiUrl 不是 http:// 或 https:// 开头的完整地址：" + data.qaApiUrl);
            }
            if (data.timeoutSeconds != -1)
            {
                if (data.timeoutSeconds >= MinTimeout && data.timeoutSeconds <= MaxTimeout)
                {
                    result.timeoutSeconds = data.timeoutSeconds;
                    result.applied.Add("timeoutSeconds");
                }
                else result.problems.Add("timeoutSeconds 应在 " + MinTimeout + "～" + MaxTimeout + " 之间：" + data.timeoutSeconds);
            }
            if (data.retryCount != -1)
            {
                if (data.retryCount >= MinRetry && data.retryCount <= MaxRetry)
                {
                    result.retryCount = data.retryCount;
                    result.applied.Add("retryCount");
                }
                else result.problems.Add("retryCount 应在 " + MinRetry + "～" + MaxRetry + " 之间：" + data.retryCount);
            }
            if (data.protocol != null)
            {
                string protocol = data.protocol.Trim().ToLowerInvariant();
                if (protocol == "ragflow") { result.protocol = QAPanelController.QaProtocol.Ragflow; result.applied.Add("protocol"); }
                else if (protocol == "legacy") { result.protocol = QAPanelController.QaProtocol.Legacy; result.applied.Add("protocol"); }
                else result.problems.Add("protocol 应为 ragflow 或 legacy：" + data.protocol);
            }
            if (data.chatId != null)
            {
                string chatId = data.chatId.Trim();
                if (ChatIdPattern.IsMatch(chatId)) { result.chatId = chatId; result.applied.Add("chatId"); }
                else result.problems.Add("chatId 只能由字母、数字、- 和 _ 组成：" + data.chatId);
            }
            if (data.followupChatId != null)
            {
                string id = data.followupChatId.Trim();
                if (ChatIdPattern.IsMatch(id)) { result.followupChatId = id; result.applied.Add("followupChatId"); }
                else result.problems.Add("followupChatId 只能由字母、数字、- 和 _ 组成：" + data.followupChatId);
            }
            if (data.apiKey != null)
            {
                // 问题说明里不写 Key 本身。
                string key = CleanKey(data.apiKey);
                if (key != null) { result.apiKey = key; result.applied.Add("apiKey"); }
                else result.problems.Add("apiKey 为空或含有空格、引号（已忽略）");
            }
            if (data.qaBackend != null)
            {
                string backend = data.qaBackend.Trim().ToLowerInvariant();
                if (backend == "deepseek") { result.qaBackend = QaBackend.Deepseek; result.applied.Add("qaBackend"); }
                else if (backend == "ragflow") { result.qaBackend = QaBackend.Ragflow; result.applied.Add("qaBackend"); }
                else result.problems.Add("qaBackend 应为 deepseek 或 ragflow：" + data.qaBackend);
            }
            if (data.followupBackend != null)
            {
                string backend = data.followupBackend.Trim().ToLowerInvariant();
                if (backend == "deepseek") { result.followupBackend = FollowupBackend.Deepseek; result.applied.Add("followupBackend"); }
                else if (backend == "ragflow") { result.followupBackend = FollowupBackend.Ragflow; result.applied.Add("followupBackend"); }
                else result.problems.Add("followupBackend 应为 deepseek 或 ragflow：" + data.followupBackend);
            }
            if (data.deepseekApiKey != null)
            {
                string key = CleanKey(data.deepseekApiKey);
                if (key != null) { result.deepseekApiKey = key; result.applied.Add("deepseekApiKey"); }
                else result.problems.Add("deepseekApiKey 为空或含有空格、引号（已忽略）");
            }
            if (data.deepseekModel != null)
            {
                // 终审 2：DeepSeek 的模型名都以 deepseek 开头；Key（sk-…）误贴进模型框时拒收，说明里不带原值（否则会进日志）
                string model = data.deepseekModel.Trim();
                if (ModelPattern.IsMatch(model) && model.StartsWith("deepseek", StringComparison.OrdinalIgnoreCase)) { result.deepseekModel = model; result.applied.Add("deepseekModel"); }
                else result.problems.Add("deepseekModel 应以 deepseek 开头，只含字母、数字、.、- 和 _（已忽略，不显示原值）");
            }
            if (data.deepseekBaseUrl != null)
            {
                if (IsHttpUrl(data.deepseekBaseUrl)) { result.deepseekBaseUrl = data.deepseekBaseUrl.Trim(); result.applied.Add("deepseekBaseUrl"); }
                else result.problems.Add("deepseekBaseUrl 不是 http:// 或 https:// 开头的完整地址：" + data.deepseekBaseUrl);
            }
            if (data.dashscopeApiKey != null)
            {
                string key = CleanKey(data.dashscopeApiKey);
                if (key != null) { result.dashscopeApiKey = key; result.applied.Add("dashscopeApiKey"); }
                else result.problems.Add("dashscopeApiKey 为空或含有空格、引号（已忽略）");
            }
            if (data.ttsVoice != null)
            {
                // 说明里不带原值：Key 误贴进来时不能进日志
                string voice = data.ttsVoice.Trim();
                if (ModelPattern.IsMatch(voice)) { result.ttsVoice = voice; result.applied.Add("ttsVoice"); }
                else result.problems.Add("ttsVoice 只含字母、数字、.、- 和 _，最多 64 个字符（已忽略，不显示原值）");
            }
            if (data.ttsModel != null)
            {
                string model = data.ttsModel.Trim();
                if (ModelPattern.IsMatch(model)) { result.ttsModel = model; result.applied.Add("ttsModel"); }
                else result.problems.Add("ttsModel 只含字母、数字、.、- 和 _，最多 64 个字符（已忽略，不显示原值）");
            }
            if (data.dashscopeWsUrl != null)
            {
                if (IsWebSocketUrl(data.dashscopeWsUrl)) { result.dashscopeWsUrl = data.dashscopeWsUrl.Trim(); result.applied.Add("dashscopeWsUrl"); }
                else result.problems.Add("dashscopeWsUrl 不是 ws:// 或 wss:// 开头的完整地址（已忽略，不显示原值）"); // 终审：Key 误贴进来时不能进日志
            }
            string enabledRaw = RawValue(json, "recognitionEnabled");
            if (enabledRaw != null)
            {
                if (enabledRaw == "true" || enabledRaw == "false") { result.recognitionEnabled = data.recognitionEnabled; result.applied.Add("recognitionEnabled"); }
                else result.problems.Add("recognitionEnabled 应为 true 或 false：" + enabledRaw);
            }
            string distanceRaw = RawValue(json, "outlineDistance");
            if (distanceRaw != null)
            {
                if (NumberValue.IsMatch(distanceRaw) && data.outlineDistance >= 0f && !float.IsInfinity(data.outlineDistance)) { result.outlineDistance = data.outlineDistance; result.applied.Add("outlineDistance"); }
                else result.problems.Add("outlineDistance 应为不小于 0 的数（米），0 表示按建筑宽度估计：" + distanceRaw);
            }
            string screensRaw = RawValue(json, "recognitionAcceptScreens");
            if (screensRaw != null)
            {
                if (screensRaw == "true" || screensRaw == "false") { result.recognitionAcceptScreens = data.recognitionAcceptScreens; result.applied.Add("recognitionAcceptScreens"); }
                else result.problems.Add("recognitionAcceptScreens 应为 true 或 false（仅室内验收用）：" + screensRaw);
            }
            result.source = result.applied.Count > 0 ? Source.File : Source.FileInvalid;
            return result;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void ApplyOnStartup()
        {
            SceneDefaults.Clear();
            loadedStamp = null;
            Current = null;
            Apply(true);
        }

        /// <summary>文件变了（新建、修改、删除）才重新读取并应用；force 时总是读取。返回本次是否重新应用了。</summary>
        public static bool Apply(bool force)
        {
            string path = FilePath;
            string stamp = Stamp(path);
            if (!force && Current != null && stamp == loadedStamp) return false;
            loadedStamp = stamp;

            string json = null;
            if (File.Exists(path))
            {
                try { json = File.ReadAllText(path); }
                catch (Exception e) { json = ""; Debug.LogWarning("[QAConfig] 读取 " + path + " 失败：" + e.Message); }
            }

            Result last = null;
            foreach (var controller in UnityEngine.Object.FindObjectsOfType<QAPanelController>(true))
            {
                Defaults defaults;
                if (!SceneDefaults.TryGetValue(controller, out defaults))
                {
                    defaults = new Defaults { url = controller.qaApiUrl, timeout = controller.timeoutSeconds, retry = controller.retryCount, protocol = controller.protocol, chatId = controller.ragflowChatId };
                    SceneDefaults[controller] = defaults;
                }
                var result = Resolve(defaults.url, defaults.timeout, defaults.retry, defaults.protocol, defaults.chatId, json, path);
                controller.qaApiUrl = result.url;
                controller.timeoutSeconds = result.timeoutSeconds;
                controller.retryCount = result.retryCount;
                controller.protocol = result.protocol;
                controller.ragflowChatId = result.chatId;
                controller.ApiKey = result.apiKey;
                if (result.qaBackend == QaBackend.Deepseek) // 叮东对话问答：问答直连 DeepSeek（RAGFlow 几项照样读入，切回时用）
                {
                    controller.protocol = QAPanelController.QaProtocol.Deepseek;
                    controller.qaApiUrl = result.deepseekBaseUrl;
                    controller.ApiKey = DeepseekKeyFor(result.deepseekBaseUrl, result.deepseekApiKey);
                    controller.timeoutSeconds = result.applied.Contains("timeoutSeconds") ? result.timeoutSeconds : QaDeepseekProtocol.DefaultTimeoutSeconds;
                    controller.retryCount = result.applied.Contains("retryCount") ? result.retryCount : QaDeepseekProtocol.DefaultRetryCount;
                }
                last = result;
            }
            if (last == null) last = Resolve("", 0, 0, QAPanelController.QaProtocol.Legacy, "", json, path);
            Current = last;

            string summary = "[QAConfig] 问答后端 " + (last.qaBackend == QaBackend.Deepseek ? "DeepSeek" : "RAGFlow") + "；问答服务器 " + last.url + "，接口 " + DescribeProtocol(last) + "，超时 " + last.timeoutSeconds + " s，重试 " + last.retryCount + " 次；来源：" + Describe(last) + "；追问 " + DescribeFollowup(last) + "；朗读 " + DescribeTts(last);
            if (last.problems.Count > 0) Debug.LogWarning(summary + "；忽略：" + string.Join("；", last.problems.ToArray()));
            else Debug.Log(summary);
            return true;
        }

        /// <summary>编辑器里只对本机地址带 DeepSeek Key（回归用假服务器）；头显上原样返回。</summary>
        static string DeepseekKeyFor(string baseUrl, string key)
        {
            if (!Application.isEditor || AllowRealDeepseekInEditor || string.IsNullOrEmpty(key)) return key;
            Uri uri;
            bool local = Uri.TryCreate((baseUrl ?? "").Trim(), UriKind.Absolute, out uri) && (uri.IsLoopback || uri.Host == "localhost");
            if (!local) Debug.Log("[QAConfig] 编辑器里不用真 DeepSeek 回答问题（只对本机测试地址带 Key）");
            return local ? key : "";
        }

        /// <summary>第一次应用配置前记下的场景默认值（回归检查用）；还没应用过时返回 false。</summary>
        public static bool TryGetSceneDefaults(QAPanelController controller, out string url, out int timeoutSeconds, out int retryCount)
        {
            Defaults defaults = null;
            bool found = controller != null && SceneDefaults.TryGetValue(controller, out defaults);
            url = found ? defaults.url : null;
            timeoutSeconds = found ? defaults.timeout : 0;
            retryCount = found ? defaults.retry : 0;
            return found;
        }

        /// <summary>RAGFlow 接入：同上，另外给出场景里的接口和助手 ID。</summary>
        public static bool TryGetSceneDefaults(QAPanelController controller, out string url, out int timeoutSeconds, out int retryCount, out QAPanelController.QaProtocol protocol, out string chatId)
        {
            Defaults defaults = null;
            bool found = controller != null && SceneDefaults.TryGetValue(controller, out defaults);
            url = found ? defaults.url : null;
            timeoutSeconds = found ? defaults.timeout : 0;
            retryCount = found ? defaults.retry : 0;
            protocol = found ? defaults.protocol : QAPanelController.QaProtocol.Legacy;
            chatId = found ? defaults.chatId : null;
            return found;
        }

        /// <summary>来源的中文说明（界面和日志共用）。</summary>
        public static string Describe(Result result)
        {
            if (result == null) return "未读取";
            switch (result.source)
            {
                case Source.File: return FileName + (result.problems.Count > 0 ? "（部分项不合法，已忽略）" : "");
                case Source.FileInvalid: return "场景默认值（" + FileName + " 写法不对，已忽略）";
                default: return "场景默认值（没有找到 " + FileName + "）";
            }
        }

        /// <summary>接口的中文说明（界面和日志共用）。不含 Key 本身，只说是否已设置。</summary>
        public static string DescribeProtocol(Result result)
        {
            if (result == null) return "未读取";
            if (result.qaBackend == QaBackend.Deepseek) return "DeepSeek（" + result.deepseekModel + "，Key " + (string.IsNullOrEmpty(result.deepseekApiKey) ? "未设置" : "已设置") + "）";
            return DescribeProtocol(result.protocol, result.chatId, result.apiKey);
        }

        public static string DescribeProtocol(QAPanelController.QaProtocol protocol, string chatId, string apiKey)
        {
            if (protocol == QAPanelController.QaProtocol.Deepseek) return "DeepSeek（Key " + (string.IsNullOrEmpty(apiKey) ? "未设置" : "已设置") + "）";
            if (protocol != QAPanelController.QaProtocol.Ragflow) return "旧接口（/api/qa）";
            // 界面上一行放得下：助手 ID 只显示前 4 位（Full 字体没有省略号，用 ...）。
            chatId = chatId ?? "";
            string id = chatId.Length > 6 ? chatId.Substring(0, 4) + "..." : chatId.Length > 0 ? chatId : "未设置";
            return "RAGFlow（助手 " + id + "，Key " + (string.IsNullOrEmpty(apiKey) ? "未设置" : "已设置") + "）";
        }

        /// <summary>DeepSeek 追问：追问后端的中文说明（界面和日志共用）。不含 Key 本身，只说是否已设置。</summary>
        public static string DescribeFollowup(Result result)
        {
            if (result == null) return "未读取";
            if (result.followupBackend == FollowupBackend.Ragflow)
            {
                string chatId = result.followupChatId ?? "";
                string id = chatId.Length > 6 ? chatId.Substring(0, 4) + "..." : chatId.Length > 0 ? chatId : "未设置";
                return "RAGFlow「AR追问」（助手 " + id + "）";
            }
            return "DeepSeek（" + result.deepseekModel + "，Key " + (string.IsNullOrEmpty(result.deepseekApiKey) ? "未设置" : "已设置") + "）";
        }

        /// <summary>龙铃音色：问答朗读用什么声音（只看配置；Key 无效等运行时状态由 QAAnswerSpeech.Description 补充）。不含 Key 本身。</summary>
        public static string DescribeTts(Result result)
        {
            if (result == null || string.IsNullOrEmpty(result.dashscopeApiKey)) return "离线女声（未设置阿里云 Key）";
            return (result.ttsVoice == CosyVoiceProtocol.DefaultVoice ? "龙铃" : result.ttsVoice) + "（在线）· 离线女声备用";
        }

        /// <summary>纯函数：文件内容里的 Key 都打码后按固定顺序写出（编辑器窗口的「已存在」一行和日志用）。JSON 不合法时返回说明。</summary>
        public static string Masked(string json)
        {
            var data = new FileData();
            try { JsonUtility.FromJsonOverwrite(json ?? "", data); }
            catch (Exception e) { return "（不是合法的 JSON：" + e.Message + "）"; }
            if (data.apiKey != null) data.apiKey = RagflowProtocol.Mask(data.apiKey);
            if (data.deepseekApiKey != null) data.deepseekApiKey = RagflowProtocol.Mask(data.deepseekApiKey);
            if (data.dashscopeApiKey != null) data.dashscopeApiKey = RagflowProtocol.Mask(data.dashscopeApiKey);
            return Compose(data, json).Trim();
        }

        /// <summary>
        /// 纯函数：在已有的文件内容上只改 followupBackend、deepseekApiKey、deepseekModel：参数为 null 不动，空串去掉这一项。
        /// 原文件不是合法 JSON 时从空内容开始（原有各项会丢），所以 App 里不用它写文件（终审小问题 3 删掉了 SaveDeepseek）；
        /// DeepSeek 几项只在电脑上用「SRTP/问答/服务器地址…」窗口写，再合并推到头显。
        /// </summary>
        public static string WithDeepseek(string existingJson, string backend, string apiKey, string model)
        {
            var data = new FileData();
            string source = null;
            if (!string.IsNullOrWhiteSpace(existingJson))
            {
                try { JsonUtility.FromJsonOverwrite(existingJson, data); source = existingJson; }
                catch (Exception) { data = new FileData(); }
            }
            if (backend != null) data.followupBackend = backend.Trim().Length == 0 ? null : backend.Trim();
            if (apiKey != null) data.deepseekApiKey = apiKey.Trim().Length == 0 ? null : apiKey.Trim();
            if (model != null) data.deepseekModel = model.Trim().Length == 0 ? null : model.Trim();
            return Compose(data, source);
        }

        // ---------------------------------------------------------------- RAGFlow 接入：头显上改地址

        /// <summary>
        /// 把地址写进 qa_config.json（其他写对的项原样保留，包括 apiKey），然后重新应用。成功返回 null，否则返回出错说明。
        /// </summary>
        public static string SaveUrl(string url)
        {
            string path = FilePath;
            string existing = null;
            try { if (File.Exists(path)) existing = File.ReadAllText(path); }
            catch (Exception e) { return "读取 " + FileName + " 失败：" + e.Message; }
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(path, WithUrl(existing, url), new UTF8Encoding(false));
            }
            catch (Exception e) { return "写入 " + FileName + " 失败：" + e.Message; }
            Apply(true);
            Debug.Log("[QAConfig] 头显上改了地址：" + url + "（写入 " + path + "）");
            return null;
        }

        /// <summary>纯函数：在已有的文件内容上只改 qaApiUrl。没有文件（null）或文件写错时，新文件里只有地址。</summary>
        public static string WithUrl(string existingJson, string url)
        {
            var data = new FileData();
            string source = null;
            if (!string.IsNullOrWhiteSpace(existingJson))
            {
                try { JsonUtility.FromJsonOverwrite(existingJson, data); source = existingJson; }
                catch (Exception) { data = new FileData(); }
            }
            data.qaApiUrl = url;
            return Compose(data, source);
        }

        /// <summary>A/B/C：把「AR追问」助手的 ID 写进 qa_config.json（其他项原样保留），然后重新应用。成功返回 null，否则返回出错说明。</summary>
        public static string SaveFollowupChatId(string id)
        {
            string path = FilePath;
            string existing = null;
            try { if (File.Exists(path)) existing = File.ReadAllText(path); }
            catch (Exception e) { return "读取 " + FileName + " 失败：" + e.Message; }
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(path, WithFollowupChatId(existing, id), new UTF8Encoding(false));
            }
            catch (Exception e) { return "写入 " + FileName + " 失败：" + e.Message; }
            Apply(true);
            return null;
        }

        /// <summary>纯函数：在已有的文件内容上只改 followupChatId（空串 = 去掉这一项）。</summary>
        public static string WithFollowupChatId(string existingJson, string id)
        {
            var data = new FileData();
            string source = null;
            if (!string.IsNullOrWhiteSpace(existingJson))
            {
                try { JsonUtility.FromJsonOverwrite(existingJson, data); source = existingJson; }
                catch (Exception) { data = new FileData(); }
            }
            data.followupChatId = string.IsNullOrWhiteSpace(id) ? null : id.Trim();
            return Compose(data, source);
        }

        /// <summary>纯函数：按固定顺序写出文件里有的项（省略的项不写），每项一行。</summary>
        public static string Compose(FileData data)
        {
            return Compose(data, null);
        }

        /// <summary>
        /// 同上；original 是 data 读自的原文件内容（null 表示没有）。识别三项（recognitionEnabled / outlineDistance / recognitionAcceptScreens）
        /// 在 JsonUtility 里分不出"没写"和"写了默认值"，所以按原文里有没有这一项决定写不写（2026-10-23 修复：「改地址」等原来会把它们丢掉）。
        /// </summary>
        public static string Compose(FileData data, string original)
        {
            var items = new List<string>();
            if (data.qaApiUrl != null) items.Add("\"qaApiUrl\": " + Quote(data.qaApiUrl));
            if (data.protocol != null) items.Add("\"protocol\": " + Quote(data.protocol));
            if (data.qaBackend != null) items.Add("\"qaBackend\": " + Quote(data.qaBackend));
            if (data.chatId != null) items.Add("\"chatId\": " + Quote(data.chatId));
            if (data.followupChatId != null) items.Add("\"followupChatId\": " + Quote(data.followupChatId));
            if (data.apiKey != null) items.Add("\"apiKey\": " + Quote(data.apiKey));
            if (data.followupBackend != null) items.Add("\"followupBackend\": " + Quote(data.followupBackend));
            if (data.deepseekModel != null) items.Add("\"deepseekModel\": " + Quote(data.deepseekModel));
            if (data.deepseekBaseUrl != null) items.Add("\"deepseekBaseUrl\": " + Quote(data.deepseekBaseUrl));
            if (data.deepseekApiKey != null) items.Add("\"deepseekApiKey\": " + Quote(data.deepseekApiKey));
            if (data.ttsVoice != null) items.Add("\"ttsVoice\": " + Quote(data.ttsVoice));
            if (data.ttsModel != null) items.Add("\"ttsModel\": " + Quote(data.ttsModel));
            if (data.dashscopeWsUrl != null) items.Add("\"dashscopeWsUrl\": " + Quote(data.dashscopeWsUrl));
            if (data.dashscopeApiKey != null) items.Add("\"dashscopeApiKey\": " + Quote(data.dashscopeApiKey));
            if (original != null && RawValue(original, "recognitionEnabled") != null) items.Add("\"recognitionEnabled\": " + (data.recognitionEnabled ? "true" : "false"));
            if (original != null && RawValue(original, "outlineDistance") != null) items.Add("\"outlineDistance\": " + data.outlineDistance.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            if (original != null && RawValue(original, "recognitionAcceptScreens") != null) items.Add("\"recognitionAcceptScreens\": " + (data.recognitionAcceptScreens ? "true" : "false"));
            if (data.timeoutSeconds != -1) items.Add("\"timeoutSeconds\": " + data.timeoutSeconds);
            if (data.retryCount != -1) items.Add("\"retryCount\": " + data.retryCount);
            return items.Count == 0 ? "{}\n" : "{\n  " + string.Join(",\n  ", items.ToArray()) + "\n}\n";
        }

        static string Quote(string value)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in value)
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
            return sb.Append('"').ToString();
        }

        /// <summary>
        /// 检查头显上输入的"主机:端口"：纯数字和点的主机必须是 4 段 0～255 的 IPv4，端口可省略、写了就要在 1～65535。
        /// 合法时返回 null，否则返回给用户看的说明（不超过一行）。
        /// </summary>
        public static string CheckHostPort(string hostPort)
        {
            hostPort = (hostPort ?? "").Trim();
            if (hostPort.Length == 0) return "地址是空的";
            string[] parts = hostPort.Split(':');
            if (parts.Length > 2) return "只能有一个冒号（IP:端口）";
            string host = parts[0];
            if (host.Length == 0) return "冒号前面要有 IP";
            if (Regex.IsMatch(host, "^[0-9.]+$"))
            {
                string[] octets = host.Split('.');
                int value;
                if (octets.Length != 4) return "IP 应是 4 段数字，例如 192.0.2.12";
                foreach (string octet in octets)
                    if (octet.Length == 0 || octet.Length > 3 || !int.TryParse(octet, out value) || value > 255) return "IP 每段应是 0 到 255 的数字";
            }
            else if (Uri.CheckHostName(host) == UriHostNameType.Unknown) return "主机名不对：" + host;
            if (parts.Length == 2)
            {
                int port;
                if (parts[1].Length == 0 || parts[1].Length > 5 || !int.TryParse(parts[1], out port) || port < 1 || port > 65535) return "端口应是 1 到 65535 的数字，例如 9380";
            }
            Uri uri;
            return Uri.TryCreate("http://" + hostPort, UriKind.Absolute, out uri) ? null : "地址不对：" + hostPort;
        }

        /// <summary>纯函数：把地址里的主机和端口换成 hostPort，协议和路径不变（原地址解析不了时用 http://）。不合法时返回 null 并给出 problem。</summary>
        public static string WithHostPort(string url, string hostPort, out string problem)
        {
            problem = CheckHostPort(hostPort);
            if (problem != null) return null;
            string scheme = "http", rest = "";
            Uri uri;
            if (!string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                scheme = uri.Scheme;
                rest = uri.PathAndQuery == "/" ? "" : uri.PathAndQuery;
            }
            return scheme + "://" + hostPort.Trim() + rest;
        }

        /// <summary>地址里的"主机:端口"，用在失败提示里；解析不了时返回原文。</summary>
        public static string HostAndPort(string url)
        {
            Uri uri;
            if (!string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out uri) && !string.IsNullOrEmpty(uri.Host))
                return uri.IsDefaultPort ? uri.Host : uri.Host + ":" + uri.Port;
            return url ?? "";
        }

        static string Stamp(string path)
        {
            try
            {
                if (!File.Exists(path)) return "none";
                var info = new FileInfo(path);
                return info.Length + "@" + info.LastWriteTimeUtc.Ticks;
            }
            catch (Exception) { return "error"; }
        }
    }
}

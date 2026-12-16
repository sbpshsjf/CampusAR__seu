#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using SRTP.Tour.Research;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 11：问答服务器地址的编辑器入口（菜单 SRTP/问答/服务器地址…）和语音的编辑器模拟开关。
    ///
    /// - 场景默认地址：QAPanelController.qaApiUrl（在 DebugLocationUI 物体上），打包进安装包，没有 qa_config.json 时使用；
    /// - 本机编辑器的 qa_config.json：只影响这台电脑上的 Play Mode，用来临时换地址测试；
    /// - 头显上的 qa_config.json：用 adb push 放到应用数据目录，现场换 IP 不用重新打包；
    /// - 测试连接：按当前生效的地址发一个真实的提问，看能不能收到回答。
    ///
    /// RAGFlow 接入（2026-10-08）：
    /// - 场景默认值多了接口（RAGFlow / 旧接口）和助手 ID，可以改超时和重试；API Key 不进场景；
    /// - 本机 qa_config.json 多了接口、助手 ID、API Key 三项。Key 只写进这个文件（在 AppData 下，不在项目目录里），
    ///   窗口里用密码框输入，显示文件内容时 Key 只显示末 4 位；头显用的文件直接 adb push 这一份；
    /// - RAGFlow 的测试分两种：「检查服务器和 Key」只访问 healthz 和助手列表，不调用大模型；
    ///   「发送测试问题」按队友说明里的验收问题问一次梅庵，会产生一次 DeepSeek 用量。
    /// </summary>
    public sealed class QAServerWindow : EditorWindow
    {
        const string VoicePrefKey = "SRTP.QA.SimulateVoiceAvailable";
        const string DeviceDataDir = "/storage/emulated/0/Android/data/com.srtp.pico4/files";
        const string TestLocationId = "seu_door_01";
        const string TestQuestion = "你好，请用一句话介绍四牌楼大门。";
        // RAGFlow 接入：队友《Unity / PICO 4 接入本机 RAGFlow》里的验收问题
        const string RagflowTestLandmark = "梅庵";
        const string RagflowTestQuestion = "它现在的主要功能是什么？请简短回答。";
        static readonly string[] FileProtocolNames = { "不写（用场景默认）", "ragflow", "legacy" };
        static readonly string[] FileBackendNames = { "不写（默认 DeepSeek）", "DeepSeek", "RAGFlow「AR追问」" };

        // 场景默认
        QAPanelController.QaProtocol sceneProtocol;
        string sceneUrl = "";
        string sceneChatId = "";
        int sceneTimeout, sceneRetry;
        // 本机 qa_config.json
        string fileUrl = "";
        int fileProtocol;
        string fileChatId = "";
        string fileFollowupChatId = "";
        string fileKey = "";
        // DeepSeek 追问（2026-10-18）
        int fileBackend;
        string fileDeepseekKey = "";
        string fileDeepseekModel = "";
        // 测试
        string testResult = "";
        UnityWebRequest testRequest;
        string testStep = "";
        QAServerConfig.Result testSettings;
        double testStarted;
        Vector2 scroll;

        // ---------------------------------------------------------------- 语音模拟

        [InitializeOnLoadMethod]
        static void ApplyVoiceSimulation()
        {
            QAVoiceAvailability.Simulated = EditorPrefs.GetBool(VoicePrefKey, true);
        }

        [MenuItem("SRTP/问答/编辑器模拟：语音可用", false, 20)]
        static void SimulateVoiceOn() { SetVoiceSimulation(true); }

        [MenuItem("SRTP/问答/编辑器模拟：语音可用", true)]
        static bool SimulateVoiceOnCheck() { Menu.SetChecked("SRTP/问答/编辑器模拟：语音可用", EditorPrefs.GetBool(VoicePrefKey, true)); return true; }

        [MenuItem("SRTP/问答/编辑器模拟：语音不可用", false, 21)]
        static void SimulateVoiceOff() { SetVoiceSimulation(false); }

        [MenuItem("SRTP/问答/编辑器模拟：语音不可用", true)]
        static bool SimulateVoiceOffCheck() { Menu.SetChecked("SRTP/问答/编辑器模拟：语音不可用", !EditorPrefs.GetBool(VoicePrefKey, true)); return true; }

        /// <summary>编辑器里模拟语音可用 / 不可用（保存在 EditorPrefs）。Play Mode 下立刻刷新问答面板。</summary>
        public static void SetVoiceSimulation(bool available)
        {
            EditorPrefs.SetBool(VoicePrefKey, available);
            QAVoiceAvailability.Simulated = available;
            if (!EditorApplication.isPlaying) return;
            QAVoiceAvailability.Refresh();
            foreach (var view in UnityEngine.Object.FindObjectsOfType<SRTP.Tour.UI.QAPanelView>(true)) view.ApplyVoiceLayout();
        }

        // ---------------------------------------------------------------- 窗口

        [MenuItem("SRTP/问答/服务器地址…", false, 0)]
        public static void Open()
        {
            var window = GetWindow<QAServerWindow>(true, "问答服务器地址");
            window.minSize = new Vector2(660f, 640f);
            window.Reload();
        }

        void OnEnable() { Reload(); }

        void OnDisable()
        {
            if (testRequest != null) { testRequest.Dispose(); testRequest = null; }
            EditorApplication.update -= PollTest;
        }

        static QAPanelController SceneController()
        {
            return UnityEngine.Object.FindObjectsOfType<QAPanelController>(true).FirstOrDefault();
        }

        static string EditorConfigPath { get { return Path.Combine(Application.persistentDataPath, QAServerConfig.FileName); } }

        static string ReadFileText()
        {
            try { return File.Exists(EditorConfigPath) ? File.ReadAllText(EditorConfigPath) : null; }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// 纯函数（2026-10-23 修复）：窗口里填的项 + 原文件里窗口没有输入框的项（deepseekBaseUrl、超时、重试、龙铃几项、识别三项）原样带过来。
        /// 原来窗口保存会把龙铃几项和识别三项丢掉。
        /// </summary>
        public static string ComposeForFile(QAServerConfig.FileData fromWindow, string oldText)
        {
            var old = new QAServerConfig.FileData();
            string source = null;
            if (!string.IsNullOrWhiteSpace(oldText))
            {
                try { JsonUtility.FromJsonOverwrite(oldText, old); source = oldText; }
                catch (Exception) { old = new QAServerConfig.FileData(); }
            }
            fromWindow.deepseekBaseUrl = old.deepseekBaseUrl; // 只给测试用，沿用原文件
            fromWindow.qaBackend = old.qaBackend; // 叮东对话问答：窗口里没有这一项，沿用原文件
            fromWindow.timeoutSeconds = old.timeoutSeconds;
            fromWindow.retryCount = old.retryCount;
            fromWindow.dashscopeApiKey = old.dashscopeApiKey;
            fromWindow.ttsVoice = old.ttsVoice;
            fromWindow.ttsModel = old.ttsModel;
            fromWindow.dashscopeWsUrl = old.dashscopeWsUrl;
            fromWindow.recognitionEnabled = old.recognitionEnabled;
            fromWindow.outlineDistance = old.outlineDistance;
            fromWindow.recognitionAcceptScreens = old.recognitionAcceptScreens;
            return QAServerConfig.Compose(fromWindow, source);
        }

        static QAServerConfig.FileData ReadFile()
        {
            var data = new QAServerConfig.FileData();
            if (!File.Exists(EditorConfigPath)) return data;
            try { JsonUtility.FromJsonOverwrite(File.ReadAllText(EditorConfigPath), data); } catch (Exception) { }
            return data;
        }

        void Reload()
        {
            var controller = SceneController();
            sceneProtocol = controller != null ? controller.protocol : QAPanelController.QaProtocol.Legacy;
            sceneUrl = controller != null ? controller.qaApiUrl : "";
            sceneChatId = controller != null ? controller.ragflowChatId : "";
            sceneTimeout = controller != null ? controller.timeoutSeconds : 60;
            sceneRetry = controller != null ? controller.retryCount : 1;
            var data = ReadFile();
            fileUrl = data.qaApiUrl ?? sceneUrl;
            fileProtocol = data.protocol == null ? 0 : data.protocol.Trim().ToLowerInvariant() == "legacy" ? 2 : 1;
            fileChatId = data.chatId ?? "";
            fileFollowupChatId = data.followupChatId ?? "";
            fileKey = data.apiKey ?? "";
            string backend = (data.followupBackend ?? "").Trim().ToLowerInvariant();
            fileBackend = backend == "deepseek" ? 1 : backend == "ragflow" ? 2 : 0;
            fileDeepseekKey = data.deepseekApiKey ?? "";
            fileDeepseekModel = data.deepseekModel ?? "";
        }

        /// <summary>
        /// 编辑器里 Play Mode 会用的设置：有本机 qa_config.json 时按它覆盖场景默认值。Play Mode 中直接读控制器（含 Key）；
        /// 追问后端、助手 ID 和 DeepSeek 几项不在控制器上，取自 QAServerConfig.Current（最近一次应用的配置）。
        /// </summary>
        static QAServerConfig.Result Effective()
        {
            var controller = SceneController();
            if (controller == null) return null;
            if (EditorApplication.isPlaying)
            {
                var current = QAServerConfig.Current;
                var result = new QAServerConfig.Result
                {
                    url = controller.qaApiUrl, timeoutSeconds = controller.timeoutSeconds, retryCount = controller.retryCount,
                    protocol = controller.protocol, chatId = controller.ragflowChatId, apiKey = controller.ApiKey ?? "",
                    source = current != null ? current.source : QAServerConfig.Source.SceneDefault,
                };
                if (current != null) // 终审小问题 2：否则第 4 节显示「Key 未设置」，余额检查也说没有 Key
                {
                    result.followupChatId = current.followupChatId;
                    result.followupBackend = current.followupBackend;
                    result.deepseekApiKey = current.deepseekApiKey;
                    result.deepseekModel = current.deepseekModel;
                    result.deepseekBaseUrl = current.deepseekBaseUrl;
                }
                return result;
            }
            string json = File.Exists(EditorConfigPath) ? File.ReadAllText(EditorConfigPath) : null;
            return QAServerConfig.Resolve(controller.qaApiUrl, controller.timeoutSeconds, controller.retryCount, controller.protocol, controller.ragflowChatId, json, EditorConfigPath);
        }

        /// <summary>文件内容，apiKey 只显示末 4 位。</summary>
        static string MaskedFile()
        {
            if (!File.Exists(EditorConfigPath)) return null;
            return QAServerConfig.Masked(File.ReadAllText(EditorConfigPath)); // 两个 Key 都打码（DeepSeek 追问）
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            var wrap = new GUIStyle(EditorStyles.label) { wordWrap = true };

            EditorGUILayout.LabelField("1. 场景默认值（打包进安装包）", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("QAPanelController（在场景物体 DebugLocationUI 上）。没有 qa_config.json 时使用。API Key 不放在场景里。", wrap);
            var controller = SceneController();
            if (controller == null) EditorGUILayout.HelpBox("场景里没有 QAPanelController。", MessageType.Warning);
            else
            {
                sceneProtocol = (QAPanelController.QaProtocol)EditorGUILayout.EnumPopup("接口", sceneProtocol);
                sceneUrl = EditorGUILayout.TextField("地址", sceneUrl);
                using (new EditorGUI.DisabledScope(sceneProtocol != QAPanelController.QaProtocol.Ragflow)) sceneChatId = EditorGUILayout.TextField("助手 ID（chatId）", sceneChatId);
                sceneTimeout = EditorGUILayout.IntField("超时（秒）", sceneTimeout);
                sceneRetry = EditorGUILayout.IntField("失败后自动重试（次）", sceneRetry);
                EditorGUILayout.LabelField("当前保存的值：" + controller.protocol + "，" + controller.qaApiUrl + (controller.protocol == QAPanelController.QaProtocol.Ragflow ? "，助手 " + controller.ragflowChatId : "") + "；超时 " + controller.timeoutSeconds + " s，重试 " + controller.retryCount + " 次", wrap);
                bool changed = sceneProtocol != controller.protocol || sceneUrl != controller.qaApiUrl || sceneChatId != controller.ragflowChatId || sceneTimeout != controller.timeoutSeconds || sceneRetry != controller.retryCount;
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !changed))
                {
                    if (GUILayout.Button("写入场景（之后按 Ctrl+S 保存场景）"))
                    {
                        string problem = CheckScene();
                        if (problem != null) EditorUtility.DisplayDialog("设置不对", problem, "好");
                        else
                        {
                            Undo.RecordObject(controller, "Set QA Server");
                            controller.protocol = sceneProtocol;
                            controller.qaApiUrl = sceneUrl.Trim();
                            controller.ragflowChatId = sceneChatId.Trim();
                            controller.timeoutSeconds = sceneTimeout;
                            controller.retryCount = sceneRetry;
                            EditorUtility.SetDirty(controller);
                            EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);
                        }
                    }
                }
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("2. 本机编辑器的 qa_config.json（只影响这台电脑上的 Play Mode；头显用的也是这一份）", EditorStyles.boldLabel);
            EditorGUILayout.SelectableLabel(EditorConfigPath, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            string masked = MaskedFile();
            EditorGUILayout.LabelField(masked != null ? "已存在：" + masked.Replace("\n", " ") : "不存在（Play Mode 用场景默认值）", wrap);
            fileUrl = EditorGUILayout.TextField("地址", fileUrl);
            fileProtocol = EditorGUILayout.Popup("接口", fileProtocol, FileProtocolNames);
            fileChatId = EditorGUILayout.TextField("助手 ID（空 = 不写）", fileChatId);
            fileFollowupChatId = EditorGUILayout.TextField("追问助手 ID（C 组，空 = 不写）", fileFollowupChatId);
            fileKey = EditorGUILayout.PasswordField("RAGFlow API Key（空 = 不写）", fileKey);
            EditorGUILayout.LabelField("API Key 在 RAGFlow 网页「设置 → API」里创建，与 DeepSeek 的 Key 不是一个东西。它只写进上面这个文件，不进场景和安装包。", wrap);
            fileBackend = EditorGUILayout.Popup("追问后端（C 组）", fileBackend, FileBackendNames);
            fileDeepseekKey = EditorGUILayout.PasswordField("DeepSeek API Key（空 = 不写）", fileDeepseekKey);
            fileDeepseekModel = EditorGUILayout.TextField("DeepSeek 模型（空 = 不写，默认 " + QAServerConfig.DefaultDeepseekModel + "）", fileDeepseekModel);
            EditorGUILayout.LabelField("DeepSeek Key 在 platform.deepseek.com 的 API keys 页面创建，只给 C 组的 AI 追问用；问答仍走上面的 RAGFlow。它也只写进这个文件，不进场景、安装包和日志。", wrap);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("写入 qa_config.json"))
                {
                    string problem;
                    string json = FileJson(out problem);
                    if (problem != null) EditorUtility.DisplayDialog("设置不对", problem, "好");
                    else
                    {
                        Directory.CreateDirectory(Application.persistentDataPath);
                        File.WriteAllText(EditorConfigPath, json, new UTF8Encoding(false));
                        Debug.Log("[QAServerWindow] 写入 " + EditorConfigPath + "：" + (MaskedFile() ?? "").Replace("\n", " "));
                    }
                }
                using (new EditorGUI.DisabledScope(!File.Exists(EditorConfigPath)))
                {
                    if (GUILayout.Button("删除 qa_config.json") && EditorUtility.DisplayDialog("删除", "删除 " + EditorConfigPath + "？之后 Play Mode 用场景默认值（没有 API Key，RAGFlow 问答会提示未设置）。", "删除", "取消"))
                    {
                        File.Delete(EditorConfigPath);
                        Reload();
                    }
                }
                if (GUILayout.Button("打开目录")) EditorUtility.RevealInFinder(Application.persistentDataPath);
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("3. 头显上的 qa_config.json（第一次放 Key；之后换 IP 可以直接在头显的「服务器 → 改地址」里改）", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("先在第 2 步写好（含 Key），再在 Git Bash 里执行 export MSYS_NO_PATHCONV=1，然后把这台电脑上的文件推到头显的应用数据目录；重新打开问答面板即生效，点面板上的「服务器」可以确认。这个文件里有 Key，不要发到群里，也不要放进项目目录。", wrap);
            EditorGUILayout.SelectableLabel("adb push \"" + EditorConfigPath.Replace('\\', '/') + "\" " + DeviceDataDir + "/qa_config.json", EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));

            EditorGUILayout.Space(10);
            var effective = Effective();
            bool ragflow = effective != null && effective.protocol == QAPanelController.QaProtocol.Ragflow;
            EditorGUILayout.LabelField("4. 测试连接（按当前生效的设置" + (EditorApplication.isPlaying ? "：Play Mode 中的问答面板" : "：场景默认值 + 本机 qa_config.json") + "）", EditorStyles.boldLabel);
            if (effective != null)
                EditorGUILayout.LabelField("地址 " + effective.url + "；接口 " + QAServerConfig.DescribeProtocol(effective) + "；超时 " + effective.timeoutSeconds + " s；追问 " + QAServerConfig.DescribeFollowup(effective) + (effective.problems.Count > 0 ? "；文件里忽略的项：" + string.Join("；", effective.problems.ToArray()) : ""), wrap);
            using (new EditorGUI.DisabledScope(testRequest != null || effective == null))
            {
                if (ragflow)
                {
                    if (GUILayout.Button(testRequest != null ? "正在请求…" : "检查服务器和 Key（只查 healthz 和助手列表，不花 DeepSeek 用量）")) StartTest(effective, "health");
                    if (GUILayout.Button(testRequest != null ? "正在请求…" : "发送测试问题（会用一次 DeepSeek）：当前地标 " + RagflowTestLandmark + "，" + RagflowTestQuestion)) StartTest(effective, "ask");
                }
                else if (GUILayout.Button(testRequest != null ? "正在请求…" : "发送测试问题（location_id=" + TestLocationId + "）：" + TestQuestion)) StartTest(effective, "legacy");
                if (effective != null && effective.followupBackend == QAServerConfig.FollowupBackend.Deepseek
                    && GUILayout.Button(testRequest != null ? "正在请求…" : "检查 DeepSeek Key 和余额（GET /user/balance，不花钱）")) StartBalanceTest(effective);
            }
            if (!string.IsNullOrEmpty(testResult)) EditorGUILayout.HelpBox(testResult, MessageType.None);
            EditorGUILayout.LabelField("提示：电脑开着代理（TUN 模式）时，访问热点里的 203.0.113.x 会被代理接管并返回 502，测试前关掉代理或把该网段设为直连。", wrap);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("语音（编辑器模拟）：" + (EditorPrefs.GetBool(VoicePrefKey, true) ? "可用" : "不可用") + "。切换：菜单 SRTP/问答/编辑器模拟：语音可用 / 不可用。", wrap);
            EditorGUILayout.EndScrollView();
        }

        string CheckScene()
        {
            if (!string.IsNullOrWhiteSpace(sceneUrl))
            {
                string problem = CheckUrl(sceneUrl);
                if (problem != null) return problem;
            }
            var check = QAServerConfig.Resolve("", 60, 1, "{\"timeoutSeconds\":" + sceneTimeout + ",\"retryCount\":" + sceneRetry + "}");
            if (check.problems.Count > 0) return string.Join("\n", check.problems.ToArray());
            if (sceneProtocol == QAPanelController.QaProtocol.Ragflow && !string.IsNullOrWhiteSpace(sceneChatId))
            {
                var chat = QAServerConfig.Resolve("", 60, 1, "{\"chatId\":\"" + sceneChatId.Trim().Replace("\"", "").Replace("\\", "") + "\"}");
                if (chat.problems.Count > 0) return chat.problems[0];
            }
            return null;
        }

        /// <summary>按窗口里的填写生成文件内容：空的项不写；超时、重试沿用原文件。不合法时给出 problem（不含 Key 本身）。</summary>
        string FileJson(out string problem)
        {
            var data = new QAServerConfig.FileData
            {
                qaApiUrl = string.IsNullOrWhiteSpace(fileUrl) ? null : fileUrl.Trim(),
                protocol = fileProtocol == 1 ? "ragflow" : fileProtocol == 2 ? "legacy" : null,
                chatId = string.IsNullOrWhiteSpace(fileChatId) ? null : fileChatId.Trim(),
                followupChatId = string.IsNullOrWhiteSpace(fileFollowupChatId) ? null : fileFollowupChatId.Trim(),
                apiKey = string.IsNullOrWhiteSpace(fileKey) ? null : fileKey.Trim(),
                followupBackend = fileBackend == 1 ? "deepseek" : fileBackend == 2 ? "ragflow" : null,
                deepseekApiKey = string.IsNullOrWhiteSpace(fileDeepseekKey) ? null : fileDeepseekKey.Trim(),
                deepseekModel = string.IsNullOrWhiteSpace(fileDeepseekModel) ? null : fileDeepseekModel.Trim(),
            };
            string json = ComposeForFile(data, ReadFileText());
            var result = QAServerConfig.Resolve("", 60, 1, json);
            problem = result.problems.Count > 0 ? string.Join("\n", result.problems.ToArray()) : null;
            return json;
        }

        static string CheckUrl(string url)
        {
            var result = QAServerConfig.Resolve("", 60, 1, "{\"qaApiUrl\":\"" + (url ?? "").Trim().Replace("\\", "/").Replace("\"", "") + "\"}");
            return result.applied.Contains("qaApiUrl") ? null : "地址要以 http:// 或 https:// 开头，例如 http://192.0.2.12:9380 或 http://203.0.113.10:8000/api/qa";
        }

        // ---------------------------------------------------------------- 测试

        void StartBalanceTest(QAServerConfig.Result settings)
        {
            if (string.IsNullOrEmpty(settings.deepseekApiKey)) { testResult = "qa_config.json 里没有 deepseekApiKey"; return; }
            testSettings = settings;
            testResult = "";
            Send("deepseek_balance");
            EditorApplication.update -= PollTest;
            EditorApplication.update += PollTest;
        }

        void StartTest(QAServerConfig.Result settings, string step)
        {
            string problem = CheckUrl(settings.url);
            if (problem != null) { testResult = problem; return; }
            testSettings = settings;
            testResult = "";
            Send(step);
            EditorApplication.update -= PollTest;
            EditorApplication.update += PollTest;
        }

        void Send(string step)
        {
            testStep = step;
            var s = testSettings;
            if (step == "legacy")
            {
                string json = "{\"location_id\":\"" + TestLocationId + "\",\"text\":\"" + TestQuestion + "\"}";
                testRequest = Post(s.url.Trim(), json, null, 60);
            }
            else if (step == "deepseek_balance")
            {
                testRequest = UnityWebRequest.Get(DeepseekProtocol.BalanceUrl(s.deepseekBaseUrl));
                testRequest.timeout = 10;
                testRequest.SetRequestHeader("Authorization", "Bearer " + s.deepseekApiKey.Trim());
            }
            else if (step == "health")
            {
                testRequest = UnityWebRequest.Get(RagflowProtocol.HealthUrl(s.url));
                testRequest.timeout = 10;
            }
            else if (step == "chats")
            {
                testRequest = UnityWebRequest.Get(RagflowProtocol.ChatsUrl(s.url, s.chatId));
                testRequest.timeout = 10;
                testRequest.SetRequestHeader("Authorization", "Bearer " + s.apiKey.Trim());
            }
            else
            {
                string json = RagflowProtocol.RequestJson(RagflowProtocol.Question(RagflowTestLandmark, RagflowTestQuestion));
                testRequest = Post(RagflowProtocol.CompletionsUrl(s.url, s.chatId), json, s.apiKey, Mathf.Max(30, s.timeoutSeconds));
            }
            testRequest.SendWebRequest();
            testStarted = EditorApplication.timeSinceStartup;
            Append("已发送：" + testRequest.url);
        }

        static UnityWebRequest Post(string url, string json, string key, int timeout)
        {
            var request = new UnityWebRequest(url, "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = timeout;
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            if (!string.IsNullOrEmpty(key)) request.SetRequestHeader("Authorization", "Bearer " + key.Trim());
            return request;
        }

        void Append(string line)
        {
            testResult = (testResult.Length > 0 ? testResult + "\n" : "") + line;
        }

        void PollTest()
        {
            if (testRequest == null) { EditorApplication.update -= PollTest; return; }
            if (!testRequest.isDone) { Repaint(); return; }
            double seconds = EditorApplication.timeSinceStartup - testStarted;
            var request = testRequest;
            testRequest = null;
            string body = request.downloadHandler != null ? request.downloadHandler.text : "";
            var result = request.result;
            long code = request.responseCode;
            string error = request.error ?? "";
            request.Dispose();
            Append("结果：" + result + "，HTTP " + code + "，用时 " + seconds.ToString("0.0") + " s" + (error.Length > 0 ? "，错误：" + error : ""));
            if (testStep == "deepseek_balance") // DeepSeek 追问：只说状态，不显示余额金额
            {
                Append(StartGuard.ClassifyDeepseekBalance(result, code, body).Text);
                EditorApplication.update -= PollTest;
                Repaint();
                return;
            }

            string next = null;
            if (testStep == "legacy")
            {
                if (result == UnityWebRequest.Result.Success)
                {
                    QAPanelController.QaResponse response = null;
                    try { response = JsonUtility.FromJson<QAPanelController.QaResponse>(body); } catch (Exception) { }
                    Append(response != null && !string.IsNullOrEmpty(response.answer_text) ? "回答：" + Clip(response.answer_text, 200) : "返回内容无法识别：" + Clip(body, 200));
                }
                else if (!string.IsNullOrEmpty(body)) Append("返回：" + Clip(body, 200));
            }
            else if (testStep == "health")
            {
                if (result == UnityWebRequest.Result.Success && RagflowProtocol.IsHealthy(body))
                {
                    Append("服务器：正常（" + Clip(body, 160) + "）");
                    if (string.IsNullOrWhiteSpace(testSettings.apiKey)) Append("Key：还没有设置（在第 2 步填 RAGFlow API Key 并写入 qa_config.json）");
                    else next = "chats";
                }
                else Append("服务器：" + (result == UnityWebRequest.Result.Success ? "连上了，但不是 RAGFlow 的健康接口：" + Clip(body, 160) : "连不上（检查 IP、同一网络、防火墙 9380 端口、电脑上的代理）"));
            }
            else if (testStep == "chats")
            {
                string name, message;
                var check = RagflowProtocol.ParseChats(body, code, out name, out message);
                switch (check)
                {
                    case RagflowProtocol.ChatCheck.Ok: Append("Key 和助手：有效（助手「" + name + "」）"); break;
                    case RagflowProtocol.ChatCheck.BadKey: Append("Key 无效：" + message + "（要用 RAGFlow 网页「设置 → API」里的 Key，不是 DeepSeek 的）"); break;
                    case RagflowProtocol.ChatCheck.NoChat: Append("Key 有效，但找不到助手 " + testSettings.chatId + "：" + message); break;
                    default: Append("核对 Key 时出错：" + Clip(body, 200)); break;
                }
            }
            else
            {
                var parsed = RagflowProtocol.Parse(body, code);
                if (parsed.outcome == RagflowProtocol.Outcome.Answer)
                {
                    string sources = RagflowProtocol.SourceNames(parsed.sources);
                    Append("回答（引用 " + parsed.sources.Length + " 条" + (sources.Length > 0 ? "，来源 " + sources : "，没有来源") + "）：" + Clip(parsed.answer, 300));
                }
                else Append("没有收到回答：" + parsed.outcome + (parsed.message.Length > 0 ? "（code " + parsed.code + "：" + parsed.message + "）" : "") + "；" + Clip(body, 200));
            }

            Debug.Log("[QAServerWindow] 测试（" + testStep + "）\n" + testResult);
            if (next != null) Send(next);
            else EditorApplication.update -= PollTest;
            Repaint();
        }

        static string Clip(string text, int length)
        {
            text = (text ?? "").Replace("\n", " ");
            return text.Length > length ? text.Substring(0, length) + "..." : text;
        }
    }
}
#endif

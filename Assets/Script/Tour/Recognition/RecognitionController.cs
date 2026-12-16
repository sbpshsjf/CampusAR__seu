using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using UnityEngine;
using UnityEngine.Networking;

namespace SRTP.Tour.Recognition
{
    /// <summary>
    /// 地标自动识别（2026-10-22，方案 §3–§9）：选地标卡片显示时，头稳 0.8 s 抓拍一帧，直连 DeepSeek 认地标；
    /// 连续 2 次同一地标就按 source=recognition 进入（导览会话 RegionController.Activate，否则 LandmarkSelector.Select），
    /// 再在后台线程做边缘对齐，结果经 Confirmed 交给描边（任务 10）。手动选择一直可用。
    /// 运行时由 [RuntimeInitializeOnLoadMethod] 创建，不改场景。Key、模型、地址与追问共用 qa_config.json 的 deepseek* 三项。
    /// 每个请求带版本号：卡片出现 / 消失、进出后台、地点变化都会加一，返回时版本不同即丢弃（请求已中止）。
    /// 识别提速（2026-10-24）：头稳后抓第一帧发出，下一帧立刻再抓一帧也发出（两个请求同时在途），按 RecognitionRules 的
    /// 「最近 3 次里 2 次同一地标」确认——网络正常时一轮（一次往返）就能进入；上传的当前画面缩到长边 512、质量 75，参考图重压成质量 70。
    /// </summary>
    public sealed class RecognitionController : MonoBehaviour
    {
        public static RecognitionController Instance { get; private set; }
        /// <summary>回归检查：替代 deepseekBaseUrl（指向本机假 DeepSeek）。</summary>
        public static string BaseUrlForTests;
        /// <summary>回归检查：替代 qa_config.json 的 recognitionAcceptScreens（null = 用配置）。</summary>
        public static bool? AcceptScreensForTests;

        /// <summary>取帧来源；回归检查换成照片。</summary>
        public IFrameSource FrameSource;
        /// <summary>回归检查：固定头部角速度（°/s）。</summary>
        public float? HeadSpeedOverride;
        public RecognitionRules Rules { get; private set; }

        /// <summary>确认进入地标后拟合完成（地标 ID、拟合结果或 null、抓拍快照）；只在地标仍是它时触发。</summary>
        public event Action<string, OutlineFit, FrameSnapshot> Confirmed;

        const string Tag = "[Recognition]";
        public const int UploadLongSide = 512, UploadQuality = 75, RefQuality = 70;
        static readonly Dictionary<string, string> Texts = new Dictionary<string, string>
        {
            { "waiting", "看向建筑，稍停一下会自动识别" },
            { "requesting", "正在识别…" },
            { "unknown", "没认出来，可以再看一会儿，或直接点下面的地标" },
            { "recovering", "相机重新连接中，可以先点下面的地标" },
            { "unavailable", "自动识别暂不可用，请点下面的地标" },
        };

        /// <summary>卡片状态行的文字（方案 §4.6）；off 时为空（不显示）。</summary>
        public static string TextFor(string statusKey)
        {
            string text;
            return statusKey != null && Texts.TryGetValue(statusKey, out text) ? text : "";
        }

        SearchHint hint;
        bool paused;
        bool cardWasShowing;
        double cardShownAt;
        int revision;
        int lastRegionRevision = int.MinValue;
        string lastPlace = "";
        string lastState = "", lastReason = "";
        int attempts;
        int requestId;
        bool waitingFrame;
        double frameRequestedAt;
        /// <summary>这一轮的第一帧已发出，下一帧要抓第二帧（同一版本）。</summary>
        bool secondPending;
        int secondRevision;
        readonly List<UnityWebRequest> pending = new List<UnityWebRequest>();
        Quaternion lastHead = Quaternion.identity;
        bool hasLastHead;
        float headSpeed;
        List<KeyValuePair<string, byte[]>> refs;
        readonly Queue<Action> mainThread = new Queue<Action>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("Recognition Controller");
            DontDestroyOnLoad(go);
            go.AddComponent<RecognitionController>();
        }

        void Awake()
        {
            Instance = this;
            Rules = new RecognitionRules();
            FrameSource = new BridgeFrameSource(Post);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Abort();
        }

        void OnEnable()
        {
            ResearchSession.Started += OnSessionChanged;
            ResearchSession.Ended += OnSessionChanged;
        }

        void OnDisable()
        {
            ResearchSession.Started -= OnSessionChanged;
            ResearchSession.Ended -= OnSessionChanged;
        }

        /// <summary>
        /// 会话开始或结束：额度、停用、出错暂停、刚离开屏蔽都按会话算，换一套新的规则（终审 Important 1：
        /// 研究流程在一次运行里连着跑多位参与者，上一位的 401 停用或 120 次额度不能带给下一位）。
        /// </summary>
        void OnSessionChanged(ResearchSession session)
        {
            Bump();
            Rules = new RecognitionRules();
            attempts = 0;
            lastState = lastReason = "";
        }

        /// <summary>后台线程把回调交回主线程（下一次 Update 执行）。</summary>
        public void Post(Action action)
        {
            lock (mainThread) mainThread.Enqueue(action);
        }

        /// <summary>回归检查：清掉规则、在途请求和计数（换时钟、换取帧来源后调用）。</summary>
        public void ResetForTests()
        {
            Abort();
            revision++;
            Rules = new RecognitionRules();
            paused = false;
            cardWasShowing = false;
            lastPlace = CurrentPlace();
            lastState = lastReason = "";
            attempts = 0;
            waitingFrame = false;
            secondPending = false;
            hasLastHead = false;
            if (FrameSource == null) FrameSource = new BridgeFrameSource(Post);
        }

        public void OnApplicationPause(bool pausedNow)
        {
            if (paused == pausedNow) return;
            paused = pausedNow;
            if (pausedNow) attempts = 0;   // 候选已清零，回前台后重新计 recog_confirm 的 attempts
            Bump();
            Tick();
        }

        /// <summary>版本加一：作废在途请求和等待中的取帧（返回时版本不同即丢弃）。</summary>
        void Bump()
        {
            revision++;
            Abort();
            waitingFrame = false;
            secondPending = false;
            if (Rules.InFlight) Rules.OnAbort();
        }

        void Update()
        {
            while (true)
            {
                Action action;
                lock (mainThread)
                {
                    if (mainThread.Count == 0) break;
                    action = mainThread.Dequeue();
                }
                try { action(); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
            Tick();
        }

        static string Key { get { return FollowupClient.DeepseekKey; } }

        /// <summary>室内验收开关（qa_config.json 的 recognitionAcceptScreens，正式实验关闭）。</summary>
        static bool AcceptScreens
        {
            get { var c = QAServerConfig.Current; return AcceptScreensForTests ?? (c != null && c.recognitionAcceptScreens); }
        }

        static string BaseUrl { get { return !string.IsNullOrEmpty(BaseUrlForTests) ? BaseUrlForTests : FollowupClient.DeepseekBaseUrl; } }

        static bool EnabledInConfig
        {
            get { var c = QAServerConfig.Current; return c == null || c.recognitionEnabled; }
        }

        static string CurrentPlace()
        {
            var region = RegionController.Instance;
            if (ResearchSession.TourRulesActive && region != null) return region.CurrentPlaceId ?? "";
            return LandmarkSelector.Instance != null ? LandmarkSelector.Instance.SelectedLocationId ?? "" : "";
        }

        void Tick()
        {
            double now = ResearchClock.Now;
            bool cardShowing = SyncVersion(now);
            var session = ResearchSession.Current;
            bool practice = session != null && session.IsPractice;

            Rules.SetConditions(cardShowing, !paused, practice, !string.IsNullOrWhiteSpace(Key), EnabledInConfig, now);
            if (!Rules.InFlight && pending.Count > 0) Abort();
            LogStateIfChanged();
            if (hint != null) hint.SetRecognitionStatus(TextFor(Rules.StatusKey));

            UpdateHeadSpeed();
            if (Rules.ShouldRestartCamera(now)) RestartCamera(now);
            if (waitingFrame && now - frameRequestedAt > RecognitionRules.NoFrameSkipSeconds)
            {
                waitingFrame = false;
                NoFrame(now, "timeout");
            }
            if (!waitingFrame && secondPending)
            {
                // 这一轮的第二帧：不再等头稳和间隔，版本变了（作废）就不抓
                secondPending = false;
                var source = FrameSource;
                if (secondRevision == revision && Rules.Active && source != null && source.Available)
                {
                    waitingFrame = true;
                    frameRequestedAt = now;
                    int rev = revision;
                    source.RequestFrame(snap => OnSnapshot(snap, rev, true));
                }
            }
            else if (!waitingFrame && Rules.ShouldCapture(now, HeadSpeedOverride ?? headSpeed))
            {
                var source = FrameSource;
                waitingFrame = true;
                frameRequestedAt = now;
                int rev = revision;
                if (source != null && source.Available) source.RequestFrame(snap => OnSnapshot(snap, rev, false));
            }
            LogStateIfChanged();
        }

        /// <summary>
        /// 看地点、区域版本、卡片显隐有没有变，变了就版本加一（作废在途请求）；返回卡片是否显示。
        /// 每帧的 Tick 和处理请求结果之前都调用：手动点选和结果落在同一帧时，点选先生效，结果按旧版本丢弃（终审 Important 2）。
        /// </summary>
        bool SyncVersion(double now)
        {
            if (hint == null) hint = FindObjectOfType<SearchHint>(true);
            bool cardShowing = hint != null && hint.IsShowing;

            // 地点变化：版本加一（刚离开的地标可以马上再识别进入，2026-10-24 用户决定）
            string place = CurrentPlace();
            if (place != lastPlace)
            {
                lastPlace = place;
                Bump();
            }
            var region = RegionController.Instance;
            if (region != null && region.Revision != lastRegionRevision)
            {
                lastRegionRevision = region.Revision;
                Bump();
            }
            if (cardShowing != cardWasShowing)
            {
                cardWasShowing = cardShowing;
                Bump();
                if (cardShowing) { cardShownAt = now; attempts = 0; }
            }
            return cardShowing;
        }

        void UpdateHeadSpeed()
        {
            Vector3 position;
            Quaternion rotation;
            if (!HeadPose.TryGet(out position, out rotation)) { headSpeed = 0f; hasLastHead = false; return; }
            float dt = Time.unscaledDeltaTime;
            headSpeed = hasLastHead && dt > 0f ? Quaternion.Angle(lastHead, rotation) / dt : 0f;
            lastHead = rotation;
            hasLastHead = true;
        }

        void OnSnapshot(FrameSnapshot snap, int rev, bool second)
        {
            if (rev != revision || !waitingFrame) return;
            waitingFrame = false;
            double now = ResearchClock.Now;
            double age = now - snap.CapturedAt;
            if (age > RecognitionRules.MaxFrameAgeSeconds) { NoFrame(now, "stale"); return; }
            if (!Rules.Active) return;

            if (refs == null) refs = LoadRefs();
            bool screens = AcceptScreens;
            string body = RecognitionProtocol.BuildBody(FollowupClient.DeepseekModel, refs, snap.Downscaled(UploadLongSide).EncodeJpeg(UploadQuality), screens);
            var request = new UnityWebRequest(BaseUrl.Trim().TrimEnd('/') + "/chat/completions", "POST");
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = (int)RecognitionRules.TimeoutSeconds;
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            request.SetRequestHeader("Authorization", "Bearer " + Key.Trim());
            pending.Add(request);
            Rules.OnRequestStarted(now);
            if (!second) { secondPending = true; secondRevision = rev; }
            attempts++;
            int id = ++requestId;
            Log("recog_request", "requestId", id.ToString(), "headSpeed", (HeadSpeedOverride ?? headSpeed).ToString("0.#", CultureInfo.InvariantCulture),
                "frameAgeMs", ((long)Math.Round(age * 1000)).ToString(), "prompt", RecognitionProtocol.PromptVersionFor(screens), "pair", second ? "2" : "1");
            StartCoroutine(Send(request, id, rev, snap));
        }

        IEnumerator Send(UnityWebRequest request, int id, int rev, FrameSnapshot snap)
        {
            float started = Time.realtimeSinceStartup;
            yield return request.SendWebRequest();
            if (rev != revision || !pending.Remove(request))
            {
                request.Dispose();
                yield break;
            }
            RecogResult result;
            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                bool timedOut = (request.error ?? "").IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0;
                result = RecognitionProtocol.Parse(0, null, timedOut, !timedOut);
            }
            else if (request.result == UnityWebRequest.Result.DataProcessingError) result = RecogResult.Error("invalid_response");
            else result = RecognitionProtocol.Parse(request.responseCode, request.downloadHandler != null ? request.downloadHandler.text : "", false, false);
            request.Dispose();
            result.LatencyMs = (long)Math.Round((Time.realtimeSinceStartup - started) * 1000.0);
            HandleResult(id, rev, snap, result);
        }

        /// <summary>当前版本号（回归检查用）。</summary>
        public int Revision { get { return revision; } }

        /// <summary>回归检查：在当前帧直接处理一个请求结果（模拟它和别的操作落在同一帧）。</summary>
        public void HandleResultForTests(int rev, RecogResult result, FrameSnapshot snap)
        {
            HandleResult(0, rev, snap, result);
        }

        void HandleResult(int id, int rev, FrameSnapshot snap, RecogResult result)
        {
            double now = ResearchClock.Now;
            SyncVersion(now);
            if (rev != revision) return;
            Log("recog_result", "requestId", id.ToString(), "status", result.Status, "code", result.Code ?? "", "landmark", result.LandmarkId ?? "",
                "view", result.View ?? "", "bbox", result.Bbox != null ? string.Join(",", Array.ConvertAll(result.Bbox, v => v.ToString())) : "",
                "latencyMs", result.LatencyMs.ToString(), "promptTokens", result.PromptTokens.ToString(), "completionTokens", result.CompletionTokens.ToString());
            string confirmed = Rules.OnResult(now, result);
            LogStateIfChanged();
            if (confirmed != null) Enter(confirmed, result, snap, now);
        }

        void Enter(string landmarkId, RecogResult result, FrameSnapshot snap, double now)
        {
            string placeId = RecognitionProtocol.PlaceIdOf(landmarkId);
            Log("recog_confirm", "landmark", landmarkId, "attempts", attempts.ToString(), "sinceCardMs", ((long)Math.Round((now - cardShownAt) * 1000)).ToString());
            bool entered;
            if (ResearchSession.TourRulesActive && RegionController.Instance != null) entered = RegionController.Instance.Activate(placeId, "recognition");
            else entered = LandmarkSelector.Instance != null && LandmarkSelector.Instance.Select(placeId);
            if (!entered) return;
            Tick();   // 记下新地点与版本
            var candidates = FitOrder(landmarkId, result.View);
            int[] bbox = result.Bbox;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                OutlineFit fit = null;
                double ms = 0;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    byte[] gray = snap.Gray();
                    foreach (var group in candidates)
                    {
                        fit = OutlineFitter.Fit(gray, snap.Width, snap.Height, bbox, group);
                        if (fit != null) break;
                    }
                }
                catch (Exception ex) { Post(() => Debug.LogError(Tag + " fit failed: " + ex)); }
                ms = watch.Elapsed.TotalMilliseconds;
                Post(() => OnFitted(landmarkId, placeId, result.View, fit, ms, snap));
            });
        }

        /// <summary>拟合顺序（方案 §6.2）：返回了视角时先只拟合该视角，再拟合该地标其余视角；没有视角时直接用该地标全部视角。</summary>
        static List<IList<OutlineTemplate>> FitOrder(string landmarkId, string view)
        {
            var all = OutlineTemplates.Of(landmarkId);
            var order = new List<IList<OutlineTemplate>>();
            var first = view != null ? OutlineTemplates.Find(view) : null;
            if (first == null) { order.Add(all); return order; }
            order.Add(new List<OutlineTemplate> { first });
            var rest = new List<OutlineTemplate>();
            foreach (var t in all) if (t.Id != first.Id) rest.Add(t);
            if (rest.Count > 0) order.Add(rest);
            return order;
        }

        void OnFitted(string landmarkId, string placeId, string view, OutlineFit fit, double ms, FrameSnapshot snap)
        {
            if (CurrentPlace() != placeId) return;   // 已离开或换了地标：不描边
            if (fit == null)
                Log("outline_failed", "landmark", landmarkId, "view", view ?? "", "distanceM", "", "fitMs", ((long)Math.Round(ms)).ToString(), "edgeSupport", "");
            fit = fit != null ? WithElapsed(fit, ms) : null;
            var handler = Confirmed;
            if (handler != null)
            {
                try { handler(landmarkId, fit, snap); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        static OutlineFit WithElapsed(OutlineFit fit, double ms)
        {
            fit.ElapsedMs = ms;
            return fit;
        }

        /// <summary>相机连续 RecognitionRules.CameraRestartSeconds 不出帧：丢掉取帧中的请求，重开相机（2026-10-31）。</summary>
        void RestartCamera(double now)
        {
            var bridgeSource = FrameSource as BridgeFrameSource;
            Log("recog_camera_restart", "count", Rules.CameraRestarts.ToString(),
                "captureRunning", bridgeSource != null ? (bridgeSource.CaptureRunning ? "true" : "false") : "");
            waitingFrame = false;
            secondPending = false;
            if (FrameSource != null) FrameSource.Restart();
        }

        void NoFrame(double now, string why)
        {
            Rules.OnNoFrame(now);
            Log("recog_result", "requestId", "", "status", "error", "code", "no_frame", "landmark", "", "view", "", "bbox", "",
                "latencyMs", "", "promptTokens", "", "completionTokens", "", "detail", why);
            LogStateIfChanged();
        }

        void Abort()
        {
            var requests = pending.ToArray();
            pending.Clear();
            foreach (var request in requests)
            {
                try { request.Abort(); }
                catch (Exception) { }
            }
        }

        void LogStateIfChanged()
        {
            string state = Rules.StateKey, reason = Rules.StateReason;
            if (state == lastState && reason == lastReason) return;
            lastState = state;
            lastReason = reason;
            Log("recog_state", "state", state, "reason", reason);
        }

        static List<KeyValuePair<string, byte[]>> LoadRefs()
        {
            var list = new List<KeyValuePair<string, byte[]>>();
            foreach (var id in RecognitionProtocol.LandmarkIds)
            {
                var asset = Resources.Load<TextAsset>("Recognition/ref_" + id);
                if (asset != null) list.Add(new KeyValuePair<string, byte[]>(id, Recompress(asset.bytes)));
                else Debug.LogWarning(Tag + " missing reference image for " + id);
            }
            return list;
        }

        /// <summary>参考图重压成质量 RefQuality（尺寸不变），减小上传量；解码失败时用原图。</summary>
        static byte[] Recompress(byte[] jpeg)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, jpeg, false)) return jpeg;
                byte[] smaller = ImageConversion.EncodeToJPG(texture, RefQuality);
                return smaller != null && smaller.Length > 0 && smaller.Length < jpeg.Length ? smaller : jpeg;
            }
            finally
            {
                if (Application.isPlaying) Destroy(texture);
                else DestroyImmediate(texture);
            }
        }

        /// <summary>导览会话里写研究日志；普通导览只打 Debug 日志。不写 Key、画面、请求正文。</summary>
        static void Log(string type, params string[] keyValues)
        {
            ResearchLog.Write(type, keyValues);
            var sb = new StringBuilder(Tag).Append(' ').Append(type);
            for (int i = 0; i + 1 < keyValues.Length; i += 2) sb.Append(' ').Append(keyValues[i]).Append('=').Append(keyValues[i + 1]);
            Debug.Log(sb.ToString());
        }
    }
}

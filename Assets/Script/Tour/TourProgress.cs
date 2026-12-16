using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SRTP.Tour.UI;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour
{
    /// <summary>一个地标的游览进度。</summary>
    [Serializable]
    public sealed class LandmarkProgress
    {
        public string locationId = "";
        public float trackedSeconds;   // 该地标任一目标处于 TRACKED 的累计时间
        public float narrationSeconds; // 该地标讲解的累计播放时间
        public bool visited;
        public string visitedBy = "";  // tracked / narration
        public string visitedAt = "";
        public bool narrationDone;     // 讲解累计播放达到该段时长的 90%
        public int challengeAttempts;
        public int bestCorrect;
        public int bestTotal;

        public bool ChallengeDone { get { return challengeAttempts > 0; } }
    }

    /// <summary>存档 tour_progress.json 的内容。</summary>
    [Serializable]
    public sealed class TourProgressData
    {
        public int version = 1;
        public List<LandmarkProgress> landmarks = new List<LandmarkProgress>();
        public bool summaryShown;
    }

    /// <summary>
    /// 游览进度（任务 8）：判定到访、记录讲解和挑战成绩，存到 persistentDataPath/tour_progress.json。
    ///
    /// - 到访：同一地标的任一目标处于 TRACKED 累计满 trackedSecondsToVisit，或该地标的讲解累计播放满 narrationSecondsToVisit；
    /// - 只订阅 ObserverBehaviour.OnTargetStatusChanged、轮询 NarrationPlayback，挑战成绩来自 QuizChallengeController.ChallengeCompleted，
    ///   不改动识别链路；
    /// - 首次启动时打开新手引导，第一次集齐全部地标后弹出完成总结（都经由 PanelManager，与其他面板互斥）。
    /// A/C 实验（2026-10-16）：每个会话用自己的存档（FilePathOverride，ResearchFlow 开始会话时 SwitchFile），新参与者从 0 开始；
    /// 新手引导由 ResearchFlow 在开始会话时打开（开始页显示时不自动弹）；导览会话里不自动弹完成总结（O4），仍可从进度页打开。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TourProgress : MonoBehaviour
    {
        public const string FileName = "tour_progress.json";

        public static TourProgress Instance { get; private set; }

        /// <summary>进度或成绩有变化时触发。</summary>
        public static event Action Changed;
        /// <summary>新点亮一个地标时触发：locationId、点亮后的到访数。</summary>
        public static event Action<string, int> Visited;

        /// <summary>
        /// 一键回归跑前几个任务的检查时设为 true：不自动弹出到访提示、寻找提示、完成总结和新手引导，
        /// 免得改变那些检查的画面。判定和存档照常进行。
        /// </summary>
        public static bool SuppressPopups;

        /// <summary>A/C 实验：当前会话的存档路径；为空时用默认的 persistentDataPath/tour_progress.json。</summary>
        public static string FilePathOverride;

        public static string FilePath { get { return string.IsNullOrEmpty(FilePathOverride) ? Path.Combine(Application.persistentDataPath, FileName) : FilePathOverride; } }

        public TourRouteConfig route;
        public float trackedSecondsToVisit = 5f;
        public float narrationSecondsToVisit = 10f;
        [Range(0f, 1f)] public float narrationDoneFraction = 0.9f;
        [Tooltip("计时期间每隔多久存一次档")]
        public float saveInterval = 5f;
        [Tooltip("第一次集齐后，等到访提示播完再弹出总结")]
        public float summaryDelay = 3.2f;
        [Tooltip("首次启动时，等界面就绪后再打开新手引导")]
        public float onboardingDelay = 1.0f;

        public TourProgressData Data { get; private set; }

        readonly Dictionary<ObserverBehaviour, string> observerLocation = new Dictionary<ObserverBehaviour, string>();
        readonly Dictionary<ObserverBehaviour, Status> observerStatus = new Dictionary<ObserverBehaviour, Status>();
        readonly HashSet<string> trackedNow = new HashSet<string>();
        bool dirty;
        float nextSave;
        float lastSeen;
        Coroutine summaryRoutine;

        // ------------------------------------------------------------ 查询

        public int StopCount { get { return route != null ? route.Count : 0; } }

        public LandmarkProgress Get(string locationId)
        {
            if (Data == null || string.IsNullOrEmpty(locationId)) return null;
            foreach (var landmark in Data.landmarks)
                if (landmark.locationId == locationId) return landmark;
            return null;
        }

        public int VisitedCount { get { return Count(l => l.visited); } }
        public int NarrationDoneCount { get { return Count(l => l.narrationDone); } }
        public int ChallengeDoneCount { get { return Count(l => l.ChallengeDone); } }

        /// <summary>挑战成绩：各地标最好一次的答对数之和、题数之和。</summary>
        public void ChallengeTotals(out int correct, out int total)
        {
            correct = total = 0;
            if (Data == null) return;
            foreach (var landmark in Data.landmarks)
            {
                if (!landmark.ChallengeDone || !IsOnRoute(landmark.locationId)) continue;
                correct += landmark.bestCorrect;
                total += landmark.bestTotal;
            }
        }

        public bool AllVisited { get { return StopCount > 0 && VisitedCount >= StopCount; } }

        /// <summary>距离上一次有目标处于 TRACKED / EXTENDED_TRACKED 过了多久（秒，不受 timeScale 影响）。</summary>
        public float SecondsSinceTargetSeen { get { return Time.unscaledTime - lastSeen; } }

        /// <summary>每个地标在场景里的目标名（按名字排序），给寻找提示轮播缩略图用。</summary>
        public List<string> TargetsOf(string locationId)
        {
            var names = new List<string>();
            foreach (var pair in observerLocation)
                if (pair.Value == locationId && pair.Key != null && pair.Key.isActiveAndEnabled && !names.Contains(pair.Key.TargetName))
                    names.Add(pair.Key.TargetName);
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        // ------------------------------------------------------------ 生命周期

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[TourProgress] 场景里有多个 TourProgress，使用最后一个。");
            Instance = this;
            Load();
            lastSeen = Time.unscaledTime;
        }

        void OnEnable()
        {
            QuizChallengeController.ChallengeCompleted += OnChallengeCompleted;
        }

        void OnDisable()
        {
            QuizChallengeController.ChallengeCompleted -= OnChallengeCompleted;
            if (dirty) Save();
        }

        void Start()
        {
            foreach (var observer in FindObjectsOfType<ObserverBehaviour>(true))
            {
                var binder = observer.GetComponent<VuforiaTargetNarrationBinder>();
                string id = binder != null && binder.data != null ? binder.data.locationId : "";
                if (string.IsNullOrEmpty(id) || !IsOnRoute(id)) continue;
                observerLocation[observer] = id;
                observerStatus[observer] = observer.TargetStatus.Status;
                observer.OnTargetStatusChanged += OnTargetStatusChanged;
            }
            Debug.Log("[TourProgress] 读取进度 " + VisitedCount + "/" + StopCount + "，监听目标 " + observerLocation.Count + " 个：" + FilePath);
            ShowOnboardingIfFirstRun();
        }

        /// <summary>启动流程的一步：还没看过新手引导就在 onboardingDelay 之后打开它（一键回归也用它模拟首次启动）。</summary>
        public void ShowOnboardingIfFirstRun()
        {
            if (!OnboardingPanel.HasSeen) StartCoroutine(OpenOnboardingLater());
        }

        /// <summary>A/C 实验：每位参与者开始时打开一次新手引导（不看是否看过）。</summary>
        public void OpenOnboardingNow()
        {
            if (PanelManager.Instance != null) PanelManager.Instance.Open(PanelManager.HelpId);
        }

        /// <summary>
        /// A/C 实验：换存档文件。先把当前进度存回原文件；path 为空时换回默认文件；reset 为 true 时新文件从 0 开始（覆盖），否则读取它。
        /// </summary>
        public void SwitchFile(string path, bool reset)
        {
            if (dirty) Save();
            if (summaryRoutine != null)
            {
                StopCoroutine(summaryRoutine);
                summaryRoutine = null;
            }
            FilePathOverride = string.IsNullOrEmpty(path) ? null : path;
            if (FilePathOverride != null)
            {
                string dir = Path.GetDirectoryName(FilePathOverride);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
            if (reset)
            {
                Data = NewData();
                Save();
            }
            else Load();
            Debug.Log("[TourProgress] 存档换成 " + FilePath + (reset ? "（从 0 开始）" : "") + "：" + VisitedCount + "/" + StopCount);
            Notify();
        }

        void OnDestroy()
        {
            foreach (var observer in observerLocation.Keys)
                if (observer != null) observer.OnTargetStatusChanged -= OnTargetStatusChanged;
            if (Instance == this) Instance = null;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && dirty) Save();
        }

        void OnApplicationQuit()
        {
            if (dirty) Save();
        }

        void OnTargetStatusChanged(ObserverBehaviour observer, TargetStatus status)
        {
            observerStatus[observer] = status.Status;
            if (IsVisible(status.Status)) lastSeen = Time.unscaledTime;
        }

        static bool IsVisible(Status status)
        {
            return status == Status.TRACKED || status == Status.EXTENDED_TRACKED;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.25f); // 应用切到后台再回来时不把空白时间算进去

            trackedNow.Clear();
            foreach (var pair in observerStatus)
            {
                if (pair.Key == null) continue;
                if (IsVisible(pair.Value)) lastSeen = Time.unscaledTime;
                if (pair.Value == Status.TRACKED) trackedNow.Add(observerLocation[pair.Key]);
            }
            foreach (string id in trackedNow)
            {
                var landmark = Get(id);
                if (landmark == null) continue;
                landmark.trackedSeconds += dt;
                dirty = true;
                if (!landmark.visited && landmark.trackedSeconds >= trackedSecondsToVisit) MarkVisited(landmark, "tracked");
            }

            var manager = NarrationManager.Instance;
            if (manager != null && NarrationPlayback.State == NarrationState.Playing && route != null)
            {
                var landmark = Get(route.IdOfName(manager.currentLandmarkName));
                if (landmark != null)
                {
                    landmark.narrationSeconds += dt;
                    dirty = true;
                    if (!landmark.visited && landmark.narrationSeconds >= narrationSecondsToVisit) MarkVisited(landmark, "narration");
                    var clip = manager.currentClip;
                    if (!landmark.narrationDone && clip != null && landmark.narrationSeconds >= clip.length * narrationDoneFraction)
                    {
                        landmark.narrationDone = true;
                        Debug.Log("[TourProgress] 听完讲解：" + route.NameOf(landmark.locationId) + "（" + landmark.narrationSeconds.ToString("0.0") + " s / " + clip.length.ToString("0.0") + " s）");
                        Save();
                        Notify();
                    }
                }
            }

            if (dirty && Time.unscaledTime >= nextSave) Save();
        }

        // ------------------------------------------------------------ 判定

        void MarkVisited(LandmarkProgress landmark, string by)
        {
            landmark.visited = true;
            landmark.visitedBy = by;
            landmark.visitedAt = DateTime.Now.ToString("s");
            int count = VisitedCount;
            Debug.Log("[TourProgress] 已点亮：" + route.NameOf(landmark.locationId) + "（" + landmark.locationId + "）" + count + "/" + StopCount
                + "，依据：" + (by == "tracked" ? "识别累计 " + landmark.trackedSeconds.ToString("0.0") + " s" : "讲解累计 " + landmark.narrationSeconds.ToString("0.0") + " s"));
            Save();
            if (Visited != null) Visited(landmark.locationId, count);
            Notify();
            // O4（A/C 实验）：导览会话里不自动弹完成总结，免得系统自己弹出面板挡住邀请检查；进度页「查看总结」照常可用。
            if (AllVisited && !Data.summaryShown && summaryRoutine == null && !SRTP.Tour.Research.ResearchSession.TourRulesActive) summaryRoutine = StartCoroutine(ShowSummaryLater());
        }

        void OnChallengeCompleted(string locationId, int correct, int total)
        {
            var landmark = Get(locationId);
            if (landmark == null || total <= 0) return;
            landmark.challengeAttempts++;
            bool better = landmark.bestTotal <= 0
                || (long)correct * landmark.bestTotal > (long)landmark.bestCorrect * total
                || ((long)correct * landmark.bestTotal == (long)landmark.bestCorrect * total && correct > landmark.bestCorrect);
            if (better)
            {
                landmark.bestCorrect = correct;
                landmark.bestTotal = total;
            }
            Debug.Log("[TourProgress] 完成挑战：" + route.NameOf(locationId) + " " + correct + "/" + total + "，最好成绩 " + landmark.bestCorrect + "/" + landmark.bestTotal);
            Save();
            Notify();
        }

        /// <summary>清空全部进度（"重置进度""重新开始"）。新手引导是否看过不受影响。</summary>
        public void ResetProgress()
        {
            if (summaryRoutine != null)
            {
                StopCoroutine(summaryRoutine);
                summaryRoutine = null;
            }
            Data = NewData();
            Save();
            Debug.Log("[TourProgress] 进度已重置。");
            Notify();
        }

        IEnumerator ShowSummaryLater()
        {
            float until = Time.unscaledTime + summaryDelay;
            while (Time.unscaledTime < until) yield return null;
            // 不打断正在看的面板：等它关上再弹出。A/C 实验：开始页显示时也等着；研究会话里不弹（O4）。
            while (SuppressPopups || !SRTP.Tour.Research.ResearchFlow.PickerAllowed || PanelManager.Instance == null || PanelManager.Instance.CurrentId != "") yield return null;
            summaryRoutine = null;
            if (Data.summaryShown || !AllVisited || SRTP.Tour.Research.ResearchSession.TourRulesActive) yield break;
            Data.summaryShown = true;
            Save();
            PanelManager.Instance.Open(PanelManager.SummaryId);
        }

        IEnumerator OpenOnboardingLater()
        {
            float until = Time.unscaledTime + onboardingDelay;
            while (Time.unscaledTime < until) yield return null;
            if (OnboardingPanel.HasSeen || SuppressPopups || PanelManager.Instance == null) yield break;
            // A/C 实验：开始页显示时、或会话已经开始（ResearchFlow 已经打开过）时不自动弹。
            if (!SRTP.Tour.Research.ResearchFlow.PickerAllowed || SRTP.Tour.Research.ResearchSession.TourRulesActive) yield break;
            Debug.Log("[TourProgress] 首次启动：打开新手引导。");
            PanelManager.Instance.Open(PanelManager.HelpId);
        }

        void Notify()
        {
            if (Changed != null) Changed();
        }

        // ------------------------------------------------------------ 存档

        bool IsOnRoute(string locationId)
        {
            return route != null && route.IndexOf(locationId) >= 0;
        }

        int Count(Predicate<LandmarkProgress> predicate)
        {
            int count = 0;
            if (Data == null) return 0;
            foreach (var landmark in Data.landmarks)
                if (IsOnRoute(landmark.locationId) && predicate(landmark)) count++;
            return count;
        }

        TourProgressData NewData()
        {
            var data = new TourProgressData();
            EnsureStops(data);
            return data;
        }

        void EnsureStops(TourProgressData data)
        {
            if (route == null || route.stops == null) return;
            foreach (var stop in route.stops)
            {
                if (stop == null || string.IsNullOrEmpty(stop.locationId)) continue;
                if (data.landmarks.Exists(l => l.locationId == stop.locationId)) continue;
                data.landmarks.Add(new LandmarkProgress { locationId = stop.locationId });
            }
        }

        /// <summary>读取存档；文件不存在或损坏时从头开始（损坏的文件改名留作排查）。</summary>
        public void Load()
        {
            string path = FilePath;
            string temp = path + ".tmp";
            TourProgressData data = null;
            try
            {
                if (!File.Exists(path) && File.Exists(temp)) File.Move(temp, path); // 上次保存在替换文件时中断
                if (File.Exists(path)) data = JsonUtility.FromJson<TourProgressData>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[TourProgress] 存档读取失败，从头开始：" + e.Message);
                try { File.Copy(path, path + ".bad", true); } catch (Exception) { }
                data = null;
            }
            if (data == null || data.landmarks == null) data = new TourProgressData();
            EnsureStops(data);
            Data = data;
            dirty = false;
        }

        public void Save()
        {
            if (Data == null) return;
            string path = FilePath;
            string temp = path + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonUtility.ToJson(Data, true));
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
                dirty = false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[TourProgress] 存档写入失败：" + e.Message);
            }
            nextSave = Time.unscaledTime + saveInterval;
        }
    }
}

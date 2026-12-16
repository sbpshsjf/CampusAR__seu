using System.Collections.Generic;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour
{
    /// <summary>
    /// 当前目标的统一裁决（任务 D1，2026-10-10）。
    ///
    /// 当前地点（AppContext）、数字人（AvatarPresenter）和标题牌（LandmarkTitleCard）都以 AppContext.CurrentOwner 为准。
    /// 原有的识别绑定（VuforiaTargetNarrationBinder）只在目标"从看不见变成看得见"时设置地点、在它丢失时清空，
    /// 真机上有两种情况照顾不到（10-10 v11a 复测日志）：
    /// 1. 还在 EXTENDED_TRACKED 的旧目标重新被看到（TRACKED）：不接管，屏幕上已是 qian2，状态条还是上一个地标；
    /// 2. 当前目标丢失时地点被清空，即使另一个目标还在 TRACKED（同一栋楼的 hall11 / hall22 实地也会这样）。
    ///
    /// 规则：当前目标不是 TRACKED（只剩 EXTENDED_TRACKED 超过 takeoverDelaySeconds，或已丢失、地点被清空），
    /// 而别的目标正在 TRACKED 时，最近进入 TRACKED 的那个接管（VuforiaTargetNarrationBinder.TakeOverLocation）：
    /// - 不同地标：与识别到新目标相同（设置地点、讲解、影像入口，数字人打招呼，识别特效和提示音）；
    /// - 同一地标（hall11 → hall22）：只换归属，不打断讲解、不重新打招呼。
    /// 只剩 EXTENDED_TRACKED 的目标不接管（它们多半马上也会丢失）。
    ///
    /// 场景里有 AppContext 时运行时自动创建；排在 AvatarPresenter、LandmarkTitleCard（1000）之前，
    /// 换完 owner 立即让数字人跟过去，标题牌同一帧就对。
    /// </summary>
    [DefaultExecutionOrder(900)]
    [DisallowMultipleComponent]
    public sealed class TourTargetFocus : MonoBehaviour
    {
        [Tooltip("当前目标只剩 EXTENDED_TRACKED 多久之后，别的 TRACKED 目标才接管（秒）；避免识别状态短暂抖动时来回换")]
        public float takeoverDelaySeconds = 0.3f;
        [Tooltip("地点被清空后多久之内，同一地标的目标接手算作同一地标内接管（秒）")]
        public float sameLandmarkWindowSeconds = 0.5f;

        public static TourTargetFocus Instance { get; private set; }
        /// <summary>接管次数，给编辑器回归和排查用。</summary>
        public int TakeoverCount { get; private set; }

        sealed class Entry
        {
            public VuforiaTargetNarrationBinder binder;
            public ObserverBehaviour observer;
            public Status status;
            public int trackedOrder;   // 进入 TRACKED 的先后（越大越近）
            public int failedOrder = -1; // 接管没成功时记下，状态变化前不再重试
        }

        readonly List<Entry> entries = new List<Entry>();
        int orderCounter;
        VuforiaTargetNarrationBinder lastOwner;
        string lastLocationId = "";
        string clearedLocationId = "";
        float clearedAt = -100f;
        float ownerNotTrackedSince = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindObjectOfType<TourTargetFocus>() != null || FindObjectOfType<AppContext>() == null) return;
            new GameObject("TourTargetFocus").AddComponent<TourTargetFocus>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[TourTargetFocus] 场景里有多个 TourTargetFocus，使用最后一个。");
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable()
        {
            entries.Clear();
            foreach (var binder in FindObjectsOfType<VuforiaTargetNarrationBinder>(true))
            {
                var observer = binder != null ? binder.GetComponent<ObserverBehaviour>() : null;
                if (observer == null) continue;
                var entry = new Entry { binder = binder, observer = observer, status = observer.TargetStatus.Status };
                if (entry.status == Status.TRACKED) entry.trackedOrder = ++orderCounter;
                observer.OnTargetStatusChanged += OnTargetStatusChanged;
                entries.Add(entry);
            }
        }

        void OnDisable()
        {
            foreach (var entry in entries)
                if (entry.observer != null) entry.observer.OnTargetStatusChanged -= OnTargetStatusChanged;
            entries.Clear();
        }

        /// <summary>由本组件管理的目标数（挂了 VuforiaTargetNarrationBinder 的目标）。</summary>
        public int TargetCount { get { return entries.Count; } }

        void OnTargetStatusChanged(ObserverBehaviour observer, TargetStatus status)
        {
            foreach (var entry in entries)
            {
                if (entry.observer != observer) continue;
                if (status.Status == Status.TRACKED && entry.status != Status.TRACKED) entry.trackedOrder = ++orderCounter;
                entry.status = status.Status;
            }
        }

        Entry Find(VuforiaTargetNarrationBinder binder)
        {
            foreach (var entry in entries)
                if (entry.binder == binder) return entry;
            return null;
        }

        void LateUpdate()
        {
            var context = AppContext.I;
            if (context == null) return;
            float now = Time.unscaledTime;
            var owner = context.CurrentOwner;
            if (owner == null && lastOwner != null)
            {
                clearedLocationId = lastLocationId;
                clearedAt = now;
            }

            var ownerEntry = owner != null ? Find(owner) : null;
            bool ownerTracked = ownerEntry != null && ownerEntry.status == Status.TRACKED && owner.isActiveAndEnabled;
            if (ownerTracked || owner == null) ownerNotTrackedSince = -1f;
            else if (ownerNotTrackedSince < 0f) ownerNotTrackedSince = now;

            if (!ownerTracked && (owner == null || now - ownerNotTrackedSince >= takeoverDelaySeconds))
            {
                Entry best = null;
                foreach (var entry in entries)
                {
                    if (entry.binder == owner || entry.status != Status.TRACKED || entry.failedOrder == entry.trackedOrder) continue;
                    if (entry.binder == null || !entry.binder.isActiveAndEnabled || entry.binder.data == null) continue;
                    if (best == null || entry.trackedOrder > best.trackedOrder) best = entry;
                }
                if (best != null) TakeOver(context, owner, ownerEntry, best, now);
            }

            if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.SyncWithLocation();
            lastOwner = context.CurrentOwner;
            lastLocationId = context.CurrentLocationId;
        }

        void TakeOver(AppContext context, VuforiaTargetNarrationBinder owner, Entry ownerEntry, Entry best, float now)
        {
            string id = best.binder.data.locationId ?? "";
            bool sameLandmark = owner != null
                ? id == context.CurrentLocationId
                : id.Length > 0 && id == clearedLocationId && now - clearedAt <= sameLandmarkWindowSeconds;
            string from = ownerEntry != null ? ownerEntry.observer.TargetName + " 只剩 " + ownerEntry.status : "原目标已丢失、地点已清空";
            Debug.Log("[TourTargetFocus] " + best.observer.TargetName + " 接管当前地点（" + from + (sameLandmark ? "；同一地标，只换归属" : "") + "）");
            best.binder.TakeOverLocation(sameLandmark);
            if (context.CurrentOwner != best.binder)
            {
                best.failedOrder = best.trackedOrder;
                Debug.LogWarning("[TourTargetFocus] " + best.observer.TargetName + " 没能接管当前地点，状态变化前不再重试。");
                return;
            }
            TakeoverCount++;
            ownerNotTrackedSince = -1f;
            // 换到另一个地标时与识别到新目标一样给反馈（特效、提示音、震动；同样的冷却规则）。
            if (!sameLandmark)
            {
                var feedback = best.binder.GetComponent<TargetFoundFeedback>();
                if (feedback != null) feedback.PlayForTakeover();
            }
        }
    }
}

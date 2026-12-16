using System.IO;
using System.Reflection;
using SRTP.Tour.UI;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour
{
    /// <summary>
    /// 地标手动选择（2026-10-15）：头显上不再用相机识别地标，用户在选择卡（SearchHint）上点地标照片。
    ///
    /// 选中一个地标时，把它的代表目标（路线配置里该站缩略图同名的 ImageTarget：door8、qian11、hall11、mei11）
    /// 摆到相机正前方 anchorDistance 处、宽 anchorWidth（与回归和真机屏幕测试的「屏幕测试」档相同），
    /// 然后像识别成功一样设为 TRACKED。原有的识别链路（VuforiaTargetNarrationBinder → AppContext、TourTargetFocus、
    /// AvatarPresenter、LandmarkTitleCard、TargetFoundFeedback、TourProgress）照常响应，不用改动；清除时设为 NO_POSE。
    ///
    /// - 再选同一个地标：什么都不做（不重复打招呼、不重复提示音）；
    /// - 选另一个地标：先停讲解、把旧代表目标设为 NO_POSE，再选新的；
    /// - 「切换地标」按钮调用 SwitchLandmark()：关掉打开着的面板、清除地标，选择卡随后重新出现。
    /// 设置目标状态用反射调用 ObserverBehaviour.SetTargetStatus，与 PicoNativeTargetDriver 相同。
    /// A/C 实验（2026-10-16）：导览会话里选择卡和「离开当前地点」交给 RegionController（访问身份、选中即播、取消在途任务）；
    /// 没有会话时行为不变。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LandmarkSelector : MonoBehaviour
    {
        public static LandmarkSelector Instance { get; private set; }

        public TourRouteConfig route;
        [Tooltip("代表目标摆在相机正前方多远（米）")]
        public float anchorDistance = 0.5f;
        [Tooltip("代表目标摆好后的宽度（米）")]
        public float anchorWidth = 0.283f;

        /// <summary>当前选中的地标；没有时为空字符串。</summary>
        public string SelectedLocationId { get { return selectedId; } }
        /// <summary>当前选中地标的代表目标；没有时为 null。</summary>
        public ObserverBehaviour CurrentAnchor { get { return current; } }

        static MethodInfo setter;
        string selectedId = "";
        ObserverBehaviour current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[LandmarkSelector] 场景里有多个 LandmarkSelector，使用最后一个。");
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// 地标的代表目标：先找名字等于该站缩略图文件名、讲解数据也属于这个地标的目标；
        /// 没有就取这个地标的目标里名字（按字符序）最小的；都没有返回 null。
        /// </summary>
        public ObserverBehaviour AnchorOf(string locationId)
        {
            if (string.IsNullOrEmpty(locationId)) return null;
            var stop = route != null ? route.Find(locationId) : null;
            string preferred = stop != null && !string.IsNullOrEmpty(stop.thumbnail) ? Path.GetFileNameWithoutExtension(stop.thumbnail) : null;
            ObserverBehaviour fallback = null;
            foreach (var binder in FindObjectsOfType<VuforiaTargetNarrationBinder>())
            {
                if (!binder.isActiveAndEnabled || binder.data == null || binder.data.locationId != locationId) continue;
                var observer = binder.GetComponent<ObserverBehaviour>();
                if (observer == null || !observer.isActiveAndEnabled) continue;
                if (preferred != null && observer.TargetName == preferred) return observer;
                if (fallback == null || string.CompareOrdinal(observer.TargetName, fallback.TargetName) < 0) fallback = observer;
            }
            return fallback;
        }

        /// <summary>选择地标。不存在的地标返回 false 且不改状态；已经选中的返回 true，什么都不做。</summary>
        public bool Select(string locationId)
        {
            var anchor = AnchorOf(locationId);
            if (anchor == null)
            {
                Debug.LogWarning("[LandmarkSelector] 找不到地标「" + locationId + "」的代表目标，忽略这次选择。");
                return false;
            }
            if (locationId == selectedId && anchor == current && current.TargetStatus.Status == Status.TRACKED
                && AppContext.I != null && AppContext.I.CurrentLocationId == locationId) return true; // A/C 实验：也核对 AppContext

            if (current != null) Release();
            Place(anchor);
            selectedId = locationId;
            current = anchor;
            Debug.Log("[LandmarkSelector] 选择 " + NameOf(locationId) + "（" + anchor.TargetName + "）");
            SetStatus(anchor, Status.TRACKED);
            return true;
        }

        /// <summary>给选择卡按钮的持久化点击事件用（UnityEvent 只能接无返回值的方法）。</summary>
        public void SelectById(string locationId)
        {
            // A/C 实验：导览会话里由区域控制进入地点（同一地点幂等、立即播放讲解）。
            if (Research.ResearchSession.TourRulesActive && Research.RegionController.Instance != null)
            {
                Research.RegionController.Instance.Activate(locationId, "picker");
                return;
            }
            Select(locationId);
        }

        /// <summary>
        /// 「切换地标」按钮（2026-10-15 头显验收和整体审查后补）：
        /// - 先关掉打开着的面板。选择卡只在没有面板时出现；讲解面板关闭时停讲解，影像面板关闭时停视频。
        ///   默认设置下讲解只在讲解面板里播，不关面板的话讲解面板留着旧地标，选择卡也出不来。
        /// - 再清除地标。
        /// - 最后清掉识别反馈的冷却。10 s 冷却是给识别抖动用的；手动选择每次都是明确的操作，
        ///   切换后马上再选同一个地标也要有金色框和提示音（新手引导第 2 页这样写）。
        /// </summary>
        public void SwitchLandmark()
        {
            // A/C 实验：导览会话里就是「离开当前地点」。
            if (Research.ResearchSession.TourRulesActive && Research.RegionController.Instance != null)
            {
                Research.RegionController.Instance.Leave("user_leave");
                return;
            }
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
            Clear();
            TargetFoundFeedback.ResetCooldowns();
        }

        /// <summary>清除当前地标：停讲解，代表目标设为 NO_POSE。</summary>
        public void Clear()
        {
            if (current != null) Release();
            else if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            selectedId = "";
        }

        void Release()
        {
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            var anchor = current;
            string id = selectedId;
            current = null;
            selectedId = "";
            Debug.Log("[LandmarkSelector] 清除 " + NameOf(id));
            if (anchor != null) SetStatus(anchor, Status.NO_POSE);
        }

        /// <summary>摆到相机正前方，正对相机（与编辑器里的 TourTargetSimulator.SetStatus 相同）。</summary>
        void Place(ObserverBehaviour anchor)
        {
            var cam = Camera.main;
            if (cam == null)
            {
                Debug.LogWarning("[LandmarkSelector] 没有主相机，" + anchor.TargetName + " 留在原处。");
                return;
            }
            var c = cam.transform;
            anchor.transform.SetPositionAndRotation(c.position + c.forward * anchorDistance, Quaternion.LookRotation(c.up, -c.forward));
            var image = anchor as ImageTargetBehaviour;
            float size = image != null ? image.GetSize().x : 1f;
            if (size > 0f && anchorWidth > 0f) anchor.transform.localScale = Vector3.one * (anchorWidth / size);
        }

        static void SetStatus(ObserverBehaviour observer, Status status)
        {
            if (setter == null)
                setter = typeof(ObserverBehaviour).GetMethod("SetTargetStatus", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (setter == null)
            {
                Debug.LogError("[LandmarkSelector] ObserverBehaviour.SetTargetStatus not found; landmarks cannot be selected.");
                return;
            }
            setter.Invoke(observer, new object[] { new TargetStatus(status, status == Status.NO_POSE ? StatusInfo.NOT_OBSERVED : StatusInfo.NORMAL) });
        }

        string NameOf(string locationId)
        {
            return route != null ? route.NameOf(locationId) : locationId;
        }
    }
}

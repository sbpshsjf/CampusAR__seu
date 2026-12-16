using UnityEngine;
using Vuforia;

/// <summary>
/// Vuforia识别目标与讲解内容的绑定器
/// 负责在识别到目标时触发对应的讲解内容，丢失识别时可停止讲解
/// </summary>
[RequireComponent(typeof(ObserverBehaviour))]
public class VuforiaTargetNarrationBinder : MonoBehaviour
{
    /// <summary>
    /// 该识别目标对应的讲解数据
    /// </summary>
    public LandmarkNarration data;

    /// <summary>
    /// 丢失识别时是否停止讲解
    /// </summary>
    [Tooltip("丢失识别时是否停止讲解")]
    public bool stopOnLost = false;

    /// <summary>
    /// Vuforia识别观察者组件
    /// </summary>
    private ObserverBehaviour observer;

    /// <summary>
    /// 视频播放入口
    /// </summary>
    public PlayMediaEntry playMediaEntry;

    /// <summary>
    /// 记录当前是否处于识别状态，避免重复触发相同逻辑
    /// </summary>
    private bool isTracked = false;

    /// <summary>
    /// 初始化组件引用
    /// </summary>
    private void Awake()
    {
        // 获取Vuforia观察者组件
        observer = GetComponent<ObserverBehaviour>();

        // 尝试获取讲解数据，优先级：手动赋值 > 自身组件 > 子物体组件
        if (data == null)
            data = GetComponent<LandmarkNarration>();

        if (data == null)
            data = GetComponentInChildren<LandmarkNarration>();
    }

    /// <summary>
    /// 启用时注册识别状态变更事件
    /// </summary>
    private void OnEnable()
    {
        if (observer != null)
            observer.OnTargetStatusChanged += OnTargetStatusChanged;
    }

    /// <summary>
    /// 禁用时注销识别状态变更事件
    /// </summary>
    private void OnDisable()
    {
        if (observer != null)
            observer.OnTargetStatusChanged -= OnTargetStatusChanged;
    }

    /// <summary>
    /// 识别目标状态变更回调
    /// </summary>
    /// <param name="behaviour">触发事件的观察者组件</param>
    /// <param name="targetStatus">目标当前的识别状态</param>
    private void OnTargetStatusChanged(ObserverBehaviour behaviour, TargetStatus targetStatus)
    {
        // 判断是否成功识别（追踪中 或 扩展追踪中）
        bool found = targetStatus.Status == Status.TRACKED ||
                     targetStatus.Status == Status.EXTENDED_TRACKED;

        // 避免同一状态被重复执行
        if (found == isTracked)
            return;

        isTracked = found;

        if (found)
        {
            OnFound();
        }
        else
        {
            OnLost();
        }
    }

    /// <summary>
    /// 识别到目标时的处理
    /// </summary>
    private void OnFound()
    {
        if (data == null)
        {
            Debug.LogWarning("[VuforiaBinder] LandmarkNarration data is null.");
            return;
        }

        if (NarrationManager.Instance == null)
        {
            Debug.LogWarning("[VuforiaBinder] NarrationManager.Instance is null.");
            return;
        }

        if (AppContext.I != null)
        {
            AppContext.I.SetCurrentLocation(
                data.locationId,
                data.landmarkName,
                this
            );
        }
        else
        {
            Debug.LogWarning("[VuforiaBinder] AppContext.I is null.");
        }

        if (playMediaEntry != null)
        {
            playMediaEntry.SetCurrentData(data);
            playMediaEntry.ShowPlayButton();
        }

        NarrationManager.Instance.SetNarration(
            data.landmarkName,
            data.narrationClip,
            data.narrationText,
            data.autoPlayOnFound
        );
    }

    /// <summary>
    /// 任务 D1（2026-10-10）新增：由 SRTP.Tour.TourTargetFocus 调用，让本目标接管"当前地点"
    /// （本目标正在识别中，但不是通过"从看不见变成看得见"设置的地点）。不改变 OnFound / OnLost 原有的行为和时序。
    /// sameLandmark 为 true（同一地标的另一张目标图接手）时只换地点的归属和影像入口，
    /// 不重新设置讲解（不打断正在播放的讲解），数字人也不再打招呼；否则与识别到新目标时相同。
    /// </summary>
    public void TakeOverLocation(bool sameLandmark)
    {
        if (!sameLandmark)
        {
            OnFound();
            return;
        }

        if (data == null || AppContext.I == null)
            return;

        AppContext.I.TransferOwner(data.locationId, data.landmarkName, this);

        if (playMediaEntry != null)
        {
            playMediaEntry.SetCurrentData(data);
            playMediaEntry.ShowPlayButton();
        }
    }

    private void OnLost()
    {
        if (AppContext.I != null)
        {
            AppContext.I.ClearCurrentLocation(this);
        }

        if (stopOnLost && NarrationManager.Instance != null)
            NarrationManager.Instance.Stop();

        if (playMediaEntry != null)
        {
            playMediaEntry.HidePlayButton();
        }
    }
}
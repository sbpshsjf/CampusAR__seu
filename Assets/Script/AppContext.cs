using UnityEngine;

public class AppContext : MonoBehaviour
{
    public static AppContext I;

    // 用于发送给后端，决定检索哪一个地标的知识库
    public string CurrentLocationId = "";

    // 用于 Unity 界面展示的地标中文名称
    public string CurrentLandmarkName = "";

    // 记录当前地标由哪个 Vuforia 识别目标设置。
    // 用于防止旧目标的 OnLost 清掉新目标的数据。
    private VuforiaTargetNarrationBinder currentOwner;

    /// <summary>
    /// 任务 D1（2026-10-10）新增：当前地点由哪个识别目标设置（只读）。没有地点时为 null。
    /// </summary>
    public VuforiaTargetNarrationBinder CurrentOwner { get { return currentOwner; } }

    private void Awake()
    {
        if (I != null && I != this)
        {
            Destroy(gameObject);
            return;
        }

        I = this;
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>
    /// 设置当前识别到的地标。
    /// locationId 用于后端知识库检索；
    /// landmarkName 用于 Unity 导览界面展示。
    /// </summary>
    public void SetCurrentLocation(
        string locationId,
        string landmarkName,
        VuforiaTargetNarrationBinder owner)
    {
        CurrentLocationId = locationId ?? "";
        CurrentLandmarkName = landmarkName ?? "";
        currentOwner = owner;

        GuideAvatarController.OnLocationFound(CurrentLocationId, CurrentLandmarkName,
            owner != null ? owner.transform : null);

        Debug.Log(
            "[AppContext] Set Current Location => " +
            "locationId: " + CurrentLocationId +
            ", landmarkName: " + CurrentLandmarkName
        );
    }

    /// <summary>
    /// 任务 D1（2026-10-10）新增：同一地标的另一张目标图接手当前地点（由 SRTP.Tour.TourTargetFocus 调用）。
    /// 只换 owner（当前目标刚丢失、地点刚被清空时一并恢复地点），
    /// 不调用 GuideAvatarController.OnLocationFound：数字人不再打一次招呼。
    /// </summary>
    public void TransferOwner(
        string locationId,
        string landmarkName,
        VuforiaTargetNarrationBinder owner)
    {
        CurrentLocationId = locationId ?? "";
        CurrentLandmarkName = landmarkName ?? "";
        currentOwner = owner;

        Debug.Log(
            "[AppContext] Transfer Owner => " +
            "locationId: " + CurrentLocationId +
            ", landmarkName: " + CurrentLandmarkName +
            ", target: " + (owner != null ? owner.name : "null")
        );
    }

    /// <summary>
    /// 只有当前 owner 与传入的 owner 相同，才允许清空。
    /// 防止旧识别目标丢失时清空新识别目标的信息。
    /// </summary>
    public void ClearCurrentLocation(VuforiaTargetNarrationBinder owner)
    {
        if (currentOwner != owner)
            return;

        Debug.Log(
            "[AppContext] Clear Current Location => " +
            "locationId: " + CurrentLocationId +
            ", landmarkName: " + CurrentLandmarkName
        );

        CurrentLocationId = "";
        CurrentLandmarkName = "";
        currentOwner = null;
        GuideAvatarController.OnLocationLost(owner != null ? owner.transform : null);
    }
}
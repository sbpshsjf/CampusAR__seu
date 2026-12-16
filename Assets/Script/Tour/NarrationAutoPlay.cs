using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// "识别后自动讲解"开关（TourSettings.AutoNarrateOnFound）的执行者。
    /// 开关打开时，在运行期把每个地标的 LandmarkNarration.autoPlayOnFound 当作 true；
    /// 真正触发播放的仍然是既有的 VuforiaTargetNarrationBinder → NarrationManager.SetNarration(..., autoPlay)，
    /// 所以行为与在场景里勾上 autoPlayOnFound 完全相同。开关关闭时恢复场景里原本的勾选。
    /// 只改运行时的内存值，不写回场景。
    /// A/C 实验（2026-10-16）：导览会话里一律当作关（选中地点后由 RegionController 播放讲解，开关在设置面板里也隐藏了）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NarrationAutoPlay : MonoBehaviour
    {
        LandmarkNarration[] landmarks;
        bool[] authored; // 场景里原本的勾选

        void Awake()
        {
            landmarks = FindObjectsOfType<LandmarkNarration>(true);
            authored = new bool[landmarks.Length];
            for (int i = 0; i < landmarks.Length; i++) authored[i] = landmarks[i].autoPlayOnFound;
        }

        void OnEnable()
        {
            TourSettings.Changed += Apply;
            Research.ResearchSession.Started += OnSession;
            Research.ResearchSession.Ended += OnSession;
            Apply();
        }

        void OnDisable()
        {
            TourSettings.Changed -= Apply;
            Research.ResearchSession.Started -= OnSession;
            Research.ResearchSession.Ended -= OnSession;
            Apply(false);
        }

        void OnSession(Research.ResearchSession session)
        {
            Apply();
        }

        void Apply()
        {
            Apply(TourSettings.AutoNarrateOnFound && !Research.ResearchSession.TourRulesActive);
        }

        void Apply(bool on)
        {
            for (int i = 0; i < landmarks.Length; i++)
                if (landmarks[i] != null) landmarks[i].autoPlayOnFound = authored[i] || on;
        }
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 完成总结（任务 8）：4 枚印章、到访数、听完讲解数、挑战正确率，「重新开始」（原地二次确认）。
    /// 第一次集齐全部地标时由 TourProgress 自动打开一次；之后从进度页的「查看总结」打开（PanelManager 的 summary 入口）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TourSummaryPanel : MonoBehaviour
    {
        public UITheme theme;
        public TourRouteConfig route;
        public Image[] stamps = new Image[0];
        public TMP_Text[] stampNames = new TMP_Text[0];
        public TMP_Text visitedValue;
        public TMP_Text narrationValue;
        public TMP_Text challengeValue;
        public Button restartButton;
        public GameObject confirmGroup;
        public Button confirmButton;
        public Button cancelButton;
        public float confirmSeconds = 5f;
        public string noChallengeText = "暂无";

        public bool Confirming { get; private set; }
        float confirmUntil;

        void OnEnable()
        {
            TourProgress.Changed += Refresh;
            CancelConfirm();
            Refresh();
        }

        void OnDisable()
        {
            TourProgress.Changed -= Refresh;
        }

        void Update()
        {
            if (Confirming && Time.unscaledTime >= confirmUntil) CancelConfirm();
        }

        public void OnRestartClicked()
        {
            Confirming = true;
            confirmUntil = Time.unscaledTime + confirmSeconds;
            ApplyConfirm();
        }

        public void OnConfirmRestartClicked()
        {
            if (TourProgress.Instance != null) TourProgress.Instance.ResetProgress();
            CancelConfirm();
            if (PanelManager.Instance != null && PanelManager.Instance.IsOpen(PanelManager.SummaryId)) PanelManager.Instance.CloseCurrent();
            else gameObject.SetActive(false);
        }

        public void OnCancelRestartClicked() { CancelConfirm(); }

        void CancelConfirm()
        {
            Confirming = false;
            ApplyConfirm();
        }

        void ApplyConfirm()
        {
            if (confirmGroup != null) confirmGroup.SetActive(Confirming);
            if (restartButton != null) restartButton.gameObject.SetActive(!Confirming);
        }

        /// <summary>挑战正确率的显示文字：「83%（10/12）」，没有完成过挑战时为「暂无」。</summary>
        public static string ChallengeText(int correct, int total, string none)
        {
            if (total <= 0) return none;
            return Mathf.RoundToInt(100f * correct / total) + "%（" + correct + "/" + total + "）";
        }

        public void Refresh()
        {
            if (route == null) return;
            var progress = TourProgress.Instance;
            int total = route.Count;
            for (int i = 0; i < total; i++)
            {
                var stop = route.stops[i];
                var landmark = progress != null ? progress.Get(stop.locationId) : null;
                bool visited = landmark != null && landmark.visited;
                if (i < stamps.Length && stamps[i] != null)
                {
                    stamps[i].sprite = visited ? stop.stamp : route.emptyStamp;
                    var color = visited || theme == null ? Color.white : theme.secondaryTextColor;
                    if (!visited) color.a = 0.7f;
                    stamps[i].color = color;
                }
                if (i < stampNames.Length && stampNames[i] != null) stampNames[i].text = route.NameOf(stop.locationId);
            }
            int correct = 0, questions = 0;
            if (progress != null) progress.ChallengeTotals(out correct, out questions);
            if (visitedValue != null) visitedValue.text = (progress != null ? progress.VisitedCount : 0) + " / " + total;
            if (narrationValue != null) narrationValue.text = (progress != null ? progress.NarrationDoneCount : 0) + " / " + total;
            if (challengeValue != null) challengeValue.text = ChallengeText(correct, questions, noChallengeText);
        }
    }
}

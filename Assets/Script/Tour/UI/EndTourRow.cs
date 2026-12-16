using SRTP.Tour.Research;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 设置面板里的「结束参观」一行（A/C 实验，2026-10-16，草图 ⑨）：研究会话里代替「识别后自动讲解」。
    /// 点「结束参观」后这一行变成「确定结束本次参观？［结束］［取消］」，confirmSeconds 秒不点恢复原样；点「结束」才结束会话、回到开始页。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EndTourRow : MonoBehaviour
    {
        public Button endButton;
        [Tooltip("平时显示的说明（确认时隐藏）")]
        public GameObject note;
        public GameObject confirmGroup;
        public Button confirmButton;
        public Button cancelButton;
        public float confirmSeconds = 5f;

        [Header("A/B/C 实验：练习时换文字")]
        [Tooltip("这一行左边的名称（参观 / 练习）")]
        public TMP_Text rowLabel;
        [Tooltip("「结束参观」按钮上的文字")]
        public TMP_Text endLabel;
        [Tooltip("确认时的问句")]
        public TMP_Text confirmText;

        public const string EndTourText = "结束参观", EndPracticeText = "结束练习", ConfirmTourText = "确定结束本次参观？", ConfirmPracticeText = "确定结束练习？";
        public const string ReasonUserEnd = "user_end", ReasonEndPractice = "end_practice";

        static bool Practice
        {
            get { var s = ResearchSession.Current; return s != null && s.IsPractice; }
        }

        public bool Confirming { get; private set; }
        float confirmUntil;

        void OnEnable()
        {
            SetConfirming(false);
            bool practice = Practice;
            if (rowLabel != null) rowLabel.text = practice ? "练习" : "参观";
            if (endLabel != null) endLabel.text = practice ? EndPracticeText : EndTourText;
            if (confirmText != null) confirmText.text = practice ? ConfirmPracticeText : ConfirmTourText;
        }

        void Update()
        {
            if (Confirming && Time.unscaledTime >= confirmUntil) SetConfirming(false);
        }

        public void OnEndClicked()
        {
            confirmUntil = Time.unscaledTime + confirmSeconds;
            SetConfirming(true);
        }

        public void OnCancel()
        {
            SetConfirming(false);
        }

        public void OnConfirm()
        {
            if (!Confirming) return;
            SetConfirming(false);
            if (ResearchFlow.Instance != null) ResearchFlow.Instance.EndSession(Practice ? ReasonEndPractice : ReasonUserEnd);
        }

        void SetConfirming(bool on)
        {
            Confirming = on;
            if (confirmGroup != null && confirmGroup.activeSelf != on) confirmGroup.SetActive(on);
            if (endButton != null && endButton.gameObject.activeSelf == on) endButton.gameObject.SetActive(!on);
            if (note != null && note.activeSelf == on) note.SetActive(!on);
        }
    }
}

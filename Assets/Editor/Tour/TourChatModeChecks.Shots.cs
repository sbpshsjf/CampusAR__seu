#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>叮东对话问答：实拍截图（只在带截图运行时截，平时不做事）。与草稿 1 对照：菜单收起 / 展开、对话空闲 / 正在听 / 回答 / 失败。</summary>
    static partial class TourChatModeChecks
    {
        static IEnumerator RunChatShots(List<string> report)
        {
            if (TourEditorRegression.CurrentShotDir == null) yield break;
            ResearchTestKit.ResetAll();
            var qa = Object.FindObjectOfType<QAPanelController>(true);
            var view = QuestionRoot().GetComponent<QAPanelView>();
            var chat = view.GetComponent<ChatModeView>();
            var manager = PanelManager.Instance;
            var nav = NavMenu.Instance;
            var door = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "hall11");
            bool mock = qa.useMockResponse;
            qa.useMockResponse = false;
            var sim = QALocalVoiceInput.Simulation;
            string simText = sim.text;
            var server = new TourABCChecks.FakeRagflowServer();
            try
            {
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0"));
                TourTargetSimulator.SetStatus(door, Vuforia.Status.TRACKED, 0.5f, 0.283f);
                yield return TourEditorRegression.Seconds(1.0);
                nav.State.Close();
                yield return TourEditorRegression.Frames(6);
                yield return TourEditorRegression.Seconds(0.4);
                TourEditorRegression.PanelShot("900_对话问答_01_菜单收起");
                nav.OnMenuClicked();
                yield return TourEditorRegression.Frames(6);
                yield return TourEditorRegression.Seconds(0.4);
                TourEditorRegression.PanelShot("901_对话问答_02_菜单展开");

                manager.OnNavClicked(PanelManager.QaId);
                for (var w = Stopwatch.StartNew(); Waiting(() => chat.Ready, w, 4000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Seconds(0.8);
                TourEditorRegression.PanelShot("902_对话问答_03_对话空闲");

                sim.text = "大礼堂是谁设计的";
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(1.2);
                TourEditorRegression.PanelShot("903_对话问答_04_正在听");
                view.voiceButton.onClick.Invoke();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Answered, w, 6000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Seconds(0.6);
                TourEditorRegression.PanelShot("904_对话问答_05_回答");
                if (view.speech != null) view.speech.Stop("test");

                server.QaMode = "http500";
                TourEditorRegression.BeginExpectedErrors("[QA]");
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.8);
                view.voiceButton.onClick.Invoke();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Failed, w, 6000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Seconds(0.4);
                TourEditorRegression.EndExpectedErrors();
                TourEditorRegression.PanelShot("905_对话问答_07_失败");
            }
            finally
            {
                TourEditorRegression.EndExpectedErrors();
                sim.text = simText;
                if (manager.CurrentId.Length > 0) manager.CloseCurrent();
                server.Dispose();
                QAServerConfig.PathOverride = null;
                QAServerConfig.Apply(true);
                qa.useMockResponse = mock;
                foreach (var o in TourTargetSimulator.EnabledObservers()) TourTargetSimulator.SetStatus(o, Vuforia.Status.NO_POSE, 0.5f, 0.283f);
                ResearchTestKit.ResetAll();
            }
            for (int i = 0; i < 300 && AvatarPresenter.Instance.InChat; i++) yield return TourEditorRegression.Frames(1);
        }
    }
}
#endif

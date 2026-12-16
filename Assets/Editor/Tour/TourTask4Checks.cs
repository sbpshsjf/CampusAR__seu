#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 4 登记到一键回归里的检查：导航按钮在"未识别 / 识别 door8 / 识别 hall11"下的可用状态和提示、
    /// "讲解"按钮开关讲解面板（任务 5 起）、空闲时视野中心留空。面板互斥和各面板状态下的可点击性在
    /// TourEditorRegression.PanelStates 里。
    /// </summary>
    static class TourTask4Checks
    {
        const float SimDistance = 0.5f;
        const float SimWidth = 0.283f;
        const float ClearHalfHeight = 350f; // 路线第 2.6 节：视野中心约 ±10°（2 m 处约 ±350）不操作时留空

        static readonly string[] Ids =
        {
            PanelManager.NarrationId, PanelManager.QaId, PanelManager.QuizId,
            // 任务 12：导航栏最后一个按钮从「帮助」换成「设置」（同样始终可用）。
            PanelManager.MediaId, PanelManager.ProgressId, PanelManager.SettingsId,
        };

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务4 导航按钮状态、提示与讲解开关", Navigation);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务4 " + title, problems);
        }

        static IEnumerator Navigation(List<string> report)
        {
            var manager = PanelManager.Instance;
            var canvas = Object.FindObjectOfType<Canvas>();
            var observers = TourTargetSimulator.EnabledObservers();
            var door = observers.FirstOrDefault(o => o.TargetName == "door8");
            var hall = observers.FirstOrDefault(o => o.TargetName == "hall11");
            if (manager == null || canvas == null || door == null || hall == null)
            {
                report.Add(Line(false, "导航", new[] { "缺少 PanelManager / Canvas / door8 / hall11" }));
                yield break;
            }

            // ---- 未识别：讲解、挑战、影像禁用并提示（挑战：2026-10-10 用户要求，以前可点、点了只出提示）；问答、进度、设置始终可用（任务 8 起，之前是占位禁用；任务 12 起「帮助」换成「设置」）。
            yield return TourEditorRegression.Frames(3);
            // RAGFlow 接入（2026-10-08）时发现：各检查的顺序不固定，紧接在关掉问答面板的检查（例如任务 11）之后运行时，
            // 面板 0.2 s 的关闭动画还没放完，下面的"视野中心留空"会误报。等动画放完；真正没关的面板仍然会被查出来。
            yield return TourEditorRegression.Seconds(0.4);
            report.Add(NavState(manager, "未识别", false, true, false, false, true, true));
            report.Add(Line(manager.CurrentHint == manager.needLocationHint && manager.hintText != null && manager.hintText.text == manager.needLocationHint,
                "未识别时提示「" + manager.needLocationHint + "」", new[] { "提示=" + manager.CurrentHint }));
            report.Add(IdleCenterClear(canvas, "未识别"));
            report.Add(StatusBar(canvas, false));

            // 没有地标时"挑战"按钮是灰的（点不动）；就算直接调用入口，也不开面板，只给提示。
            manager.OnNavClicked(PanelManager.QuizId);
            yield return TourEditorRegression.Frames(3);
            report.Add(Line(manager.CurrentId == "" && manager.CurrentHint == manager.needLocationHint, "未识别时「挑战」禁用；直接调用入口也不开面板、只给提示",
                new[] { "CurrentId=" + manager.CurrentId + " 提示=" + manager.CurrentHint }));

            // 禁用的按钮点了没有反应（HandRay 的点击最终走 Button.OnPointerClick，不可交互时不触发 onClick）。
            var narrationButton = manager.entries.First(e => e.id == PanelManager.NarrationId).navButton;
            var source = NarrationManager.Instance != null ? NarrationManager.Instance.audioSource : null;
            UnityEngine.EventSystems.ExecuteEvents.Execute(narrationButton.gameObject,
                new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current), UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(source != null && !source.isPlaying, "未识别时点「讲解」不播放"));

            // ---- 识别 door8：有讲解、没有视频。任务 10 起「影像」里有今昔图册，没有视频的地标也可用（只有图册），不再提示"暂无影像"。
            TourTargetSimulator.SetStatus(door, Status.TRACKED, SimDistance, SimWidth);
            yield return TourEditorRegression.Seconds(0.4);
            report.Add(NavState(manager, "识别 door8（没有视频，只有图册）", true, true, true, true, true, true));
            report.Add(Line(manager.CurrentHint == "", "识别 door8 时没有提示（任务 10 之前是「" + manager.noVideoHint + "」）", new[] { "提示=" + manager.CurrentHint }));
            report.Add(IdleCenterClear(canvas, "识别 door8"));
            report.Add(StatusBar(canvas, true));

            // 讲解（任务 5 起）：点导航按钮打开讲解面板并开始播放；再点一次关闭面板。走真实的点击事件。
            // 任务 D1（2026-10-10，用户要求）起离开讲解面板就停止讲解（以前是关面板后讲解继续播）。
            // 播放、暂停、继续、重播在面板里，由任务 5 的检查覆盖；这里只看导航按钮。
            var problems = new List<string>();
            var player = canvas.GetComponentInChildren<NarrationPlayerUI>(true);
            if (source == null) problems.Add("NarrationManager 没有 AudioSource");
            else if (player == null || player.playButton == null) problems.Add("找不到讲解面板的播放按钮");
            else
            {
                Click(narrationButton);
                yield return TourEditorRegression.Seconds(0.6);
                if (manager.CurrentId != PanelManager.NarrationId) problems.Add("第一次点击后讲解面板没有打开");
                if (!source.isPlaying) problems.Add("第一次点击后没有播放");
                Click(narrationButton);
                yield return TourEditorRegression.Seconds(0.5);
                if (manager.CurrentId != "") problems.Add("第二次点击后面板没有关闭");
                if (source.isPlaying || NarrationPlayback.State != NarrationState.Ready) problems.Add("关闭面板后讲解没有停止：" + NarrationPlayback.State);

                // 重新打开：从头播放；面板开着时目标丢失，讲解继续、导航按钮保持可用（用来关面板）。
                Click(narrationButton);
                yield return TourEditorRegression.Seconds(0.5);
                if (manager.CurrentId != PanelManager.NarrationId) problems.Add("重新点「讲解」没有打开面板");
                if (!source.isPlaying) problems.Add("重新打开面板后没有播放");
                else if (source.time > 1.5f) problems.Add("重新打开面板后没有从头播：" + source.time.ToString("0.00") + " s");
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.3);
                if (!source.isPlaying) problems.Add("面板开着时目标丢失，讲解停了");
                if (!narrationButton.interactable) problems.Add("面板开着、讲解在播时按钮被禁用了");

                // 在面板里暂停后关掉面板：暂停着的讲解也停止；没有地标时按钮回到禁用态。
                Click(player.playButton);
                yield return TourEditorRegression.Seconds(0.3);
                if (source.isPlaying) problems.Add("面板里点「暂停」后还在播");
                Click(narrationButton);
                yield return TourEditorRegression.Seconds(0.5);
                if (manager.CurrentId != "") problems.Add("暂停后点导航按钮没有关闭面板");
                if (NarrationPlayback.State != NarrationState.Ready) problems.Add("暂停后关闭面板，讲解没有停止：" + NarrationPlayback.State);
                if (narrationButton.interactable) problems.Add("讲解停止、面板关闭且没有地标时，按钮仍然可用");

                // 切到别的面板也算离开讲解面板：讲解停止。
                TourTargetSimulator.SetStatus(door, Status.TRACKED, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.3);
                Click(narrationButton);
                yield return TourEditorRegression.Seconds(0.5);
                if (!source.isPlaying) problems.Add("再次识别后点「讲解」没有播放");
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                if (manager.CurrentId != PanelManager.QaId) problems.Add("问答面板没有打开：CurrentId=" + manager.CurrentId);
                if (source.isPlaying || NarrationPlayback.State != NarrationState.Ready) problems.Add("切到问答面板后讲解没有停止：" + NarrationPlayback.State);
                manager.CloseCurrent();
            }
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            manager.CloseCurrent();
            report.Add(Line(problems.Count == 0, "「讲解」按钮：打开面板并播放；关闭面板或切到别的面板时讲解停止（任务 D1），重新打开从头播；面板开着时目标丢失讲解继续、按钮可用", problems));
            TourTargetSimulator.SetStatus(door, Status.NO_POSE, SimDistance, SimWidth);
            yield return TourEditorRegression.Seconds(0.5);

            // ---- 识别 hall11：有视频。打开影像时讲解暂停。
            TourTargetSimulator.SetStatus(hall, Status.TRACKED, SimDistance, SimWidth);
            yield return TourEditorRegression.Seconds(0.4);
            report.Add(NavState(manager, "识别 hall11（有视频）", true, true, true, true, true, true));
            report.Add(Line(manager.CurrentHint == "", "识别 hall11 时没有提示", new[] { "提示=" + manager.CurrentHint }));

            problems = new List<string>();
            Click(narrationButton); // 打开讲解面板并开始播放
            yield return TourEditorRegression.Seconds(0.6);
            if (source != null && !source.isPlaying) problems.Add("打开影像之前讲解没有在播");
            Click(manager.entries.First(e => e.id == PanelManager.MediaId).navButton);
            yield return TourEditorRegression.Seconds(0.6);
            if (manager.CurrentId != PanelManager.MediaId) problems.Add("影像面板没有打开");
            if (source != null && source.isPlaying) problems.Add("打开影像后讲解还在播放");
            Click(manager.entries.First(e => e.id == PanelManager.MediaId).navButton); // 再点一次是关闭
            yield return TourEditorRegression.Seconds(0.4);
            if (manager.CurrentId != "") problems.Add("再点「影像」没有关闭面板");
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            report.Add(Line(problems.Count == 0, "打开影像时暂停讲解；再点一次导航按钮关闭面板", problems));

            TourTargetSimulator.SetStatus(hall, Status.NO_POSE, SimDistance, SimWidth);
            yield return TourEditorRegression.Seconds(0.3);
            report.Add(NavState(manager, "目标丢失后", false, true, false, false, true, true));
        }

        static void Click(Button button)
        {
            var events = UnityEngine.EventSystems.EventSystem.current;
            UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject,
                new UnityEngine.EventSystems.PointerEventData(events) { pointerId = UIFeedback.RightPointerId },
                UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
        }

        static string NavState(PanelManager manager, string state, params bool[] expected)
        {
            var problems = new List<string>();
            for (int i = 0; i < Ids.Length; i++)
            {
                var entry = manager.entries.FirstOrDefault(e => e.id == Ids[i]);
                if (entry == null || entry.navButton == null) { problems.Add(Ids[i] + " 没有导航按钮"); continue; }
                if (entry.navButton.interactable != expected[i]) problems.Add(entry.navButton.name + (entry.navButton.interactable ? " 可用" : " 禁用") + "，应为" + (expected[i] ? "可用" : "禁用"));
                if (entry.icon == null || entry.label == null || !entry.icon.isActiveAndEnabled || string.IsNullOrEmpty(entry.label.text)) problems.Add(entry.navButton.name + " 缺少图标或文字");
            }
            string summary = string.Join(" ", Ids.Select((id, i) => id + "=" + (expected[i] ? "可用" : "禁用")));
            return Line(problems.Count == 0, "导航按钮状态（" + state + "）：" + summary, problems);
        }

        /// <summary>没有面板打开时，Canvas 中心 ±350 的水平带里没有正在显示的 UI。</summary>
        static string IdleCenterClear(Canvas canvas, string state)
        {
            var corners = new Vector3[4];
            var inside = new List<string>();
            foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(false))
            {
                if (!graphic.isActiveAndEnabled || graphic.canvasRenderer.GetAlpha() <= 0f) continue;
                var text = graphic as TMPro.TMP_Text;
                if (text != null && string.IsNullOrEmpty(text.text)) continue;
                graphic.rectTransform.GetWorldCorners(corners);
                float min = canvas.transform.InverseTransformPoint(corners[0]).y;
                float max = canvas.transform.InverseTransformPoint(corners[2]).y;
                if (max > -ClearHalfHeight && min < ClearHalfHeight) inside.Add(graphic.name);
            }
            return Line(inside.Count == 0, "空闲时视野中心 ±" + ClearHalfHeight + " 没有 UI（" + state + "）", inside);
        }

        /// <summary>地标手动选择（2026-10-15）起：没有地标时右边是「请在下方选择地标」，有地标时换成「切换地标」按钮、状态文字隐藏。</summary>
        static string StatusBar(Canvas canvas, bool found)
        {
            var bar = canvas.GetComponentInChildren<TourStatusBar>(false);
            var problems = new List<string>();
            if (bar == null) problems.Add("没有 TourStatusBar");
            else
            {
                bool textShown = bar.statusText != null && bar.statusText.gameObject.activeSelf;
                bool buttonShown = bar.switchButton != null && bar.switchButton.gameObject.activeSelf;
                if (found)
                {
                    if (!buttonShown) problems.Add("没有显示「切换地标」按钮");
                    if (textShown) problems.Add("状态文字还在：" + bar.statusText.text);
                }
                else
                {
                    if (!textShown || bar.statusText.text != "请在下方选择地标") problems.Add("状态文字=" + (bar.statusText != null ? bar.statusText.text : "空") + (textShown ? "" : "（隐藏）"));
                    if (buttonShown) problems.Add("没有地标时显示了「切换地标」按钮");
                }
                if (bar.locationPlaceholder == null || bar.locationPlaceholder.activeSelf == found) problems.Add("占位文字显示状态不对");
                float y = canvas.transform.InverseTransformPoint(bar.transform.position).y;
                if (y < 450f || y > 550f) problems.Add("状态条 y=" + y.ToString("0"));
            }
            return Line(problems.Count == 0, found ? "顶部状态条显示「切换地标」按钮、隐藏状态文字" : "顶部状态条显示「请在下方选择地标」", problems);
        }
    }
}
#endif

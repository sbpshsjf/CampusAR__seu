#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 3 登记到一键回归里的检查：按钮规格、装饰图形的 raycastTarget、
    /// 用 pointerId 1001 / 1002 模拟手柄射线事件时 UIFeedback 的响应、UIPanelAnimator 的开合。
    /// </summary>
    static class TourTask3Checks
    {
        const float ScaleTolerance = 0.005f;

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务3 按钮规格（字号、高度、反馈组件）", ButtonSpec);
            TourEditorRegression.RegisterRoutine("任务3 装饰图形不接收射线", DecorativeRaycasts);
            TourEditorRegression.RegisterRoutine("任务3 UIFeedback 响应手柄事件", FeedbackEvents);
            TourEditorRegression.RegisterRoutine("任务3 UIPanelAnimator 开合", PanelAnimator);
        }

        static string Line(bool ok, string title, params string[] problems)
        {
            return TourLandmarkRules.Line(ok, "任务3 " + title, problems);
        }

        /// <summary>所有按钮（含未激活的）：文字 ≥ 32 号、高度 ≥ 64、带启用的 UIFeedback、ImmersiveUIButton 已停用。</summary>
        static IEnumerator ButtonSpec(List<string> report)
        {
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            if (canvas == null || theme == null)
            {
                report.Add(Line(false, "按钮规格", "找不到 Canvas 或主题文件 " + ApplyTourTheme.ThemePath));
                yield break;
            }

            var buttons = canvas.GetComponentsInChildren<Button>(true);
            var small = new List<string>();
            var low = new List<string>();
            var feedbackProblems = new List<string>();
            foreach (var button in buttons)
            {
                // 叮东对话问答（2026-10-25）：圆形「菜单 / ✕」和气泡里的小按钮（翻页、停止 / 朗读）按草稿 1（用户确认）做小，不按 32 号 / 64 高
                bool exempt = ApplyTourTheme.RoundButtons.Contains(button.name) || ApplyTourTheme.CompactButtons.Contains(button.name);
                var labels = button.GetComponentsInChildren<TMP_Text>(true);
                if (exempt) labels = new TMP_Text[0];
                if (labels.Length == 0 && !exempt) small.Add(button.name + " 没有文字");
                foreach (var label in labels)
                {
                    float size = label.enableAutoSizing ? label.fontSizeMin : label.fontSize;
                    if (size < theme.buttonLabelSize - 0.01f) small.Add(button.name + "=" + size.ToString("0.#"));
                }
                foreach (var legacy in button.GetComponentsInChildren<Text>(true))
                    if (legacy.fontSize < theme.buttonLabelSize) small.Add(button.name + "(Text)=" + legacy.fontSize);

                float height = ((RectTransform)button.transform).rect.height;
                if (!exempt && height < theme.minButtonHeight - 0.01f) low.Add(button.name + "=" + height.ToString("0.#"));

                var feedback = button.GetComponent<UIFeedback>();
                var legacyScale = button.GetComponent<ImmersiveUIButton>();
                if (feedback == null || !feedback.enabled) feedbackProblems.Add(button.name + " 没有启用的 UIFeedback");
                else if (feedback.theme == null || feedback.theme.hoverClip == null || feedback.theme.clickClip == null) feedbackProblems.Add(button.name + " 的主题或音效为空");
                if (legacyScale != null && legacyScale.enabled && feedback != null && feedback.enabled && feedback.scaleOnHover)
                    feedbackProblems.Add(button.name + " 上 ImmersiveUIButton 和 UIFeedback 的缩放同时启用");
            }
            report.Add(Line(small.Count == 0, "按钮文字 ≥ " + theme.buttonLabelSize + " 号（" + buttons.Length + " 个按钮，含未激活）", small.ToArray()));
            report.Add(Line(low.Count == 0, "按钮高度 ≥ " + theme.minButtonHeight + "（" + buttons.Length + " 个按钮）", low.ToArray()));
            report.Add(Line(feedbackProblems.Count == 0, "每个按钮有 UIFeedback，缩放不与 ImmersiveUIButton 叠加", feedbackProblems.ToArray()));

            var narrow = buttons.Where(b => ((RectTransform)b.transform).rect.width < theme.minButtonWidth - 0.01f)
                .Select(b => b.name + "=" + ((RectTransform)b.transform).rect.width.ToString("0")).ToList();
            if (narrow.Count > 0) report.Add("INFO 任务3 宽度小于 " + theme.minButtonWidth + " 的按钮（布局留给任务 4）：" + string.Join("、", narrow));
        }

        /// <summary>接收射线的图形只能是：按钮 / 输入框的底图，或全屏模态面板的底图。</summary>
        static IEnumerator DecorativeRaycasts(List<string> report)
        {
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            if (canvas == null) { report.Add(Line(false, "装饰图形", "找不到 Canvas")); yield break; }
            var allowed = new HashSet<Graphic>();
            foreach (var selectable in canvas.GetComponentsInChildren<Selectable>(true))
                if (selectable.targetGraphic != null) allowed.Add(selectable.targetGraphic);
            var extra = canvas.GetComponentsInChildren<Graphic>(true)
                // TMP_SelectionCaret 是输入框在运行时自己生成的光标，位于输入框内部，不在场景文件里。
                .Where(g => g.raycastTarget && !allowed.Contains(g) && !ApplyTourTheme.IsModalPanel(g.name) && !(g is TMP_SelectionCaret))
                .Select(g => TourLandmarkRules.PathOf(g.transform)).ToList();
            report.Add(Line(extra.Count == 0, "装饰性的 Image / Text 已关闭 raycastTarget", extra.ToArray()));
        }

        /// <summary>
        /// 按 PicoRuntimeBridge.HandRay 的事件顺序（进入 → 按下 → 抬起 → 点击 → 离开），分别用左手 1001、右手 1002
        /// 点一个临时按钮：悬停和点击音效各触发一次，震动走到"没有设备，跳过"的分支并选对了手，
        /// 悬停放大到 1.05，按钮自己的 onClick 正好触发一次。
        /// 然后给当前可见的每个真实按钮发悬停事件；点击只直接调用 UIFeedback，不经过 Button，所以不会触发联网或录音。
        /// </summary>
        static IEnumerator FeedbackEvents(List<string> report)
        {
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            var raycaster = canvas != null ? canvas.GetComponent<GraphicRaycaster>() : null;
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            if (raycaster == null || canvas.worldCamera == null || EventSystem.current == null || theme == null)
            {
                report.Add(Line(false, "UIFeedback", "Canvas / GraphicRaycaster / worldCamera / EventSystem / 主题缺失"));
                yield break;
            }

            // 临时按钮放在 Canvas 中央最上层，回归结束前销毁。它不是 Canvas，也不保存进场景。
            var go = new GameObject("Task3 Temp Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(240f, 80f);
            rect.anchoredPosition = Vector2.zero;
            go.GetComponent<Image>().sprite = theme.roundSprite;
            var feedback = go.AddComponent<UIFeedback>();
            feedback.theme = theme;
            int clicks = 0;
            go.GetComponent<Button>().onClick.AddListener(() => clicks++);
            yield return TourEditorRegression.Frames(2);

            int[] ids = { UIFeedback.LeftPointerId, UIFeedback.RightPointerId };
            XRNode[] nodes = { XRNode.LeftHand, XRNode.RightHand };
            for (int i = 0; i < ids.Length; i++)
            {
                var problems = new List<string>();
                var pointer = new PointerEventData(EventSystem.current) { pointerId = ids[i] };
                pointer.position = canvas.worldCamera.WorldToScreenPoint(rect.TransformPoint(rect.rect.center));
                var hits = new List<RaycastResult>();
                raycaster.Raycast(pointer, hits);
                var target = hits.Count > 0 ? hits[0].gameObject : null;
                if (target != go) problems.Add("射线命中的是 " + (target != null ? target.name : "无"));
                else
                {
                    int hover = UIFeedback.HoverSoundCount, click = UIFeedback.ClickSoundCount;
                    int sent = UIFeedback.HapticSentCount, skipped = UIFeedback.HapticSkippedCount;
                    int clicksBefore = clicks;

                    var hoverHandler = ExecuteEvents.GetEventHandler<IPointerEnterHandler>(target);
                    ExecuteEvents.Execute(hoverHandler, pointer, ExecuteEvents.pointerEnterHandler);
                    yield return TourEditorRegression.Seconds(0.25);
                    if (UIFeedback.HoverSoundCount != hover + 1) problems.Add("悬停音效触发 " + (UIFeedback.HoverSoundCount - hover) + " 次");
                    if (Mathf.Abs(go.transform.localScale.x - theme.hoverScale) > ScaleTolerance) problems.Add("悬停缩放=" + go.transform.localScale.x.ToString("0.000"));

                    var pressHandler = ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerDownHandler);
                    var clickHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(target);
                    yield return TourEditorRegression.Seconds(0.25);
                    if (Mathf.Abs(go.transform.localScale.x - theme.pressScale) > ScaleTolerance) problems.Add("按下缩放=" + go.transform.localScale.x.ToString("0.000"));

                    if (pressHandler != null) ExecuteEvents.Execute(pressHandler, pointer, ExecuteEvents.pointerUpHandler);
                    if (clickHandler != null) ExecuteEvents.Execute(clickHandler, pointer, ExecuteEvents.pointerClickHandler);
                    if (clickHandler != go) problems.Add("点击处理者是 " + (clickHandler != null ? clickHandler.name : "无"));
                    if (clicks != clicksBefore + 1) problems.Add("onClick 触发 " + (clicks - clicksBefore) + " 次，应为 1 次");
                    if (UIFeedback.ClickSoundCount != click + 1) problems.Add("点击音效触发 " + (UIFeedback.ClickSoundCount - click) + " 次");
                    int sentNow = UIFeedback.HapticSentCount - sent, skippedNow = UIFeedback.HapticSkippedCount - skipped;
                    if (sentNow + skippedNow != 1) problems.Add("震动分支执行 " + (sentNow + skippedNow) + " 次");
                    else if (UIFeedback.LastHapticNode != nodes[i]) problems.Add("震动选中的是 " + UIFeedback.LastHapticNode);
                    // 编辑器里没有手柄，应该走"跳过"分支；如果真的发出了震动，说明接了设备，只记录不算失败。
                    if (sentNow == 1) report.Add("INFO 任务3 pointerId " + ids[i] + " 的震动实际发给了 " + nodes[i] + "（编辑器接了 XR 设备）");

                    ExecuteEvents.Execute(hoverHandler, pointer, ExecuteEvents.pointerExitHandler);
                    yield return TourEditorRegression.Seconds(0.25);
                    if (Mathf.Abs(go.transform.localScale.x - 1f) > ScaleTolerance) problems.Add("离开后缩放=" + go.transform.localScale.x.ToString("0.000"));
                }
                report.Add(Line(problems.Count == 0, "pointerId " + ids[i] + "（" + nodes[i] + "）：悬停音效、放大、点击音效、震动跳过分支、onClick 一次", problems.ToArray()));
            }
            UnityEngine.Object.Destroy(go);
            yield return TourEditorRegression.Frames(2);

            // 真实按钮：当前可见、可交互的每一个。
            var real = canvas.GetComponentsInChildren<Button>(false).Where(b => b.isActiveAndEnabled && b.interactable && TourEditorRegression.ShownByGroups(b)).ToList(); // 叮东对话问答：收起的菜单、隐藏的「✕」不算可见
            var failed = new List<string>();
            foreach (var button in real)
            {
                var buttonFeedback = button.GetComponent<UIFeedback>();
                if (buttonFeedback == null) { failed.Add(button.name + " 没有 UIFeedback"); continue; }
                for (int i = 0; i < ids.Length; i++)
                {
                    var pointer = new PointerEventData(EventSystem.current) { pointerId = ids[i] };
                    int hover = UIFeedback.HoverSoundCount, click = UIFeedback.ClickSoundCount;
                    int haptics = UIFeedback.HapticSentCount + UIFeedback.HapticSkippedCount;
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                    buttonFeedback.OnPointerClick(pointer);
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                    if (UIFeedback.HoverSoundCount != hover + 1 || UIFeedback.ClickSoundCount != click + 1
                        || UIFeedback.HapticSentCount + UIFeedback.HapticSkippedCount != haptics + 1 || UIFeedback.LastHapticNode != nodes[i])
                        failed.Add(button.name + "@" + ids[i]);
                    yield return TourEditorRegression.Seconds(0.1); // 悬停音效有最小间隔
                }
            }
            report.Add(Line(failed.Count == 0 && real.Count > 0, "可见的 " + real.Count + " 个按钮对 1001 / 1002 都有响应（" + string.Join("、", real.Select(b => b.name)) + "）", failed.ToArray()));
            yield return TourEditorRegression.Seconds(0.3);
            var scaled = real.Where(b => Mathf.Abs(b.transform.localScale.x - 1f) > ScaleTolerance).Select(b => b.name + "=" + b.transform.localScale.x.ToString("0.000")).ToList();
            report.Add(Line(scaled.Count == 0, "指针离开后按钮缩放回到 1", scaled.ToArray()));
        }

        /// <summary>Show：0.2 s 内缩放 0.92→1、透明度 0→1；Hide：结束后 SetActive(false)；被 SetActive(true) 打开时只淡入。</summary>
        static IEnumerator PanelAnimator(List<string> report)
        {
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            if (canvas == null || theme == null) { report.Add(Line(false, "UIPanelAnimator", "找不到 Canvas 或主题文件")); yield break; }

            var missing = ApplyTourTheme.AnimatedPanelNames
                .Where(n => !canvas.GetComponentsInChildren<UIPanelAnimator>(true).Any(a => a.name == n && a.GetComponent<CanvasGroup>() != null)).ToList();
            report.Add(Line(missing.Count == 0, "模态面板带 UIPanelAnimator + CanvasGroup", missing.ToArray()));

            var go = new GameObject("Task3 Temp Panel", typeof(RectTransform));
            go.SetActive(false);
            go.transform.SetParent(canvas.transform, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(300f, 200f);
            var image = go.AddComponent<Image>();
            image.sprite = theme.panelSprite;
            image.type = Image.Type.Sliced;
            image.raycastTarget = false;
            var group = go.AddComponent<CanvasGroup>();
            var animator = go.AddComponent<UIPanelAnimator>();
            animator.theme = theme;

            var problems = new List<string>();
            animator.Show();
            if (!go.activeSelf) problems.Add("Show 后没有激活");
            if (group.alpha > 0.5f) problems.Add("Show 开始时透明度=" + group.alpha.ToString("0.00"));
            if (Mathf.Abs(go.transform.localScale.x - theme.panelStartScale) > 0.03f) problems.Add("Show 开始时缩放=" + go.transform.localScale.x.ToString("0.000"));
            yield return TourEditorRegression.Seconds(theme.panelDuration + 0.2);
            if (Mathf.Abs(group.alpha - 1f) > 0.001f || Mathf.Abs(go.transform.localScale.x - 1f) > ScaleTolerance || !animator.IsShown)
                problems.Add("Show 结束时 alpha=" + group.alpha.ToString("0.00") + " scale=" + go.transform.localScale.x.ToString("0.000"));

            animator.Hide();
            if (!animator.IsHiding || !go.activeSelf) problems.Add("Hide 没有开始播放");
            yield return TourEditorRegression.Seconds(theme.panelDuration + 0.2);
            if (go.activeSelf) problems.Add("Hide 结束后没有 SetActive(false)");
            if (Mathf.Abs(group.alpha - 1f) > 0.001f || Mathf.Abs(go.transform.localScale.x - 1f) > ScaleTolerance)
                problems.Add("Hide 结束后没有恢复 alpha / scale：" + group.alpha.ToString("0.00") + " / " + go.transform.localScale.x.ToString("0.000"));

            go.SetActive(true); // 模拟既有脚本直接开面板
            if (group.alpha > 0.5f) problems.Add("SetActive(true) 时没有从透明开始");
            if (Mathf.Abs(go.transform.localScale.x - 1f) > ScaleTolerance) problems.Add("SetActive(true) 时动了缩放");
            yield return TourEditorRegression.Seconds(theme.panelDuration + 0.2);
            if (Mathf.Abs(group.alpha - 1f) > 0.001f) problems.Add("淡入结束时 alpha=" + group.alpha.ToString("0.00"));

            if (UnityEngine.Object.FindObjectsOfType<Canvas>(true).Length != 1) problems.Add("Canvas 数量变了");
            UnityEngine.Object.Destroy(go);
            report.Add(Line(problems.Count == 0, "UIPanelAnimator Show / Hide / 淡入", problems.ToArray()));
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using UnityEditor;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>叮东对话问答 · 任务 7：叮东走到画面中间（ChatWalk 纯函数、AvatarPresenter 的对话站位和走动）。</summary>
    static partial class TourChatModeChecks
    {
        static string WalkMath()
        {
            var problems = new List<string>();
            if (ChatWalk.Ease(0f) != 0f || ChatWalk.Ease(1f) != 1f || Mathf.Abs(ChatWalk.Ease(0.5f) - 0.5f) > 1e-5f) problems.Add("Ease 端点 / 中点");
            if (ChatWalk.Ease(-1f) != 0f || ChatWalk.Ease(2f) != 1f) problems.Add("Ease 应夹到 0～1");
            var a = new ChatWalk.Pose { azimuth = -20f, elevation = -3f, distance = 0.5f, height = 16f };
            var b = new ChatWalk.Pose { azimuth = 0f, elevation = -7f, distance = 1.85f, height = 22f };
            var l0 = ChatWalk.Lerp(a, b, 0f); var l1 = ChatWalk.Lerp(a, b, 1f); var lh = ChatWalk.Lerp(a, b, 0.5f);
            if (l0.azimuth != a.azimuth || l0.height != a.height || l1.azimuth != b.azimuth || l1.distance != b.distance) problems.Add("Lerp 端点");
            if (Mathf.Abs(lh.azimuth + 10f) > 1e-4f || Mathf.Abs(lh.height - 19f) > 1e-4f) problems.Add("Lerp 中点 " + lh.azimuth + " " + lh.height);
            if (ChatWalk.FacingYaw(0f, 1f) != 0f || Mathf.Abs(ChatWalk.FacingYaw(1f, 1f)) > 1e-5f) problems.Add("FacingYaw 端点应为 0");
            if (Mathf.Abs(ChatWalk.FacingYaw(0.5f, 1f) - 75f) > 1e-4f || Mathf.Abs(ChatWalk.FacingYaw(0.5f, -1f) + 75f) > 1e-4f) problems.Add("FacingYaw 中间应为 ±75");
            return Line(problems.Count == 0, "走动：缓动、插值、走路时侧身朝前进方向（两头面向游客）", problems);
        }

        const float WalkSimDistance = 0.5f, WalkSimWidth = 0.283f;

        static RectTransform TestStand()
        {
            var area = GameObject.Find("Canvas").transform.Find("PanelArea");
            var go = new GameObject("ChatStandTest", typeof(RectTransform));
            go.transform.SetParent(area, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -146f);
            rt.sizeDelta = new Vector2(420f, 760f);
            return rt;
        }

        static float StandAzimuth(RectTransform stand)
        {
            Rect zone;
            return TourViewZones.Angles(stand, Camera.main.transform, out zone) ? zone.center.x : float.NaN;
        }

        static IEnumerator RunWalk(List<string> report)
        {
            var pr = AvatarPresenter.Instance;
            var door = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "door8");
            if (pr == null || pr.dingdong == null || door == null || Camera.main == null) { report.Add(Line(false, "走动 准备", new[] { "缺少 AvatarPresenter.dingdong / door8 / Camera.main" })); yield break; }
            var g = pr.dingdong;
            var stand = TestStand();
            var interaction = pr.GetComponent<DingdongInteraction>();
            bool suppress = DingdongInteraction.SuppressForTests;
            try
            {
                if (PanelManager.Instance.CurrentId.Length > 0) PanelManager.Instance.CloseCurrent();
                TourTargetSimulator.SetStatus(door, Status.TRACKED, WalkSimDistance, WalkSimWidth);
                yield return TourEditorRegression.Seconds(0.6);
                float homeAz = pr.LastAzimuth, homeEl = pr.LastElevation;
                int greets = g.GreetCount, presents = pr.PresentCount;

                // 1. 走进
                var p = new List<string>();
                pr.EnterChat(stand);
                yield return TourEditorRegression.Seconds(0.75);
                float targetAz = StandAzimuth(stand);
                if (pr.Chat != AvatarPresenter.ChatPhase.WalkingIn) p.Add("0.75 s 时应在走：" + pr.Chat);
                if (Mathf.Abs(g.MoveSpeed - 0.35f) > 1e-3f) p.Add("走路时 MoveSpeed " + g.MoveSpeed);
                if (!(pr.LastAzimuth > Mathf.Min(homeAz, targetAz) && pr.LastAzimuth < Mathf.Max(homeAz, targetAz))) p.Add("方位不在起终点之间：" + pr.LastAzimuth + "（" + homeAz + " → " + targetAz + "）");
                for (double until = EditorApplication.timeSinceStartup + 3.0; EditorApplication.timeSinceStartup < until && pr.Chat == AvatarPresenter.ChatPhase.WalkingIn;) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(2);
                if (pr.Chat != AvatarPresenter.ChatPhase.Standing) p.Add("1.65 s 后应站好：" + pr.Chat + "（本阶段 " + pr.ChatPhaseSeconds.ToString("0.00") + " s，unscaledTime " + Time.unscaledTime.ToString("0.0") + "，帧间隔 " + Time.unscaledDeltaTime.ToString("0.000") + "）");
                if (g.MoveSpeed != 0f) p.Add("站好后 MoveSpeed " + g.MoveSpeed);
                if (Mathf.Abs(pr.LastAzimuth - StandAzimuth(stand)) > 0.5f) p.Add("站位方位差 " + (pr.LastAzimuth - StandAzimuth(stand)));
                if (Mathf.Abs(pr.LastHeight - 22f) > 0.5f) p.Add("高度 " + pr.LastHeight);
                report.Add(Line(p.Count == 0, "走动：EnterChat 后边走边移（MoveSpeed 0.35），约 1.5 s 后站到对话位置、看起来 22° 高", p));

                // 2. 面向游客
                p = new List<string>();
                yield return TourEditorRegression.Seconds(0.6);
                if (g.HeadLookAngle > 10f) p.Add("头和游客的夹角 " + g.HeadLookAngle.ToString("0.0") + "°");
                report.Add(Line(p.Count == 0, "走动：站好后面向游客（头部夹角 < 10°）", p));

                // 5. 对话中位置不受地标同步影响，不主动搭话
                p = new List<string>();
                float az0 = pr.LastAzimuth;
                pr.SyncWithLocation();
                yield return TourEditorRegression.Frames(3);
                if (Mathf.Abs(pr.LastAzimuth - az0) > 0.2f || pr.Chat != AvatarPresenter.ChatPhase.Standing) p.Add("SyncWithLocation 改变了站位");
                DingdongInteraction.SuppressForTests = false;
                int offers = interaction != null ? interaction.OfferCount : 0;
                yield return TourEditorRegression.Seconds(3.2); // 摸摸提示在出现 2.5 s 后
                if (interaction != null && (interaction.OfferCount != offers || interaction.ChoicesShowing)) p.Add("对话中弹了选项卡");
                if (pr.bubble != null && pr.bubble.Saying) p.Add("对话中叮东头顶说话了");
                DingdongInteraction.SuppressForTests = suppress;
                report.Add(Line(p.Count == 0, "走动：对话中不受地标同步影响，不弹「摸摸我」和选项卡", p));

                // 3. 走回
                p = new List<string>();
                pr.ExitChat();
                yield return TourEditorRegression.Frames(2);
                float holdAz = pr.LastAzimuth;
                yield return TourEditorRegression.Seconds(0.5);
                if (pr.Chat != AvatarPresenter.ChatPhase.Farewell || Mathf.Abs(pr.LastAzimuth - holdAz) > 0.2f) p.Add("挥手时应原地：" + pr.Chat);
                yield return TourEditorRegression.Seconds(0.6);
                if (pr.Chat != AvatarPresenter.ChatPhase.WalkingOut) p.Add("挥手后应走回：" + pr.Chat);
                yield return TourEditorRegression.Seconds(1.6);
                if (pr.Chat != AvatarPresenter.ChatPhase.None) p.Add("2.7 s 后应回到地标旁：" + pr.Chat);
                var anchor = door.transform.Find(AvatarPresenter.AnchorName);
                if (pr.rig.parent != anchor) p.Add("rig 没回到 door8 的 AvatarAnchor（在 " + (pr.rig.parent != null ? pr.rig.parent.name : "null") + "）");
                if (g.GreetCount != greets || pr.PresentCount != presents) p.Add("回来时又蹦出来了（Greet +" + (g.GreetCount - greets) + "，Present +" + (pr.PresentCount - presents) + "）");
                yield return TourEditorRegression.Frames(2);
                if (Mathf.Abs(pr.LastAzimuth - homeAz) > 0.3f || Mathf.Abs(pr.LastElevation - homeEl) > 0.3f || Mathf.Abs(pr.LastHeight - pr.heightDegrees) > 0.01f) p.Add("站位与进入前不同：" + pr.LastAzimuth + "/" + homeAz);
                report.Add(Line(p.Count == 0, "走动：ExitChat 先原地挥手 0.8 s 再走回地标旁，挂回 AvatarAnchor、不重新蹦出来、站位与原来一致", p));

                // 6. 走到一半退出：不跳
                p = new List<string>();
                pr.EnterChat(stand);
                yield return TourEditorRegression.Seconds(0.7);
                float prev = pr.LastAzimuth, maxStep = 0f;
                pr.ExitChat();
                for (double until = EditorApplication.timeSinceStartup + 3.0; EditorApplication.timeSinceStartup < until && pr.Chat != AvatarPresenter.ChatPhase.None;)
                {
                    yield return TourEditorRegression.Frames(1);
                    maxStep = Mathf.Max(maxStep, Mathf.Abs(pr.LastAzimuth - prev));
                    prev = pr.LastAzimuth;
                }
                if (pr.Chat != AvatarPresenter.ChatPhase.None) p.Add("3 s 后还没回去：" + pr.Chat);
                if (maxStep > 3f) p.Add("相邻两帧方位跳了 " + maxStep.ToString("0.0") + "°");
                report.Add(Line(p.Count == 0, "走动：走进一半就退出，直接转回去，位置不跳（相邻两帧 < 3°）", p));

                // 4. 没有地点：从左边走进、走出后隐藏
                p = new List<string>();
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, WalkSimDistance, WalkSimWidth);
                if (LandmarkSelector.Instance != null) LandmarkSelector.Instance.Clear();
                yield return TourEditorRegression.Seconds(0.4);
                bool greetPanel = AvatarPresenter.GreetPanelShowing();
                bool wasShown = pr.Shown;
                float wasAz = pr.LastAzimuth;
                pr.EnterChat(stand);
                yield return TourEditorRegression.Frames(2);
                if (!wasShown && pr.LastAzimuth > -pr.maxAzimuthDegrees) p.Add("原来不在画面里时应从左侧画面外走进：" + pr.LastAzimuth);
                if (wasShown && Mathf.Abs(pr.LastAzimuth - wasAz) > 3f) p.Add("原来在迎接站位时应从那里走：" + pr.LastAzimuth + " / " + wasAz);
                for (double until = EditorApplication.timeSinceStartup + 3.0; EditorApplication.timeSinceStartup < until && pr.Chat == AvatarPresenter.ChatPhase.WalkingIn;) yield return TourEditorRegression.Frames(1);
                if (pr.Chat != AvatarPresenter.ChatPhase.Standing) p.Add("应站好：" + pr.Chat);
                pr.ExitChat();
                for (double until = EditorApplication.timeSinceStartup + 4.0; EditorApplication.timeSinceStartup < until && pr.InChat;) yield return TourEditorRegression.Frames(1);
                if (pr.Chat != AvatarPresenter.ChatPhase.None) p.Add("应走完：" + pr.Chat);
                if (!greetPanel && pr.Shown) p.Add("走出后应隐藏");
                report.Add(Line(p.Count == 0, "走动：没有地点时（原来不在画面里就从左侧画面外）走进，结束后走出" + (greetPanel ? "（选择卡在，回到迎接站位）" : "并隐藏"), p));

                // 4b. 叮东不在画面里（不弹选择卡）：从左侧画面外走进，走出后隐藏
                p = new List<string>();
                bool savedSuppress = TourProgress.SuppressPopups;
                TourProgress.SuppressPopups = true;
                var hintPanel = UnityEngine.Object.FindObjectOfType<SearchHint>(true);
                if (hintPanel != null && hintPanel.card != null) hintPanel.card.SetActive(false);
                yield return TourEditorRegression.Seconds(0.4);
                if (AvatarPresenter.GreetPanelShowing() || pr.Shown) p.Add("准备：叮东应不在画面里（GreetPanel=" + AvatarPresenter.GreetPanelShowing() + " Shown=" + pr.Shown + "）");
                else
                {
                    pr.EnterChat(stand);
                    yield return TourEditorRegression.Frames(2);
                    if (pr.LastAzimuth > -pr.maxAzimuthDegrees) p.Add("应从左侧画面外走进：" + pr.LastAzimuth);
                    for (double until = EditorApplication.timeSinceStartup + 3.0; EditorApplication.timeSinceStartup < until && pr.Chat == AvatarPresenter.ChatPhase.WalkingIn;) yield return TourEditorRegression.Frames(1);
                    if (pr.Chat != AvatarPresenter.ChatPhase.Standing) p.Add("应站好：" + pr.Chat);
                    pr.ExitChat();
                    for (double until = EditorApplication.timeSinceStartup + 4.0; EditorApplication.timeSinceStartup < until && pr.InChat;) yield return TourEditorRegression.Frames(1);
                    if (pr.InChat || pr.Shown) p.Add("走出后应隐藏：" + pr.Chat + " Shown=" + pr.Shown);
                }
                TourProgress.SuppressPopups = savedSuppress;
                report.Add(Line(p.Count == 0, "走动：叮东原来不在画面里时从左侧画面外走进，结束后走出画面并隐藏", p));
            }
            finally
            {
                DingdongInteraction.SuppressForTests = suppress;
                if (pr.InChat) pr.ExitChat();
                UnityEngine.Object.Destroy(stand.gameObject);
                foreach (var o in TourTargetSimulator.EnabledObservers()) TourTargetSimulator.SetStatus(o, Status.NO_POSE, WalkSimDistance, WalkSimWidth);
            }
            for (int i = 0; i < 300 && pr.InChat; i++) yield return TourEditorRegression.Frames(1);
        }
    }
}
#endif

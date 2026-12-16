#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 6 登记到一键回归里的检查：
    /// - 静态：15 个启用目标的标题牌、识别反馈组件、3D 长文本已停用；文字目录与确认稿一致；特效资源没有灯光、软粒子和阴影；
    /// - 识别反馈：TRACKED 后只触发 1 次；10 s 内再次 TRACKED（EXTENDED→TRACKED、丢失后重识别、同地标另一目标）不重复；
    ///   不同地标照常触发；冷却过后再次触发；
    /// - 标题牌：屏幕测试档和真实建筑档下每个目标的视角宽度在 10°～15°，不遮挡目标图像，不压住顶部状态条，正对相机；
    ///   渲染器被 DefaultObserverEventHandler 打开之后才开始 0.3 s 淡入；
    /// - 地标详情面板：分页逻辑、四个地标每页放得下且不丢字、导航栏入口的可用状态、翻页、互斥、目标丢失和切换地标、关闭。
    /// 菜单 SRTP/编辑器回归/标题牌与识别反馈检查（静态）可以在 Edit Mode 下单独跑静态部分。
    /// </summary>
    static class TourTask6Checks
    {
        const float MinDegrees = 10f, MaxDegrees = 15f;

        sealed class Preset
        {
            public readonly string Name; public readonly float Distance, Width;
            public Preset(string name, float distance, float width) { Name = name; Distance = distance; Width = width; }
        }

        static readonly Preset[] Presets = { new Preset("屏幕测试", 0.5f, 0.283f), new Preset("真实建筑", 15f, 20f) };
        static readonly Preset Screen = Presets[0];

        /// <summary>截图用的四个地标（每个地标取一个 4:3 的目标）。</summary>
        static readonly string[] ShotTargets = { "door8", "hall11", "mei11", "qian2" };

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务6 识别反馈、标题牌与地标详情", Run);
        }

        [MenuItem("SRTP/编辑器回归/标题牌与识别反馈检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticLines();
            Debug.Log("[TourTask6Checks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务6 " + title, problems);
        }

        static IEnumerator Run(List<string> report)
        {
            report.AddRange(StaticLines());
            report.AddRange(PaginateLogic());

            var observers = TourTargetSimulator.EnabledObservers().OrderBy(o => o.TargetName, StringComparer.Ordinal).ToList();
            foreach (var o in observers) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Screen.Distance, Screen.Width);
            yield return TourEditorRegression.Frames(3);

            var feedback = Feedback(report, observers);
            while (feedback.MoveNext()) yield return feedback.Current;

            var cards = Cards(report, observers);
            while (cards.MoveNext()) yield return cards.Current;

            var detail = Detail(report, observers);
            while (detail.MoveNext()) yield return detail.Current;

            // 收尾：所有目标丢失、面板关闭、讲解停止、冷却清空，不影响后面的检查。
            foreach (var o in observers) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Screen.Distance, Screen.Width);
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            TargetFoundFeedback.ResetCooldowns();
            yield return TourEditorRegression.Seconds(0.4);
        }

        // ------------------------------------------------------------------ 静态检查

        public static List<string> StaticLines()
        {
            var lines = new List<string>();

            // 文字目录与确认稿一致
            var catalog = AssetDatabase.LoadAssetAtPath<TourLandmarkCatalog>(ApplyLandmarkContent.CatalogPath);
            var catalogProblems = new List<string>();
            if (catalog == null) catalogProblems.Add("没有 " + ApplyLandmarkContent.CatalogPath);
            else
            {
                if (catalog.detailHint != ApplyLandmarkContent.DetailHint) catalogProblems.Add("提示=" + catalog.detailHint);
                foreach (var text in ApplyLandmarkContent.Texts)
                {
                    var entry = catalog.Find(text.LocationId);
                    if (entry == null) catalogProblems.Add(text.LocationId + " 没有条目");
                    else if (entry.landmarkName != text.Name || entry.era != text.Era || entry.intro != text.Intro) catalogProblems.Add(text.LocationId + " 与确认稿不一致");
                    if (TourLandmarkRules.Landmarks.All(l => l.LocationId != text.LocationId || l.LandmarkName != text.Name)) catalogProblems.Add(text.LocationId + " 地标名与 TourLandmarkRules 不一致");
                }
            }
            lines.Add(Line(catalogProblems.Count == 0, "标题牌文字目录与 2026-10-03 确认稿一致（" + ApplyLandmarkContent.Texts.Length + " 个地标）", catalogProblems));

            // 每个启用目标：标题牌、反馈组件、特效子物体，3D 长文本停用
            var all = UnityEngine.Object.FindObjectsOfType<ImageTargetBehaviour>(true).Where(o => !string.IsNullOrEmpty(o.TargetName)).ToList();
            var enabled = all.Where(o => o.isActiveAndEnabled).OrderBy(o => o.TargetName, StringComparer.Ordinal).ToList();
            var problems = new List<string>();
            foreach (var image in enabled)
            {
                var target = image.transform;
                var landmark = TourLandmarkRules.ForTarget(image.TargetName);
                var text = landmark == null ? null : ApplyLandmarkContent.Texts.FirstOrDefault(t => t.LocationId == landmark.LocationId);
                string who = image.TargetName + "：";
                if (text == null) { problems.Add(who + "不属于任何地标"); continue; }

                var cards = target.GetComponentsInChildren<LandmarkTitleCard>(true);
                if (cards.Length != 1) problems.Add(who + "标题牌 " + cards.Length + " 个");
                else
                {
                    var card = cards[0];
                    if (card.transform.parent != target || !card.gameObject.activeSelf) problems.Add(who + "标题牌不是启用的直接子物体");
                    if (card.titleText == null || card.titleText.text != text.Name) problems.Add(who + "标题=" + (card.titleText != null ? card.titleText.text : "空"));
                    string body = card.bodyText != null ? card.bodyText.text.Replace("\v", "\n") : "";
                    if (!body.Contains(text.Era) || !body.Contains(text.Intro) || !body.Contains(ApplyLandmarkContent.DetailHint)) problems.Add(who + "正文缺少年代 / 简介 / 提示");
                    if (card.plate == null || card.plate.sprite == null || card.plate.drawMode != SpriteDrawMode.Sliced) problems.Add(who + "底板不对");
                    if (card.GetComponentsInChildren<Canvas>(true).Length > 0) problems.Add(who + "标题牌里有 Canvas");
                    // 预制体关联只在 Edit Mode 下查得到（Play Mode 里场景对象是运行时副本）。
                    if (!Application.isPlaying && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(card.gameObject) != ApplyLandmarkContent.Root + "/TitleCard_" + text.Suffix + ".prefab")
                        problems.Add(who + "标题牌不是 TitleCard_" + text.Suffix + " 的实例");
                }

                var feedback = target.GetComponent<TargetFoundFeedback>();
                if (feedback == null || !feedback.enabled) problems.Add(who + "缺少启用的 TargetFoundFeedback");
                else
                {
                    if (feedback.theme == null || feedback.theme.targetFoundClip == null) problems.Add(who + "没有提示音");
                    if (feedback.effect == null || feedback.effect.transform.parent != target) problems.Add(who + "特效不是目标的子物体");
                    else if (!Application.isPlaying && feedback.effect.gameObject.activeSelf) problems.Add(who + "特效在场景里应为停用");
                    if (Mathf.Abs(feedback.cooldownSeconds - 10f) > 1e-3f) problems.Add(who + "冷却=" + feedback.cooldownSeconds);
                }

                foreach (Transform child in target)
                    if (ApplyLandmarkContent.LongTextNames.Contains(child.name) && child.GetComponent<TMP_Text>() != null && child.gameObject.activeSelf)
                        problems.Add(who + "3D 长文本 " + child.name + " 仍然启用");
                if (!target.Cast<Transform>().Any(c => ApplyLandmarkContent.LongTextNames.Contains(c.name) && c.GetComponent<TMP_Text>() != null))
                    problems.Add(who + "找不到原来的 3D 长文本（应停用而不是删除）");
            }
            lines.Add(Line(problems.Count == 0, "启用的 " + enabled.Count + " 个目标都有标题牌、识别反馈和停用的特效，3D 长文本已停用（保留未删）", problems));

            // 停用的重复目标保持原样：没有新增内容。任务 13（用户 2026-10-09 确认）已删除全部 7 个，这里剩 0 个；以后如果再有停用的目标，同样不应加内容。
            var disabledTouched = all.Where(o => !o.isActiveAndEnabled)
                .Where(o => o.GetComponent<TargetFoundFeedback>() != null || o.GetComponentInChildren<LandmarkTitleCard>(true) != null)
                .Select(o => o.TargetName + "@" + TourLandmarkRules.PathOf(o.transform)).ToList();
            lines.Add(Line(disabledTouched.Count == 0, "停用的 " + all.Count(o => !o.isActiveAndEnabled) + " 个重复目标没有被改动（任务 13 删除了原来的 7 个）", disabledTouched));

            lines.Add(EffectAsset());
            return lines;
        }

        /// <summary>特效资源：没有灯光和 CFXR_Effect 脚本，粒子上限合计 ≤ 200，材质关掉软粒子、不投射阴影。</summary>
        static string EffectAsset()
        {
            var problems = new List<string>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ApplyLandmarkContent.EffectPath);
            if (prefab == null) return Line(false, "识别特效资源", new[] { "没有 " + ApplyLandmarkContent.EffectPath });
            if (prefab.GetComponentsInChildren<Light>(true).Length > 0) problems.Add("有实时灯光");
            if (prefab.GetComponentsInChildren<MonoBehaviour>(true).Any(b => b == null || b.GetType().FullName == "CartoonFX.CFXR_Effect")) problems.Add("有 CFXR_Effect 或丢失的脚本");
            var effect = prefab.GetComponent<TargetFoundEffect>();
            if (effect == null || effect.frame == null || effect.burst == null) problems.Add("TargetFoundEffect 引用不全");
            int max = 0;
            foreach (var system in prefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                max += system.main.maxParticles;
                if (system.main.playOnAwake) problems.Add(system.name + " playOnAwake");
                var renderer = system.GetComponent<ParticleSystemRenderer>();
                if (renderer == null) continue;
                if (renderer.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) problems.Add(system.name + " 投射阴影");
                if (renderer.sharedMaterial == null) problems.Add(system.name + " 材质为空");
                // 第二个槽位是拖尾材质，没开拖尾时为空。
                foreach (var material in renderer.sharedMaterials.Where((mat, i) => i == 0 || system.trails.enabled))
                {
                    if (material == null) { if (system.trails.enabled) problems.Add(system.name + " 拖尾材质为空"); continue; }
                    if (!AssetDatabase.GetAssetPath(material).StartsWith(ApplyLandmarkContent.EffectRoot + "/")) problems.Add(material.name + " 不是本项目的材质副本");
                    if (material.IsKeywordEnabled("_FADING_ON") || (material.HasProperty("_UseSP") && material.GetFloat("_UseSP") > 0f)) problems.Add(material.name + " 开着软粒子");
                }
            }
            if (max > 200) problems.Add("粒子上限合计 " + max);
            return Line(problems.Count == 0, "识别特效资源：无灯光、无镜头抖动脚本、粒子上限合计 " + max + "（≤ 200）、材质为副本且关掉软粒子和阴影", problems);
        }

        /// <summary>LandmarkDetailPanel.Paginate 的纯逻辑。</summary>
        static List<string> PaginateLogic()
        {
            var lines = new List<string>();
            Func<string, bool> fits = s => s.Replace("\n", "").Length <= 7;
            var pages = LandmarkDetailPanel.Paginate("一二三。四五六。\n七八。九十十一十二十三。", fits);
            var expected = new[] { "一二三。", "四五六。\n七八。", "九十十一十二十三。" };
            lines.Add(Line(pages.SequenceEqual(expected), "分页逻辑：放得下就接在后面、段落之间换行、放不下的句子另起一页、单句太长也不截断",
                new[] { "得到 " + string.Join(" | ", pages.Select(p => p.Replace("\n", "⏎"))) }));
            var empty = LandmarkDetailPanel.Paginate("", fits);
            lines.Add(Line(empty.Count == 1 && empty[0] == "", "分页逻辑：空文本得到 1 个空页"));
            return lines;
        }

        // ------------------------------------------------------------------ 识别反馈

        static IEnumerator Feedback(List<string> report, List<ObserverBehaviour> observers)
        {
            var door = observers.FirstOrDefault(o => o.TargetName == "door8");
            var door2 = observers.FirstOrDefault(o => o.TargetName == "Door2");
            var hall = observers.FirstOrDefault(o => o.TargetName == "hall11");
            if (door == null || door2 == null || hall == null)
            {
                report.Add(Line(false, "识别反馈", new[] { "缺少 door8 / Door2 / hall11" }));
                yield break;
            }
            var doorFeedback = door.GetComponent<TargetFoundFeedback>();
            if (doorFeedback == null || doorFeedback.effect == null)
            {
                report.Add(Line(false, "识别反馈", new[] { "door8 没有 TargetFoundFeedback 或特效" }));
                yield break;
            }

            TargetFoundFeedback.ResetCooldowns();
            var played = new List<string>();
            Action<TargetFoundFeedback> onPlayed = f => played.Add(f.TargetName);
            TargetFoundFeedback.Played += onPlayed;
            try
            {
                var problems = new List<string>();
                int sound0 = TargetFoundFeedback.SoundCount;
                int haptic0 = TargetFoundFeedback.HapticSentCount + TargetFoundFeedback.HapticSkippedCount;
                int skipped0 = TargetFoundFeedback.HapticSkippedCount;

                // 1. 首次 TRACKED：特效、提示音、两个手柄
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(2);
                if (played.Count != 1) problems.Add("首次 TRACKED 触发 " + played.Count + " 次");
                if (!doorFeedback.effect.IsPlaying) problems.Add("特效没有在播放");
                int sounds = TargetFoundFeedback.SoundCount - sound0;
                int haptics = TargetFoundFeedback.HapticSentCount + TargetFoundFeedback.HapticSkippedCount - haptic0;
                report.Add(TourEditorRegression.PerfLine("任务6 识别 door8 瞬间（特效播放中，未开面板）"));
                if (TourEditorRegression.CurrentShotDir != null)
                {
                    yield return TourEditorRegression.Seconds(0.08);
                    report.Add("INFO E4 " + TourScreenshot.Capture(TourEditorRegression.CurrentShotDir, "60_识别特效_door8_早", 50f, 2560, 1440));
                    yield return TourEditorRegression.Seconds(0.3);
                    report.Add("INFO E4 " + TourScreenshot.Capture(TourEditorRegression.CurrentShotDir, "61_识别特效_door8_中", 50f, 2560, 1440));
                }

                // 2. EXTENDED_TRACKED → TRACKED：内容一直显示着，不算重新识别
                TourTargetSimulator.SetStatus(door, Status.EXTENDED_TRACKED, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(2);
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(2);
                if (played.Count != 1) problems.Add("EXTENDED→TRACKED 又触发了");

                // 3. 丢失后 10 s 内重新识别：冷却挡住；丢失时特效停掉
                int suppressed0 = TargetFoundFeedback.SuppressedCount;
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(2);
                if (doorFeedback.effect.gameObject.activeSelf) problems.Add("目标丢失后特效没有停");
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(2);
                if (played.Count != 1) problems.Add("10 s 内重新识别又触发了");
                if (TargetFoundFeedback.SuppressedCount != suppressed0 + 1) problems.Add("冷却计数没有增加");
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, Screen.Distance, Screen.Width);

                // 4. 同一地标的另一个目标（Door2）：同样在冷却里
                TourTargetSimulator.SetStatus(door2, Status.TRACKED, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(2);
                if (played.Count != 1) problems.Add("同一地标的 Door2 在 10 s 内又触发了");
                TourTargetSimulator.SetStatus(door2, Status.NO_POSE, Screen.Distance, Screen.Width);

                report.Add(Line(problems.Count == 0, "识别反馈：TRACKED 后特效只触发 1 次；10 s 内再次 TRACKED（EXTENDED→TRACKED、丢失后重识别、同地标的 Door2）不重复", problems));
                report.Add(Line(sounds == 1 && haptics == 2, "识别反馈：提示音 1 次，两个手柄各震动 1 次（编辑器里没有手柄，走跳过分支 " + (TargetFoundFeedback.HapticSkippedCount - skipped0) + " 次）",
                    new[] { "提示音 " + sounds + " 次，震动尝试 " + haptics + " 次" }));

                // 5. 不同地标照常触发
                TourTargetSimulator.SetStatus(hall, Status.TRACKED, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(2);
                bool otherOk = played.Count == 2 && played[1] == "hall11";
                TourTargetSimulator.SetStatus(hall, Status.NO_POSE, Screen.Distance, Screen.Width);
                report.Add(Line(otherOk, "识别反馈：10 s 内识别另一个地标（hall11）照常触发", new[] { "触发记录：" + string.Join("、", played) }));

                // 6. 冷却过后再次触发
                while (TargetFoundFeedback.SecondsSinceLastPlay(doorFeedback.LandmarkKey) < doorFeedback.cooldownSeconds + 0.2f)
                    yield return TourEditorRegression.Seconds(0.25);
                float waited = TargetFoundFeedback.SecondsSinceLastPlay(doorFeedback.LandmarkKey);
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(2);
                bool againOk = played.Count == 3 && played[2] == "door8";
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, Screen.Distance, Screen.Width);
                report.Add(Line(againOk, "识别反馈：距上次 " + waited.ToString("0.0") + " s（超过 10 s）后再次识别 door8，再触发 1 次", new[] { "触发记录：" + string.Join("、", played) }));
            }
            finally
            {
                TargetFoundFeedback.Played -= onPlayed;
            }
            TargetFoundFeedback.ResetCooldowns();
            yield return TourEditorRegression.Frames(2);
        }

        // ------------------------------------------------------------------ 标题牌

        static IEnumerator Cards(List<string> report, List<ObserverBehaviour> observers)
        {
            var head = Camera.main != null ? Camera.main.transform : null;
            if (head == null) { report.Add(Line(false, "标题牌", new[] { "没有 Camera.main" })); yield break; }

            // 淡入：渲染器被 DefaultObserverEventHandler 打开之后才开始，0.3 s 到不透明；丢失后归零。
            var hall = observers.FirstOrDefault(o => o.TargetName == "hall11");
            var hallCard = hall != null ? hall.GetComponentInChildren<LandmarkTitleCard>(true) : null;
            if (hallCard != null)
            {
                var problems = new List<string>();
                yield return TourEditorRegression.Frames(2);
                if (hallCard.plate.enabled) problems.Add("识别前底板渲染器就是开着的");
                if (hallCard.Alpha != 0f || hallCard.FadeStartedAt >= 0f) problems.Add("识别前透明度=" + hallCard.Alpha + " 开始时刻=" + hallCard.FadeStartedAt);
                float before = Time.unscaledTime;
                TourTargetSimulator.SetStatus(hall, Status.TRACKED, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(1);
                if (!hallCard.plate.enabled) problems.Add("TRACKED 后底板渲染器没有被打开");
                if (hallCard.FadeStartedAt < before) problems.Add("淡入开始时刻早于识别：" + hallCard.FadeStartedAt.ToString("0.000") + " < " + before.ToString("0.000"));
                float firstAlpha = hallCard.Alpha;
                yield return TourEditorRegression.Seconds(hallCard.fadeSeconds + 0.05);
                if (hallCard.Alpha < 1f) problems.Add(hallCard.fadeSeconds + " s 后透明度=" + hallCard.Alpha.ToString("0.00"));
                if (Mathf.Abs(hallCard.fadeSeconds - 0.3f) > 1e-3f) problems.Add("淡入时长=" + hallCard.fadeSeconds);
                TourTargetSimulator.SetStatus(hall, Status.NO_POSE, Screen.Distance, Screen.Width);
                yield return TourEditorRegression.Frames(1);
                if (hallCard.plate.enabled || hallCard.Alpha != 0f || hallCard.FadeStartedAt >= 0f) problems.Add("丢失后渲染器=" + hallCard.plate.enabled + " 透明度=" + hallCard.Alpha);
                report.Add(Line(problems.Count == 0, "标题牌淡入：渲染器被 DefaultObserverEventHandler 打开后才开始，" + hallCard.fadeSeconds + " s 到不透明（第一帧透明度 " + firstAlpha.ToString("0.00") + "），丢失后归零", problems));
            }
            else report.Add(Line(false, "标题牌淡入", new[] { "hall11 没有标题牌" }));

            foreach (var preset in Presets)
            {
                var widthProblems = new List<string>();
                var occlusionProblems = new List<string>();
                var hudProblems = new List<string>();
                var clampedInfo = new List<string>();
                float minWidth = float.MaxValue, maxWidth = 0f;
                foreach (var observer in observers)
                {
                    var card = observer.GetComponentInChildren<LandmarkTitleCard>(true);
                    var image = observer as ImageTargetBehaviour;
                    if (card == null || image == null) { widthProblems.Add(observer.TargetName + " 没有标题牌"); continue; }
                    TourTargetSimulator.SetStatus(observer, Status.TRACKED, preset.Distance, preset.Width);
                    yield return TourEditorRegression.Frames(2);

                    var m = Measure(card, image, head);
                    minWidth = Mathf.Min(minWidth, m.Width);
                    maxWidth = Mathf.Max(maxWidth, m.Width);
                    if (m.Width < MinDegrees || m.Width > MaxDegrees) widthProblems.Add(observer.TargetName + "=" + m.Width.ToString("0.00") + "°");
                    if (m.Facing > 1f) widthProblems.Add(observer.TargetName + " 没有正对相机（偏 " + m.Facing.ToString("0.0") + "°）");
                    if (!card.Visible) widthProblems.Add(observer.TargetName + " 底板没有显示");

                    float overlap = m.TargetTop - m.Bottom;
                    if (card.LastClamped)
                    {
                        // 只有目标上沿太高、放在上方会超出 maxTopDegrees 时才允许压住目标。
                        float needed = m.TargetTop + card.gapDegrees + (m.Top - m.Bottom);
                        if (needed <= card.maxTopDegrees + 0.05f) occlusionProblems.Add(observer.TargetName + " 不必要地被限高");
                        if (m.Top > card.maxTopDegrees + 0.05f) occlusionProblems.Add(observer.TargetName + " 上沿 " + m.Top.ToString("0.0") + "° 超过上限");
                        clampedInfo.Add(observer.TargetName + "（图片高宽比 " + (image.GetSize().y / image.GetSize().x).ToString("0.00") + "，上沿在视线上方 " + m.TargetTop.ToString("0.0") + "°，压住 " + Mathf.Max(0f, overlap).ToString("0.0") + "°）");
                    }
                    else if (overlap > 0.05f) occlusionProblems.Add(observer.TargetName + " 底板下沿 " + m.Bottom.ToString("0.0") + "° 低于目标上沿 " + m.TargetTop.ToString("0.0") + "°");

                    if (m.HudOverlap) hudProblems.Add(observer.TargetName);

                    report.Add("INFO 任务6 " + preset.Name + " " + observer.TargetName + "：宽 " + m.Width.ToString("0.00") + "°，底板 " + m.Bottom.ToString("0.0") + "°～" + m.Top.ToString("0.0")
                        + "°，目标上沿 " + m.TargetTop.ToString("0.0") + "°" + (card.LastAvoidedHud ? "，已避开状态条" : "") + (card.LastClamped ? "，限高" : ""));

                    if (TourEditorRegression.CurrentShotDir != null && ShotTargets.Contains(observer.TargetName))
                    {
                        yield return TourEditorRegression.Seconds(1.3); // 等特效播完、淡入结束
                        int index = Array.IndexOf(ShotTargets, observer.TargetName) + (preset == Screen ? 0 : 4);
                        string name = (62 + index).ToString("00") + "_" + preset.Name + "_" + observer.TargetName;
                        report.Add("INFO E4 " + TourScreenshot.Capture(TourEditorRegression.CurrentShotDir, name + "_90度", 90f));
                        if (preset == Screen) report.Add("INFO E4 " + TourScreenshot.Capture(TourEditorRegression.CurrentShotDir, name + "_界面", 50f, 2560, 1440));
                    }
                    if (TourEditorRegression.CurrentShotDir != null && preset != Screen && card.LastClamped && observer.TargetName == "mei1")
                    {
                        yield return TourEditorRegression.Seconds(1.3);
                        report.Add("INFO E4 " + TourScreenshot.Capture(TourEditorRegression.CurrentShotDir, "70_真实建筑_mei1_竖图限高_90度", 90f));
                    }

                    TourTargetSimulator.SetStatus(observer, Status.NO_POSE, preset.Distance, preset.Width);
                    yield return TourEditorRegression.Frames(1);
                }
                report.Add(Line(widthProblems.Count == 0, preset.Name + "档（宽 " + preset.Width + " m、距离 " + preset.Distance + " m）：" + observers.Count + " 个目标的标题牌视角宽度 "
                    + minWidth.ToString("0.00") + "°～" + maxWidth.ToString("0.00") + "°（要求 " + MinDegrees + "°～" + MaxDegrees + "°），正对相机", widthProblems));
                report.Add(Line(occlusionProblems.Count == 0, preset.Name + "档：标题牌在目标上沿上方、不遮挡目标图像" + (clampedInfo.Count == 0 ? "（" + observers.Count + "/" + observers.Count + "）"
                    : "；" + clampedInfo.Count + " 个竖图目标上沿超出视野，限高在视线上方 40° 以内，压住目标上部：" + string.Join("、", clampedInfo)), occlusionProblems));
                report.Add(Line(hudProblems.Count == 0, preset.Name + "档：标题牌不压住顶部状态条", hudProblems));
                TargetFoundFeedback.ResetCooldowns();
            }
        }

        struct Measurement
        {
            public float Width, Bottom, Top, TargetTop, Facing;
            public bool HudOverlap;
        }

        static Measurement Measure(LandmarkTitleCard card, ImageTargetBehaviour image, Transform head)
        {
            var m = new Measurement();
            var plate = card.plate.transform;
            Vector3 left = plate.TransformPoint(new Vector3(-card.size.x * 0.5f, 0f, 0f));
            Vector3 right = plate.TransformPoint(new Vector3(card.size.x * 0.5f, 0f, 0f));
            m.Width = Vector3.Angle(left - head.position, right - head.position);
            m.Facing = Vector3.Angle(card.transform.forward, card.transform.position - head.position);

            float cardLeft = float.MaxValue, cardRight = float.MinValue;
            m.Bottom = float.MaxValue; m.Top = float.MinValue;
            foreach (var sx in new[] { -0.5f, 0.5f })
                foreach (var sy in new[] { -0.5f, 0.5f })
                {
                    var p = head.InverseTransformPoint(plate.TransformPoint(new Vector3(sx * card.size.x, sy * card.size.y, 0f)));
                    float e = LandmarkTitleCard.Elevation(p), a = LandmarkTitleCard.Azimuth(p);
                    m.Bottom = Mathf.Min(m.Bottom, e); m.Top = Mathf.Max(m.Top, e);
                    cardLeft = Mathf.Min(cardLeft, a); cardRight = Mathf.Max(cardRight, a);
                }

            Vector2 size = image.GetSize();
            m.TargetTop = float.MinValue;
            foreach (var sx in new[] { -0.5f, 0.5f })
                foreach (var sz in new[] { -0.5f, 0.5f })
                    m.TargetTop = Mathf.Max(m.TargetTop, LandmarkTitleCard.Elevation(head.InverseTransformPoint(image.transform.TransformPoint(new Vector3(sx * size.x, 0f, sz * size.y)))));

            var bar = UnityEngine.Object.FindObjectOfType<TourStatusBar>();
            if (bar != null)
            {
                var corners = new Vector3[4];
                ((RectTransform)bar.transform).GetWorldCorners(corners);
                float bottom = float.MaxValue, top = float.MinValue, l = float.MaxValue, r = float.MinValue;
                foreach (var corner in corners)
                {
                    var p = head.InverseTransformPoint(corner);
                    bottom = Mathf.Min(bottom, LandmarkTitleCard.Elevation(p)); top = Mathf.Max(top, LandmarkTitleCard.Elevation(p));
                    l = Mathf.Min(l, LandmarkTitleCard.Azimuth(p)); r = Mathf.Max(r, LandmarkTitleCard.Azimuth(p));
                }
                m.HudOverlap = !card.LastClamped && cardRight > l && cardLeft < r && m.Top > bottom && m.Bottom < top;
            }
            return m;
        }

        // ------------------------------------------------------------------ 地标详情面板

        static IEnumerator Detail(List<string> report, List<ObserverBehaviour> observers)
        {
            var manager = PanelManager.Instance;
            var panel = UnityEngine.Object.FindObjectOfType<LandmarkDetailPanel>(true);
            var hall = observers.FirstOrDefault(o => o.TargetName == "hall11");
            var door = observers.FirstOrDefault(o => o.TargetName == "door8");
            var entry = manager != null ? manager.entries.FirstOrDefault(e => e.id == PanelManager.DetailId) : null;
            if (manager == null || panel == null || hall == null || door == null || entry == null || entry.navButton == null)
            {
                report.Add(Line(false, "地标详情面板", new[] { "缺少 PanelManager / LandmarkDetailPanel / 导航入口 / hall11 / door8" }));
                yield break;
            }
            var problems = new List<string>();

            // 入口：未识别时禁用并提示；识别后可用。
            yield return TourEditorRegression.Frames(3);
            if (entry.navButton.interactable) problems.Add("未识别时「详情」可用");
            if (entry.panel != panel.gameObject) problems.Add("导航入口没有接到详情面板");
            if (entry.label == null || entry.label.text != "详情") problems.Add("导航按钮文字=" + (entry.label != null ? entry.label.text : "空"));
            TourTargetSimulator.SetStatus(hall, Status.TRACKED, Screen.Distance, Screen.Width);
            yield return TourEditorRegression.Frames(3);
            if (!entry.navButton.interactable) problems.Add("识别 hall11 后「详情」不可用");
            report.Add(Line(problems.Count == 0, "导航栏「详情」：未识别时禁用，识别后可用", problems));

            // 打开：互斥、内容、第 1 页
            problems = new List<string>();
            manager.OnNavClicked(PanelManager.NarrationId); // 先开讲解面板，再点「详情」应当替换它
            yield return TourEditorRegression.Seconds(0.4);
            Click(entry.navButton);
            yield return TourEditorRegression.Seconds(0.5);
            if (manager.CurrentId != PanelManager.DetailId) problems.Add("CurrentId=" + manager.CurrentId);
            foreach (var e in manager.entries)
                if (e.panel != null && e.id != PanelManager.DetailId && e.panel.activeInHierarchy) problems.Add(e.panel.name + " 仍然打开");
            ExpectPage(panel, "大礼堂", "1931年竣工", 0, problems);
            if (panel.PageCount < 2) problems.Add("大礼堂只有 " + panel.PageCount + " 页，翻页测不到");
            report.Add(Line(problems.Count == 0, "导航栏点「详情」打开详情面板（讲解面板自动关闭）：大礼堂，第 1 / " + panel.PageCount + " 页", problems));
            report.AddRange(TourEditorRegression.CheckButtons("详情面板", panel.transform));
            TourEditorRegression.PanelShot("27_详情面板_大礼堂_第1页");

            // 翻页
            problems = new List<string>();
            int total = panel.PageCount;
            for (int i = 1; i < total; i++)
            {
                Click(panel.nextButton);
                yield return TourEditorRegression.Frames(2);
                ExpectPage(panel, "大礼堂", "1931年竣工", i, problems);
                if (i == 1) TourEditorRegression.PanelShot("28_详情面板_大礼堂_第2页");
            }
            Click(panel.nextButton); // 最后一页再点：不可交互，不翻
            yield return TourEditorRegression.Frames(2);
            ExpectPage(panel, "大礼堂", "1931年竣工", total - 1, problems);
            for (int i = total - 2; i >= 0; i--)
            {
                Click(panel.prevButton);
                yield return TourEditorRegression.Frames(2);
                ExpectPage(panel, "大礼堂", "1931年竣工", i, problems);
            }
            report.Add(Line(problems.Count == 0, "详情面板翻页：「下一页」到最后一页后禁用，「上一页」回到第 1 页后禁用，页码同步", problems));

            // 每个地标：每页放得下、拼起来就是完整的讲解稿
            problems = new List<string>();
            var counts = new List<string>();
            foreach (var landmark in TourLandmarkRules.Landmarks)
            {
                // Show 是同步的；不等帧：hall11 还在识别中，下一帧面板会跟随当前地标切回大礼堂。
                panel.Show(landmark.LocationId);
                var narration = UnityEngine.Object.FindObjectsOfType<LandmarkNarration>(true).FirstOrDefault(n => n.locationId == landmark.LocationId && !string.IsNullOrEmpty(n.narrationText));
                string full = narration != null ? Squash(narration.narrationText) : "";
                string joined = Squash(string.Concat(panel.Pages));
                if (full.Length == 0 || joined != full) problems.Add(landmark.LandmarkName + " 分页后文字与讲解稿不一致（" + joined.Length + " / " + full.Length + " 字）");
                for (int i = 0; i < panel.PageCount; i++)
                    if (!panel.Fits(panel.Pages[i])) problems.Add(landmark.LandmarkName + " 第 " + (i + 1) + " 页放不下");
                if (panel.titleText.text != landmark.LandmarkName) problems.Add(landmark.LandmarkName + " 标题=" + panel.titleText.text);
                counts.Add(landmark.LandmarkName + " " + panel.PageCount + " 页");
            }
            report.Add(Line(problems.Count == 0, "详情面板：四个地标的完整介绍分页后每页都放得下，拼起来与讲解稿逐字一致（" + string.Join("，", counts) + "）", problems));

            // 目标丢失后保留内容；识别另一个地标时切换并回到第 1 页
            problems = new List<string>();
            panel.Show("seu_dlt_01");
            Click(panel.nextButton);
            yield return TourEditorRegression.Frames(2);
            TourTargetSimulator.SetStatus(hall, Status.NO_POSE, Screen.Distance, Screen.Width);
            yield return TourEditorRegression.Seconds(0.3);
            if (!manager.IsOpen(PanelManager.DetailId)) problems.Add("目标丢失后面板被关掉了");
            if (!entry.navButton.interactable) problems.Add("目标丢失、面板开着时「详情」按钮不可用（无法用它关闭面板）");
            ExpectPage(panel, "大礼堂", "1931年竣工", 1, problems);
            TourTargetSimulator.SetStatus(door, Status.TRACKED, Screen.Distance, Screen.Width);
            yield return TourEditorRegression.Frames(3);
            ExpectPage(panel, "四牌楼大门", "始建于1933年", 0, problems);
            if (panel.PageCount == 1 && (panel.prevButton.interactable || panel.nextButton.interactable)) problems.Add("只有 1 页时翻页按钮应都禁用");
            TourEditorRegression.PanelShot("29_详情面板_四牌楼大门");
            report.Add(Line(problems.Count == 0, "详情面板：目标丢失后保留内容和页码；识别另一个地标时切换内容并回到第 1 页", problems));

            // 关闭按钮
            problems = new List<string>();
            var close = panel.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "DetailCloseButton");
            if (close == null) problems.Add("没有 DetailCloseButton");
            else
            {
                Click(close);
                yield return TourEditorRegression.Seconds(0.5);
                if (panel.gameObject.activeInHierarchy || manager.CurrentId != "") problems.Add("点「关闭」后面板仍然打开：CurrentId=" + manager.CurrentId);
            }
            report.Add(Line(problems.Count == 0, "详情面板「关闭」按钮", problems));
            TourTargetSimulator.SetStatus(door, Status.NO_POSE, Screen.Distance, Screen.Width);
            yield return TourEditorRegression.Frames(2);
        }

        static void ExpectPage(LandmarkDetailPanel panel, string title, string era, int page, List<string> problems)
        {
            string at = title + " 第 " + (page + 1) + " 页：";
            if (panel.titleText.text != title) problems.Add(at + "标题=" + panel.titleText.text);
            if (panel.eraText.text != era) problems.Add(at + "年代=" + panel.eraText.text);
            if (panel.PageIndex != page) problems.Add(at + "实际在第 " + (panel.PageIndex + 1) + " 页");
            if (panel.pageText.text != (page + 1) + " / " + panel.PageCount) problems.Add(at + "页码=" + panel.pageText.text);
            if (panel.PageCount > 0 && panel.bodyText.text != panel.Pages[Mathf.Clamp(page, 0, panel.PageCount - 1)]) problems.Add(at + "正文不是这一页");
            if (panel.prevButton.interactable != page > 0) problems.Add(at + "「上一页」" + (panel.prevButton.interactable ? "可用" : "禁用"));
            if (panel.nextButton.interactable != page < panel.PageCount - 1) problems.Add(at + "「下一页」" + (panel.nextButton.interactable ? "可用" : "禁用"));
        }

        static string Squash(string text)
        {
            return new string((text ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
        }

        static void Click(Button button)
        {
            var events = UnityEngine.EventSystems.EventSystem.current;
            UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject,
                new UnityEngine.EventSystems.PointerEventData(events) { pointerId = UIFeedback.RightPointerId },
                UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
        }
    }
}
#endif

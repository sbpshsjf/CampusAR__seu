#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.Editor.Exhibits;
using SRTP.Tour.Exhibits;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using TMPro;
using UnityEngine.UI;
using UnityEditor;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 地标互动展品（2026-10-19，计划 docs/superpowers/plans/2026-10-19-地标互动展品.md）的回归检查。
    /// 底部导航「互动」打开本站展台：代码生成的地标微缩模型 + 按钮玩法；三组相同，研究日志记录。
    /// </summary>
    static class TourExhibitChecks
    {
        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("互动展品 静态检查", RunStatic);
            TourEditorRegression.RegisterRoutine("互动展品 舞台", RunStageCore);
            TourEditorRegression.RegisterRoutine("互动展品 大门", RunGate);
            TourEditorRegression.RegisterRoutine("互动展品 大礼堂", RunHall);
            TourEditorRegression.RegisterRoutine("互动展品 梅庵", RunMeian);
            TourEditorRegression.RegisterRoutine("互动展品 前工院", RunQian);
            TourEditorRegression.RegisterRoutine("互动展品 导航", RunNav);
            TourEditorRegression.RegisterRoutine("互动展品 面板开关与复位", RunOpenClose);
            TourEditorRegression.RegisterRoutine("互动展品 讲解暂停", RunNarrationPause);
            TourEditorRegression.RegisterRoutine("互动展品 研究日志", RunResearch);
            TourEditorRegression.RegisterRoutine("互动展品 截图", RunShots);
            TourEditorRegression.RegisterRoutine("互动展品 性能", RunPerf);
            TourEditorRegression.RegisterRoutine("互动展品 头显画质档的阴影", RunDeviceShadows);
            TourEditorRegression.RegisterRoutine("互动展品 完成后再玩", RunReplayAfterComplete);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "互动展品 " + title, problems);
        }

        static IEnumerator RunStatic(List<string> report)
        {
            report.AddRange(StaticChecks());
            yield break;
        }

        /// <summary>Edit Mode 也能跑（run.py --static）。</summary>
        static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.Add(CheckGeometryKit());
            lines.Add(CheckModel("大门模型", "Assets/Tour/Exhibits/Gate/GateExhibit.prefab", GateParts));
            lines.Add(CheckModel("大礼堂模型", "Assets/Tour/Exhibits/Hall/HallExhibit.prefab", HallParts));
            lines.Add(CheckModel("梅庵模型", "Assets/Tour/Exhibits/Meian/MeianExhibit.prefab", MeianParts));
            lines.Add(CheckModel("前工院模型", "Assets/Tour/Exhibits/Qian/QianExhibit.prefab", QianParts));
            lines.Add(CheckAudioImport());
            lines.Add(CheckCatalog());
            lines.Add(CheckCanvasOrder());
            lines.Add(CheckGlyphs());
            return lines;
        }

        // ------------------------------------------------------------ 任务 9：场景

        /// <summary>
        /// Canvas 直接子物体的先后（决定绘制先后）：HintText、BottomNav 在推荐问题卡、限制提示条、练习选择卡之前，开始页最后。
        /// 2026-10-19 发现：ApplyTourLayout 会把 HintText、BottomNav 挪到最后，再跑 ApplyResearchUI 也不挪回，场景顺序和开工前不同。
        /// </summary>
        static readonly string[] CanvasOrder = { "HintText", "BottomNav", "InvitationCard", "InvitationLimit", "PracticePicker", "ResearchStartPanel" };

        static string CheckCanvasOrder()
        {
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>(true);
            if (canvas == null) return Line(false, "Canvas 子物体顺序", new[] { "场景里没有 Canvas" });
            var problems = new List<string>();
            int last = -1;
            foreach (var name in CanvasOrder)
            {
                var child = canvas.transform.Find(name);
                if (child == null) { problems.Add("没有 " + name); continue; }
                int index = child.GetSiblingIndex();
                if (index < last) problems.Add(name + " 排在前一个之前（第 " + index + " 位）");
                last = index;
            }
            if (canvas.transform.Find("ResearchStartPanel") != null && canvas.transform.Find("ResearchStartPanel").GetSiblingIndex() != canvas.transform.childCount - 1)
                problems.Add("ResearchStartPanel 不是最后一个");
            return Line(problems.Count == 0, "Canvas 子物体顺序：提示文字、导航栏、推荐问题卡、限制提示条、练习选择卡、开始页", problems);
        }

        // ------------------------------------------------------------ 终审（2026-10-20）

        /// <summary>
        /// 终审 I1：头显的 Android 默认画质档是「PICO」（第 6 档，shadows = 0，总开关关着）。展台显示时要临时打开阴影，收起时还原；
        /// 编辑器默认是 Ultra 档，不切档测不出来。
        /// </summary>
        static IEnumerator RunDeviceShadows(List<string> report)
        {
            var problems = new List<string>();
            int savedLevel = QualitySettings.GetQualityLevel();
            int pico = Array.IndexOf(QualitySettings.names, "PICO");
            if (pico < 0) { report.Add(Line(false, "头显画质档的阴影", new[] { "没有名为 PICO 的画质档" })); yield break; }
            QualitySettings.SetQualityLevel(pico, true);
            yield return TourEditorRegression.Frames(2);
            var before = QualitySettings.shadows;
            var stage = ExhibitStage.Instance;
            if (stage == null) problems.Add("场景里没有 ExhibitStage");
            else
            {
                var e = stage.Show("seu_door_01");
                yield return TourEditorRegression.Frames(2);
                if (e == null) problems.Add("Show(seu_door_01) 返回 null");
                if (QualitySettings.shadows == ShadowQuality.Disable) problems.Add("PICO 档下展台显示时阴影总开关还是关的（展品不会有影子）");
                stage.Hide();
                yield return TourEditorRegression.Frames(2);
                if (QualitySettings.shadows != before) problems.Add("收起后阴影总开关是 " + QualitySettings.shadows + "，应还原为 " + before);
            }
            QualitySettings.SetQualityLevel(savedLevel, true);
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "头显画质档的阴影：PICO 档（阴影总开关关）下展台显示时打开阴影，收起后还原", problems));
        }

        /// <summary>终审 M1：玩完后再操作（再盖一枚、再拨弦、换楼），动画中完成说明和「重来」不能消失。</summary>
        static IEnumerator RunReplayAfterComplete(List<string> report)
        {
            var problems = new List<string>();
            float savedSpeed = TourExhibit.SpeedForTests;
            TourExhibit.SpeedForTests = 8f;
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_door_01", "test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.ExhibitId);
            yield return TourEditorRegression.Seconds(0.4);
            var e = ExhibitStage.Instance != null ? ExhibitStage.Instance.Current : null;
            if (e == null) problems.Add("展台没打开");
            else
            {
                for (int i = 0; i < 4; i++)
                {
                    e.Perform("stamp_" + i);
                    for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
                }
                yield return TourEditorRegression.Frames(2);
                string caption = Captions[0];
                if (PanelText("ExhibitHint") != caption) problems.Add("完成后提示「" + PanelText("ExhibitHint") + "」");
                if (!e.Perform("stamp_1")) problems.Add("完成后不能再盖");
                yield return TourEditorRegression.Frames(2);
                if (e.State != TourExhibit.Phase.Busy) problems.Add("再盖时没有在动画中（无法检查）");
                if (PanelText("ExhibitHint") != caption) problems.Add("完成后再盖、动画中提示变成「" + PanelText("ExhibitHint") + "」");
                var reset = PanelButton("ExhibitResetButton");
                if (reset == null || !reset.gameObject.activeSelf) problems.Add("完成后再盖、动画中「重来」不见了");
                for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
                e.ResetExhibit();
                yield return TourEditorRegression.Frames(2);
                if (PanelText("ExhibitHint") != "点一枚印章，在纸上盖印") problems.Add("重来后提示「" + PanelText("ExhibitHint") + "」");
                if (reset != null && reset.gameObject.activeSelf) problems.Add("重来后「重来」还在");
            }
            ResearchTestKit.ResetAll();
            TourExhibit.SpeedForTests = savedSpeed;
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "完成后再玩：动画中完成说明和「重来」保持显示，重来后回到初始提示", problems));
        }

        // ------------------------------------------------------------ 任务 11：展台开着时的渲染开销（E3d 同一口径）

        static int Number(string line, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(line ?? "", key + "=(\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        /// <summary>四站各打开展台、玩到完成（喷泉、粒子都在），记一行 E3d 口径的数据；三角面比没开展台时多出不超过 25,000。</summary>
        static IEnumerator RunPerf(List<string> report)
        {
            var problems = new List<string>();
            float savedSpeed = TourExhibit.SpeedForTests;
            TourExhibit.SpeedForTests = 8f;
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            string[] sites = { "seu_door_01", "seu_dlt_01", "seu_mei_01", "seu_qian_01" };
            string[][] plays =
            {
                new[] { "stamp_0", "stamp_1", "stamp_2", "stamp_3" },
                new[] { "drop", "drop", "drop" },
                new[] { "melody" },
                new[] { "build_1929", "build_today" },
            };
            for (int s = 0; s < sites.Length; s++)
            {
                RegionController.Instance.Activate(sites[s], "test");
                yield return TourEditorRegression.Seconds(0.3);
                string before = TourEditorRegression.PerfLine("没开展台 " + sites[s]);
                PanelManager.Instance.Open(PanelManager.ExhibitId);
                yield return TourEditorRegression.Seconds(0.5);
                var e = ExhibitStage.Instance != null ? ExhibitStage.Instance.Current : null;
                if (e == null) { problems.Add(sites[s] + " 展台没打开"); continue; }
                foreach (var id in plays[s])
                {
                    e.Perform(id);
                    for (double until = EditorApplication.timeSinceStartup + 6; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
                }
                yield return TourEditorRegression.Seconds(0.6);
                string after = TourEditorRegression.PerfLine("展台完成 " + sites[s]);
                report.Add(after);
                int extra = Number(after, "triangles") - Number(before, "triangles");
                if (extra > TriangleBudget) problems.Add(sites[s] + " 展台多出 " + extra + " 个三角形");
                if (Number(after, "batches") < 0) problems.Add(sites[s] + " 没取到批次数");
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
                RegionController.Instance.Leave("test");
                yield return TourEditorRegression.Frames(2);
            }
            ResearchTestKit.ResetAll();
            TourExhibit.SpeedForTests = savedSpeed;
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "性能：四站展台玩完时比没开展台多出的三角形 ≤ 25,000（各站数字见上面的 INFO）", problems));
        }

        // ------------------------------------------------------------ 截图（只在带截图运行时有图；不做判定）

        /// <summary>B 组里四站各截三张：开始、动画中途、玩完（喷泉、松针等粒子在实时渲染里）；再截导航栏。</summary>
        static IEnumerator RunShots(List<string> report)
        {
            float savedSpeed = TourExhibit.SpeedForTests;
            TourExhibit.SpeedForTests = 1f;
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            int shots = 0;
            string[] sites = { "seu_door_01", "seu_dlt_01", "seu_mei_01", "seu_qian_01" };
            string[] names = { "大门", "大礼堂", "梅庵", "前工院" };
            string[][] plays =
            {
                new[] { "stamp_0", "stamp_1", "stamp_2", "stamp_3" },
                new[] { "drop", "drop", "drop" },
                new[] { "string_4", "melody" },
                new[] { "build_1929", "build_today", "split" },
            };
            float[] midDelay = { 0.55f, 0.3f, 2.0f, 1.2f };
            for (int s = 0; s < sites.Length; s++)
            {
                RegionController.Instance.Activate(sites[s], "test");
                yield return TourEditorRegression.Seconds(0.3);
                if (s == 0) { TourEditorRegression.PanelShot("800_互动_导航栏"); shots++; }
                PanelManager.Instance.Open(PanelManager.ExhibitId);
                yield return TourEditorRegression.Seconds(0.6);
                var e = ExhibitStage.Instance != null ? ExhibitStage.Instance.Current : null;
                if (e == null) continue;
                TourEditorRegression.PanelShot((801 + s * 3) + "_互动_" + names[s] + "_开始");
                shots++;
                for (int i = 0; i < plays[s].Length; i++)
                {
                    bool last = i == plays[s].Length - 1;
                    e.Perform(plays[s][i]);
                    if (last)
                    {
                        yield return TourEditorRegression.Seconds(midDelay[s]);
                        TourEditorRegression.PanelShot((802 + s * 3) + "_互动_" + names[s] + "_动画中");
                        shots++;
                    }
                    for (double until = EditorApplication.timeSinceStartup + 12; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
                }
                yield return TourEditorRegression.Seconds(0.8);
                TourEditorRegression.PanelShot((803 + s * 3) + "_互动_" + names[s] + "_完成");
                shots++;
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
                RegionController.Instance.Leave("test");
                yield return TourEditorRegression.Frames(2);
            }
            ResearchTestKit.ResetAll();
            TourExhibit.SpeedForTests = savedSpeed;
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(true, "截图：导航栏和四站的开始 / 动画中 / 完成（" + (TourEditorRegression.CurrentShotDir != null ? shots + " 张" : "这次不截图") + "）"));
        }

        // ------------------------------------------------------------ 任务 10：研究日志

        static string Field(string line, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(line ?? "", "\"" + key + "\":\"?([^\",}]*)");
            return m.Success ? m.Groups[1].Value : "";
        }

        static List<string> Events(int mark, string type)
        {
            return ResearchLog.Since(mark).Where(l => l.Contains("\"type\":\"" + type + "\"")).ToList();
        }

        static IEnumerator RunResearch(List<string> report)
        {
            var problems = new List<string>();
            float savedSpeed = TourExhibit.SpeedForTests;
            TourExhibit.SpeedForTests = 8f;

            // B 组：盖两枚 → 2 条 exhibit_action；盖齐 → exhibit_complete；关面板 → exhibit_reset user_close
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_door_01", "test");
            yield return TourEditorRegression.Frames(2);
            int mark = ResearchLog.Mark;
            PanelManager.Instance.Open(PanelManager.ExhibitId);
            yield return TourEditorRegression.Seconds(0.3);
            var e = ExhibitStage.Instance != null ? ExhibitStage.Instance.Current : null;
            if (e == null) problems.Add("B 组：展台没打开");
            else
            {
                foreach (var id in new[] { "stamp_0", "stamp_1" })
                {
                    Click(PanelButton("ExhibitAction" + id[id.Length - 1]));
                    for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
                }
                var actions = Events(mark, "exhibit_action");
                if (actions.Count != 2) problems.Add("盖两枚后 exhibit_action " + actions.Count + " 条，应为 2");
                else
                {
                    if (Field(actions[0], "action") != "stamp_0" || Field(actions[0], "step") != "1" || Field(actions[0], "locationId") != "seu_door_01") problems.Add("第 1 条：" + actions[0]);
                    if (Field(actions[1], "action") != "stamp_1" || Field(actions[1], "step") != "2") problems.Add("第 2 条：" + actions[1]);
                }
                Click(PanelButton("ExhibitRotateLeft"));
                yield return TourEditorRegression.Frames(2);
                if (!Events(mark, "exhibit_action").Any(l => Field(l, "action") == "rotate_left")) problems.Add("转动没有记 rotate_left");
                foreach (var i in new[] { 2, 3 })
                {
                    Click(PanelButton("ExhibitAction" + i));
                    for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
                }
                yield return TourEditorRegression.Frames(2);
                var complete = Events(mark, "exhibit_complete");
                if (complete.Count != 1 || Field(complete.FirstOrDefault(), "actions") != "4") problems.Add("盖齐后 exhibit_complete：" + (complete.Count == 0 ? "没有" : complete[0]));
                long ms;
                if (complete.Count == 1 && (!long.TryParse(Field(complete[0], "ms"), out ms) || ms <= 0)) problems.Add("exhibit_complete 的 ms 不对：" + complete[0]);
                Click(PanelButton("ExhibitResetButton"));
                yield return TourEditorRegression.Frames(2);
                if (!Events(mark, "exhibit_reset").Any(l => Field(l, "reason") == "user")) problems.Add("点「重来」没有记 exhibit_reset user");
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
                if (!Events(mark, "exhibit_reset").Any(l => Field(l, "reason") == "user_close")) problems.Add("关面板没有记 exhibit_reset user_close：" + string.Join(" | ", Events(mark, "exhibit_reset").ToArray()));
            }
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);

            // 普通导览：同样操作不写日志
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.Demo, "");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_door_01", "test");
            yield return TourEditorRegression.Frames(2);
            mark = ResearchLog.Mark;
            PanelManager.Instance.Open(PanelManager.ExhibitId);
            yield return TourEditorRegression.Seconds(0.3);
            Click(PanelButton("ExhibitAction0"));
            yield return TourEditorRegression.Seconds(0.5);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            if (ResearchLog.Mark != mark) problems.Add("普通导览写了 " + (ResearchLog.Mark - mark) + " 条日志");
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);

            // C 组：主界面追问卡显示中打开展台 → 卡留着、挪到面板下方（2026-10-24 常驻）；展台开着时出卡通道被 channel_panel 挡住
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.C, "P003");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_door_01", "test");
            yield return TourEditorRegression.Frames(2);
            var card = UnityEngine.Object.FindObjectOfType<InvitationCard>(true);
            if (card == null) problems.Add("C 组：找不到 InvitationCard");
            else
            {
                card.ShowFollowup("四牌楼大门上的四个字是谁题写的？", "exhibit_test", ResearchClock.Now + 10.0, InvitationCard.Placement.Main);
                yield return TourEditorRegression.Frames(2);
                if (!card.Showing) problems.Add("C 组：测试卡没显示出来");
                PanelManager.Instance.Open(PanelManager.ExhibitId);
                yield return TourEditorRegression.Seconds(0.3);
                // 追问卡常驻（2026-10-24）：打开展台不收起，挪到面板下方
                if (!card.Showing || card.CurrentPlacement != InvitationCard.Placement.Panel) problems.Add("C 组：打开展台后追问卡应留着并挪到面板下方：" + (card.Showing ? card.CurrentPlacement.ToString() : "收起原因 " + card.LastReason));
                if (!ResearchChannel.Blockers(0).Contains(SupportRules.ChannelPanel)) problems.Add("C 组：展台开着时出卡通道没有被 channel_panel 挡住");
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
                if (card.Showing) card.OnCloseClicked();
            }

            ResearchTestKit.ResetAll();
            TourExhibit.SpeedForTests = savedSpeed;
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "研究日志：exhibit_action（盖印 step 1、2，转动）、exhibit_complete（4 个动作）、exhibit_reset（user / user_close）；普通导览不记；C 组追问卡遇展台挪到面板下方、展台开着不出卡", problems));
        }

        // ------------------------------------------------------------ 任务 9：导航、展台面板、讲解暂停

        const float NavStep = 176f; // 按钮宽 160 + 间距 16

        /// <summary>导航栏上显示中的按钮：名字 → 位置；同时给出底板宽。</summary>
        static Dictionary<string, Vector2> VisibleNav(out float width)
        {
            var result = new Dictionary<string, Vector2>();
            var bar = PanelManager.Instance != null ? (RectTransform)PanelManager.Instance.transform : null;
            width = bar != null ? bar.sizeDelta.x : 0f;
            if (bar == null) return result;
            foreach (Transform child in bar)
                if (child.gameObject.activeSelf && child.GetComponent<Button>() != null) result[child.name] = ((RectTransform)child).anchoredPosition;
            return result;
        }

        static void CheckNavRow(string label, int count, float width, Dictionary<string, Vector2> nav, float barWidth, bool exhibit, List<string> problems)
        {
            if (nav.Count != count) problems.Add(label + "：显示 " + nav.Count + " 个按钮，应为 " + count);
            if (nav.ContainsKey("NavExhibit") != exhibit) problems.Add(label + "：「互动」" + (exhibit ? "没有显示" : "不该显示"));
            var xs = new List<float>(nav.Values.Select(v => v.x));
            xs.Sort();
            for (int i = 1; i < xs.Count; i++)
                if (Mathf.Abs(xs[i] - xs[i - 1] - NavStep) > 0.5f) { problems.Add(label + "：按钮间距不是 176（会重叠）"); break; }
            if (xs.Count > 0 && Mathf.Abs(xs[0] + xs[xs.Count - 1]) > 0.5f) problems.Add(label + "：按钮没有居中");
            if (Mathf.Abs(barWidth - width) > 0.5f) problems.Add(label + "：底板宽 " + barWidth + "，应为 " + width);
            float edge = barWidth / 2000f; // Canvas 1 单位 = 2 m 外的 1 mm
            float degrees = Mathf.Atan2(edge, 2f) * Mathf.Rad2Deg;
            if (degrees > 20f) problems.Add(label + "：导航栏两端在 2 m 处 " + degrees.ToString("F1") + "°，超过 20°");
        }

        static IEnumerator RunNav(List<string> report)
        {
            var problems = new List<string>();
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            float width;
            var nav = VisibleNav(out width);
            CheckNavRow("没有会话", 8, 1426f, nav, width, true, problems);
            if (PanelManager.Instance.IsAvailable(PanelManager.ExhibitId)) problems.Add("没选地标时「互动」可用");

            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            nav = VisibleNav(out width);
            CheckNavRow("B 组", 7, 1250f, nav, width, true, problems); // B 组详情资料卡（2026-10-28）：B 组没有问答，与 A 组相同
            if (PanelManager.Instance.IsAvailable(PanelManager.ExhibitId)) problems.Add("B 组没选地点时「互动」可用");
            RegionController.Instance.Activate("seu_door_01", "test");
            yield return TourEditorRegression.Frames(2);
            if (!PanelManager.Instance.IsAvailable(PanelManager.ExhibitId)) problems.Add("B 组选了地点后「互动」不可用");
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);

            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.A, "P001");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            nav = VisibleNav(out width);
            CheckNavRow("A 组", 7, 1250f, nav, width, true, problems);
            if (nav.ContainsKey("NavQA")) problems.Add("A 组：「问答」不该显示");
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);

            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.Demo, "");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            nav = VisibleNav(out width);
            CheckNavRow("普通导览", 8, 1426f, nav, width, true, problems);
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);

            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002", new SessionOptions { Practice = true });
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            nav = VisibleNav(out width);
            if (nav.ContainsKey("NavExhibit")) problems.Add("练习：「互动」不该显示");
            if (PanelManager.Instance.Open(PanelManager.ExhibitId) || PanelManager.Instance.IsOpen(PanelManager.ExhibitId)) problems.Add("练习：Open(exhibit) 应返回 false、面板不开");
            ResearchFlow.Instance.EndSession("test");
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "导航：没有会话 / 普通导览 8 个按钮（宽 1426，两端 ≤ 20°）、A / B 组 7 个居中、练习没有「互动」且打不开、选地点前不可用", problems));
        }

        static Transform ExhibitPanelRoot()
        {
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>(true);
            return canvas != null ? canvas.transform.Find("PanelArea/ExhibitPanel") : null;
        }

        static Button PanelButton(string name)
        {
            var root = ExhibitPanelRoot();
            var t = root != null ? root.Find(name) : null;
            return t != null ? t.GetComponent<Button>() : null;
        }

        static string PanelText(string name)
        {
            var root = ExhibitPanelRoot();
            var t = root != null ? root.Find(name) : null;
            var text = t != null ? t.GetComponent<TMP_Text>() : null;
            return text != null ? text.text : null;
        }

        static void Click(Button button)
        {
            if (button == null) return;
            UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject, new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { pointerId = UIFeedback.RightPointerId }, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
        }

        static IEnumerator RunOpenClose(List<string> report)
        {
            var problems = new List<string>();
            float savedSpeed = TourExhibit.SpeedForTests;
            TourExhibit.SpeedForTests = 1f;
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_door_01", "test");
            yield return TourEditorRegression.Frames(2);
            var stage = ExhibitStage.Instance;
            if (stage == null) problems.Add("场景里没有 ExhibitStage");
            if (ExhibitPanelRoot() == null) problems.Add("没有 PanelArea/ExhibitPanel");
            if (problems.Count > 0)
            {
                ResearchTestKit.ResetAll();
                TourExhibit.SpeedForTests = savedSpeed;
                report.Add(Line(false, "展台面板：打开、按钮、中途离开后复位、关闭", problems));
                yield break;
            }

            // 打开：面板、舞台、标题、按钮
            Click(PanelManager.Instance.entries.First(x => x.id == PanelManager.ExhibitId).navButton);
            yield return TourEditorRegression.Seconds(0.4);
            if (!PanelManager.Instance.IsOpen(PanelManager.ExhibitId)) problems.Add("点「互动」后面板没开");
            if (stage.Current == null || stage.Current.locationId != "seu_door_01") problems.Add("舞台没显示大门");
            if (PanelText("ExhibitTitle") != "互动 · 校训印台") problems.Add("标题「" + PanelText("ExhibitTitle") + "」");
            if (PanelText("ExhibitHint") != "点一枚印章，在纸上盖印") problems.Add("提示「" + PanelText("ExhibitHint") + "」");
            var first = PanelButton("ExhibitAction0");
            var label = first != null ? first.GetComponentInChildren<TMP_Text>(true) : null;
            if (first == null || !first.gameObject.activeSelf || label == null || label.text != "盖·止") problems.Add("第 1 个动作按钮不是「盖·止」");
            if (PanelButton("ExhibitAction4") != null && PanelButton("ExhibitAction4").gameObject.activeSelf) problems.Add("大门只有 4 个动作，第 5 个按钮应隐藏");
            if (!AudioFeedback.ExhibitDucking) problems.Add("展台开着时背景音乐没有压低");

            // 转动按钮
            Click(PanelButton("ExhibitRotateRight"));
            yield return TourEditorRegression.Frames(2);
            if (Mathf.Abs(stage.Yaw - 30f) > 0.01f) problems.Add("点「转 ▶」后 Yaw = " + stage.Yaw);

            // 点动作：动画中按钮变灰
            Click(first);
            yield return TourEditorRegression.Frames(2);
            if (stage.Current == null || stage.Current.State != TourExhibit.Phase.Busy) problems.Add("点「盖·止」后没有开始动画");
            if (first != null && first.interactable) problems.Add("动画中「盖·止」还能点");

            // 中途离开的四种情况：每种之后舞台收起、循环声停；再打开从头开始、朝向回正
            string[] ways = { "切换地标", "离开当前地点", "打开「详情」", "结束参观" };
            for (int w = 0; w < ways.Length; w++)
            {
                if (w > 0)
                {
                    if (w == 3) { ResearchTestKit.AllowPopups(); ResearchFlow.Instance.StartSession(TourMode.B, "P002"); PanelManager.Instance.CloseCurrent(); yield return TourEditorRegression.Frames(2); }
                    RegionController.Instance.Activate("seu_dlt_01", "test");
                    yield return TourEditorRegression.Frames(2);
                    PanelManager.Instance.Open(PanelManager.ExhibitId);
                    yield return TourEditorRegression.Seconds(0.3);
                    var hall = stage.Current;
                    if (hall == null) { problems.Add(ways[w] + "：大礼堂展台没打开"); continue; }
                    TourExhibit.SpeedForTests = 8f;
                    for (int d = 0; d < 3; d++)
                    {
                        hall.Perform("drop");
                        for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && hall.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
                    }
                    if (!AudioFeedback.LoopPlaying) problems.Add(ways[w] + "：准备时喷泉水声没响");
                    stage.Rotate(-1);
                    hall.ResetExhibit();
                    hall.Perform("drop");
                    TourExhibit.SpeedForTests = 1f;
                    yield return TourEditorRegression.Frames(2);
                }
                switch (w)
                {
                    case 0: LandmarkSelector.Instance.SwitchLandmark(); break;
                    case 1: RegionController.Instance.Leave("test"); break;
                    case 2: PanelManager.Instance.Open(PanelManager.DetailId); break;
                    case 3: ResearchFlow.Instance.EndSession("test"); break;
                }
                yield return TourEditorRegression.Frames(3);
                if (PanelManager.Instance.IsOpen(PanelManager.ExhibitId)) problems.Add(ways[w] + "：展台面板还开着");
                if (stage.Current != null) problems.Add(ways[w] + "：舞台没收起");
                if (AudioFeedback.LoopPlaying) problems.Add(ways[w] + "：循环水声还在");
                if (Mathf.Abs(stage.Yaw) > 0.01f) problems.Add(ways[w] + "：朝向没回正");
                if (AudioFeedback.ExhibitDucking) problems.Add(ways[w] + "：背景音乐还压着");
                if (PanelManager.Instance.CurrentId != "") PanelManager.Instance.CloseCurrent();
            }

            // 再打开：从头开始
            ResearchTestKit.AllowPopups();
            ResearchFlow.Instance.StartSession(TourMode.B, "P002");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            RegionController.Instance.Activate("seu_door_01", "test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.ExhibitId);
            yield return TourEditorRegression.Seconds(0.3);
            if (stage.Current == null || stage.Current.Step != 0 || stage.Current.State != TourExhibit.Phase.Ready) problems.Add("再打开没有从头开始");
            if (Mathf.Abs(stage.Yaw) > 0.01f) problems.Add("再打开朝向不是正面");
            Click(PanelButton("ExhibitCloseButton"));
            yield return TourEditorRegression.Seconds(0.4);
            if (PanelManager.Instance.IsOpen(PanelManager.ExhibitId)) problems.Add("「关闭」没有关掉面板");

            ResearchTestKit.ResetAll();
            TourExhibit.SpeedForTests = savedSpeed;
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "展台面板：点「互动」打开大门、标题 / 提示 / 按钮、转动、动画中置灰；切换地标 / 离开地点 / 打开详情 / 结束参观后收起复位；再开从头开始；关闭", problems));
        }

        static IEnumerator RunNarrationPause(List<string> report)
        {
            var problems = new List<string>();
            foreach (var mode in new[] { TourMode.B, TourMode.Demo })
            {
                string label = mode == TourMode.B ? "B 组" : "普通导览";
                ResearchTestKit.ResetAll();
                ResearchTestKit.AllowPopups();
                ResearchFlow.Instance.StartSession(mode, mode == TourMode.Demo ? "" : "P002");
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Frames(2);
                RegionController.Instance.Activate("seu_dlt_01", "test");
                yield return TourEditorRegression.Seconds(0.5);
                var tracker = NarrationTracker.Instance;
                if (tracker == null) { problems.Add("没有 NarrationTracker"); break; }
                if (tracker.State != NarrationTracker.StatePlaying) { NarrationPlayback.PlayOrResume(); yield return TourEditorRegression.Seconds(0.3); }
                if (tracker.State != NarrationTracker.StatePlaying) { problems.Add(label + "：讲解没在播（" + tracker.State + "）"); continue; }
                PanelManager.Instance.Open(PanelManager.ExhibitId);
                yield return TourEditorRegression.Frames(3);
                if (tracker.State != NarrationTracker.StatePaused || tracker.PausedBy != "exhibit_panel") problems.Add(label + "：打开展台后讲解 " + tracker.State + " / " + tracker.PausedBy + "，应为 paused / exhibit_panel");
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Frames(3);
                if (!NarrationResumePrompt.Showing) problems.Add(label + "：关掉展台后没有「继续讲解」提示条");
            }
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "讲解暂停：B 组和普通导览里打开展台时讲解暂停（exhibit_panel），关掉后出「继续讲解」提示条", problems));
        }

        /// <summary>新界面文字在所用字体里都有（标题用标题字体子集，其余用正文字体）。</summary>
        static string CheckGlyphs()
        {
            var problems = new List<string>();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>("Assets/Tour/UI/TourUITheme.asset");
            if (theme == null || theme.titleFont == null || theme.bodyFont == null) return Line(false, "新界面文字不缺字", new[] { "主题或字体缺失" });
            foreach (var title in Titles)
            {
                uint[] missing;
                if (!theme.titleFont.HasCharacters(title, out missing, false, false)) problems.Add("标题字体缺「" + title + "」里的 " + Missing(missing));
            }
            var body = new List<string>(Captions) { "示意模型", "重来", "关闭", "转", "互动" };
            body.AddRange(new[] { "点一枚印章，在纸上盖印", "还差 3 枚，盖齐读成校训", "点「滴一滴水」，看看会发生什么", "再滴 2 滴", "拨一根弦，诗句会一个字一个字亮起", "已亮 1 / 10 个字",
                "点「1929 成形」，看前工院从图纸上长出来", "点「看今天」，看现在的前工院", "盖·止于至善", "滴一滴水", "一二三四五六七弦", "弹一曲", "1929 成形", "看今天", "分层", "合拢",
                "点「菜单」：讲解、详情、问答、挑战、影像、互动、进度、设置" }); // 叮东对话问答（2026-10-25）：「底部导航」→「点「菜单」」（原句加上「菜单」后一行放不下）
            foreach (var s in body)
            {
                uint[] missing;
                if (!theme.bodyFont.HasCharacters(s, out missing, true, false)) problems.Add("正文字体缺「" + s + "」里的 " + Missing(missing));
            }
            return Line(problems.Count == 0, "新界面文字不缺字（标题字体 4 个标题，正文字体的提示、按钮、说明）", problems);
        }

        static string Missing(uint[] codes)
        {
            if (codes == null) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var c in codes) sb.Append(char.ConvertFromUtf32((int)c));
            return sb.ToString();
        }

        // ------------------------------------------------------------ 任务 8：四站玩法（SpeedForTests = 4）

        /// <summary>场景里已有舞台就用它（任务 9 之后），否则临时建一个并记进 temps。</summary>
        static ExhibitStage StageFor(List<UnityEngine.Object> temps)
        {
            var stage = ExhibitStage.Instance != null ? ExhibitStage.Instance : UnityEngine.Object.FindObjectOfType<ExhibitStage>();
            if (stage != null) return stage;
            var go = new GameObject("TestExhibitStage");
            temps.Add(go);
            stage = go.AddComponent<ExhibitStage>();
            stage.catalog = AssetDatabase.LoadAssetAtPath<ExhibitCatalog>(CatalogPath);
            return stage;
        }

        // 注意：回归运行器只认 Frames / Seconds 两种等待，嵌套的 IEnumerator 会被当成「下一帧继续」，
        // 所以等动画走完要在例程里直接写轮询循环（不能抽成 yield return WaitIdle(...)）。

        static float Emission(Renderer r)
        {
            if (r == null) return -1f;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            return block.GetColor("_EmissionColor").maxColorComponent;
        }

        static Renderer RendererUnder(TourExhibit e, string path, string materialKey)
        {
            var node = e.transform.Find(path);
            if (node == null) return null;
            foreach (var r in node.GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial != null && r.sharedMaterial.name.EndsWith("_" + materialKey)) return r;
            return null;
        }

        static int Particles(TourExhibit e)
        {
            int n = 0;
            foreach (var ps in e.GetComponentsInChildren<ParticleSystem>(true)) n += ps.particleCount;
            return n;
        }

        static string Labels(TourExhibit e)
        {
            var list = new List<string>();
            foreach (var a in e.Actions) list.Add(a.id + "=" + a.label + (a.enabled ? "" : "（灰）"));
            return string.Join("、", list.ToArray());
        }

        static bool Active(TourExhibit e, string path)
        {
            var node = e.transform.Find(path);
            return node != null && node.gameObject.activeSelf;
        }

        static IEnumerator RunGate(List<string> report)
        {
            var temps = new List<UnityEngine.Object>();
            var problems = new List<string>();
            float saved = TourExhibit.SpeedForTests;
            TourExhibit.SpeedForTests = 4f;
            var stage = StageFor(temps);
            var e = stage.Show("seu_door_01");
            yield return TourEditorRegression.Frames(2);
            if (e == null) { report.Add(Line(false, "大门：盖印、连点、重复、盖齐、复位", new[] { "Show(seu_door_01) 返回 null（预制体上没有展品脚本？）" })); TourExhibit.SpeedForTests = saved; yield break; }
            int completed = 0;
            Action<TourExhibit> onCompleted = x => completed++;
            e.Completed += onCompleted;
            e.ResetExhibit();
            string expectLabels = "stamp_0=盖·止、stamp_1=盖·于、stamp_2=盖·至、stamp_3=盖·善";
            if (Labels(e) != expectLabels) problems.Add("初始按钮 " + Labels(e));
            if (e.Hint != "点一枚印章，在纸上盖印") problems.Add("初始提示「" + e.Hint + "」");
            var restSeal = e.transform.Find("Seals/Seal2").localPosition;

            bool ok = e.Perform("stamp_2");
            bool again = e.Perform("stamp_2"), other = e.Perform("stamp_3");
            if (!ok) problems.Add("Perform(stamp_2) 返回 false");
            if (again || other) problems.Add("动画中连点没有被挡住（" + again + "、" + other + "）");
            for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            if (e.Step != 1) problems.Add("盖一枚后 Step = " + e.Step);
            if (!Active(e, "Imprints/Imprint2")) problems.Add("Imprint2 没有出现");
            if (Active(e, "Imprints/Imprint0")) problems.Add("Imprint0 不该出现");
            if (e.Hint != "还差 3 枚，盖齐读成校训") problems.Add("盖一枚后提示「" + e.Hint + "」");
            if (Vector3.Distance(e.transform.Find("Seals/Seal2").localPosition, restSeal) > 1e-4f) problems.Add("印章没有回到原位");

            e.Perform("stamp_2");
            for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            if (e.Step != 2) problems.Add("重复盖同一枚后 Step = " + e.Step + "，应为 2");
            if (e.Hint != "还差 3 枚，盖齐读成校训") problems.Add("重复盖同一枚后提示「" + e.Hint + "」，不应少一枚");
            foreach (var id in new[] { "stamp_0", "stamp_1", "stamp_3" })
            {
                if (!e.Perform(id)) problems.Add("Perform(" + id + ") 返回 false");
                for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            }
            yield return TourEditorRegression.Frames(2);
            if (e.State != TourExhibit.Phase.Complete) problems.Add("盖齐后 State = " + e.State);
            if (completed != 1) problems.Add("Completed 触发 " + completed + " 次，应为 1");
            if (Emission(RendererUnder(e, "Lanterns/Lantern0", "lantern")) < 0.2f) problems.Add("盖齐后灯笼没有亮");
            if (Emission(RendererUnder(e, "Plaques/Plaque0", "text")) < 0.1f) problems.Add("盖齐后匾额没有泛光");

            e.ResetExhibit();
            yield return TourEditorRegression.Frames(1);
            if (e.Step != 0 || e.State != TourExhibit.Phase.Ready) problems.Add("复位后 Step = " + e.Step + "、State = " + e.State);
            for (int i = 0; i < 4; i++) if (Active(e, "Imprints/Imprint" + i)) problems.Add("复位后 Imprint" + i + " 还在");
            if (Emission(RendererUnder(e, "Lanterns/Lantern0", "lantern")) > 0.01f) problems.Add("复位后灯笼还亮着");

            e.Completed -= onCompleted;
            stage.Hide();
            TourExhibit.SpeedForTests = saved;
            foreach (var o in temps) if (o != null) UnityEngine.Object.DestroyImmediate(o); // 立即删：下一个例程的 FindObjectOfType 不能再找到临时舞台
            report.Add(Line(problems.Count == 0, "大门：四个盖印按钮、动画中连点被挡、重复盖不计、盖齐后灯笼和匾额亮、复位", problems));
        }

        static IEnumerator RunHall(List<string> report)
        {
            var temps = new List<UnityEngine.Object>();
            var problems = new List<string>();
            float saved = TourExhibit.SpeedForTests;
            TourExhibit.SpeedForTests = 4f;
            var stage = StageFor(temps);
            var e = stage.Show("seu_dlt_01");
            yield return TourEditorRegression.Frames(2);
            if (e == null) { report.Add(Line(false, "大礼堂：滴水、连点、喷泉、复位", new[] { "Show(seu_dlt_01) 返回 null" })); TourExhibit.SpeedForTests = saved; yield break; }
            e.ResetExhibit();
            if (Labels(e) != "drop=滴一滴水") problems.Add("初始按钮 " + Labels(e));
            if (e.Hint != "点「滴一滴水」，看看会发生什么") problems.Add("初始提示「" + e.Hint + "」");
            string[] hints = { "再滴 2 滴", "再滴 1 滴" };
            for (int i = 0; i < 3; i++)
            {
                if (!e.Perform("drop")) problems.Add("第 " + (i + 1) + " 滴 Perform 返回 false");
                if (e.Perform("drop")) problems.Add("第 " + (i + 1) + " 滴下落中连点没有被挡住");
                for (double until = EditorApplication.timeSinceStartup + 4; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
                if (i < 2 && e.Hint != hints[i]) problems.Add("第 " + (i + 1) + " 滴后提示「" + e.Hint + "」");
            }
            yield return TourEditorRegression.Frames(2);
            if (e.State != TourExhibit.Phase.Complete) problems.Add("3 滴后 State = " + e.State);
            if (!AudioFeedback.LoopPlaying) problems.Add("喷泉涌起后没有循环水声");
            if (!Active(e, "Sign")) problems.Add("字牌没有升起");
            if (e.Find("drop").enabled) problems.Add("完成后「滴一滴水」还能点");
            if (Emission(RendererUnder(e, "Hall/Dome", "copper")) < 0.1f) problems.Add("穹顶没有亮");
            if (Particles(e) == 0) problems.Add("喷泉没有水花粒子");

            e.ResetExhibit();
            yield return TourEditorRegression.Frames(2);
            if (AudioFeedback.LoopPlaying) problems.Add("复位后循环水声还在");
            if (Active(e, "Sign")) problems.Add("复位后字牌还在");
            if (Particles(e) != 0) problems.Add("复位后还有 " + Particles(e) + " 个粒子");
            if (Emission(RendererUnder(e, "Hall/Dome", "copper")) > 0.01f) problems.Add("复位后穹顶还亮着");

            stage.Hide();
            TourExhibit.SpeedForTests = saved;
            foreach (var o in temps) if (o != null) UnityEngine.Object.DestroyImmediate(o); // 立即删：下一个例程的 FindObjectOfType 不能再找到临时舞台
            report.Add(Line(problems.Count == 0, "大礼堂：滴三滴、下落中连点被挡、第 3 滴后喷泉 + 水声 + 穹顶亮 + 字牌、复位清空", problems));
        }

        static IEnumerator RunMeian(List<string> report)
        {
            var temps = new List<UnityEngine.Object>();
            var problems = new List<string>();
            float saved = TourExhibit.SpeedForTests;
            TourExhibit.SpeedForTests = 4f;
            var stage = StageFor(temps);
            var e = stage.Show("seu_mei_01");
            yield return TourEditorRegression.Frames(2);
            if (e == null) { report.Add(Line(false, "梅庵：拨弦、连点、弹一曲、复位", new[] { "Show(seu_mei_01) 返回 null" })); TourExhibit.SpeedForTests = saved; yield break; }
            e.ResetExhibit();
            string expect = "string_0=一弦、string_1=二弦、string_2=三弦、string_3=四弦、string_4=五弦、string_5=六弦、string_6=七弦、melody=弹一曲";
            if (Labels(e) != expect) problems.Add("初始按钮 " + Labels(e));
            if (e.Hint != "拨一根弦，诗句会一个字一个字亮起") problems.Add("初始提示「" + e.Hint + "」");

            if (!e.Perform("string_4")) problems.Add("Perform(string_4) 返回 false");
            if (e.Perform("string_4")) problems.Add("同一弦立刻再点没有被挡住");
            for (double until = EditorApplication.timeSinceStartup + 2; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            if (!Active(e, "Poem/Glyph0")) problems.Add("拨一下后第 1 个字没有亮");
            if (Active(e, "Poem/Glyph1")) problems.Add("拨一下亮了不止 1 个字");
            if (e.Hint != "已亮 1 / 10 个字") problems.Add("拨一下后提示「" + e.Hint + "」");
            if (AudioFeedback.LastClip == null || AudioFeedback.LastClip.name != "qin_5") problems.Add("五弦的声音是 " + (AudioFeedback.LastClip != null ? AudioFeedback.LastClip.name : "空"));

            if (!e.Perform("melody")) problems.Add("Perform(melody) 返回 false");
            foreach (var a in e.Actions) if (a.enabled) problems.Add("弹一曲时 " + a.id + " 还能点");
            for (double until = EditorApplication.timeSinceStartup + 6; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            for (int i = 0; i < 10; i++) if (!Active(e, "Poem/Glyph" + i)) { problems.Add("弹一曲后第 " + (i + 1) + " 个字没亮"); break; }
            if (e.State != TourExhibit.Phase.Complete) problems.Add("十字亮齐后 State = " + e.State);
            if (!e.Perform("string_0")) problems.Add("完成后一弦不能再弹");
            for (double until = EditorApplication.timeSinceStartup + 2; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            if (e.State != TourExhibit.Phase.Complete) problems.Add("完成后再弹 State = " + e.State);

            e.ResetExhibit();
            yield return TourEditorRegression.Frames(1);
            for (int i = 0; i < 10; i++) if (Active(e, "Poem/Glyph" + i)) { problems.Add("复位后第 " + (i + 1) + " 个字还亮着"); break; }

            stage.Hide();
            TourExhibit.SpeedForTests = saved;
            foreach (var o in temps) if (o != null) UnityEngine.Object.DestroyImmediate(o); // 立即删：下一个例程的 FindObjectOfType 不能再找到临时舞台
            report.Add(Line(problems.Count == 0, "梅庵：七弦 + 弹一曲、拨弦亮字和音高、连点被挡、弹一曲时置灰、亮齐后仍可弹、复位", problems));
        }

        static IEnumerator RunQian(List<string> report)
        {
            var temps = new List<UnityEngine.Object>();
            var problems = new List<string>();
            float saved = TourExhibit.SpeedForTests;
            TourExhibit.SpeedForTests = 4f;
            var stage = StageFor(temps);
            var e = stage.Show("seu_qian_01");
            yield return TourEditorRegression.Frames(2);
            if (e == null) { report.Add(Line(false, "前工院：成形、分层、合拢、看今天、复位", new[] { "Show(seu_qian_01) 返回 null" })); TourExhibit.SpeedForTests = saved; yield break; }
            e.ResetExhibit();
            if (Labels(e) != "build_1929=1929 成形、build_today=看今天（灰）、split=分层（灰）、merge=合拢（灰）") problems.Add("初始按钮 " + Labels(e));
            if (e.Hint != "点「1929 成形」，看前工院从图纸上长出来") problems.Add("初始提示「" + e.Hint + "」");

            if (!e.Perform("build_1929")) problems.Add("Perform(build_1929) 返回 false");
            if (e.Perform("split")) problems.Add("成形中点「分层」没有被挡住");
            for (double until = EditorApplication.timeSinceStartup + 4; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            if (!Active(e, "Old1929")) problems.Add("1929 原楼没有出现");
            foreach (var f in new[] { "Old1929/Floor0", "Old1929/Floor1", "Old1929/Roof" })
            {
                var node = e.transform.Find(f);
                if (node == null || Mathf.Abs(node.localScale.y - 1f) > 1e-3f) problems.Add(f + " 的 scale.y = " + (node != null ? node.localScale.y.ToString("F3") : "无"));
            }
            if (!e.Find("build_today").enabled) problems.Add("1929 成形后「看今天」还是灰的");
            if (e.Hint != "点「看今天」，看现在的前工院") problems.Add("成形后提示「" + e.Hint + "」");

            var floor1 = e.transform.Find("Old1929/Floor1");
            float merged = floor1.localPosition.y;
            e.Perform("split");
            for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            if (Mathf.Abs(floor1.localPosition.y - merged - 0.035f) > 0.005f) problems.Add("分层后 Floor1 上移 " + (floor1.localPosition.y - merged).ToString("F3") + " m，应为 0.035");
            if (e.Find("build_today").enabled) problems.Add("分层时「看今天」应置灰");
            e.Perform("merge");
            for (double until = EditorApplication.timeSinceStartup + 3; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            if (Mathf.Abs(floor1.localPosition.y - merged) > 1e-3f) problems.Add("合拢后 Floor1 没回原位");

            if (!e.Perform("build_today")) problems.Add("Perform(build_today) 返回 false");
            for (double until = EditorApplication.timeSinceStartup + 5; EditorApplication.timeSinceStartup < until && e.State == TourExhibit.Phase.Busy;) yield return TourEditorRegression.Frames(1);
            if (e.State != TourExhibit.Phase.Complete) problems.Add("看过两座楼后 State = " + e.State);
            if (Active(e, "Old1929")) problems.Add("看今天后旧楼还在");
            if (!Active(e, "Today")) problems.Add("现楼没有出现");

            e.ResetExhibit();
            yield return TourEditorRegression.Frames(1);
            if (Active(e, "Old1929") || Active(e, "Today")) problems.Add("复位后楼还在");

            stage.Hide();
            TourExhibit.SpeedForTests = saved;
            foreach (var o in temps) if (o != null) UnityEngine.Object.DestroyImmediate(o); // 立即删：下一个例程的 FindObjectOfType 不能再找到临时舞台
            report.Add(Line(problems.Count == 0, "前工院：1929 成形、成形中点分层被挡、分层上移 0.035 m 再合拢、看今天、完成、复位", problems));
        }

        // ------------------------------------------------------------ 任务 7：目录（计划「文案」表）

        public const string CatalogPath = "Assets/Tour/Exhibits/ExhibitCatalog.asset";
        public static readonly string[] Sites = { "seu_door_01", "seu_dlt_01", "seu_mei_01", "seu_qian_01" };
        public static readonly string[] Titles = { "互动 · 校训印台", "互动 · 滴水涌泉", "互动 · 松风琴韵", "互动 · 图纸成形" };
        public static readonly string[] Captions =
        {
            "东南大学校训：止于至善",
            "2002 年百年校庆时，大礼堂前增建涌泉池，寓意师生对父母、母校和社会之恩当涌泉相报",
            "南高时期王燕卿在梅庵教授古琴，梅庵琴派由此得名；诗句出自刘长卿《听弹琴》",
            "1929 年始建为两层教学楼，1957 年命名前工院，1987 年原地重建",
        };
        public static readonly string[] Prefabs =
        {
            "Assets/Tour/Exhibits/Gate/GateExhibit.prefab", "Assets/Tour/Exhibits/Hall/HallExhibit.prefab",
            "Assets/Tour/Exhibits/Meian/MeianExhibit.prefab", "Assets/Tour/Exhibits/Qian/QianExhibit.prefab",
        };

        static string CheckCatalog()
        {
            var problems = new List<string>();
            var catalog = AssetDatabase.LoadAssetAtPath<ExhibitCatalog>(CatalogPath);
            if (catalog == null) return Line(false, "展品目录：四站的预制体、标题、完成说明、内容状态", new[] { "没有 " + CatalogPath });
            if (catalog.entries.Length != 4) problems.Add("条目 " + catalog.entries.Length + " 个，应为 4");
            for (int i = 0; i < Sites.Length; i++)
            {
                var e = catalog.Find(Sites[i]);
                if (e == null) { problems.Add("没有 " + Sites[i]); continue; }
                if (e.title != Titles[i]) problems.Add(Sites[i] + " 标题「" + e.title + "」");
                if (e.caption != Captions[i]) problems.Add(Sites[i] + " 说明「" + e.caption + "」");
                if (e.contentStatus != "草稿·待审核") problems.Add(Sites[i] + " 内容状态「" + e.contentStatus + "」");
                if (e.prefab == null || AssetDatabase.GetAssetPath(e.prefab) != Prefabs[i]) problems.Add(Sites[i] + " 预制体 " + (e.prefab == null ? "空" : AssetDatabase.GetAssetPath(e.prefab)));
            }
            return Line(problems.Count == 0, "展品目录：四站的预制体、标题、完成说明、内容状态（草稿·待审核）", problems);
        }

        // ------------------------------------------------------------ 任务 7：舞台和展品基类

        /// <summary>
        /// 用探针展品（Dev/ExhibitProbe：一个 1 s 的动作，期间放喷泉循环声）和临时目录测舞台：
        /// 只显示一站；摆在相机到展台面板中心的连线上 1.9 m、底座低 0.16 m；转动每次 30°、最多 ±60°；
        /// 进后台时动作和循环声暂停、回来接着走；收起后隐藏、朝向回正、循环声停、阴影设置还原。
        /// </summary>
        static IEnumerator RunStageCore(List<string> report)
        {
            var temps = new List<UnityEngine.Object>();
            var problems = new List<string>();
            float savedSpeed = TourExhibit.SpeedForTests;
            float savedShadow = QualitySettings.shadowDistance;
            ExhibitStage stage = null;
            // 临时舞台的 Awake 会改动现有灯光的遮罩，必须保留正式展台主光供后续渲染和性能检查。
            var lightMasks = UnityEngine.Object.FindObjectsOfType<Light>(true).ToDictionary(light => light, light => light.cullingMask);
            try
            {
                TourExhibit.SpeedForTests = 1f;
                var probeA = new GameObject("ProbeA");
                probeA.SetActive(false);
                var probe = probeA.AddComponent<ExhibitProbe>();
                probe.loopClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Tour/Exhibits/Audio/fountain_loop.wav");
                var probeB = new GameObject("ProbeB");
                probeB.SetActive(false);
                probeB.AddComponent<ExhibitProbe>();
                var catalog = ScriptableObject.CreateInstance<ExhibitCatalog>();
                catalog.entries = new[]
                {
                    new ExhibitCatalog.Entry { locationId = "test_a", title = "探针 A", prefab = probeA },
                    new ExhibitCatalog.Entry { locationId = "test_b", title = "探针 B", prefab = probeB },
                };
                temps.Add(probeA);
                temps.Add(probeB);
                temps.Add(catalog);
                var stageGo = new GameObject("TestExhibitStage");
                temps.Add(stageGo);
                stage = stageGo.AddComponent<ExhibitStage>();
                stage.catalog = catalog;
            }
            catch (Exception e)
            {
                problems.Add("准备失败：" + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                foreach (var pair in lightMasks)
                    if (pair.Key != null) pair.Key.cullingMask = pair.Value;
            }
            if (problems.Count > 0)
            {
                report.Add(Line(false, "舞台：只显示一站、位置、转动、后台暂停、收起复位", problems));
                foreach (var o in temps) if (o != null) UnityEngine.Object.DestroyImmediate(o); // 立即删：下一个例程的 FindObjectOfType 不能再找到临时舞台
                yield break;
            }

            yield return TourEditorRegression.Frames(2);
            var b = stage.Show("test_b");
            var a = stage.Show("test_a");
            yield return TourEditorRegression.Frames(2);
            if (a == null) problems.Add("Show(test_a) 返回 null");
            if (b != null && b.gameObject.activeInHierarchy) problems.Add("换到 A 以后 B 还显示着");
            if (a != null && !a.gameObject.activeInHierarchy) problems.Add("A 没有显示");
            if (stage.Current != a) problems.Add("Current 不是 A");
            if (!ExhibitLighting.Entered || Mathf.Abs(QualitySettings.shadowDistance - ExhibitLighting.ShadowDistance) > 1e-3f) problems.Add("显示时阴影距离 " + QualitySettings.shadowDistance + "，应为 4");
            if (stage.Show("nowhere") != null) problems.Add("目录里没有的地点也返回了展品");

            // 位置：在相机到展台面板中心的连线上 1.9 m，底座比连线低 0.16 m（沿 Canvas 的上方向）
            var cam = Camera.main;
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            var area = canvas != null ? canvas.transform.Find("PanelArea") : null;
            if (cam == null || area == null) problems.Add("找不到相机或 PanelArea");
            else
            {
                var up = canvas.transform.up;
                var center = area.position + up * ExhibitLayout.PanelRaise;
                var dir = (center - cam.transform.position).normalized;
                var expect = cam.transform.position + dir * ExhibitLayout.Distance - up * ExhibitLayout.BaseBelowPanel;
                float off = Vector3.Distance(stage.transform.position, expect);
                if (off > 0.005f) problems.Add("舞台位置偏了 " + off.ToString("F4") + " m（" + stage.transform.position.ToString("F3") + "，应为 " + expect.ToString("F3") + "）");
                float angle = Vector3.Angle(stage.transform.position + up * ExhibitLayout.BaseBelowPanel - cam.transform.position, dir);
                if (angle > 1f) problems.Add("舞台方向偏了 " + angle.ToString("F2") + "°");
            }

            // 转动：每次 30°，到 ±60° 为止
            bool r1 = stage.Rotate(1), r2 = stage.Rotate(1), r3 = stage.Rotate(1);
            // 编辑器里游戏时间比真实时间慢：轮询到转到位（最多 2 s），不固定等待。
            for (double until = EditorApplication.timeSinceStartup + 2.0; EditorApplication.timeSinceStartup < until;)
            {
                if (a != null && Mathf.Abs(Mathf.DeltaAngle(a.transform.parent.localEulerAngles.y, 60f)) <= 0.5f) break;
                yield return TourEditorRegression.Frames(1);
            }
            if (!r1 || !r2 || r3) problems.Add("连转三次右转的结果 " + r1 + "、" + r2 + "、" + r3 + "，应为 True、True、False");
            if (Mathf.Abs(stage.Yaw - 60f) > 0.01f) problems.Add("Yaw " + stage.Yaw + "，应为 60");
            if (a != null && Mathf.Abs(Mathf.DeltaAngle(a.transform.parent.localEulerAngles.y, 60f)) > 0.5f) problems.Add("模型实际转到 " + a.transform.parent.localEulerAngles.y.ToString("F1") + "°");

            // 后台：动作中进后台，动作和循环声都停；回前台后接着走完
            if (a != null)
            {
                bool first = a.Perform(ExhibitProbe.ActionId);
                bool second = a.Perform(ExhibitProbe.ActionId);
                if (!first) problems.Add("Perform 返回 false");
                if (second) problems.Add("动画中再点没有被挡住");
                if (a.State != TourExhibit.Phase.Busy) problems.Add("动作中 State = " + a.State);
                yield return TourEditorRegression.Seconds(0.3);
                if (!AudioFeedback.LoopPlaying) problems.Add("动作中循环声没在响");
                stage.ApplicationPaused(true);
                float elapsed = AsProbe(a).Elapsed;
                yield return TourEditorRegression.Seconds(0.6);
                if (Mathf.Abs(AsProbe(a).Elapsed - elapsed) > 0.02f) problems.Add("进后台 0.6 s 动作还在走（" + elapsed.ToString("F2") + " → " + AsProbe(a).Elapsed.ToString("F2") + "）");
                if (AudioFeedback.LoopPlaying) problems.Add("进后台后循环声还在响");
                stage.ApplicationPaused(false);
                for (double until = EditorApplication.timeSinceStartup + 3.0; EditorApplication.timeSinceStartup < until && a.State == TourExhibit.Phase.Busy;)
                    yield return TourEditorRegression.Frames(1);
                if (a.State != TourExhibit.Phase.Complete) problems.Add("回前台 3 s 内没有走完：State = " + a.State + "，应为 Complete");
                if (a.Step != 1) problems.Add("Step = " + a.Step + "，应为 1");
            }

            // 收起：隐藏、朝向回正、循环声停、阴影设置还原
            stage.Hide();
            yield return TourEditorRegression.Frames(2);
            if (a != null && a.gameObject.activeInHierarchy) problems.Add("Hide 后 A 还显示着");
            if (stage.Current != null) problems.Add("Hide 后 Current 不为空");
            if (Mathf.Abs(stage.Yaw) > 0.01f) problems.Add("Hide 后 Yaw = " + stage.Yaw);
            if (AudioFeedback.LoopPlaying) problems.Add("Hide 后循环声还在响");
            if (ExhibitLighting.Entered || Mathf.Abs(QualitySettings.shadowDistance - savedShadow) > 1e-3f) problems.Add("Hide 后阴影距离 " + QualitySettings.shadowDistance + "，应还原为 " + savedShadow);
            var again = stage.Show("test_a");
            yield return TourEditorRegression.Frames(1);
            if (again != null && (again.Step != 0 || again.State != TourExhibit.Phase.Ready)) problems.Add("再打开时 Step = " + again.Step + "、State = " + again.State + "，应从头开始");
            stage.Hide();

            TourExhibit.SpeedForTests = savedSpeed;
            foreach (var o in temps) if (o != null) UnityEngine.Object.DestroyImmediate(o); // 立即删：下一个例程的 FindObjectOfType 不能再找到临时舞台
            report.Add(Line(problems.Count == 0, "舞台：只显示一站、位置、转动、后台暂停、收起复位", problems));
        }

        static ExhibitProbe AsProbe(TourExhibit e)
        {
            return (ExhibitProbe)e;
        }

        // ------------------------------------------------------------ 任务 2～5：模型预算、尺寸、子物体

        public const int TriangleBudget = 25000, MaterialBudget = 10, ParticleBudget = 300;

        static readonly string[] GateParts =
        {
            "Base", "Gate", "Plaques/Plaque0", "Plaques/Plaque1", "Plaques/Plaque2", "Plaques/Plaque3",
            "Lanterns/Lantern0", "Lanterns/Lantern1", "Lanterns/Lantern2", "Lanterns/Lantern3", "Desk", "Paper",
            "Seals/Seal0/Body", "Seals/Seal0/Knob", "Seals/Seal0/Face", "Seals/Seal1/Body", "Seals/Seal1/Knob", "Seals/Seal1/Face",
            "Seals/Seal2/Body", "Seals/Seal2/Knob", "Seals/Seal2/Face", "Seals/Seal3/Body", "Seals/Seal3/Knob", "Seals/Seal3/Face",
            "Imprints/Imprint0", "Imprints/Imprint1", "Imprints/Imprint2", "Imprints/Imprint3", "FxAnchor",
        };

        // 穹顶亮起用 Dome 材质的发光（MaterialPropertyBlock），没有单独的 DomeGlow 物体（任务 3 裁定）。
        static readonly string[] HallParts =
        {
            "Base", "Hall/Dome", "Hall/Portico", "Hall/Wings", "Pool/Rim", "Pool/Water", "Pool/Bowl",
            "Pool/Sprays/Spray0", "Pool/Sprays/Spray1", "Pool/Sprays/Spray2", "Pool/Sprays/Spray3", "Pool/Sprays/Spray4", "Pool/Sprays/Spray5",
            "Ripples/Ripple0", "Ripples/Ripple1", "Ripples/Ripple2", "Drop", "Sign", "FxAnchor",
        };

        static readonly string[] MeianParts =
        {
            "Base", "House", "House/Plaque", "Pine", "Pine/Canopy", "Table", "Qin",
            "Qin/Strings/String0", "Qin/Strings/String1", "Qin/Strings/String2", "Qin/Strings/String3", "Qin/Strings/String4", "Qin/Strings/String5", "Qin/Strings/String6",
            "Poem/Glyph0", "Poem/Glyph1", "Poem/Glyph2", "Poem/Glyph3", "Poem/Glyph4", "Poem/Glyph5", "Poem/Glyph6", "Poem/Glyph7", "Poem/Glyph8", "Poem/Glyph9", "FxAnchor",
        };

        // 两座楼初始都隐藏；每个 Floor / Roof 的原点在自己底面（成形时沿 Y 缩放，分层时上移）。
        static readonly string[] QianParts =
        {
            "Base", "Table", "Blueprint", "Blueprint/Lines", "Old1929/Floor0", "Old1929/Floor1", "Old1929/Roof",
            "Today/Floor0", "Today/Floor1", "Today/Floor2", "Today/Floor3", "Today/Floor4", "Today/Roof", "FxAnchor",
        };

        /// <summary>
        /// 预制体存在、子物体齐全；三角面 ≤ 25,000、材质 ≤ 10（含隐藏的部件）；
        /// 显示中的部件 bounds 宽 0.70～0.85 m、深 ≤ 0.50 m、高 ≤ 0.45 m（原点在底座顶面中心，底座在原点下方）。
        /// </summary>
        static string CheckModel(string title, string path, string[] parts)
        {
            var problems = new List<string>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) return Line(false, title + "：预制体、子物体、面数和尺寸", new[] { "没有 " + path });
            foreach (var part in parts)
                if (prefab.transform.Find(part) == null) problems.Add("缺子物体 " + part);
            int triangles = 0;
            var materials = new HashSet<Material>();
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null) triangles += filter.sharedMesh.triangles.Length / 3;
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer) continue; // 粒子材质是四站共用的两份，单独按粒子数预算
                foreach (var m in renderer.sharedMaterials)
                {
                    if (m == null) problems.Add(renderer.name + " 有空材质");
                    else materials.Add(m);
                }
            }
            int maxParticles = 0;
            foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true)) maxParticles += ps.main.maxParticles;
            if (maxParticles > ParticleBudget) problems.Add("粒子上限合计 " + maxParticles + " > " + ParticleBudget);
            if (triangles > TriangleBudget) problems.Add("三角面 " + triangles + " > " + TriangleBudget);
            if (materials.Count > MaterialBudget) problems.Add("材质 " + materials.Count + " > " + MaterialBudget);
            bool any = false;
            var bounds = new Bounds();
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(false))
            {
                if (filter.sharedMesh == null) continue;
                var local = filter.sharedMesh.bounds;
                var m = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(corner);
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }
            }
            var size = bounds.size;
            if (!any) problems.Add("没有显示中的网格");
            else
            {
                if (size.x < 0.70f || size.x > 0.85f) problems.Add("宽 " + size.x.ToString("F3") + " m，应在 0.70～0.85");
                if (size.z > 0.50f) problems.Add("深 " + size.z.ToString("F3") + " m > 0.50");
                if (bounds.max.y > 0.45f) problems.Add("高 " + bounds.max.y.ToString("F3") + " m > 0.45");
                if (bounds.min.y > -0.005f) problems.Add("底座没有在原点下方（min.y = " + bounds.min.y.ToString("F3") + "）");
            }
            return Line(problems.Count == 0, title + "：预制体、子物体、面数（" + triangles + "）、材质（" + materials.Count + "）和尺寸（" + size.x.ToString("F2") + "×" + size.z.ToString("F2") + "×" + bounds.max.y.ToString("F2") + " m）", problems);
        }

        // ------------------------------------------------------------ 任务 6：音效

        public static readonly string[] AudioFiles =
        {
            "drop", "splash", "fountain_loop", "stamp", "build_tick", "qin_1", "qin_2", "qin_3", "qin_4", "qin_5", "qin_6", "qin_7",
        };

        /// <summary>12 个合成音效都在；短音效 Decompress On Load + ADPCM，喷泉循环 Compressed In Memory + Vorbis；全部预载、单声道、44.1 kHz。</summary>
        static string CheckAudioImport()
        {
            var problems = new List<string>();
            foreach (var name in AudioFiles)
            {
                string path = "Assets/Tour/Exhibits/Audio/" + name + ".wav";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (importer == null || clip == null) { problems.Add("没有 " + path); continue; }
                var s = importer.defaultSampleSettings;
                bool loop = name == "fountain_loop";
                var load = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                var format = loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
                if (s.loadType != load) problems.Add(name + " loadType " + s.loadType);
                if (s.compressionFormat != format) problems.Add(name + " 格式 " + s.compressionFormat);
                if (!s.preloadAudioData) problems.Add(name + " 没有预载");
                if (clip.channels != 1 || clip.frequency != 44100) problems.Add(name + " " + clip.channels + " 声道 " + clip.frequency + " Hz");
            }
            return Line(problems.Count == 0, "12 个合成音效的导入设置（短音 ADPCM 解压载入、喷泉 Vorbis 压缩载入、预载、单声道 44.1 kHz）", problems);
        }

        // ------------------------------------------------------------ 任务 1：几何工具

        /// <summary>网格本身合法：顶点、法线没有 NaN，法线是单位长度，三角索引在范围内，bounds 有限。</summary>
        static void CheckMesh(string label, Mesh mesh, List<string> problems)
        {
            if (mesh == null) { problems.Add(label + "：网格为空"); return; }
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var triangles = mesh.triangles;
            if (vertices.Length == 0) problems.Add(label + "：没有顶点");
            if (normals.Length != vertices.Length) problems.Add(label + "：法线 " + normals.Length + " 个，顶点 " + vertices.Length + " 个");
            if (mesh.uv.Length != vertices.Length) problems.Add(label + "：UV " + mesh.uv.Length + " 个，顶点 " + vertices.Length + " 个");
            if (triangles.Length % 3 != 0) problems.Add(label + "：三角索引数不是 3 的倍数");
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                if (float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z))
                { problems.Add(label + "：顶点 " + i + " 非法 " + v); break; }
                if (i < normals.Length && Mathf.Abs(normals[i].magnitude - 1f) > 1e-3f)
                { problems.Add(label + "：法线 " + i + " 长度 " + normals[i].magnitude.ToString("F4")); break; }
            }
            foreach (int index in triangles)
                if (index < 0 || index >= vertices.Length) { problems.Add(label + "：三角索引 " + index + " 越界"); break; }
            var size = mesh.bounds.size;
            if (float.IsNaN(size.x) || float.IsInfinity(size.x) || float.IsNaN(size.y) || float.IsNaN(size.z)) problems.Add(label + "：bounds 非法");
        }

        static void Expect(string label, bool ok, string detail, List<string> problems)
        {
            if (!ok) problems.Add(label + "：" + detail);
        }

        static bool Near(Vector3 a, Vector3 b, float tolerance)
        {
            return Mathf.Abs(a.x - b.x) <= tolerance && Mathf.Abs(a.y - b.y) <= tolerance && Mathf.Abs(a.z - b.z) <= tolerance;
        }

        /// <summary>每个三角形的几何法线（按 Unity 的顺时针正面）都朝离开 center 的方向。</summary>
        static int InwardTriangles(Mesh mesh, Vector3 center)
        {
            var v = mesh.vertices;
            var t = mesh.triangles;
            int bad = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-14f) continue;
                if (Vector3.Dot(n, (a + b + c) / 3f - center) <= 0f) bad++;
            }
            return bad;
        }

        /// <summary>闭合网格的有符号体积（散度定理）；三角朝外时为正。</summary>
        static float SignedVolume(Mesh mesh)
        {
            var v = mesh.vertices;
            var t = mesh.triangles;
            double sum = 0;
            for (int i = 0; i < t.Length; i += 3) sum += Vector3.Dot(v[t[i]], Vector3.Cross(v[t[i + 1]], v[t[i + 2]]));
            return (float)(sum / 6.0);
        }

        static string CheckGeometryKit()
        {
            var problems = new List<string>();
            var made = new List<Mesh>();
            Func<string, MeshBuilder, Mesh> build = (name, builder) =>
            {
                var mesh = builder.ToMesh(name);
                made.Add(mesh);
                CheckMesh(name, mesh, problems);
                return mesh;
            };
            try
            {
                var box = build("Box", ExhibitMeshKit.Box(Vector3.one, 0f));
                Expect("Box", box.triangles.Length / 3 == 12, "三角 " + box.triangles.Length / 3 + "，应为 12", problems);
                Expect("Box", Near(box.bounds.size, Vector3.one, 1e-4f) && Near(box.bounds.center, new Vector3(0f, 0.5f, 0f), 1e-4f), "bounds " + box.bounds, problems);
                Expect("Box", InwardTriangles(box, new Vector3(0f, 0.5f, 0f)) == 0, "有三角朝里", problems);

                var bevel = build("BevelBox", ExhibitMeshKit.Box(new Vector3(0.2f, 0.1f, 0.3f), 0.01f));
                Expect("BevelBox", bevel.triangles.Length / 3 == 44, "三角 " + bevel.triangles.Length / 3 + "，应为 44", problems);
                Expect("BevelBox", Near(bevel.bounds.size, new Vector3(0.2f, 0.1f, 0.3f), 1e-4f), "bounds " + bevel.bounds, problems);
                Expect("BevelBox", InwardTriangles(bevel, new Vector3(0f, 0.05f, 0f)) == 0, "有三角朝里", problems);

                var cylinder = build("Cylinder", ExhibitMeshKit.Cylinder(0.1f, 0.2f, 16, true));
                Expect("Cylinder", cylinder.triangles.Length / 3 == 64, "三角 " + cylinder.triangles.Length / 3 + "，应为 64", problems);
                Expect("Cylinder", Near(cylinder.bounds.size, new Vector3(0.2f, 0.2f, 0.2f), 1e-3f), "bounds " + cylinder.bounds, problems);
                Expect("Cylinder", InwardTriangles(cylinder, new Vector3(0f, 0.1f, 0f)) == 0, "有三角朝里", problems);

                // 穹顶：四分之一圆的旋转体，平滑法线朝外。
                var profile = new Vector2[9];
                for (int i = 0; i < profile.Length; i++)
                {
                    float a = Mathf.PI / 2f * i / (profile.Length - 1);
                    profile[i] = new Vector2(0.1f * Mathf.Cos(a), 0.1f * Mathf.Sin(a));
                }
                var dome = build("Lathe", ExhibitMeshKit.Lathe(profile, 24));
                var dv = dome.vertices;
                var dn = dome.normals;
                int inwardNormals = 0;
                for (int i = 0; i < dv.Length; i++) if (Vector3.Dot(dn[i], dv[i]) <= 0f) inwardNormals++;
                Expect("Lathe", inwardNormals == 0, inwardNormals + " 个顶点法线朝里", problems);
                Expect("Lathe", InwardTriangles(dome, Vector3.zero) == 0, "有三角朝里", problems);
                Expect("Lathe", Near(dome.bounds.size, new Vector3(0.2f, 0.1f, 0.2f), 2e-3f), "bounds " + dome.bounds, problems);

                var pillar = build("FlutedPillar", ExhibitMeshKit.FlutedPillar(0.045f, 0.3f, 3));
                Expect("FlutedPillar", Near(pillar.bounds.size, new Vector3(0.045f, 0.3f, 0.045f), 1e-4f) && Mathf.Abs(pillar.bounds.min.y) < 1e-5f, "bounds " + pillar.bounds, problems);
                float s = 0.045f / 7f, g = 0.045f * 0.06f;
                float pillarVolume = 0.045f * 0.045f * 0.3f - 4 * 3 * s * g * 0.3f;
                Expect("FlutedPillar", Mathf.Abs(SignedVolume(pillar) - pillarVolume) < pillarVolume * 1e-3f, "有符号体积 " + SignedVolume(pillar).ToString("E4") + "，应为 " + pillarVolume.ToString("E4") + "（负数说明朝向反了）", problems);

                var square = new[] { new Vector2(-0.5f, 0f), new Vector2(-0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0f) };
                var slab = build("Extrude", ExhibitMeshKit.Extrude(square, 0.1f));
                Expect("Extrude", slab.triangles.Length / 3 == 12, "三角 " + slab.triangles.Length / 3 + "，应为 12", problems);
                Expect("Extrude", Near(slab.bounds.size, new Vector3(1f, 1f, 0.1f), 1e-4f) && Mathf.Abs(slab.bounds.center.z) < 1e-5f, "bounds " + slab.bounds, problems);
                Expect("Extrude", InwardTriangles(slab, new Vector3(0f, 0.5f, 0f)) == 0, "有三角朝里", problems);

                // 凹多边形（L 形）也要三角化对：面积守恒。
                var ell = new[] { new Vector2(0f, 0f), new Vector2(0f, 2f), new Vector2(1f, 2f), new Vector2(1f, 1f), new Vector2(2f, 1f), new Vector2(2f, 0f) };
                var ellMesh = build("ExtrudeL", ExhibitMeshKit.Extrude(ell, 0.1f));
                float capArea = 0f;
                var ev = ellMesh.vertices;
                var et = ellMesh.triangles;
                for (int i = 0; i < et.Length; i += 3)
                {
                    Vector3 a = ev[et[i]], b = ev[et[i + 1]], c = ev[et[i + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    if (Mathf.Abs(n.normalized.z) > 0.99f) capArea += n.magnitude / 2f;
                }
                Expect("ExtrudeL", Mathf.Abs(SignedVolume(ellMesh) - 0.3f) < 1e-4f, "有符号体积 " + SignedVolume(ellMesh).ToString("F5") + "，应为 0.3", problems);
                Expect("ExtrudeL", Mathf.Abs(capArea - 6f) < 1e-3f, "两个端面面积和 " + capArea.ToString("F4") + "，应为 6", problems);

                var moulding = build("Moulding", ExhibitMeshKit.Moulding(new[] { new Vector2(0f, 0f), new Vector2(0f, 0.02f), new Vector2(0.01f, 0.03f), new Vector2(0.01f, 0f) }, 0.6f));
                Expect("Moulding", Mathf.Abs(moulding.bounds.size.x - 0.6f) < 1e-4f && Mathf.Abs(moulding.bounds.center.x) < 1e-5f, "bounds " + moulding.bounds, problems);

                var grid = build("WindowGrid", ExhibitMeshKit.WindowGrid(new Vector2(0.02f, 0.03f), 3, 2, 0.004f));
                Expect("WindowGrid", Near(grid.bounds.size, new Vector3(3 * 0.02f + 4 * 0.004f, 2 * 0.03f + 3 * 0.004f, 0.004f), 1e-4f), "bounds " + grid.bounds, problems);

                var quad = build("Quad", ExhibitMeshKit.Quad(new Vector2(0.05f, 0.04f)));
                Expect("Quad", quad.triangles.Length == 6 && quad.normals[0].z < -0.99f, "应为朝 -Z 的两个三角", problems);

                // 合并 + 变换：法线跟着旋转。
                var merged = new MeshBuilder();
                merged.Add(ExhibitMeshKit.Quad(Vector2.one), Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, 90f, 0f), Vector3.one));
                merged.Add(ExhibitMeshKit.Box(Vector3.one, 0f), Matrix4x4.Translate(new Vector3(2f, 0f, 0f)));
                Expect("MeshBuilder", merged.TriangleCount == 14, "合并后三角 " + merged.TriangleCount + "，应为 14", problems);
                var mergedMesh = build("Merged", merged);
                Expect("MeshBuilder", mergedMesh.normals[0].x < -0.99f, "旋转后 Quad 法线 " + mergedMesh.normals[0], problems);
            }
            catch (Exception e)
            {
                problems.Add("异常：" + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                foreach (var mesh in made) if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
            }
            return Line(problems.Count == 0, "几何工具：方块、倒角方块、圆柱、旋转体、竖槽方柱、挤出（含凹多边形）、线脚、窗格、面片、合并变换都合法", problems);
        }
    }
}
#endif

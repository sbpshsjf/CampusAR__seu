#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using SRTP.Tour.Recognition;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 地标自动识别回归（2026-10-21，计划 docs/superpowers/plans/2026-10-21-地标识别回归.md）的回归检查。
    /// 静态：取图模式接口。
    /// </summary>
    static class TourRecognitionChecks
    {
        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("识别 静态", RunStatic);
            TourEditorRegression.RegisterRoutine("识别 进入地标", RunRecognizeEntersPlace);
            TourEditorRegression.RegisterRoutine("识别 在途时手动点选", RunLateResultAfterManualPick);
            TourEditorRegression.RegisterRoutine("识别 在途时进后台", RunBackgroundAbortsAndResets);
            TourEditorRegression.RegisterRoutine("识别 切换后屏蔽", RunSwitchThenBlocked);
            TourEditorRegression.RegisterRoutine("识别 练习不识别", RunPracticeNoRecognition);
            TourEditorRegression.RegisterRoutine("识别 没有 Key", RunNoKeyShowsUnavailable);
            TourEditorRegression.RegisterRoutine("识别 出错暂停", RunErrorsPauseThenResume);
            TourEditorRegression.RegisterRoutine("识别 普通导览", RunPlainTourUsesSelector);
            TourEditorRegression.RegisterRoutine("识别 状态文字", RunStatusTexts);
            TourEditorRegression.RegisterRoutine("识别 旧帧不发", RunStaleFrameSkipped);
            TourEditorRegression.RegisterRoutine("识别 视角优先", RunViewFirstThenOthers);
            TourEditorRegression.RegisterRoutine("识别 日志不含 Key", RunLogsHaveNoKeyOrImage);
            TourEditorRegression.RegisterRoutine("描边 确认后出现", RunOutlineAppearsAfterConfirm);
            TourEditorRegression.RegisterRoutine("描边 时间", RunOutlineTiming);
            TourEditorRegression.RegisterRoutine("描边 离开地标", RunOutlineHidesOnLeave);
            TourEditorRegression.RegisterRoutine("描边 走开 3 m", RunOutlineHidesAfter3m);
            TourEditorRegression.RegisterRoutine("描边 世界锁定", RunOutlineWorldLocked);
            TourEditorRegression.RegisterRoutine("描边 线宽", RunOutlineWidthAngular);
            TourEditorRegression.RegisterRoutine("描边 拟合失败", RunOutlineFailedStillEnters);
            TourEditorRegression.RegisterRoutine("描边 强制距离", RunOutlineForcedDistance);
            TourEditorRegression.RegisterRoutine("识别 按会话重置", RunSessionResetsRecognition);
            TourEditorRegression.RegisterRoutine("识别 同一帧手动优先", RunSameFrameManualPickWins);
            TourEditorRegression.RegisterRoutine("识别 室内验收开关", RunAcceptScreensPrompt);
            TourEditorRegression.RegisterRoutine("识别 相机不出帧时重开", RunCameraStallRestarts); // 2026-10-31 头显实验中发现
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "识别 " + title, problems);
        }

        static IEnumerator RunStatic(List<string> report)
        {
            report.AddRange(StaticChecks());
            yield break;
        }

        /// <summary>Edit Mode 也能跑（run.py --static）。</summary>
        static List<string> StaticChecks()
        {
            return new List<string>
            {
                BridgeCaptureOnlyApi(), CameraModelFromPxr(),
                Guard("SnapshotFlipsRows", SnapshotFlipsRows), Guard("SnapshotKeepsAspect", SnapshotKeepsAspect),
                Guard("SnapshotGrayMatchesOpenCv", SnapshotGrayMatchesOpenCv),
                Guard("MissingFieldsDefaults", MissingFieldsDefaults), Guard("RecognitionFieldsParsed", RecognitionFieldsParsed),
                Guard("OutlineDistanceInvalid", OutlineDistanceInvalid), Guard("OutlineDistanceNotNumber", OutlineDistanceNotNumber),
                Guard("TemplatesLoad", TemplatesLoad), Guard("RasterizeMatchesPython", RasterizeMatchesPython), Guard("RefsSmall", RefsSmall),
                Guard("FitMatchesPython", FitMatchesPython), Guard("FitRejectsTinyBox", FitRejectsTinyBox), Guard("FitUnder400ms", FitUnder400ms),
                Guard("BodyShape", BodyShape), Guard("ParseOk", ParseOk), Guard("ParseUnknownNullBox", ParseUnknownNullBox),
                Guard("ParseRejectsExtraField", ParseRejectsExtraField), Guard("ParseRejectsBadBox", ParseRejectsBadBox),
                Guard("ParseRejectsForeignView", ParseRejectsForeignView), Guard("ParseViewNullAllowed", ParseViewNullAllowed),
                Guard("ParseEmptyContent", ParseEmptyContent), Guard("ParseHttpCodes", ParseHttpCodes),
                Guard("CaptureNeedsStableHead", CaptureNeedsStableHead), Guard("MinInterval", MinInterval), Guard("SingleInFlight", SingleInFlight),
                Guard("ConfirmTwice", ConfirmTwice), Guard("UnknownResets", UnknownResets), Guard("ErrorKeepsCandidate", ErrorKeepsCandidate),
                Guard("CandidateExpires10s", CandidateExpires10s), Guard("LeftBlocked30s", LeftBlocked30s), Guard("ErrorStreakPauses60s", ErrorStreakPauses60s),
                Guard("AuthDisables", AuthDisables), Guard("BalanceDisables", BalanceDisables), Guard("BudgetDisables120", BudgetDisables120),
                Guard("NoFrameRestartsCamera", NoFrameRestartsCamera), Guard("ConditionsOffResets", ConditionsOffResets),
                Guard("ProjectionCornerDirections", ProjectionCornerDirections), Guard("ProjectionRoundTrip", ProjectionRoundTrip),
                Guard("DistanceFormula", DistanceFormula), Guard("WorldLockStable", WorldLockStable),
                Guard("AcceptScreensConfig", AcceptScreensConfig), Guard("PromptScreensVariant", PromptScreensVariant),
                Guard("OnboardingMentionsRecognition", OnboardingMentionsRecognition),
            };
        }

        /// <summary>检查本身抛异常（例如实现未完成）时记 FAIL，不中断其余检查。</summary>
        static string Guard(string name, Func<string> check)
        {
            try { return check(); }
            catch (Exception ex) { return Line(false, name, new[] { ex.GetType().Name + ": " + ex.Message }); }
        }

        static CameraFrame Frame(int w, int h, Func<int, int, Color32> pixelAtBufferRow)
        {
            var rgba = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = pixelAtBufferRow(x, y);
                    int i = (y * w + x) * 4;
                    rgba[i] = c.r; rgba[i + 1] = c.g; rgba[i + 2] = c.b; rgba[i + 3] = 255;
                }
            return new CameraFrame { Rgba = rgba, Width = w, Height = h, BottomUp = true, ReceivedAt = 12.5, HeadRotation = Quaternion.identity };
        }

        /// <summary>自下而上的 2×2 帧：缓冲区第 0 行红、第 1 行绿 → 快照左上像素是绿（原最后一行）、左下是红。</summary>
        static string SnapshotFlipsRows()
        {
            var problems = new List<string>();
            var f = Frame(2, 2, (x, y) => y == 0 ? new Color32(255, 0, 0, 255) : new Color32(0, 255, 0, 255));
            var s = FrameSnapshot.From(f);
            if (s.Width != 2 || s.Height != 2) problems.Add("尺寸 " + s.Width + "x" + s.Height);
            else
            {
                if (s.Rgb[0] != 0 || s.Rgb[1] != 255 || s.Rgb[2] != 0) problems.Add("左上 " + s.Rgb[0] + "," + s.Rgb[1] + "," + s.Rgb[2]);
                int bl = (1 * 2 + 0) * 3;
                if (s.Rgb[bl] != 255 || s.Rgb[bl + 1] != 0) problems.Add("左下 " + s.Rgb[bl] + "," + s.Rgb[bl + 1] + "," + s.Rgb[bl + 2]);
            }
            if (s.CapturedAt != 12.5) problems.Add("CapturedAt=" + s.CapturedAt);
            return Line(problems.Count == 0, "帧快照翻正为左上原点（SnapshotFlipsRows）", problems);
        }

        /// <summary>2048×1536 → 640×480（保持宽高比、按区域平均）；不放大小图。</summary>
        static string SnapshotKeepsAspect()
        {
            var problems = new List<string>();
            var f = Frame(2048, 1536, (x, y) => new Color32((byte)(x % 256), 0, (byte)(y < 768 ? 0 : 200), 255));
            var s = FrameSnapshot.From(f);
            if (s.Width != 640 || s.Height != 480) problems.Add("尺寸 " + s.Width + "x" + s.Height);
            if (s.SourceWidth != 2048 || s.SourceHeight != 1536) problems.Add("原尺寸 " + s.SourceWidth + "x" + s.SourceHeight);
            if (s.Rgb == null || s.Rgb.Length != s.Width * s.Height * 3) problems.Add("Rgb 长度不对");
            else
            {
                // 缓冲区下半（y<768）蓝=0，上半蓝=200：翻正后快照上半蓝=200
                if (s.Rgb[2] != 200) problems.Add("左上蓝=" + s.Rgb[2]);
                if (s.Rgb[(479 * 640) * 3 + 2] != 0) problems.Add("左下蓝=" + s.Rgb[(479 * 640) * 3 + 2]);
            }
            var small = FrameSnapshot.From(Frame(320, 200, (x, y) => new Color32(1, 2, 3, 255)));
            if (small.Width != 320 || small.Height != 200) problems.Add("小图被缩放成 " + small.Width + "x" + small.Height);
            return Line(problems.Count == 0, "帧快照保持宽高比（SnapshotKeepsAspect）", problems);
        }

        /// <summary>灰度与 OpenCV COLOR_RGB2GRAY 一致（参考值由 cv2 算出）。</summary>
        static string SnapshotGrayMatchesOpenCv()
        {
            var problems = new List<string>();
            var rgb = new[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 10, 200, 30, 128, 64, 250, 1, 2, 3, 255, 255, 255, 37, 129, 211, 200, 201, 13, 99, 98, 97 };
            var expected = new byte[] { 76, 150, 29, 124, 104, 2, 255, 111, 179, 98 };
            var s = new FrameSnapshot { Width = 10, Height = 1, Rgb = new byte[30] };
            for (int i = 0; i < 30; i++) s.Rgb[i] = (byte)rgb[i];
            var g = s.Gray();
            for (int i = 0; i < 10; i++)
                if (g[i] != expected[i]) problems.Add("第 " + i + " 个 " + g[i] + "≠" + expected[i]);
            return Line(problems.Count == 0, "灰度与 OpenCV 一致（SnapshotGrayMatchesOpenCv）", problems);
        }

        const string BridgePath = "Assets/Script/PicoVuforiaRgbaBridge.cs";

        /// <summary>受保护桥接有「只取帧」模式：StartCaptureOnly、RequestFrame、CaptureRunning；StartCaptureOnly 不送 Vuforia。</summary>
        static string BridgeCaptureOnlyApi()
        {
            var problems = new List<string>();
            var t = typeof(PicoVuforiaRgbaBridge);
            const BindingFlags Pub = BindingFlags.Instance | BindingFlags.Public;
            var start = t.GetMethod("StartCaptureOnly", Pub, null, Type.EmptyTypes, null);
            if (start == null) problems.Add("没有 public void StartCaptureOnly()");
            var request = t.GetMethod("RequestFrame", Pub);
            if (request == null) problems.Add("没有 public void RequestFrame(Action<CameraFrame>)");
            else
            {
                var ps = request.GetParameters();
                if (ps.Length != 1 || ps[0].ParameterType != typeof(Action<CameraFrame>))
                    problems.Add("RequestFrame 参数不是 Action<CameraFrame>");
            }
            var running = t.GetProperty("CaptureRunning", Pub);
            if (running == null || running.PropertyType != typeof(bool) || running.GetGetMethod() == null)
                problems.Add("没有 public bool CaptureRunning { get; }");

            string source = File.Exists(BridgePath) ? File.ReadAllText(BridgePath) : "";
            string body = MethodBody(source, "public void StartCaptureOnly(");
            if (body == null) problems.Add("源码里找不到 StartCaptureOnly");
            else if (body.Contains("SubmitRgba(")) problems.Add("StartCaptureOnly 里调用了 SubmitRgba");
            return Line(problems.Count == 0, "受保护桥接有只取帧模式（不送 Vuforia）", problems);
        }

        /// <summary>
        /// 头显实测的 PXR 外参（位置 -0.0325,-0.0019,-0.0686，旋转约绕 x 轴 180°）换成 Unity 头部坐标后：
        /// 相机在头部前方 6.86 cm、朝向与头部相同；原图左上像素投到头部坐标的左上方。
        /// </summary>
        static string CameraModelFromPxr()
        {
            var problems = new List<string>();
            var m = CameraModel.FromPxr(1302.441f, 1302.505f, 1023.5f, 767.5f,
                new Vector3(-0.0325f, -0.0019f, -0.0686f), new Quaternion(1f, 0.0016f, 0.0006f, -0.0009f), 2048, 1536);
            if ((m.Offset - new Vector3(-0.0325f, -0.0019f, 0.0686f)).magnitude > 1e-5f) problems.Add("offset=" + m.Offset.ToString("F4"));
            float angle = Quaternion.Angle(m.Rotation, Quaternion.identity);
            if (angle > 0.5f) problems.Add("旋转与头部差 " + angle.ToString("F2") + "°");
            var corner = m.PixelToHead(Vector2.zero, 3f);
            if (!(corner.x < 0f && corner.y > 0f && corner.z > 2.9f)) problems.Add("左上像素投到 " + corner.ToString("F3"));
            var centre = m.PixelToHead(new Vector2(1023.5f, 767.5f), 3f) - m.Offset;
            if (Vector3.Angle(centre, Vector3.forward) > 0.5f) problems.Add("主点不在正前方：" + centre.ToString("F3"));
            var fallback = CameraModel.Fallback();
            if (fallback.Source != "fallback" || (fallback.Offset - m.Offset).magnitude > 1e-5f || fallback.Fx != m.Fx)
                problems.Add("回退值与实测换算不一致");
            return Line(problems.Count == 0, "相机内外参换成 Unity 头部坐标（实测值）", problems);
        }

        static QAServerConfig.Result ResolveConfig(string json)
        {
            return QAServerConfig.Resolve("http://scene.default:8000/api/qa", 60, 1, QAPanelController.QaProtocol.Legacy, "", json, "test.json");
        }

        /// <summary>
        /// 头显现有的 qa_config.json（原有项 + DeepSeek 追问项，没有识别的两项）：识别默认开启、描边距离 0，其余项照常生效、无问题。
        /// </summary>
        static string MissingFieldsDefaults()
        {
            var problems = new List<string>();
            const string json = "{\"qaApiUrl\": \"http://192.0.2.12:9380\", \"protocol\": \"ragflow\", \"chatId\": \"abc123\", \"apiKey\": \"ragflow-test\", " +
                                "\"timeoutSeconds\": 60, \"retryCount\": 1, \"followupBackend\": \"deepseek\", \"deepseekModel\": \"deepseek-flash\", \"deepseekApiKey\": \"sk-test\"}";
            var r = ResolveConfig(json);
            if (!r.recognitionEnabled) problems.Add("recognitionEnabled=false");
            if (r.outlineDistance != 0f) problems.Add("outlineDistance=" + r.outlineDistance);
            if (r.problems.Count > 0) problems.Add("problems: " + string.Join("；", r.problems.ToArray()));
            if (r.url != "http://192.0.2.12:9380" || r.deepseekApiKey != "sk-test" || r.chatId != "abc123") problems.Add("原有项没有生效");
            if (r.applied.Contains("recognitionEnabled") || r.applied.Contains("outlineDistance")) problems.Add("没写的项记成了生效");
            var none = ResolveConfig(null);
            if (!none.recognitionEnabled || none.outlineDistance != 0f) problems.Add("没有文件时不是 true / 0");
            return Line(problems.Count == 0, "配置缺识别两项时默认开启、距离 0（MissingFieldsDefaults）", problems);
        }

        static string RecognitionFieldsParsed()
        {
            var problems = new List<string>();
            var r = ResolveConfig("{\"recognitionEnabled\": false, \"outlineDistance\": 0.7}");
            if (r.recognitionEnabled) problems.Add("recognitionEnabled 仍为 true");
            if (Mathf.Abs(r.outlineDistance - 0.7f) > 1e-6f) problems.Add("outlineDistance=" + r.outlineDistance);
            if (!r.applied.Contains("recognitionEnabled") || !r.applied.Contains("outlineDistance")) problems.Add("applied=" + string.Join(",", r.applied.ToArray()));
            if (r.source != QAServerConfig.Source.File) problems.Add("source=" + r.source);
            if (r.problems.Count > 0) problems.Add("problems: " + string.Join("；", r.problems.ToArray()));
            return Line(problems.Count == 0, "配置识别两项生效（RecognitionFieldsParsed）", problems);
        }

        static string OutlineDistanceInvalid()
        {
            var problems = new List<string>();
            var r = ResolveConfig("{\"qaApiUrl\": \"http://a.example:1\", \"outlineDistance\": -1}");
            if (r.outlineDistance != 0f) problems.Add("outlineDistance=" + r.outlineDistance);
            if (r.problems.Count != 1) problems.Add("problems=" + r.problems.Count);
            if (r.applied.Contains("outlineDistance")) problems.Add("-1 记成了生效");
            if (r.url != "http://a.example:1") problems.Add("其余项没生效");
            return Line(problems.Count == 0, "outlineDistance 为负时取 0 并记问题（OutlineDistanceInvalid）", problems);
        }

        /// <summary>outlineDistance 写成字符串：只忽略这一项，问答等其余项照常生效。</summary>
        static string OutlineDistanceNotNumber()
        {
            var problems = new List<string>();
            var r = ResolveConfig("{\"qaApiUrl\": \"http://a.example:1\", \"outlineDistance\": \"abc\"}");
            if (r.outlineDistance != 0f) problems.Add("outlineDistance=" + r.outlineDistance);
            if (r.url != "http://a.example:1") problems.Add("其余项没生效（source=" + r.source + "）");
            if (r.problems.Count != 1) problems.Add("problems=" + string.Join("；", r.problems.ToArray()));
            return Line(problems.Count == 0, "outlineDistance 不是数字时只忽略这一项（OutlineDistanceNotNumber）", problems);
        }

        const string FixtureRoot = "Assets/Editor/Tour/RecognitionFixtures";
        static readonly string[] CatalogIds =
        {
            "gate", "qiangongyuan", "qiangongyuan-side", "qiangongyuan-front", "meian", "meian-front", "meian-angle", "meian-close",
            "meian-old-front", "auditorium", "auditorium-axis", "auditorium-autumn", "auditorium-winter", "auditorium-pool",
            "auditorium-fountain-people", "auditorium-fountain-clear",
        };

        /// <summary>
        /// 16 个模板按 A 包 catalog 的顺序和 ID 读出；每个地标至少 1 个；宽度 > 0、有说明；
        /// 参考尺寸与 A 包加载模板时一致（Python 导出的 ref_sizes.json）。
        /// </summary>
        static string TemplatesLoad()
        {
            var problems = new List<string>();
            OutlineTemplates.Reload();
            var all = OutlineTemplates.All;
            if (all.Count != 16) problems.Add("模板数 " + all.Count);
            for (int i = 0; i < Math.Min(all.Count, CatalogIds.Length); i++)
                if (all[i].Id != CatalogIds[i]) problems.Add("第 " + i + " 个是 " + all[i].Id);
            foreach (var landmark in new[] { "seu_sipailou_gate", "seu_qiangongyuan", "seu_meian", "seu_auditorium" })
                if (OutlineTemplates.Of(landmark).Count == 0) problems.Add(landmark + " 没有模板");
            var sizes = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(FixtureRoot + "/ref_sizes.json"));
            foreach (var t in all)
            {
                if (!(t.RealWidthMeters > 0f)) problems.Add(t.Id + " 宽度 " + t.RealWidthMeters);
                if (string.IsNullOrEmpty(t.Description)) problems.Add(t.Id + " 没有说明");
                if (t.Outers.Count == 0 || t.Outers[0].Length < 3) problems.Add(t.Id + " 没有外环");
                var s = sizes[t.Id];
                if (s == null || (int)s[0] != t.RefWidth || (int)s[1] != t.RefHeight) problems.Add(t.Id + " 参考尺寸 " + t.RefWidth + "x" + t.RefHeight + "≠" + s);
            }
            if (OutlineTemplates.Find("meian-angle") == null || OutlineTemplates.Find("meian-angle").LandmarkId != "seu_meian") problems.Add("Find(meian-angle) 不对");
            return Line(problems.Count == 0, "16 个视角模板读出、参考尺寸与 A 包一致（TemplatesLoad）", problems);
        }

        /// <summary>3 个模板的光栅化掩码与 A 包 geometry.rasterize（Pillow）的 IoU ≥ 0.99。</summary>
        static string RasterizeMatchesPython()
        {
            var problems = new List<string>();
            var ious = new List<string>();
            foreach (var id in new[] { "gate", "meian-angle", "auditorium-fountain-clear" })
            {
                var t = OutlineTemplates.Find(id);
                if (t == null) { problems.Add("没有模板 " + id); continue; }
                byte[] mine = OutlineTemplates.Rasterize(t);
                byte[] theirs = LoadMask(FixtureRoot + "/mask_" + id + ".png", t.RefWidth, t.RefHeight);
                if (theirs == null) { problems.Add(id + " 对照掩码尺寸不符"); continue; }
                double iou = Iou(mine, theirs);
                ious.Add(id + "=" + iou.ToString("F4"));
                if (iou < 0.99) problems.Add(id + " IoU " + iou.ToString("F4"));
            }
            return Line(problems.Count == 0, "模板光栅化与 Python 一致 IoU≥0.99（RasterizeMatchesPython；" + string.Join("，", ious.ToArray()) + "）", problems);
        }

        /// <summary>4 张身份参考图：长边 384、每张 < 60 KB、能解码。</summary>
        static string RefsSmall()
        {
            var problems = new List<string>();
            foreach (var landmark in new[] { "seu_sipailou_gate", "seu_qiangongyuan", "seu_meian", "seu_auditorium" })
            {
                var asset = Resources.Load<TextAsset>("Recognition/ref_" + landmark);
                if (asset == null) { problems.Add("没有 ref_" + landmark); continue; }
                byte[] bytes = asset.bytes;
                if (bytes.Length >= 60 * 1024) problems.Add(landmark + " " + bytes.Length + " 字节");
                var tex = new Texture2D(2, 2);
                if (!tex.LoadImage(bytes)) problems.Add(landmark + " 解不开");
                else if (Math.Max(tex.width, tex.height) != 384) problems.Add(landmark + " " + tex.width + "x" + tex.height);
                UnityEngine.Object.DestroyImmediate(tex);
            }
            return Line(problems.Count == 0, "身份参考图长边 384、小于 60 KB（RefsSmall）", problems);
        }

        /// <summary>灰度 PNG（Pillow 写出，左上原点）→ 行优先、左上原点的 0/255；尺寸不符返回 null。</summary>
        internal static byte[] LoadMask(string path, int w, int h)
        {
            var tex = new Texture2D(2, 2);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(path)) || tex.width != w || tex.height != h) return null;
                var px = tex.GetPixels32();
                var mask = new byte[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        mask[y * w + x] = px[(h - 1 - y) * w + x].r > 127 ? (byte)255 : (byte)0;
                return mask;
            }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
        }

        internal static double Iou(byte[] a, byte[] b)
        {
            long inter = 0, union = 0;
            for (int i = 0; i < a.Length; i++)
            {
                bool x = a[i] != 0, y = b[i] != 0;
                if (x && y) inter++;
                if (x || y) union++;
            }
            return union == 0 ? 1.0 : inter / (double)union;
        }

        [Serializable] sealed class FitCase
        {
            public string file, landmark, templateId, mask;
            public int[] bbox;
            public int width, height;
            public float sx, sy, dx, dy, support, median;
        }
        [Serializable] sealed class FitCases { public FitCase[] cases; }

        static FrameSnapshot FixtureSnapshot(string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(path))) return null;
                return FrameSnapshot.FromTexture(tex, 640);
            }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
        }

        /// <summary>拟合轮廓填充成快照尺寸的掩码（与 Python 的 warpAffine 掩码对比用；模板都只有一个部件、没有洞）。</summary>
        internal static byte[] FitMask(OutlineFit fit, int w, int h)
        {
            var mask = new byte[w * h];
            var px = new Vector2Int[fit.Contour.Length];
            for (int i = 0; i < px.Length; i++) px[i] = new Vector2Int(Mathf.RoundToInt(fit.Contour[i].x), Mathf.RoundToInt(fit.Contour[i].y));
            OutlineTemplates.FillPolygon(mask, w, h, px, 255);
            return mask;
        }

        static string fitReport = "";

        /// <summary>
        /// 16 张图（现代 6、屏幕 2、影视 8，含 2 张 Python 也失败的仰拍校门）用同一人工框：C# 与 A 包 Python 选中同一模板、掩码 IoU ≥ 0.9；
        /// Python 为 null 时 C# 也为 null。逐张结果写进 fitReport（台账用）。
        /// </summary>
        static string FitMatchesPython()
        {
            var problems = new List<string>();
            var cases = JsonUtility.FromJson<FitCases>(File.ReadAllText(FixtureRoot + "/fit/fit_expected.json")).cases;
            var report = new List<string>();
            foreach (var c in cases)
            {
                var snap = FixtureSnapshot(FixtureRoot + "/fit/" + c.file);
                if (snap == null || snap.Width != c.width || snap.Height != c.height) { problems.Add(c.file + " 读图尺寸不符"); continue; }
                var fit = OutlineFitter.Fit(snap.Gray(), snap.Width, snap.Height, c.bbox, OutlineTemplates.Of(c.landmark));
                bool pyNull = string.IsNullOrEmpty(c.templateId);
                if (pyNull || fit == null)
                {
                    if (pyNull != (fit == null)) problems.Add(c.file + " Python " + (pyNull ? "null" : c.templateId) + "，C# " + (fit == null ? "null" : fit.TemplateId));
                    report.Add(c.file + " py=" + (pyNull ? "null" : c.templateId) + " cs=" + (fit == null ? "null" : fit.TemplateId));
                    continue;
                }
                double iou = Iou(FitMask(fit, snap.Width, snap.Height), LoadMask(FixtureRoot + "/fit/" + c.mask, c.width, c.height));
                report.Add(string.Format("{0} py={1}({2:0.##},{3:0.##},{4:0.##},{5:0.##}) cs={6}({7:0.##},{8:0.##},{9:0.##},{10:0.##}) IoU={11:0.000} support py {12:0.000} cs {13:0.000} {14:0}ms",
                    c.file, c.templateId, c.sx, c.sy, c.dx, c.dy, fit.TemplateId, fit.Sx, fit.Sy, fit.Dx, fit.Dy, iou, c.support, fit.EdgeSupport, fit.ElapsedMs));
                if (fit.TemplateId != c.templateId) problems.Add(c.file + " 模板 " + fit.TemplateId + "≠" + c.templateId);
                if (iou < 0.9) problems.Add(c.file + " IoU " + iou.ToString("F3"));
            }
            fitReport = string.Join("\n", report.ToArray());
            Debug.Log("[TourRecognitionChecks] FitMatchesPython\n" + fitReport);
            return Line(problems.Count == 0, "轮廓拟合与 A 包 Python 一致（同一模板、IoU≥0.9，" + cases.Length + " 张）（FitMatchesPython）", problems);
        }

        /// <summary>框宽不到 20 像素时不拟合。</summary>
        static string FitRejectsTinyBox()
        {
            var problems = new List<string>();
            var snap = FixtureSnapshot(FixtureRoot + "/fit/photo_c822fe.jpg");
            // 640 宽：框宽 30/1000×639 ≈ 19 px
            var fit = OutlineFitter.Fit(snap.Gray(), snap.Width, snap.Height, new[] { 440, 420, 470, 760 }, OutlineTemplates.Of("seu_auditorium"));
            if (fit != null) problems.Add("小框也拟合出了 " + fit.TemplateId);
            var ok = OutlineFitter.Fit(snap.Gray(), snap.Width, snap.Height, new[] { 440, 420, 720, 760 }, OutlineTemplates.Of("seu_auditorium"));
            if (ok == null) problems.Add("正常框没有拟合出结果");
            return Line(problems.Count == 0, "框宽不到 20 像素不拟合（FitRejectsTinyBox）", problems);
        }

        /// <summary>编辑器单次拟合（大礼堂 7 个模板，最多的一档）< 400 ms。</summary>
        static string FitUnder400ms()
        {
            var problems = new List<string>();
            var snap = FixtureSnapshot(FixtureRoot + "/fit/headset_509520.jpg");
            byte[] gray = snap.Gray();
            OutlineFitter.Fit(gray, snap.Width, snap.Height, new[] { 410, 280, 660, 520 }, OutlineTemplates.Of("seu_auditorium"));  // 预热（模板轮廓缓存）
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var fit = OutlineFitter.Fit(gray, snap.Width, snap.Height, new[] { 410, 280, 660, 520 }, OutlineTemplates.Of("seu_auditorium"));
            double ms = watch.Elapsed.TotalMilliseconds;
            if (fit == null) problems.Add("没有结果");
            if (ms >= 400) problems.Add(ms.ToString("F0") + " ms");
            return Line(problems.Count == 0, "单次拟合 " + ms.ToString("F0") + " ms < 400 ms（FitUnder400ms）", problems);
        }

        // ---------- 任务 6：DeepSeek 协议 ----------

        static string Ok(string content, int promptTokens = 1200, int completionTokens = 30)
        {
            string escaped = content.Replace("\\", "\\\\").Replace("\"", "\\\"");
            return "{\"id\":\"x\",\"model\":\"deepseek-flash\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"" + escaped +
                   "\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":" + promptTokens + ",\"completion_tokens\":" + completionTokens + "}}";
        }

        static RecogResult P(string content) { return RecognitionProtocol.Parse(200, Ok(content), false, false); }

        static void ExpectInvalid(List<string> problems, string label, string content)
        {
            var r = P(content);
            if (r.Status != "error" || r.Code != "invalid_response") problems.Add(label + " → " + r.Status + "/" + r.Code);
        }

        /// <summary>请求体：字段与值同计划；图片 = 4 张参考图 + 1 张当前画面；视角列表 16 行；不含 Key；地点映射。</summary>
        static string BodyShape()
        {
            var problems = new List<string>();
            var refs = new List<KeyValuePair<string, byte[]>>();
            foreach (var id in new[] { "seu_sipailou_gate", "seu_qiangongyuan", "seu_meian", "seu_auditorium" })
                refs.Add(new KeyValuePair<string, byte[]>(id, new byte[] { 1, 2, 3 }));
            string body = RecognitionProtocol.BuildBody("deepseek-flash", refs, new byte[] { 9, 9, 9 });
            var root = RecognitionProtocol.ParseJson(body) as Dictionary<string, object>;
            if (root == null) return Line(false, "请求体结构（BodyShape）", new[] { "不是合法 JSON 对象" });
            foreach (var part in new[] { "\"model\":\"deepseek-flash\"", "\"thinking\":{\"type\":\"disabled\"}", "\"temperature\":0,", "\"max_tokens\":256",
                                         "\"response_format\":{\"type\":\"json_object\"}", "\"stream\":false" })
                if (!body.Contains(part)) problems.Add("缺 " + part);
            var keys = new List<string>(root.Keys);
            keys.Sort(StringComparer.Ordinal);
            if (string.Join(",", keys.ToArray()) != "max_tokens,messages,model,response_format,stream,temperature,thinking") problems.Add("字段 " + string.Join(",", keys.ToArray()));
            int images = 0, at = 0;
            while ((at = body.IndexOf("data:image/jpeg;base64,", at, StringComparison.Ordinal)) >= 0) { images++; at++; }
            if (images != 5) problems.Add("图片 " + images + " 张");
            var messages = root["messages"] as List<object>;
            var system = messages != null && messages.Count == 2 ? messages[0] as Dictionary<string, object> : null;
            var user = messages != null && messages.Count == 2 ? messages[1] as Dictionary<string, object> : null;
            if (system == null || user == null) problems.Add("messages 不是 system + user");
            else
            {
                string prompt = system["content"] as string ?? "";
                foreach (var t in OutlineTemplates.All)
                    if (!prompt.Contains(t.Id + "：" + t.Description)) problems.Add("提示词缺视角 " + t.Id);
                var content = user["content"] as List<object>;
                if (content == null || content.Count != 10) problems.Add("user content " + (content == null ? 0 : content.Count) + " 段");
                else
                {
                    var first = content[0] as Dictionary<string, object>;
                    if (first == null || (first["text"] as string) != "身份参考图：seu_sipailou_gate，四牌楼大门") problems.Add("第一段文字不对");
                    var cur = content[8] as Dictionary<string, object>;
                    if (cur == null || (cur["text"] as string) != "当前画面：") problems.Add("当前画面文字不对");
                    var img = content[9] as Dictionary<string, object>;
                    var url = img != null ? img["image_url"] as Dictionary<string, object> : null;
                    if (url == null || (url["url"] as string) != "data:image/jpeg;base64," + Convert.ToBase64String(new byte[] { 9, 9, 9 })) problems.Add("当前画面图片不对");
                }
            }
            if (body.Contains("sk-") || body.Contains("Authorization")) problems.Add("请求体里有 Key");
            if (RecognitionProtocol.PromptVersion != "rg-1") problems.Add("PromptVersion " + RecognitionProtocol.PromptVersion);
            var map = new[] { "seu_sipailou_gate", "seu_door_01", "seu_qiangongyuan", "seu_qian_01", "seu_meian", "seu_mei_01", "seu_auditorium", "seu_dlt_01" };
            for (int i = 0; i < map.Length; i += 2)
                if (RecognitionProtocol.PlaceIdOf(map[i]) != map[i + 1]) problems.Add("PlaceIdOf(" + map[i] + ")=" + RecognitionProtocol.PlaceIdOf(map[i]));
            if (RecognitionProtocol.PlaceIdOf("unknown") != null) problems.Add("PlaceIdOf(unknown) 不是 null");
            return Line(problems.Count == 0, "DeepSeek 请求体结构、地点映射（BodyShape）", problems);
        }

        static string ParseOk()
        {
            var problems = new List<string>();
            var r = P("{\"landmark_id\": \"seu_auditorium\", \"bbox\": [312, 205, 688, 742], \"view\": \"auditorium-fountain-clear\"}");
            if (r.Status != "ok" || r.Code != null) problems.Add(r.Status + "/" + r.Code);
            if (r.LandmarkId != "seu_auditorium") problems.Add("landmark " + r.LandmarkId);
            if (r.Bbox == null || r.Bbox.Length != 4 || r.Bbox[0] != 312 || r.Bbox[3] != 742) problems.Add("bbox");
            if (r.View != "auditorium-fountain-clear") problems.Add("view " + r.View);
            if (r.PromptTokens != 1200 || r.CompletionTokens != 30) problems.Add("tokens " + r.PromptTokens + "/" + r.CompletionTokens);
            return Line(problems.Count == 0, "解析正常结果（ParseOk）", problems);
        }

        static string ParseUnknownNullBox()
        {
            var problems = new List<string>();
            var r = P("{\"landmark_id\":\"unknown\",\"bbox\":null,\"view\":null}");
            if (r.Status != "unknown" || r.LandmarkId != null || r.Bbox != null) problems.Add(r.Status + "/" + r.LandmarkId);
            ExpectInvalid(problems, "unknown 带框", "{\"landmark_id\":\"unknown\",\"bbox\":[1,2,3,4],\"view\":null}");
            ExpectInvalid(problems, "unknown 带视角", "{\"landmark_id\":\"unknown\",\"bbox\":null,\"view\":\"meian\"}");
            ExpectInvalid(problems, "地标没框", "{\"landmark_id\":\"seu_meian\",\"bbox\":null,\"view\":null}");
            return Line(problems.Count == 0, "unknown 只接受 bbox、view 为 null（ParseUnknownNullBox）", problems);
        }

        static string ParseRejectsExtraField()
        {
            var problems = new List<string>();
            ExpectInvalid(problems, "多字段", "{\"landmark_id\":\"seu_meian\",\"bbox\":[1,2,3,4],\"view\":null,\"confidence\":0.9}");
            ExpectInvalid(problems, "少字段", "{\"landmark_id\":\"seu_meian\",\"bbox\":[1,2,3,4]}");
            ExpectInvalid(problems, "重复字段", "{\"landmark_id\":\"seu_meian\",\"landmark_id\":\"seu_meian\",\"bbox\":[1,2,3,4],\"view\":null}");
            ExpectInvalid(problems, "不在列表的地标", "{\"landmark_id\":\"seu_library\",\"bbox\":[1,2,3,4],\"view\":null}");
            ExpectInvalid(problems, "地标不是字符串", "{\"landmark_id\":3,\"bbox\":[1,2,3,4],\"view\":null}");
            ExpectInvalid(problems, "不是 JSON", "大礼堂");
            ExpectInvalid(problems, "数组", "[1,2]");
            ExpectInvalid(problems, "后面有多余内容", "{\"landmark_id\":\"seu_meian\",\"bbox\":[1,2,3,4],\"view\":null} x");
            return Line(problems.Count == 0, "多字段、少字段、重复、未知地标都判不合法（ParseRejectsExtraField）", problems);
        }

        static string ParseRejectsBadBox()
        {
            var problems = new List<string>();
            ExpectInvalid(problems, "越界", "{\"landmark_id\":\"seu_meian\",\"bbox\":[0,0,1001,500],\"view\":null}");
            ExpectInvalid(problems, "负数", "{\"landmark_id\":\"seu_meian\",\"bbox\":[-1,0,100,500],\"view\":null}");
            ExpectInvalid(problems, "左≥右", "{\"landmark_id\":\"seu_meian\",\"bbox\":[500,0,500,500],\"view\":null}");
            ExpectInvalid(problems, "上≥下", "{\"landmark_id\":\"seu_meian\",\"bbox\":[0,600,500,500],\"view\":null}");
            ExpectInvalid(problems, "小数", "{\"landmark_id\":\"seu_meian\",\"bbox\":[0.5,0,500,500],\"view\":null}");
            ExpectInvalid(problems, "1.0", "{\"landmark_id\":\"seu_meian\",\"bbox\":[1.0,0,500,500],\"view\":null}");
            ExpectInvalid(problems, "3 个数", "{\"landmark_id\":\"seu_meian\",\"bbox\":[0,0,500],\"view\":null}");
            ExpectInvalid(problems, "字符串", "{\"landmark_id\":\"seu_meian\",\"bbox\":[\"0\",0,500,500],\"view\":null}");
            var edge = P("{\"landmark_id\":\"seu_meian\",\"bbox\":[0,0,1000,1000],\"view\":null}");
            if (edge.Status != "ok") problems.Add("[0,0,1000,1000] 被拒");
            return Line(problems.Count == 0, "框越界、颠倒、非整数判不合法（ParseRejectsBadBox）", problems);
        }

        static string ParseRejectsForeignView()
        {
            var problems = new List<string>();
            ExpectInvalid(problems, "大礼堂配梅庵视角", "{\"landmark_id\":\"seu_auditorium\",\"bbox\":[1,2,300,400],\"view\":\"meian-front\"}");
            ExpectInvalid(problems, "中文视角名", "{\"landmark_id\":\"seu_auditorium\",\"bbox\":[1,2,300,400],\"view\":\"大礼堂正面\"}");
            ExpectInvalid(problems, "不存在的视角", "{\"landmark_id\":\"seu_auditorium\",\"bbox\":[1,2,300,400],\"view\":\"auditorium-night\"}");
            return Line(problems.Count == 0, "视角不属于该地标判不合法（ParseRejectsForeignView）", problems);
        }

        static string ParseViewNullAllowed()
        {
            var r = P("{\"landmark_id\":\"seu_qiangongyuan\",\"bbox\":[100,200,900,800],\"view\":null}");
            bool ok = r.Status == "ok" && r.LandmarkId == "seu_qiangongyuan" && r.View == null;
            return Line(ok, "地标结果 view 可以为 null（ParseViewNullAllowed）", ok ? null : new[] { r.Status + "/" + r.Code });
        }

        static string ParseEmptyContent()
        {
            var problems = new List<string>();
            ExpectInvalid(problems, "空内容", "");
            ExpectInvalid(problems, "空白", "   ");
            var noChoices = RecognitionProtocol.Parse(200, "{\"choices\":[]}", false, false);
            if (noChoices.Code != "invalid_response") problems.Add("无 choices → " + noChoices.Code);
            var garbage = RecognitionProtocol.Parse(200, "<html>", false, false);
            if (garbage.Code != "invalid_response") problems.Add("非 JSON 响应 → " + garbage.Code);
            return Line(problems.Count == 0, "内容为空或响应不是 JSON 判不合法（ParseEmptyContent）", problems);
        }

        static string ParseHttpCodes()
        {
            var problems = new List<string>();
            var cases = new object[] { 401L, "auth", 402L, "balance", 429L, "rate", 500L, "server", 503L, "server" };
            for (int i = 0; i < cases.Length; i += 2)
            {
                var r = RecognitionProtocol.Parse((long)cases[i], "{\"error\":{\"message\":\"x\"}}", false, false);
                if (r.Status != "error" || r.Code != (string)cases[i + 1]) problems.Add(cases[i] + " → " + r.Code);
            }
            var t = RecognitionProtocol.Parse(0, null, true, false);
            if (t.Code != "timeout") problems.Add("超时 → " + t.Code);
            var n = RecognitionProtocol.Parse(0, null, false, true);
            if (n.Code != "network") problems.Add("网络 → " + n.Code);
            return Line(problems.Count == 0, "HTTP 码与超时、网络错误的分类（ParseHttpCodes）", problems);
        }

        // ---------- 任务 8：规则（假时钟）与投影 ----------

        static RecognitionRules OnRules(double now = 0)
        {
            var r = new RecognitionRules();
            r.SetConditions(true, true, false, true, true, now);
            return r;
        }

        static RecogResult OkOf(string landmark) { return new RecogResult { Status = "ok", LandmarkId = landmark, Bbox = new[] { 100, 100, 900, 900 } }; }
        static RecogResult UnknownResult() { return new RecogResult { Status = "unknown" }; }

        /// <summary>请求一次并返回结果（不经头稳判定；用于确认、冷却等规则）。</summary>
        static string Ask(RecognitionRules r, double start, double end, RecogResult result)
        {
            r.OnRequestStarted(start);
            return r.OnResult(end, result);
        }

        static string CaptureNeedsStableHead()
        {
            var problems = new List<string>();
            var r = OnRules();
            if (r.ShouldCapture(0, 14)) problems.Add("刚开始就拍");
            if (r.ShouldCapture(0.49, 14)) problems.Add("0.49 s 就拍");
            if (!r.ShouldCapture(0.5, 14)) problems.Add("0.5 s 没拍");
            r = OnRules();
            r.ShouldCapture(0, 14);
            if (r.ShouldCapture(0.5, 16)) problems.Add("16°/s 时拍了");
            r.ShouldCapture(0.6, 14);
            if (r.ShouldCapture(1.09, 14)) problems.Add("16°/s 没打断计时");
            if (!r.ShouldCapture(1.1, 14)) problems.Add("重新稳 0.5 s 后没拍");
            if (r.StatusKey != "waiting") problems.Add("状态 " + r.StatusKey);
            return Line(problems.Count == 0, "头部 < 15°/s 持续 0.5 s 才抓拍（CaptureNeedsStableHead）", problems);
        }

        static string MinInterval()
        {
            var problems = new List<string>();
            var r = OnRules();
            Ask(r, 0.8, 0.85, UnknownResult());
            r.ShouldCapture(0.85, 5);
            if (r.ShouldCapture(1.34, 5)) problems.Add("返回后头稳 0.49 s 就拍");
            if (!r.ShouldCapture(1.35, 5)) problems.Add("返回后头稳 0.5 s、距上次开始 0.55 s 没拍");
            r = OnRules();
            r.OnRequestStarted(0);
            r.OnResult(0, UnknownResult());
            r.ShouldCapture(0, 5);
            if (r.ShouldCapture(0.49, 5)) problems.Add("距上次请求开始 0.49 s 就拍");
            if (!r.ShouldCapture(0.5, 5)) problems.Add("0.5 s 没拍");
            return Line(problems.Count == 0, "两轮请求开始间隔 ≥ 0.5 s（MinInterval）", problems);
        }

        static string SingleInFlight()
        {
            var problems = new List<string>();
            var r = OnRules();
            r.OnRequestStarted(0);
            r.OnRequestStarted(0.05);   // 同一轮的第二帧
            r.ShouldCapture(1, 5);
            if (r.ShouldCapture(5, 5)) problems.Add("在途时又拍");
            if (r.StatusKey != "requesting") problems.Add("在途状态 " + r.StatusKey);
            r.OnResult(5, UnknownResult());
            if (!r.InFlight || r.ShouldCapture(5.6, 5)) problems.Add("一轮只回来一个就开始下一轮");
            r.OnResult(5.7, UnknownResult());
            r.ShouldCapture(5.7, 5);
            if (!r.ShouldCapture(6.2, 5)) problems.Add("一轮都返回后不再拍");
            return Line(problems.Count == 0, "一轮的请求都返回前不开始下一轮（SingleInFlight）", problems);
        }

        static string ConfirmTwice()
        {
            var problems = new List<string>();
            var r = OnRules();
            if (Ask(r, 0, 1, OkOf("seu_auditorium")) != null) problems.Add("第一次就确认");
            if (Ask(r, 2, 3, OkOf("seu_auditorium")) != "seu_auditorium") problems.Add("连续两次没确认");
            r = OnRules();
            Ask(r, 0, 1, OkOf("seu_auditorium"));
            if (Ask(r, 2, 3, OkOf("seu_meian")) != null) problems.Add("两次不同也确认了");
            if (Ask(r, 4, 5, OkOf("seu_meian")) != "seu_meian") problems.Add("换成梅庵后连续两次没确认");
            return Line(problems.Count == 0, "连续 2 次同一地标才确认（ConfirmTwice）", problems);
        }

        static string UnknownResets()
        {
            var problems = new List<string>();
            var r = OnRules();
            Ask(r, 0, 1, OkOf("seu_meian"));
            Ask(r, 2, 3, UnknownResult());
            if (r.StatusKey != "unknown") problems.Add("unknown 后状态 " + r.StatusKey);
            if (Ask(r, 4, 5, OkOf("seu_meian")) != "seu_meian") problems.Add("最近 3 次里 2 次梅庵没确认");
            r = OnRules();
            Ask(r, 0, 1, OkOf("seu_meian"));
            Ask(r, 2, 3, UnknownResult());
            Ask(r, 4, 5, UnknownResult());
            if (Ask(r, 6, 7, OkOf("seu_meian")) != null) problems.Add("第 1 票已滑出最近 3 次仍确认");
            if (Ask(r, 8, 9, OkOf("seu_meian")) != "seu_meian") problems.Add("新的两票没确认");
            return Line(problems.Count == 0, "最近 3 次结果里 2 次同一地标才确认，unknown 占一票（UnknownResets）", problems);
        }

        static string ErrorKeepsCandidate()
        {
            var problems = new List<string>();
            var r = OnRules();
            Ask(r, 0, 1, OkOf("seu_meian"));
            Ask(r, 2, 3, RecogResult.Error("timeout"));
            if (Ask(r, 4, 5, OkOf("seu_meian")) != "seu_meian") problems.Add("出错后候选丢了");
            return Line(problems.Count == 0, "出错不算、候选保持（ErrorKeepsCandidate）", problems);
        }

        static string CandidateExpires10s()
        {
            var problems = new List<string>();
            var r = OnRules();
            Ask(r, 0, 1, OkOf("seu_meian"));
            if (Ask(r, 10.5, 10.9, OkOf("seu_meian")) != "seu_meian") problems.Add("9.9 s 内没确认");
            r = OnRules();
            Ask(r, 0, 1, OkOf("seu_meian"));
            if (Ask(r, 11, 11.1, OkOf("seu_meian")) != null) problems.Add("10.1 s 后仍确认");
            if (Ask(r, 12, 12.5, OkOf("seu_meian")) != "seu_meian") problems.Add("过期后的新候选没确认");
            return Line(problems.Count == 0, "候选 10 s 内未确认即过期（CandidateExpires10s）", problems);
        }

        /// <summary>2026-10-24 用户决定：刚离开的地标不屏蔽，对准了就能马上再识别进入。</summary>
        static string LeftBlocked30s()
        {
            var problems = new List<string>();
            var r = OnRules();
            Ask(r, 0, 0.5, OkOf("seu_meian"));
            if (Ask(r, 0.6, 1.0, OkOf("seu_meian")) != "seu_meian") problems.Add("梅庵没确认");
            if (Ask(r, 1.1, 1.5, OkOf("seu_meian")) != null) problems.Add("确认后票没清零");
            if (Ask(r, 1.6, 2.0, OkOf("seu_meian")) != "seu_meian") problems.Add("刚确认 / 离开的梅庵不能马上再确认");
            return Line(problems.Count == 0, "刚离开的地标不屏蔽，对准了马上能再识别（LeftBlocked30s）", problems);
        }

        static string ErrorStreakPauses60s()
        {
            var problems = new List<string>();
            var r = OnRules();
            Ask(r, 0, 1, RecogResult.Error("server"));
            Ask(r, 2, 3, RecogResult.Error("timeout"));
            if (!r.Active) problems.Add("2 次出错就暂停");
            Ask(r, 4, 5, RecogResult.Error("invalid_response"));
            if (r.Active || r.StatusKey != "unavailable") problems.Add("3 次出错没暂停（" + r.StatusKey + "）");
            r.SetConditions(true, true, false, true, true, 64.9);
            if (r.Active || r.ShouldCapture(64.9, 5)) problems.Add("暂停不到 60 s 就恢复");
            r.SetConditions(true, true, false, true, true, 65.1);
            if (!r.Active || r.StatusKey != "waiting") problems.Add("60 s 后没恢复（" + r.StatusKey + "）");
            if (r.DisabledReason != null) problems.Add("暂停被当成停用");
            return Line(problems.Count == 0, "连续 3 次出错暂停 60 s 后恢复（ErrorStreakPauses60s）", problems);
        }

        static string Disables(string code)
        {
            var problems = new List<string>();
            var r = OnRules();
            Ask(r, 0, 1, RecogResult.Error(code));
            r.SetConditions(true, true, false, true, true, 1000);
            if (r.Active || r.DisabledReason != code || r.StatusKey != "unavailable") problems.Add(code + " 后 Active=" + r.Active + " reason=" + r.DisabledReason + " status=" + r.StatusKey);
            return Line(problems.Count == 0, code + " 时本会话停用（" + (code == "auth" ? "AuthDisables" : "BalanceDisables") + "）", problems);
        }

        static string AuthDisables() { return Disables("auth"); }
        static string BalanceDisables() { return Disables("balance"); }

        static string BudgetDisables120()
        {
            var problems = new List<string>();
            var r = OnRules();
            for (int i = 0; i < 500; i++) Ask(r, i * 2, i * 2 + 1, UnknownResult());
            r.ShouldCapture(1001, 5);
            if (!r.Active || r.DisabledReason != null) problems.Add("500 次后停用了（" + r.DisabledReason + "）");
            if (r.CallsUsed != 500) problems.Add("CallsUsed=" + r.CallsUsed);
            return Line(problems.Count == 0, "没有每会话额度上限，500 次后照常识别（BudgetDisables120）", problems);
        }

        /// <summary>2026-10-31：拿不到帧不再停用（以前 30 s 后 camera_unavailable，要重开软件），改为连续 5 s 没帧就重开相机、之后每 20 s 再重开。</summary>
        static string NoFrameRestartsCamera()
        {
            var problems = new List<string>();
            var r = OnRules();
            r.ShouldCapture(0, 5);
            r.ShouldCapture(0.8, 5);
            r.OnNoFrame(0.8);
            if (r.ShouldCapture(0.9, 5)) problems.Add("拿不到帧后马上又拍");
            if (r.ShouldRestartCamera(5.7)) problems.Add("不到 5 s 就重开相机");
            if (r.StatusKey == "recovering") problems.Add("不到 5 s 就显示重新连接");
            if (!r.ShouldRestartCamera(5.8)) problems.Add("连续 5 s 没帧没重开相机");
            if (r.StatusKey != "recovering" || r.StateKey != "recovering" || r.StateReason != "no_frame") problems.Add("重开后状态 " + r.StatusKey + " / " + r.StateKey + " / " + r.StateReason);
            if (r.ShouldRestartCamera(25.7)) problems.Add("不到 20 s 又重开");
            if (!r.ShouldRestartCamera(25.8)) problems.Add("20 s 后没再重开");
            for (double t = 30; t < 600; t += 5) { r.OnNoFrame(t); r.ShouldRestartCamera(t); }
            if (!r.Active || r.DisabledReason != null) problems.Add("连续 10 分钟没帧后停用了（" + r.DisabledReason + "）");
            if (r.CameraRestarts < 20) problems.Add("10 分钟只重开 " + r.CameraRestarts + " 次");
            r.OnRequestStarted(600);
            if (r.StatusKey == "recovering" || r.ShouldRestartCamera(700)) problems.Add("拿到帧后仍在重新连接");
            r = OnRules();
            r.OnNoFrame(0);
            r.SetConditions(false, true, false, true, true, 3);
            r.SetConditions(true, true, false, true, true, 4);
            if (r.ShouldRestartCamera(6)) problems.Add("卡片消失再出现后没帧计时没清零");
            r.SetConditions(true, false, false, true, true, 7);
            if (r.ShouldRestartCamera(20)) problems.Add("后台时重开了相机");
            return Line(problems.Count == 0, "拿不到帧跳过本次，连续 5 s 重开相机、之后每 20 s 再重开，不停用；拿到帧、卡片消失、进后台清零（NoFrameRestartsCamera）", problems);
        }

        static string ConditionsOffResets()
        {
            var problems = new List<string>();
            var r = OnRules();
            Ask(r, 0, 1, OkOf("seu_meian"));
            r.OnRequestStarted(2);
            r.SetConditions(false, true, false, true, true, 2.5);
            if (r.Active || r.StatusKey != "off") problems.Add("卡片消失后 " + r.StatusKey);
            if (r.OnResult(3, OkOf("seu_meian")) != null) problems.Add("迟到结果被确认");
            r.SetConditions(true, true, false, true, true, 4);
            if (r.StatusKey != "waiting") problems.Add("重新出现后 " + r.StatusKey);
            if (Ask(r, 5, 6, OkOf("seu_meian")) != null) problems.Add("候选没清零");
            if (Ask(r, 7, 8, OkOf("seu_meian")) != "seu_meian") problems.Add("重新开始后不能确认");
            foreach (var c in new[] { new[] { true, false, false, true, true }, new[] { true, true, true, true, true } })
            {
                var q = OnRules();
                q.SetConditions(c[0], c[1], c[2], c[3], c[4], 1);
                if (q.Active || q.StatusKey != "off") problems.Add("后台 / 练习时 " + q.StatusKey);
            }
            foreach (var c in new[] { new[] { true, true, false, false, true }, new[] { true, true, false, true, false } })
            {
                var q = OnRules();
                q.SetConditions(c[0], c[1], c[2], c[3], c[4], 1);
                if (q.Active || q.StatusKey != "unavailable") problems.Add("无 Key / 关闭时 " + q.StatusKey);
            }
            return Line(problems.Count == 0, "条件不满足时作废在途、清零候选（ConditionsOffResets）", problems);
        }

        static string ProjectionCornerDirections()
        {
            var cam = CameraModel.Fallback();
            var p = OutlineProjection.SourcePixelToHead(Vector2.zero, cam, 3f);
            bool ok = p.x < 0f && p.y > 0f && p.z > 2.9f;
            return Line(ok, "原图左上像素投到头部左上方（ProjectionCornerDirections）", ok ? null : new[] { p.ToString("F3") });
        }

        static string ProjectionRoundTrip()
        {
            var problems = new List<string>();
            var cam = CameraModel.FromPxr(1302.441f, 1302.505f, 1023.5f, 767.5f, new Vector3(-0.0325f, -0.0019f, -0.0686f),
                Quaternion.Euler(181f, 1f, 0.5f), 2048, 1536);
            foreach (var px in new[] { new Vector2(100, 1400), new Vector2(2000, 30), new Vector2(1023.5f, 767.5f) })
            {
                var p = OutlineProjection.SourcePixelToHead(px, cam, 7f);
                var q = Quaternion.Inverse(cam.Rotation) * (p - cam.Offset);
                var back = new Vector2(cam.Fx * q.x / q.z + cam.Cx, -cam.Fy * q.y / q.z + cam.Cy);
                if ((back - px).magnitude > 0.5f) problems.Add(px + " → " + back);
                if (Mathf.Abs(q.z - 7f) > 1e-3f) problems.Add("深度 " + q.z);
            }
            return Line(problems.Count == 0, "像素投影与反投影互逆（ProjectionRoundTrip）", problems);
        }

        static string DistanceFormula()
        {
            var problems = new List<string>();
            if (Mathf.Abs(OutlineProjection.EstimateDistance(0.9f, 300f, 1000f, 0f) - 3f) > 1e-4f) problems.Add("0.9×1000÷300 ≠ 3");
            if (OutlineProjection.EstimateDistance(100f, 10f, 1000f, 0f) != 60f) problems.Add("没夹到 60");
            if (OutlineProjection.EstimateDistance(0.1f, 1000f, 1000f, 0f) != 2f) problems.Add("没夹到 2");
            if (OutlineProjection.EstimateDistance(33f, 300f, 1302f, 0.7f) != 0.7f) problems.Add("强制距离没生效");
            if (OutlineProjection.EstimateDistance(33f, 0f, 1302f, 0f) != 60f) problems.Add("宽 0 像素不是 60");
            return Line(problems.Count == 0, "距离 = 实际宽度 × fx ÷ 像素宽，夹 2–60 m（DistanceFormula）", problems);
        }

        static string WorldLockStable()
        {
            var problems = new List<string>();
            var go = new GameObject("RecognitionCheckCamera");
            try
            {
                var cam = go.transform;
                var headPos = new Vector3(0.2f, 1.6f, -0.3f);
                var world = OutlineProjection.HeadToWorld(new Vector3(0, 0, 5), headPos, Quaternion.identity);
                var before = OutlineProjection.WorldToCameraSpace(world, headPos, Quaternion.identity, cam);
                var after = OutlineProjection.WorldToCameraSpace(world, headPos, Quaternion.Euler(0, 30, 0), cam);
                float a0 = Vector3.Angle(before - cam.position, cam.forward), a1 = Vector3.Angle(after - cam.position, cam.forward);
                if (a0 > 0.01f) problems.Add("转头前不在正前方 " + a0.ToString("F2"));
                if (Mathf.Abs(a1 - 30f) > 0.01f) problems.Add("转头 30° 后偏 " + a1.ToString("F2") + "°");
                if (!(after.x < 0f)) problems.Add("头向右转后点没到左边");
                if (Mathf.Abs((after - cam.position).magnitude - 5f) > 1e-3f) problems.Add("距离变了");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            return Line(problems.Count == 0, "世界锁定：头转 30° 后点在画面里反向偏 30°（WorldLockStable）", problems);
        }

        // ---------- 任务 9：识别控制器、卡片状态行、日志（Play Mode） ----------

        const string RecogKey = "test-recog-key-not-real-7d1e";
        const string FullFont = "Assets/TextMesh Pro/Fonts/Full.asset";

        /// <summary>
        /// 编辑器里的假 DeepSeek（HttpListener，127.0.0.1 随机端口）：/chat/completions 按脚本依次回复。
        /// 脚本项：content 原文（JSON 字符串内容）、"hang"（挂起直到 ReleaseHeld）、"http503" 等。脚本用完后重复最后一项。
        /// </summary>
        sealed class FakeDeepseek : IDisposable
        {
            public readonly int Port;
            readonly System.Net.HttpListener listener = new System.Net.HttpListener();
            readonly object gate = new object();
            readonly List<string> script = new List<string>();
            readonly List<System.Net.HttpListenerContext> held = new List<System.Net.HttpListenerContext>();
            readonly List<string> bodies = new List<string>();
            int index;
            public int WrongAuth;

            public FakeDeepseek()
            {
                var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                probe.Start();
                Port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();
                listener.Prefixes.Add("http://127.0.0.1:" + Port + "/");
                listener.Start();
                listener.BeginGetContext(OnContext, null);
            }

            public string Url { get { return "http://127.0.0.1:" + Port; } }
            public int Count { get { lock (gate) return bodies.Count; } }
            public List<string> Bodies { get { lock (gate) return new List<string>(bodies); } }

            public void Script(params string[] items)
            {
                lock (gate) { script.Clear(); script.AddRange(items); index = 0; }
            }

            public void ReleaseHeld(string content)
            {
                lock (gate)
                {
                    foreach (var c in held) Reply(c, Ok(content), 200);
                    held.Clear();
                }
            }

            void OnContext(IAsyncResult ar)
            {
                System.Net.HttpListenerContext context;
                try { context = listener.EndGetContext(ar); }
                catch (Exception) { return; }
                try { listener.BeginGetContext(OnContext, null); }
                catch (Exception) { }
                string body = "";
                try { using (var reader = new StreamReader(context.Request.InputStream, System.Text.Encoding.UTF8)) body = reader.ReadToEnd(); }
                catch (Exception) { }
                if (context.Request.Headers["Authorization"] != "Bearer " + RecogKey) System.Threading.Interlocked.Increment(ref WrongAuth);
                string item;
                lock (gate)
                {
                    bodies.Add(body);
                    item = script.Count == 0 ? "{\"landmark_id\":\"unknown\",\"bbox\":null,\"view\":null}" : script[Math.Min(index, script.Count - 1)];
                    index++;
                    if (item == "hang") { held.Add(context); return; }
                }
                if (item.StartsWith("http")) { Reply(context, "{\"error\":{\"message\":\"test\"}}", int.Parse(item.Substring(4))); return; }
                Reply(context, Ok(item), 200);
            }

            static void Reply(System.Net.HttpListenerContext context, string json, int status)
            {
                try
                {
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
                    context.Response.StatusCode = status;
                    context.Response.ContentType = "application/json";
                    context.Response.ContentLength64 = bytes.Length;
                    context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                    context.Response.Close();
                }
                catch (Exception) { }
            }

            public void Dispose()
            {
                lock (gate)
                {
                    foreach (var c in held)
                        try { c.Response.Abort(); } catch (Exception) { }
                    held.Clear();
                }
                try { listener.Stop(); listener.Close(); } catch (Exception) { }
            }
        }

        /// <summary>照片当相机帧：RequestFrame 在下一帧回调，CapturedAt = 当时的 ResearchClock.Now − AgeSeconds。</summary>
        sealed class PhotoFrameSource : IFrameSource
        {
            public FrameSnapshot Photo;
            public double AgeSeconds;
            public int Requests;
            public int Restarts;
            public bool Available { get { return Photo != null; } }

            public void Restart()
            {
                Restarts++;
            }

            public void RequestFrame(Action<FrameSnapshot> onFrame)
            {
                Requests++;
                var p = Photo;
                onFrame(new FrameSnapshot
                {
                    Rgb = p.Rgb, Width = p.Width, Height = p.Height, SourceWidth = 2048, SourceHeight = 1536,
                    CapturedAt = SRTP.Tour.Research.ResearchClock.Now - AgeSeconds, HeadRotation = Quaternion.identity,
                });
            }
        }

        static string Content(string landmark, string bbox, string view)
        {
            return "{\"landmark_id\":\"" + landmark + "\",\"bbox\":" + bbox + ",\"view\":" + (view == null ? "null" : "\"" + view + "\"") + "}";
        }

        static readonly string AudHeadset = Content("seu_auditorium", "[410,280,660,520]", "auditorium");
        static readonly string MeiOk = Content("seu_meian", "[0,50,1000,1000]", "meian-front");
        const string UnknownContent = "{\"landmark_id\":\"unknown\",\"bbox\":null,\"view\":null}";

        /// <summary>例程公共开头：（可选）开导览会话、假时钟、假 DeepSeek、照片帧、头部静止。返回假服务器；结束时调用 EndRecognitionTest。</summary>
        static FakeDeepseek BeginRecognitionTest(SRTP.Tour.Research.TourMode? mode, string photo, out SRTP.Tour.Research.FakeClock clock, out PhotoFrameSource frames, bool practice = false)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            if (mode.HasValue && SRTP.Tour.Research.ResearchFlow.Instance != null)
            {
                if (practice) SRTP.Tour.Research.ResearchFlow.Instance.StartSession(mode.Value, "R901", new SRTP.Tour.Research.SessionOptions { Practice = true });
                else SRTP.Tour.Research.ResearchFlow.Instance.StartSession(mode.Value, "R901");
            }
            if (SRTP.Tour.UI.PanelManager.Instance != null) SRTP.Tour.UI.PanelManager.Instance.CloseCurrent();
            clock = new SRTP.Tour.Research.FakeClock { Now = 1000 };
            SRTP.Tour.Research.ResearchClock.Current = clock;
            var fake = new FakeDeepseek();
            SRTP.Tour.Research.FollowupClient.DeepseekKeyForTests = RecogKey;
            RecognitionController.BaseUrlForTests = fake.Url;
            frames = new PhotoFrameSource { Photo = FixtureSnapshot(FixtureRoot + "/fit/" + photo + ".jpg") };
            var ctl = RecognitionController.Instance;
            if (ctl != null)
            {
                ctl.FrameSource = frames;
                ctl.HeadSpeedOverride = 0f;
                ctl.ResetForTests();
            }
            return fake;
        }

        static void EndRecognitionTest(FakeDeepseek fake)
        {
            var ctl = RecognitionController.Instance;
            if (ctl != null)
            {
                ctl.FrameSource = null;
                ctl.HeadSpeedOverride = null;
                ctl.ResetForTests();
            }
            RecognitionController.BaseUrlForTests = null;
            if (fake != null) fake.Dispose();
            ResearchTestKit.ResetAll();
        }

        static string CurrentPlace()
        {
            var region = SRTP.Tour.Research.RegionController.Instance;
            if (SRTP.Tour.Research.ResearchSession.TourRulesActive && region != null) return region.CurrentPlaceId;
            return LandmarkSelector.Instance != null ? LandmarkSelector.Instance.SelectedLocationId : "";
        }

        static int CountType(int mark, string type, string contains = null)
        {
            int n = 0;
            foreach (var line in SRTP.Tour.Research.ResearchLog.Since(mark))
                if (line.Contains("\"type\":\"" + type + "\"") && (contains == null || line.Contains(contains))) n++;
            return n;
        }

        static string StatusShown()
        {
            var hint = UnityEngine.Object.FindObjectOfType<SRTP.Tour.UI.SearchHint>(true);
            var line = hint != null ? hint.RecognitionStatusLine : null;
            return line != null && line.gameObject.activeInHierarchy ? line.text : "";
        }

        static IEnumerator RunRecognizeEntersPlace(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.C, "headset_509520", out clock, out frames);
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            fake.Script(AudHeadset, AudHeadset);
            string confirmed = null;
            OutlineFit fit = null;
            Action<string, OutlineFit, FrameSnapshot> onConfirmed = (id, f, s) => { confirmed = id; fit = f; };
            var ctl = RecognitionController.Instance;
            if (ctl == null) problems.Add("没有 RecognitionController");
            else ctl.Confirmed += onConfirmed;
            for (int i = 0; i < 400 && confirmed == null; i++)
            {
                if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (ctl != null) ctl.Confirmed -= onConfirmed;
            if (CurrentPlace() != "seu_dlt_01") problems.Add("没进入大礼堂（" + CurrentPlace() + "）");
            if (CountType(mark, "region_enter", "\"source\":\"recognition\"") != 1) problems.Add("region_enter source=recognition 不是 1 条");
            if (CountType(mark, "recog_confirm", "\"attempts\":\"2\"") != 1) problems.Add("recog_confirm attempts=2 不是 1 条");
            if (CountType(mark, "recog_request") != 2 || CountType(mark, "recog_result", "\"status\":\"ok\"") != 2) problems.Add("请求 / 结果日志不是各 2 条");
            if (NarrationPlayback.State != NarrationState.Playing) problems.Add("讲解没开始（" + SRTP.Tour.NarrationPlayback.State + "）");
            if (fit == null || fit.TemplateId != "auditorium") problems.Add("拟合 " + (fit == null ? "null" : fit.TemplateId));
            if (fake.WrongAuth != 0) problems.Add("Authorization 不对 " + fake.WrongAuth + " 次");
            if (fake.Count != 2) problems.Add("请求 " + fake.Count + " 次");
            report.Add(Line(problems.Count == 0, "看向大礼堂，一轮两帧都认成大礼堂 → 以 recognition 进入、讲解开始（RecognizeEntersPlace）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunLateResultAfterManualPick(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.A, "headset_509520", out clock, out frames);
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            fake.Script("hang");
            var ctl = RecognitionController.Instance;
            for (int i = 0; i < 200 && fake.Count == 0; i++)
            {
                clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            for (int i = 0; i < 20 && fake.Count < 2; i++) yield return TourEditorRegression.Frames(1);
            if (fake.Count != 2) problems.Add("一轮应发出 2 个请求，实际 " + fake.Count);
            var hint = UnityEngine.Object.FindObjectOfType<SRTP.Tour.UI.SearchHint>(true);
            int index = hint != null && hint.route != null ? hint.route.IndexOf("seu_mei_01") : -1;
            if (index < 0) problems.Add("找不到梅庵按钮");
            else hint.pickButtons[index].onClick.Invoke();
            yield return TourEditorRegression.Frames(3);
            if (ctl != null && ctl.Rules.InFlight) problems.Add("手动点选后请求仍在途");
            fake.ReleaseHeld(AudHeadset);
            for (int i = 0; i < 30; i++) { clock.Advance(0.25); yield return TourEditorRegression.Frames(1); }
            if (CountType(mark, "region_activate_request") != 1 || CountType(mark, "region_activate_request", "\"source\":\"picker\"") != 1) problems.Add("迟到结果又触发了进入");
            if (CurrentPlace() != "seu_mei_01") problems.Add("当前地点 " + CurrentPlace());
            if (CountType(mark, "recog_result") != 0) problems.Add("作废的结果记了 recog_result");
            report.Add(Line(problems.Count == 0, "请求在途时手动点选：迟到结果被丢弃（LateResultAfterManualPick）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunBackgroundAbortsAndResets(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.B, "headset_509520", out clock, out frames);
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            var ctl = RecognitionController.Instance;
            fake.Script(AudHeadset, "hang", AudHeadset, AudHeadset);
            // 一轮两帧同时在途：等第一帧的结果（大礼堂）回来、第二帧还挂着
            for (int i = 0; i < 300 && (fake.Count < 2 || ctl == null || ctl.Rules.Candidate == null); i++)
            {
                if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (ctl == null || ctl.Rules.Candidate != "seu_auditorium" || !ctl.Rules.InFlight) problems.Add("没有停在「候选大礼堂 + 第二次在途」");
            if (ctl != null) ctl.OnApplicationPause(true);
            yield return TourEditorRegression.Frames(2);
            if (ctl != null && (ctl.Rules.InFlight || ctl.Rules.Candidate != null)) problems.Add("进后台后请求或候选还在");
            fake.ReleaseHeld(AudHeadset);
            for (int i = 0; i < 10; i++) { clock.Advance(0.25); yield return TourEditorRegression.Frames(1); }
            if (fake.Count != 2) problems.Add("后台时又发了请求");
            if (ctl != null) ctl.OnApplicationPause(false);
            int before = fake.Count;
            for (int i = 0; i < 300 && fake.Count < before + 1; i++)
            {
                if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            for (int i = 0; i < 300 && CurrentPlace() == ""; i++)
            {
                if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (CurrentPlace() != "seu_dlt_01") problems.Add("回前台后一轮两次大礼堂没进入");
            if (fake.Count != 4) problems.Add("请求共 " + fake.Count + " 次（应 4）");
            if (CountType(mark, "recog_confirm", "\"attempts\":\"2\"") != 1) problems.Add("recog_confirm attempts 不是回前台后的 2");
            report.Add(Line(problems.Count == 0, "在途时进后台：中止、候选清零，回前台重新一轮两次才进入（BackgroundAbortsAndResets）", problems));
            if (ctl != null) ctl.OnApplicationPause(false);
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunSwitchThenBlocked(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.C, "headset_509520", out clock, out frames);
            yield return TourEditorRegression.Frames(3);
            var region = SRTP.Tour.Research.RegionController.Instance;
            region.Activate("seu_dlt_01", "picker");
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            LandmarkSelector.Instance.SwitchLandmark();
            yield return TourEditorRegression.Frames(3);
            double leftAt = SRTP.Tour.Research.ResearchClock.Now;
            fake.Script(AudHeadset, AudHeadset, AudHeadset);
            var ctl = RecognitionController.Instance;
            for (int i = 0; i < 300 && CurrentPlace() == "" && SRTP.Tour.Research.ResearchClock.Now - leftAt < 25; i++)
            {
                if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (CurrentPlace() != "seu_dlt_01") problems.Add("切换后对准大礼堂没有再进入（" + CurrentPlace() + "）");
            if (SRTP.Tour.Research.ResearchClock.Now - leftAt > 5) problems.Add("再进入用了 " + (SRTP.Tour.Research.ResearchClock.Now - leftAt).ToString("0.0") + " s");
            if (CountType(mark, "region_activate_request", "\"source\":\"recognition\"") != 1) problems.Add("region_activate_request source=recognition 不是 1 条");
            report.Add(Line(problems.Count == 0, "切换地标后对准刚离开的地标，几秒内就能再识别进入（SwitchThenBlocked）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunPracticeNoRecognition(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.C, "headset_509520", out clock, out frames, true);
            fake.Script(AudHeadset);
            for (int i = 0; i < 40; i++) { clock.Advance(0.25); yield return TourEditorRegression.Frames(1); }
            var ctl = RecognitionController.Instance;
            if (SRTP.Tour.Research.ResearchSession.Current == null || !SRTP.Tour.Research.ResearchSession.Current.IsPractice) problems.Add("没有进入练习会话");
            if (fake.Count != 0 || frames.Requests != 0) problems.Add("练习时发了请求 / 要了帧");
            if (ctl == null || ctl.Rules.StatusKey != "off") problems.Add("状态 " + (ctl == null ? "无控制器" : ctl.Rules.StatusKey));
            report.Add(Line(problems.Count == 0, "练习会话不识别（PracticeNoRecognition）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunNoKeyShowsUnavailable(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.A, "headset_509520", out clock, out frames);
            SRTP.Tour.Research.FollowupClient.DeepseekKeyForTests = "";
            for (int i = 0; i < 20; i++) { clock.Advance(0.25); yield return TourEditorRegression.Frames(1); }
            if (fake.Count != 0 || frames.Requests != 0) problems.Add("没有 Key 也联网 / 要帧");
            if (StatusShown() != RecognitionController.TextFor("unavailable")) problems.Add("卡片文字「" + StatusShown() + "」");
            if (CountType(mark, "recog_state", "\"reason\":\"disabled_config\"") < 1) problems.Add("没有 recog_state disabled_config");
            report.Add(Line(problems.Count == 0, "没有 DeepSeek Key 时显示「自动识别暂不可用」、不联网（NoKeyShowsUnavailable）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunErrorsPauseThenResume(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.A, "headset_509520", out clock, out frames);
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            fake.Script("http503", "http503", "http503", "http503", UnknownContent);
            var ctl = RecognitionController.Instance;
            // 一轮两帧：假服务器回得快时第二帧还没发出就暂停了，所以等「暂停」本身，不按结果条数等
            for (int i = 0; i < 400 && CountType(mark, "recog_state", "\"state\":\"paused\"") == 0; i++)
            {
                if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            for (int i = 0; i < 60 && ctl != null && ctl.Rules.InFlight; i++) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(2);
            int servers = CountType(mark, "recog_result", "\"code\":\"server\"");
            if (servers < 3 || servers > 4) problems.Add("暂停前 server 错误 " + servers + " 条（应 3～4）");
            if (StatusShown() != RecognitionController.TextFor("unavailable")) problems.Add("暂停时卡片文字「" + StatusShown() + "」");
            int atPause = fake.Count;
            for (int i = 0; i < 20; i++) { clock.Advance(2.5); yield return TourEditorRegression.Frames(1); }   // 50 s
            if (fake.Count != atPause) problems.Add("暂停期间发了请求（" + atPause + " → " + fake.Count + "）");
            for (int i = 0; i < 80 && fake.Count <= atPause; i++) { clock.Advance(0.5); yield return TourEditorRegression.Frames(1); }
            if (fake.Count <= atPause) problems.Add("60 s 后没恢复");
            if (CountType(mark, "recog_state", "\"state\":\"paused\"") != 1 || CountType(mark, "recog_state", "\"reason\":\"error_streak\"") != 1) problems.Add("没有 recog_state paused / error_streak");
            report.Add(Line(problems.Count == 0, "连续 3 次 503（第二轮）→ 「自动识别暂不可用」60 s 后恢复（ErrorsPauseThenResume）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunPlainTourUsesSelector(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(null, "video_seu_meian_00420", out clock, out frames);
            if (LandmarkSelector.Instance != null) LandmarkSelector.Instance.Clear();
            yield return TourEditorRegression.Frames(3);
            fake.Script(MeiOk, MeiOk);
            var ctl = RecognitionController.Instance;
            for (int i = 0; i < 400 && CurrentPlace() == ""; i++)
            {
                if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (SRTP.Tour.Research.ResearchSession.TourRulesActive) problems.Add("有导览会话");
            if (LandmarkSelector.Instance == null || LandmarkSelector.Instance.SelectedLocationId != "seu_mei_01") problems.Add("LandmarkSelector 选中 " + CurrentPlace());
            report.Add(Line(problems.Count == 0, "普通导览识别后经 LandmarkSelector 进入（PlainTourUsesSelector）", problems));
            if (LandmarkSelector.Instance != null) LandmarkSelector.Instance.Clear();
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunStatusTexts(List<string> report)
        {
            var problems = new List<string>();
            var expected = new[]
            {
                "waiting", "看向建筑，稍停一下会自动识别", "requesting", "正在识别…",
                "unknown", "没认出来，可以再看一会儿，或直接点下面的地标", "unavailable", "自动识别暂不可用，请点下面的地标",
                "recovering", "相机重新连接中，可以先点下面的地标",
            };
            for (int i = 0; i < expected.Length; i += 2)
                if (RecognitionController.TextFor(expected[i]) != expected[i + 1]) problems.Add(expected[i] + "「" + RecognitionController.TextFor(expected[i]) + "」");
            if (RecognitionController.TextFor("off") != "") problems.Add("off 不是空");
            var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(FullFont);
            for (int i = 1; i < expected.Length; i += 2)
                foreach (char c in expected[i])
                    if (!font.HasCharacter(c, true)) problems.Add("Full 字体缺「" + c + "」");
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.A, "headset_509520", out clock, out frames);
            frames.Photo = null;   // 不给帧：停在「等头稳」
            yield return TourEditorRegression.Frames(3);
            var hint = UnityEngine.Object.FindObjectOfType<SRTP.Tour.UI.SearchHint>(true);
            var line = hint != null ? hint.RecognitionStatusLine : null;
            if (line == null) problems.Add("卡片上没有状态行");
            else
            {
                if (line.transform.parent != hint.card.transform) problems.Add("状态行不在卡片下");
                if (line.text != expected[1]) problems.Add("等头稳时显示「" + line.text + "」");
                if (line.raycastTarget) problems.Add("状态行挡射线");
                var names0 = hint.names.Length > 0 ? hint.names[0] : null;
                if (names0 != null && (line.font != names0.font || line.color != names0.color)) problems.Add("样式没有复制地标名文字");
                var others = new List<RectTransform>();
                foreach (var t in hint.card.GetComponentsInChildren<RectTransform>(true))
                    if (t != line.transform && t != hint.card.transform && t.parent == hint.card.transform) others.Add(t);
                var canvas = hint.GetComponentInParent<Canvas>();
                foreach (var t in canvas.GetComponentsInChildren<TMPro.TMP_Text>(true))
                    if (t.name == "HintText" || t.name == "ExhibitHint") others.Add((RectTransform)t.transform);
                Rect mine = CanvasRect((RectTransform)line.transform, canvas);
                foreach (var o in others)
                    if (mine.Overlaps(CanvasRect(o, canvas))) problems.Add("状态行与 " + o.name + " 重叠");
            }
            yield return TourEditorRegression.Seconds(0.5);   // 卡片淡入 0.3 s
            TourEditorRegression.PanelShot("识别状态行");
            report.Add(Line(problems.Count == 0, "卡片状态行五种文字逐字对照、字体有字、不与卡片内容和提示重叠（StatusTexts）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static Rect CanvasRect(RectTransform rt, Canvas canvas)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            Vector3 a = canvas.transform.InverseTransformPoint(c[0]), b = canvas.transform.InverseTransformPoint(c[2]);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        /// <summary>
        /// 2026-10-31 头显实验：待机 / 后台回来后相机一直不出帧，30 s 后本会话停用、卡片一直「自动识别暂不可用」，重开软件才好。
        /// 现在：不出帧 → 重开相机（recog_camera_restart）、卡片显示「相机重新连接中」、不停用；相机恢复后照常识别进入地标。
        /// </summary>
        static IEnumerator RunCameraStallRestarts(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.C, "headset_509520", out clock, out frames);
            var photo = frames.Photo;
            frames.Photo = null;   // 相机不出帧
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            var ctl = RecognitionController.Instance;
            for (int i = 0; i < 160 && frames.Restarts == 0; i++) { clock.Advance(0.25); yield return TourEditorRegression.Frames(1); }   // 最多 40 s
            if (frames.Restarts != 1) problems.Add("40 s 内重开相机 " + frames.Restarts + " 次（应 1 次）");
            if (CountType(mark, "recog_camera_restart", "\"count\":\"1\"") != 1) problems.Add("没记 recog_camera_restart count=1");
            yield return TourEditorRegression.Frames(2);
            if (StatusShown() != RecognitionController.TextFor("recovering")) problems.Add("重开后卡片文字「" + StatusShown() + "」");
            if (CountType(mark, "recog_state", "\"state\":\"recovering\"") < 1) problems.Add("没有 recog_state recovering");
            yield return TourEditorRegression.Seconds(0.5);
            TourEditorRegression.PanelShot("识别相机重新连接");
            for (int i = 0; i < 400; i++) { clock.Advance(0.25); yield return TourEditorRegression.Frames(1); }   // 再 100 s 没帧
            if (frames.Restarts < 5 || frames.Restarts > 7) problems.Add("又过 100 s 共重开 " + frames.Restarts + " 次（应约每 20 s 一次）");
            if (CountType(mark, "recog_state", "camera_unavailable") != 0 || (ctl != null && ctl.Rules.DisabledReason != null)) problems.Add("还是停用了");
            if (StatusShown() == RecognitionController.TextFor("unavailable")) problems.Add("还显示「自动识别暂不可用」");
            frames.Photo = photo;   // 相机恢复
            fake.Script(AudHeadset, AudHeadset);
            for (int i = 0; i < 400 && CurrentPlace() != "seu_dlt_01"; i++)
            {
                if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (CurrentPlace() != "seu_dlt_01") problems.Add("相机恢复后没识别进入大礼堂（当前「" + CurrentPlace() + "」）");
            report.Add(Line(problems.Count == 0, "相机不出帧：5 s 后重开相机、每 20 s 再重开、卡片显示「相机重新连接中」、不停用；恢复出帧后照常识别进入（CameraStallRestarts）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunStaleFrameSkipped(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.A, "headset_509520", out clock, out frames);
            frames.AgeSeconds = 1.2;
            fake.Script(UnknownContent);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            for (int i = 0; i < 40; i++) { clock.Advance(0.25); yield return TourEditorRegression.Frames(1); }
            if (frames.Requests == 0) problems.Add("没有要帧");
            if (fake.Count != 0) problems.Add("帧龄 1.2 s 也发了请求");
            if (CountType(mark, "recog_result", "\"code\":\"no_frame\"") < 1) problems.Add("没记 no_frame");
            frames.AgeSeconds = 0.2;
            for (int i = 0; i < 80 && fake.Count == 0; i++) { clock.Advance(0.25); yield return TourEditorRegression.Frames(1); }
            if (fake.Count == 0) problems.Add("帧龄 0.2 s 仍不发");
            report.Add(Line(problems.Count == 0, "帧龄 > 1 s 的快照不发送（StaleFrameSkipped）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunViewFirstThenOthers(List<string> report)
        {
            var problems = new List<string>();
            foreach (var pair in new[] { new[] { "meian", "meian-front" }, new[] { "meian-close", "meian-close" } })
            {
                SRTP.Tour.Research.FakeClock clock;
                PhotoFrameSource frames;
                var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.A, "video_seu_meian_00420", out clock, out frames);
                yield return TourEditorRegression.Frames(3);
                string content = Content("seu_meian", "[0,50,1000,1000]", pair[0]);
                fake.Script(content, content);
                OutlineFit fit = null;
                bool fired = false;
                Action<string, OutlineFit, FrameSnapshot> onConfirmed = (id, f, s) => { fired = true; fit = f; };
                var ctl = RecognitionController.Instance;
                if (ctl != null) ctl.Confirmed += onConfirmed;
                for (int i = 0; i < 400 && !fired; i++)
                {
                    if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                    yield return TourEditorRegression.Frames(1);
                }
                if (ctl != null) ctl.Confirmed -= onConfirmed;
                if (!fired) problems.Add("view " + pair[0] + " 没有确认");
                else if (fit == null || fit.TemplateId != pair[1]) problems.Add("view " + pair[0] + " 拟合 " + (fit == null ? "null" : fit.TemplateId) + "（应 " + pair[1] + "）");
                EndRecognitionTest(fake);
                yield return TourEditorRegression.Frames(2);
            }
            report.Add(Line(problems.Count == 0, "先拟合返回的视角，失败再用该地标其余视角（ViewFirstThenOthers）", problems));
        }

        static IEnumerator RunLogsHaveNoKeyOrImage(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.C, "headset_509520", out clock, out frames);
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            fake.Script(UnknownContent, "http401");
            var ctl = RecognitionController.Instance;
            for (int i = 0; i < 400 && CountType(mark, "recog_result") < 2; i++)
            {
                if (ctl != null && !ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            var lines = SRTP.Tour.Research.ResearchLog.Since(mark);
            if (CountType(mark, "recog_result") != 2) problems.Add("结果日志 " + CountType(mark, "recog_result") + " 条");
            if (CountType(mark, "recog_state", "\"reason\":\"auth\"") != 1) problems.Add("401 后没有 recog_state disabled auth");
            foreach (var l in lines)
                if (l.Contains(RecogKey) || l.Contains("base64") || l.Contains("/9j/") || l.Contains("Bearer")) { problems.Add("日志里有 Key 或画面：" + l.Substring(0, Math.Min(80, l.Length))); break; }
            foreach (var b in fake.Bodies)
                if (b.Contains(RecogKey)) problems.Add("请求体里有 Key");
            report.Add(Line(problems.Count == 0, "研究日志不含 Key、画面、请求正文（LogsHaveNoKeyOrImage）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        // ---------- 任务 10：世界锁定描边（Play Mode） ----------

        /// <summary>直接拟合一张对照图（不经 DeepSeek），给描边检查用。</summary>
        static OutlineFit FitFixture(string photo, string landmark, int[] bbox, out FrameSnapshot snap)
        {
            snap = FixtureSnapshot(FixtureRoot + "/fit/" + photo + ".jpg");
            snap.SourceWidth = 2048;
            snap.SourceHeight = 1536;
            snap.HeadRotation = Quaternion.identity;
            return OutlineFitter.Fit(snap.Gray(), snap.Width, snap.Height, bbox, OutlineTemplates.Of(landmark));
        }

        /// <summary>开导览会话、进入大礼堂、假时钟、头部固定在原点正前方，然后直接显示一条大礼堂描边。</summary>
        static OutlinePresenter BeginOutlineTest(out SRTP.Tour.Research.FakeClock clock, out OutlineFit fit)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            SRTP.Tour.Research.ResearchFlow.Instance.StartSession(SRTP.Tour.Research.TourMode.A, "R902");
            if (SRTP.Tour.UI.PanelManager.Instance != null) SRTP.Tour.UI.PanelManager.Instance.CloseCurrent();
            clock = new SRTP.Tour.Research.FakeClock { Now = 2000 };
            SRTP.Tour.Research.ResearchClock.Current = clock;
            SRTP.Tour.Research.RegionController.Instance.Activate("seu_dlt_01", "picker");
            var p = OutlinePresenter.Instance;
            p.HeadOverride = new Pose(Vector3.zero, Quaternion.identity);
            p.ModelOverride = CameraModel.Fallback();
            OutlinePresenter.ForcedDistanceForTests = 0f;
            FrameSnapshot snap;
            fit = FitFixture("headset_509520", "seu_auditorium", new[] { 410, 280, 660, 520 }, out snap);
            p.Show("seu_auditorium", fit, snap);
            return p;
        }

        static void EndOutlineTest()
        {
            var p = OutlinePresenter.Instance;
            if (p != null)
            {
                p.Clear();
                p.HeadOverride = null;
                p.ModelOverride = null;
            }
            OutlinePresenter.ForcedDistanceForTests = null;
            ResearchTestKit.ResetAll();
        }

        static IEnumerator RunOutlineAppearsAfterConfirm(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.C, "headset_509520", out clock, out frames);
            var presenter = OutlinePresenter.Instance;
            if (presenter == null) problems.Add("没有 OutlinePresenter");
            else { presenter.HeadOverride = new Pose(Vector3.zero, Quaternion.identity); presenter.ModelOverride = CameraModel.Fallback(); }
            OutlinePresenter.ForcedDistanceForTests = 0f;
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            fake.Script(AudHeadset, AudHeadset);
            bool showingAtConfirm = false, fired = false;
            Action<string, OutlineFit, FrameSnapshot> onConfirmed = (id, f, s) => { fired = true; };
            var ctl = RecognitionController.Instance;
            ctl.Confirmed += onConfirmed;
            for (int i = 0; i < 400 && !fired; i++)
            {
                if (!ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            ctl.Confirmed -= onConfirmed;
            showingAtConfirm = presenter != null && presenter.Showing;   // Confirmed 之后的同一帧
            if (!fired) problems.Add("没有确认");
            if (!showingAtConfirm) problems.Add("确认后没有显示描边");
            var shown = SRTP.Tour.Research.ResearchLog.Since(mark).Find(l => l.Contains("\"type\":\"outline_shown\""));
            if (shown == null) problems.Add("没有 outline_shown");
            else if (!shown.Contains("\"distanceM\":\"") || !shown.Contains("\"view\":\"auditorium\"") || !shown.Contains("\"landmark\":\"seu_auditorium\"")) problems.Add("outline_shown 字段不全：" + shown);
            if (presenter != null && (presenter.CurrentDistance < OutlineProjection.MinDistance || presenter.CurrentDistance > OutlineProjection.MaxDistance)) problems.Add("距离 " + presenter.CurrentDistance);
            TourEditorRegression.PanelShot("识别描边");
            report.Add(Line(problems.Count == 0, "确认进入后立即显示描边并记 outline_shown（OutlineAppearsAfterConfirm）", problems));
            EndRecognitionTest(fake);
            EndOutlineTest();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunOutlineTiming(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            OutlineFit fit;
            var p = BeginOutlineTest(out clock, out fit);
            if (fit == null) problems.Add("对照图拟合失败");
            yield return TourEditorRegression.Frames(1);
            clock.Advance(0.3); yield return TourEditorRegression.Frames(1);
            if (Mathf.Abs(p.Drawn - 0.5f) > 0.02f) problems.Add("0.3 s 描出 " + p.Drawn.ToString("F2"));
            clock.Advance(0.3); yield return TourEditorRegression.Frames(1);
            if (p.Drawn < 0.999f || p.Alpha < 0.999f) problems.Add("0.6 s 描出 " + p.Drawn.ToString("F2") + " 透明度 " + p.Alpha.ToString("F2"));
            clock.Advance(7.99); yield return TourEditorRegression.Frames(1);
            if (!p.Showing || p.Alpha < 0.999f) problems.Add("8.59 s 已开始淡出");
            clock.Advance(0.26); yield return TourEditorRegression.Frames(1);
            if (!p.Showing || Mathf.Abs(p.Alpha - 0.5f) > 0.03f) problems.Add("8.85 s 透明度 " + p.Alpha.ToString("F2"));
            clock.Advance(0.26); yield return TourEditorRegression.Frames(1);
            if (p.Showing) problems.Add("9.11 s 还显示");
            report.Add(Line(problems.Count == 0, "描一圈 0.6 s → 保持到 8.6 s → 淡出到 9.1 s（OutlineTiming）", problems));
            EndOutlineTest();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunOutlineHidesOnLeave(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            OutlineFit fit;
            var p = BeginOutlineTest(out clock, out fit);
            clock.Advance(1); yield return TourEditorRegression.Frames(1);
            if (!p.Showing) problems.Add("离开前没有显示");
            SRTP.Tour.Research.RegionController.Instance.Leave("user_leave");
            yield return TourEditorRegression.Frames(1);
            clock.Advance(0.51); yield return TourEditorRegression.Frames(1);
            if (p.Showing) problems.Add("离开地标 0.5 s 后还显示");
            report.Add(Line(problems.Count == 0, "离开地标时描边提前淡出（OutlineHidesOnLeave）", problems));
            EndOutlineTest();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunOutlineHidesAfter3m(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            OutlineFit fit;
            var p = BeginOutlineTest(out clock, out fit);
            p.HeadOverride = new Pose(new Vector3(2.9f, 0, 0), Quaternion.identity);
            clock.Advance(1); yield return TourEditorRegression.Frames(1);
            clock.Advance(0.6); yield return TourEditorRegression.Frames(1);
            if (!p.Showing || p.Alpha < 0.999f) problems.Add("走开 2.9 m 就淡出");
            p.HeadOverride = new Pose(new Vector3(3.1f, 0, 0), Quaternion.identity);
            yield return TourEditorRegression.Frames(1);
            clock.Advance(0.51); yield return TourEditorRegression.Frames(1);
            if (p.Showing) problems.Add("走开 3.1 m 后还显示");
            report.Add(Line(problems.Count == 0, "离抓拍点超过 3 m 时描边淡出（OutlineHidesAfter3m）", problems));
            EndOutlineTest();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunOutlineWorldLocked(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            OutlineFit fit;
            var p = BeginOutlineTest(out clock, out fit);
            clock.Advance(1); yield return TourEditorRegression.Frames(1);
            var line = p.GetComponent<LineRenderer>();
            var cam = Camera.main.transform;
            Vector3 before = Centroid(line) - cam.position;
            p.HeadOverride = new Pose(Vector3.zero, Quaternion.Euler(0, 20, 0));
            yield return TourEditorRegression.Frames(1);
            Vector3 after = Centroid(line) - cam.position;
            // 头只绕竖直轴转：比较水平面内的方向（轮廓中心在视线上方，三维夹角会略小于 20°）
            float angle = Vector3.Angle(Vector3.ProjectOnPlane(before, cam.up), Vector3.ProjectOnPlane(after, cam.up));
            if (Mathf.Abs(angle - 20f) > 0.1f) problems.Add("头转 20° 后描边方向变了 " + angle.ToString("F2") + "°");
            if (Vector3.Dot(Vector3.Cross(before, after), cam.up) >= 0f) problems.Add("头向右转后描边没有往左移");
            report.Add(Line(problems.Count == 0, "描边世界锁定：头转 20°，画面里反向转 20°（OutlineWorldLocked）", problems));
            EndOutlineTest();
            yield return TourEditorRegression.Frames(2);
        }

        static Vector3 Centroid(LineRenderer line)
        {
            var sum = Vector3.zero;
            for (int i = 0; i < line.positionCount; i++) sum += line.GetPosition(i);
            return line.positionCount > 0 ? sum / line.positionCount : sum;
        }

        static IEnumerator RunOutlineWidthAngular(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            OutlineFit fit;
            var p = BeginOutlineTest(out clock, out fit);
            clock.Advance(1); yield return TourEditorRegression.Frames(1);
            float expected = p.CurrentDistance * Mathf.Tan(0.15f * Mathf.Deg2Rad);
            var line = p.GetComponent<LineRenderer>();
            if (Mathf.Abs(p.LineWidth - expected) > 1e-5f || Mathf.Abs(line.startWidth - expected) > 1e-5f) problems.Add("线宽 " + line.startWidth + "，应 " + expected);
            var c = line.startColor;
            if (Mathf.Abs(c.r - OutlinePresenter.Gold.r) > 0.01f || Mathf.Abs(c.g - OutlinePresenter.Gold.g) > 0.01f) problems.Add("颜色 " + c);
            yield return TourEditorRegression.Seconds(2);   // 等进入地标的金框特效结束，只看描边
            TourEditorRegression.PanelShot("识别描边_描完");
            report.Add(Line(problems.Count == 0, "线宽 = 距离 × tan(0.15°)、金色（OutlineWidthAngular）", problems));
            EndOutlineTest();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunOutlineFailedStillEnters(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.A, "video_seu_meian_01260", out clock, out frames);
            if (OutlinePresenter.Instance != null) OutlinePresenter.Instance.Clear();
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            string gate = Content("seu_sipailou_gate", "[0,50,1000,1000]", "gate");
            fake.Script(gate, gate);
            var ctl = RecognitionController.Instance;
            for (int i = 0; i < 400 && CountType(mark, "outline_failed") == 0; i++)
            {
                if (!ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (CurrentPlace() != "seu_door_01") problems.Add("没进入大门（" + CurrentPlace() + "）");
            if (CountType(mark, "outline_failed", "\"landmark\":\"seu_sipailou_gate\"") != 1) problems.Add("没有 outline_failed");
            if (CountType(mark, "outline_shown") != 0 || (OutlinePresenter.Instance != null && OutlinePresenter.Instance.Showing)) problems.Add("拟合失败也画了描边");
            report.Add(Line(problems.Count == 0, "拟合失败：记 outline_failed，地标照常进入（OutlineFailedStillEnters）", problems));
            EndRecognitionTest(fake);
            EndOutlineTest();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunOutlineForcedDistance(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            OutlineFit fit;
            OutlinePresenter.ForcedDistanceForTests = 0.7f;
            var p = BeginOutlineTestForced(out clock, out fit);
            yield return TourEditorRegression.Frames(1);
            if (Mathf.Abs(p.CurrentDistance - 0.7f) > 1e-5f) problems.Add("距离 " + p.CurrentDistance);
            if (p.WorldPoints == null || Mathf.Abs(p.WorldPoints[0].z - 0.7f - CameraModel.FallbackOffset.z) > 0.01f) problems.Add("轮廓点不在 0.7 m 处");
            report.Add(Line(problems.Count == 0, "outlineDistance=0.7 时描边固定在 0.7 m（OutlineForcedDistance）", problems));
            EndOutlineTest();
            yield return TourEditorRegression.Frames(2);
        }

        static OutlinePresenter BeginOutlineTestForced(out SRTP.Tour.Research.FakeClock clock, out OutlineFit fit)
        {
            var p = BeginOutlineTest(out clock, out fit);
            OutlinePresenter.ForcedDistanceForTests = 0.7f;
            FrameSnapshot snap;
            fit = FitFixture("headset_509520", "seu_auditorium", new[] { 410, 280, 660, 520 }, out snap);
            p.Show("seu_auditorium", fit, snap);
            return p;
        }

        // ---------- 终审修复 ----------

        /// <summary>终审 Important 1：识别的额度、停用、暂停按会话算——上一位参与者 401 停用后，下一场会话重新可用。</summary>
        static IEnumerator RunSessionResetsRecognition(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.A, "headset_509520", out clock, out frames);
            yield return TourEditorRegression.Frames(3);
            fake.Script("http401", UnknownContent);
            var ctl = RecognitionController.Instance;
            for (int i = 0; i < 300 && ctl.Rules.DisabledReason == null; i++)
            {
                if (!ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (ctl.Rules.DisabledReason != "auth") problems.Add("第一场没有因 401 停用（" + ctl.Rules.DisabledReason + "）");
            SRTP.Tour.Research.ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            SRTP.Tour.Research.ResearchFlow.Instance.StartSession(SRTP.Tour.Research.TourMode.B, "R903");
            if (SRTP.Tour.UI.PanelManager.Instance != null) SRTP.Tour.UI.PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            if (ctl.Rules.DisabledReason != null) problems.Add("下一场会话仍停用（" + ctl.Rules.DisabledReason + "）");
            int before = fake.Count;
            for (int i = 0; i < 300 && fake.Count == before; i++)
            {
                if (!ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (fake.Count == before) problems.Add("下一场会话没有发出识别请求");
            report.Add(Line(problems.Count == 0, "识别的额度和停用按会话算，下一位参与者重新可用（SessionResetsRecognition）", problems));
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        /// <summary>
        /// 终审 Important 2：手动点选与确认结果在同一帧——点选先生效（地点已变，控制器的 Update 还没看到），
        /// 随后处理的确认结果必须被丢弃，不得把游客带去识别出的地标。
        /// </summary>
        static IEnumerator RunSameFrameManualPickWins(List<string> report)
        {
            var problems = new List<string>();
            SRTP.Tour.Research.FakeClock clock;
            PhotoFrameSource frames;
            var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.C, "headset_509520", out clock, out frames);
            yield return TourEditorRegression.Frames(3);
            int mark = SRTP.Tour.Research.ResearchLog.Mark;
            fake.Script(AudHeadset, "hang");
            var ctl = RecognitionController.Instance;
            for (int i = 0; i < 300 && !(fake.Count >= 2 && ctl.Rules.InFlight && ctl.Rules.Candidate != null); i++)
            {
                if (!ctl.Rules.InFlight) clock.Advance(0.25);
                yield return TourEditorRegression.Frames(1);
            }
            if (ctl.Rules.Candidate != "seu_auditorium" || !ctl.Rules.InFlight) problems.Add("没有停在「候选大礼堂 + 第二次在途」");
            int rev = ctl.Revision;
            SRTP.Tour.Research.RegionController.Instance.Activate("seu_mei_01", "picker");   // 同一帧
            ctl.HandleResultForTests(rev, RecognitionProtocol.Parse(200, Ok(AudHeadset), false, false), frames.Photo);
            yield return TourEditorRegression.Frames(3);
            if (CurrentPlace() != "seu_mei_01") problems.Add("当前地点 " + CurrentPlace() + "（应为手动选的梅庵）");
            if (CountType(mark, "region_activate_request", "\"source\":\"recognition\"") != 0) problems.Add("确认结果又触发了进入");
            report.Add(Line(problems.Count == 0, "同一帧里手动点选优先，迟到的确认结果被丢弃（SameFrameManualPickWins）", problems));
            fake.ReleaseHeld(UnknownContent);
            EndRecognitionTest(fake);
            yield return TourEditorRegression.Frames(2);
        }

        // ---------- 室内验收开关（2026-10-22，任务 7 后用户决定） ----------

        /// <summary>recognitionAcceptScreens：没写为 false；true 生效；写成别的值只忽略这一项。</summary>
        static string AcceptScreensConfig()
        {
            var problems = new List<string>();
            var none = ResolveConfig("{\"qaApiUrl\": \"http://a.example:1\"}");
            if (none.recognitionAcceptScreens || none.applied.Contains("recognitionAcceptScreens")) problems.Add("没写时不是 false");
            var on = ResolveConfig("{\"recognitionAcceptScreens\": true}");
            if (!on.recognitionAcceptScreens || !on.applied.Contains("recognitionAcceptScreens")) problems.Add("true 没生效");
            var bad = ResolveConfig("{\"qaApiUrl\": \"http://a.example:1\", \"recognitionAcceptScreens\": \"yes\"}");
            if (bad.recognitionAcceptScreens || bad.problems.Count != 1 || bad.url != "http://a.example:1") problems.Add("\"yes\" 的处理不对");
            return Line(problems.Count == 0, "室内验收开关 recognitionAcceptScreens 默认关闭（AcceptScreensConfig）", problems);
        }

        /// <summary>正式提示词不变（rg-1，室内判 unknown）；验收变体 rg-1s 允许屏幕、照片上的地标，去掉「室内」一条。</summary>
        static string PromptScreensVariant()
        {
            var problems = new List<string>();
            string normal = RecognitionProtocol.SystemPrompt(false), screens = RecognitionProtocol.SystemPrompt(true);
            if (normal != RecognitionProtocol.SystemPrompt()) problems.Add("关闭时提示词与正式版不同");
            if (!normal.Contains("室内") || normal.Contains(RecognitionProtocol.ScreenRule)) problems.Add("正式提示词被改了");
            if (!screens.Contains(RecognitionProtocol.ScreenRule)) problems.Add("变体没有屏幕规则");
            if (screens.Contains("室内、")) problems.Add("变体仍把室内判 unknown");
            if (RecognitionProtocol.PromptVersionFor(false) != "rg-1" || RecognitionProtocol.PromptVersionFor(true) != "rg-1s") problems.Add("版本号 " + RecognitionProtocol.PromptVersionFor(false) + "/" + RecognitionProtocol.PromptVersionFor(true));
            var refs = new List<KeyValuePair<string, byte[]>>();
            string body = RecognitionProtocol.BuildBody("deepseek-flash", refs, new byte[] { 1 }, true);
            var root = RecognitionProtocol.ParseJson(body) as Dictionary<string, object>;
            var system = root != null ? ((List<object>)root["messages"])[0] as Dictionary<string, object> : null;
            if (system == null || (system["content"] as string) != screens) problems.Add("请求体没用变体提示词");
            return Line(problems.Count == 0, "室内验收提示词变体 rg-1s，正式提示词不变（PromptScreensVariant）", problems);
        }

        /// <summary>开关打开时请求用变体提示词，recog_request 记 prompt=rg-1s；关闭时 rg-1。</summary>
        static IEnumerator RunAcceptScreensPrompt(List<string> report)
        {
            var problems = new List<string>();
            foreach (bool on in new[] { true, false })
            {
                SRTP.Tour.Research.FakeClock clock;
                PhotoFrameSource frames;
                var fake = BeginRecognitionTest(SRTP.Tour.Research.TourMode.A, "headset_509520", out clock, out frames);
                RecognitionController.AcceptScreensForTests = on;
                yield return TourEditorRegression.Frames(3);
                int mark = SRTP.Tour.Research.ResearchLog.Mark;
                fake.Script(UnknownContent);
                for (int i = 0; i < 200 && fake.Count == 0; i++) { clock.Advance(0.25); yield return TourEditorRegression.Frames(1); }
                string version = on ? "rg-1s" : "rg-1";
                if (fake.Count == 0) problems.Add((on ? "打开" : "关闭") + "时没有请求");
                else if (fake.Bodies[0].Contains(RecognitionProtocol.ScreenRule) != on) problems.Add((on ? "打开" : "关闭") + "时提示词不对");
                if (CountType(mark, "recog_request", "\"prompt\":\"" + version + "\"") < 1) problems.Add("recog_request 没记 prompt=" + version);
                RecognitionController.AcceptScreensForTests = null;
                EndRecognitionTest(fake);
                yield return TourEditorRegression.Frames(2);
            }
            report.Add(Line(problems.Count == 0, "室内验收开关打开时用 rg-1s 提示词并记进日志（AcceptScreensPrompt）", problems));
        }

        public const string OnboardingSelectLine = "在画面下方点一下地标照片，也可以看向建筑稍停自动识别";

        /// <summary>任务 11：新手引导「选择地标」页（默认与 A、B、C 四套）都写了点照片和看向建筑两种方式；ApplyTourProgress 的定义一致。</summary>
        static string OnboardingMentionsRecognition()
        {
            var problems = new List<string>();
            if (ApplyTourProgress.OnboardingPages[1][1] != OnboardingSelectLine) problems.Add("ApplyTourProgress 第 2 页「" + ApplyTourProgress.OnboardingPages[1][1] + "」");
            var o = UnityEngine.Object.FindObjectOfType<SRTP.Tour.UI.OnboardingPanel>(true);
            if (o == null) return Line(false, "新手引导提到自动识别（OnboardingMentionsRecognition）", new[] { "场景里没有 OnboardingPanel" });
            var sets = new[] { o.pages, o.tourPagesA, o.tourPagesB, o.tourPagesC };
            var names = new[] { "默认", "A", "B", "C" };
            for (int i = 0; i < sets.Length; i++)
            {
                var page = sets[i] != null && sets[i].Length > 1 ? sets[i][1] : null;
                if (page == null || page.title != "选择地标" || page.line1 != OnboardingSelectLine || page.line2 != "选中后会出现金色框，并有提示音")
                    problems.Add(names[i] + "：" + (page == null ? "无" : page.title + " / " + page.line1 + " / " + page.line2));
            }
            return Line(problems.Count == 0, "新手引导「选择地标」页四套都写了看向建筑会自动识别（OnboardingMentionsRecognition）", problems);
        }

        /// <summary>从签名开始取到配对的右花括号为止的方法体；找不到返回 null。</summary>
        internal static string MethodBody(string source, string signature)
        {
            int at = source.IndexOf(signature, StringComparison.Ordinal);
            if (at < 0) return null;
            int open = source.IndexOf('{', at);
            if (open < 0) return null;
            int depth = 0;
            for (int i = open; i < source.Length; i++)
            {
                if (source[i] == '{') depth++;
                else if (source[i] == '}' && --depth == 0) return source.Substring(open, i - open + 1);
            }
            return null;
        }
    }
}
#endif

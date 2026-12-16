#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 13：编辑器内性能优化 + 平台改动包②的回归检查（菜单 SRTP/编辑器回归/性能与平台改动包②检查（静态） 可以在 Edit Mode 下单独跑静态部分）。
    /// - 静态：平行光不投阴影；场景里（含停用对象）除受保护对象和 Vuforia 预览外没有投射阴影的渲染器，Assets/Tour 的预制体也没有；
    ///   讲解音频 Vorbis + Compressed In Memory；图册照片最大 1024；7 个停用的重复目标已删除；TMP 字体图集不压缩（Alpha8）；
    ///   平台改动包关闭且画质档 / 纹理压缩 / MRTK 与任务 13 开工时的基线一致；守护规则 12 种组合；MRTK 输入配置副本正确；
    ///   PerfStats 的窗口统计（纯函数）；界面图集的状态（INFO）。
    /// - Play Mode：运行时没有投射阴影的渲染器（MRTK 自己生成的光标除外）；E3d 两个规定场景的批次、三角形、蒙皮网格数不超过任务 13 结束时的新基线。
    /// </summary>
    static class TourTask13Checks
    {
        /// <summary>
        /// 任务 13 结束时记录的新基线（2026-10-09，一键回归的 E3d 口径）。以后任务的 E3d 数字不得超过它们；确实要超出时，
        /// 先在开发日志里说明原因并征得用户同意，再改这里。
        /// </summary>
        // 2026-10-19 地标互动展品：底部导航加第 8 个按钮「互动」（图标 + 文字）多 1 个批次、12 / 22 个三角形，
        // 用户同意上调（开发日志「地标互动展品」）。旧值：未识别 15 / 484，识别 door8 + 答题面板 23 / 2484。
        public static readonly PerfBaseline Idle = new PerfBaseline("未识别", 16, 496, 0, 0, 1);
        // 2026-10-21 叮东吉祥物替换数字人：叮东一只 22,176 个三角形（原 Character1 不到 2 千），识别 door8 + 答题面板升到 23,154；
        // 批次、蒙皮数不变。用户 2026-10-21 同意上调（开发日志「叮东吉祥物替换数字人」）；帧率以头显实测为准。旧值 24 / 2506。
        public static readonly PerfBaseline DoorQuiz = new PerfBaseline("识别 door8 + 答题面板", 24, 23154, 1, 1, 1);

        public sealed class PerfBaseline
        {
            public readonly string State;
            public readonly int Batches, Triangles, Skinned, ActiveSkinned, SkinnedObjects;
            public PerfBaseline(string state, int batches, int triangles, int skinned, int activeSkinned, int skinnedObjects)
            {
                State = state; Batches = batches; Triangles = triangles; Skinned = skinned; ActiveSkinned = activeSkinned; SkinnedObjects = skinnedObjects;
            }
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务13 性能与平台改动包②", Run);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务13 " + title, problems);
        }

        // ---------------------------------------------------------------- 静态检查

        [MenuItem("SRTP/编辑器回归/性能与平台改动包②检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourTask13Checks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.AddRange(Shadows());
            lines.AddRange(Imports());
            lines.Add(Duplicates());
            lines.AddRange(PlatformPackage());
            lines.Add(PerfStatsWindow());
            lines.Add(AtlasState());
            return lines;
        }

        static List<string> Shadows()
        {
            var lines = new List<string>();
            var scene = SceneManager.GetActiveScene();
            var light = scene.GetRootGameObjects().Where(g => g.name == ApplyPerformance13.LightName).Select(g => g.GetComponent<Light>()).FirstOrDefault(l => l != null);
            lines.Add(Line(light != null && light.shadows == LightShadows.None, ApplyPerformance13.LightName + " 的阴影为 None（" + (light == null ? "找不到" : light.shadows.ToString()) + "）"));

            var casting = ApplyPerformance13.CastingRenderers(scene).Select(r => TourLandmarkRules.PathOf(r.transform) + "（" + r.shadowCastingMode + "）").ToList();
            int all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).Count();
            lines.Add(Line(casting.Count == 0, "场景里 " + all + " 个渲染器（含停用对象）除受保护对象和 Vuforia 预览外都不投射阴影", casting));
            var prefabs = ApplyPerformance13.PrefabsCasting();
            lines.Add(Line(prefabs.Count == 0, "Assets/Tour 下的预制体都不投射阴影", prefabs));
            return lines;
        }

        static List<string> Imports()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            foreach (string path in ApplyPerformance13.NarrationClips)
            {
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) { problems.Add("找不到 " + path); continue; }
                var s = importer.defaultSampleSettings;
                if (s.loadType != ApplyPerformance13.NarrationLoadType || s.compressionFormat != AudioCompressionFormat.Vorbis)
                    problems.Add(path + "=" + s.loadType + " / " + s.compressionFormat);
                if (s.quality < 0.999f) problems.Add(path + " 质量 " + s.quality + "（任务 13 不降音质）");
                if (importer.ContainsSampleSettingsOverride("Android")) problems.Add(path + " 有 Android 单独设置");
            }
            lines.Add(Line(problems.Count == 0, "讲解音频 " + ApplyPerformance13.NarrationClips.Length + " 段：Vorbis + " + ApplyPerformance13.NarrationLoadType + "、质量 100%", problems));

            problems = new List<string>();
            int photos = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/Gallery" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                photos++;
                if (importer.maxTextureSize != ApplyMediaPanel.MaxPhotoSize) problems.Add(path + " 最大 " + importer.maxTextureSize);
                var android = importer.GetPlatformTextureSettings("Android");
                if (android.overridden && android.maxTextureSize < ApplyMediaPanel.MaxPhotoSize) problems.Add(path + " Android 最大 " + android.maxTextureSize);
            }
            lines.Add(Line(problems.Count == 0 && photos > 0, "图册照片 " + photos + " 张最大 " + ApplyMediaPanel.MaxPhotoSize + "（原分辨率保留）", problems));

            problems = new List<string>();
            foreach (var path in new[] { "Assets/TextMesh Pro/Fonts/Full.asset", ApplyTourTheme.TitleFontPath })
            {
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                if (font == null || font.atlasTexture == null) { problems.Add("找不到 " + path); continue; }
                if (font.atlasTexture.format != TextureFormat.Alpha8) problems.Add(path + " 图集格式 " + font.atlasTexture.format);
                if (AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(font.atlasTexture)) is TextureImporter) problems.Add(path + " 的图集是导入贴图（会受纹理压缩设置影响）");
            }
            lines.Add(Line(problems.Count == 0, "TMP 字体图集（Full、标题宋体）是字体资源里的 Alpha8 子贴图，不受 Android 纹理压缩影响", problems));
            return lines;
        }

        static string Duplicates()
        {
            var problems = new List<string>();
            var all = SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            foreach (string path in ApplyPerformance13.DuplicateTargets)
                if (all.Any(t => TourLandmarkRules.PathOf(t) == path)) problems.Add(path + " 还在场景里");
            var images = all.Select(t => t.GetComponent<ImageTargetBehaviour>()).Where(b => b != null).ToList();
            var inactive = images.Where(b => !b.gameObject.activeInHierarchy).Select(b => TourLandmarkRules.PathOf(b.transform) + "（" + b.TargetName + "）").ToList();
            problems.AddRange(inactive.Select(p => "停用的 ImageTarget：" + p));
            return Line(problems.Count == 0, "7 个停用的重复目标已删除（用户 2026-10-09 确认），场景里 " + images.Count + " 个 ImageTarget 全部启用", problems);
        }

        static List<string> PlatformPackage()
        {
            var lines = new List<string>();
            var asset = PlatformChangeSet.Load();
            var problems = new List<string>();
            if (asset == null) problems.Add("没有 " + PlatformChangeSet.AssetPath);
            else
            {
                // 任务 D1（2026-10-10）：开关按守护基线（platformPackageExpected）核对；打开时画质档等由 GuardLines13Current 按"打开"核对。
                bool expected = TourGuardrails.PlatformPackageExpected();
                if (asset.packageEnabled != expected) problems.Add("开关是" + (asset.packageEnabled ? "打开" : "关闭") + "的（守护基线要求" + (expected ? "打开" : "关闭") + "）");
                if (!asset.packageEnabled && (!string.IsNullOrEmpty(asset.savedAndroidTextureFormat) || !string.IsNullOrEmpty(asset.savedAndroidDefaultQuality))) problems.Add("关闭状态下还记着启用前的画质 / 纹理压缩");
            }
            if (!Application.isPlaying)
                foreach (var l in PlatformChangeSet.GuardLines13Current()) if (!l.StartsWith("PASS")) problems.Add(l);
            lines.Add(Line(problems.Count == 0, (PlatformChangeSet.IsEnabled ? "平台改动包②打开（任务 D1 起正式启用）：画质档、Android 纹理压缩、MRTK 配置只差改动包列出的项"
                : "平台改动包②关闭：画质档、Android 纹理压缩、场景里的 MRTK 配置与任务 13 开工时的基线一致") + (Application.isPlaying ? "（Play Mode 下只查开关，设置由 E2 查）" : ""), problems));

            // 守护规则（纯函数）
            problems = new List<string>();
            var baseNames = PlatformChangeSet.BaselineQualityNames;
            var withPico = baseNames.Concat(new[] { PlatformChangeSet.QualityName }).ToArray();
            string original = PlatformChangeSet.MrtkConfigOriginal, copy = PlatformChangeSet.MrtkConfigCopy;
            Func<string[], string, string, string, bool, bool> pass = (names, def, tex, mrtk, on) => PlatformChangeSet.GuardLines13(names, def, tex, mrtk, on).All(l => l.StartsWith("PASS"));
            if (!pass(baseNames, "", "Unknown", original, false)) problems.Add("关闭 + 基线 应通过");
            if (pass(withPico, "", "Unknown", original, false)) problems.Add("关闭 + 多了 PICO 档 应失败");
            if (pass(baseNames, "Ultra", "Unknown", original, false)) problems.Add("关闭 + Android 有默认档 应失败");
            if (pass(baseNames, "", "ASTC", original, false)) problems.Add("关闭 + ASTC 应失败");
            if (pass(baseNames, "", "Unknown", copy, false)) problems.Add("关闭 + 场景用 MRTK 副本 应失败");
            if (!pass(withPico, "PICO", "ASTC", original, true)) problems.Add("打开 + PICO 默认 + ASTC 应通过");
            if (pass(baseNames, "", "ASTC", original, true)) problems.Add("打开 + 没有 PICO 档 应失败");
            if (pass(withPico, "", "ASTC", original, true)) problems.Add("打开 + PICO 不是默认档 应失败");
            if (pass(withPico, "PICO", "Unknown", original, true)) problems.Add("打开 + 纹理压缩没改 应失败");
            if (pass(withPico, "PICO", "ETC2", original, true)) problems.Add("打开 + ETC2 应失败");
            if (pass(withPico, "PICO", "ASTC", copy, true)) problems.Add("打开 + 场景文件被改成 MRTK 副本 应失败");
            if (pass(withPico.Reverse().ToArray(), "PICO", "ASTC", original, true)) problems.Add("打开 + 原有各档顺序变了 应失败");
            lines.Add(Line(problems.Count == 0, "守护规则：关闭时与基线一致，打开时只允许 PICO 档 + ASTC，场景里的 MRTK 配置始终是原文件（12 种组合）", problems));

            // MRTK 输入配置副本
            problems = PlatformChangeSet.MrtkCopyProblems();
            var sample = new List<string> { "  dataProviderConfigurations:", "  - componentType:", "      reference: A.WindowsMixedRealityDeviceManager,", "    priority: 0",
                "  - componentType:", "      reference: Microsoft.MixedReality.Toolkit.Input.UnityInput.UnityJoystickManager,", "        Microsoft.MixedReality.Toolkit", "    runtimePlatform: -1",
                "  - componentType:", "      reference: B.UnityTouchDeviceManager", "  focusProviderType:" };
            var stripped = PlatformChangeSet.WithoutProvider(sample, PlatformChangeSet.RemovedProvider);
            if (stripped.Count != sample.Count - 4 || stripped.Any(l => l.Contains(PlatformChangeSet.RemovedProvider)) || !stripped.Contains("      reference: B.UnityTouchDeviceManager") || stripped.Last() != "  focusProviderType:")
                problems.Add("WithoutProvider 去掉的行不对：" + string.Join(" | ", stripped));
            lines.Add(Line(problems.Count == 0, "MRTK 输入配置副本（" + PlatformChangeSet.MrtkCopyFolder + "）：只去掉 " + PlatformChangeSet.RemovedProvider + "，顶层配置副本只换输入配置，原文件不动", problems));
            return lines;
        }

        static string PerfStatsWindow()
        {
            var problems = new List<string>();
            var w = PerfStats.Window(300, 5f, 0.05f);
            if (Mathf.Abs(w.x - 60f) > 1e-3f) problems.Add("平均帧率 " + w.x + "（应 60）");
            if (Mathf.Abs(w.y - 20f) > 1e-3f) problems.Add("最低帧率 " + w.y + "（应按最长一帧 50 ms 算成 20）");
            if (Mathf.Abs(w.z - 16.6667f) > 1e-3f) problems.Add("平均帧耗时 " + w.z + "（应 16.67 ms）");
            if (PerfStats.Window(0, 0f, 0f) != Vector3.zero) problems.Add("没有帧时应全为 0");
            return Line(problems.Count == 0, "PerfStats 窗口统计：min 按最长一帧计算（原来按最短一帧，报出的是最高帧率）", problems);
        }

        static string AtlasState()
        {
            bool atlas = AssetDatabase.FindAssets("TourUI", new[] { "Assets/Tour/UI" }).Select(AssetDatabase.GUIDToAssetPath).Any(p => p.Contains(".spriteatlas"));
            return "INFO 任务13 界面图集：未启用（Sprite Packer=" + EditorSettings.spritePackerMode + "，TourUI 图集" + (atlas ? "存在" : "不存在")
                + "）。V1 图集在本项目里打包必崩溃，V2 可用但会改写 MRTK 的 NonNativeKeyboardSprites.spriteatlas（受保护），等用户决定（开发日志任务 13 记录）";
        }

        // ---------------------------------------------------------------- Play Mode

        static readonly Regex PerfPattern = new Regex(@"E3d performance（(?<state>[^）]+)）batches=(?<batches>\d+) setPassCalls=\d+ triangles=(?<tris>\d+) skinned=(?<skinned>\d+) activeSkinned=(?<active>\d+) skinnedObjects=(?<objects>\d+)");

        static IEnumerator Run(List<string> report)
        {
            report.AddRange(StaticChecks());
            yield return TourEditorRegression.Frames(1);

            // 运行时所有渲染器（含 Play Mode 里生成的）：MRTK 自己生成的光标（受保护的 MixedRealityPlayspace 下）除外，都不投射阴影。
            var casting = UnityEngine.Object.FindObjectsOfType<Renderer>(true)
                .Where(r => r.shadowCastingMode != ShadowCastingMode.Off && !ApplyPerformance13.IsExempt(r.transform))
                .Select(r => TourLandmarkRules.PathOf(r.transform)).ToList();
            report.Add(Line(casting.Count == 0, "Play Mode 里没有投射阴影的渲染器（受保护对象和 Vuforia 预览除外）", casting));

            foreach (var baseline in new[] { Idle, DoorQuiz })
            {
                var match = report.Select(l => PerfPattern.Match(l)).FirstOrDefault(m => m.Success && m.Groups["state"].Value == baseline.State);
                if (match == null) { report.Add(Line(false, "找不到 E3d（" + baseline.State + "）的性能快照")); continue; }
                var problems = new List<string>();
                Action<string, string, int> check = (name, group, limit) =>
                {
                    int value = int.Parse(match.Groups[group].Value);
                    if (value > limit) problems.Add(name + " " + value + " > 新基线 " + limit);
                };
                check("batches", "batches", baseline.Batches);
                check("triangles", "tris", baseline.Triangles);
                check("skinned", "skinned", baseline.Skinned);
                check("activeSkinned", "active", baseline.ActiveSkinned);
                check("skinnedObjects", "objects", baseline.SkinnedObjects);
                report.Add(Line(problems.Count == 0, "E3d（" + baseline.State + "）batches " + match.Groups["batches"].Value + " / 三角形 " + match.Groups["tris"].Value
                    + " / 蒙皮 " + match.Groups["skinned"].Value + "·" + match.Groups["active"].Value + "·" + match.Groups["objects"].Value
                    + " 不超过任务 13 的新基线（" + baseline.Batches + " / " + baseline.Triangles + " / " + baseline.Skinned + "·" + baseline.ActiveSkinned + "·" + baseline.SkinnedObjects + "）", problems));
            }
        }
    }
}
#endif

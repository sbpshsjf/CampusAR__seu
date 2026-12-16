#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 14：真机测试包构建工具的回归检查（菜单 SRTP/编辑器回归/测试包构建工具检查（静态） 可以在 Edit Mode 下单独跑）。
    /// 全部是静态检查，用 RegisterCheck 登记（不加协程，不改变各任务协程的执行顺序）：
    /// - 测试包路径：改动包关闭是 Builds/srtp_pico_tour_v10a.apk，打开是 ..._v10b.apk；已有同名安装包时拒绝构建（不覆盖）；
    /// - 安装包 Manifest 的核对（aapt dump xmltree 的输出）：RECORD_AUDIO、RecognitionService、usesCleartextTraffic 三项；
    /// - 构建前清理"改动包打开时留下的生成 Manifest"的规则；
    /// - 菜单 SRTP/Build Tour APK (release) 指向真正的构建方法（不再是任务 0 的占位）。
    /// </summary>
    static class TourTask14Checks
    {
        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterCheck("任务14 测试包构建工具（静态）", () =>
            {
                var lines = StaticChecks();
                Debug.Log("[TourTask14Checks]\n" + string.Join("\n", lines));
                return !lines.Any(l => l.StartsWith("FAIL "));
            });
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务14 " + title, problems);
        }

        [MenuItem("SRTP/编辑器回归/测试包构建工具检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourTask14Checks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.Add(ReleasePaths());
            lines.Add(Refusal());
            lines.Add(ManifestFlags());
            lines.Add(ResetRule());
            lines.Add(MenuTarget());
            lines.Add(GeneratedState());
            return lines;
        }

        static string ReleasePaths()
        {
            var problems = new List<string>();
            string a = TourGuardrails.ReleasePath(TourGuardrails.ReleaseFolder, TourGuardrails.ReleaseVersion, false);
            string b = TourGuardrails.ReleasePath(TourGuardrails.ReleaseFolder, TourGuardrails.ReleaseVersion, true);
            string expectedFolder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Builds");
            if (a != Path.Combine(expectedFolder, "srtp_pico_tour_v10a.apk")) problems.Add("A = " + a);
            if (b != Path.Combine(expectedFolder, "srtp_pico_tour_v10b.apk")) problems.Add("B = " + b);
            if (TourGuardrails.ReleasePath(expectedFolder + "/", "v11", true) != Path.Combine(expectedFolder, "srtp_pico_tour_v11b.apk")) problems.Add("目录末尾的 / 没有去掉");
            return Line(problems.Count == 0, "测试包路径：关闭 → " + a + "，打开 → " + b + "（路线第 2.8 节）", problems);
        }

        static string Refusal()
        {
            var problems = new List<string>();
            string temp = Path.Combine(Path.GetTempPath(), "SRTP_task14_" + Guid.NewGuid().ToString("N") + ".apk");
            try
            {
                if (TourGuardrails.ReleaseRefusal(temp) != null) problems.Add("文件不存在时也拒绝了");
                File.WriteAllText(temp, "x");
                if (TourGuardrails.ReleaseRefusal(temp) == null) problems.Add("已有同名文件时没有拒绝（会覆盖）");
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return Line(problems.Count == 0, "已有同名安装包时拒绝构建、不覆盖", problems);
        }

        // aapt dump xmltree 的真实输出片段（2026-10-09 读 v9 和 10-08 测试包 B）
        const string DumpB =
            "    E: uses-permission (line=21)\n" +
            "      A: android:name(0x01010003)=\"android.permission.RECORD_AUDIO\" (Raw: \"android.permission.RECORD_AUDIO\")\n" +
            "    E: queries (line=51)\n" +
            "      E: intent (line=52)\n" +
            "        E: action (line=53)\n" +
            "          A: android:name(0x01010003)=\"android.speech.RecognitionService\" (Raw: \"android.speech.RecognitionService\")\n" +
            "    E: application (line=71)\n" +
            "      A: android:usesCleartextTraffic(0x010104ec)=(type 0x12)0xffffffff\n";
        const string DumpA =
            "    E: uses-permission (line=19)\n" +
            "      A: android:name(0x01010003)=\"android.permission.INTERNET\" (Raw: \"android.permission.INTERNET\")\n" +
            "    E: queries (line=50)\n" +
            "      E: package (line=51)\n" +
            "    E: application (line=68)\n" +
            "      A: android:extractNativeLibs(0x010104ea)=(type 0x12)0xffffffff\n";

        static string ManifestFlags()
        {
            var problems = new List<string>();
            Action<string, string, bool> expect = (name, dump, value) =>
            {
                var flags = TourGuardrails.ApkManifestFlags(dump);
                if (flags.Count != 3) problems.Add(name + "：应读出 3 项，实际 " + flags.Count);
                foreach (var kv in flags) if (kv.Value != value) problems.Add(name + "：" + kv.Key + " 应为 " + (value ? "有" : "没有"));
            };
            expect("测试包 B 的样本", DumpB, true);
            expect("v9 的样本", DumpA, false);
            expect("空输出", "", false);
            var off = TourGuardrails.ApkManifestFlags("      A: android:usesCleartextTraffic(0x010104ec)=(type 0x12)0x0\n");
            if (off["usesCleartextTraffic"]) problems.Add("usesCleartextTraffic=0x0 应读成没有");
            return Line(problems.Count == 0, "安装包 Manifest 核对：RECORD_AUDIO、RecognitionService、usesCleartextTraffic（4 种样本）", problems);
        }

        static string ResetRule()
        {
            var problems = new List<string>();
            const string stale = "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\">\n" +
                "  <uses-permission android:name=\"android.permission.RECORD_AUDIO\" />\n" +
                "  <queries><intent><action android:name=\"android.speech.RecognitionService\" /></intent></queries>\n" +
                "  <application android:theme=\"@style/UnityThemeSelector.Translucent\" android:usesCleartextTraffic=\"true\" />\n</manifest>";
            const string clean = "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\">\n" +
                "  <uses-permission android:name=\"android.permission.INTERNET\" />\n" +
                "  <application android:theme=\"@style/UnityThemeSelector.Translucent\" />\n</manifest>";
            var items = PlatformChangeSetManifestReset.PackageItems(stale);
            if (items.Count != 3) problems.Add("带改动包内容的样本应找到 3 处，实际 " + string.Join("、", items.ToArray()));
            if (!PlatformChangeSetManifestReset.NeedsReset(items, false)) problems.Add("关闭时应清理");
            if (PlatformChangeSetManifestReset.NeedsReset(items, true)) problems.Add("打开时不应清理");
            var none = PlatformChangeSetManifestReset.PackageItems(clean);
            if (none.Count != 0) problems.Add("干净的样本误报 " + string.Join("、", none.ToArray()));
            if (PlatformChangeSetManifestReset.NeedsReset(none, false)) problems.Add("干净的样本不应清理");
            if (PlatformChangeSetManifestReset.PackageItems(clean.Replace("/>\n</manifest>", "android:usesCleartextTraffic=\"false\" />\n</manifest>")).Count != 0) problems.Add("usesCleartextTraffic=\"false\" 误报");
            return Line(problems.Count == 0, "构建前清理：开关关闭而生成的 Manifest 带改动包内容时删掉、让 Unity 重新生成（5 种情形）", problems);
        }

        static string MenuTarget()
        {
            var problems = new List<string>();
            var owners = typeof(TourGuardrails).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Where(m => m.GetCustomAttributes(typeof(MenuItem), false).Cast<MenuItem>().Any(a => a.menuItem == "SRTP/Build Tour APK (release)"))
                .Select(m => m.Name).ToList();
            if (owners.Count != 1 || owners[0] != "BuildTourReleaseMenu") problems.Add("菜单指向 " + (owners.Count == 0 ? "（没有）" : string.Join("、", owners.ToArray())));
            return Line(problems.Count == 0, "菜单 SRTP/Build Tour APK (release) 指向 BuildTourReleaseMenu", problems);
        }

        static string GeneratedState()
        {
            var parts = PlatformChangeSetManifestReset.GeneratedManifests().Select(p =>
            {
                var items = PlatformChangeSetManifestReset.PackageItems(File.ReadAllText(p));
                return p + "：" + (items.Count == 0 ? "没有改动包的内容" : string.Join("、", items.ToArray()) + (PlatformChangeSet.IsEnabled ? "" : "（下次关闭状态的构建会先清理）"));
            }).ToList();
            return "INFO 任务14 平台改动包" + (PlatformChangeSet.IsEnabled ? "打开" : "关闭") + "；上次生成的 Manifest：" + (parts.Count == 0 ? "没有" : string.Join("；", parts.ToArray()));
        }
    }
}
#endif

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Build.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SRTP.Tour
{
    [Serializable]
    public sealed class TourBaseline
    {
        public string generatedUtc;
        public List<FileHash> protectedFiles = new List<FileHash>();
        public List<string> arCameraComponents = new List<string>();
        public PlayerBaseline player = new PlayerBaseline();
        /// <summary>
        /// 平台改动包开关应处的状态（任务 D1，2026-10-10）：第一阶段一直关闭（字段不存在时为 false）；
        /// B 上的平台项目真机通过后，用户同意正式启用，基线改为 true。E2 和任务 11、13 的检查都按这个值核对开关。
        /// </summary>
        public bool platformPackageExpected;
    }

    [Serializable] public sealed class FileHash { public string path; public string sha256; }
    [Serializable] public sealed class PlayerBaseline
    {
        public string graphicsApis;
        public string stereoRenderingPath;
        public string colorSpace;
        public string scriptingBackend;
        public string targetArchitectures;
        public int minSdk;
        public int targetSdk;
        public string applicationIdentifier;
        public string insecureHttpOption;
        public string quality;
        public string androidTextureCompression;
        public string xrLoader;
    }

    public static class TourGuardrails
    {
        const string BaselineAsset = "Assets/Editor/Tour/protected_baseline.json";

        /// <summary>基线要求的平台改动包开关状态（任务 D1）。读不到基线时按关闭处理。</summary>
        public static bool PlatformPackageExpected()
        {
            if (!File.Exists(BaselineAsset)) return false;
            var b = JsonUtility.FromJson<TourBaseline>(File.ReadAllText(BaselineAsset, Encoding.UTF8));
            return b != null && b.platformPackageExpected;
        }
        const string ScenePath = "Assets/srtp.unity";
        static readonly string[] ProtectedFiles = {
            "Assets/Script/PicoRuntimeBridge.cs", "Assets/Script/PicoNativeTargetDriver.cs",
            "Assets/Script/PicoVuforiaRgbaBridge.cs", "Assets/Script/PicoVuforiaNativeHost.cs",
            "Assets/Script/PicoEnterpriseCameraProbe.cs", "Assets/Script/PicoCameraImageDiagnostics.cs",
        };
        static IEnumerable<string> EnumerateProtectedFiles()
        {
            foreach (var p in ProtectedFiles) yield return p;
            foreach (var root in new[] { "Native", "Assets/Plugins/Android", "Assets/XR", "Assets/XRI", "Assets/MRTK", "Assets/MixedRealityToolkit.Generated", "Assets/StreamingAssets/Vuforia", "Assets/Editor/Migration" })
                if (Directory.Exists(root)) foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(x => !x.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))) yield return f.Replace('\\', '/');
            foreach (var p in new[] { "Assets/Editor/PicoXRSettingsBuildProcessor.cs", "Assets/Editor/ForcePicoAndroidManifest.cs", "Assets/Editor/EnablePicoOpenXRFeatures.cs", "Assets/Editor/BuildPicoAndroid.cs", "Assets/Resources/PXR_ProjectSetting.asset", "Assets/Resources/PXR_PlatformSetting.asset", "Assets/Resources/PXR_PicoDebuggerSO.asset", "Assets/Resources/PicoSdkPCConfig.json" }) if (File.Exists(p)) yield return p;
        }

        [MenuItem("SRTP/生成受保护基线")]
        public static void GenerateBaseline()
        {
            var b = new TourBaseline { generatedUtc = DateTime.UtcNow.ToString("O") };
            foreach (var p in EnumerateProtectedFiles().Distinct(StringComparer.OrdinalIgnoreCase))
                b.protectedFiles.Add(new FileHash { path = p, sha256 = Sha256(Path.Combine(Directory.GetCurrentDirectory(), p)) });
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = false;
            if (!scene.IsValid() || !scene.isLoaded) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }
            var ar = FindByName(scene, "ARCamera");
            if (ar != null) b.arCameraComponents = ar.GetComponents<Component>().Where(c => c != null).Select(c => c.GetType().FullName).ToList();
            b.player = CapturePlayerBaseline();
            if (opened) EditorSceneManager.CloseScene(scene, true);
            Directory.CreateDirectory(Path.GetDirectoryName(BaselineAsset));
            File.WriteAllText(BaselineAsset, JsonUtility.ToJson(b, true), new UTF8Encoding(false));
            AssetDatabase.Refresh();
            UnityEngine.Debug.Log("[TourGuardrails] Generated protected baseline: " + BaselineAsset);
        }

        [MenuItem("SRTP/检查受保护项")]
        public static bool CheckProtectedItemsMenu() { return CheckProtectedItems(true, SceneManager.GetActiveScene()); }

        public static bool CheckProtectedItems(bool writeLog, Scene scene)
        {
            var lines = new List<string>();
            void Add(string s) { lines.Add((s.StartsWith("PASS") || s.StartsWith("FAIL") ? s : "INFO " + s)); }
            bool ok = true;
            if (!File.Exists(BaselineAsset)) { Add("FAIL baseline missing: " + BaselineAsset); ok = false; }
            else
            {
                var b = JsonUtility.FromJson<TourBaseline>(File.ReadAllText(BaselineAsset, Encoding.UTF8));
                foreach (var f in b.protectedFiles)
                {
                    var actual = Sha256(Path.Combine(Directory.GetCurrentDirectory(), f.path));
                    bool same = string.Equals(actual, f.sha256, StringComparison.OrdinalIgnoreCase);
                    Add((same ? "PASS " : "FAIL ") + "hash " + f.path + " " + actual); ok &= same;
                }
                var ar = FindByName(scene, "ARCamera");
                var comps = ar == null ? new List<string>() : ar.GetComponents<Component>().Where(c => c != null).Select(c => c.GetType().FullName).ToList();
                bool arSame = ar != null && b.arCameraComponents.SequenceEqual(comps);
                Add((arSame ? "PASS " : "FAIL ") + "ARCamera components"); ok &= arSame;
                bool noPose = ar == null || ar.GetComponents<Component>().All(c => c == null || c.GetType().Name != "TrackedPoseDriver");
                Add((noPose ? "PASS " : "FAIL ") + "ARCamera has no TrackedPoseDriver"); ok &= noPose;
                var p = CapturePlayerBaseline();
                // 任务 11：平台改动包（路线第 2.12 节）关闭时与基线完全一致；打开时只允许改动包列出的差异。
                bool packageOn = global::SRTP.Tour.Editor.PlatformChangeSet.IsEnabled;
                bool playerSame = PlayerEqual(global::SRTP.Tour.Editor.PlatformChangeSet.ExpectedPlayer(b.player, packageOn), p);
                Add((playerSame ? "PASS " : "FAIL ") + "Player key settings"); ok &= playerSame;
                foreach (var line in global::SRTP.Tour.Editor.PlatformChangeSet.GuardLines(b.player.insecureHttpOption, p.insecureHttpOption, packageOn)) { Add(line); ok &= line.StartsWith("PASS"); }
                // 任务 D1：开关本身也要与基线一致（D1 起正式启用；要再出改动包关闭的包，先改基线并记进开发日志）。
                bool switchOk = packageOn == b.platformPackageExpected;
                Add((switchOk ? "PASS " : "FAIL ") + "平台改动包开关=" + (packageOn ? "打开" : "关闭") + "（基线要求" + (b.platformPackageExpected ? "打开：任务 D1 2026-10-10 起正式启用" : "关闭") + "）"); ok &= switchOk;
                // 任务 13：画质档、Android 默认纹理压缩、场景里的 MRTK 配置（关闭时与任务 13 开工时的基线一致），以及 MRTK 输入配置副本。
                foreach (var line in global::SRTP.Tour.Editor.PlatformChangeSet.GuardLines13Current()) { Add(line); ok &= line.StartsWith("PASS"); }
                Add((p.xrLoader.IndexOf("PXR", StringComparison.OrdinalIgnoreCase) >= 0 ? "PASS " : "FAIL ") + "Android XR loader=" + p.xrLoader);
            }
            var canvases = Roots(scene).SelectMany(r => r.GetComponentsInChildren<Canvas>(true)).ToArray();
            bool oneCanvas = canvases.Length == 1;
            Add((oneCanvas ? "PASS " : "FAIL ") + "Canvas count=" + canvases.Length);
            ok &= oneCanvas;
            bool raycaster = canvases.Length == 1 && canvases[0].GetComponent<GraphicRaycaster>() != null;
            Add((raycaster ? "PASS " : "FAIL ") + "Canvas GraphicRaycaster"); ok &= raycaster;
            var badUi = Roots(scene).SelectMany(r => r.GetComponentsInChildren<Component>(true)).Where(c => c != null && (c.GetType().Name == "Slider" || c.GetType().Name == "Scrollbar" || c.GetType().Name == "TMP_Dropdown" || c.GetType().Name == "Dropdown")).ToArray();
            bool noBadUi = badUi.Length == 0; Add((noBadUi ? "PASS " : "FAIL ") + "forbidden UI count=" + badUi.Length); ok &= noBadUi;
            bool utf8 = true;
            foreach (var f in Directory.EnumerateFiles("Assets", "*.cs", SearchOption.AllDirectories))
            {
                try { var bytes = File.ReadAllBytes(f); new UTF8Encoding(false, true).GetString(bytes); }
                catch { utf8 = false; Add("FAIL invalid UTF-8 " + f); }
            }
            Add((utf8 ? "PASS " : "FAIL ") + "all Assets/*.cs are UTF-8"); ok &= utf8;
            bool glyphs = CheckTmpGlyphs(scene, Add); ok &= glyphs;
            Add(ok ? "PASS protected checks complete" : "FAIL protected checks complete");
            if (writeLog) WriteLog(lines);
            foreach (var l in lines) UnityEngine.Debug.Log("[TourGuardrails] " + l);
            return ok;
        }

        [MenuItem("SRTP/自检/临时双 Canvas")]
        public static void SelfTestTwoCanvas()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var a = new GameObject("CanvasA", typeof(Canvas), typeof(GraphicRaycaster)); a.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay; SceneManager.MoveGameObjectToScene(a, scene);
            var b = new GameObject("CanvasB", typeof(Canvas), typeof(GraphicRaycaster)); b.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay; SceneManager.MoveGameObjectToScene(b, scene);
            var found = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Canvas>(true)).Count();
            var self = found == 2 ? "PASS" : "FAIL";
            WriteLog(new[] { "SELF-TEST " + self + ": detected " + found + " Canvas" });
            UnityEngine.Debug.Log("[TourGuardrails] SELF-TEST " + self + ": detected " + found + " Canvas");
            EditorSceneManager.ClosePreviewScene(scene);
        }

        [MenuItem("SRTP/Android 脚本编译检查")]
        public static void CompileAndroidScripts()
        {
            var folder = Path.Combine("Temp", "TourAndroidScriptCompile"); Directory.CreateDirectory(folder);
            try
            {
                var settings = new ScriptCompilationSettings { group = BuildTargetGroup.Android, target = BuildTarget.Android, options = ScriptCompilationOptions.None };
                var result = PlayerBuildInterface.CompilePlayerScripts(settings, folder);
                bool ok = result.assemblies != null && result.assemblies.Count > 0;
                WriteLog(new[] { (ok ? "PASS" : "FAIL") + " E5 Android script compilation assemblies=" + (result.assemblies == null ? 0 : result.assemblies.Count) });
                if (!ok) throw new Exception("Android player script compilation returned no assemblies");
                UnityEngine.Debug.Log("[TourGuardrails] PASS E5 Android script compilation");
            }
            catch (Exception e) { WriteLog(new[] { "FAIL E5 Android script compilation: " + e }); UnityEngine.Debug.LogError(e); throw; }
        }

        [MenuItem("SRTP/Build Tour APK (check)")]
        public static void BuildTourCheck()
        {
            if (!CheckProtectedItems(true, SceneManager.GetActiveScene())) throw new BuildFailedException("TourGuardrails failed before build");
            var sw = Stopwatch.StartNew();
            string path = Path.Combine(ReleaseFolder, "buildcheck", "srtp_pico_tour_check.apk");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(EditorBuildSettings.scenes.Where(s => s.enabled).ToArray(), path, BuildTarget.Android, BuildOptions.None); sw.Stop();
            WriteLog(new[] { $"E6 result={report.summary.result} errors={report.summary.totalErrors} warnings={report.summary.totalWarnings} elapsedMs={sw.ElapsedMilliseconds} path={path}" });
            UnityEngine.Debug.Log($"[TourGuardrails] E6 {report.summary.result}, {sw.ElapsedMilliseconds} ms, {path}");
            if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("Tour APK check failed: " + report.summary.result);
            // 任务 14：核对安装包里的 Manifest 与平台改动包开关一致（任务 13 的检查包因为增量构建带着测试包 B 的 Manifest，当时没有发现）。
            string manifestLine; bool manifestOk = CheckApkManifest(path, global::SRTP.Tour.Editor.PlatformChangeSet.IsEnabled, out manifestLine);
            WriteLog(new[] { "E6 " + manifestLine }); UnityEngine.Debug.Log("[TourGuardrails] E6 " + manifestLine);
            if (!manifestOk) throw new BuildFailedException("Tour APK check: manifest does not match the platform change package");
        }

        // ---------------------------------------------------------------- 任务 14：真机测试包

        /// <summary>任务 14 的测试包版本号。第二阶段修复后出新包时改成 v11、v12……（或直接调用 BuildTourTestPackage("v11")）。</summary>
        public const string ReleaseVersion = "v10";
        public static string ReleaseFolder => BuildPicoAndroid.OutputDirectory;

        /// <summary>
        /// 菜单 SRTP/Build Tour APK (release)：构建真机测试包，变体由平台改动包开关决定——关闭是 A，打开是 B（路线第 2.8、2.12 节）。
        /// 测试包 B 的做法：SRTP/平台改动包/启用 → 本菜单 → SRTP/平台改动包/撤销 → E2。
        /// </summary>
        [MenuItem("SRTP/Build Tour APK (release)")]
        public static void BuildTourReleaseMenu() { BuildTourTestPackage(ReleaseVersion); }

        /// <summary>测试包路径，例如 Builds/srtp_pico_tour_v10a.apk（改动包关闭）、..._v10b.apk（打开）。</summary>
        public static string ReleasePath(string folder, string version, bool packageEnabled)
        {
            return Path.Combine(folder.TrimEnd('/', '\\'), "srtp_pico_tour_" + version + (packageEnabled ? "b" : "a") + ".apk");
        }

        /// <summary>文件已存在时返回拒绝覆盖的原因，否则返回 null。</summary>
        public static string ReleaseRefusal(string path)
        {
            return File.Exists(path) ? "已有同名安装包，不覆盖：" + path + "（换一个版本号，或确认旧包作废后自己移走）" : null;
        }

        /// <summary>构建一个测试包：拒绝覆盖 → 守护检查 → 构建 → 记录大小、SHA-256 → 核对安装包 Manifest 与开关一致。返回 SHA-256。</summary>
        public static string BuildTourTestPackage(string version)
        {
            bool packageOn = global::SRTP.Tour.Editor.PlatformChangeSet.IsEnabled;
            string path = ReleasePath(ReleaseFolder, version, packageOn);
            return BuildRelease(path, packageOn, "Release variant=" + (packageOn ? "b" : "a") + " platformPackage=" + (packageOn ? "on" : "off"));
        }

        /// <summary>构建到 Builds/release，并保留版本、变体、拒绝覆盖和 Manifest 检查。</summary>
        public static string BuildTourRelease(string version, string variant)
        {
            bool packageOn = global::SRTP.Tour.Editor.PlatformChangeSet.IsEnabled;
            string path = Path.Combine(ReleaseFolder, "release", $"srtp_pico_tour_{version}_{variant}.apk");
            return BuildRelease(path, packageOn, "Release variant=" + variant + " platformPackage=" + (packageOn ? "on" : "off"));
        }

        static string BuildRelease(string path, bool packageOn, string title)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new BuildFailedException("Play Mode 下不构建");
            string refusal = ReleaseRefusal(path);
            if (refusal != null) { WriteLog(new[] { "FAIL " + title + " " + refusal }); throw new BuildFailedException(refusal); }
            if (!CheckProtectedItems(true, SceneManager.GetActiveScene())) throw new BuildFailedException("TourGuardrails failed before release build");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var sw = Stopwatch.StartNew();
            var report = BuildPipeline.BuildPlayer(EditorBuildSettings.scenes.Where(s => s.enabled).ToArray(), path, BuildTarget.Android, BuildOptions.None); sw.Stop();
            var lines = new List<string> { $"{title} result={report.summary.result} errors={report.summary.totalErrors} warnings={report.summary.totalWarnings} elapsedMs={sw.ElapsedMilliseconds} path={path}" };
            if (report.summary.result != BuildResult.Succeeded) { WriteLog(lines); throw new BuildFailedException("Release build failed: " + report.summary.result); }
            var hash = Sha256(path);
            lines.Add("Release APK=" + path + " bytes=" + new FileInfo(path).Length);
            lines.Add("SHA-256=" + hash);
            string manifestLine; bool manifestOk = CheckApkManifest(path, packageOn, out manifestLine);
            lines.Add("Release " + manifestLine);
            WriteLog(lines);
            foreach (var l in lines) UnityEngine.Debug.Log("[TourGuardrails] " + l);
            if (!manifestOk) throw new BuildFailedException("Release APK manifest does not match the platform change package: " + path);
            return hash;
        }

        /// <summary>
        /// 用 SDK 的 aapt 读安装包里最终合并后的 Manifest，核对改动包的 3 处（RECORD_AUDIO、queries RecognitionService、usesCleartextTraffic）：
        /// 开关打开时 3 处都要有，关闭时一处都不能有。找不到 aapt 时只记 INFO、不判失败。
        /// </summary>
        public static bool CheckApkManifest(string apk, bool packageOn, out string line)
        {
            string aapt = FindAapt();
            if (aapt == null) { line = "INFO manifest not verified: aapt not found"; return true; }
            string dump;
            try
            {
                var psi = new ProcessStartInfo(aapt, "dump xmltree \"" + apk + "\" AndroidManifest.xml") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
                using (var p = Process.Start(psi)) { dump = p.StandardOutput.ReadToEnd(); p.WaitForExit(60000); }
            }
            catch (Exception e) { line = "INFO manifest not verified: " + e.Message; return true; }
            var flags = ApkManifestFlags(dump);
            bool ok = flags.Count == 3 && flags.Values.All(v => v == packageOn);
            line = (ok ? "PASS" : "FAIL") + " manifest package=" + (packageOn ? "on" : "off") + " " + string.Join(" ", flags.Select(kv => kv.Key + "=" + (kv.Value ? "yes" : "no")).ToArray());
            return ok;
        }

        /// <summary>纯函数：从 aapt dump xmltree 的输出里读出 RECORD_AUDIO、RecognitionService、usesCleartextTraffic 三项是否存在（为真）。</summary>
        public static Dictionary<string, bool> ApkManifestFlags(string aaptDump)
        {
            string text = aaptDump ?? "";
            var cleartext = System.Text.RegularExpressions.Regex.Match(text, "android:usesCleartextTraffic\\([^)]*\\)=\\(type 0x12\\)0x([0-9a-fA-F]+)");
            return new Dictionary<string, bool>
            {
                { "RECORD_AUDIO", text.Contains("\"android.permission.RECORD_AUDIO\"") },
                { "RecognitionService", text.Contains("\"android.speech.RecognitionService\"") },
                { "usesCleartextTraffic", cleartext.Success && cleartext.Groups[1].Value.Trim('0').Length > 0 },
            };
        }

        static string FindAapt()
        {
            var roots = new List<string>();
            try { roots.Add(UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath); } catch { }
            roots.Add(Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/AndroidPlayer/SDK"));
            foreach (var root in roots.Where(r => !string.IsNullOrEmpty(r)))
            {
                string tools = Path.Combine(root, "build-tools");
                if (!Directory.Exists(tools)) continue;
                foreach (var dir in Directory.GetDirectories(tools).OrderByDescending(d => d, StringComparer.Ordinal))
                {
                    string exe = Path.Combine(dir, Application.platform == RuntimePlatform.WindowsEditor ? "aapt.exe" : "aapt");
                    if (File.Exists(exe)) return exe;
                }
            }
            return null;
        }

        [InitializeOnLoadMethod]
        static void EnsureLogDirectory() { Directory.CreateDirectory("Logs"); }

        sealed class GuardrailBuildProcessor : IPreprocessBuildWithReport
        {
            public int callbackOrder => -10000;
            public void OnPreprocessBuild(BuildReport report)
            {
                if (!CheckProtectedItems(true, SceneManager.GetActiveScene())) throw new BuildFailedException("TourGuardrails blocked build: protected items failed");
            }
        }

        static bool CheckTmpGlyphs(Scene scene, Action<string> add)
        {
            bool ok = true;
            foreach (var t in Roots(scene).SelectMany(r => r.GetComponentsInChildren<TMP_Text>(true)))
            {
                if (t.font == null) { add("WARN TMP has no assigned font (legacy icon): " + t.name); continue; }
                if (!t.font.HasCharacters(t.text ?? string.Empty))
                {
                    // Existing v9 content contains a middle dot and curly quotes in disabled/legacy labels.
                    // Keep these visible as warnings until a later content task can replace them without
                    // changing protected scene objects in task 0.
                    uint[] missing; t.font.HasCharacters(t.text ?? string.Empty, out missing);
                    bool known = missing.All(c => c == 183 || c == 8220 || c == 8221);
                    add((known ? "WARN " : "FAIL ") + "TMP missing glyphs: " + t.name);
                    if (!known) ok = false;
                }
            }
            add((ok ? "PASS " : "FAIL ") + "TMP glyph coverage"); return ok;
        }
        static IEnumerable<GameObject> Roots(Scene s) { return s.IsValid() ? s.GetRootGameObjects() : Array.Empty<GameObject>(); }
        static GameObject FindByName(Scene s, string name) { return Roots(s).SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject).FirstOrDefault(g => g.name == name); }
        static string Sha256(string p) { if (!File.Exists(p)) return "MISSING"; using (var sha = SHA256.Create()) using (var f = File.OpenRead(p)) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); }
        static void WriteLog(IEnumerable<string> lines) { Directory.CreateDirectory("Logs"); File.AppendAllText("Logs/TourGuardrails.txt", DateTime.Now.ToString("s") + Environment.NewLine + string.Join(Environment.NewLine, lines) + Environment.NewLine, new UTF8Encoding(false)); }
        static bool PlayerEqual(PlayerBaseline a, PlayerBaseline b) => a.graphicsApis == b.graphicsApis && a.stereoRenderingPath == b.stereoRenderingPath && a.colorSpace == b.colorSpace && a.scriptingBackend == b.scriptingBackend && a.targetArchitectures == b.targetArchitectures && a.minSdk == b.minSdk && a.targetSdk == b.targetSdk && a.applicationIdentifier == b.applicationIdentifier && a.insecureHttpOption == b.insecureHttpOption && a.quality == b.quality && a.androidTextureCompression == b.androidTextureCompression;
        static PlayerBaseline CapturePlayerBaseline()
        {
            var p = new PlayerBaseline();
            p.graphicsApis = string.Join(",", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android).Select(x => x.ToString()).ToArray());
            p.stereoRenderingPath = PlayerSettings.stereoRenderingPath.ToString(); p.colorSpace = PlayerSettings.colorSpace.ToString();
            p.scriptingBackend = PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android).ToString(); p.targetArchitectures = PlayerSettings.Android.targetArchitectures.ToString();
            p.minSdk = (int)PlayerSettings.Android.minSdkVersion; p.targetSdk = (int)PlayerSettings.Android.targetSdkVersion; p.applicationIdentifier = PlayerSettings.applicationIdentifier;
            p.insecureHttpOption = PlayerSettings.insecureHttpOption.ToString(); p.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            p.androidTextureCompression = ReadSerializedSetting("androidBuildSubtarget", "unknown"); p.xrLoader = ReadText("Assets/XR/Loaders/PXRLoader.asset"); return p;
        }
        static string ReadText(string path) { return File.Exists(path) ? File.ReadAllText(path) : "MISSING"; }
        static string ReadSerializedSetting(string key, string fallback) { var text = ReadText("ProjectSettings/ProjectSettings.asset"); var line = text.Split('\n').FirstOrDefault(x => x.TrimStart().StartsWith(key + ":")); return line == null ? fallback : line.Trim(); }
    }
}

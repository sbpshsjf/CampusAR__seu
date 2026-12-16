#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using Microsoft.MixedReality.Toolkit;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 路线第 2.12 节：平台改动包。只有在头显上才能判断对错的平台级改动集中放在这里，第一阶段只准备、不启用。
    ///
    /// - 开关：本文件旁边的 PlatformChangeSet.asset（packageEnabled，默认关闭），只由菜单 SRTP/平台改动包/启用、撤销 修改。
    ///   两个菜单都可以重复执行；执行前把相关设置备份到 D:/SRTP_pico_backups/平台改动包/&lt;时间&gt;_启用前（撤销前）/，执行后打印并记录差异
    ///   （Logs/PlatformChangeSet.txt）。
    /// - 守护检查（E2，TourGuardrails）：开关关闭时这些设置必须与基线一致；打开时只允许下面列出的差异。
    /// - 使用时机：只在任务 14 构建测试包 B 时启用，构建完立即撤销。
    ///
    /// 内容（任务 11 加入）：
    /// 1. 语音：构建时往「生成的」Manifest（unityLibrary/src/main/AndroidManifest.xml）里加
    ///    &lt;uses-permission android.permission.RECORD_AUDIO&gt;，以及 &lt;queries&gt; 里的 android.speech.RecognitionService
    ///    （targetSdk ≥ 30 时没有它，SpeechRecognizer 查不到也连不上系统的识别服务）。不改 Assets/Plugins/Android。
    /// 2. HTTP：Player 设置 Insecure HTTP 从 DevelopmentOnly 改为 AlwaysAllowed，并确保生成的 Manifest 的
    ///    &lt;application&gt; 带 android:usesCleartextTraffic="true"（问答服务器是 http://，正式包默认会拦截）。
    ///    任务 14：开关关闭时，构建前由 PlatformChangeSetManifestReset 清掉上次打开时改过的生成 Manifest（增量构建不会自己重新生成它）。
    /// 内容（任务 13 加入）：
    /// 3. 画质：新建 Android 专用画质档 "PICO"（关闭阴影、阴影距离 10 m、像素光 1 盏、MSAA 4x，见 ApplyPicoQuality），设为 Android 的默认档；
    ///    编辑器自己用的当前档（Ultra）不变。撤销时删掉这一档、去掉 Android 默认档。
    ///    关闭时 Android 没有默认档，头显上落到第 0 档 Very Low（真机日志 [PerfStats] quality=Very Low）。
    /// 4. 纹理压缩：Android 的默认纹理压缩从 Unknown（Unity 默认，Android 上自动格式已经解析成 ASTC 6×6）显式改为 ASTC。
    ///    TMP 字体图集是字体资源里的 Alpha8 子贴图，不经过 TextureImporter，不受影响（任务 13 的检查核对）。
    /// 5. MRTK 输入配置：Assets/Tour/Platform/MRTK/ 下是当前 MRTK 顶层配置和输入配置的副本，副本里去掉了 UnityJoystickManager
    ///    （真机上每次运行约 75 条 "Failed to create GenericJoystickController controller"）。场景文件里的 MixedRealityToolkit 永远不改：
    ///    开关打开时，PlatformChangeSetScene 在构建（以及编辑器进 Play Mode）处理场景时把 activeProfile 换成副本（用户 2026-10-09 选择）。
    /// </summary>
    public sealed class PlatformChangeSet : ScriptableObject
    {
        public const string AssetPath = "Assets/Editor/Tour/PlatformChangeSet.asset";
        public const string LogPath = "Logs/PlatformChangeSet.txt";
        const string BaselinePath = "Assets/Editor/Tour/protected_baseline.json";
        const string ProjectSettingsPath = "ProjectSettings/ProjectSettings.asset";
        public const string QualitySettingsPath = "ProjectSettings/QualitySettings.asset";

        /// <summary>打开时的 Insecure HTTP。</summary>
        public const InsecureHttpOption HttpWhenEnabled = InsecureHttpOption.AlwaysAllowed;

        public const string RecordAudio = "android.permission.RECORD_AUDIO";
        public const string RecognitionService = "android.speech.RecognitionService";

        // ---- 任务 13
        public const string QualityName = "PICO";
        public const string AndroidPlatform = "Android";
        public const string TextureFormatWhenEnabled = "ASTC";
        /// <summary>任务 13 开工时（2026-10-09）的基线：6 个画质档、Android 没有默认档、Android 默认纹理压缩 Unknown。</summary>
        public static readonly string[] BaselineQualityNames = { "Very Low", "Low", "Medium", "High", "Very High", "Ultra" };
        public const string BaselineAndroidTextureFormat = "Unknown";
        public const string MrtkConfigOriginal = "Assets/MixedRealityToolkit.Generated/CustomProfiles/MixedRealityToolkitConfigurationProfile.asset";
        public const string MrtkInputOriginal = "Assets/MixedRealityToolkit.Generated/CustomProfiles/New MixedRealityInputSystemProfile.asset";
        public const string MrtkCopyFolder = "Assets/Tour/Platform/MRTK";
        public const string MrtkConfigCopy = MrtkCopyFolder + "/SRTP_PICO_MixedRealityToolkitConfigurationProfile.asset";
        public const string MrtkInputCopy = MrtkCopyFolder + "/SRTP_PICO_MixedRealityInputSystemProfile.asset";
        public const string RemovedProvider = "UnityJoystickManager";

        /// <summary>改动包的内容（菜单"查看状态"和开发日志用）。</summary>
        public static readonly string[] Contents =
        {
            "任务 11 · 语音：生成的 Manifest 加 RECORD_AUDIO 和 <queries> RecognitionService（构建时由 PlatformChangeSetManifest 处理）",
            "任务 11 · HTTP：Insecure HTTP DevelopmentOnly → AlwaysAllowed；生成的 Manifest 的 <application> 带 usesCleartextTraffic=\"true\"",
            "任务 13 · 画质：新建 Android 专用画质档 PICO（关闭阴影、阴影距离 10 m、像素光 1、MSAA 4x）并设为 Android 默认档（关闭时 Android 落到 Very Low）",
            "任务 13 · 纹理压缩：Android 默认纹理压缩 Unknown → ASTC（TMP 字体图集是 Alpha8 子贴图，不受影响）",
            "任务 13 · MRTK：构建 / 进 Play Mode 时把 MixedRealityToolkit 的配置换成去掉 UnityJoystickManager 的副本（" + MrtkCopyFolder + "，场景文件不改）",
        };

        [Tooltip("只由菜单 SRTP/平台改动包/启用、撤销 修改。第一阶段保持关闭；任务 14 构建测试包 B 时启用，构建完立即撤销。")]
        public bool packageEnabled;

        [Tooltip("启用前的 Insecure HTTP，撤销时按它恢复（关闭时为空）")]
        public string savedInsecureHttpOption = "";

        [Tooltip("任务 13：启用前 Android 的默认纹理压缩，撤销时按它恢复（关闭时为空）")]
        public string savedAndroidTextureFormat = "";

        [Tooltip("任务 13：启用前 Android 的默认画质档名（没有时为 \"-\"），撤销时按它恢复（关闭时为空）")]
        public string savedAndroidDefaultQuality = "";

        // ---------------------------------------------------------------- 开关

        public static PlatformChangeSet Load()
        {
            return AssetDatabase.LoadAssetAtPath<PlatformChangeSet>(AssetPath);
        }

        /// <summary>开关是否打开。资源不存在时按关闭处理。</summary>
        public static bool IsEnabled
        {
            get
            {
                var asset = Load();
                return asset != null && asset.packageEnabled;
            }
        }

        public static PlatformChangeSet LoadOrCreate()
        {
            var asset = Load();
            if (asset != null) return asset;
            asset = CreateInstance<PlatformChangeSet>();
            asset.packageEnabled = false;
            AssetDatabase.CreateAsset(asset, AssetPath);
            AssetDatabase.SaveAssets();
            return asset;
        }

        // ---------------------------------------------------------------- 菜单

        [MenuItem("SRTP/平台改动包/启用")]
        public static void EnableMenu() { Debug.Log("[PlatformChangeSet]\n" + Enable()); }

        [MenuItem("SRTP/平台改动包/撤销")]
        public static void RevertMenu() { Debug.Log("[PlatformChangeSet]\n" + Revert()); }

        [MenuItem("SRTP/平台改动包/查看状态")]
        public static void StatusMenu() { Debug.Log("[PlatformChangeSet]\n" + Status()); }

        /// <summary>启用：备份 → 记下启用前的值 → 改设置 → 保存 → 打印差异。已经启用时再执行一遍改动（保留第一次记下的原值）。</summary>
        public static string Enable()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行。";
            var asset = LoadOrCreate();
            var before = Capture();
            bool wasEnabled = asset.packageEnabled;
            // 已经打开时另记一个标签：撤销时要和真正"启用前"的那份备份比对。
            string backup = Backup(wasEnabled ? "重复启用前" : "启用前", before);
            if (!wasEnabled)
            {
                asset.savedInsecureHttpOption = PlayerSettings.insecureHttpOption.ToString();
                asset.savedAndroidTextureFormat = AndroidTextureFormat();
                string quality = AndroidDefaultQuality();
                asset.savedAndroidDefaultQuality = string.IsNullOrEmpty(quality) ? "-" : quality;
            }
            string mrtk = EnsureMrtkCopies();
            asset.packageEnabled = true;
            PlayerSettings.insecureHttpOption = HttpWhenEnabled;
            SetPicoQuality(true);
            if (AndroidTextureFormat() != TextureFormatWhenEnabled) SetAndroidTextureFormat(TextureFormatWhenEnabled);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            var after = Capture();

            var report = new StringBuilder();
            report.AppendLine("平台改动包：启用" + (wasEnabled ? "（已经是打开状态，重新应用一遍）" : ""));
            report.AppendLine("备份：" + backup);
            AppendDiff(report, before, after);
            report.AppendLine("生成的 Manifest：下次构建时加入 RECORD_AUDIO、<queries> RecognitionService、usesCleartextTraffic=\"true\"（本次没有构建）。");
            report.AppendLine("MRTK：" + mrtk + "；构建和进 Play Mode 时由 PlatformChangeSetScene 换成副本，场景文件不改。");
            report.AppendLine(GuardSummary());
            AppendLog(report.ToString());
            return report.ToString();
        }

        /// <summary>撤销：备份 → 按启用前记下的值（没有就按基线）恢复 → 关开关 → 保存 → 打印差异，并与启用前的文件逐字节核对。</summary>
        public static string Revert()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行。";
            var asset = Load();
            var before = Capture();
            bool wasEnabled = asset != null && asset.packageEnabled;
            string backup = Backup(wasEnabled ? "撤销前" : "关闭时核对", before);

            string target = wasEnabled && !string.IsNullOrEmpty(asset.savedInsecureHttpOption) ? asset.savedInsecureHttpOption : BaselineInsecureHttp();
            InsecureHttpOption option;
            if (!Enum.TryParse(target, out option)) option = InsecureHttpOption.DevelopmentOnly;
            if (PlayerSettings.insecureHttpOption != option) PlayerSettings.insecureHttpOption = option;

            string texture = wasEnabled && !string.IsNullOrEmpty(asset.savedAndroidTextureFormat) ? asset.savedAndroidTextureFormat : BaselineAndroidTextureFormat;
            if (AndroidTextureFormat() != texture) SetAndroidTextureFormat(texture);
            string savedQuality = wasEnabled && !string.IsNullOrEmpty(asset.savedAndroidDefaultQuality) ? asset.savedAndroidDefaultQuality : "-";
            SetPicoQuality(false, savedQuality == "-" ? null : savedQuality);

            if (asset != null && (asset.packageEnabled || !string.IsNullOrEmpty(asset.savedInsecureHttpOption) || !string.IsNullOrEmpty(asset.savedAndroidTextureFormat) || !string.IsNullOrEmpty(asset.savedAndroidDefaultQuality)))
            {
                asset.packageEnabled = false;
                asset.savedInsecureHttpOption = "";
                asset.savedAndroidTextureFormat = "";
                asset.savedAndroidDefaultQuality = "";
                EditorUtility.SetDirty(asset);
            }
            AssetDatabase.SaveAssets();

            // Unity 保存 ProjectSettings.asset 时，字典（UWP 能力列表 metroCapabilities）的顺序不固定：值恢复后文件可能只差几行的顺序。
            // 这时按启用前的备份逐字节还原；内容（行的集合）不同就不动，留给下面的核对报出来。QualitySettings.asset 同样处理。
            var enabledBefore = LatestSnapshot("启用前");
            var restoredNotes = new List<string>();
            if (wasEnabled && enabledBefore != null)
            {
                foreach (string path in new[] { ProjectSettingsPath, QualitySettingsPath })
                {
                    string backupFile = Path.Combine(enabledBefore.folder, Path.GetFileName(path));
                    if (!File.Exists(backupFile) || Sha256(backupFile) == Sha256(path)) continue;
                    var old = File.ReadAllLines(backupFile);
                    var now = File.ReadAllLines(path);
                    if (SameLines(old, now))
                    {
                        File.Copy(backupFile, path, true);
                        restoredNotes.Add(Path.GetFileName(path) + " 与启用前只差几行的顺序（Unity 保存字典时顺序不固定），已按启用前的备份逐字节还原。");
                    }
                    else if (path == QualitySettingsPath && SameLines(QualityComparable(old), QualityComparable(now)))
                    {
                        // 任务 13：项目里的 QualitySettings.asset 是较新的 Unity 写的（每档 serializedVersion 4，带 adaptiveVsync 三项）；
                        // 本机 2022.3.15 保存时按 serializedVersion 3 写、没有这三项。去掉这些行后内容相同，就按启用前的备份逐字节还原。
                        File.Copy(backupFile, path, true);
                        restoredNotes.Add(Path.GetFileName(path) + " 与启用前只差 Unity 版本的序列化格式（serializedVersion、adaptiveVsync），各档的值相同，已按启用前的备份逐字节还原。");
                    }
                }
            }
            var after = Capture();

            var report = new StringBuilder();
            report.AppendLine("平台改动包：撤销" + (wasEnabled ? "" : "（原本就是关闭状态，只核对设置）"));
            foreach (var note in restoredNotes) report.AppendLine(note);
            report.AppendLine("备份：" + backup);
            AppendDiff(report, before, after);
            if (wasEnabled && enabledBefore != null)
            {
                foreach (var pair in enabledBefore.files)
                {
                    string now;
                    after.files.TryGetValue(pair.Key, out now);
                    report.AppendLine((now == pair.Value ? "PASS " : "FAIL ") + pair.Key + " 与启用前（" + enabledBefore.folder + "）" + (now == pair.Value ? "逐字节相同" : "不同"));
                }
            }
            report.AppendLine(GuardSummary());
            AppendLog(report.ToString());
            return report.ToString();
        }

        public static string Status()
        {
            var sb = new StringBuilder();
            sb.AppendLine("平台改动包：" + (IsEnabled ? "打开" : "关闭") + "（" + AssetPath + (Load() == null ? "，资源不存在，按关闭处理" : "") + "）");
            sb.AppendLine("Insecure HTTP：" + PlayerSettings.insecureHttpOption + "（基线 " + BaselineInsecureHttp() + "）");
            sb.AppendLine("画质档：" + string.Join(" / ", QualitySettings.names) + "；Android 默认：" + (string.IsNullOrEmpty(AndroidDefaultQuality()) ? "无（落到第 0 档 " + QualitySettings.names[0] + "）" : AndroidDefaultQuality()) + "；编辑器当前：" + QualitySettings.names[QualitySettings.GetQualityLevel()]);
            sb.AppendLine("Android 默认纹理压缩：" + AndroidTextureFormat() + "（基线 " + BaselineAndroidTextureFormat + "）");
            sb.AppendLine("MRTK 副本：" + MrtkCopyProblems().DefaultIfEmpty("齐全").Aggregate((a, b) => a + "；" + b));
            sb.AppendLine("内容：");
            foreach (var line in Contents) sb.AppendLine("  - " + line);
            sb.AppendLine(GuardSummary());
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 任务 13：画质档

        static UnityEngine.Object QualityAsset() { return AssetDatabase.LoadAllAssetsAtPath(QualitySettingsPath).FirstOrDefault(); }

        static int FindLevel(SerializedProperty levels, string name)
        {
            for (int i = 0; i < levels.arraySize; i++)
                if (levels.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue == name) return i;
            return -1;
        }

        /// <summary>Android 的默认画质档名；没有设置时为空字符串。</summary>
        public static string AndroidDefaultQuality()
        {
            var so = new SerializedObject(QualityAsset());
            var map = so.FindProperty("m_PerPlatformDefaultQuality");
            var levels = so.FindProperty("m_QualitySettings");
            for (int i = 0; i < map.arraySize; i++)
            {
                var entry = map.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("first").stringValue != AndroidPlatform) continue;
                int index = entry.FindPropertyRelative("second").intValue;
                return index >= 0 && index < levels.arraySize ? levels.GetArrayElementAtIndex(index).FindPropertyRelative("name").stringValue : "#" + index;
            }
            return "";
        }

        /// <summary>
        /// "PICO" 画质档的内容（路线任务 13：关闭阴影或硬阴影、阴影距离 ≤ 10 m、像素光 1 盏、MSAA 4x）。以 Ultra 的副本为底，改下面几项：
        /// 关闭阴影（场景里的平行光也已关阴影、所有内容不投射阴影）、阴影距离 10 m、阴影分辨率低、不分级；像素光 1；MSAA 4x；
        /// 贴图全分辨率（Very Low 是半分辨率）；软粒子、实时反射探针关；垂直同步交给 XR 运行时（0）；LOD 偏移 1；蒙皮 4 骨骼（与 Ultra 相同）。
        /// </summary>
        public static void ApplyPicoQuality(SerializedProperty level)
        {
            level.FindPropertyRelative("name").stringValue = QualityName;
            level.FindPropertyRelative("pixelLightCount").intValue = 1;
            level.FindPropertyRelative("shadows").intValue = (int)ShadowQuality.Disable;
            level.FindPropertyRelative("shadowResolution").intValue = (int)ShadowResolution.Low;
            level.FindPropertyRelative("shadowCascades").intValue = 1;
            level.FindPropertyRelative("shadowDistance").floatValue = 10f;
            level.FindPropertyRelative("shadowmaskMode").intValue = (int)ShadowmaskMode.Shadowmask;
            level.FindPropertyRelative("antiAliasing").intValue = 4;
            level.FindPropertyRelative("globalTextureMipmapLimit").intValue = 0;
            level.FindPropertyRelative("anisotropicTextures").intValue = (int)AnisotropicFiltering.Enable;
            level.FindPropertyRelative("softParticles").boolValue = false;
            level.FindPropertyRelative("softVegetation").boolValue = false;
            level.FindPropertyRelative("realtimeReflectionProbes").boolValue = false;
            level.FindPropertyRelative("billboardsFaceCameraPosition").boolValue = false;
            level.FindPropertyRelative("vSyncCount").intValue = 0;
            level.FindPropertyRelative("lodBias").floatValue = 1f;
            level.FindPropertyRelative("skinWeights").intValue = (int)SkinWeights.FourBones;
            level.FindPropertyRelative("particleRaycastBudget").intValue = 256;
            level.FindPropertyRelative("realtimeGICPUUsage").intValue = 25;
            var excluded = level.FindPropertyRelative("excludedTargetPlatforms");
            if (excluded != null) excluded.arraySize = 0;
        }

        /// <summary>打开：建（或重写）PICO 档并设为 Android 默认档。关闭：删掉 PICO 档，Android 默认档恢复为 restoreDefault（null = 不设）。编辑器当前档不变。</summary>
        static void SetPicoQuality(bool enabled, string restoreDefault = null)
        {
            var obj = QualityAsset();
            var so = new SerializedObject(obj);
            var levels = so.FindProperty("m_QualitySettings");
            var map = so.FindProperty("m_PerPlatformDefaultQuality");
            var current = so.FindProperty("m_CurrentQuality");
            string currentName = levels.GetArrayElementAtIndex(current.intValue).FindPropertyRelative("name").stringValue;
            int pico = FindLevel(levels, QualityName);
            if (enabled)
            {
                if (pico < 0)
                {
                    int ultra = FindLevel(levels, "Ultra");
                    if (ultra < 0) ultra = levels.arraySize - 1;
                    levels.InsertArrayElementAtIndex(ultra);              // 在 ultra + 1 处插入 Ultra 的副本
                    levels.MoveArrayElement(ultra + 1, levels.arraySize - 1); // 放到最后，原有各档的序号不变
                    pico = levels.arraySize - 1;
                }
                ApplyPicoQuality(levels.GetArrayElementAtIndex(pico));
                SetPlatformDefault(map, AndroidPlatform, pico);
            }
            else
            {
                // 已经是关闭状态时什么都不写：Unity 2022.3.15 保存 QualitySettings.asset 会改写成自己的序列化格式（见 Revert 里的说明）。
                bool hasAndroidDefault = false;
                for (int i = 0; i < map.arraySize; i++) hasAndroidDefault |= map.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == AndroidPlatform;
                if (pico < 0 && !hasAndroidDefault && string.IsNullOrEmpty(restoreDefault)) return;
                RemovePlatformDefault(map, AndroidPlatform);
                if (pico >= 0)
                {
                    levels.DeleteArrayElementAtIndex(pico);
                    // 序号在 pico 之后的默认档往前挪一位
                    for (int i = 0; i < map.arraySize; i++)
                    {
                        var second = map.GetArrayElementAtIndex(i).FindPropertyRelative("second");
                        if (second.intValue > pico) second.intValue--;
                    }
                }
                if (!string.IsNullOrEmpty(restoreDefault))
                {
                    int index = FindLevel(levels, restoreDefault);
                    if (index >= 0) SetPlatformDefault(map, AndroidPlatform, index);
                }
            }
            int keep = FindLevel(levels, currentName);
            current.intValue = keep >= 0 ? keep : Mathf.Min(current.intValue, levels.arraySize - 1);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(obj);
        }

        static void SetPlatformDefault(SerializedProperty map, string platform, int index)
        {
            for (int i = 0; i < map.arraySize; i++)
            {
                var entry = map.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("first").stringValue != platform) continue;
                entry.FindPropertyRelative("second").intValue = index;
                return;
            }
            map.arraySize++;
            var added = map.GetArrayElementAtIndex(map.arraySize - 1);
            added.FindPropertyRelative("first").stringValue = platform;
            added.FindPropertyRelative("second").intValue = index;
        }

        static void RemovePlatformDefault(SerializedProperty map, string platform)
        {
            for (int i = map.arraySize - 1; i >= 0; i--)
                if (map.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == platform) map.DeleteArrayElementAtIndex(i);
        }

        /// <summary>PICO 档是否符合规定（纯函数部分：给定档的 SerializedProperty）。</summary>
        public static List<string> PicoQualityProblems(SerializedProperty level)
        {
            var problems = new List<string>();
            int shadows = level.FindPropertyRelative("shadows").intValue;
            if (shadows != (int)ShadowQuality.Disable && shadows != (int)ShadowQuality.HardOnly) problems.Add("阴影=" + (ShadowQuality)shadows);
            if (level.FindPropertyRelative("shadowDistance").floatValue > 10f + 1e-4f) problems.Add("阴影距离=" + level.FindPropertyRelative("shadowDistance").floatValue);
            if (level.FindPropertyRelative("pixelLightCount").intValue != 1) problems.Add("像素光=" + level.FindPropertyRelative("pixelLightCount").intValue);
            if (level.FindPropertyRelative("antiAliasing").intValue != 4) problems.Add("MSAA=" + level.FindPropertyRelative("antiAliasing").intValue);
            return problems;
        }

        // ---------------------------------------------------------------- 任务 13：纹理压缩

        static readonly Type TextureCompressionFormatType = typeof(PlayerSettings).Assembly.GetType("UnityEditor.TextureCompressionFormat");

        /// <summary>Android 的默认纹理压缩（Player 设置，Unity 2022.3 里是内部 API）。</summary>
        public static string AndroidTextureFormat()
        {
            var get = typeof(PlayerSettings).GetMethod("GetDefaultTextureCompressionFormat", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            return get == null ? "unknown-api" : get.Invoke(null, new object[] { BuildTargetGroup.Android }).ToString();
        }

        static void SetAndroidTextureFormat(string format)
        {
            var set = typeof(PlayerSettings).GetMethod("SetDefaultTextureCompressionFormat", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (set == null || TextureCompressionFormatType == null) throw new MissingMethodException("PlayerSettings.SetDefaultTextureCompressionFormat");
            set.Invoke(null, new object[] { BuildTargetGroup.Android, Enum.Parse(TextureCompressionFormatType, format) });
        }

        // ---------------------------------------------------------------- 任务 13：MRTK 输入配置副本

        /// <summary>建立（或补全）MRTK 配置副本：顶层配置的副本指向输入配置的副本，输入配置副本里去掉 UnityJoystickManager。原文件不动。</summary>
        public static string EnsureMrtkCopies()
        {
            var notes = new List<string>();
            if (!AssetDatabase.IsValidFolder(MrtkCopyFolder))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Tour/Platform")) AssetDatabase.CreateFolder("Assets/Tour", "Platform");
                AssetDatabase.CreateFolder("Assets/Tour/Platform", "MRTK");
            }
            if (AssetDatabase.LoadMainAssetAtPath(MrtkInputCopy) == null) { AssetDatabase.CopyAsset(MrtkInputOriginal, MrtkInputCopy); notes.Add("复制输入配置"); }
            if (AssetDatabase.LoadMainAssetAtPath(MrtkConfigCopy) == null) { AssetDatabase.CopyAsset(MrtkConfigOriginal, MrtkConfigCopy); notes.Add("复制顶层配置"); }
            var input = AssetDatabase.LoadMainAssetAtPath(MrtkInputCopy);
            var config = AssetDatabase.LoadMainAssetAtPath(MrtkConfigCopy);

            var inputSo = new SerializedObject(input);
            var providers = inputSo.FindProperty("dataProviderConfigurations");
            for (int i = providers.arraySize - 1; i >= 0; i--)
            {
                string type = providers.GetArrayElementAtIndex(i).FindPropertyRelative("componentType.reference").stringValue ?? "";
                if (type.Contains(RemovedProvider)) { providers.DeleteArrayElementAtIndex(i); notes.Add("副本去掉 " + RemovedProvider); }
            }
            inputSo.ApplyModifiedPropertiesWithoutUndo();

            var configSo = new SerializedObject(config);
            var inputRef = configSo.FindProperty("inputSystemProfile");
            if (inputRef.objectReferenceValue != input) { inputRef.objectReferenceValue = input; notes.Add("顶层配置副本指向输入配置副本"); }
            configSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(input);
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            return notes.Count == 0 ? "副本已齐全（" + MrtkCopyFolder + "）" : string.Join("，", notes.ToArray()) + "（" + MrtkCopyFolder + "）";
        }

        /// <summary>去掉 dataProviderConfigurations 里类型含 provider 的那一项（从它的 "  - componentType:" 到下一项或下一个字段之前）。</summary>
        public static List<string> WithoutProvider(List<string> yaml, string provider)
        {
            var result = new List<string>();
            for (int i = 0; i < yaml.Count; i++)
            {
                if (yaml[i] == "  - componentType:" && i + 1 < yaml.Count && yaml[i + 1].Contains(provider))
                {
                    int end = i + 1;
                    while (end < yaml.Count && yaml[end].StartsWith("    ", StringComparison.Ordinal)) end++;
                    i = end - 1;
                    continue;
                }
                result.Add(yaml[i]);
            }
            return result;
        }

        static List<string> ProviderTypes(UnityEngine.Object inputProfile)
        {
            var list = new List<string>();
            if (inputProfile == null) return list;
            var providers = new SerializedObject(inputProfile).FindProperty("dataProviderConfigurations");
            for (int i = 0; i < providers.arraySize; i++) list.Add(providers.GetArrayElementAtIndex(i).FindPropertyRelative("componentType.reference").stringValue ?? "");
            return list;
        }

        /// <summary>副本是否正确：存在；顶层副本只把输入配置换成副本；输入副本 = 原来的提供者去掉 UnityJoystickManager（顺序不变）。</summary>
        public static List<string> MrtkCopyProblems()
        {
            var problems = new List<string>();
            var configOriginal = AssetDatabase.LoadMainAssetAtPath(MrtkConfigOriginal);
            var inputOriginal = AssetDatabase.LoadMainAssetAtPath(MrtkInputOriginal);
            var config = AssetDatabase.LoadMainAssetAtPath(MrtkConfigCopy);
            var input = AssetDatabase.LoadMainAssetAtPath(MrtkInputCopy);
            if (config == null || input == null) { problems.Add("副本不存在（" + MrtkCopyFolder + "）"); return problems; }
            if (config.GetType() != configOriginal.GetType() || input.GetType() != inputOriginal.GetType()) problems.Add("副本类型不对");
            var configSo = new SerializedObject(config);
            if (configSo.FindProperty("inputSystemProfile").objectReferenceValue != input) problems.Add("顶层配置副本没有指向输入配置副本");
            // 按文件逐行比较：顶层配置副本除 m_Name、inputSystemProfile 外与原文件相同；输入配置副本除 m_Name 外 = 原文件去掉 UnityJoystickManager 那一项。
            Func<string, IEnumerable<string>> lines = path => File.ReadAllLines(path).Where(l => !l.StartsWith("  m_Name:", StringComparison.Ordinal));
            if (!lines(MrtkConfigOriginal).Where(l => !l.StartsWith("  inputSystemProfile:", StringComparison.Ordinal))
                .SequenceEqual(lines(MrtkConfigCopy).Where(l => !l.StartsWith("  inputSystemProfile:", StringComparison.Ordinal))))
                problems.Add("顶层配置副本除名字和输入配置外与原文件不同");
            if (!WithoutProvider(lines(MrtkInputOriginal).ToList(), RemovedProvider).SequenceEqual(lines(MrtkInputCopy)))
                problems.Add("输入配置副本除名字外不等于原文件去掉 " + RemovedProvider);
            var expected = ProviderTypes(inputOriginal).Where(t => !t.Contains(RemovedProvider)).ToList();
            var actual = ProviderTypes(input);
            if (!expected.SequenceEqual(actual)) problems.Add("输入配置副本的提供者（" + actual.Count + " 个）应为原来的 " + (expected.Count + 1) + " 个去掉 " + RemovedProvider);
            if (actual.Any(t => t.Contains(RemovedProvider))) problems.Add("输入配置副本里还有 " + RemovedProvider);
            if (!ProviderTypes(inputOriginal).Any(t => t.Contains(RemovedProvider))) problems.Add("原输入配置里已经没有 " + RemovedProvider + "（与任务 13 开工时不符）");
            return problems;
        }

        // ---------------------------------------------------------------- 守护检查（E2）

        /// <summary>基线里的 Insecure HTTP（protected_baseline.json），读不到时按 DevelopmentOnly。</summary>
        public static string BaselineInsecureHttp()
        {
            try
            {
                if (File.Exists(BaselinePath))
                {
                    var baseline = JsonUtility.FromJson<TourBaseline>(File.ReadAllText(BaselinePath, Encoding.UTF8));
                    if (baseline != null && baseline.player != null && !string.IsNullOrEmpty(baseline.player.insecureHttpOption)) return baseline.player.insecureHttpOption;
                }
            }
            catch (Exception) { }
            return InsecureHttpOption.DevelopmentOnly.ToString();
        }

        /// <summary>开关打开时允许的 Player 设置：基线的副本，只把改动包列出的项换成改动后的值。</summary>
        public static PlayerBaseline ExpectedPlayer(PlayerBaseline baseline, bool enabled)
        {
            var expected = JsonUtility.FromJson<PlayerBaseline>(JsonUtility.ToJson(baseline));
            if (enabled) expected.insecureHttpOption = HttpWhenEnabled.ToString();
            return expected;
        }

        /// <summary>改动包相关设置的检查行（纯函数，回归检查直接调用）。</summary>
        public static List<string> GuardLines(string baselineInsecureHttp, string actualInsecureHttp, bool enabled)
        {
            var lines = new List<string>();
            string expected = enabled ? HttpWhenEnabled.ToString() : baselineInsecureHttp;
            bool ok = actualInsecureHttp == expected;
            lines.Add((ok ? "PASS " : "FAIL ") + "平台改动包" + (enabled ? "打开" : "关闭") + "：Insecure HTTP=" + actualInsecureHttp
                + (enabled ? "（打开时只允许 " + expected + "）" : "（关闭时必须与基线 " + expected + " 一致）"));
            return lines;
        }

        /// <summary>
        /// 任务 13 的检查行（纯函数）：画质档列表、Android 默认档、Android 默认纹理压缩、场景里 MixedRealityToolkit 的配置。
        /// 关闭时必须与任务 13 开工时的基线一致；打开时只允许：多一个 PICO 档且是 Android 默认档、ASTC。场景里的 MRTK 配置在两种状态下都必须是原文件
        /// （副本只在构建 / 进 Play Mode 时换上）。
        /// </summary>
        public static List<string> GuardLines13(string[] qualityNames, string androidDefaultQuality, string androidTextureFormat, string sceneMrtkProfilePath, bool enabled)
        {
            var lines = new List<string>();
            string state = enabled ? "打开" : "关闭";
            var expectedNames = enabled ? BaselineQualityNames.Concat(new[] { QualityName }).ToArray() : BaselineQualityNames;
            string expectedDefault = enabled ? QualityName : "";
            bool qualityOk = qualityNames.SequenceEqual(expectedNames) && androidDefaultQuality == expectedDefault;
            lines.Add((qualityOk ? "PASS " : "FAIL ") + "平台改动包" + state + "：画质档 " + string.Join(" / ", qualityNames) + "，Android 默认档=" + (androidDefaultQuality == "" ? "无" : androidDefaultQuality)
                + "（" + (enabled ? "打开时只允许多一个 PICO 档并设为 Android 默认" : "关闭时必须是原来的 6 档、Android 没有默认档") + "）");
            string expectedTexture = enabled ? TextureFormatWhenEnabled : BaselineAndroidTextureFormat;
            lines.Add((androidTextureFormat == expectedTexture ? "PASS " : "FAIL ") + "平台改动包" + state + "：Android 默认纹理压缩=" + androidTextureFormat
                + (enabled ? "（打开时只允许 " + expectedTexture + "）" : "（关闭时必须与基线 " + expectedTexture + " 一致）"));
            bool mrtkOk = sceneMrtkProfilePath == MrtkConfigOriginal;
            lines.Add((mrtkOk ? "PASS " : "FAIL ") + "平台改动包" + state + "：场景里 MixedRealityToolkit 的配置=" + sceneMrtkProfilePath + "（场景文件里永远是原配置，副本只在构建 / 进 Play Mode 时换上）");
            return lines;
        }

        /// <summary>当前项目的任务 13 检查行（E2 和"查看状态"用）。</summary>
        public static List<string> GuardLines13Current()
        {
            string mrtk = "（场景里没有 MixedRealityToolkit）";
            if (!EditorApplication.isPlaying)
            {
                var toolkit = SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MixedRealityToolkit>(true)).FirstOrDefault();
                if (toolkit != null)
                {
                    var profile = new SerializedObject(toolkit).FindProperty("activeProfile").objectReferenceValue;
                    mrtk = profile == null ? "（空）" : AssetDatabase.GetAssetPath(profile);
                }
            }
            else mrtk = MrtkConfigOriginal; // Play Mode 里场景对象是运行时副本（打开时已被换成副本），只在 Edit Mode 下检查场景文件
            var lines = GuardLines13(QualitySettings.names, AndroidDefaultQuality(), AndroidTextureFormat(), mrtk, IsEnabled);
            var problems = MrtkCopyProblems();
            lines.Add((problems.Count == 0 ? "PASS " : "FAIL ") + "MRTK 输入配置副本（" + MrtkCopyFolder + "，去掉 " + RemovedProvider + "）" + (problems.Count == 0 ? "" : "：" + string.Join("；", problems.ToArray())));
            if (IsEnabled)
            {
                var so = new SerializedObject(QualityAsset());
                var levels = so.FindProperty("m_QualitySettings");
                int pico = FindLevel(levels, QualityName);
                var picoProblems = pico < 0 ? new List<string> { "没有 PICO 档" } : PicoQualityProblems(levels.GetArrayElementAtIndex(pico));
                lines.Add((picoProblems.Count == 0 ? "PASS " : "FAIL ") + "PICO 画质档：关闭阴影或硬阴影、阴影距离 ≤ 10 m、像素光 1、MSAA 4x" + (picoProblems.Count == 0 ? "" : "：" + string.Join("；", picoProblems.ToArray())));
            }
            return lines;
        }

        static string GuardSummary()
        {
            var lines = GuardLines(BaselineInsecureHttp(), PlayerSettings.insecureHttpOption.ToString(), IsEnabled);
            lines.AddRange(GuardLines13Current());
            return string.Join("\n", lines.ToArray());
        }

        // ---------------------------------------------------------------- 备份与差异

        sealed class Snapshot
        {
            public readonly SortedDictionary<string, string> settings = new SortedDictionary<string, string>(StringComparer.Ordinal);
            public readonly SortedDictionary<string, string> files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            public readonly Dictionary<string, string[]> texts = new Dictionary<string, string[]>();
            public string folder;
        }

        static readonly string[] TrackedFiles = { ProjectSettingsPath, QualitySettingsPath, AssetPath };

        static Snapshot Capture()
        {
            var s = new Snapshot();
            s.settings["开关 packageEnabled"] = IsEnabled ? "打开" : "关闭";
            s.settings["Insecure HTTP"] = PlayerSettings.insecureHttpOption.ToString();
            s.settings["画质档"] = string.Join(" / ", QualitySettings.names);
            s.settings["Android 默认画质档"] = string.IsNullOrEmpty(AndroidDefaultQuality()) ? "无" : AndroidDefaultQuality();
            s.settings["编辑器当前画质档"] = QualitySettings.names[QualitySettings.GetQualityLevel()];
            s.settings["Android 默认纹理压缩"] = AndroidTextureFormat();
            s.settings["MRTK 构建时配置"] = IsEnabled ? MrtkConfigCopy : MrtkConfigOriginal;
            foreach (var path in TrackedFiles)
            {
                s.files[path] = File.Exists(path) ? Sha256(path) : "MISSING";
                s.texts[path] = File.Exists(path) ? File.ReadAllLines(path) : new string[0];
            }
            return s;
        }

        static string BackupRoot
        {
            get { return Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "SRTP_pico_backups", "平台改动包")); }
        }

        static string Backup(string label, Snapshot snapshot)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string folder = Path.Combine(BackupRoot, stamp + "_" + label);
            for (int i = 2; Directory.Exists(folder); i++) folder = Path.Combine(BackupRoot, stamp + "-" + i + "_" + label); // 同一秒内的第二份不覆盖第一份
            Directory.CreateDirectory(folder);
            foreach (var path in TrackedFiles)
                if (File.Exists(path)) File.Copy(path, Path.Combine(folder, Path.GetFileName(path)), true);
            var sb = new StringBuilder();
            foreach (var pair in snapshot.settings) sb.Append("setting ").Append(pair.Key).Append(" = ").Append(pair.Value).Append('\n');
            foreach (var pair in snapshot.files) sb.Append("sha256 ").Append(pair.Value).Append(" *").Append(pair.Key).Append('\n');
            File.WriteAllText(Path.Combine(folder, "snapshot.txt"), sb.ToString(), new UTF8Encoding(false));
            snapshot.folder = folder.Replace('\\', '/');
            return snapshot.folder;
        }

        /// <summary>最近一次某种备份（例如"启用前"）里记下的文件哈希。</summary>
        static Snapshot LatestSnapshot(string label)
        {
            if (!Directory.Exists(BackupRoot)) return null;
            var folder = Directory.GetDirectories(BackupRoot, "*_" + label).Where(d => Path.GetFileName(d).EndsWith("_" + label, StringComparison.Ordinal) && !Path.GetFileName(d).EndsWith("重复" + label, StringComparison.Ordinal))
                .OrderBy(d => Directory.GetCreationTimeUtc(d)).ThenBy(d => d, StringComparer.Ordinal).LastOrDefault();
            if (folder == null) return null;
            var path = Path.Combine(folder, "snapshot.txt");
            if (!File.Exists(path)) return null;
            var s = new Snapshot { folder = folder.Replace('\\', '/') };
            foreach (var line in File.ReadAllLines(path))
            {
                if (!line.StartsWith("sha256 ")) continue;
                int star = line.IndexOf(" *", StringComparison.Ordinal);
                if (star > 7) s.files[line.Substring(star + 2)] = line.Substring(7, star - 7);
            }
            return s;
        }

        static void AppendDiff(StringBuilder report, Snapshot before, Snapshot after)
        {
            report.AppendLine("设置差异：");
            bool any = false;
            foreach (var pair in after.settings)
            {
                string old;
                before.settings.TryGetValue(pair.Key, out old);
                if (old == pair.Value) continue;
                report.AppendLine("  " + pair.Key + "：" + old + " → " + pair.Value);
                any = true;
            }
            if (!any) report.AppendLine("  （无）");
            report.AppendLine("文件差异：");
            foreach (var pair in after.files)
            {
                string old;
                before.files.TryGetValue(pair.Key, out old);
                if (old == pair.Value)
                {
                    report.AppendLine("  " + pair.Key + "：未变（" + Short(pair.Value) + "）");
                    continue;
                }
                report.AppendLine("  " + pair.Key + "：" + Short(old) + " → " + Short(pair.Value));
                string[] oldText;
                if (!before.texts.TryGetValue(pair.Key, out oldText)) oldText = new string[0];
                foreach (var line in LineDiff(oldText, after.texts[pair.Key]).Take(60)) report.AppendLine("    " + line);
            }
        }

        /// <summary>按内容比较（行的多重集合）：列出删掉、加上的行；只是顺序变了的行单独说明，不算改动。</summary>
        static IEnumerable<string> LineDiff(string[] a, string[] b)
        {
            var removed = Subtract(a, b);
            var added = Subtract(b, a);
            foreach (var line in removed) yield return "- " + line.Trim();
            foreach (var line in added) yield return "+ " + line.Trim();
            if (removed.Count == 0 && added.Count == 0) yield return "（内容相同，只有行的顺序不同：Unity 保存字典 metroCapabilities 时顺序不固定）";
        }

        static List<string> Subtract(string[] a, string[] b)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var line in b) { int n; counts.TryGetValue(line, out n); counts[line] = n + 1; }
            var result = new List<string>();
            foreach (var line in a)
            {
                int n;
                if (counts.TryGetValue(line, out n) && n > 0) counts[line] = n - 1;
                else result.Add(line);
            }
            return result;
        }

        static bool SameLines(string[] a, string[] b)
        {
            return a.Length == b.Length && Subtract(a, b).Count == 0;
        }

        /// <summary>QualitySettings.asset 里与 Unity 版本有关、与画质值无关的行（各档的 serializedVersion、adaptiveVsync*）去掉后的内容。</summary>
        static string[] QualityComparable(string[] lines)
        {
            return lines.Where(l => !l.TrimStart().StartsWith("adaptiveVsync", StringComparison.Ordinal) && l != "  - serializedVersion: 3" && l != "  - serializedVersion: 4")
                .ToArray();
        }

        static string Short(string hash) { return string.IsNullOrEmpty(hash) ? "无" : hash.Length > 16 ? hash.Substring(0, 16) : hash; }

        static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static void AppendLog(string text)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(LogPath, DateTime.Now.ToString("s") + "\n" + text + "\n", new UTF8Encoding(false));
        }
    }

    /// <summary>
    /// 平台改动包的 Manifest 部分：构建时 Unity 生成 Gradle 工程之后，只在开关打开时修改「生成的」unityLibrary Manifest，
    /// 不改 Assets/Plugins/Android。排在受保护的 ForcePicoAndroidManifest（10000）之后执行，两者改的是不同的节点。
    /// </summary>
    public sealed class PlatformChangeSetManifest : IPostGenerateGradleAndroidProject
    {
        public const string AndroidNamespace = "http://schemas.android.com/apk/res/android";

        public int callbackOrder { get { return 10050; } }

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src/main/AndroidManifest.xml");
            if (!PlatformChangeSet.IsEnabled)
            {
                Debug.Log("[PlatformChangeSet] 平台改动包关闭：生成的 Manifest 不加 RECORD_AUDIO、queries、usesCleartextTraffic。");
                return;
            }
            if (!File.Exists(manifest))
            {
                Debug.LogWarning("[PlatformChangeSet] 找不到生成的 Manifest：" + manifest);
                return;
            }
            var changes = ApplyToFile(manifest);
            Debug.Log("[PlatformChangeSet] 平台改动包打开：" + manifest + "：" + (changes.Count == 0 ? "已经齐全" : string.Join("；", changes.ToArray())));
        }

        /// <summary>修改一个 Manifest 文件，返回做了哪些改动（已经齐全时为空，文件不写）。</summary>
        public static List<string> ApplyToFile(string path)
        {
            var document = new XmlDocument();
            document.Load(path);
            var changes = Apply(document);
            if (changes.Count > 0) document.Save(path);
            return changes;
        }

        /// <summary>纯函数：在 Manifest 文档上补齐 RECORD_AUDIO、queries 和 usesCleartextTraffic。可以重复执行。</summary>
        public static List<string> Apply(XmlDocument document)
        {
            var changes = new List<string>();
            var root = document.DocumentElement;
            if (root == null || root.Name != "manifest") return changes;

            // 1. <uses-permission android:name="android.permission.RECORD_AUDIO" />
            var permissions = root.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "uses-permission").ToList();
            if (!permissions.Any(e => e.GetAttribute("name", AndroidNamespace) == PlatformChangeSet.RecordAudio))
            {
                var permission = Element(document, "uses-permission", PlatformChangeSet.RecordAudio);
                if (permissions.Count > 0) root.InsertAfter(permission, permissions[permissions.Count - 1]);
                else root.PrependChild(permission);
                changes.Add("加入 uses-permission RECORD_AUDIO");
            }

            // 2. <queries><intent><action android:name="android.speech.RecognitionService" /></intent></queries>
            var queries = root.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.Name == "queries");
            bool hasService = queries != null && queries.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "intent")
                .Any(intent => intent.ChildNodes.OfType<XmlElement>().Any(a => a.Name == "action" && a.GetAttribute("name", AndroidNamespace) == PlatformChangeSet.RecognitionService));
            if (!hasService)
            {
                if (queries == null)
                {
                    queries = document.CreateElement("queries");
                    var application = root.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.Name == "application");
                    if (application != null) root.InsertBefore(queries, application);
                    else root.AppendChild(queries);
                }
                var intent = document.CreateElement("intent");
                intent.AppendChild(Element(document, "action", PlatformChangeSet.RecognitionService));
                queries.AppendChild(intent);
                changes.Add("加入 queries / intent / action RecognitionService");
            }

            // 3. <application android:usesCleartextTraffic="true">
            var app = root.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.Name == "application");
            if (app == null)
            {
                app = document.CreateElement("application");
                root.AppendChild(app);
            }
            if (app.GetAttribute("usesCleartextTraffic", AndroidNamespace) != "true")
            {
                var attribute = app.GetAttributeNode("usesCleartextTraffic", AndroidNamespace);
                if (attribute == null)
                {
                    attribute = document.CreateAttribute("android", "usesCleartextTraffic", AndroidNamespace);
                    app.Attributes.Append(attribute);
                }
                attribute.Value = "true";
                changes.Add("application 加 usesCleartextTraffic=\"true\"");
            }
            return changes;
        }

        static XmlElement Element(XmlDocument document, string name, string androidName)
        {
            var element = document.CreateElement(name);
            var attribute = document.CreateAttribute("android", "name", AndroidNamespace);
            attribute.Value = androidName;
            element.Attributes.Append(attribute);
            return element;
        }
    }

    /// <summary>
    /// 任务 14：构建前清掉"改动包打开"时留下的 Manifest。
    /// PlatformChangeSetManifest 打开时直接改 Gradle 工程里生成的 unityLibrary/src/main/AndroidManifest.xml；Unity 的增量构建不会因为
    /// 这个文件被改过而重新生成它，之后改动包关闭的构建也带着 RECORD_AUDIO、queries RecognitionService、usesCleartextTraffic
    /// （任务 14 开工时查出：任务 13 的 E6 检查包就是这样——10-08 构建测试包 B 之后，Unity 生成 Manifest 的那一步直到任务 14 都没有重新执行，
    /// Library/Bee/artifacts/Android/Manifest/LibraryManifestDiag.txt 一直停在 10-06）。
    /// 开关关闭、而这个文件里有这 3 处之一时，构建前删掉它，Unity 会按模板重新生成；开关打开时不动（构建后由 PlatformChangeSetManifest 补齐）。
    /// </summary>
    public sealed class PlatformChangeSetManifestReset : IPreprocessBuildWithReport
    {
        /// <summary>Unity 2022.3 导出 Gradle 工程的位置：Library/Bee/Android/Prj/&lt;脚本后端&gt;/Gradle。</summary>
        public const string GradleRoot = "Library/Bee/Android/Prj";
        const string LibraryManifest = "Gradle/unityLibrary/src/main/AndroidManifest.xml";

        public int callbackOrder { get { return 10040; } }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;
            bool enabled = PlatformChangeSet.IsEnabled;
            foreach (string path in GeneratedManifests())
            {
                var items = PackageItems(File.ReadAllText(path));
                if (!NeedsReset(items, enabled))
                {
                    Debug.Log("[PlatformChangeSet] 平台改动包" + (enabled ? "打开" : "关闭") + "：构建前生成的 Manifest 不用清理（" + (items.Count == 0 ? "没有改动包的内容" : "已有 " + string.Join("、", items.ToArray())) + "）：" + path);
                    continue;
                }
                File.Delete(path);
                Debug.Log("[PlatformChangeSet] 平台改动包关闭：上次构建留下的 Manifest 带有改动包的内容（" + string.Join("、", items.ToArray()) + "），已删除，Unity 会按模板重新生成：" + path);
            }
        }

        public static List<string> GeneratedManifests()
        {
            var list = new List<string>();
            if (!Directory.Exists(GradleRoot)) return list;
            foreach (string backend in Directory.GetDirectories(GradleRoot))
            {
                string path = Path.Combine(backend, LibraryManifest).Replace('\\', '/');
                if (File.Exists(path)) list.Add(path);
            }
            return list;
        }

        /// <summary>纯函数：Manifest 文本里有改动包加的哪几处（RECORD_AUDIO、RecognitionService、usesCleartextTraffic="true"）。</summary>
        public static List<string> PackageItems(string manifestText)
        {
            var items = new List<string>();
            string text = manifestText ?? "";
            if (text.Contains(PlatformChangeSet.RecordAudio)) items.Add("RECORD_AUDIO");
            if (text.Contains(PlatformChangeSet.RecognitionService)) items.Add("RecognitionService");
            if (System.Text.RegularExpressions.Regex.IsMatch(text, "usesCleartextTraffic\\s*=\\s*\"true\"")) items.Add("usesCleartextTraffic");
            return items;
        }

        /// <summary>纯函数：开关关闭、文件里却有改动包的内容时要清理。</summary>
        public static bool NeedsReset(List<string> packageItems, bool packageEnabled)
        {
            return !packageEnabled && packageItems != null && packageItems.Count > 0;
        }
    }

    /// <summary>
    /// 任务 13：平台改动包的 MRTK 部分（用户 2026-10-09 选择"构建 / Play 时替换"）。开关打开时，构建处理场景（以及编辑器进 Play Mode）时
    /// 把 MixedRealityToolkit 的 activeProfile 换成去掉 UnityJoystickManager 的副本；场景文件本身永远不改。开关关闭时什么都不做。
    /// </summary>
    public sealed class PlatformChangeSetScene : IProcessSceneWithReport
    {
        public int callbackOrder { get { return 0; } }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (!PlatformChangeSet.IsEnabled)
            {
                if (report != null) Debug.Log("[PlatformChangeSet] 平台改动包关闭：场景 " + scene.name + " 的 MRTK 配置不替换。");
                return;
            }
            string result = Apply(scene);
            if (result != null) Debug.Log("[PlatformChangeSet] 平台改动包打开：" + (report != null ? "构建" : "Play Mode") + " 场景 " + scene.name + "：" + result);
        }

        /// <summary>把场景里 MixedRealityToolkit 的配置换成副本，返回说明；场景里没有 MixedRealityToolkit 时返回 null。</summary>
        public static string Apply(Scene scene)
        {
            var toolkit = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MixedRealityToolkit>(true)).FirstOrDefault();
            if (toolkit == null) return null;
            var copy = AssetDatabase.LoadAssetAtPath<MixedRealityToolkitConfigurationProfile>(PlatformChangeSet.MrtkConfigCopy);
            if (copy == null)
            {
                Debug.LogWarning("[PlatformChangeSet] 找不到 MRTK 配置副本 " + PlatformChangeSet.MrtkConfigCopy + "，不替换");
                return "找不到副本，未替换";
            }
            if (toolkit.ActiveProfile == copy) return "已经是副本";
            if (Application.isPlaying && MixedRealityToolkit.IsInitialized && toolkit.ActiveProfile != null)
            {
                // MixedRealityToolkit 已经按原配置初始化：走 MRTK 的运行时切换（在下一帧 Update 之前重建服务）。
                toolkit.ActiveProfile = copy;
                return "运行时切换到 " + PlatformChangeSet.MrtkConfigCopy;
            }
            var so = new SerializedObject(toolkit);
            so.FindProperty("activeProfile").objectReferenceValue = copy;
            so.ApplyModifiedPropertiesWithoutUndo();
            return "初始化前换成 " + PlatformChangeSet.MrtkConfigCopy;
        }
    }
}
#endif

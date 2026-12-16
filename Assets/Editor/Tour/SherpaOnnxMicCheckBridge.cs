#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// sherpa-onnx 插件（com.ponyudev.sherpa-onnx）的麦克风权限检查（callbackOrder 30）只看受保护的
    /// Assets/Plugins/Android/AndroidManifest.xml 里有没有 RECORD_AUDIO；本项目的 RECORD_AUDIO 由平台改动包
    /// 在「生成的」Manifest 里加（PlatformChangeSetManifest），受保护文件不动，所以那个检查是误报。
    /// 这里在它之前（29）把内存里的 asrEnabled 暂时设为 false 让它跳过，在 ModuleBuildFilter（40）之前（35）恢复，
    /// 这样语音模型照常打进包。只在平台改动包打开时这样做；关闭时生成的 Manifest 也没有 RECORD_AUDIO，让插件照常报错。
    /// 只改内存里的值，不写 ProjectSettings/AsrSettings.asset。
    /// </summary>
    public sealed class SherpaOnnxMicCheckBridge : IPreprocessBuildWithReport
    {
        const string SettingsTypeName = "PonyuDev.SherpaOnnx.Editor.AsrInstall.Settings.AsrProjectSettings";

        static bool suppressed;

        public int callbackOrder { get { return 29; } }

        public void OnPreprocessBuild(BuildReport report)
        {
            suppressed = false;
            if (report.summary.platform != BuildTarget.Android || !PlatformChangeSet.IsEnabled) return;
            FieldInfo field;
            object settings = Settings(out field);
            if (settings == null || !(bool)field.GetValue(settings)) return;
            field.SetValue(settings, false);
            suppressed = true;
            // 构建中途失败时 35 不会执行，构建结束后在这里兜底恢复
            EditorApplication.delayCall += Restore;
            Debug.Log("[SherpaOnnxMicCheckBridge] 平台改动包打开，RECORD_AUDIO 加在生成的 Manifest 里：跳过 sherpa-onnx 对受保护 Manifest 的麦克风权限检查");
        }

        /// <summary>把 asrEnabled 恢复成 true（只在 29 改过时）。</summary>
        public static void Restore()
        {
            if (!suppressed) return;
            suppressed = false;
            FieldInfo field;
            object settings = Settings(out field);
            if (settings != null) field.SetValue(settings, true);
        }

        static object Settings(out FieldInfo field)
        {
            field = null;
            Type type = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = assembly.GetType(SettingsTypeName);
                if (type != null) break;
            }
            if (type == null) return null;
            field = type.GetField("asrEnabled", BindingFlags.Instance | BindingFlags.Public);
            var instance = type.BaseType.GetProperty("instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy);
            if (field == null || instance == null) return null;
            return instance.GetValue(null, null);
        }

        /// <summary>麦克风权限检查（30）之后、ModuleBuildFilter（40）之前恢复，语音模型照常进包。</summary>
        public sealed class RestoreStep : IPreprocessBuildWithReport
        {
            public int callbackOrder { get { return 35; } }

            public void OnPreprocessBuild(BuildReport report)
            {
                Restore();
            }
        }
    }
}
#endif

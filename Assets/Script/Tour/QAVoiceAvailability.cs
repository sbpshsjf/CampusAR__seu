using System;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 任务 11：语音输入能不能用。不能用时问答面板隐藏「语音输入」，只保留文字输入。
    ///
    /// D2 追加（2026-10-10）：语音改用头显本地离线识别（QALocalVoiceInput，sherpa-onnx），不再要求系统语音识别服务
    /// （PICO 上没有）。头显上（Android）两个条件都满足才算可用，任何一步出错都按不可用处理（保守：宁可只留文字输入）：
    /// 1. 安装包声明了 RECORD_AUDIO（平台改动包在生成的 Manifest 里加）；
    /// 2. 离线识别模型没有加载失败（还没加载、加载中都算可用）。
    /// 麦克风权限不要求事先授予：第一次点「语音输入」时系统会询问，拒绝时问答卡片说明怎么打开。
    /// 这里只做查询；VoiceInputToQA 不改（按钮不再调用它）。
    ///
    /// 编辑器里没有 Android 语音识别：按模拟开关（菜单 SRTP/问答/编辑器模拟：语音可用 / 不可用，默认可用）。
    /// </summary>
    public static class QAVoiceAvailability
    {
        public const string RecordAudioPermission = "android.permission.RECORD_AUDIO";

        /// <summary>编辑器和测试用：模拟的结果。null 表示不模拟（只在头显上有意义）。</summary>
        public static bool? Simulated = Application.isEditor ? (bool?)true : null;

        public static bool IsAvailable { get; private set; }
        /// <summary>不可用的原因，或可用时的说明，例如"可用（编辑器模拟）"。</summary>
        public static string Description { get; private set; } = "未检测";
        public static bool Checked { get; private set; }

        /// <summary>重新检测（打开问答面板时调用）。头显上的几次 JNI 调用都很轻。</summary>
        public static bool Refresh()
        {
            bool available;
            string description;
            if (Simulated.HasValue)
            {
                available = Simulated.Value;
                description = available ? "可用（编辑器模拟）" : "不可用（编辑器模拟）";
            }
            else Detect(out available, out description);

            bool changed = !Checked || available != IsAvailable || description != Description;
            IsAvailable = available;
            Description = description;
            Checked = true;
            if (changed) Debug.Log("[QAVoice] 语音输入" + description);
            return available;
        }

        static void Detect(out bool available, out string description)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    bool declared = false;
                    string packageName = activity.Call<string>("getPackageName");
                    using (var manager = activity.Call<AndroidJavaObject>("getPackageManager"))
                    using (var info = manager.Call<AndroidJavaObject>("getPackageInfo", packageName, 4096)) // PackageManager.GET_PERMISSIONS
                    {
                        string[] requested = info.Get<string[]>("requestedPermissions");
                        declared = requested != null && Array.IndexOf(requested, RecordAudioPermission) >= 0;
                    }

                    bool granted = UnityEngine.Android.Permission.HasUserAuthorizedPermission(RecordAudioPermission);
                    Debug.Log("[QAVoice] 已声明 RECORD_AUDIO=" + declared + " 已授权=" + granted + " 识别模型=" + (QALocalVoiceInput.EngineReady ? "已加载" : QALocalVoiceInput.EngineFailed ? "加载失败" : "未加载 / 加载中"));
                    if (!declared) { available = false; description = "不可用：安装包没有麦克风权限"; return; }
                    if (QALocalVoiceInput.EngineFailed) { available = false; description = "不可用：识别模型加载失败（" + QALocalVoiceInput.EngineError + "）"; return; }
                    available = true;
                    description = Describe(granted);
                }
            }
            catch (Exception e)
            {
                available = false;
                description = "不可用：检测出错（" + e.GetType().Name + "）";
                Debug.LogWarning("[QAVoice] 检测语音识别时出错：" + e);
            }
#else
            available = false;
            description = "不可用：当前平台没有语音识别";
#endif
        }

        /// <summary>可用时的说明（服务器信息页的「语音」一行）。</summary>
        public static string Describe(bool granted)
        {
            return "可用（头显本地识别，" + (QALocalVoiceInput.EngineReady ? "模型已加载" : "模型加载中") + (granted ? "" : "；第一次使用时询问麦克风权限") + "）";
        }
    }
}

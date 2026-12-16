using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.XR;

namespace SRTP.Tour
{
    /// Editor and device performance telemetry. It only reads frame timing and settings.
    /// 任务 13（真机待办 T13-1 要用它测 20 分钟的平均、最低帧率和电量、温度）：
    /// - min 改为本窗口里最长一帧对应的帧率（原来取的是最短一帧，报出来的其实是最高帧率，例如 min=587.8）；
    /// - 前 5 项（fps、min、frameMs、quality、refresh）的名字和顺序不变，后面追加：maxFrameMs（本窗口最长一帧）、
    ///   avgFps / minWindowFps（从启动起的平均帧率、最低的 5 s 窗口帧率）、runSec（运行秒数）、battery（电量）、tempC（电池温度）；
    /// - 电量用 SystemInfo.batteryLevel；温度只在 Android 上读（粘性广播 ACTION_BATTERY_CHANGED 的 temperature，单位 0.1 °C），每 30 s 读一次，读不到写 n/a。
    public sealed class PerfStats : MonoBehaviour
    {
        const float WindowSeconds = 5f;
        const float BatteryEverySeconds = 30f;
        int frames;
        float elapsed;
        float frameSum;
        float frameMax;
        int sessionFrames;
        float sessionSeconds;
        float sessionMinFps = float.MaxValue;
        float lastBatteryRead = float.NegativeInfinity;
        string battery = "n/a";
        string temperature = "n/a";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (FindObjectOfType<PerfStats>() == null)
                new GameObject("[Tour] PerfStats").AddComponent<PerfStats>();
        }

        /// <summary>一个窗口的统计（纯函数，回归检查用）：平均帧率、最低帧率（最长一帧）、平均帧耗时 ms。</summary>
        public static Vector3 Window(int frameCount, float seconds, float longestFrame)
        {
            if (frameCount <= 0 || seconds <= 0f) return Vector3.zero;
            return new Vector3(frameCount / seconds, longestFrame > 0f ? 1f / longestFrame : 0f, seconds / frameCount * 1000f);
        }

        void Update()
        {
            var dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;
            frames++; elapsed += dt; frameSum += dt; if (dt > frameMax) frameMax = dt;
            if (elapsed < WindowSeconds) return;
            var window = Window(frames, frameSum, frameMax);
            sessionFrames += frames;
            sessionSeconds += elapsed;
            if (window.x < sessionMinFps) sessionMinFps = window.x;
            if (Time.realtimeSinceStartup - lastBatteryRead >= BatteryEverySeconds)
            {
                lastBatteryRead = Time.realtimeSinceStartup;
                ReadBattery();
            }
            var refresh = XRDevice.refreshRate;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[PerfStats] fps={0:0.0} min={1:0.0} frameMs={2:0.00} quality={3} refresh={4:0.0} maxFrameMs={5:0.0} avgFps={6:0.0} minWindowFps={7:0.0} runSec={8:0} battery={9} tempC={10}",
                window.x, window.y, window.z, QualitySettings.names[QualitySettings.GetQualityLevel()], refresh,
                frameMax * 1000f, sessionFrames / sessionSeconds, sessionMinFps, sessionSeconds, battery, temperature));
            frames = 0; elapsed = 0f; frameSum = 0f; frameMax = 0f;
        }

        void ReadBattery()
        {
            float level = SystemInfo.batteryLevel;
            battery = level < 0f ? "n/a" : Mathf.RoundToInt(level * 100f) + "%" + (SystemInfo.batteryStatus == BatteryStatus.Charging ? "(charging)" : "");
#if UNITY_ANDROID && !UNITY_EDITOR
            temperature = ReadAndroidBatteryTemperature();
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>registerReceiver(null, ACTION_BATTERY_CHANGED) 取粘性广播，读 temperature（0.1 °C）。用 JNI 显式签名，因为第一个参数要传 null。</summary>
        internal static string ReadAndroidBatteryTemperature() // A/B/C 数据采集：ActivityLogger 的 device_status 也用它
        {
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var filter = new AndroidJavaObject("android.content.IntentFilter", "android.intent.action.BATTERY_CHANGED"))
                {
                    var activityClass = AndroidJNI.GetObjectClass(activity.GetRawObject());
                    var register = AndroidJNI.GetMethodID(activityClass, "registerReceiver", "(Landroid/content/BroadcastReceiver;Landroid/content/IntentFilter;)Landroid/content/Intent;");
                    var args = new jvalue[2];
                    args[0].l = System.IntPtr.Zero;
                    args[1].l = filter.GetRawObject();
                    var intent = AndroidJNI.CallObjectMethod(activity.GetRawObject(), register, args);
                    AndroidJNI.DeleteLocalRef(activityClass);
                    if (ClearJavaException() || intent == System.IntPtr.Zero) return "n/a";
                    var intentClass = AndroidJNI.GetObjectClass(intent);
                    var getIntExtra = AndroidJNI.GetMethodID(intentClass, "getIntExtra", "(Ljava/lang/String;I)I");
                    var key = AndroidJNI.NewStringUTF("temperature");
                    var extraArgs = new jvalue[2];
                    extraArgs[0].l = key;
                    extraArgs[1].i = int.MinValue;
                    int tenths = AndroidJNI.CallIntMethod(intent, getIntExtra, extraArgs);
                    bool failed = ClearJavaException();
                    AndroidJNI.DeleteLocalRef(key);
                    AndroidJNI.DeleteLocalRef(intentClass);
                    AndroidJNI.DeleteLocalRef(intent);
                    if (failed || tenths == int.MinValue) return "n/a";
                    return (tenths / 10f).ToString("0.0", CultureInfo.InvariantCulture);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PerfStats] 读取电池温度失败：" + e.Message);
                return "err";
            }
        }

        static bool ClearJavaException()
        {
            var exception = AndroidJNI.ExceptionOccurred();
            if (exception == System.IntPtr.Zero) return false;
            AndroidJNI.ExceptionClear();
            AndroidJNI.DeleteLocalRef(exception);
            return true;
        }
#endif
    }
}

#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SRTP.Tour.Dev;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 13：性能快照（不跑整套回归，约 40 s）。按 E3d 的同一口径记路线第 2.7 节规定的两个场景——
    /// 先像 E3b 一样把每个启用目标依次识别一遍，再记"未识别"；然后识别 door8、打开答题面板、等识别特效播完，记"识别 door8 + 答题面板"。
    /// 另外多记阴影投射数、DrawCall、顶点数，以及 4 段讲解音频载入后的内存。结果追加到 Logs/TourPerfSnapshot.txt。
    ///
    /// 用户状态的处理与一键回归相同：开跑前备份游览存档、引导标记和设置（改成"没有存档、引导已看过、默认设置"），
    /// 退出 Play Mode 后还原；运行中不弹到访提示等（TourProgress.SuppressPopups）。
    /// </summary>
    public static class TourPerfSnapshot
    {
        public const string LogPath = "Logs/TourPerfSnapshot.txt";
        const string PendingKey = "SRTP.TourPerf.Pending";
        const string LabelKey = "SRTP.TourPerf.Label";
        const string RegressionPendingKey = "SRTP.TourRegression.Pending";
        const float SimDistance = 0.5f;    // 与回归相同的"屏幕测试"档
        const float SimWidth = 0.283f;
        const double StartupSeconds = 4.5; // 与回归相同：PicoRuntimeBridge 在编辑器里约 3 s 后才创建射线
        static readonly string[] NarrationClips = { "Assets/Audio/GateIntro.MP3", "Assets/Audio/HallIntro.MP3", "Assets/Audio/MeiIntro.MP3", "Assets/Audio/QianIntro.MP3" };

        static IEnumerator routine;
        static object waiting;

        sealed class WaitFrames { public int UntilFrame; }
        sealed class WaitSeconds { public double Until; }
        static object Frames(int count) { return new WaitFrames { UntilFrame = Time.frameCount + count }; }
        static object Seconds(double seconds) { return new WaitSeconds { Until = EditorApplication.timeSinceStartup + seconds }; }

        /// <summary>最近一次是否在运行（给 MCP 轮询用）。</summary>
        public static bool IsRunning { get { return routine != null || SessionState.GetBool(PendingKey, false); } }

        [MenuItem("SRTP/编辑器回归/性能快照（规定的两个场景）")]
        static void Menu() { Run("菜单"); }

        /// <summary>从 Edit Mode 开始：备份用户状态 → 进入 Play Mode → 记快照 → 退出 → 还原。label 写进日志，区分改动前后。</summary>
        public static void Run(string label)
        {
            if (IsRunning || SessionState.GetBool(RegressionPendingKey, false)) { Debug.Log("[TourPerf] 快照或回归正在运行。"); return; }
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.Log("[TourPerf] 请先退出 Play Mode。"); return; }
            InvokeRegression("SaveUserState");
            SessionState.SetBool(PendingKey, true);
            SessionState.SetString(LabelKey, label ?? "");
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (!SessionState.GetBool(PendingKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
                EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
                Begin();
                return;
            }
            // 上一次没跑完（例如中途重新编译）：清掉标记、还原用户状态。
            SessionState.EraseBool(PendingKey);
            InvokeRegression("RestoreUserState");
        }

        static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PendingKey, false)) Begin();
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
                routine = null;
                EditorApplication.update -= Tick;
                SessionState.EraseBool(PendingKey);
                InvokeRegression("RestoreUserState");
            }
        }

        static void Begin()
        {
            if (routine != null) return;
            TourProgress.SuppressPopups = true;
            waiting = null;
            routine = Steps(SessionState.GetString(LabelKey, ""));
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (routine == null) return;
            try
            {
                var frames = waiting as WaitFrames;
                if (frames != null && Time.frameCount < frames.UntilFrame) return;
                var seconds = waiting as WaitSeconds;
                if (seconds != null && EditorApplication.timeSinceStartup < seconds.Until) return;
                if (routine.MoveNext()) { waiting = routine.Current; return; }
            }
            catch (Exception e)
            {
                Append("FAIL 快照异常：" + e.GetType().Name + " " + e.Message);
                Debug.LogException(e);
            }
            routine = null;
            EditorApplication.update -= Tick;
            TourProgress.SuppressPopups = false;
            EditorApplication.isPlaying = false; // 退出后在 EnteredEditMode 里还原用户状态
        }

        static IEnumerator Steps(string label)
        {
            var lines = new List<string> { DateTime.Now.ToString("s") + " label=" + label + " quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()] };
            yield return Seconds(StartupSeconds);

            // 与 E3b 相同：一次识别一个目标，TRACKED → EXTENDED_TRACKED → NO_POSE，各等 3 帧。
            var observers = TourTargetSimulator.EnabledObservers().OrderBy(o => o.TargetName, StringComparer.Ordinal).ToList();
            foreach (var observer in observers)
            {
                TourTargetSimulator.SetStatus(observer, Status.TRACKED, SimDistance, SimWidth);
                yield return Frames(3);
                TourTargetSimulator.SetStatus(observer, Status.EXTENDED_TRACKED, SimDistance, SimWidth);
                yield return Frames(3);
                TourTargetSimulator.SetStatus(observer, Status.NO_POSE, SimDistance, SimWidth);
                yield return Frames(3);
            }
            yield return Frames(3);
            lines.Add(Line("未识别"));

            var door = observers.FirstOrDefault(o => o.TargetName == "door8");
            var quiz = UnityEngine.Object.FindObjectOfType<QuizChallengeController>(true);
            if (door != null)
            {
                TourTargetSimulator.SetStatus(door, Status.TRACKED, SimDistance, SimWidth);
                yield return Frames(3);
                if (quiz != null) quiz.StartChallenge();
                yield return Frames(5);
                for (int i = 0; i < 300 && TargetFoundEffect.ActiveCount > 0; i++) yield return Frames(1);
                lines.Add(Line("识别 door8 + 答题面板"));
                if (quiz != null) quiz.CloseChallenge();
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, SimDistance, SimWidth);
                yield return Frames(3);
            }
            else lines.Add("FAIL 找不到 door8");

            // 讲解音频：载入 4 段后的运行时内存（编辑器按当前构建目标 Android 的导入设置）。
            var clips = NarrationClips.Select(p => AssetDatabase.LoadAssetAtPath<AudioClip>(p)).Where(c => c != null).ToList();
            foreach (var clip in clips) if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            for (int i = 0; i < 200 && clips.Any(c => c.loadState == AudioDataLoadState.Loading); i++) yield return Frames(1);
            long total = 0;
            var parts = new List<string>();
            foreach (var clip in clips)
            {
                long bytes = Profiler.GetRuntimeMemorySizeLong(clip);
                total += bytes;
                parts.Add(clip.name + " " + clip.loadType + " " + clip.loadState + " " + (bytes / 1048576.0).ToString("0.00") + " MB");
            }
            lines.Add("INFO 讲解音频 " + clips.Count + " 段载入后 " + (total / 1048576.0).ToString("0.00") + " MB（" + string.Join("；", parts.ToArray()) + "）");
            lines.Add("END");
            Append(string.Join("\n", lines.ToArray()));
        }

        /// <summary>E3d 的同一行，再加阴影投射数、DrawCall、顶点数。</summary>
        public static string Line(string state)
        {
            return TourEditorRegression.PerfLine(state) + " shadowCasters=" + UnityStats.shadowCasters + " drawCalls=" + UnityStats.drawCalls + " vertices=" + UnityStats.vertices;
        }

        static void Append(string text)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(LogPath, text + "\n", new UTF8Encoding(false));
            Debug.Log("[TourPerf]\n" + text);
        }

        static void InvokeRegression(string method)
        {
            // 用户状态的备份与还原沿用一键回归的实现（同一个备份目录，互相能接手）。
            var info = typeof(TourEditorRegression).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (info == null) throw new MissingMethodException("TourEditorRegression." + method);
            info.Invoke(null, null);
        }
    }
}
#endif

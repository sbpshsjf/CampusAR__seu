using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>讲解的播放状态。</summary>
    public enum NarrationState
    {
        None,    // 没有可播放的讲解
        Ready,   // 有讲解，还没开始（或已停止、已播完）
        Playing,
        Paused,
    }

    /// <summary>
    /// 讲解播放状态的读取与控制。只使用 NarrationManager 的公开成员：
    /// 状态由 audioSource 的 clip / isPlaying / time 推出，控制调用 Play / Pause / Resume / Restart。
    /// 讲解面板、导航栏和字幕都用这里的判断，不各自记"是不是暂停了"。
    /// </summary>
    public static class NarrationPlayback
    {
        // 播完的一瞬间 isPlaying 已经是 false，而 time 还等于片长：这不算"暂停在片尾"。
        const float EndEpsilon = 0.05f;

        public static NarrationState State { get { return GetState(NarrationManager.Instance); } }

        public static NarrationState GetState(NarrationManager manager)
        {
            var source = manager != null ? manager.audioSource : null;
            // 识别到没有讲解音频的地标时，currentClip 为空，而 audioSource 里还留着上一个地标的音频：不算可播放。
            if (source == null || manager.currentClip == null || source.clip != manager.currentClip) return NarrationState.None;
            if (source.isPlaying) return NarrationState.Playing;
            // 暂停时 time 停在暂停处；停止或播完之后回到 0。
            float time = source.time;
            return time > 0f && time < source.clip.length - EndEpsilon ? NarrationState.Paused : NarrationState.Ready;
        }

        /// <summary>还没开始就从头播放；暂停着就从暂停处继续。正在播放或没有讲解时不做任何事。</summary>
        public static void PlayOrResume()
        {
            var manager = NarrationManager.Instance;
            switch (GetState(manager))
            {
                case NarrationState.Ready:
                    manager.Play();
                    break;
                case NarrationState.Paused:
                    manager.Resume();
                    if (!manager.audioSource.isPlaying) manager.Play(); // 暂停的声道被系统回收后 UnPause 不起作用
                    break;
            }
        }

        public static void Pause()
        {
            var manager = NarrationManager.Instance;
            if (GetState(manager) == NarrationState.Playing) manager.Pause();
        }

        public static void Restart()
        {
            var manager = NarrationManager.Instance;
            if (GetState(manager) != NarrationState.None) manager.Restart();
        }
    }
}

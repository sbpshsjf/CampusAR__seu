using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour.Exhibits
{
    /// <summary>
    /// 互动展品的基类（2026-10-19）：玩法状态机 + 可暂停、可取消的动画。
    /// - Perform(id)：动作不可用或正在动画中时返回 false，没有副作用（不排队）；成功时 Step + 1、触发 Performed，开始 Run(id) 协程；
    /// - 动画结束后如果 IsComplete 为真且这次复位后还没报过，触发一次 Completed；
    /// - SetPaused：协程里的 Wait / Tween 停住，展品自己开的循环声也暂停；
    /// - ResetExhibit：立即取消动画、停循环声、调用 ResetVisuals 回到初始，Step 归零。
    /// 动画时长都除以 SpeedForTests（回归里设 4 加速）。
    /// </summary>
    public abstract class TourExhibit : MonoBehaviour
    {
        public enum Phase { Ready, Busy, Complete }

        /// <summary>回归检查用：动画时长除以它。</summary>
        public static float SpeedForTests = 1f;

        public string locationId;
        /// <summary>完成时放的金光（可空）。</summary>
        public ParticleSystem completeFx;

        public Phase State
        {
            get { return running != null ? Phase.Busy : IsComplete ? Phase.Complete : Phase.Ready; }
        }

        /// <summary>本次复位后成功执行的动作数。</summary>
        public int Step { get; private set; }
        /// <summary>这次复位后已经完成过一次（完成后再玩、动画中 State 是 Busy，这个仍为真；终审 M1）。</summary>
        public bool HasCompleted { get { return completedRaised; } }
        public bool Paused { get; private set; }

        /// <summary>顺序固定的动作列表；enabled / primary 由 RefreshActions 按当前状态更新。</summary>
        public abstract IList<ExhibitAction> Actions { get; }
        /// <summary>提示语（文案表）。</summary>
        public abstract string Hint { get; }
        protected abstract bool IsComplete { get; }
        protected abstract IEnumerator Run(string actionId);
        /// <summary>回到初始外观（隐藏印文、楼层归零等），不触发事件。</summary>
        protected abstract void ResetVisuals();
        /// <summary>按当前状态更新 Actions 的 enabled / primary。动画中由基类统一置灰。</summary>
        protected abstract void RefreshActions();

        public event Action<TourExhibit> Changed;
        public event Action<TourExhibit> Completed;
        public event Action<TourExhibit, string, int> Performed;

        Coroutine running;
        bool completedRaised;
        bool ownsLoop;

        static float Speed { get { return SpeedForTests > 0f ? SpeedForTests : 1f; } }

        protected virtual void Awake()
        {
            ResetVisuals();
            RefreshAll();
        }

        public ExhibitAction Find(string actionId)
        {
            foreach (var a in Actions) if (a.id == actionId) return a;
            return null;
        }

        public bool Perform(string actionId)
        {
            if (running != null || Paused || !isActiveAndEnabled) return false;
            var action = Find(actionId);
            if (action == null || !action.enabled) return false;
            Step++;
            running = StartCoroutine(Drive(actionId));
            RefreshAll();
            var performed = Performed;
            if (performed != null) performed(this, actionId, Step);
            return true;
        }

        IEnumerator Drive(string actionId)
        {
            yield return Run(actionId);
            running = null;
            bool justCompleted = IsComplete && !completedRaised;
            if (justCompleted) completedRaised = true; // 先记完成再刷新界面：完成那一刻面板就显示完成说明
            RefreshAll();
            if (justCompleted)
            {
                // 完成的小高潮（四站相同）：数字人做胜利动作（锁定脚本的公开方法，不改它）、答对音效、金光。
                GuideAvatarController.OnQuizAnswer(true);
                AudioFeedback.Play(TourSound.Correct);
                if (completeFx != null) completeFx.Play(true);
                var completed = Completed;
                if (completed != null) completed(this);
            }
        }

        public void ResetExhibit()
        {
            if (running != null) StopCoroutine(running);
            running = null;
            StopLoop();
            Paused = false;
            Step = 0;
            completedRaised = false;
            if (completeFx != null) completeFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ResetVisuals();
            RefreshAll();
        }

        public void SetPaused(bool paused)
        {
            if (Paused == paused) return;
            Paused = paused;
            if (ownsLoop) AudioFeedback.PauseLoop(paused);
            RefreshAll();
        }

        void OnDisable()
        {
            // 被收起（舞台隐藏）时不留下在途动画和声音。
            if (running != null) StopCoroutine(running);
            running = null;
            StopLoop();
        }

        /// <summary>重算按钮状态并通知界面。动画中或暂停时所有动作置灰。</summary>
        protected void RefreshAll()
        {
            RefreshActions();
            if (running != null || Paused)
                foreach (var a in Actions) a.enabled = false;
            var changed = Changed;
            if (changed != null) changed(this);
        }

        // ------------------------------------------------------------ 给子类用的等待和缓动（都受暂停和加速影响）

        protected IEnumerator Wait(float seconds)
        {
            float t = 0f;
            float total = seconds / Speed;
            while (t < total)
            {
                if (!Paused) t += Time.deltaTime;
                yield return null;
            }
        }

        /// <summary>在 seconds 内把 apply 从 0 推到 1（smoothstep），最后一定以 1 结束。</summary>
        protected IEnumerator Tween(float seconds, Action<float> apply)
        {
            float t = 0f;
            float total = Mathf.Max(seconds / Speed, 1e-4f);
            apply(0f);
            while (t < total)
            {
                if (!Paused) t += Time.deltaTime;
                apply(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / total)));
                yield return null;
            }
            apply(1f);
        }

        // ------------------------------------------------------------ 给子类用的小工具

        static MaterialPropertyBlock block;

        /// <summary>用 MaterialPropertyBlock 设发光色（材质要打开 _EMISSION，见 BuildExhibits.Glowable）；黑色 = 不亮。</summary>
        protected static void SetEmission(Renderer r, Color color)
        {
            if (r == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", color);
            r.SetPropertyBlock(block);
        }

        /// <summary>用 MaterialPropertyBlock 覆盖主色（含透明度）。</summary>
        protected static void SetColor(Renderer r, Color color)
        {
            if (r == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_Color", color);
            r.SetPropertyBlock(block);
        }

        protected static void ClearBlock(Renderer r)
        {
            if (r != null) r.SetPropertyBlock(null);
        }

        protected static void StopFx(ParticleSystem ps)
        {
            if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        protected void PlaySound(AudioClip clip, float volume = 1f)
        {
            AudioFeedback.PlayClip(clip, volume);
        }

        protected void StartLoop(AudioClip clip, float volume = 1f)
        {
            ownsLoop = AudioFeedback.PlayLoop(clip, volume);
        }

        protected void StopLoop()
        {
            if (!ownsLoop) return;
            ownsLoop = false;
            AudioFeedback.StopLoop();
        }
    }
}

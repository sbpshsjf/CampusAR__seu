using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 数字人导游的动作（任务 7），挂在 AvatarRig 里带 Animator 的 Character1 上，控制器是 TourGuide.controller。
    ///
    /// - 打招呼、拿取、胜利仍由既有的 GuideAvatarController 触发（Wave / Pickup / Win），这里不碰；
    /// - 讲解：轮询 NarrationPlayback（与讲解面板同一个判断）。从"没在播"变成"在播"、或重播回到开头时，
    ///   先 Point（指向地标，朝目标那一侧的手）再进入 Talk 循环；暂停、播完、停止时 Talk 关掉，回到 Idle。
    ///   讲解开始时 GuideAvatarController 照旧会触发 Wave，这里在同一帧把它换成 Point（刚出现时的 Wave 不受影响）；
    /// - 待机：没有手势时，每隔 idleHoldSeconds 在 Idle 混合树的几种变体之间用 idleBlendSeconds 平滑切换；
    /// - 看向用户：手势层（第 1 层，开了 IK Pass）的 OnAnimatorIK 里 SetLookAtPosition(Camera.main 的位置)，权重 lookAtWeight（0.6），
    ///   显示时淡入、隐藏时归零。没有手势时第 1 层是空状态，注视照样作用在第 0 层的待机动作上。
    ///
    /// 执行顺序排在默认脚本之后（Update 晚于界面点击、识别驱动），保证同一帧里看到的讲解状态是最新的，
    /// 且在 Animator 计算状态机之前改好参数。
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class TourGuideAvatar : MonoBehaviour
    {
        // 参数名、状态名与 TourGuide.controller 一致（由 ApplyTourGuideAvatar 生成）。
        public const string TalkParam = "Talk";
        public const string PointParam = "Point";
        public const string PointMirrorParam = "PointMirror";
        public const string IdleVariantParam = "IdleVariant";
        public const string WaveParam = "Wave";
        public const int BaseLayer = 0;
        public const int GestureLayer = 1;
        public const string IdleStateName = "Movement";   // GuideAvatarController 依赖的状态名，Idle 混合树在里面
        public const string EmptyStateName = "Empty";
        public const string TalkStateName = "Talk";
        public const string PointStateName = "Point";

        [Header("看向用户")]
        public bool lookAtUser = true;
        [Range(0f, 1f)] public float lookAtWeight = 0.6f;
        [Range(0f, 1f)] public float bodyWeight = 0.15f;
        [Range(0f, 1f)] public float headWeight = 1f;
        [Range(0f, 1f)] public float eyesWeight = 0f;
        [Range(0f, 1f)] public float clampWeight = 0.5f;
        [Tooltip("显示、隐藏时权重渐变的时长（秒）")]
        public float lookAtFadeSeconds = 0.3f;
        [Tooltip("在这一层的 IK Pass 里设置注视。手势层（第 1 层）在最上面，只在这里设置一次，权重就是 lookAtWeight（-1 = 每个开了 IK Pass 的层都设置，会叠加）")]
        public int lookAtLayer = GestureLayer;

        [Header("讲解")]
        [Tooltip("讲解开始时先指向地标再讲")]
        public bool pointOnNarrationStart = true;
        [Tooltip("Pointing 原片用右手指向自己的右侧；目标在数字人左侧时镜像成左手")]
        public bool clipPointsWithRightHand = true;

        [Header("待机变体（Idle 混合树的子动作数）")]
        public int idleVariantCount = 1;
        public Vector2 idleHoldSeconds = new Vector2(8f, 14f);
        public float idleBlendSeconds = 1f;

        /// <summary>由 AvatarPresenter 设置：数字人当前是否显示。隐藏时看向用户的权重归零。</summary>
        public bool Visible { get; set; }

        /// <summary>由 AvatarPresenter 设置：数字人所在的目标（决定用哪只手指）。</summary>
        public Transform PointTarget { get; set; }

        // 以下只读属性给编辑器回归和排查用。
        public Animator Animator { get { return animator; } }
        public bool Talking { get { return talking; } }
        public int NarrationStarts { get; private set; }
        public float CurrentLookAtWeight { get { return currentWeight; } }
        public int IkCalls { get; private set; }
        public float IdleVariant { get { return idleValue; } }
        public int IdleTarget { get { return idleTarget; } }

        Animator animator;
        bool hasTalk, hasPoint, hasPointMirror, hasIdleVariant, hasWave;
        int talkHash, pointHash, pointMirrorHash, idleVariantHash, waveHash;
        bool talking;
        NarrationState lastState = NarrationState.None;
        float lastTime;
        float currentWeight;
        float idleValue;
        int idleTarget;
        float nextIdleChange;

        void Awake()
        {
            animator = GetComponent<Animator>();
            talkHash = Animator.StringToHash(TalkParam);
            pointHash = Animator.StringToHash(PointParam);
            pointMirrorHash = Animator.StringToHash(PointMirrorParam);
            idleVariantHash = Animator.StringToHash(IdleVariantParam);
            waveHash = Animator.StringToHash(WaveParam);
            RefreshParameters();
            ScheduleIdle();
        }

        /// <summary>控制器换了以后重新查一遍有哪些参数（没有的参数不设，免得 Animator 报警告）。</summary>
        public void RefreshParameters()
        {
            hasTalk = hasPoint = hasPointMirror = hasIdleVariant = hasWave = false;
            if (animator == null || animator.runtimeAnimatorController == null) return;
            foreach (var p in animator.parameters)
            {
                if (p.nameHash == talkHash && p.type == AnimatorControllerParameterType.Bool) hasTalk = true;
                else if (p.nameHash == pointHash && p.type == AnimatorControllerParameterType.Trigger) hasPoint = true;
                else if (p.nameHash == pointMirrorHash && p.type == AnimatorControllerParameterType.Bool) hasPointMirror = true;
                else if (p.nameHash == idleVariantHash && p.type == AnimatorControllerParameterType.Float) hasIdleVariant = true;
                else if (p.nameHash == waveHash && p.type == AnimatorControllerParameterType.Trigger) hasWave = true;
            }
        }

        void Update()
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            UpdateNarration();
            UpdateIdle();
            float target = Visible && lookAtUser ? lookAtWeight : 0f;
            float step = lookAtFadeSeconds > 0f ? Time.deltaTime / lookAtFadeSeconds * Mathf.Max(lookAtWeight, 0.01f) : 1f;
            currentWeight = Mathf.MoveTowards(currentWeight, target, step);
        }

        void UpdateNarration()
        {
            var manager = NarrationManager.Instance;
            var state = NarrationPlayback.GetState(manager);
            float time = state == NarrationState.Playing && manager.audioSource != null ? manager.audioSource.time : 0f;
            // 从头开始：之前没在播（暂停后继续不算），或者播放中进度跳回开头（重播）。
            bool started = state == NarrationState.Playing
                && ((lastState != NarrationState.Playing && lastState != NarrationState.Paused) || (lastState == NarrationState.Playing && time + 0.5f < lastTime));
            lastState = state;
            lastTime = time;

            talking = state == NarrationState.Playing || QAAnswerSpeech.AnySpeaking; // 回答朗读（2026-10-12）也做说话动作；指向手势仍只在讲解开始时
            if (hasTalk) animator.SetBool(talkHash, talking);
            if (!started) return;

            NarrationStarts++;
            if (!pointOnNarrationStart || !hasPoint) return;
            if (hasWave) animator.ResetTrigger(waveHash); // NarrationManager.Play / Restart 刚触发的 Wave：讲解开始改为指向地标
            if (hasPointMirror) animator.SetBool(pointMirrorHash, ShouldMirrorPoint());
            animator.SetTrigger(pointHash);
        }

        /// <summary>目标在数字人左手一侧时镜像（原片用右手指向右侧）。</summary>
        bool ShouldMirrorPoint()
        {
            if (PointTarget == null) return false;
            Vector3 local = transform.InverseTransformPoint(PointTarget.position);
            bool targetOnRight = local.x > 0f;
            return clipPointsWithRightHand ? !targetOnRight : targetOnRight;
        }

        void UpdateIdle()
        {
            if (!hasIdleVariant || idleVariantCount <= 1) return;
            // 只在纯待机时换：第二层没有手势、不在讲解、不在过渡中。
            bool idle = !talking && !animator.IsInTransition(GestureLayer) && animator.GetCurrentAnimatorStateInfo(GestureLayer).IsName(EmptyStateName);
            if (idle && Time.time >= nextIdleChange)
            {
                int next = Random.Range(0, idleVariantCount - 1);
                idleTarget = next >= idleTarget ? next + 1 : next; // 换成另一个
                ScheduleIdle();
            }
            float step = idleBlendSeconds > 0f ? Time.deltaTime / idleBlendSeconds : 1f;
            idleValue = Mathf.MoveTowards(idleValue, idleTarget, step);
            animator.SetFloat(idleVariantHash, idleValue);
        }

        void ScheduleIdle()
        {
            nextIdleChange = Time.time + Random.Range(idleHoldSeconds.x, Mathf.Max(idleHoldSeconds.x, idleHoldSeconds.y));
        }

        /// <summary>编辑器回归用：立刻切到指定的待机变体（不等计时）。</summary>
        public void ForceIdleVariant(int index)
        {
            idleTarget = Mathf.Clamp(index, 0, Mathf.Max(0, idleVariantCount - 1));
            ScheduleIdle();
        }

        void OnAnimatorIK(int layerIndex)
        {
            IkCalls++;
            if (lookAtLayer >= 0 && layerIndex != lookAtLayer) return;
            var cam = Camera.main;
            if (cam == null || currentWeight <= 0f)
            {
                animator.SetLookAtWeight(0f);
                return;
            }
            animator.SetLookAtWeight(currentWeight, bodyWeight, headWeight, eyesWeight, clampWeight);
            animator.SetLookAtPosition(cam.transform.position);
        }
    }
}

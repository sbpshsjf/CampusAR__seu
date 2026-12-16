using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 叮东吉祥物的动作驱动（2026-10-20，代替 Character1 上的 TourGuideAvatar），挂在叮东根物体上，控制器是 Dingdong.controller。
    ///
    /// - 打招呼、问答、答对仍由 GuideAvatarController 触发（Wave / Pickup / Win），这里不改它；
    /// - 出现：AvatarPresenter 调 OnPresented() → Greet（蹦出来挥手）；随后 greetWindowSeconds 内 GuideAvatarController 发来的 Wave 作废，免得连挥两次；
    /// - 讲解：判断方法与 TourGuideAvatar 相同。从头开始时把 Wave 换成 Point（朝地标一侧的手：PointSide 1 = 左手），讲解或回答朗读时 Talk 为真；朗读结束点一次头（Nod）；
    /// - 答对：发现 Win 触发的那一帧（本组件排在默认脚本之后、Animator 之前）从「洗牌袋」里取一种花样设 WinVariant（0 欢呼、1 点赞、2 爱心），不连续重复；
    /// - 待机：纯待机时每隔 idleHoldSeconds 在三种待机之间换；
    /// - 被摸（2026-10-24，DingdongInteraction 调 PlayReaction）：害羞（比心 + 扭捏、扭头不看游客）、转圈（欢呼 + 原地转一圈小跳）、
    ///   跳舞（挥手 + 左右摇摆蹦跳）。动作片段之外的转身、蹦跳在 LateUpdate 里叠加到根物体的本地位姿上（Root Motion 是关的），做完复位；
    /// - LateUpdate（Animator 之后）叠加：嘴巴按声音大小开合（读不到声音时按随机节奏）、随机眨眼、头转向游客（最多 lookAtMaxDegrees）。
    ///   嘴型在贴合头部曲面的形态间插值。眨眼和旧版模型的嘴骨缩放轴在 Awake 时按根物体的上方向找。
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class DingdongGuide : MonoBehaviour
    {
        public const string TalkParam = "Talk", PointParam = "Point", PointMirrorParam = "PointMirror", PointSideParam = "PointSide",
            IdleVariantParam = "IdleVariant", WaveParam = "Wave", GreetParam = "Greet", NodParam = "Nod", WinParam = "Win", WinVariantParam = "WinVariant";
        public const string MoveSpeedParam = "MoveSpeed";
        public const int GestureLayer = 1;
        public const string IdleStateName = "Movement", EmptyStateName = "Empty", TalkStateName = "Talk", PointStateName = "Point";

        [Header("待机")]
        public int idleVariantCount = 3;
        public Vector2 idleHoldSeconds = new Vector2(8f, 14f);
        public float idleBlendSeconds = 1f;

        [Header("出现")]
        [Tooltip("出现后这段时间内收到的 Wave 作废（Greet 已经挥过手）")]
        public float greetWindowSeconds = 0.5f;

        [Header("看向游客")]
        public bool lookAtUser = true;
        public float lookAtMaxDegrees = 25f;
        public float lookAtFadeSeconds = 0.3f;

        [Header("眨眼")]
        public Vector2 blinkInterval = new Vector2(2.5f, 6f);
        public float blinkSeconds = 0.12f;
        [Range(0f, 1f)] public float doubleBlinkChance = 0.2f;

        [Header("嘴巴")]
        public float mouthGain = 8f;
        public float mouthAttack = 0.05f;
        public float mouthRelease = 0.08f;
        [Tooltip("不说话时闭嘴的时间常数（0.1 s 内闭上）")]
        public float mouthCloseSeconds = 0.025f;
        [Tooltip("读不到声音时的开合节奏")]
        public float fallbackHz = 4f;

        public enum Reaction { Shy, Spin, Dance }

        [Header("被摸的反应（2026-10-24）")]
        public float shySeconds = 1.8f;
        public float spinSeconds = 1.1f;
        public float danceSeconds = 2.6f;
        [Tooltip("蹦跳的高度（模型本地单位，身高约 1.1）")]
        public float hopHeight = 0.08f;

        public bool Visible
        {
            get { return visible; }
            set { if (visible && !value) ResetPose(); visible = value; }
        }

        /// <summary>正在做被摸的反应。</summary>
        public bool Reacting { get { return reaction >= 0 && Time.time - reactionStart < reactionSeconds; } }
        public int ReactionCount { get; private set; }
        public Transform PointTarget { get; set; }

        public Animator Animator { get { return animator; } }
        public bool Talking { get { return talking; } }
        public int NarrationStarts { get; private set; }
        public float MouthOpen { get; private set; }
        public float BlinkAmount { get; private set; }
        public float CurrentLookAtWeight { get; private set; }
        /// <summary>头部正前方与「头 → 相机」方向的夹角（度），叠加注视之后。</summary>
        public float HeadLookAngle { get; private set; }
        /// <summary>注视叠加的转角（度）。</summary>
        public float LookOffsetDegrees { get; private set; }
        public float IdleVariant { get { return idleValue; } }
        public int IdleTarget { get { return idleTarget; } }
        public int LastWinVariant { get; private set; }
        public int GreetCount { get; private set; }
        public bool UsingFallbackMouth { get; private set; }
        public Transform HeartBone { get { return heart; } }
        /// <summary>叮东对话问答：走路时的 MoveSpeed（0 = 站着；每帧写进 Animator，免得别的脚本切回待机时丢掉）。</summary>
        public float MoveSpeed { get; private set; }

        public void SetMoveSpeed(float speed)
        {
            MoveSpeed = Mathf.Max(0f, speed);
            if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null) animator.SetFloat(MoveSpeedParam, MoveSpeed);
        }

        Animator animator;
        Transform head, mouth, eyeL, eyeR, heart;
        int mouthAxis = 1, eyeAxis = 1;
        static readonly string[] MouthShapes = { "MouthOpen33", "MouthOpen67", "MouthOpen100" };
        SkinnedMeshRenderer mouthSkin;
        int[] mouthShapeIndices;
        Vector3 headForwardLocal = Vector3.forward;
        bool visible;
        bool talking, wasSpeech;
        NarrationState lastState = NarrationState.None;
        float lastTime;
        float shownAt = -100f;
        bool winSeen;
        readonly int[] winBag = { 0, 1, 2 };
        int winIndex = 3;
        float idleValue;
        int idleTarget;
        float nextIdleChange;
        float nextBlink, blinkStart = -1f;
        bool secondBlink;
        float silentSince = -1f;
        readonly float[] samples = new float[256];
        int reaction = -1;
        float reactionStart, reactionSeconds;
        int forcedWinVariant = -1;
        Vector3 basePosition;
        Quaternion baseRotation = Quaternion.identity;

        void Awake()
        {
            animator = GetComponent<Animator>();
            head = Find(transform, "Head"); mouth = Find(transform, "Mouth"); heart = Find(transform, "Heart");
            eyeL = Find(transform, "Eye_L"); eyeR = Find(transform, "Eye_R");
            // 绑定姿势下：头部「正前方」= 根物体 +Z；Mouth / Eye 的竖直轴 = 与根物体上方向最接近的本地轴
            if (head != null) headForwardLocal = Quaternion.Inverse(head.rotation) * transform.forward;
            BindMouthShapes();
            if (mouth != null) mouthAxis = VerticalAxis(mouth);
            if (eyeL != null) eyeAxis = VerticalAxis(eyeL);
            LastWinVariant = -1;
            ScheduleIdle();
            ScheduleBlink();
        }

        void BindMouthShapes()
        {
            var skin = GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (skin == null || skin.sharedMesh == null) return;
            var indices = new int[MouthShapes.Length];
            for (int i = 0; i < indices.Length; i++)
            {
                indices[i] = skin.sharedMesh.GetBlendShapeIndex(MouthShapes[i]);
                if (indices[i] < 0) return;
            }
            mouthSkin = skin;
            mouthShapeIndices = indices;
        }

        int VerticalAxis(Transform bone)
        {
            Vector3 up = transform.up;
            float x = Mathf.Abs(Vector3.Dot(bone.right, up)), y = Mathf.Abs(Vector3.Dot(bone.up, up)), z = Mathf.Abs(Vector3.Dot(bone.forward, up));
            return x >= y && x >= z ? 0 : (y >= z ? 1 : 2);
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var found = Find(child, name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>由 AvatarPresenter 在叮东出现、换目标、进入迎接站位时调用：蹦出来挥手。</summary>
        public void OnPresented()
        {
            if (animator == null) return;
            animator.ResetTrigger(WaveParam);
            animator.SetTrigger(GreetParam);
            shownAt = Time.time;
            GreetCount++;
        }

        /// <summary>被摸：做一个反应（动作片段 + 根物体上叠加的转身 / 蹦跳）。正在做反应时忽略，返回 false。</summary>
        public bool PlayReaction(Reaction kind)
        {
            if (animator == null || !visible || Reacting) return false;
            if (reaction < 0) { basePosition = transform.localPosition; baseRotation = transform.localRotation; }
            reaction = (int)kind;
            reactionStart = Time.time;
            reactionSeconds = kind == Reaction.Shy ? shySeconds : kind == Reaction.Spin ? spinSeconds : danceSeconds;
            ReactionCount++;
            if (kind == Reaction.Dance)
            {
                animator.ResetTrigger(GreetParam);
                animator.SetTrigger(WaveParam);
            }
            else
            {
                forcedWinVariant = kind == Reaction.Shy ? 2 : 0; // 2 爱心（比心）、0 欢呼
                animator.SetTrigger(WinParam);
            }
            return true;
        }

        /// <summary>
        /// 反应的根物体叠加：u = 进度 0～1。害羞：低头侧身左右扭（绕竖直轴 ±18°、侧倾 ±6°）；
        /// 转圈：缓入缓出转 360°，中间小跳一下；跳舞：每拍蹦一下，左右摇摆、侧倾。
        /// </summary>
        void ApplyReaction()
        {
            if (reaction < 0) return;
            float t = Time.time - reactionStart;
            if (t >= reactionSeconds)
            {
                transform.localPosition = basePosition;
                transform.localRotation = baseRotation;
                reaction = -1;
                return;
            }
            float u = t / Mathf.Max(0.01f, reactionSeconds);
            float fade = Mathf.Clamp01(Mathf.Min(u, 1f - u) * 6f); // 头尾 1/6 淡入淡出
            float yaw = 0f, roll = 0f, pitch = 0f, lift = 0f;
            switch ((Reaction)reaction)
            {
                case Reaction.Shy:
                    yaw = Mathf.Sin(u * Mathf.PI * 4f) * 18f * fade;
                    roll = Mathf.Sin(u * Mathf.PI * 4f + 0.6f) * 6f * fade;
                    pitch = 8f * fade; // 低头
                    break;
                case Reaction.Spin:
                    yaw = Mathf.SmoothStep(0f, 360f, u);
                    lift = Mathf.Sin(u * Mathf.PI) * hopHeight;
                    break;
                default:
                    lift = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 6f)) * hopHeight * fade;
                    yaw = Mathf.Sin(u * Mathf.PI * 3f) * 20f * fade;
                    roll = Mathf.Sin(u * Mathf.PI * 6f) * 8f * fade;
                    break;
            }
            transform.localPosition = basePosition + Vector3.up * lift;
            transform.localRotation = baseRotation * Quaternion.Euler(pitch, yaw, roll);
        }

        /// <summary>隐藏时复位：闭嘴、睁眼、注视归零、清掉所有触发、手势层回到 Empty（爱心收回）。</summary>
        public void ResetPose()
        {
            if (reaction >= 0) { transform.localPosition = basePosition; transform.localRotation = baseRotation; reaction = -1; }
            forcedWinVariant = -1;
            MouthOpen = 0f; BlinkAmount = 0f; CurrentLookAtWeight = 0f; LookOffsetDegrees = 0f;
            blinkStart = -1f; secondBlink = false; silentSince = -1f; UsingFallbackMouth = false;
            if (animator == null || animator.runtimeAnimatorController == null) return;
            foreach (var p in animator.parameters)
                if (p.type == AnimatorControllerParameterType.Trigger) animator.ResetTrigger(p.nameHash);
            animator.Play(EmptyStateName, GestureLayer, 0f);
            animator.Update(0f);
            ApplyFace();
        }

        public void ForceIdleVariant(int index)
        {
            idleTarget = Mathf.Clamp(index, 0, Mathf.Max(0, idleVariantCount - 1));
            ScheduleIdle();
        }

        void Update()
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            UpdateNarration();
            UpdateGreet();
            UpdateWin();
            UpdateIdle();
            animator.SetFloat(MoveSpeedParam, MoveSpeed); // 叮东对话问答：走动
            bool shy = reaction == (int)Reaction.Shy && Reacting; // 害羞：不看游客
            float target = visible && lookAtUser && !shy ? 1f : 0f;
            CurrentLookAtWeight = Mathf.MoveTowards(CurrentLookAtWeight, target, lookAtFadeSeconds > 0f ? Time.deltaTime / lookAtFadeSeconds : 1f);
        }

        void UpdateNarration()
        {
            var manager = NarrationManager.Instance;
            var state = NarrationPlayback.GetState(manager);
            float time = state == NarrationState.Playing && manager.audioSource != null ? manager.audioSource.time : 0f;
            bool started = state == NarrationState.Playing
                && ((lastState != NarrationState.Playing && lastState != NarrationState.Paused) || (lastState == NarrationState.Playing && time + 0.5f < lastTime));
            lastState = state;
            lastTime = time;

            bool speech = QAAnswerSpeech.AnySpeaking || DingdongVoice.AnySpeaking; // 叮东自己说话（2026-10-24）也做说话动作、张嘴
            talking = state == NarrationState.Playing || speech;
            animator.SetBool(TalkParam, talking);
            if (wasSpeech && !speech) animator.SetTrigger(NodParam);
            wasSpeech = speech;
            if (!started) return;

            NarrationStarts++;
            animator.ResetTrigger(WaveParam); // NarrationManager.Play / Restart 经 GuideAvatarController 触发的 Wave：讲解开始改为指向地标
            bool left = TargetOnLeft();
            animator.SetBool(PointMirrorParam, left);
            animator.SetFloat(PointSideParam, left ? 1f : 0f);
            animator.SetTrigger(PointParam);
        }

        /// <summary>
        /// 地标在叮东自己的左侧时用左手。叮东面朝根物体 +Z，Unity 是左手坐标系，它自己的左侧是本地 -X
        /// （生成器里的 +X 是叮东的左侧，FBX 导入 Unity 时 X 轴镜像）。2026-10-21 任务 7 的旧检查发现原来写反了。
        /// </summary>
        bool TargetOnLeft()
        {
            return PointTarget != null && transform.InverseTransformPoint(PointTarget.position).x < 0f;
        }

        void UpdateGreet()
        {
            if (Time.time - shownAt < greetWindowSeconds && animator.GetBool(WaveParam)) animator.ResetTrigger(WaveParam);
        }

        void UpdateWin()
        {
            bool win = animator.GetBool(WinParam);
            if (win && !winSeen)
            {
                if (forcedWinVariant >= 0) { LastWinVariant = forcedWinVariant; forcedWinVariant = -1; } // 被摸的反应指定了花样
                else
                {
                    if (winIndex >= winBag.Length) Shuffle();
                    LastWinVariant = winBag[winIndex++];
                }
                animator.SetInteger(WinVariantParam, LastWinVariant);
            }
            winSeen = win;
        }

        /// <summary>洗牌袋：三种花样打乱后依次用完再洗；新一袋的第一个不与上一个相同。</summary>
        void Shuffle()
        {
            for (int i = winBag.Length - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int t = winBag[i]; winBag[i] = winBag[j]; winBag[j] = t;
            }
            if (winBag[0] == LastWinVariant) { int t = winBag[0]; winBag[0] = winBag[1]; winBag[1] = t; }
            winIndex = 0;
        }

        void UpdateIdle()
        {
            if (idleVariantCount <= 1) return;
            bool idle = !talking && !animator.IsInTransition(GestureLayer) && animator.GetCurrentAnimatorStateInfo(GestureLayer).IsName(EmptyStateName);
            if (idle && Time.time >= nextIdleChange)
            {
                int next = Random.Range(0, idleVariantCount - 1);
                idleTarget = next >= idleTarget ? next + 1 : next;
                ScheduleIdle();
            }
            idleValue = Mathf.MoveTowards(idleValue, idleTarget, idleBlendSeconds > 0f ? Time.deltaTime / idleBlendSeconds : 1f);
            animator.SetFloat(IdleVariantParam, idleValue);
        }

        void ScheduleIdle() { nextIdleChange = Time.time + Random.Range(idleHoldSeconds.x, Mathf.Max(idleHoldSeconds.x, idleHoldSeconds.y)); }
        void ScheduleBlink() { nextBlink = Time.time + Random.Range(blinkInterval.x, Mathf.Max(blinkInterval.x, blinkInterval.y)); }

        void LateUpdate()
        {
            if (animator == null || !animator.isActiveAndEnabled) return;
            if (!visible) { ApplyFace(); return; }
            ApplyReaction(); // 先摆根物体，注视按摆好后的头部朝向算
            UpdateMouth();
            UpdateBlink();
            ApplyFace();
            ApplyLook();
        }

        void UpdateMouth()
        {
            float target = 0f;
            AudioSource source = null;
            var speech = QAAnswerSpeech.SpeakingNow;
            var own = DingdongVoice.SpeakingNow;
            if (own != null && own.Speaking) source = own.Source;
            else if (speech != null && speech.Source != null && speech.Source.isPlaying) source = speech.Source;
            else if (NarrationPlayback.GetState(NarrationManager.Instance) == NarrationState.Playing) source = NarrationManager.Instance.audioSource;
            bool fallback = false;
            if (talking)
            {
                float rms = 0f;
                if (source != null && source.isPlaying)
                {
                    source.GetOutputData(samples, 0);
                    float sum = 0f;
                    for (int i = 0; i < samples.Length; i++) sum += samples[i] * samples[i];
                    rms = Mathf.Sqrt(sum / samples.Length);
                }
                if (rms < 1e-4f)
                {
                    if (silentSince < 0f) silentSince = Time.time;
                    fallback = Time.time - silentSince >= 0.3f || source == null;
                }
                else silentSince = -1f;
                target = fallback ? 0.25f + 0.55f * Mathf.Abs(Mathf.PerlinNoise(Time.time * fallbackHz, 0.3f) * 2f - 1f) * 1.4f
                                  : Mathf.Clamp01((rms - 0.005f) * mouthGain);
                target = Mathf.Clamp01(target);
            }
            else silentSince = -1f;
            UsingFallbackMouth = fallback;
            float tau = !talking ? mouthCloseSeconds : (target > MouthOpen ? mouthAttack : mouthRelease);
            MouthOpen = Mathf.Lerp(MouthOpen, target, tau > 0f ? 1f - Mathf.Exp(-Time.deltaTime / tau) : 1f);
            if (!talking && MouthOpen < 0.002f) MouthOpen = 0f;
        }

        void UpdateBlink()
        {
            if (blinkStart < 0f && Time.time >= nextBlink)
            {
                blinkStart = Time.time;
                secondBlink = Random.value < doubleBlinkChance;
            }
            if (blinkStart >= 0f)
            {
                float u = (Time.time - blinkStart) / Mathf.Max(0.01f, blinkSeconds);
                BlinkAmount = u < 1f ? 1f - Mathf.Abs(u * 2f - 1f) : 0f;
                if (u >= 1f)
                {
                    if (secondBlink) { secondBlink = false; blinkStart = Time.time + 0.08f; }
                    else { blinkStart = -1f; ScheduleBlink(); }
                }
            }
            else BlinkAmount = 0f;
        }

        /// <summary>
        /// 嘴型在闭口、三分之一、三分之二和全开之间插值；眼睛竖直缩放 = 基准 × (1 - 0.9 × 闭眼)，基准保留点赞时的眨一只眼。
        /// 基准不能直接取当前值再相乘：只在点赞里变化的 Eye_L 有缩放曲线，Eye_R 的常数曲线导入时被删了，Animator 不会每帧写回，
        /// 直接乘会一次次累积、把右眼压扁（2026-10-21 用户发现「只有一只眼」）。所以当前值等于上一帧自己写的值时，沿用上一帧的基准。
        /// </summary>
        void ApplyFace()
        {
            if (mouthSkin != null)
            {
                float sample = Mathf.Clamp01(MouthOpen) * mouthShapeIndices.Length;
                for (int i = 0; i < mouthShapeIndices.Length; i++)
                    mouthSkin.SetBlendShapeWeight(mouthShapeIndices[i], 100f * Mathf.Max(0f, 1f - Mathf.Abs(sample - (i + 1))));
            }
            else if (mouth != null) mouth.localScale = WithAxis(mouth.localScale, mouthAxis, Mathf.Max(0.001f, MouthOpen));
            float eye = 1f - 0.9f * BlinkAmount;
            ApplyEye(eyeL, eye, ref eyeBaseL, ref eyeWrittenL);
            ApplyEye(eyeR, eye, ref eyeBaseR, ref eyeWrittenR);
        }

        float eyeBaseL = 1f, eyeBaseR = 1f, eyeWrittenL = float.NaN, eyeWrittenR = float.NaN;

        void ApplyEye(Transform bone, float factor, ref float baseValue, ref float written)
        {
            if (bone == null) return;
            float current = Axis(bone.localScale, eyeAxis);
            if (!(Mathf.Abs(current - written) < 1e-6f)) baseValue = current;   // Animator 这一帧写过（或第一次）
            written = baseValue * factor;
            bone.localScale = WithAxis(bone.localScale, eyeAxis, written);
        }

        static float Axis(Vector3 v, int axis) { return axis == 0 ? v.x : (axis == 1 ? v.y : v.z); }
        static Vector3 WithAxis(Vector3 v, int axis, float value)
        {
            if (axis == 0) v.x = value; else if (axis == 1) v.y = value; else v.z = value;
            return v;
        }

        void ApplyLook()
        {
            var cam = Camera.main;
            if (head == null || cam == null) return;
            Vector3 forward = head.rotation * headForwardLocal;
            Vector3 toCam = cam.transform.position - head.position;
            if (toCam.sqrMagnitude < 1e-6f) return;
            float angle = Vector3.Angle(forward, toCam);
            float turn = Mathf.Min(angle, lookAtMaxDegrees) * CurrentLookAtWeight;
            LookOffsetDegrees = turn;
            if (turn > 0.01f && angle > 0.01f)
            {
                var full = Quaternion.FromToRotation(forward, toCam);
                head.rotation = Quaternion.Slerp(Quaternion.identity, full, turn / angle) * head.rotation;
            }
            HeadLookAngle = Vector3.Angle(head.rotation * headForwardLocal, toCam);
        }
    }
}

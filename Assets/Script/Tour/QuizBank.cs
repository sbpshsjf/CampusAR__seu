using System;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 问答挑战题库（任务 9）：按 locationId 分组，每题有题干、A / B / C 三个选项、正确项、讲解、出处和"是否已校核"。
    /// 资源固定放在 Assets/Resources/Quiz/QuizBank.asset，运行时用 <see cref="Load"/> 读取。
    /// - 只有已校核的题目会出现；勾选 <see cref="devMode"/> 后未校核的题目也出现，但只在编辑器和 Development Build 里生效。
    /// - 每组 3～5 题。某个地标可用的题目不足 3 题时，这个地标不开放挑战；超过 5 题时每轮随机抽 5 题。
    /// - 题库一题都没有时，GuideQuizDefaults 照旧装占位题（验证链路用）。
    /// 题目由菜单 SRTP/内容/写入问答题库（任务 9）从 ApplyQuizChallenge.Questions 写入，改题目时改那里再执行菜单。
    /// </summary>
    [CreateAssetMenu(menuName = "SRTP/Quiz Bank", fileName = "QuizBank")]
    public sealed class QuizBank : ScriptableObject
    {
        public const string ResourcePath = "Quiz/QuizBank";
        public const int MinQuestions = 3;
        public const int MaxQuestions = 5;

        [Serializable]
        public sealed class Question
        {
            [TextArea(2, 4)] public string question;
            public string optionA;
            public string optionB;
            public string optionC;
            [Tooltip("0 = A，1 = B，2 = C")]
            [Range(0, 2)] public int correct;
            [TextArea(2, 4)] public string explanation;
            [Tooltip("例如：讲解稿·四牌楼大门（2026-10-01 用户确认）")]
            public string source;
            [Tooltip("用户提供或确认过的题目才勾选；没勾的只在开发模式下出现")]
            public bool verified;

            public string Option(int index)
            {
                switch (index)
                {
                    case 0: return optionA;
                    case 1: return optionB;
                    case 2: return optionC;
                    default: return "";
                }
            }
        }

        [Serializable]
        public sealed class Group
        {
            public string locationId;
            public string landmarkName;
            public List<Question> questions = new List<Question>();
        }

        [Tooltip("开发模式：未校核的题目也出现。只在编辑器和 Development Build 里生效，正式包里勾了也不显示。")]
        public bool devMode;

        [Tooltip("倒计时（可选，默认关闭）：每题限时，超时算答错并显示讲解")]
        public bool countdownEnabled;
        [Min(3f)] public float countdownSeconds = 20f;

        public List<Group> groups = new List<Group>();

        /// <summary>一键回归用：不为 null 时代替资源上的 devMode 勾选框（同样只在编辑器和 Development Build 里生效）。</summary>
        public static bool? DevModeOverride;

        /// <summary>一键回归用：不为 null 时 Load() 返回这个临时题库（3 / 4 / 5 题的组、未校核题目、倒计时），题库资源本身不改。</summary>
        public static QuizBank TestOverride;

        static QuizBank cached;

        /// <summary>读取 Resources/Quiz/QuizBank；没有这个资源时返回 null。</summary>
        public static QuizBank Load()
        {
            if (TestOverride != null) return TestOverride;
            if (cached == null) cached = Resources.Load<QuizBank>(ResourcePath);
            return cached;
        }

        /// <summary>开发模式能否生效：编辑器或 Development Build。</summary>
        public static bool DevBuild { get { return Application.isEditor || Debug.isDebugBuild; } }

        public bool DevModeActive { get { return DevBuild && (DevModeOverride.HasValue ? DevModeOverride.Value : devMode); } }

        public int QuestionCount
        {
            get
            {
                int count = 0;
                if (groups != null)
                    foreach (var group in groups)
                        if (group != null && group.questions != null) count += group.questions.Count;
                return count;
            }
        }

        /// <summary>一题都没有：这时由 GuideQuizDefaults 提供占位题。</summary>
        public bool IsEmpty { get { return QuestionCount == 0; } }

        public Group Find(string locationId)
        {
            if (groups == null || string.IsNullOrEmpty(locationId)) return null;
            foreach (var group in groups)
                if (group != null && string.Equals((group.locationId ?? "").Trim(), locationId.Trim(), StringComparison.OrdinalIgnoreCase)) return group;
            return null;
        }

        /// <summary>这一组里当前能出的题（已校核的；开发模式下加上未校核的），保持题库里的顺序。</summary>
        public List<Question> Playable(Group group, bool includeUnverified)
        {
            var result = new List<Question>();
            if (group == null || group.questions == null) return result;
            foreach (var question in group.questions)
                if (question != null && (question.verified || includeUnverified)) result.Add(question);
            return result;
        }

        public List<Question> Playable(Group group)
        {
            return Playable(group, DevModeActive);
        }

        /// <summary>
        /// 星级（用户 2026-10-06 确认）：正确率 ≥ 80% 三星，≥ 50% 两星，其余一星；没有题目时 0 星。
        /// 例如 4 题：4/4 三星，3/4、2/4 两星；5 题：5/5、4/5 三星，3/5 两星，2/5 以下一星。
        /// </summary>
        public static int Stars(int correct, int total)
        {
            if (total <= 0) return 0;
            if (correct * 5 >= total * 4) return 3;
            if (correct * 2 >= total) return 2;
            return 1;
        }
    }
}

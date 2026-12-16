using System;
using UnityEngine;

public sealed class GuideQuizDefaults : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var allControllers = Resources.FindObjectsOfTypeAll<QuizChallengeController>();
        foreach (var candidate in allControllers)
        {
            if (candidate != null && candidate.gameObject.scene.IsValid())
                EnsureDefaults(candidate);
        }
    }

public static void EnsureDefaults(QuizChallengeController controller)
    {
        EnsureDefaults(controller, SRTP.Tour.QuizBank.Load());
    }

    /// <summary>
    /// 任务 9：题库 QuizBank（Resources/Quiz/QuizBank）里有题时，一律从题库装题；
    /// 题库没有题（或没有这个资源）时，才按原来的做法装下面的占位题。
    /// </summary>
    public static void EnsureDefaults(QuizChallengeController controller, SRTP.Tour.QuizBank bank)
    {
        if (controller == null)
            return;

        if (bank != null && !bank.IsEmpty)
        {
            InstallFromBank(controller, bank);
            return;
        }

        var field = typeof(QuizChallengeController).GetField("quizSets");
        if (field == null)
            return;

        if (HasExpectedCatalog(field.GetValue(controller)))
            return;

        var setType = typeof(QuizChallengeController.LandmarkQuizSet);
        var questionType = typeof(QuizChallengeController.QuizQuestion);
        var sets = Array.CreateInstance(setType, 4);
        // TODO: replace metadata-only prompts with source-checked campus-history facts when archival material is supplied.


        sets.SetValue(CreateSet(setType, questionType, "seu_mei_01", "梅庵",
            new[]
            {
                CreateQuestion(questionType, "[识别题] 当前识别到的地点名称是什么？", "梅庵", "大礼堂", "前工院", 0, "项目中的 LandmarkNarration 将该 LocationId 映射为“梅庵”。"),
                CreateQuestion(questionType, "[理解题] 梅庵当前配置了哪些可播放的导览资源？", "讲解音频和视频", "只有文字，没有媒体", "只有游戏音效", 0, "项目配置确认存在 Assets/Audio/MeiIntro.MP3 和 Assets/Intro_Video/Meian_Video.mp4。"),
                CreateQuestion(questionType, "[观察题] 梅庵配置使用的 LocationId 是什么？", "seu_dlt_01", "seu_mei_01", "seu_qian_01", 1, "该值来自梅庵 ImageTarget 的 LandmarkNarration.locationId。")
            }), 0);

        sets.SetValue(CreateSet(setType, questionType, "seu_dlt_01", "大礼堂",
            new[]
            {
                CreateQuestion(questionType, "[识别题] 当前识别到的地点名称是什么？", "梅庵", "大礼堂", "四牌楼大门", 1, "项目中的 LandmarkNarration 将该 LocationId 映射为“大礼堂”。"),
                CreateQuestion(questionType, "[理解题] 大礼堂当前配置了哪些可播放的导览资源？", "讲解音频和视频", "只有文字，没有媒体", "只有游戏音效", 0, "项目配置确认存在 Assets/Audio/HallIntro.MP3 和 Assets/Intro_Video/Hall_Video.mp4。"),
                CreateQuestion(questionType, "[观察题] 大礼堂配置使用的 LocationId 是什么？", "seu_mei_01", "seu_dlt_01", "seu_door_01", 1, "该值来自大礼堂 ImageTarget 的 LandmarkNarration.locationId。")
            }), 1);

        sets.SetValue(CreateSet(setType, questionType, "seu_door_01", "四牌楼大门",
            new[]
            {
                CreateQuestion(questionType, "[识别题] 当前识别到的地点名称是什么？", "四牌楼大门", "梅庵", "前工院", 0, "项目中的 LandmarkNarration 将该 LocationId 映射为“四牌楼大门”。"),
                CreateQuestion(questionType, "[理解题] 四牌楼大门当前配置了哪种讲解媒体？", "讲解音频", "讲解视频", "没有讲解媒体", 0, "项目配置确认存在 Assets/Audio/GateIntro.MP3；该地点的 videoClip 为空。"),
                CreateQuestion(questionType, "[观察题] 四牌楼大门配置使用的 LocationId 是什么？", "seu_dlt_01", "seu_door_01", "seu_mei_01", 1, "该值来自四牌楼大门 ImageTarget 的 LandmarkNarration.locationId。")
            }), 2);

        sets.SetValue(CreateSet(setType, questionType, "seu_qian_01", "前工院",
            new[]
            {
                CreateQuestion(questionType, "[识别题] 当前识别到的地点名称是什么？", "前工院", "大礼堂", "四牌楼大门", 0, "项目中的 LandmarkNarration 将该 LocationId 映射为“前工院”。"),
                CreateQuestion(questionType, "[理解题] 前工院当前配置了哪些可播放的导览资源？", "讲解音频和视频", "只有文字，没有媒体", "只有游戏音效", 0, "项目配置确认存在 Assets/Audio/QianIntro.MP3 和 Assets/Intro_Video/Qian_Video.mp4。"),
                CreateQuestion(questionType, "[观察题] 前工院配置使用的 LocationId 是什么？", "seu_mei_01", "seu_qian_01", "seu_dlt_01", 1, "该值来自前工院 ImageTarget 的 LandmarkNarration.locationId。")
            }), 3);

        field.SetValue(controller, sets);
        Debug.Log("[GuideQuizDefaults] Installed four verified landmark quiz sets (12 questions). Historical facts remain TODO until sourced.");
    }

    /// <summary>
    /// 任务 9：重新装题。切换开发模式之后，或者某个地标的题目超过 5 题、需要重新随机抽题时调用。
    /// </summary>
    public static void Reload(QuizChallengeController controller)
    {
        EnsureDefaults(controller);
    }

    /// <summary>任务 9：题库里有地标的可用题目超过 5 题（每轮要重新抽题）。</summary>
    public static bool NeedsRedraw(SRTP.Tour.QuizBank bank)
    {
        if (bank == null || bank.groups == null)
            return false;
        foreach (var group in bank.groups)
            if (bank.Playable(group).Count > QuizChallengeController.MaxQuestionCount)
                return true;
        return false;
    }

    static readonly System.Collections.Generic.Dictionary<int, string> lastInstall = new System.Collections.Generic.Dictionary<int, string>();

    /// <summary>
    /// 任务 9：把题库换成 QuizChallengeController 的 quizSets。
    /// 只装能出的题（已校核的；开发模式下加上未校核的）；不足 3 题的地标不装（这个地标不开放挑战）；
    /// 超过 5 题时随机抽 5 题，保持题库里的顺序。
    /// </summary>
    static void InstallFromBank(QuizChallengeController controller, SRTP.Tour.QuizBank bank)
    {
        bool devMode = bank.DevModeActive;
        var sets = new System.Collections.Generic.List<QuizChallengeController.LandmarkQuizSet>();
        var summary = new System.Text.StringBuilder();
        var random = new System.Random();
        foreach (var group in bank.groups)
        {
            if (group == null || string.IsNullOrEmpty(group.locationId))
                continue;

            var playable = bank.Playable(group, devMode);
            int unverified = 0;
            foreach (var item in playable)
                if (!item.verified)
                    unverified++;
            summary.Append(" ").Append(group.locationId).Append("=").Append(playable.Count);
            if (unverified > 0)
                summary.Append("（未校核 ").Append(unverified).Append("）");

            if (playable.Count < QuizChallengeController.MinQuestionCount)
            {
                summary.Append("（不足 ").Append(QuizChallengeController.MinQuestionCount).Append(" 题，不开放）");
                continue;
            }

            while (playable.Count > QuizChallengeController.MaxQuestionCount)
                playable.RemoveAt(random.Next(playable.Count));

            var questions = new QuizChallengeController.QuizQuestion[playable.Count];
            for (int i = 0; i < playable.Count; i++)
            {
                var item = playable[i];
                questions[i] = new QuizChallengeController.QuizQuestion
                {
                    questionText = item.question,
                    optionA = item.optionA,
                    optionB = item.optionB,
                    optionC = item.optionC,
                    correctAnswerIndex = item.correct,
                    explanation = item.explanation,
                    source = item.source,
                    verified = item.verified,
                };
            }

            sets.Add(new QuizChallengeController.LandmarkQuizSet
            {
                locationId = group.locationId,
                landmarkName = group.landmarkName,
                questions = questions,
            });
        }

        controller.quizSets = sets.ToArray();

        // Awake 和场景加载后各装一次，内容相同时只记一次日志。
        string line = "[GuideQuizDefaults] 从题库装题（" + (devMode ? "开发模式，含未校核" : "只用已校核") + "）：" + sets.Count + " 个地标；" + summary;
        string previous;
        int key = controller.GetInstanceID();
        if (!lastInstall.TryGetValue(key, out previous) || previous != line)
        {
            lastInstall[key] = line;
            Debug.Log(line);
        }
    }

private static bool HasExpectedCatalog(object value)
    {
        var sets = value as Array;
        if (sets == null || sets.Length != 4)
            return false;

        var expectedIds = new[] { "seu_mei_01", "seu_dlt_01", "seu_door_01", "seu_qian_01" };
        for (int i = 0; i < expectedIds.Length; i++)
        {
            bool found = false;
            foreach (object set in sets)
            {
                if (set == null)
                    continue;
                var setType = set.GetType();
                var id = setType.GetField("locationId")?.GetValue(set) as string;
                var questions = setType.GetField("questions")?.GetValue(set) as Array;
                if (id != expectedIds[i] || questions == null || questions.Length < 3)
                    continue;

                bool complete = true;
                for (int q = 0; q < 3; q++)
                {
                    var item = questions.GetValue(q);
                    if (item == null)
                    {
                        complete = false;
                        break;
                    }
                    var questionType = item.GetType();
                    var question = questionType.GetField("questionText")?.GetValue(item) as string;
                    var a = questionType.GetField("optionA")?.GetValue(item) as string;
                    var b = questionType.GetField("optionB")?.GetValue(item) as string;
                    var c = questionType.GetField("optionC")?.GetValue(item) as string;
                    var explanation = questionType.GetField("explanation")?.GetValue(item) as string;
                    if (string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(a) ||
                        string.IsNullOrWhiteSpace(b) || string.IsNullOrWhiteSpace(c) ||
                        string.IsNullOrWhiteSpace(explanation))
                    {
                        complete = false;
                        break;
                    }
                }

                if (complete)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
                return false;
        }

        return true;
    }

    private static object CreateSet(Type setType, Type questionType, string locationId, string landmarkName, object[] questions)
    {
        var set = Activator.CreateInstance(setType);
        setType.GetField("locationId").SetValue(set, locationId);
        setType.GetField("landmarkName").SetValue(set, landmarkName);
        var array = Array.CreateInstance(questionType, questions.Length);
        for (int i = 0; i < questions.Length; i++) array.SetValue(questions[i], i);
        setType.GetField("questions").SetValue(set, array);
        return set;
    }

    private static object CreateQuestion(Type questionType, string question, string a, string b, string c, int correct, string explanation)
    {
        var item = Activator.CreateInstance(questionType);
        questionType.GetField("questionText").SetValue(item, question);
        questionType.GetField("optionA").SetValue(item, a);
        questionType.GetField("optionB").SetValue(item, b);
        questionType.GetField("optionC").SetValue(item, c);
        questionType.GetField("correctAnswerIndex").SetValue(item, correct);
        questionType.GetField("explanation").SetValue(item, explanation);
        return item;
    }
}

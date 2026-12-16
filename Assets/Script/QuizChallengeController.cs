using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class QuizChallengeController : MonoBehaviour
{
    [Serializable]
    public class QuizQuestion
    {
        [Header("题目")]
        [TextArea(2, 5)]
        public string questionText;

        [Header("A、B、C 三个选项")]
        public string optionA;
        public string optionB;
        public string optionC;

        [Header("正确答案")]
        [Tooltip("0 = A，1 = B，2 = C")]
        [Range(0, 2)]
        public int correctAnswerIndex;

        [Header("题目讲解")]
        [TextArea(3, 8)]
        public string explanation;

        [Header("出处（任务 9 新增，答题界面显示）")]
        public string source;

        [Tooltip("任务 9 新增：是否已校核。未校核的题目只在开发模式下出现，界面上标「待校核」")]
        public bool verified;
    }

    [Serializable]
    public class LandmarkQuizSet
    {
        [Header("必须与 LandmarkNarration 中的 Location Id 完全一致")]
        public string locationId;

        [Header("用于人工识别，实际匹配优先使用 locationId")]
        public string landmarkName;

        [Header("该景点的题目")]
        public QuizQuestion[] questions = new QuizQuestion[3];
    }

    [Header("问答主界面")]
    public GameObject quizChallengeRoot;

    [Header("题目区域")]
    public GameObject quizQuestionArea;

    [Header("题目文字")]
    public TMP_Text progressText;
    public TMP_Text questionText;

    [Header("选项按钮")]
    public Button optionAButton;
    public Button optionBButton;
    public Button optionCButton;

    [Header("选项文字")]
    public TMP_Text optionAText;
    public TMP_Text optionBText;
    public TMP_Text optionCText;

    [Header("答题反馈")]
    public GameObject resultPanel;
    public RawImage resultIcon;
    public TMP_Text explanationText;

    [Header("对错纹理")]
    public Texture correctTexture;
    public Texture wrongTexture;

    [Header("下一题按钮")]
    public Button nextButton;

    [Header("关闭按钮")]
    public Button closeButton;

    [Header("挑战成功界面")]
    public GameObject successPanel;
    public TMP_Text successText;
    public Button closeSuccessButton;

    [Header("所有景点题库")]
    public LandmarkQuizSet[] quizSets;

    /// <summary>
    /// （任务 8 新增）挑战做完、显示“挑战成功”时触发一次：地点 ID、答对题数、总题数。
    /// 游览进度（TourProgress）用它记录“已完成挑战”和正确率。
    /// </summary>
    public static event System.Action<string, int, int> ChallengeCompleted;

    /// <summary>
    /// （任务 9 新增）每组允许的题数。原来写死 3 题；3 题的组行为与原来相同。
    /// </summary>
    public const int MinQuestionCount = 3;
    public const int MaxQuestionCount = 5;

    /// <summary>
    /// （任务 9 新增）显示一道题之后触发：题号（从 0 开始）、本组题数。答题界面（QuizChallengeView）用它复位选项。
    /// </summary>
    public static event System.Action<int, int> QuestionShown;

    /// <summary>
    /// （任务 9 新增）作答之后触发：选中的选项（0～2，倒计时超时为 -1）、正确选项、是否答对。
    /// </summary>
    public static event System.Action<int, int, bool> AnswerSelected;

    /// <summary>
    /// （任务 9 新增）CloseChallenge 执行完之后触发。
    /// </summary>
    public static event System.Action ChallengeClosed;

    /// <summary>（任务 9 新增）当前状态，只读，给答题界面和一键回归用。</summary>
    public QuizQuestion CurrentQuestion
    {
        get
        {
            return currentQuestions != null &&
                   currentQuestionIndex >= 0 &&
                   currentQuestionIndex < currentQuestions.Length
                ? currentQuestions[currentQuestionIndex]
                : null;
        }
    }

    public int CurrentQuestionIndex { get { return currentQuestionIndex; } }
    public int CurrentQuestionCount { get { return currentQuestions != null ? currentQuestions.Length : 0; } }
    public int CorrectCount { get { return correctCount; } }
    public bool HasAnswered { get { return hasAnswered; } }
    public string ChallengeLocationId { get { return currentLocationId; } }
    public string ChallengeLandmarkName { get { return currentLandmarkName; } }

    private QuizQuestion[] currentQuestions;
    private string currentLocationId;
    private string currentLandmarkName;

    private int currentQuestionIndex;
    private int correctCount;
    private bool hasAnswered;

    private void Awake()
    {
        GuideQuizDefaults.EnsureDefaults(this);
        if (optionAButton != null)
        {
            optionAButton.onClick.AddListener(SelectAnswerA);
        }

        if (optionBButton != null)
        {
            optionBButton.onClick.AddListener(SelectAnswerB);
        }

        if (optionCButton != null)
        {
            optionCButton.onClick.AddListener(SelectAnswerC);
        }

        if (nextButton != null)
        {
            nextButton.onClick.AddListener(NextQuestion);
        }

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(CloseChallenge);
        }

        if (closeSuccessButton != null)
        {
            closeSuccessButton.onClick.AddListener(CloseChallenge);
        }

        CloseChallenge();
    }

    /// <summary>
    /// 点击“开始问答挑战”时调用。
    /// </summary>
    public void StartChallenge()
    {
        if (AppContext.I == null)
        {
            Debug.LogWarning("[Quiz] AppContext 不存在，无法获取当前识别目标。");
            return;
        }

        currentLocationId =
            AppContext.I.CurrentLocationId == null
                ? ""
                : AppContext.I.CurrentLocationId.Trim();

        currentLandmarkName =
            AppContext.I.CurrentLandmarkName == null
                ? ""
                : AppContext.I.CurrentLandmarkName.Trim();

        if (string.IsNullOrEmpty(currentLocationId) &&
            string.IsNullOrEmpty(currentLandmarkName))
        {
            Debug.LogWarning(
                "[Quiz] 当前没有识别到景点，无法开始对应的问答挑战。"
            );

            return;
        }

        LandmarkQuizSet matchedQuizSet =
            FindQuizSet(currentLocationId, currentLandmarkName);

        if (matchedQuizSet == null)
        {
            Debug.LogWarning(
                "[Quiz] 没有找到当前景点对应的题库。\n" +
                "Current Location Id: " + currentLocationId + "\n" +
                "Current Landmark Name: " + currentLandmarkName
            );

            return;
        }

        // 任务 9：每组 3～5 题（原来写死 3 题）。
        if (matchedQuizSet.questions == null ||
            matchedQuizSet.questions.Length < MinQuestionCount ||
            matchedQuizSet.questions.Length > MaxQuestionCount)
        {
            Debug.LogError(
                "[Quiz] 景点 " + matchedQuizSet.locationId +
                " 的题目数量不在 " + MinQuestionCount + "～" + MaxQuestionCount + " 之间。"
            );

            return;
        }

        currentQuestions = matchedQuizSet.questions;

        currentQuestionIndex = 0;
        correctCount = 0;
        hasAnswered = false;

        if (quizChallengeRoot != null)
        {
            quizChallengeRoot.SetActive(true);
            GuideQuizFeedback.Pulse(quizChallengeRoot, true);
        }

        if (quizQuestionArea != null)
        {
            quizQuestionArea.SetActive(true);
        }

        if (successPanel != null)
        {
            successPanel.SetActive(false);
        }

        ShowCurrentQuestion();
        GuideAvatarController.OnQuizStarted();

        Debug.Log(
            "[Quiz] 开始景点问答：" +
            matchedQuizSet.landmarkName +
            " / " +
            matchedQuizSet.locationId
        );
    }

    /// <summary>
    /// 根据当前识别到的 locationId 或 landmarkName 查找题库。
    /// </summary>
    private LandmarkQuizSet FindQuizSet(
        string locationId,
        string landmarkName)
    {
        if (quizSets == null || quizSets.Length == 0)
        {
            Debug.LogError("[Quiz] Quiz Sets 为空。");
            return null;
        }

        foreach (LandmarkQuizSet quizSet in quizSets)
        {
            if (quizSet == null)
            {
                continue;
            }

            string quizLocationId =
                quizSet.locationId == null
                    ? ""
                    : quizSet.locationId.Trim();

            string quizLandmarkName =
                quizSet.landmarkName == null
                    ? ""
                    : quizSet.landmarkName.Trim();

            // 优先使用唯一的 locationId 匹配
            if (!string.IsNullOrEmpty(locationId) &&
                string.Equals(
                    quizLocationId,
                    locationId,
                    StringComparison.OrdinalIgnoreCase))
            {
                return quizSet;
            }

            // 如果 locationId 没有填写，则允许使用 landmarkName 匹配
            if (string.IsNullOrEmpty(locationId) &&
                !string.IsNullOrEmpty(landmarkName) &&
                string.Equals(
                    quizLandmarkName,
                    landmarkName,
                    StringComparison.OrdinalIgnoreCase))
            {
                return quizSet;
            }
        }

        return null;
    }

    private void ShowCurrentQuestion()
    {
        if (currentQuestions == null ||
            currentQuestionIndex < 0 ||
            currentQuestionIndex >= currentQuestions.Length)
        {
            Debug.LogError("[Quiz] 当前题目不存在。");
            return;
        }

        QuizQuestion question =
            currentQuestions[currentQuestionIndex];

        hasAnswered = false;

        if (progressText != null)
        {
            progressText.text =
                currentLandmarkName +
                "\n第 " +
                (currentQuestionIndex + 1) +
                " / " +
                currentQuestions.Length +
                " 题";
        }

        if (questionText != null)
        {
            questionText.text = question.questionText;
        }

        if (optionAText != null)
        {
            optionAText.text = "A. " + question.optionA;
        }

        if (optionBText != null)
        {
            optionBText.text = "B. " + question.optionB;
        }

        if (optionCText != null)
        {
            optionCText.text = "C. " + question.optionC;
        }

        SetOptionButtonsInteractable(true);

        if (resultPanel != null)
        {
            resultPanel.SetActive(false);
        }

        if (nextButton != null)
        {
            nextButton.gameObject.SetActive(false);

            TMP_Text nextButtonText =
                nextButton.GetComponentInChildren<TMP_Text>();

            if (nextButtonText != null)
            {
                nextButtonText.text = "下一题";
            }
        }

        // 任务 9：通知答题界面。
        var shown = QuestionShown;
        if (shown != null)
        {
            int index = currentQuestionIndex;
            int total = currentQuestions.Length;
            Notify(() => shown(index, total));
        }
    }

    private void SelectAnswerA()
    {
        SelectAnswer(0);
    }

    private void SelectAnswerB()
    {
        SelectAnswer(1);
    }

    private void SelectAnswerC()
    {
        SelectAnswer(2);
    }

    public void SelectAnswer(int selectedIndex)
    {
        if (hasAnswered)
        {
            return;
        }

        if (currentQuestions == null ||
            currentQuestionIndex < 0 ||
            currentQuestionIndex >= currentQuestions.Length)
        {
            return;
        }

        QuizQuestion question =
            currentQuestions[currentQuestionIndex];

        hasAnswered = true;

        bool isCorrect =
            selectedIndex == question.correctAnswerIndex;

        if (isCorrect)
        {
            correctCount++;
        }

        GuideAvatarController.OnQuizAnswer(isCorrect);

        SetOptionButtonsInteractable(false);

        if (resultPanel != null)
        {
            resultPanel.SetActive(true);
            GuideQuizFeedback.Pulse(resultPanel, isCorrect);
        }

        if (resultIcon != null)
        {
            resultIcon.texture =
                isCorrect ? correctTexture : wrongTexture;
        }

        if (explanationText != null)
        {
            string resultTitle =
                isCorrect ? "回答正确！" : "回答错误！";

            string correctAnswer =
                GetAnswerText(question.correctAnswerIndex);

            explanationText.text =
                resultTitle +
                "\n\n" +
                question.explanation +
                "\n\n正确答案：" +
                correctAnswer;
        }

        if (nextButton != null)
        {
            nextButton.gameObject.SetActive(true);

            TMP_Text nextButtonText =
                nextButton.GetComponentInChildren<TMP_Text>();

            if (nextButtonText != null)
            {
                if (currentQuestionIndex ==
                    currentQuestions.Length - 1)
                {
                    nextButtonText.text = "查看结果";
                }
                else
                {
                    nextButtonText.text = "下一题";
                }
            }
        }

        // 任务 9：通知答题界面（变色、抖动、特效、音效、讲解）。
        var selected = AnswerSelected;
        if (selected != null)
        {
            int correctIndex = question.correctAnswerIndex;
            Notify(() => selected(selectedIndex, correctIndex, isCorrect));
        }
    }

    public void NextQuestion()
    {
        if (!hasAnswered)
        {
            return;
        }

        currentQuestionIndex++;

        if (currentQuestionIndex < currentQuestions.Length)
        {
            ShowCurrentQuestion();
        }
        else
        {
            ShowSuccess();
        }
    }

    private void ShowSuccess()
    {
        GuideAvatarController.OnQuizCompleted(correctCount, currentQuestions != null ? currentQuestions.Length : 0);
        if (quizQuestionArea != null)
        {
            quizQuestionArea.SetActive(false);
        }

        if (successPanel != null)
        {
            successPanel.SetActive(true);
            GuideQuizFeedback.Pulse(successPanel, correctCount == currentQuestions.Length);
        }

        if (successText != null)
        {
            successText.text =
                "挑战成功！\n\n" +
                currentLandmarkName +
                "\n\n答对了 " +
                correctCount +
                " / " +
                currentQuestions.Length +
                " 题";
        }

        // 任务 8：通知游览进度。订阅方出错不影响挑战本身。
        var completed = ChallengeCompleted;
        if (completed != null)
        {
            try
            {
                completed(currentLocationId, correctCount, currentQuestions != null ? currentQuestions.Length : 0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
            }
        }
    }

    public void CloseChallenge()
    {
        if (quizChallengeRoot != null)
        {
            quizChallengeRoot.SetActive(false);
        }

        if (quizQuestionArea != null)
        {
            quizQuestionArea.SetActive(false);
        }

        if (successPanel != null)
        {
            successPanel.SetActive(false);
        }

        currentQuestions = null;
        hasAnswered = false;

        // 任务 9：通知答题界面。
        var closed = ChallengeClosed;
        if (closed != null)
        {
            Notify(closed);
        }
    }

    /// <summary>
    /// 任务 9：调用订阅方。订阅方出错只记日志，不影响挑战本身（与 ChallengeCompleted 的做法相同）。
    /// </summary>
    private static void Notify(System.Action action)
    {
        try
        {
            action();
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
        }
    }

    private void SetOptionButtonsInteractable(bool interactable)
    {
        if (optionAButton != null)
        {
            optionAButton.interactable = interactable;
        }

        if (optionBButton != null)
        {
            optionBButton.interactable = interactable;
        }

        if (optionCButton != null)
        {
            optionCButton.interactable = interactable;
        }
    }

    private string GetAnswerText(int answerIndex)
    {
        if (currentQuestions == null ||
            currentQuestionIndex < 0 ||
            currentQuestionIndex >= currentQuestions.Length)
        {
            return "未设置";
        }

        QuizQuestion question =
            currentQuestions[currentQuestionIndex];

        switch (answerIndex)
        {
            case 0:
                return "A. " + question.optionA;

            case 1:
                return "B. " + question.optionB;

            case 2:
                return "C. " + question.optionC;

            default:
                return "未设置";
        }
    }
}
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static SRTP.Tour.Editor.ApplyTourLayout;
using static SRTP.Tour.Editor.ApplyTourProgress;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 9：问答挑战升级——题库资源、答对特效和答题界面的布局。
    /// 界面部分由 ApplyTourLayout.Apply() 调用（菜单 SRTP/UI 主题/套用主界面布局），也可以用菜单 SRTP/内容/套用问答挑战界面（任务 9）
    /// 单独执行，后者同样走一遍完整的布局和主题。可以重复执行：对象按名字"有则复用、无则创建"，数值每次写入同样的值。
    ///
    /// 题库：Assets/Resources/Quiz/QuizBank.asset 是题目的正本，可以在 Inspector 里改。下面的 Seed 是用户 2026-10-06 审核通过的 19 题，
    /// 只在题库资源不存在时，或执行菜单 SRTP/内容/按审核稿重写问答题库（任务 9）时写入（只重写题目，不动开发模式和倒计时的设置）。
    /// </summary>
    public static class ApplyQuizChallenge
    {
        public const string BankPath = "Assets/Resources/" + QuizBank.ResourcePath + ".asset";
        public const string EffectPath = "Assets/Tour/Effects/TourQuizCorrect.prefab";
        const string TargetFoundEffectPath = "Assets/Tour/Effects/TourTargetFound.prefab";
        const string DotSprite = ApplyTourProgress.Root + "/Sprites/tour_circle_fill.png";

        // 布局（QuizChallengeRoot 的中心为原点，面板 1100×640）。选项不小于 700×90（路线任务 9 的要求）。
        public static readonly Vector2 OptionSize = new Vector2(700f, 90f);
        public const float OptionX = -176f;
        public static readonly float[] OptionY = { 54f, -52f, -158f };
        public static readonly Vector2 CardPosition = new Vector2(358f, -52f);
        public static readonly Vector2 CardSize = new Vector2(336f, 302f);
        public const int DotCount = 5;
        // 答对特效：Ring outer 的起始尺寸是 1.5，缩放后起始直径约 0.14 m；圆环会随寿命扩大，最大约占面板宽度的 1/4。
        const float EffectScale = 90f;

        // ---------------------------------------------------------------- 审核通过的题目（2026-10-06）

        sealed class Seed
        {
            public readonly string Question, A, B, C, Explanation;
            public readonly int Correct;
            public Seed(string question, string a, string b, string c, int correct, string explanation)
            {
                Question = question; A = a; B = b; C = c; Correct = correct; Explanation = explanation;
            }
        }

        sealed class SeedGroup
        {
            public readonly string LocationId, LandmarkName;
            public readonly Seed[] Questions;
            public SeedGroup(string locationId, string landmarkName, params Seed[] questions)
            {
                LocationId = locationId; LandmarkName = landmarkName; Questions = questions;
            }
            // 出处：任务 5 用户确认的讲解稿（TourNarrationScripts.Scripts）。Full 里没有间隔点，用「」。
            public string Source { get { return "讲解稿「" + LandmarkName + "」"; } }
        }

        /// <summary>
        /// 题目只取自用户 2026-10-01 确认的讲解稿（TourNarrationScripts），题干、正确项、讲解都能在讲解稿里逐句找到。
        /// 用户 2026-10-06 审核通过全部 19 题（审核稿：D:/SRTP_pico/素材/任务9_题库审核稿.md）。
        /// </summary>
        static readonly SeedGroup[] Seeds =
        {
            new SeedGroup("seu_door_01", "四牌楼大门",
                new Seed("四牌楼校区大门（南校门）由哪位建筑师设计？", "杨廷宝", "梁思成", "吕彦直", 0, "大门由我国著名建筑师杨廷宝设计。"),
                new Seed("这座大门始建于哪一年？", "1915年", "1952年", "1933年", 2, "大门始建于1933年。"),
                new Seed("大门是哪个时期的标志性建筑？", "三江师范学堂时期", "国立中央大学时期", "南京工学院时期", 1, "大门是国立中央大学时期的标志性建筑，也是民国校园建筑的代表。"),
                new Seed("2006年，大门被列为哪一级文物保护单位？", "南京市文物保护单位", "全国重点文物保护单位", "江苏省文物保护单位", 1, "2006年，大门被列为第六批全国重点文物保护单位。")),
            new SeedGroup("seu_dlt_01", "大礼堂",
                new Seed("大礼堂在哪一年竣工？", "1921年", "1931年", "1957年", 1, "大礼堂1931年竣工，是国立中央大学旧址的核心地标。"),
                new Seed("大礼堂由英国公和洋行设计，后来由谁续建？", "吕彦直", "梁思成", "卢毓骏", 2, "由英国公和洋行设计、卢毓骏续建，后经杨廷宝主持加建。"),
                new Seed("大礼堂的主体和屋顶是什么样的？", "正八边形主体，铜质穹窿顶", "圆形主体，琉璃瓦屋顶", "长方形主体，歇山式屋顶", 0, "大礼堂是正八边形主体，配铜质穹窿顶。"),
                new Seed("大礼堂的立面用了哪种古典柱式？", "多立克柱式", "爱奥尼柱式", "科林斯柱式", 1, "爱奥尼柱式与古典山花勾勒出大礼堂的立面。"),
                new Seed("如今大礼堂主要用来做什么？", "学生宿舍", "图书馆藏书", "重大典礼、学术交流和文艺演出", 2, "这里至今仍是东大重大典礼、学术交流、文艺演出的重要场所。")),
            new SeedGroup("seu_mei_01", "梅庵",
                new Seed("梅庵坐落在四牌楼校区的什么位置？", "西北角的六朝松旁", "南面的校门旁", "中轴线上的大礼堂前", 0, "梅庵坐落于四牌楼校区西北角的六朝松旁。"),
                new Seed("梅庵最初是为纪念谁而建的？", "江谦", "李瑞清", "柳诒徵", 1, "江谦为纪念李瑞清（号梅庵）建了三间茅屋。"),
                new Seed("1933年，梅庵的茅屋被改建成了什么？", "两层木楼", "钢筋混凝土礼堂", "砖混平房", 2, "1933年茅屋改为砖混平房，有柳诒徵题匾。"),
                new Seed("1923年，哪次会议在梅庵召开？", "团一大", "团二大", "团三大", 1, "1922年南京团地委在此成立，1923年团二大在此召开。"),
                new Seed("梅庵还是哪个古琴流派的发源地？", "梅庵琴派", "虞山琴派", "广陵琴派", 0, "梅庵是著名的红色旧址，也是梅庵琴派的发源地。")),
            new SeedGroup("seu_qian_01", "前工院",
                new Seed("前工院始建于哪一年？", "1929年", "1952年", "1987年", 0, "前工院始建于1929年中央大学时期，最初是两层教学楼。"),
                new Seed("前工院在哪一年正式定名？", "1952年", "1957年", "1929年", 1, "1952年院系调整成立南京工学院，1957年正式定名前工院。"),
                new Seed("1987年，前工院经历了什么？", "整体平移到新址", "加建铜质穹顶", "拆除后原地重建", 2, "1987年拆除后原地重建，总建筑面积达10700平方米。"),
                new Seed("如今前工院的南、北两楼怎样连在一起？", "地下通道相通", "以连廊相接", "两楼互不相连", 1, "前工院分南、北两楼，以连廊相接。"),
                new Seed("春天，前工院楼前开放的哪种花让这里成为校园一景？", "腊梅", "桂花", "樱花", 2, "楼前植有樱花树，春日「樱花教室」成为校园一景。")),
        };

        public static int SeedQuestionCount { get { return Seeds.Sum(g => g.Questions.Length); } }

        // ---------------------------------------------------------------- 菜单

        [MenuItem("SRTP/内容/套用问答挑战界面（任务 9）")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyQuizChallenge]\n" + ApplyTourLayout.Apply());
        }

        [MenuItem("SRTP/内容/按审核稿重写问答题库（任务 9）")]
        public static void RewriteBankMenu()
        {
            var log = new StringBuilder();
            WriteBank(EnsureBankAsset(log), log);
            Debug.Log("[ApplyQuizChallenge]\n" + log);
        }

        // ---------------------------------------------------------------- 题库

        /// <summary>题库资源不存在时创建并写入审核稿；已存在时不动（题库资源是正本）。</summary>
        public static QuizBank EnsureBank(StringBuilder log)
        {
            bool existed = AssetDatabase.LoadAssetAtPath<QuizBank>(BankPath) != null;
            var bank = EnsureBankAsset(log);
            if (!existed) WriteBank(bank, log);
            return bank;
        }

        static QuizBank EnsureBankAsset(StringBuilder log)
        {
            var bank = AssetDatabase.LoadAssetAtPath<QuizBank>(BankPath);
            if (bank != null) return bank;
            Directory.CreateDirectory(Path.GetDirectoryName(BankPath));
            AssetDatabase.Refresh();
            bank = ScriptableObject.CreateInstance<QuizBank>();
            AssetDatabase.CreateAsset(bank, BankPath);
            log.AppendLine("新建题库 " + BankPath);
            return bank;
        }

        /// <summary>按审核稿重写题目。只改 groups，开发模式和倒计时的设置保持不变。</summary>
        public static void WriteBank(QuizBank bank, StringBuilder log)
        {
            Undo.RecordObject(bank, "Write Quiz Bank");
            bank.groups = Seeds.Select(g => new QuizBank.Group
            {
                locationId = g.LocationId,
                landmarkName = g.LandmarkName,
                questions = g.Questions.Select(q => new QuizBank.Question
                {
                    question = q.Question,
                    optionA = q.A,
                    optionB = q.B,
                    optionC = q.C,
                    correct = q.Correct,
                    explanation = q.Explanation,
                    source = g.Source,
                    verified = true, // 用户 2026-10-06 审核通过
                }).ToList(),
            }).ToList();
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssetIfDirty(bank);
            log.AppendLine("题库写入 " + bank.groups.Count + " 个地标、" + bank.QuestionCount + " 题（" + string.Join("、", bank.groups.Select(g => g.landmarkName + " " + g.questions.Count)) + "）。");
        }

        // ---------------------------------------------------------------- 答对特效

        /// <summary>
        /// 答对特效：复制任务 6 识别成功特效里的粒子部分（Cartoon FX「CFXR3 Hit Light B (Air)」的副本，已去掉灯光和 CFXR_Effect，
        /// 材质是项目副本、关掉了软粒子），圆环改成成功色、星光保持金色。原包和任务 6 的预制体都不改。
        /// 排序层级比 Canvas 高 1，保证画在答题面板之上。
        /// </summary>
        static GameObject EnsureEffectPrefab(UITheme theme, StringBuilder log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath);
            if (existing != null) return existing;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(TargetFoundEffectPath);
            var burst = source != null ? source.transform.Find("Burst") : null;
            if (burst == null) { log.AppendLine("WARN 找不到 " + TargetFoundEffectPath + " 的 Burst，答对时不播放特效。"); return null; }

            var copy = Object.Instantiate(burst.gameObject);
            try
            {
                copy.name = "TourQuizCorrect";
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
                copy.transform.localScale = Vector3.one;
                Color ring = Color.Lerp(theme.successColor, Color.white, 0.25f);
                foreach (var system in copy.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = system.main;
                    main.playOnAwake = false;
                    main.loop = false;
                    main.useUnscaledTime = true;
                    if (system.name.StartsWith("Ring")) main.startColor = ring;
                    system.GetComponent<ParticleSystemRenderer>().sortingOrder = 1;
                }
                PrefabUtility.SaveAsPrefabAsset(copy, EffectPath);
                log.AppendLine("新建答对特效 " + EffectPath);
            }
            finally
            {
                Object.DestroyImmediate(copy);
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath);
        }

        // ---------------------------------------------------------------- 界面

        /// <summary>答题界面：既有对象换位置（不删除、不改名），新增进度点、标签、提示行、倒计时、结果卡片标题、特效和结算页的星级与印章。</summary>
        public static QuizChallengeView Build(Transform canvas, Transform root, UITheme theme, PanelManager manager, StringBuilder log)
        {
            var bank = EnsureBank(log);
            var route = AssetDatabase.LoadAssetAtPath<TourRouteConfig>(ApplyTourProgress.RouteConfigPath);
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;
            var controller = Object.FindObjectsOfType<QuizChallengeController>(true).FirstOrDefault();
            if (controller == null) { log.AppendLine("WARN 找不到 QuizChallengeController，未布局答题界面。"); return null; }

            var area = Find(root, "QuizQuestionArea");
            var result = Find(root, "ResultPanel");
            var success = Find(root, "SuccessPanel");
            Stretch(area);
            Stretch(success);

            // ---- 题目区：标题行（地标名 + 第几题、进度点、待校核标签、关闭），题干，三个选项，提示行
            var progress = Find(root, "ProgressText");
            Place(progress, new Vector2(-300f, 264f), new Vector2(440f, 88f));
            Align(progress, TextAlignmentOptions.MidlineLeft);
            Place(Find(root, "CloseButton"), ClosePosition, CloseSize);

            var dotRow = Ensure(area, "QuizDots");
            Place(dotRow, new Vector2(10f, 264f), new Vector2(220f, 40f));
            var dots = new List<Image>();
            for (int i = 0; i < DotCount; i++)
            {
                var dot = Ensure(dotRow, "Dot" + (i + 1), typeof(Image));
                Place(dot, new Vector2((i - (DotCount - 1) / 2f) * 40f, 0f), new Vector2(22f, 22f));
                SetPicture(dot, DotSprite, WithAlpha(theme.secondaryTextColor, 0.35f));
            }
            foreach (Transform dot in dotRow) dots.Add(dot.GetComponent<Image>());

            var tag = Ensure(area, "QuizTag", typeof(Image));
            Place(tag, new Vector2(250f, 264f), new Vector2(150f, 52f));
            SetBar(tag, theme, theme.accentColor);
            var tagLabel = Ensure(tag, "Label", typeof(TextMeshProUGUI));
            Stretch(tagLabel);
            SetLabel(tagLabel, theme.bodyFont, "待校核", theme.bodySize, theme.onAccentTextColor, TextAlignmentOptions.Center, FontStyles.Bold);
            SetActive(tag.gameObject, false);

            var question = Find(root, "QuestionText");
            Place(question, new Vector2(0f, 166f), new Vector2(1052f, 112f));
            Align(question, TextAlignmentOptions.MidlineLeft);

            var optionNames = new[] { "OptionAButton", "OptionBButton", "OptionCButton" };
            var labelNames = new[] { "OptionAText", "OptionBText", "OptionCText" };
            var options = new QuizChallengeView.Option[3];
            for (int i = 0; i < 3; i++)
            {
                var button = Find(root, optionNames[i]);
                Place(button, new Vector2(OptionX, OptionY[i]), OptionSize);
                // 高亮框：比按钮大一圈，排在最前面（画在按钮底图之上、文字之下），不接收射线。
                var ring = Ensure(button, "Ring", typeof(Image));
                var ringRect = (RectTransform)ring;
                Undo.RecordObject(ringRect, UndoName);
                ringRect.anchorMin = Vector2.zero;
                ringRect.anchorMax = Vector2.one;
                ringRect.pivot = new Vector2(0.5f, 0.5f);
                ringRect.offsetMin = new Vector2(-6f, -6f);
                ringRect.offsetMax = new Vector2(6f, 6f);
                ringRect.localRotation = Quaternion.identity;
                ringRect.localScale = Vector3.one;
                SetRing(ring, theme);
                Undo.RecordObject(ring.GetComponent<Image>(), UndoName);
                ring.GetComponent<Image>().color = theme.successColor;
                ring.SetAsFirstSibling();
                SetActive(ring.gameObject, false);
                var mark = Ensure(button, "Mark", typeof(Image));
                Place(mark, new Vector2(OptionSize.x / 2f - 44f, 0f), new Vector2(48f, 48f));
                SetIcon(mark, theme, "check_circle", theme.onAccentTextColor);
                SetActive(mark.gameObject, false);
                options[i] = new QuizChallengeView.Option
                {
                    button = button.GetComponent<Button>(),
                    label = Find(button, labelNames[i]).GetComponent<TMP_Text>(),
                    ring = ring.GetComponent<Image>(),
                    mark = mark.GetComponent<Image>(),
                };
            }

            var foot = Ensure(area, "QuizFoot", typeof(TextMeshProUGUI));
            Place(foot, new Vector2(OptionX, -248f), new Vector2(OptionSize.x, 48f));
            SetLabel(foot, theme.bodyFont, "用手柄射线对准答案，按扳机作答", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);

            var countdown = Ensure(area, "QuizCountdown", typeof(Image));
            Place(countdown, new Vector2(OptionX, -292f), new Vector2(OptionSize.x, 12f));
            SetBar(countdown, theme, theme.cardColor);
            var fill = Ensure(countdown, "Fill", typeof(Image));
            var fillRect = (RectTransform)fill;
            Undo.RecordObject(fillRect, UndoName);
            fillRect.anchorMin = fillRect.anchorMax = new Vector2(0f, 0.5f);
            fillRect.pivot = new Vector2(0f, 0.5f);
            fillRect.sizeDelta = new Vector2(OptionSize.x, 12f);
            fillRect.anchoredPosition3D = Vector3.zero;
            fillRect.localRotation = Quaternion.identity;
            fillRect.localScale = Vector3.one;
            SetBar(fill, theme, theme.accentColor);
            SetActive(countdown.gameObject, false);

            // ---- 作答前，右侧是一张淡色的提示卡片；作答后结果卡片盖在它上面（同样的位置和大小）
            var idle = Ensure(area, "QuizIdleCard", typeof(Image));
            Place(idle, CardPosition, CardSize);
            SetBar(idle, theme, WithAlpha(theme.cardColor, 0.5f));
            var idleIcon = Ensure(idle, "Icon", typeof(Image));
            Place(idleIcon, new Vector2(0f, 46f), new Vector2(72f, 72f));
            SetIcon(idleIcon, theme, "quiz", WithAlpha(theme.secondaryTextColor, 0.6f));
            var idleText = Ensure(idle, "Text", typeof(TextMeshProUGUI));
            Place(idleText, new Vector2(0f, -52f), new Vector2(CardSize.x - 40f, 96f));
            SetLabel(idleText, theme.bodyFont, "选好答案后\n这里显示讲解", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var idleLabel = idleText.GetComponent<TMP_Text>();
            Undo.RecordObject(idleLabel, UndoName);
            idleLabel.enableWordWrapping = true;
            // 提示卡片排在结果卡片之前（结果卡片画在它上面）。重复执行时已经在前面就不动：SetSiblingIndex 往后挪会落到结果卡片之后。
            if (idle.GetSiblingIndex() > result.GetSiblingIndex()) idle.SetSiblingIndex(result.GetSiblingIndex());

            // ---- 结果卡片：不再盖住题目，放在选项右侧；标题行（图标 + 回答正确 / 错误）+ 讲解，「下一题」在卡片下方
            Place(result, CardPosition, CardSize);
            var card = Find(result, "ExplanationCard");
            Stretch(card);
            card.SetAsFirstSibling();
            var icon = Find(result, "ResultIcon");
            Place(icon, new Vector2(-CardSize.x / 2f + 44f, CardSize.y / 2f - 38f), new Vector2(48f, 48f));
            Undo.RecordObject(icon.GetComponent<RawImage>(), UndoName);
            icon.GetComponent<RawImage>().raycastTarget = false;
            var title = Ensure(result, "ResultTitle", typeof(TextMeshProUGUI));
            Place(title, new Vector2(36f, CardSize.y / 2f - 38f), new Vector2(232f, 52f));
            SetLabel(title, theme.bodyFont, "回答正确！", theme.subtitleSize, theme.successColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            if (title.GetSiblingIndex() < icon.GetSiblingIndex()) title.SetSiblingIndex(icon.GetSiblingIndex());
            var explanation = (RectTransform)Find(result, "ExplanationText");
            Undo.RecordObject(explanation, UndoName);
            explanation.anchorMin = Vector2.zero;
            explanation.anchorMax = Vector2.one;
            explanation.offsetMin = new Vector2(20f, 20f);
            explanation.offsetMax = new Vector2(-20f, -84f);
            var explanationText = explanation.GetComponent<TMP_Text>();
            Undo.RecordObject(explanationText, UndoName);
            explanationText.alignment = TextAlignmentOptions.TopLeft;
            explanationText.enableWordWrapping = true;
            explanationText.overflowMode = TextOverflowModes.Overflow;
            var next = Find(result, "NextButton");
            Place(next, new Vector2(406f, -252f) - CardPosition, new Vector2(240f, 72f));
            next.SetAsLastSibling();

            // ---- 特效：放在答题面板下（随面板一起隐藏），播放时移到选项处
            ParticleSystem effect = null;
            var effectPrefab = EnsureEffectPrefab(theme, log);
            if (effectPrefab != null)
            {
                var instance = root.Cast<Transform>().FirstOrDefault(t => t.name == "CorrectEffect");
                if (instance == null)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(effectPrefab, root);
                    Undo.RegisterCreatedObjectUndo(go, UndoName);
                    go.name = "CorrectEffect";
                    instance = go.transform;
                }
                Undo.RecordObject(instance, UndoName);
                instance.localPosition = new Vector3(OptionX, OptionY[0], -60f);
                instance.localRotation = Quaternion.identity;
                instance.localScale = Vector3.one * EffectScale;
                instance.SetAsLastSibling();
                effect = instance.GetComponent<ParticleSystem>();
            }

            // ---- 结算页：标题、成绩、三颗星、评语、印章、「查看进度」「返回导览」
            var successTitle = Ensure(success, "SuccessTitle", typeof(TextMeshProUGUI));
            Place(successTitle, new Vector2(0f, 236f), new Vector2(1000f, 72f));
            SetLabel(successTitle, titleFont, "挑战完成", theme.titleSize, theme.accentColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var successText = Find(success, "SuccessText");
            Place(successText, new Vector2(0f, 166f), new Vector2(1000f, 56f));
            Align(successText, TextAlignmentOptions.Center);
            var starRow = Ensure(success, "SuccessStars");
            Place(starRow, new Vector2(0f, 30f), new Vector2(420f, 130f));
            var stars = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var star = Ensure(starRow, "Star" + (i + 1), typeof(Image));
                Place(star, new Vector2((i - 1) * 150f, 0f), new Vector2(120f, 120f));
                SetIcon(star, theme, "star", WithAlpha(theme.secondaryTextColor, 0.3f));
                stars[i] = star.GetComponent<Image>();
            }
            var comment = Ensure(success, "SuccessComment", typeof(TextMeshProUGUI));
            Place(comment, new Vector2(0f, -90f), new Vector2(560f, 52f));
            SetLabel(comment, theme.bodyFont, "太棒了！", 36f, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var stamp = Ensure(success, "SuccessStamp", typeof(Image));
            Place(stamp, new Vector2(380f, 140f), new Vector2(170f, 170f));
            var firstStamp = route != null && route.stops.Length > 0 ? route.stops[0].stamp : null;
            SetPicture(stamp, firstStamp != null ? AssetDatabase.GetAssetPath(firstStamp) : ApplyTourProgress.Root + "/Stamps/tour_stamp_empty.png");
            Rotate(stamp, -10f);
            var stampCaption = Ensure(success, "StampCaption", typeof(TextMeshProUGUI));
            Place(stampCaption, new Vector2(380f, 30f), new Vector2(240f, 44f));
            SetLabel(stampCaption, theme.bodyFont, "已记入游览进度", theme.bodySize, theme.successColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var progressButton = TextButton(success, "QuizProgressButton", new Vector2(-136f, -250f), new Vector2(240f, 72f), "查看进度", theme);
            Place(Find(success, "CloseSuccessButton"), new Vector2(136f, -250f), new Vector2(240f, 72f));

            // ---- 组件
            var view = controller.GetComponent<QuizChallengeView>();
            if (view == null) view = Undo.AddComponent<QuizChallengeView>(controller.gameObject);
            Undo.RecordObject(view, UndoName);
            view.quiz = controller;
            view.theme = theme;
            view.route = route;
            view.options = options;
            view.dots = dots.ToArray();
            view.tagRoot = tag.gameObject;
            view.tagText = tagLabel.GetComponent<TMP_Text>();
            view.footText = foot.GetComponent<TMP_Text>();
            view.countdownRoot = countdown.gameObject;
            view.countdownFill = fillRect;
            view.resultIcon = icon.GetComponent<RawImage>();
            view.resultTitle = title.GetComponent<TMP_Text>();
            view.explanationText = explanationText;
            view.correctEffect = effect;
            view.successTitle = successTitle.GetComponent<TMP_Text>();
            view.successText = successText.GetComponent<TMP_Text>();
            view.stars = stars;
            view.commentText = comment.GetComponent<TMP_Text>();
            view.stamp = stamp.GetComponent<Image>();
            view.stampCaption = stampCaption.GetComponent<TMP_Text>();
            view.progressButton = progressButton;
            SetClick(progressButton, view.OnProgressClicked);

            log.AppendLine("答题界面：选项 " + OptionSize.x + "×" + OptionSize.y + "，结果卡片 " + CardSize.x + "×" + CardSize.y + "，题库 " + bank.QuestionCount + " 题。");
            return view;
        }

        static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
#endif

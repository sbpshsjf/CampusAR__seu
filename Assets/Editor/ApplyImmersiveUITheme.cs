using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Serializes a bright "campus adventure" UI skin into the current UGUI scene.
/// Different activities deliberately use different colors instead of one global tint.
/// </summary>
public static class ApplyImmersiveUITheme
{
    private static readonly Color Cream = Hex("FFF7E8");
    private static readonly Color Ink = Hex("3D3556");
    private static readonly Color Coral = Hex("F16F63");
    private static readonly Color Sky = Hex("5CB9D6");
    private static readonly Color Sun = Hex("F6C85F");
    private static readonly Color Leaf = Hex("7DBB76");
    private static readonly Color Grape = Hex("9270B7");
    private static readonly Color Paper = Hex("FFFDF7");

    [MenuItem("Tools/SRTP UI/Apply Campus Adventure Theme")]
    private static void ApplyToOpenScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("SRTP UI", "请先打开需要换肤的场景。", "确定");
            return;
        }

        var canvases = Object.FindObjectsOfType<Canvas>(true);
        var touched = new List<Object>();
        foreach (Canvas canvas in canvases)
        {
            foreach (Image image in canvas.GetComponentsInChildren<Image>(true))
            {
                Undo.RecordObject(image, "Apply Campus Adventure Theme");
                StyleImage(image);
                touched.Add(image);
            }
            foreach (Button button in canvas.GetComponentsInChildren<Button>(true))
            {
                Undo.RecordObject(button, "Apply Campus Adventure Theme");
                StyleButton(button);
                touched.Add(button);
            }
            foreach (TMP_Text text in canvas.GetComponentsInChildren<TMP_Text>(true))
            {
                Undo.RecordObject(text, "Apply Campus Adventure Theme");
                StyleText(text);
                touched.Add(text);
            }
        }
        LayoutTourInterface();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorUtility.DisplayDialog("SRTP UI", "校园奇遇主题已应用：测验选项已改为可见的彩色卡片。请 Ctrl+S 保存。", "确定");
    }

    private static void StyleImage(Image image)
    {
        string path = PathOf(image.transform).ToLowerInvariant();
        string name = image.name.ToLowerInvariant();
        bool isButton = image.GetComponent<Button>() != null;
        if (isButton)
        {
            image.color = ButtonColor(path, name);
            EnsureBuiltinSprite(image);
            AddOutline(image.gameObject, new Color(1f, 1f, 1f, .85f), 2f);
            AddShadow(image.gameObject, new Color(.28f, .17f, .25f, .38f), new Vector2(0, -5));
            return;
        }

        if (name.Contains("textcard"))
        {
            EnsureBuiltinSprite(image);
            image.type = Image.Type.Sliced;
            image.color = Paper;
            AddOutline(image.gameObject, Sky, 3f);
            AddShadow(image.gameObject, new Color(.21f, .22f, .35f, .28f), new Vector2(0, -10));
        }
        else if (path.Contains("quizquestionarea"))
        {
            image.color = Cream;
            AddOutline(image.gameObject, Coral, 3f);
            AddShadow(image.gameObject, new Color(.28f, .17f, .25f, .25f), new Vector2(0, -8));
        }
        else if (path.Contains("successpanel"))
        {
            image.color = Hex("E6F5D8");
            AddOutline(image.gameObject, Leaf, 3f);
        }
        else if (path.Contains("resultpanel") || path.Contains("explanation"))
        {
            image.color = Hex("F2E9FF");
            AddOutline(image.gameObject, Grape, 3f);
        }
        else if (path.Contains("video"))
        {
            image.color = Hex("E6F6FC");
            AddOutline(image.gameObject, Sky, 3f);
        }
        else if (name.Contains("background") || name.Contains("panel") || name.Contains("root") || name.Contains("area"))
        {
            image.color = Paper;
            AddOutline(image.gameObject, Hex("F1B888"), 2f);
            AddShadow(image.gameObject, new Color(.28f, .17f, .25f, .18f), new Vector2(0, -7));
        }
        else if (path.Contains("input"))
        {
            image.color = Color.white;
            AddOutline(image.gameObject, Sky, 2f);
        }
    }

    private static void StyleButton(Button button)
    {
        Image image = button.targetGraphic as Image;
        if (image != null)
        {
            image.color = ButtonColor(PathOf(button.transform).ToLowerInvariant(), button.name.ToLowerInvariant());
            EnsureBuiltinSprite(image);
        }
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 1f, 1f, .82f);
        colors.pressedColor = new Color(.78f, .78f, .78f, 1f);
        colors.selectedColor = new Color(1f, .94f, .78f, 1f);
        colors.disabledColor = new Color(.68f, .68f, .68f, .55f);
        colors.fadeDuration = .08f;
        button.colors = colors;
        if (button.GetComponent<ImmersiveUIButton>() == null) Undo.AddComponent<ImmersiveUIButton>(button.gameObject);
    }

    private static void StyleText(TMP_Text text)
    {
        string path = PathOf(text.transform).ToLowerInvariant();
        string name = text.name.ToLowerInvariant();
        bool inButton = text.GetComponentInParent<Button>() != null;
        if (inButton)
        {
            text.color = path.Contains("optionc") || path.Contains("next") ? Ink : Color.white;
            text.fontStyle |= FontStyles.Bold;
            return;
        }
        text.color = name.Contains("answer") || name.Contains("explanation") ? Hex("5D6078") : Ink;
        if (name.Contains("question") || name.Contains("progress") || name.Contains("success") || name.Contains("title"))
            text.fontStyle |= FontStyles.Bold;
    }

    private static Color ButtonColor(string path, string name)
    {
        if (path.Contains("optiona")) return Coral;
        if (path.Contains("optionb")) return Sky;
        if (path.Contains("optionc") || path.Contains("next")) return Sun;
        if (path.Contains("startquiz") || path.Contains("challenge")) return Coral;
        if (path.Contains("send") || path.Contains("voice")) return Sky;
        if (path.Contains("play") || path.Contains("media")) return Leaf;
        if (path.Contains("close")) return Grape;
        return Leaf;
    }

    private static void EnsureBuiltinSprite(Image image)
    {
        if (image.sprite != null) return;
        image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        image.type = Image.Type.Sliced;
    }

    private static void AddOutline(GameObject go, Color color, float width)
    {
        Outline outline = go.GetComponent<Outline>() ?? Undo.AddComponent<Outline>(go);
        outline.effectColor = color;
        outline.effectDistance = new Vector2(width, width);
        outline.useGraphicAlpha = false;
    }

    private static void AddShadow(GameObject go, Color color, Vector2 offset)
    {
        Shadow shadow = null;
        foreach (Shadow candidate in go.GetComponents<Shadow>())
        {
            // Outline inherits Shadow, so a plain GetComponent<Shadow>() can
            // accidentally overwrite the bright outline with a shadow.
            if (candidate.GetType() == typeof(Shadow)) { shadow = candidate; break; }
        }
        if (shadow == null) shadow = Undo.AddComponent<Shadow>(go);
        shadow.effectColor = color;
        shadow.effectDistance = offset;
        shadow.useGraphicAlpha = false;
    }

    private static string PathOf(Transform transform)
    {
        string path = transform.name;
        while (transform.parent != null)
        {
            transform = transform.parent;
            path = transform.name + "/" + path;
        }
        return path;
    }

    /// <summary>
    /// Reserves fixed, non-overlapping zones on the 1268 x 651 reference canvas.
    /// The guide HUD stays around the edge; quiz, answer-result and video are
    /// full-screen modal layers controlled by the existing interaction scripts.
    /// </summary>
    private static void LayoutTourInterface()
    {
        // The location title occupies the top-right corner. It deliberately
        // leaves a gap to the assistant card below it.
        SetAnchoredRect("Location_Intro", new Vector2(390f, 72f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -24f));
        SetText("Location_Intro", 28f, TextAlignmentOptions.MidlineRight, Ink);

        // Invisible structural containers take up the whole canvas, making
        // every child coordinate stable across aspect-ratio changes.
        SetStretchRect("Question");
        SetStretchRect("Video");
        SetStretchRect("QuizChallengeRoot");
        SetStretchRect("QuizQuestionArea");
        SetStretchRect("ResultPanel");
        SetStretchRect("SuccessPanel");

        LayoutQaAssistant();
        LayoutMediaEntry();
        LayoutVideoModal();
        LayoutQuizChallenge();
        LayoutResultPanel();
        LayoutSuccessPanel();
    }

    private static void LayoutQuizChallenge()
    {
        SetRect("QuestionText", new Vector2(980f, 92f), new Vector2(0f, 158f));
        SetText("QuestionText", 38f, TextAlignmentOptions.Center, Ink);
        SetRect("ProgressText", new Vector2(820f, 40f), new Vector2(0f, 238f));
        SetText("ProgressText", 24f, TextAlignmentOptions.Center, Grape);

        SetQuizOption("OptionAButton", new Vector2(980f, 70f), new Vector2(0f, 50f), 27f, Color.white);
        SetQuizOption("OptionBButton", new Vector2(980f, 70f), new Vector2(0f, -42f), 27f, Color.white);
        SetQuizOption("OptionCButton", new Vector2(980f, 70f), new Vector2(0f, -134f), 27f, Ink);

        SetActionButton("CloseButton", new Vector2(132f, 52f), new Vector2(500f, 260f), 22f, Color.white);
        SetRect("NextButton", new Vector2(300f, 64f), new Vector2(0f, -232f));
        SetTextInChildren("NextButton", 27f, TextAlignmentOptions.Center, Ink);
    }

    private static void LayoutQaAssistant()
    {
        GameObject card = FindSceneObject("TextCard");
        if (card != null)
        {
            // The card grows downward from its top edge. Its max height ends
            // above the status line and input row, so long AI replies cannot
            // cover the controls.
            SetAnchoredRect("TextCard", new Vector2(740f, 240f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, 1f), new Vector2(-210f, 285f));
            Image cardImage = card.GetComponent<Image>();
            if (cardImage != null)
            {
                Undo.RecordObject(cardImage, "Layout AR Guide Assistant");
                EnsureBuiltinSprite(cardImage);
                cardImage.type = Image.Type.Sliced;
                cardImage.color = Paper;
            }

            TMPBackgroundAutoSize autoSize = card.GetComponent<TMPBackgroundAutoSize>();
            if (autoSize != null)
            {
                Undo.RecordObject(autoSize, "Layout AR Guide Assistant");
                autoSize.paddingLeft = 40f;
                autoSize.paddingRight = 40f;
                autoSize.paddingTop = 76f;
                autoSize.paddingBottom = 32f;
                autoSize.minHeight = 240f;
                autoSize.maxHeight = 430f;
            }
            EnsureAssistantHeader(card.transform);
        }

        // TMPBackgroundAutoSize also updates these in LateUpdate.  Stretch
        // anchors are essential: otherwise its offset writes collapse the
        // answer into a zero-width vertical text column.
        SetStretchInsetRect("AnswerText", new Vector4(40f, 76f, 40f, 32f));
        SetAnswerText();

        SetRect("VoiceStatusText", new Vector2(710f, 28f), new Vector2(-225f, -205f));
        SetText("VoiceStatusText", 20f, TextAlignmentOptions.Center, Grape);

        SetRect("QuestionInput", new Vector2(510f, 64f), new Vector2(-320f, -260f));
        SetInputText("QuestionInput", 23f);
        SetActionButton("VoiceButton", new Vector2(170f, 64f), new Vector2(50f, -260f), 21f, Color.white);
        SetActionButton("SendButton", new Vector2(130f, 64f), new Vector2(205f, -260f), 20f, Color.white);
        SetActionButton("StartQuizButtion", new Vector2(300f, 78f), new Vector2(430f, -265f), 24f, Color.white);
    }

    private static void LayoutMediaEntry()
    {
        // This is the normal-guide entry, not the video itself. Keeping its
        // root compact prevents its Image from covering the entire HUD and
        // blocking clicks on the assistant.
        SetRect("PlayMediaPanel", new Vector2(300f, 78f), new Vector2(430f, -165f));
        SetActionButton("Button(play)", new Vector2(300f, 78f), Vector2.zero, 24f, Color.white);
    }

    private static void LayoutVideoModal()
    {
        // VideoPanel is intentionally a full-screen modal. It appears only
        // after the user clicks the compact entry above.
        SetStretchRect("VideoPanel");
        SetRect("RawImage", new Vector2(920f, 518f), new Vector2(0f, -8f));
        SetActionButton("Button(close)", new Vector2(144f, 54f), new Vector2(450f, 265f), 21f, Color.white);
    }

    private static void LayoutResultPanel()
    {
        SetRect("ResultIcon", new Vector2(108f, 108f), new Vector2(0f, 172f));
        SetRect("ExplanationCard", new Vector2(830f, 252f), new Vector2(0f, -8f));
        SetStretchInsetRect("ExplanationText", new Vector4(38f, 30f, 38f, 26f));
        SetText("ExplanationText", 25f, TextAlignmentOptions.TopLeft, Hex("5D6078"));
        SetActionButton("NextButton", new Vector2(300f, 64f), new Vector2(0f, -218f), 25f, Ink);
    }

    private static void LayoutSuccessPanel()
    {
        SetRect("SuccessText", new Vector2(700f, 220f), new Vector2(0f, 88f));
        SetText("SuccessText", 34f, TextAlignmentOptions.Center, Ink);
        SetActionButton("CloseSuccessButton", new Vector2(280f, 70f), new Vector2(0f, -145f), 25f, Color.white);
    }

    private static void EnsureAssistantHeader(Transform card)
    {
        Transform header = card.Find("AssistantHeader");
        if (header == null)
        {
            GameObject go = new GameObject("AssistantHeader", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            Undo.RegisterCreatedObjectUndo(go, "Create AR Guide Assistant Header");
            go.transform.SetParent(card, false);
            header = go.transform;

            GameObject label = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            Undo.RegisterCreatedObjectUndo(label, "Create AR Guide Assistant Label");
            label.transform.SetParent(header, false);
        }

        RectTransform headerRect = header.GetComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(.5f, 1f);
        headerRect.offsetMin = new Vector2(0f, -58f);
        headerRect.offsetMax = Vector2.zero;

        Image headerImage = header.GetComponent<Image>();
        EnsureBuiltinSprite(headerImage);
        headerImage.type = Image.Type.Sliced;
        headerImage.color = Sky;

        TMP_Text answer = FindSceneObject("AnswerText")?.GetComponent<TMP_Text>();
        TMP_Text labelText = header.GetComponentInChildren<TMP_Text>(true);
        if (labelText == null) return;
        RectTransform labelRect = labelText.rectTransform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(28f, 0f);
        labelRect.offsetMax = new Vector2(-28f, 0f);
        if (answer != null) labelText.font = answer.font;
        labelText.text = "AR 导览助手  ·  校园知识问答";
        labelText.fontSize = 26f;
        labelText.fontStyle = FontStyles.Bold;
        labelText.color = Color.white;
        labelText.alignment = TextAlignmentOptions.MidlineLeft;
    }

    private static void SetAnswerText()
    {
        GameObject go = FindSceneObject("AnswerText");
        TMP_Text text = go != null ? go.GetComponent<TMP_Text>() : null;
        if (text == null) return;
        Undo.RecordObject(text, "Layout AR Guide Assistant");
        text.enableAutoSizing = true;
        text.fontSizeMin = 22f;
        text.fontSizeMax = 32f;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.color = Hex("4A5067");
        text.lineSpacing = 9f;
        text.paragraphSpacing = 10f;
        text.fontStyle = FontStyles.Normal;
    }

    private static void SetInputText(string objectName, float fontSize)
    {
        GameObject go = FindSceneObject(objectName);
        TMP_InputField input = go != null ? go.GetComponent<TMP_InputField>() : null;
        if (input == null) return;
        Undo.RecordObject(input, "Layout AR Guide Assistant");
        input.pointSize = fontSize;
        if (input.textComponent != null)
        {
            input.textComponent.fontSize = fontSize;
            input.textComponent.color = Ink;
        }
        if (input.placeholder != null) input.placeholder.color = Hex("A6A1B5");
    }

    private static void SetActionButton(string objectName, Vector2 size, Vector2 position, float fontSize, Color textColor)
    {
        SetRect(objectName, size, position);
        SetTextInChildren(objectName, fontSize, TextAlignmentOptions.Center, textColor);
    }

    private static void SetQuizOption(string objectName, Vector2 size, Vector2 position, float fontSize, Color textColor)
    {
        SetRect(objectName, size, position);
        SetTextInChildren(objectName, fontSize, TextAlignmentOptions.MidlineLeft, textColor);
    }

    private static void SetRect(string objectName, Vector2 size, Vector2 position)
    {
        GameObject go = FindSceneObject(objectName);
        if (go == null) return;
        RectTransform rect = go.GetComponent<RectTransform>();
        if (rect == null) return;
        Undo.RecordObject(rect, "Layout Campus Adventure UI");
        rect.anchorMin = new Vector2(.5f, .5f);
        rect.anchorMax = new Vector2(.5f, .5f);
        rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    private static void SetText(string objectName, float fontSize, TextAlignmentOptions alignment, Color color)
    {
        GameObject go = FindSceneObject(objectName);
        TMP_Text text = go != null ? go.GetComponent<TMP_Text>() : null;
        if (text == null) return;
        Undo.RecordObject(text, "Layout Campus Adventure Quiz");
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
    }

    private static void SetTextInChildren(string objectName, float fontSize, TextAlignmentOptions alignment, Color color)
    {
        GameObject go = FindSceneObject(objectName);
        if (go == null) return;
        foreach (TMP_Text text in go.GetComponentsInChildren<TMP_Text>(true))
        {
            Undo.RecordObject(text, "Layout Campus Adventure Quiz");
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.margin = new Vector4(34f, 0f, 24f, 0f);
        }
    }

    private static void SetAnchoredRect(string objectName, Vector2 size, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position)
    {
        GameObject go = FindSceneObject(objectName);
        if (go == null) return;
        RectTransform rect = go.GetComponent<RectTransform>();
        if (rect == null) return;
        Undo.RecordObject(rect, "Layout Campus Adventure UI");
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    private static void SetStretchRect(string objectName)
    {
        GameObject go = FindSceneObject(objectName);
        if (go == null) return;
        RectTransform rect = go.GetComponent<RectTransform>();
        if (rect == null) return;
        Undo.RecordObject(rect, "Layout Campus Adventure UI");
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(.5f, .5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void SetStretchInsetRect(string objectName, Vector4 inset)
    {
        GameObject go = FindSceneObject(objectName);
        if (go == null) return;
        RectTransform rect = go.GetComponent<RectTransform>();
        if (rect == null) return;
        Undo.RecordObject(rect, "Layout Campus Adventure UI");
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(.5f, .5f);
        rect.offsetMin = new Vector2(inset.x, inset.w);
        rect.offsetMax = new Vector2(-inset.z, -inset.y);
    }

    private static GameObject FindSceneObject(string objectName)
    {
        // GameObject.Find ignores inactive quiz and video children. The menu
        // command must still lay them out while the app is in its idle state.
        foreach (GameObject candidate in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (candidate.name != objectName) continue;
            if (!candidate.scene.IsValid()) continue;
            if (candidate.hideFlags != HideFlags.None) continue;
            return candidate;
        }
        return null;
    }

    private static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString("#" + hex, out Color color);
        return color;
    }
}

using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Android/Pico voice input adapter. The former implementation used
/// UnityEngine.Windows.Speech, which cannot compile for Android.
/// </summary>
public class VoiceInputToQA : MonoBehaviour
{
    [Header("UI References")]
    public TMP_InputField questionInput;
    public Button sendButton;
    public TMP_Text statusText;
    public TMP_Text voiceButtonText;

    [Header("Speech Control")]
    public NarrationSpeechController narrationSpeechController;
    public bool autoSendAfterStop = true;

    [Header("Android Speech Settings")]
    public string language = "zh-CN";
    public float initialSilenceTimeout = 3f;
    public float autoSilenceTimeout = 2.5f;

    private bool isListening;
    private bool isTransitioning;
    private bool manualStopRequested;

#if UNITY_ANDROID && !UNITY_EDITOR
    private AndroidJavaObject speechRecognizer;
    private AndroidJavaObject speechIntent;
    private AndroidSpeechListener speechListener;
#endif

    private void Awake()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(
                UnityEngine.Android.Permission.Microphone))
        {
            UnityEngine.Android.Permission.RequestUserPermission(
                UnityEngine.Android.Permission.Microphone);
        }
#endif
    }

    public void ToggleVoiceInput()
    {
        if (isTransitioning)
            return;

        if (isListening)
            StopVoiceInput();
        else
            StartCoroutine(StartVoiceInputRoutine());
    }

    private IEnumerator StartVoiceInputRoutine()
    {
        isTransitioning = true;

        if (questionInput == null)
        {
            SetStatus("未绑定 QuestionInput");
            isTransitioning = false;
            yield break;
        }

        if (narrationSpeechController != null)
            narrationSpeechController.speechEnabled = false;

        questionInput.text = string.Empty;
        // 录音启动后按钮仍然是同一个 ToggleVoiceInput 入口，
        // 因此必须明确提示用户再次点击即可结束录音。
        SetVoiceButtonLabel("结束录音");
        SetStatus("正在听，请再次点击结束录音");

#if UNITY_ANDROID && !UNITY_EDITOR
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(
                UnityEngine.Android.Permission.Microphone))
        {
            SetStatus("请允许麦克风权限后再试");
            RestoreSpeechSystems();
            isTransitioning = false;
            yield break;
        }

        try
        {
            CreateAndroidRecognizer();
            speechRecognizer.Call("startListening", speechIntent);
            isListening = true;
        }
        catch (System.Exception e)
        {
            Debug.LogError("[VoiceInput] Android 语音启动失败: " + e);
            SetStatus("语音启动失败: " + e.Message);
            FinishRecognition(false);
        }
#else
        SetStatus("请在 Pico Android 设备上运行语音输入");
        Debug.Log("[VoiceInput] Editor/当前平台不运行 Android SpeechRecognizer。");
        RestoreSpeechSystems();
#endif

        isTransitioning = false;
        yield return null;
    }

    public void StopVoiceInput()
    {
        if (!isListening)
            return;

        manualStopRequested = true;
        SetStatus("正在结束录音...");
#if UNITY_ANDROID && !UNITY_EDITOR
        if (speechRecognizer != null)
            speechRecognizer.Call("stopListening");
        else
            FinishRecognition(false);
#else
        FinishRecognition(false);
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private void CreateAndroidRecognizer()
    {
        if (speechRecognizer != null)
            speechRecognizer.Call("destroy");

        using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
        using (var recognizerClass = new AndroidJavaClass("android.speech.SpeechRecognizer"))
        {
            speechRecognizer = recognizerClass.CallStatic<AndroidJavaObject>(
                "createSpeechRecognizer", activity);
        }

        speechListener = new AndroidSpeechListener(this);
        speechRecognizer.Call("setRecognitionListener", speechListener);

        speechIntent = new AndroidJavaObject("android.content.Intent",
            "android.speech.action.RECOGNIZE_SPEECH");
        speechIntent.Call<AndroidJavaObject>("putExtra",
            "android.speech.extra.LANGUAGE_MODEL", "free_form");
        speechIntent.Call<AndroidJavaObject>("putExtra",
            "android.speech.extra.LANGUAGE", language);
        speechIntent.Call<AndroidJavaObject>("putExtra",
            "android.speech.extra.PARTIAL_RESULTS", true);
        speechIntent.Call<AndroidJavaObject>("putExtra",
            "android.speech.extra.MAX_RESULTS", 1);
    }

    private sealed class AndroidSpeechListener : AndroidJavaProxy
    {
        private readonly VoiceInputToQA owner;

        public AndroidSpeechListener(VoiceInputToQA owner)
            : base("android.speech.RecognitionListener")
        {
            this.owner = owner;
        }

        public void onReadyForSpeech(AndroidJavaObject parameters) { }
        public void onBeginningOfSpeech() { }
        public void onRmsChanged(float rmsdB) { }
        public void onBufferReceived(byte[] buffer) { }
        public void onEndOfSpeech() { }
        public void onEvent(int eventType, AndroidJavaObject parameters) { }

        public void onPartialResults(AndroidJavaObject results)
        {
            owner.ApplyResults(results, false);
        }

        public void onResults(AndroidJavaObject results)
        {
            owner.ApplyResults(results, true);
        }

        public void onError(int error)
        {
            owner.OnAndroidSpeechError(error);
        }
    }

    private void ApplyResults(AndroidJavaObject results, bool completed)
    {
        if (results == null)
            return;

        using (var matches = results.Call<AndroidJavaObject>(
                   "getStringArrayList", "results_recognition"))
        {
            if (matches == null || matches.Call<int>("size") == 0)
                return;

            string text = matches.Call<string>("get", 0);
            if (!string.IsNullOrWhiteSpace(text) && questionInput != null)
            {
                questionInput.text = text;
                SetStatus(completed ? "识别完成: " + text : "识别中: " + text);
            }
        }

        if (completed)
            FinishRecognition(true);
    }

    private void OnAndroidSpeechError(int error)
    {
        Debug.LogWarning("[VoiceInput] Android SpeechRecognizer error: " + error);
        SetStatus("语音识别结束（错误码 " + error + "）");
        FinishRecognition(false);
    }
#endif

    private void FinishRecognition(bool recognized)
    {
        bool shouldSend = recognized || manualStopRequested;
        isListening = false;
        isTransitioning = false;
        SetVoiceButtonLabel("开始录音");

#if UNITY_ANDROID && !UNITY_EDITOR
        if (speechRecognizer != null)
        {
            speechRecognizer.Call("cancel");
            speechRecognizer.Call("destroy");
            speechRecognizer = null;
        }
        speechIntent = null;
        speechListener = null;
#endif

        RestoreSpeechSystems();

        if (autoSendAfterStop && shouldSend && sendButton != null &&
            questionInput != null && !string.IsNullOrWhiteSpace(questionInput.text))
        {
            sendButton.onClick.Invoke();
        }

        manualStopRequested = false;
    }

    private void RestoreSpeechSystems()
    {
        if (narrationSpeechController != null)
            narrationSpeechController.speechEnabled = true;
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
            statusText.text = message;
    }

    private void SetVoiceButtonLabel(string message)
    {
        if (voiceButtonText != null)
            voiceButtonText.text = message;
    }

    private void OnDestroy()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (speechRecognizer != null)
        {
            speechRecognizer.Call("cancel");
            speechRecognizer.Call("destroy");
            speechRecognizer = null;
        }
#endif
        RestoreSpeechSystems();
    }
}

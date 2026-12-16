using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// RAGFlow 接入（2026-10-08）：问答面板「服务器」→「改地址」的数字小键盘，在头显里改问答服务器的 IP:端口。
    /// 草稿见 DevScreenshots/RAGFlow接入/草稿/（用户 2026-10-08 确认）。
    ///
    /// - 卡片里：电话式 3×4 数字键（1～9、.、0、:）、地址框、「退格」「清空」；
    /// - 底部一行（平时是输入框、「开始录音」「发送」的位置）：测试结果、「测试」「保存」；
    /// - 「测试」只访问不调用大模型的接口：RAGFlow 查 /api/v1/system/healthz，有 Key 时再查 /api/v1/chats 核对 Key 和助手；
    ///   旧接口只看能不能连上；
    /// - 「保存」把新地址写进 qa_config.json（QAServerConfig.SaveUrl，其他项包括 apiKey 原样保留），回到服务器信息；
    /// - 只改主机和端口，协议（http / https）和路径保持原样；助手 ID 和 Key 不在头显里输入。
    /// 打开、关闭由 QAPanelView 控制；所有按钮平贴在唯一的 Canvas 上，只用点击（HandRay 的约束）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QAServerEditor : MonoBehaviour
    {
        public UITheme theme;
        public QAPanelController controller;

        [Header("卡片里的键盘区")]
        public GameObject keypad;
        public TMP_Text addressText;
        public Button[] keys = new Button[0];
        public Button backspaceButton;
        public Button clearButton;

        [Header("底部一行")]
        public GameObject statusStrip;
        public TMP_Text statusText;
        public Button testButton;
        public Button saveButton;

        [Header("设置")]
        [Tooltip("地址最多几个字符（255.255.255.255:65535 是 21 个）")]
        public int maxLength = 21;
        [Tooltip("「测试」每个请求的超时（秒）")]
        public int testTimeoutSeconds = 5;

        public enum StatusKind { Hint, Testing, Ok, Warning, Error }

        public const string HintText = "改好后先点「测试」，再点「保存」";
        public const string TestingText = "正在连接...";

        public bool IsOpen { get; private set; }
        /// <summary>正在编辑的"主机:端口"。</summary>
        public string Address { get; private set; } = "";
        public string Status { get; private set; } = "";
        public StatusKind Kind { get; private set; }
        public bool Testing { get { return testRoutine != null; } }

        /// <summary>「保存」成功后触发（QAPanelView 据此回到服务器信息）。</summary>
        public event Action<QAServerEditor> Saved;

        Coroutine testRoutine;
        UnityWebRequest activeRequest;

        // ------------------------------------------------------------ 打开 / 关闭

        /// <summary>打开键盘，地址框里是当前地址的"主机:端口"。</summary>
        public void Open()
        {
            StopTest();
            Address = controller != null ? QAServerConfig.HostAndPort(controller.qaApiUrl) : "";
            if (Address.Length > maxLength) Address = Address.Substring(0, maxLength);
            IsOpen = true;
            SetVisible(true);
            SetStatus(StatusKind.Hint, HintText);
            Refresh();
        }

        /// <summary>关闭键盘，不保存。</summary>
        public void Close()
        {
            StopTest();
            IsOpen = false;
            SetVisible(false);
        }

        void OnDisable()
        {
            StopTest();
        }

        void SetVisible(bool visible)
        {
            if (keypad != null) keypad.SetActive(visible);
            if (statusStrip != null) statusStrip.SetActive(visible);
            if (testButton != null) testButton.gameObject.SetActive(visible);
            if (saveButton != null) saveButton.gameObject.SetActive(visible);
        }

        // ------------------------------------------------------------ 按键

        /// <summary>数字键、「.」「:」（按钮的序列化点击事件传入按键文字）。</summary>
        public void Type(string key)
        {
            if (!IsOpen || Testing || string.IsNullOrEmpty(key)) return;
            if (Address.Length + key.Length > maxLength) return;
            Address += key;
            AfterEdit();
        }

        public void Backspace()
        {
            if (!IsOpen || Testing || Address.Length == 0) return;
            Address = Address.Substring(0, Address.Length - 1);
            AfterEdit();
        }

        public void Clear()
        {
            if (!IsOpen || Testing || Address.Length == 0) return;
            Address = "";
            AfterEdit();
        }

        void AfterEdit()
        {
            // 改过地址后，上一次的测试结果不再对应当前地址。
            if (Kind != StatusKind.Hint) SetStatus(StatusKind.Hint, HintText);
            Refresh();
        }

        // ------------------------------------------------------------ 测试 / 保存

        public void Test()
        {
            if (!IsOpen || Testing || controller == null) return;
            string problem;
            string url = QAServerConfig.WithHostPort(controller.qaApiUrl, Address, out problem);
            if (url == null)
            {
                SetStatus(StatusKind.Error, problem);
                return;
            }
            testRoutine = StartCoroutine(TestRoutine(url));
            Refresh();
        }

        public void Save()
        {
            if (!IsOpen || Testing) return;
            string problem;
            string url = QAServerConfig.WithHostPort(controller != null ? controller.qaApiUrl : "", Address, out problem);
            if (url == null)
            {
                SetStatus(StatusKind.Error, problem);
                return;
            }
            string error = QAServerConfig.SaveUrl(url);
            if (error != null)
            {
                SetStatus(StatusKind.Error, error);
                return;
            }
            Close();
            var handler = Saved;
            if (handler != null)
            {
                try { handler(this); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        IEnumerator TestRoutine(string url)
        {
            SetStatus(StatusKind.Testing, TestingText);
            float started = Time.realtimeSinceStartup;
            bool ragflow = controller.protocol == QAPanelController.QaProtocol.Ragflow;
            string probe = ragflow ? RagflowProtocol.HealthUrl(url) : url;
            long code;
            string body, error;
            UnityWebRequest.Result result;
            using (var request = UnityWebRequest.Get(probe))
            {
                activeRequest = request;
                request.timeout = Mathf.Max(1, testTimeoutSeconds);
                yield return request.SendWebRequest();
                activeRequest = null;
                result = request.result;
                code = request.responseCode;
                error = request.error ?? "";
                body = request.downloadHandler != null ? request.downloadHandler.text : "";
            }
            Debug.Log("[QAServerEditor] 测试 " + probe + "：" + result + "，HTTP " + code + (error.Length > 0 ? "，" + error : "") + "，" + RagflowProtocol.Clip(body, 300));

            // 旧接口：只要服务器有回应（哪怕是 404 / 405）就算连得上。
            if (result == UnityWebRequest.Result.ConnectionError || (ragflow && result != UnityWebRequest.Result.Success))
            {
                Finish(StatusKind.Error, ConnectionProblem(result, code, error));
                yield break;
            }
            if (!ragflow)
            {
                Finish(StatusKind.Ok, "能连上（旧接口，" + Seconds(started) + "）");
                yield break;
            }
            if (!RagflowProtocol.IsHealthy(body))
            {
                Finish(StatusKind.Error, "连上了，但不是 RAGFlow 服务器");
                yield break;
            }
            if (string.IsNullOrWhiteSpace(controller.ApiKey))
            {
                Finish(StatusKind.Warning, "能连上；还没有设置 API Key");
                yield break;
            }

            // 有 Key：查一次助手列表，核对 Key 和助手 ID（不调用大模型）。
            using (var request = UnityWebRequest.Get(RagflowProtocol.ChatsUrl(url, controller.ragflowChatId)))
            {
                activeRequest = request;
                request.timeout = Mathf.Max(1, testTimeoutSeconds);
                request.SetRequestHeader("Authorization", "Bearer " + controller.ApiKey.Trim());
                yield return request.SendWebRequest();
                activeRequest = null;
                result = request.result;
                code = request.responseCode;
                error = request.error ?? "";
                body = request.downloadHandler != null ? request.downloadHandler.text : "";
            }
            string name, message;
            var check = RagflowProtocol.ParseChats(body, code, out name, out message);
            Debug.Log("[QAServerEditor] 核对 Key 和助手：" + check + (name.Length > 0 ? "，助手 " + name : "") + (message.Length > 0 ? "，" + message : ""));
            switch (check)
            {
                case RagflowProtocol.ChatCheck.Ok: Finish(StatusKind.Ok, "连接正常，Key 有效（" + Seconds(started) + "）"); break;
                case RagflowProtocol.ChatCheck.BadKey: Finish(StatusKind.Warning, "能连上，但 Key 无效"); break;
                case RagflowProtocol.ChatCheck.NoChat: Finish(StatusKind.Warning, "能连上，但找不到这个助手"); break;
                default:
                    Finish(result == UnityWebRequest.Result.Success ? StatusKind.Warning : StatusKind.Error,
                        result == UnityWebRequest.Result.Success ? "能连上，但核对 Key 时出错了" : ConnectionProblem(result, code, error));
                    break;
            }
        }

        void Finish(StatusKind kind, string text)
        {
            testRoutine = null;
            SetStatus(kind, text);
            Refresh();
        }

        void StopTest()
        {
            if (testRoutine != null) StopCoroutine(testRoutine);
            testRoutine = null;
            if (activeRequest != null)
            {
                // 协程停掉后 using 不会再执行：在这里中止并释放。
                try { activeRequest.Abort(); activeRequest.Dispose(); } catch (Exception) { }
                activeRequest = null;
            }
        }

        static string Seconds(float started)
        {
            return (Time.realtimeSinceStartup - started).ToString("0.0") + " 秒";
        }

        /// <summary>连不上时给用户看的一句话（不超过一行）。</summary>
        public static string ConnectionProblem(UnityWebRequest.Result result, long code, string error)
        {
            if (result == UnityWebRequest.Result.ProtocolError) return "服务器出错了（HTTP " + code + "）";
            error = error ?? "";
            if (error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 || error.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0)
                return "等待超时：服务器没有响应";
            return "连不上：请确认头显和电脑在同一网络";
        }

        /// <summary>键盘界面上会出现的全部固定文字（回归检查缺字用，由 QAPanelView.FixedTexts 汇总）。</summary>
        public static string[] FixedTexts()
        {
            return new[]
            {
                "改地址测试保存退格清空服务器 IP:端口0123456789.:|",
                HintText, TestingText,
                "连接正常，Key 有效（0.0 秒）能连上，但 Key 无效能连上，但找不到这个助手能连上；还没有设置 API Key能连上（旧接口，0.0 秒）",
                "连上了，但不是 RAGFlow 服务器能连上，但核对 Key 时出错了",
                "服务器出错了（HTTP 502）等待超时：服务器没有响应连不上：请确认头显和电脑在同一网络",
                // QAServerConfig.CheckHostPort / SaveUrl 的说明
                "地址是空的只能有一个冒号（IP:端口）冒号前面要有 IP。IP 应是 4 段数字，例如 192.0.2.12IP 每段应是 0 到 255 的数字",
                "主机名不对：端口应是 1 到 65535 的数字，例如 9380地址不对：读取 qa_config.json 失败：写入 qa_config.json 失败：",
            };
        }

        // ------------------------------------------------------------ 显示

        void SetStatus(StatusKind kind, string text)
        {
            Kind = kind;
            Status = text ?? "";
            if (statusText == null) return;
            statusText.text = Status;
            if (theme == null) return;
            switch (kind)
            {
                case StatusKind.Ok: statusText.color = theme.successColor; break;
                case StatusKind.Warning: statusText.color = theme.accentColor; break;
                case StatusKind.Error: statusText.color = theme.errorColor; break;
                default: statusText.color = theme.secondaryTextColor; break;
            }
        }

        void Refresh()
        {
            if (addressText != null)
            {
                string caret = theme != null ? "#" + ColorUtility.ToHtmlStringRGB(theme.accentColor) : "#D9A441";
                addressText.text = "<noparse>" + Address + "</noparse><color=" + caret + ">|</color>";
            }
            bool idle = !Testing;
            foreach (var key in keys)
                if (key != null) key.interactable = idle;
            if (backspaceButton != null) backspaceButton.interactable = idle && Address.Length > 0;
            if (clearButton != null) clearButton.interactable = idle && Address.Length > 0;
            if (testButton != null) testButton.interactable = idle;
            if (saveButton != null) saveButton.interactable = idle;
        }
    }
}

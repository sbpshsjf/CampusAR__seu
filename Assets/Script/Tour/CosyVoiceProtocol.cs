using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 龙铃音色（2026-10-23，用户确认）：阿里云百炼 CosyVoice 语音合成的 WebSocket 协议（纯函数，回归检查直接调用）。
    /// 客户端发 run-task → 收 task-started → 发 continue-task（文字）和 finish-task → 收二进制音频帧，直到 task-finished 或 task-failed。
    /// 同一任务的消息用同一个 task_id，streaming 固定为 duplex。CosyVoice 只有 WebSocket 接口，没有 HTTP 接口。
    /// </summary>
    public static class CosyVoiceProtocol
    {
        public const string DefaultUrl = "wss://dashscope.aliyuncs.com/api-ws/v1/inference";
        public const string DefaultModel = "cosyvoice-v3-flash";
        public const string DefaultVoice = "longling_v3";
        public const int SampleRate = 22050;

        public enum EventKind { Started, Generated, Finished, Failed, Unknown }

        public struct ServerEvent
        {
            public EventKind kind;
            public string taskId;
            public string errorCode;
            public string errorMessage;
        }

        public static string RunTask(string taskId, string model, string voice)
        {
            return "{\"header\":" + Header("run-task", taskId) + ",\"payload\":{\"task_group\":\"audio\",\"task\":\"tts\",\"function\":\"SpeechSynthesizer\",\"model\":" + Quote(model)
                + ",\"parameters\":{\"text_type\":\"PlainText\",\"voice\":" + Quote(voice) + ",\"format\":\"pcm\",\"sample_rate\":" + SampleRate.ToString(CultureInfo.InvariantCulture)
                + ",\"volume\":50,\"rate\":1,\"pitch\":1},\"input\":{}}}";
        }

        public static string ContinueTask(string taskId, string text)
        {
            return "{\"header\":" + Header("continue-task", taskId) + ",\"payload\":{\"input\":{\"text\":" + Quote(text) + "}}}";
        }

        public static string FinishTask(string taskId)
        {
            return "{\"header\":" + Header("finish-task", taskId) + ",\"payload\":{\"input\":{}}}";
        }

        [Serializable] sealed class EventHeader { public string @event; public string task_id; public string error_code; public string error_message; }
        [Serializable] sealed class EventMessage { public EventHeader header; }

        /// <summary>解析服务端的文本消息；不认识的事件、不合法的 JSON 都返回 Unknown，不抛异常。</summary>
        public static ServerEvent ParseEvent(string json)
        {
            var result = new ServerEvent { kind = EventKind.Unknown, taskId = "", errorCode = "", errorMessage = "" };
            if (string.IsNullOrEmpty(json)) return result;
            EventMessage message;
            try { message = JsonUtility.FromJson<EventMessage>(json); }
            catch (Exception) { return result; }
            if (message == null || message.header == null) return result;
            result.taskId = message.header.task_id ?? "";
            result.errorCode = message.header.error_code ?? "";
            result.errorMessage = message.header.error_message ?? "";
            switch (message.header.@event)
            {
                case "task-started": result.kind = EventKind.Started; break;
                case "result-generated": result.kind = EventKind.Generated; break;
                case "task-finished": result.kind = EventKind.Finished; break;
                case "task-failed": result.kind = EventKind.Failed; break;
            }
            return result;
        }

        /// <summary>16 位小端有符号 PCM（只用前 count 字节，奇数尾字节丢弃）→ [-1, 1) 的采样。</summary>
        public static float[] PcmToSamples(byte[] pcm, int count)
        {
            if (pcm == null) return new float[0];
            count = Math.Min(count, pcm.Length);
            var samples = new float[Math.Max(0, count / 2)];
            for (int i = 0; i < samples.Length; i++) samples[i] = (short)(pcm[2 * i] | (pcm[2 * i + 1] << 8)) / 32768f;
            return samples;
        }

        static string Header(string action, string taskId)
        {
            return "{\"action\":" + Quote(action) + ",\"task_id\":" + Quote(taskId) + ",\"streaming\":\"duplex\"}";
        }

        static string Quote(string value)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in value ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}

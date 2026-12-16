using System;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SRTP.Tour
{
    /// <summary>
    /// 龙铃音色（2026-10-23）：CosyVoice WebSocket 客户端。一个实例对应一段回答：第一次合成时建立连接，之后每句一个任务、复用连接；
    /// 连接断了下一次调用会重新连接（QAAnswerSpeech 第一次失败就改用离线，实际不会走到）。Dispose 立即中断连接（正在合成的一句马上结束，这是离线引擎做不到的）。
    /// 超时按"多久没收到数据"算（终审 I1）：长句的音频一段一段到，只要间隔不超过 timeoutMs 就不算超时；另有一句总长 MaxSentenceMs 的上限。
    /// 一次只合成一句（调用方按顺序 await）。合成在线程池上进行，结果的 continuation 不回主线程，调用方自己切回。
    /// 握手头 Authorization: bearer Key；Key 不写进任何日志或 detail。
    /// </summary>
    public sealed class CosyVoiceClient : IDisposable
    {
        public enum Failure { None, Timeout, Connect, Unauthorized, TaskFailed, Closed, Empty }

        public sealed class Result
        {
            public float[] samples;
            public int rate;
            public long ms;
            public Failure failure;
            public string detail = "";
        }

        /// <summary>一句的总时长上限（防止服务端一直滴答发数据却不结束）。</summary>
        public const int MaxSentenceMs = 30000;

        readonly string url, apiKey, model, voice;
        readonly CancellationTokenSource disposed = new CancellationTokenSource();
        readonly object gate = new object();
        ClientWebSocket socket;

        public CosyVoiceClient(string url, string apiKey, string model, string voice)
        {
            this.url = url;
            this.apiKey = apiKey ?? "";
            this.model = model;
            this.voice = voice;
        }

        /// <summary>
        /// 合成一句。timeoutMs 是"多久没收到数据就算超时"：从调用起算（含建立连接），之后每收到一条消息重新计时；
        /// 超时、连接失败、服务出错都在 Result.failure 里返回，不抛异常。
        /// ct 被取消时抛 OperationCanceledException。
        /// </summary>
        public Task<Result> SynthesizeAsync(string text, int timeoutMs, CancellationToken ct)
        {
            return Task.Run(() => Run(text ?? "", timeoutMs, ct));
        }

        public void Dispose()
        {
            if (disposed.IsCancellationRequested) return;
            disposed.Cancel();
            Drop();
        }

        async Task<Result> Run(string text, int timeoutMs, CancellationToken ct)
        {
            var watch = Stopwatch.StartNew();
            ct.ThrowIfCancellationRequested();
            if (disposed.IsCancellationRequested) return Fail(Failure.Closed, "客户端已关闭", watch);
            bool connected = false;
            using (var timeout = new CancellationTokenSource(Math.Max(1, timeoutMs)))
            using (var cap = new CancellationTokenSource(MaxSentenceMs))
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cap.Token, ct, disposed.Token))
            {
                var token = linked.Token;
                try
                {
                    var ws = await Connect(token).ConfigureAwait(false);
                    connected = true;
                    string taskId = Guid.NewGuid().ToString("N");
                    await SendText(ws, CosyVoiceProtocol.RunTask(taskId, model, voice), token).ConfigureAwait(false);
                    var audio = new MemoryStream();
                    bool started = false;
                    while (true)
                    {
                        var message = await Receive(ws, token).ConfigureAwait(false);
                        if (!timeout.IsCancellationRequested) timeout.CancelAfter(Math.Max(1, timeoutMs)); // 收到东西就重新计时
                        if (message.type == WebSocketMessageType.Close)
                        {
                            Drop();
                            return Fail(Failure.Closed, "服务端关闭了连接", watch);
                        }
                        if (message.type == WebSocketMessageType.Binary)
                        {
                            if (started) audio.Write(message.data, 0, message.data.Length);
                            continue;
                        }
                        var e = CosyVoiceProtocol.ParseEvent(Encoding.UTF8.GetString(message.data));
                        if (e.kind == CosyVoiceProtocol.EventKind.Failed)
                        {
                            Drop();
                            return Fail(IsAuthError(e.errorCode) ? Failure.Unauthorized : Failure.TaskFailed, e.errorCode + " " + e.errorMessage, watch);
                        }
                        if (e.kind == CosyVoiceProtocol.EventKind.Started && !started)
                        {
                            started = true;
                            await SendText(ws, CosyVoiceProtocol.ContinueTask(taskId, text), token).ConfigureAwait(false);
                            await SendText(ws, CosyVoiceProtocol.FinishTask(taskId), token).ConfigureAwait(false);
                        }
                        else if (e.kind == CosyVoiceProtocol.EventKind.Finished && started)
                        {
                            byte[] pcm = audio.ToArray();
                            if (pcm.Length < 2) return Fail(Failure.Empty, "没有音频", watch);
                            return new Result { samples = CosyVoiceProtocol.PcmToSamples(pcm, pcm.Length), rate = CosyVoiceProtocol.SampleRate, ms = watch.ElapsedMilliseconds, failure = Failure.None };
                        }
                    }
                }
                catch (Exception e)
                {
                    Drop();
                    if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                    if (disposed.IsCancellationRequested) return Fail(Failure.Closed, "客户端已关闭", watch);
                    if (timeout.IsCancellationRequested) return Fail(Failure.Timeout, "超过 " + timeoutMs + " ms 没收到数据", watch);
                    if (cap.IsCancellationRequested) return Fail(Failure.Timeout, "一句超过 " + MaxSentenceMs + " ms", watch);
                    string detail = e.GetType().Name + " " + Describe(e);
                    if (connected) return Fail(Failure.Closed, detail, watch);
                    // Mono 的 ClientWebSocket 握手被拒时只说"Unable to connect"，不带状态码：再发一次普通 HTTP 请求看是不是 401 / 403。
                    int status = await ProbeStatus(timeoutMs - (int)watch.ElapsedMilliseconds).ConfigureAwait(false);
                    if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                    if (status == 401 || status == 403 || IsAuthStatus(detail)) return Fail(Failure.Unauthorized, "HTTP " + status, watch);
                    return Fail(Failure.Connect, detail + (status > 0 ? "（HTTP " + status + "）" : ""), watch);
                }
            }
        }

        async Task<ClientWebSocket> Connect(CancellationToken token)
        {
            lock (gate)
            {
                if (socket != null && socket.State == WebSocketState.Open) return socket;
            }
            Drop();
            var ws = new ClientWebSocket();
            ws.Options.SetRequestHeader("Authorization", "bearer " + apiKey);
            lock (gate) socket = ws;
            await ws.ConnectAsync(new Uri(url), token).ConfigureAwait(false);
            if (disposed.IsCancellationRequested) throw new OperationCanceledException(disposed.Token);
            return ws;
        }

        /// <summary>对同一地址（ws→http、wss→https）带同样的 Authorization 发 GET，返回 HTTP 状态码；没有响应或超时返回 0。</summary>
        async Task<int> ProbeStatus(int budgetMs)
        {
            if (budgetMs < 50 || disposed.IsCancellationRequested) return 0;
            try
            {
                var builder = new UriBuilder(url);
                builder.Scheme = builder.Scheme == "wss" ? "https" : "http";
                var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(builder.Uri);
                request.Method = "GET";
                request.Timeout = budgetMs;
                request.Headers["Authorization"] = "bearer " + apiKey;
                var pending = request.GetResponseAsync();
                if (await Task.WhenAny(pending, Task.Delay(budgetMs)).ConfigureAwait(false) != pending)
                {
                    request.Abort();
                    return 0;
                }
                using (var response = (System.Net.HttpWebResponse)await pending.ConfigureAwait(false)) return (int)response.StatusCode;
            }
            catch (System.Net.WebException e)
            {
                var response = e.Response as System.Net.HttpWebResponse;
                return response != null ? (int)response.StatusCode : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        void Drop()
        {
            ClientWebSocket old;
            lock (gate)
            {
                old = socket;
                socket = null;
            }
            if (old == null) return;
            try { old.Abort(); } catch (Exception) { }
            try { old.Dispose(); } catch (Exception) { }
        }

        struct Message
        {
            public WebSocketMessageType type;
            public byte[] data;
        }

        static async Task<Message> Receive(ClientWebSocket ws, CancellationToken token)
        {
            var buffer = new byte[16384];
            var all = new MemoryStream();
            while (true)
            {
                var r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
                if (r.MessageType == WebSocketMessageType.Close) return new Message { type = WebSocketMessageType.Close, data = new byte[0] };
                all.Write(buffer, 0, r.Count);
                if (r.EndOfMessage) return new Message { type = r.MessageType, data = all.ToArray() };
            }
        }

        static Task SendText(ClientWebSocket ws, string json, CancellationToken token)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            return ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
        }

        static bool IsAuthError(string code)
        {
            return !string.IsNullOrEmpty(code) && (code.IndexOf("InvalidApiKey", StringComparison.OrdinalIgnoreCase) >= 0 || code.IndexOf("AccessDenied", StringComparison.OrdinalIgnoreCase) >= 0
                || code.IndexOf("Unauthorized", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static bool IsAuthStatus(string detail)
        {
            return detail.Contains("401") || detail.Contains("403") || detail.IndexOf("Unauthorized", StringComparison.OrdinalIgnoreCase) >= 0 || detail.IndexOf("Forbidden", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string Describe(Exception e)
        {
            var sb = new StringBuilder(e.Message);
            for (var inner = e.InnerException; inner != null; inner = inner.InnerException) sb.Append(" ← ").Append(inner.Message);
            return sb.ToString();
        }

        static Result Fail(Failure failure, string detail, Stopwatch watch)
        {
            return new Result { failure = failure, detail = detail ?? "", ms = watch.ElapsedMilliseconds };
        }
    }
}

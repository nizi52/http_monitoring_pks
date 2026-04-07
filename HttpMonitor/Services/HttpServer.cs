using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HttpMonitor.Models;
using Newtonsoft.Json;

namespace HttpMonitor.Services
{
    public class HttpServer
    {
        private HttpListener? _listener;
        private CancellationTokenSource? _cts;
        private readonly ConcurrentDictionary<string, StoredMessage> _messages = new();
        private readonly List<RequestLogEntry> _log = new();
        private readonly object _logLock = new();
        private int _requestCounter = 0;
        private ServerStats _stats = new();
        private string _logFilePath = "logs.txt";

        public event Action<RequestLogEntry>? OnRequest;
        public event Action<string>? OnLog;

        public bool IsRunning { get; private set; }
        public ServerStats Stats => _stats;
        public IReadOnlyList<RequestLogEntry> Log { get { lock (_logLock) return _log.ToArray(); } }

        public void Start(int port, string logFilePath)
        {
            if (IsRunning) return;
            _logFilePath = logFilePath;
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://+:{port}/");
            _listener.Start();
            IsRunning = true;
            _stats = new ServerStats { StartTime = DateTime.Now };
            _cts = new CancellationTokenSource();
            Task.Run(() => ListenLoop(_cts.Token));
            LogInfo($"Сервер запущен на порту {port}");
        }

        public void Stop()
        {
            if (!IsRunning) return;
            _cts?.Cancel();
            _listener?.Stop();
            IsRunning = false;
            LogInfo("Сервер остановлен");
        }

        private async Task ListenLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _listener != null && _listener.IsListening)
            {
                try
                {
                    var context = await _listener.GetContextAsync();
                    _ = Task.Run(() => HandleRequest(context), ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    LogInfo($"Ошибка прослушивания: {ex.Message}");
                }
            }
        }

        private async Task HandleRequest(HttpListenerContext context)
        {
            var sw = Stopwatch.StartNew();
            var req = context.Request;
            var res = context.Response;
            int id = Interlocked.Increment(ref _requestCounter);

            string body = "";
            using (var reader = new StreamReader(req.InputStream, req.ContentEncoding))
                body = await reader.ReadToEndAsync();

            string headersStr = "";
            foreach (string key in req.Headers.AllKeys ?? Array.Empty<string>())
                headersStr += $"{key}: {req.Headers[key]}\n";

            string responseBody = "";
            int statusCode = 200;

            try
            {
                if (req.HttpMethod == "GET")
                {
                    _stats.GetRequests++;
                    responseBody = BuildStatusResponse();
                }
                else if (req.HttpMethod == "POST")
                {
                    _stats.PostRequests++;
                    responseBody = HandlePost(body);
                }
                else
                {
                    statusCode = 405;
                    responseBody = JsonConvert.SerializeObject(new { error = "Метод не поддерживается" });
                }
            }
            catch (Exception ex)
            {
                statusCode = 500;
                responseBody = JsonConvert.SerializeObject(new { error = ex.Message });
            }

            res.StatusCode = statusCode;
            res.ContentType = "application/json; charset=utf-8";
            var bytes = Encoding.UTF8.GetBytes(responseBody);
            res.ContentLength64 = bytes.Length;
            await res.OutputStream.WriteAsync(bytes);
            res.OutputStream.Close();

            sw.Stop();
            _stats.TotalRequests++;
            UpdateAvgTime(sw.ElapsedMilliseconds);

            var entry = new RequestLogEntry
            {
                Id = id,
                Timestamp = DateTime.Now,
                Method = req.HttpMethod,
                Url = req.Url?.PathAndQuery ?? "/",
                StatusCode = statusCode,
                ProcessingTimeMs = sw.ElapsedMilliseconds,
                RequestBody = body,
                ResponseBody = responseBody,
                Headers = headersStr,
                Direction = "IN"
            };

            lock (_logLock) _log.Add(entry);
            OnRequest?.Invoke(entry);
            WriteToFile(entry);
        }

        private string BuildStatusResponse()
        {
            return JsonConvert.SerializeObject(new
            {
                status = "running",
                uptime = _stats.UptimeDisplay,
                totalRequests = _stats.TotalRequests,
                getRequests = _stats.GetRequests,
                postRequests = _stats.PostRequests,
                avgProcessingMs = Math.Round(_stats.AvgProcessingMs, 2),
                messagesStored = _messages.Count,
                startTime = _stats.StartTime.ToString("yyyy-MM-dd HH:mm:ss")
            }, Formatting.Indented);
        }

        private string HandlePost(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                throw new Exception("Тело запроса пустое");

            dynamic? parsed = JsonConvert.DeserializeObject<dynamic>(body);
            string message = parsed?.message?.ToString() ?? body;

            var stored = new StoredMessage
            {
                Id = Guid.NewGuid().ToString("N")[..8].ToUpper(),
                Message = message,
                ReceivedAt = DateTime.Now
            };
            _messages[stored.Id] = stored;

            return JsonConvert.SerializeObject(new
            {
                success = true,
                id = stored.Id,
                message = "Сообщение сохранено",
                receivedAt = stored.ReceivedAt.ToString("yyyy-MM-dd HH:mm:ss")
            }, Formatting.Indented);
        }

        private void UpdateAvgTime(long ms)
        {
            double total = _stats.AvgProcessingMs * (_stats.TotalRequests - 1) + ms;
            _stats.AvgProcessingMs = _stats.TotalRequests > 0 ? total / _stats.TotalRequests : ms;
        }

        private void WriteToFile(RequestLogEntry entry)
        {
            try
            {
                var line = $"[{entry.TimeDisplay}] [{entry.Direction}] {entry.Method} {entry.Url} → {entry.StatusCode} ({entry.ProcessingTimeMs}мс)\n";
                File.AppendAllText(_logFilePath, line, Encoding.UTF8);
            }
            catch { /* не критично */ }
        }

        private void LogInfo(string msg)
        {
            OnLog?.Invoke($"[{DateTime.Now:HH:mm:ss}] {msg}");
            try { File.AppendAllText(_logFilePath, $"[{DateTime.Now:HH:mm:ss}] {msg}\n", Encoding.UTF8); }
            catch { }
        }

        public void SaveAllLogsToFile(string path)
        {
            lock (_logLock)
            {
                var sb = new StringBuilder();
                sb.AppendLine("=== HTTP Monitor — Экспорт логов ===");
                sb.AppendLine($"Дата экспорта: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine(new string('-', 80));
                foreach (var e in _log)
                {
                    sb.AppendLine($"[{e.TimeDisplay}] [{e.Direction}] {e.Method} {e.Url}");
                    sb.AppendLine($"  Статус: {e.StatusCode} | Время: {e.ProcessingTimeMs}мс");
                    if (!string.IsNullOrEmpty(e.RequestBody))
                        sb.AppendLine($"  Тело запроса: {e.RequestBody}");
                    sb.AppendLine();
                }
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using HttpMonitor.Models;
using Newtonsoft.Json;

namespace HttpMonitor.Services
{
    public class HttpClientService
    {
        private readonly HttpClient _client;
        private readonly List<RequestLogEntry> _log = new();
        private readonly object _logLock = new();
        private int _counter = 0;

        public event Action<RequestLogEntry>? OnRequest;

        public HttpClientService()
        {
            _client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(30)
            };
            _client.DefaultRequestHeaders.Add("User-Agent", "HttpMonitor/1.0");
        }

        public async Task<(string response, int statusCode, long elapsedMs)> SendGetAsync(string url)
        {
            var sw = Stopwatch.StartNew();
            int statusCode = 0;
            string responseBody = "";

            try
            {
                var response = await _client.GetAsync(url);
                statusCode = (int)response.StatusCode;
                responseBody = await response.Content.ReadAsStringAsync();

                // Попытка форматировать JSON
                try
                {
                    var obj = JsonConvert.DeserializeObject(responseBody);
                    responseBody = JsonConvert.SerializeObject(obj, Formatting.Indented);
                }
                catch { }

                sw.Stop();
                LogEntry("GET", url, statusCode, sw.ElapsedMilliseconds, "", responseBody);
                return (responseBody, statusCode, sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                sw.Stop();
                LogEntry("GET", url, 0, sw.ElapsedMilliseconds, "", ex.Message);
                return ($"Ошибка: {ex.Message}", 0, sw.ElapsedMilliseconds);
            }
        }

        public async Task<(string response, int statusCode, long elapsedMs)> SendPostAsync(string url, string jsonBody)
        {
            var sw = Stopwatch.StartNew();
            int statusCode = 0;
            string responseBody = "";

            try
            {
                var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                var response = await _client.PostAsync(url, content);
                statusCode = (int)response.StatusCode;
                responseBody = await response.Content.ReadAsStringAsync();

                try
                {
                    var obj = JsonConvert.DeserializeObject(responseBody);
                    responseBody = JsonConvert.SerializeObject(obj, Formatting.Indented);
                }
                catch { }

                sw.Stop();
                LogEntry("POST", url, statusCode, sw.ElapsedMilliseconds, jsonBody, responseBody);
                return (responseBody, statusCode, sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                sw.Stop();
                LogEntry("POST", url, 0, sw.ElapsedMilliseconds, jsonBody, ex.Message);
                return ($"Ошибка: {ex.Message}", 0, sw.ElapsedMilliseconds);
            }
        }

        private void LogEntry(string method, string url, int statusCode, long ms, string reqBody, string resBody)
        {
            int id = System.Threading.Interlocked.Increment(ref _counter);
            var entry = new RequestLogEntry
            {
                Id = id,
                Timestamp = DateTime.Now,
                Method = method,
                Url = url,
                StatusCode = statusCode,
                ProcessingTimeMs = ms,
                RequestBody = reqBody,
                ResponseBody = resBody,
                Direction = "OUT"
            };
            lock (_logLock) _log.Add(entry);
            OnRequest?.Invoke(entry);
        }

        public IReadOnlyList<RequestLogEntry> GetLog()
        {
            lock (_logLock) return _log.ToArray();
        }
    }
}

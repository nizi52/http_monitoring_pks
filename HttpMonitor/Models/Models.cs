using System;

namespace HttpMonitor.Models
{
    /// <summary>Запись о HTTP-запросе для лога и таблицы</summary>
    public class RequestLogEntry
    {
        public int Id { get; set; }
        public DateTime Timestamp { get; set; }
        public string Method { get; set; } = "";
        public string Url { get; set; } = "";
        public int StatusCode { get; set; }
        public long ProcessingTimeMs { get; set; }
        public string RequestBody { get; set; } = "";
        public string ResponseBody { get; set; } = "";
        public string Headers { get; set; } = "";
        public string Direction { get; set; } = "IN"; // IN = входящий, OUT = исходящий

        public string MethodDisplay => Method;
        public string TimeDisplay => Timestamp.ToString("HH:mm:ss.fff");
        public string StatusDisplay => StatusCode > 0 ? StatusCode.ToString() : "-";
        public string ProcessingDisplay => ProcessingTimeMs > 0 ? $"{ProcessingTimeMs} мс" : "-";
    }

    /// <summary>Сохранённое сообщение из POST-запроса</summary>
    public class StoredMessage
    {
        public string Id { get; set; } = "";
        public string Message { get; set; } = "";
        public DateTime ReceivedAt { get; set; }
    }

    /// <summary>Статистика сервера</summary>
    public class ServerStats
    {
        public int TotalRequests { get; set; }
        public int GetRequests { get; set; }
        public int PostRequests { get; set; }
        public double AvgProcessingMs { get; set; }
        public DateTime StartTime { get; set; }
        public TimeSpan Uptime => DateTime.Now - StartTime;
        public string UptimeDisplay => $"{(int)Uptime.TotalHours:D2}:{Uptime.Minutes:D2}:{Uptime.Seconds:D2}";
    }

    /// <summary>Точка для графика нагрузки</summary>
    public class LoadPoint
    {
        public DateTime Time { get; set; }
        public int Count { get; set; }
        public string Label { get; set; } = "";
    }
}

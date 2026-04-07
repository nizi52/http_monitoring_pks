using System;
using System.Collections.Generic;
using System.Linq;
using HttpMonitor.Models;

namespace HttpMonitor.Services
{
    public class LoadMonitor
    {
        private readonly List<DateTime> _requestTimes = new();
        private readonly object _lock = new();

        public void Record(DateTime time)
        {
            lock (_lock) _requestTimes.Add(time);
        }

        /// <summary>Возвращает нагрузку по минутам за последний час</summary>
        public List<LoadPoint> GetByMinutes(int lastMinutes = 60)
        {
            lock (_lock)
            {
                var now = DateTime.Now;
                var from = now.AddMinutes(-lastMinutes);
                var points = new List<LoadPoint>();

                for (int i = lastMinutes - 1; i >= 0; i--)
                {
                    var minuteStart = now.AddMinutes(-i - 1);
                    var minuteEnd = now.AddMinutes(-i);
                    int count = _requestTimes.Count(t => t >= minuteStart && t < minuteEnd);
                    points.Add(new LoadPoint
                    {
                        Time = minuteEnd,
                        Count = count,
                        Label = minuteEnd.ToString("HH:mm")
                    });
                }
                return points;
            }
        }

        /// <summary>Возвращает нагрузку по часам за последние 24 часа</summary>
        public List<LoadPoint> GetByHours(int lastHours = 24)
        {
            lock (_lock)
            {
                var now = DateTime.Now;
                var points = new List<LoadPoint>();
                for (int i = lastHours - 1; i >= 0; i--)
                {
                    var hourStart = now.AddHours(-i - 1);
                    var hourEnd = now.AddHours(-i);
                    int count = _requestTimes.Count(t => t >= hourStart && t < hourEnd);
                    points.Add(new LoadPoint
                    {
                        Time = hourEnd,
                        Count = count,
                        Label = hourEnd.ToString("HH:00")
                    });
                }
                return points;
            }
        }
    }
}

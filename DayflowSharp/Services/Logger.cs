using System;
using System.Collections.Generic;
using System.Threading;

namespace DayflowSharp.Services
{
    public static class Logger
    {
        private static readonly List<string> _lines = new List<string>();
        private static readonly object _lock = new object();
        public static event Action<string>? LogAppended;
        public static int MaxLines { get; set; } = 2000;

        public static void Log(string level, string message)
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";
            lock (_lock)
            {
                _lines.Add(line);
                if (_lines.Count > MaxLines)
                {
                    _lines.RemoveRange(0, _lines.Count - MaxLines);
                }
            }
            // raise event outside lock
            try
            {
                LogAppended?.Invoke(line);
            }
            catch { }
        }

        public static void Info(string message) => Log("INFO", message);
        public static void Warn(string message) => Log("WARN", message);
        public static void Error(string message) => Log("ERROR", message);

        public static string[] GetAll()
        {
            lock (_lock)
            {
                return _lines.ToArray();
            }
        }

        public static void Clear()
        {
            lock (_lock)
            {
                _lines.Clear();
            }
        }
    }
}

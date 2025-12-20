using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;

namespace DayflowSharp.ViewModels
{
    public partial class LogsViewModel : ObservableObject, IDisposable
    {
        private readonly SynchronizationContext? _uiContext;
        private bool _disposed;

        public ObservableCollection<string> LogLines { get; } = new();

        public LogsViewModel()
        {
            _uiContext = SynchronizationContext.Current;

            foreach (var line in Logger.GetAll())
            {
                LogLines.Add(line);
            }

            Logger.LogAppended += OnLogAppended;
        }

        private void OnLogAppended(string line)
        {
            if (_disposed) return;

            if (_uiContext != null)
            {
                _uiContext.Post(_ => AppendLine(line), null);
            }
            else
            {
                AppendLine(line);
            }
        }

        private void AppendLine(string line)
        {
            LogLines.Add(line);

            while (LogLines.Count > Logger.MaxLines)
            {
                LogLines.RemoveAt(0);
            }
        }

        [RelayCommand]
        private void Clear()
        {
            Logger.Clear();
            LogLines.Clear();
        }

        [RelayCommand]
        private void Save()
        {
            try
            {
                var path = Path.Combine(Config.ConfigDir, $"logs_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
                File.WriteAllLines(path, Logger.GetAll());
                System.Windows.MessageBox.Show($"日志已保存到 {path}");
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("保存日志失败: " + ex.Message);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Logger.LogAppended -= OnLogAppended;
        }
    }
}

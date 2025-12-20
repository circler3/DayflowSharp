using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DayflowSharp.Services;
using System;
using System.Collections.ObjectModel;
using System.IO;

namespace DayflowSharp.Avalonia.Views;

public partial class LogsView : UserControl
{
    private readonly ObservableCollection<string> _logCollection = new ObservableCollection<string>();

    public LogsView()
    {
        InitializeComponent();
        LogList.ItemsSource = _logCollection;
    }

    protected override void OnAttachedToVisualTree(global::Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        try
        {
            _logCollection.Clear();
            foreach (var line in Logger.GetAll())
            {
                _logCollection.Add(line);
            }
        }
        catch
        {
            // ignore
        }

        Logger.LogAppended += OnLogAppended;
    }

    protected override void OnDetachedFromVisualTree(global::Avalonia.VisualTreeAttachmentEventArgs e)
    {
        Logger.LogAppended -= OnLogAppended;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnLogAppended(string line)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _logCollection.Add(line);
            while (_logCollection.Count > Logger.MaxLines)
            {
                _logCollection.RemoveAt(0);
            }

            if (_logCollection.Count > 0)
            {
                LogList.ScrollIntoView(_logCollection[_logCollection.Count - 1]);
            }
        });
    }

    private void ClearLogs_Click(object? sender, RoutedEventArgs e)
    {
        Logger.Clear();
        _logCollection.Clear();
    }

    private void SaveLogs_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var path = Path.Combine(Config.ConfigDir, $"logs_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            File.WriteAllLines(path, Logger.GetAll());
            Logger.Info($"日志已保存到 {path}");
        }
        catch (Exception ex)
        {
            Logger.Error("保存日志失败: " + ex.Message);
        }
    }
}

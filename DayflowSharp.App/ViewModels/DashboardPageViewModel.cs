using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;
using DayflowSharp.Services.Dashboard;

namespace DayflowSharp.ViewModels;

public partial class DashboardPageViewModel : ObservableObject
{
    public enum DashboardTimeRange
    {
        Day,
        Week,
        Month
    }

    public sealed class TimeRangeOption
    {
        public string Name { get; init; } = string.Empty;
        public DashboardTimeRange Value { get; init; }
    }

    private readonly StorageService _storage;
    private readonly DashboardStatsCalculator _calculator;

    public DashboardPageViewModel(StorageService storage)
    {
        _storage = storage;
        _calculator = new DashboardStatsCalculator();

        ProjectStats = new ObservableCollection<DashboardBarStat>();
        AppStats = new ObservableCollection<DashboardBarStat>();
        CategoryStats = new ObservableCollection<DashboardBarStat>();

        TimeRangeOptions = new List<TimeRangeOption>
        {
            new() { Name = "今日", Value = DashboardTimeRange.Day },
            new() { Name = "本周", Value = DashboardTimeRange.Week },
            new() { Name = "本月", Value = DashboardTimeRange.Month },
        };

        SelectedTimeRangeOption = TimeRangeOptions[0];
        Refresh();
    }

    public IReadOnlyList<TimeRangeOption> TimeRangeOptions { get; }

    [ObservableProperty]
    private TimeRangeOption selectedTimeRangeOption;

    partial void OnSelectedTimeRangeOptionChanged(TimeRangeOption value)
    {
        Refresh();
    }

    [ObservableProperty]
    private string totalDurationText = "0分钟";

    [ObservableProperty]
    private string topProjectText = "无";

    [ObservableProperty]
    private string avgProductivityText = "-";

    [ObservableProperty]
    private string timeRangeText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<double> trendValues = Array.Empty<double>();

    [ObservableProperty]
    private IReadOnlyList<string> trendLabels = Array.Empty<string>();

    [ObservableProperty]
    private string trendUnitText = string.Empty;

    public ObservableCollection<DashboardBarStat> ProjectStats { get; }
    public ObservableCollection<DashboardBarStat> AppStats { get; }
    public ObservableCollection<DashboardBarStat> CategoryStats { get; }

    [RelayCommand]
    private void Refresh()
    {
        var (start, end) = GetRange(DateTime.Today, SelectedTimeRangeOption.Value);
        TimeRangeText = SelectedTimeRangeOption.Value == DashboardTimeRange.Day
            ? start.ToString("yyyy年MM月dd日")
            : $"{start:yyyy/MM/dd} - {end.AddDays(-1):yyyy/MM/dd}";

        var activities = _storage.GetActivities(start, end).ToList();
        var stats = _calculator.Calculate(
            activities,
            start,
            end,
            hourlyTrendForSingleDay: SelectedTimeRangeOption.Value == DashboardTimeRange.Day);

        TotalDurationText = FormatDuration(stats.TotalMinutes);
        TopProjectText = stats.TopProjectName;
        AvgProductivityText = stats.HasAverageProductivityScore ? $"{stats.AverageProductivityScore:F1}" : "-";

        ProjectStats.ReplaceAll(stats.ProjectStats);
        AppStats.ReplaceAll(stats.AppStats);
        CategoryStats.ReplaceAll(stats.CategoryStats);

        TrendValues = stats.Trend.Values;
        TrendLabels = stats.Trend.Labels;
        TrendUnitText = stats.Trend.Unit == DashboardTrendUnit.Minutes ? "分钟" : "小时";
    }

    private static (DateTime Start, DateTime EndExclusive) GetRange(DateTime today, DashboardTimeRange range)
    {
        return range switch
        {
            DashboardTimeRange.Week =>
                (today.AddDays(-(7 + (today.DayOfWeek - DayOfWeek.Monday)) % 7),
                    today.AddDays(-(7 + (today.DayOfWeek - DayOfWeek.Monday)) % 7).AddDays(7)),
            DashboardTimeRange.Month =>
                (new DateTime(today.Year, today.Month, 1), new DateTime(today.Year, today.Month, 1).AddMonths(1)),
            _ => (today, today.AddDays(1))
        };
    }

    private static string FormatDuration(double minutes)
    {
        if (minutes < 60)
        {
            return $"{minutes:0}分钟";
        }

        return $"{minutes / 60.0:0.0}小时";
    }
}

internal static class ObservableCollectionExtensions
{
    public static void ReplaceAll<T>(this ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var item in source)
        {
            target.Add(item);
        }
    }
}

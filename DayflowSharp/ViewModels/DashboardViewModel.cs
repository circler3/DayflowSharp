using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;
using DayflowSharp.Services.Dashboard;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace DayflowSharp.ViewModels
{
    public class ChartDataPoint
    {
        public string Label { get; set; } = string.Empty;
        public double Value { get; set; }
    }

    public class CategoryStat
    {
        public string Name { get; set; } = string.Empty;
        public double Hours { get; set; }
        public string Color { get; set; } = "#CCCCCC";
        public double Percentage { get; set; }
        public double BarWidth { get; set; } // For simple bar chart binding
    }

    public enum DashboardTimeRange
    {
        Day,
        Week,
        Month
    }

    public class TimeRangeOption
    {
        public string Name { get; set; } = string.Empty;
        public DashboardTimeRange Value { get; set; }
    }

    public partial class DashboardViewModel : ObservableObject
    {
        private readonly StorageService _storage;
        private readonly DashboardStatsCalculator _calculator = new();

        public DashboardViewModel(StorageService storage)
        {
            _storage = storage;
            CategoryStats = new ObservableCollection<CategoryStat>();
            ProjectStats = new ObservableCollection<CategoryStat>();
            AppStats = new ObservableCollection<CategoryStat>();

            TrendSeries = Array.Empty<ISeries>();
            TrendXAxes = Array.Empty<Axis>();
            TrendYAxes = Array.Empty<Axis>();
            
            Refresh();
        }

        public List<TimeRangeOption> TimeRangeOptions { get; } = new List<TimeRangeOption>
        {
            new TimeRangeOption { Name = "今日", Value = DashboardTimeRange.Day },
            new TimeRangeOption { Name = "本周", Value = DashboardTimeRange.Week },
            new TimeRangeOption { Name = "本月", Value = DashboardTimeRange.Month }
        };

        [ObservableProperty]
        private DashboardTimeRange _selectedTimeRange = DashboardTimeRange.Day;

        partial void OnSelectedTimeRangeChanged(DashboardTimeRange value)
        {
            Refresh();
        }

        [ObservableProperty]
        private string _totalDurationText = "0分钟";

        [ObservableProperty]
        private string _topProjectText = "无";

        [ObservableProperty]
        private string _avgProductivityText = "-";

        [ObservableProperty]
        private string _timeRangeText = "";

        [ObservableProperty]
        private ISeries[] trendSeries;

        [ObservableProperty]
        private Axis[] trendXAxes;

        [ObservableProperty]
        private Axis[] trendYAxes;

        [ObservableProperty]
        private double _trendMaxY = 10;

        public ObservableCollection<CategoryStat> CategoryStats { get; }
        public ObservableCollection<CategoryStat> ProjectStats { get; }
        public ObservableCollection<CategoryStat> AppStats { get; }

        [RelayCommand]
        private void Refresh()
        {
            var today = DateTime.Today;
            DateTime start, end;

            switch (SelectedTimeRange)
            {
                case DashboardTimeRange.Week:
                    int diff = (7 + (today.DayOfWeek - DayOfWeek.Monday)) % 7;
                    start = today.AddDays(-diff);
                    end = start.AddDays(7);
                    break;
                case DashboardTimeRange.Month:
                    start = new DateTime(today.Year, today.Month, 1);
                    end = start.AddMonths(1);
                    break;
                case DashboardTimeRange.Day:
                default:
                    start = today;
                    end = today.AddDays(1);
                    break;
            }

            if (SelectedTimeRange == DashboardTimeRange.Day)
            {
                TimeRangeText = start.ToString("yyyy年MM月dd日");
            }
            else
            {
                // end is exclusive, so display end-1 day
                TimeRangeText = $"{start:yyyy/MM/dd} - {end.AddDays(-1):yyyy/MM/dd}";
            }
            
            var activities = _storage.GetActivities(start, end).ToList();
            var hourlyTrend = SelectedTimeRange == DashboardTimeRange.Day;
            var stats = _calculator.Calculate(activities, start, end, hourlyTrend);

            TotalDurationText = FormatDuration(stats.TotalMinutes);
            AvgProductivityText = stats.HasAverageProductivityScore ? $"{stats.AverageProductivityScore:F1}" : "-";
            TopProjectText = string.IsNullOrWhiteSpace(stats.TopProjectName) ? "无" : stats.TopProjectName;

            ProjectStats.Clear();
            foreach (var p in stats.ProjectStats)
            {
                ProjectStats.Add(new CategoryStat
                {
                    Name = p.Name,
                    Hours = p.Hours,
                    Percentage = p.Percentage,
                    BarWidth = p.BarWidth,
                    Color = p.Color
                });
            }

            AppStats.Clear();
            foreach (var a in stats.AppStats)
            {
                AppStats.Add(new CategoryStat
                {
                    Name = a.Name,
                    Hours = a.Hours,
                    Percentage = a.Percentage,
                    BarWidth = a.BarWidth,
                    Color = a.Color
                });
            }

            CategoryStats.Clear();
            foreach (var c in stats.CategoryStats)
            {
                CategoryStats.Add(new CategoryStat
                {
                    Name = c.Name,
                    Hours = c.Hours,
                    Percentage = c.Percentage,
                    BarWidth = c.BarWidth,
                    Color = c.Color
                });
            }

            var values = stats.Trend.Values;
            var labels = stats.Trend.Labels;

            var stroke = new SolidColorPaint(new SKColor(33, 150, 243)) { StrokeThickness = 3 };
            var fill = new SolidColorPaint(new SKColor(33, 150, 243, 50));

            TrendSeries = new ISeries[]
            {
                new LineSeries<double>
                {
                    Values = values.ToArray(),
                    GeometrySize = 6,
                    LineSmoothness = 0.5,
                    Stroke = stroke,
                    Fill = fill,
                    GeometryStroke = stroke,
                    GeometryFill = new SolidColorPaint(new SKColor(255, 255, 255))
                }
            };

            TrendXAxes = new Axis[]
            {
                new Axis
                {
                    Labels = labels.ToArray(),
                    SeparatorsPaint = new SolidColorPaint(SKColors.Transparent),
                    LabelsPaint = new SolidColorPaint(SKColors.Gray),
                    TextSize = 11
                }
            };

            Func<double, string> labeler = stats.Trend.Unit == DashboardTrendUnit.Minutes
                ? v => v.ToString("F0")
                : v => v.ToString("F1");

            TrendYAxes = new Axis[]
            {
                new Axis
                {
                    MinLimit = 0,
                    Labeler = labeler,
                    SeparatorsPaint = new SolidColorPaint(new SKColor(240, 240, 240)),
                    LabelsPaint = new SolidColorPaint(SKColors.Gray),
                    TextSize = 11
                }
            };
        }

        private string FormatDuration(double minutes)
        {
            if (minutes < 60) return $"{minutes:0}分钟";
            return $"{minutes/60.0:0.0}小时";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using DayflowSharp.Services;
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

        private readonly IMessenger? _messenger;

        public DashboardViewModel(StorageService storage, IMessenger messenger)
        {
            _storage = storage;
            _messenger = messenger;
            CategoryStats = new ObservableCollection<CategoryStat>();
            ProjectStats = new ObservableCollection<CategoryStat>();
            AppStats = new ObservableCollection<CategoryStat>();
            
            TrendSeries = new ObservableCollection<ISeries>();
            YFormatter = value => value.ToString("F1");

            TrendXAxes = new[]
            {
                new Axis
                {
                    Labels = TrendLabels,
                }
            };

            TrendYAxes = new[]
            {
                new Axis
                {
                    MinLimit = 0,
                    Labeler = YFormatter,
                }
            };

            _messenger.Register<DashboardRefreshMessage>(this, (_, __) => Refresh());
            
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

        public ObservableCollection<ISeries> TrendSeries { get; }
        public string[] TrendLabels { get; set; } = Array.Empty<string>();
        public Func<double, string> YFormatter { get; set; }

        public Axis[] TrendXAxes { get; private set; }
        public Axis[] TrendYAxes { get; private set; }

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
            
            // 1. Stats for Range
            var activities = _storage.GetActivities(start, end).ToList();
            double totalMinutes = activities.Sum(a => (a.End - a.Start).TotalMinutes);
            
            TotalDurationText = FormatDuration(totalMinutes);
            
            // Avg Productivity
            double totalScore = 0;
            double scoredDuration = 0;
            foreach(var a in activities)
            {
                if (a.ProductivityScore > 0)
                {
                    var dur = (a.End - a.Start).TotalMinutes;
                    totalScore += a.ProductivityScore * dur;
                    scoredDuration += dur;
                }
            }
            double avgScore = scoredDuration > 0 ? totalScore / scoredDuration : 0;
            AvgProductivityText = avgScore > 0 ? $"{avgScore:F1}" : "-";

            // 2. Project Stats
            var projectGroups = activities
                .GroupBy(a => string.IsNullOrWhiteSpace(a.ProjectName) ? "未归类" : a.ProjectName)
                .Select(g => new { Name = g.Key, Minutes = g.Sum(a => (a.End - a.Start).TotalMinutes) })
                .OrderByDescending(x => x.Minutes)
                .ToList();

            TopProjectText = projectGroups.FirstOrDefault()?.Name ?? "无";

            ProjectStats.Clear();
            double maxProjMinutes = projectGroups.FirstOrDefault()?.Minutes ?? 1;
            if (maxProjMinutes == 0) maxProjMinutes = 1;

            foreach (var p in projectGroups.Take(5))
            {
                ProjectStats.Add(new CategoryStat
                {
                    Name = p.Name,
                    Hours = p.Minutes / 60.0,
                    Percentage = totalMinutes > 0 ? (p.Minutes / totalMinutes) : 0,
                    BarWidth = (p.Minutes / maxProjMinutes) * 200,
                    Color = "#3498DB"
                });
            }

            // 3. App Stats
            var appUsage = new Dictionary<string, double>();
            foreach(var a in activities)
            {
                var dur = (a.End - a.Start).TotalMinutes;
                if (!string.IsNullOrEmpty(a.AppNames))
                {
                    try
                    {
                        // Try parse as JSON array
                        string[]? apps = null;
                        if (a.AppNames.Trim().StartsWith("["))
                        {
                            apps = System.Text.Json.JsonSerializer.Deserialize<string[]>(a.AppNames);
                        }
                        else
                        {
                            apps = a.AppNames.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        }

                        if (apps != null && apps.Any())
                        {
                            double splitDur = dur / apps.Length;
                            foreach(var app in apps)
                            {
                                var cleanName = app.Trim();
                                if (!appUsage.ContainsKey(cleanName)) appUsage[cleanName] = 0;
                                appUsage[cleanName] += splitDur;
                            }
                        }
                    }
                    catch {}
                }
            }

            var appGroups = appUsage.Select(x => new { Name = x.Key, Minutes = x.Value })
                .OrderByDescending(x => x.Minutes)
                .ToList();

            AppStats.Clear();
            double maxAppMinutes = appGroups.FirstOrDefault()?.Minutes ?? 1;
            if (maxAppMinutes == 0) maxAppMinutes = 1;

            foreach (var c in appGroups.Take(5))
            {
                AppStats.Add(new CategoryStat
                {
                    Name = c.Name,
                    Hours = c.Minutes / 60.0,
                    Percentage = totalMinutes > 0 ? (c.Minutes / totalMinutes) : 0,
                    BarWidth = (c.Minutes / maxAppMinutes) * 200,
                    Color = "#9B59B6"
                });
            }

            // 4. Category Stats
            CategoryStats.Clear();
            var catGroups = activities
                .GroupBy(a => !string.IsNullOrEmpty(a.CategoryName) ? a.CategoryName : "未分类")
                .Select(g => new 
                { 
                    Name = g.Key, 
                    Minutes = g.Sum(a => (a.End - a.Start).TotalMinutes),
                    Color = g.FirstOrDefault()?.CategoryColor 
                })
                .OrderByDescending(x => x.Minutes)
                .ToList();

            double maxCatMinutes = catGroups.FirstOrDefault()?.Minutes ?? 1;
            if (maxCatMinutes == 0) maxCatMinutes = 1;

            foreach (var g in catGroups)
            {
                var hours = g.Minutes / 60.0;
                var color = !string.IsNullOrEmpty(g.Color) ? g.Color : "#95A5A6";
                CategoryStats.Add(new CategoryStat
                {
                    Name = g.Name,
                    Hours = hours,
                    Color = color,
                    Percentage = totalMinutes > 0 ? (g.Minutes / totalMinutes) : 0,
                    BarWidth = (g.Minutes / maxCatMinutes) * 200
                });
            }

            // 5. Trend Chart
            var trendValues = new ObservableCollection<double>();
            var labels = new List<string>();
            double maxVal = 0;

            if (SelectedTimeRange == DashboardTimeRange.Day)
            {
                // Hourly trend
                for (int i = 0; i < 24; i++)
                {
                    var hourStart = start.AddHours(i);
                    var hourEnd = hourStart.AddHours(1);
                    
                    double hourMinutes = activities
                        .Where(a => a.Start < hourEnd && a.End > hourStart)
                        .Sum(a => {
                            var s = a.Start > hourStart ? a.Start : hourStart;
                            var e = a.End < hourEnd ? a.End : hourEnd;
                            return (e - s).TotalMinutes;
                        });
                    
                    double val = hourMinutes; // Minutes
                    if (val > maxVal) maxVal = val;
                    trendValues.Add(val);
                    labels.Add($"{i}");
                }
            }
            else
            {
                // Daily trend
                int days = (end - start).Days;
                for (int i = 0; i < days; i++)
                {
                    var date = start.AddDays(i);
                    var dayEnd = date.AddDays(1);
                    double dayMinutes = activities
                        .Where(a => a.Start >= date && a.Start < dayEnd)
                        .Sum(a => (a.End - a.Start).TotalMinutes);
                    
                    double val = dayMinutes / 60.0; // Hours
                    if (val > maxVal) maxVal = val;
                    trendValues.Add(val);
                    labels.Add(date.ToString("MM/dd"));
                }
            }

            TrendSeries.Clear();
            var strokePaint = new SolidColorPaint(new SKColor(33, 150, 243)) { StrokeThickness = 2 };
            var fillPaint = new SolidColorPaint(new SKColor(33, 150, 243, 50));
            var geometryPaint = new SolidColorPaint(new SKColor(33, 150, 243));

            TrendSeries.Add(new LineSeries<double>
            {
                Name = SelectedTimeRange == DashboardTimeRange.Day ? "分钟" : "小时",
                Values = trendValues,
                LineSmoothness = 0.5,
                Stroke = strokePaint,
                Fill = fillPaint,
                GeometrySize = 6,
                GeometryFill = geometryPaint,
                GeometryStroke = geometryPaint,
            });

            TrendLabels = labels.ToArray();
            OnPropertyChanged(nameof(TrendLabels)); // Notify UI to update labels

            TrendXAxes = new[]
            {
                new Axis
                {
                    Labels = TrendLabels,
                }
            };
            OnPropertyChanged(nameof(TrendXAxes));

            TrendYAxes = new[]
            {
                new Axis
                {
                    MinLimit = 0,
                    Labeler = YFormatter,
                }
            };
            OnPropertyChanged(nameof(TrendYAxes));
        }

        private string FormatDuration(double minutes)
        {
            if (minutes < 60) return $"{minutes:0}分钟";
            return $"{minutes/60.0:0.0}小时";
        }
    }
}

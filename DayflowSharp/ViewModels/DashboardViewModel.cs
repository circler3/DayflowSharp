using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;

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

    public partial class DashboardViewModel : ObservableObject
    {
        private readonly StorageService _storage;

        public DashboardViewModel(StorageService storage)
        {
            _storage = storage;
            WeeklyTrend = new ObservableCollection<ChartDataPoint>();
            CategoryStats = new ObservableCollection<CategoryStat>();
            Refresh();
        }

        [ObservableProperty]
        private string _totalDurationText = "0分钟";

        [ObservableProperty]
        private string _workDurationText = "0分钟";

        [ObservableProperty]
        private string _focusScoreText = "0%";

        [ObservableProperty]
        private PointCollection _trendPoints = new PointCollection();

        [ObservableProperty]
        private PointCollection _trendFillPoints = new PointCollection();

        public ObservableCollection<ChartDataPoint> WeeklyTrend { get; }
        public ObservableCollection<CategoryStat> CategoryStats { get; }

        [RelayCommand]
        private void Refresh()
        {
            var today = DateTime.Today;
            
            // 1. Today's Stats
            var activities = _storage.GetActivitiesForDate(today).ToList();
            double totalMinutes = activities.Sum(a => (a.End - a.Start).TotalMinutes);
            
            // Assume "Work", "Coding", "Meeting" are productive/work categories
            var workKeywords = new[] { "work", "coding", "meeting", "工作", "开发", "会议" };
            double workMinutes = activities
                .Where(a => !string.IsNullOrEmpty(a.CategoryName) && workKeywords.Any(k => a.CategoryName.ToLower().Contains(k)))
                .Sum(a => (a.End - a.Start).TotalMinutes);

            TotalDurationText = FormatDuration(totalMinutes);
            WorkDurationText = FormatDuration(workMinutes);
            
            double focusScore = totalMinutes > 0 ? (workMinutes / totalMinutes * 100) : 0;
            FocusScoreText = $"{focusScore:0}%";

            // 2. Weekly Trend (Last 7 days)
            WeeklyTrend.Clear();
            var trendData = new List<ChartDataPoint>();
            double maxVal = 0;
            for (int i = 6; i >= 0; i--)
            {
                var date = today.AddDays(-i);
                var dayActs = _storage.GetActivitiesForDate(date);
                double dayHours = dayActs.Sum(a => (a.End - a.Start).TotalMinutes) / 60.0;
                if (dayHours > maxVal) maxVal = dayHours;
                trendData.Add(new ChartDataPoint { Label = date.ToString("MM/dd"), Value = dayHours });
            }
            
            foreach(var p in trendData) WeeklyTrend.Add(p);

            // Calculate Points for Viewbox (0,0 to 100,100)
            // X goes from 0 to 100
            // Y goes from 100 (0 value) to 0 (max value)
            if (maxVal == 0) maxVal = 1;
            
            var points = new PointCollection();
            var fillPoints = new PointCollection();
            
            fillPoints.Add(new System.Windows.Point(0, 100)); // Bottom-left

            for (int i = 0; i < trendData.Count; i++)
            {
                double x = (i / (double)(trendData.Count - 1)) * 100;
                double y = 100 - ((trendData[i].Value / maxVal) * 100);
                points.Add(new System.Windows.Point(x, y));
                fillPoints.Add(new System.Windows.Point(x, y));
            }
            
            fillPoints.Add(new System.Windows.Point(100, 100)); // Bottom-right

            TrendPoints = points;
            TrendFillPoints = fillPoints;

            // 3. Category Stats
            CategoryStats.Clear();
            var groups = activities
                .GroupBy(a => !string.IsNullOrEmpty(a.CategoryName) ? a.CategoryName : "未分类")
                .Select(g => new 
                { 
                    Name = g.Key, 
                    Minutes = g.Sum(a => (a.End - a.Start).TotalMinutes),
                    Color = g.FirstOrDefault()?.CategoryColor 
                })
                .OrderByDescending(x => x.Minutes)
                .ToList();

            double maxCatMinutes = groups.FirstOrDefault()?.Minutes ?? 1;
            if (maxCatMinutes == 0) maxCatMinutes = 1;

            foreach (var g in groups)
            {
                var hours = g.Minutes / 60.0;
                var color = !string.IsNullOrEmpty(g.Color) ? g.Color : "#95A5A6";
                CategoryStats.Add(new CategoryStat
                {
                    Name = g.Name,
                    Hours = hours,
                    Color = color,
                    Percentage = totalMinutes > 0 ? (g.Minutes / totalMinutes) : 0,
                    BarWidth = (g.Minutes / maxCatMinutes) * 200 // Max width 200
                });
            }
        }

        private string FormatDuration(double minutes)
        {
            if (minutes < 60) return $"{minutes:0}分钟";
            return $"{minutes/60.0:0.0}小时";
        }
    }
}

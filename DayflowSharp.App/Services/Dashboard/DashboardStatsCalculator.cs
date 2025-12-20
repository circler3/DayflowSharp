using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using DayflowSharp.Models;

namespace DayflowSharp.Services.Dashboard;

public sealed class DashboardStatsCalculator
{
    public DashboardStats Calculate(IEnumerable<TimelineActivity> activities, DateTime startInclusive, DateTime endExclusive, bool hourlyTrendForSingleDay)
    {
        var activityList = activities.ToList();

        double totalMinutes = activityList.Sum(a => (a.End - a.Start).TotalMinutes);

        // Average productivity (weighted by duration)
        double totalScore = 0;
        double scoredMinutes = 0;
        foreach (var activity in activityList)
        {
            if (activity.ProductivityScore > 0)
            {
                var minutes = (activity.End - activity.Start).TotalMinutes;
                totalScore += activity.ProductivityScore * minutes;
                scoredMinutes += minutes;
            }
        }

        var hasAvg = scoredMinutes > 0;
        var avgScore = hasAvg ? totalScore / scoredMinutes : 0;

        // Project stats
        var projectGroups = activityList
            .GroupBy(a => string.IsNullOrWhiteSpace(a.ProjectName) ? "未归类" : a.ProjectName)
            .Select(g => (Name: g.Key, Minutes: g.Sum(a => (a.End - a.Start).TotalMinutes)))
            .OrderByDescending(x => x.Minutes)
            .ToList();

        var topProject = projectGroups.FirstOrDefault().Name ?? "无";

        var projectStats = BuildTopBarStats(projectGroups, totalMinutes, "#3498DB");

        // App stats (split duration across app names)
        var appUsage = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var activity in activityList)
        {
            var durMinutes = (activity.End - activity.Start).TotalMinutes;
            if (string.IsNullOrWhiteSpace(activity.AppNames))
            {
                continue;
            }

            try
            {
                string[]? apps;
                var trimmed = activity.AppNames.Trim();
                if (trimmed.StartsWith("["))
                {
                    apps = JsonSerializer.Deserialize<string[]>(trimmed);
                }
                else
                {
                    apps = trimmed.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                }

                if (apps == null || apps.Length == 0)
                {
                    continue;
                }

                var splitDur = durMinutes / apps.Length;
                foreach (var app in apps)
                {
                    var name = app.Trim();
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    if (!appUsage.TryGetValue(name, out var existing))
                    {
                        existing = 0;
                    }

                    appUsage[name] = existing + splitDur;
                }
            }
            catch
            {
                // ignore parse errors
            }
        }

        var appGroups = appUsage
            .Select(x => (Name: x.Key, Minutes: x.Value))
            .OrderByDescending(x => x.Minutes)
            .ToList();

        var appStats = BuildTopBarStats(appGroups, totalMinutes, "#9B59B6");

        // Category stats
        var catGroups = activityList
            .GroupBy(a => !string.IsNullOrWhiteSpace(a.CategoryName) ? a.CategoryName : "未分类")
            .Select(g => new
            {
                Name = g.Key,
                Minutes = g.Sum(a => (a.End - a.Start).TotalMinutes),
                Color = g.FirstOrDefault()?.CategoryColor
            })
            .OrderByDescending(x => x.Minutes)
            .ToList();

        var maxCatMinutes = catGroups.FirstOrDefault()?.Minutes ?? 1;
        if (maxCatMinutes <= 0)
        {
            maxCatMinutes = 1;
        }

        var categoryStats = catGroups
            .Select(g => new DashboardBarStat(
                g.Name,
                g.Minutes / 60.0,
                totalMinutes > 0 ? (g.Minutes / totalMinutes) : 0,
                (g.Minutes / maxCatMinutes) * 200,
                string.IsNullOrWhiteSpace(g.Color) ? "#95A5A6" : g.Color))
            .ToList();

        // Trend
        var trend = hourlyTrendForSingleDay
            ? BuildHourlyTrend(activityList, startInclusive)
            : BuildDailyTrend(activityList, startInclusive, endExclusive);

        return new DashboardStats(
            TotalMinutes: totalMinutes,
            AverageProductivityScore: avgScore,
            HasAverageProductivityScore: hasAvg,
            TopProjectName: topProject,
            ProjectStats: projectStats,
            AppStats: appStats,
            CategoryStats: categoryStats,
            Trend: trend);
    }

    private static IReadOnlyList<DashboardBarStat> BuildTopBarStats(IReadOnlyList<(string Name, double Minutes)> groups, double totalMinutes, string color)
    {
        double maxMinutes = groups.FirstOrDefault().Minutes;
        if (maxMinutes <= 0)
        {
            maxMinutes = 1;
        }

        return groups
            .Take(5)
            .Select(g => new DashboardBarStat(
                g.Name,
                g.Minutes / 60.0,
                totalMinutes > 0 ? (g.Minutes / totalMinutes) : 0,
                (g.Minutes / maxMinutes) * 200,
                color))
            .ToList();
    }

    private static DashboardTrend BuildHourlyTrend(List<TimelineActivity> activities, DateTime dayStart)
    {
        var values = new List<double>(capacity: 24);
        var labels = new List<string>(capacity: 24);
        double maxVal = 0;

        for (var hour = 0; hour < 24; hour++)
        {
            var hourStart = dayStart.AddHours(hour);
            var hourEnd = hourStart.AddHours(1);

            var hourMinutes = activities
                .Where(a => a.Start < hourEnd && a.End > hourStart)
                .Sum(a =>
                {
                    var s = a.Start > hourStart ? a.Start : hourStart;
                    var e = a.End < hourEnd ? a.End : hourEnd;
                    return (e - s).TotalMinutes;
                });

            if (hourMinutes > maxVal)
            {
                maxVal = hourMinutes;
            }

            values.Add(hourMinutes);
            labels.Add(hour.ToString());
        }

        return new DashboardTrend(values, labels, DashboardTrendUnit.Minutes, maxVal);
    }

    private static DashboardTrend BuildDailyTrend(List<TimelineActivity> activities, DateTime startInclusive, DateTime endExclusive)
    {
        var values = new List<double>();
        var labels = new List<string>();
        double maxVal = 0;

        var days = (endExclusive - startInclusive).Days;
        for (var i = 0; i < days; i++)
        {
            var day = startInclusive.AddDays(i);
            var next = day.AddDays(1);

            var dayMinutes = activities
                .Where(a => a.Start >= day && a.Start < next)
                .Sum(a => (a.End - a.Start).TotalMinutes);

            var hours = dayMinutes / 60.0;
            if (hours > maxVal)
            {
                maxVal = hours;
            }

            values.Add(hours);
            labels.Add(day.ToString("MM/dd"));
        }

        return new DashboardTrend(values, labels, DashboardTrendUnit.Hours, maxVal);
    }
}

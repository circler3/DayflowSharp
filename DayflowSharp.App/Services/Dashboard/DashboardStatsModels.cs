using System;
using System.Collections.Generic;

namespace DayflowSharp.Services.Dashboard;

public sealed record DashboardBarStat(
    string Name,
    double Hours,
    double Percentage,
    double BarWidth,
    string Color);

public enum DashboardTrendUnit
{
    Minutes,
    Hours
}

public sealed record DashboardTrend(
    IReadOnlyList<double> Values,
    IReadOnlyList<string> Labels,
    DashboardTrendUnit Unit,
    double MaxValue);

public sealed record DashboardStats(
    double TotalMinutes,
    double AverageProductivityScore,
    bool HasAverageProductivityScore,
    string TopProjectName,
    IReadOnlyList<DashboardBarStat> ProjectStats,
    IReadOnlyList<DashboardBarStat> AppStats,
    IReadOnlyList<DashboardBarStat> CategoryStats,
    DashboardTrend Trend);

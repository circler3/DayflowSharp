using System;
using System.Globalization;
using System.Text.Json;
using Avalonia.Data.Converters;
using DayflowSharp.Models;

namespace DayflowSharp.Avalonia.Converters;

public sealed class ActivityTitleConverter : IValueConverter
{
    public static ActivityTitleConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not TimelineActivity activity)
        {
            return string.Empty;
        }

        // 1) Try to extract from Summary if it looks like JSON
        if (!string.IsNullOrWhiteSpace(activity.Summary))
        {
            var trimmed = activity.Summary.Trim();
            if ((trimmed.StartsWith("{") && trimmed.EndsWith("}")) ||
                (trimmed.StartsWith("```json", StringComparison.OrdinalIgnoreCase) && trimmed.Contains("{")))
            {
                try
                {
                    var json = trimmed;
                    if (json.StartsWith("```json", StringComparison.OrdinalIgnoreCase))
                    {
                        var start = json.IndexOf("{", StringComparison.Ordinal);
                        var end = json.LastIndexOf("}", StringComparison.Ordinal);
                        if (start >= 0 && end > start)
                        {
                            json = json.Substring(start, end - start + 1);
                        }
                    }

                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("title", out var titleProp))
                    {
                        var t = titleProp.GetString();
                        if (!string.IsNullOrWhiteSpace(t))
                        {
                            return t;
                        }
                    }
                }
                catch
                {
                    // ignore parse errors
                }
            }
        }

        // 2) Fallback to existing Title
        if (!string.IsNullOrWhiteSpace(activity.Title))
        {
            return activity.Title;
        }

        return "未命名活动";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class ActivitySummaryConverter : IValueConverter
{
    public static ActivitySummaryConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not TimelineActivity activity)
        {
            return string.Empty;
        }

        var summary = activity.Summary;
        if (string.IsNullOrWhiteSpace(summary))
        {
            return string.Empty;
        }

        var trimmed = summary.Trim();
        if ((trimmed.StartsWith("{") && trimmed.EndsWith("}")) ||
            (trimmed.StartsWith("```json", StringComparison.OrdinalIgnoreCase) && trimmed.Contains("{")))
        {
            try
            {
                var json = trimmed;
                if (json.StartsWith("```json", StringComparison.OrdinalIgnoreCase))
                {
                    var start = json.IndexOf("{", StringComparison.Ordinal);
                    var end = json.LastIndexOf("}", StringComparison.Ordinal);
                    if (start >= 0 && end > start)
                    {
                        json = json.Substring(start, end - start + 1);
                    }
                }

                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("summary", out var summaryProp))
                {
                    return summaryProp.GetString() ?? summary;
                }
            }
            catch
            {
                // If parsing fails, return original text.
            }
        }

        return summary;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

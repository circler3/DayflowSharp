using System;
using System.Globalization;
using System.Text.Json;
using System.Windows.Data;
using DayflowSharp.Models;

namespace DayflowSharp.Converters
{
    public class ActivityTitleConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is TimelineActivity activity)
            {
                // 1. Try to extract from Summary if it looks like JSON
                if (!string.IsNullOrWhiteSpace(activity.Summary))
                {
                    var trimmed = activity.Summary.Trim();
                    if ((trimmed.StartsWith("{") && trimmed.EndsWith("}")) || 
                        (trimmed.StartsWith("```json") && trimmed.Contains("{")))
                    {
                        try
                        {
                            var json = trimmed;
                            if (json.StartsWith("```json"))
                            {
                                int start = json.IndexOf("{");
                                int end = json.LastIndexOf("}");
                                if (start >= 0 && end > start)
                                {
                                    json = json.Substring(start, end - start + 1);
                                }
                            }

                            using var doc = JsonDocument.Parse(json);
                            if (doc.RootElement.TryGetProperty("title", out var titleProp))
                            {
                                var t = titleProp.GetString();
                                if (!string.IsNullOrWhiteSpace(t)) return t;
                            }
                        }
                        catch { }
                    }
                }

                // 2. Fallback to existing Title
                if (!string.IsNullOrWhiteSpace(activity.Title))
                {
                    return activity.Title;
                }
                
                return "未命名活动";
            }
            return string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class ActivitySummaryConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is TimelineActivity activity)
            {
                var summary = activity.Summary;
                if (string.IsNullOrWhiteSpace(summary)) return string.Empty;

                var trimmed = summary.Trim();
                // Check if it looks like JSON
                if ((trimmed.StartsWith("{") && trimmed.EndsWith("}")) || 
                    (trimmed.StartsWith("```json") && trimmed.Contains("{")))
                {
                    try
                    {
                        var json = trimmed;
                        if (json.StartsWith("```json")) // Handle markdown code blocks
                        {
                            int start = json.IndexOf("{");
                            int end = json.LastIndexOf("}");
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
                        // If parsing fails, return original text (it might just be text that looks like JSON)
                    }
                }

                return summary;
            }
            return string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}

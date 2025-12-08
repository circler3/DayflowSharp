using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;
using DayflowSharp.Models;
using System.Linq;
using DayflowSharp.Services.AI;

namespace DayflowSharp.ViewModels
{
    public partial class JournalViewModel : ObservableObject
    {
        private readonly StorageService _storage;

        public JournalViewModel(StorageService storage)
        {
            _storage = storage;
            Chunks = new ObservableCollection<TimelineActivity>();
            SelectedDate = DateTime.Today;
            LoadForDateCommand.Execute(SelectedDate);
        }

        [ObservableProperty]
        private ObservableCollection<TimelineActivity> chunks;

        [ObservableProperty]
        private string _summary = string.Empty;

        [ObservableProperty]
        private DateTime selectedDate;

        partial void OnSelectedDateChanged(DateTime value)
        {
            // execute load command when SelectedDate changes
            LoadForDateCommand.Execute(value);
        }

        [RelayCommand]
        private void LoadForDate(DateTime date)
        {
            Chunks.Clear();
            foreach (var c in _storage.GetChunksForDate(date))
            {
                Chunks.Add(new TimelineActivity { Path = c.path, Start = c.start, End = c.end });
            }
            Summary = $"{date:yyyy-MM-dd} 共 {Chunks.Count} 个片段。";
        }

        [RelayCommand]
        private async System.Threading.Tasks.Task GenerateSummaryAsync()
        {
            var date = SelectedDate;
            var chunks = _storage.GetChunksForDate(date).ToList(); // list of (string path, DateTime start, DateTime end)

            Logger.Info($"Starting analysis generation for date {date:yyyy-MM-dd}. Chunks: {chunks.Count}");

            // Build activities text similar to the Python example
            var activitiesTextList = chunks.Select((c, i) =>
            {
                var idx = i + 1;
                var startStr = c.start.ToString("HH:mm");
                var durationMinutes = (c.end - c.start).TotalMinutes;
                var categoryName = "未分类";
                var categoryEmoji = "??"; // simple placeholder emoji
                var title = System.IO.Path.GetFileNameWithoutExtension(c.path) ?? c.path;
                var summary = "无详情";
                return $"{idx}. {startStr} - {categoryEmoji} {categoryName}: {title} ({durationMinutes:0}分钟)\n   {summary}";
            }).ToList();

            var activities_list = string.Join("\n\n", activitiesTextList);

            // Build stats
            double totalMinutes = chunks.Sum(c => (c.end - c.start).TotalMinutes);
            double totalHours = totalMinutes / 60.0;
            int activityCount = chunks.Count;
            double productiveHours = totalHours; // placeholder
            var categoryBreakdown = chunks.GroupBy(c => "未分类")
                .Select(g => new { Category = g.Key, Minutes = g.Sum(c => (c.end - c.start).TotalMinutes) })
                .OrderByDescending(x => x.Minutes)
                .ToList();
            var topCategory = categoryBreakdown.FirstOrDefault()?.Category ?? "未分类";

            var categoryLines = categoryBreakdown.Select(cb =>
            {
                var hours = cb.Minutes / 60.0;
                var percentage = totalMinutes > 0 ? (cb.Minutes / totalMinutes * 100.0) : 0.0;
                return $"  ? {cb.Category}: {hours:0.0}小时 ({percentage:0}%)";
            });
            var category_text = string.Join("\n", categoryLines);

            // No user notes field in UI currently; leave empty
            string user_notes_section = string.Empty;

            // Build final prompt inspired by the provided Python sample
            var promptSb = new System.Text.StringBuilder();
            promptSb.AppendLine("请为以下一天的活动生成一份富有洞察力和鼓励性的每日总结。\n");
            promptSb.AppendLine($"日期：{date:yyyy年MM月dd日}\n");
            promptSb.AppendLine("活动列表：\n" + activities_list + "\n");
            promptSb.AppendLine("统计数据：");
            promptSb.AppendLine($"? 总追踪时间：{totalHours:0.0}小时");
            promptSb.AppendLine($"? 生产时间（近似）：{productiveHours:0.0}小时");
            promptSb.AppendLine($"? 活动数量：{activityCount}个");
            promptSb.AppendLine($"? 主要分类：{topCategory}\n");
            promptSb.AppendLine("分类时间分布：\n" + category_text + "\n");
            if (!string.IsNullOrWhiteSpace(user_notes_section))
            {
                promptSb.AppendLine("用户今天记录的总结：\n" + user_notes_section + "\n");
            }
            if (chunks.Count == 0)
            {
                promptSb.AppendLine("(当日没有录屏记录)");
            }

            promptSb.AppendLine("请生成一份每日总结，包括：");
            promptSb.AppendLine("1. 今日概览：用2-3句话总结今天的主要成就和完成的任务");
            promptSb.AppendLine("2. 时间分配分析：分析时间如何分配在不同类别的活动中，指出重点领域");
            promptSb.AppendLine("3. 生产力洞察：提供关于工作模式、专注度和效率的洞察");
            promptSb.AppendLine("4. 简短评价：用温暖、鼓励的语气给出一句话评价，肯定今天的努力或提出改进建议\n");

            promptSb.AppendLine("要求：");
            promptSb.AppendLine("- 使用友好、温暖、鼓励的中文语气");
            promptSb.AppendLine("- 保持简洁但富有洞察力");
            promptSb.AppendLine("- 如果用户提供了笔记，要结合用户的反思进行分析");
            promptSb.AppendLine("- 适当使用emoji增加亲和力");
            promptSb.AppendLine("- 总结长度控制在4-6段话之内");

            var composedPrompt = promptSb.ToString();

            try
            {
                var cfg = Config.Load();
                var providerName = cfg.Analysis.Provider;
                var provider = ProviderFactory.Create(providerName);
                var model = cfg.Analysis.ModelName;
                var timeout = cfg.Analysis.LlmTimeoutSeconds;

                Logger.Info($"Using AI provider '{providerName}' model '{model}' timeout {timeout}s");

                var result = await provider.GenerateTextAsync(composedPrompt, model, timeout);

                Summary = result;
                Logger.Info($"Analysis generation succeeded for date {date:yyyy-MM-dd}. Result length: {result?.Length ?? 0}");

                // Save daily summary (StorageService already handles exceptions internally)
                _storage.SaveDailySummary(date, result);
                Logger.Info($"Saved daily summary for {date:yyyy-MM-dd} to database.");
            }
            catch (Exception ex)
            {
                Summary = "生成失败：" + ex.Message;
                Logger.Error($"Analysis generation failed for date {date:yyyy-MM-dd}: {ex.Message}");
            }
        }
    }
}

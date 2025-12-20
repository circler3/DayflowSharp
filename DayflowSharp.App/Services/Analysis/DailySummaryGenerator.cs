using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DayflowSharp.Models;
using DayflowSharp.Services.AI;

namespace DayflowSharp.Services
{
    public sealed class DailySummaryGenerator
    {
        private readonly StorageService _storage;
        private readonly Func<Config> _loadConfig;

        public DailySummaryGenerator(StorageService storage, Func<Config> loadConfig)
        {
            _storage = storage;
            _loadConfig = loadConfig;
        }

        public async Task<string?> GenerateAndSaveAsync(DateTime date, string? userNotesOverride, CancellationToken cancellationToken = default)
        {
            var day = date.Date;

            var chunks = _storage.GetActivitiesForDate(day).ToList();
            var existing = _storage.GetDailySummary(day);
            var userNotes = userNotesOverride ?? existing?.UserNotes ?? string.Empty;

            Logger.Info($"[Daily Summary] Starting generation for {day:yyyy-MM-dd}. Chunks: {chunks.Count}");

            if (chunks.Count == 0)
            {
                var noActivity = "今天没有记录到活动。";
                _storage.SaveDailySummary(day, noActivity, userNotes, 0, 0, 0, null);
                return noActivity;
            }

            double totalMinutes = chunks.Sum(c => (c.End - c.Start).TotalMinutes);
            double totalHours = totalMinutes / 60.0;
            int activityCount = chunks.Count;

            var productiveActivities = chunks.Where(c => IsProductiveCategory(c.CategoryName)).ToList();
            double productiveMinutes = productiveActivities.Sum(c => (c.End - c.Start).TotalMinutes);
            double productiveHours = productiveMinutes / 60.0;

            var categoryBreakdown = chunks
                .GroupBy(c => !string.IsNullOrWhiteSpace(c.CategoryName) ? c.CategoryName : "未分类")
                .Select(g => new { Category = g.Key, Minutes = g.Sum(c => (c.End - c.Start).TotalMinutes) })
                .OrderByDescending(x => x.Minutes)
                .ToList();

            var topCategory = categoryBreakdown.FirstOrDefault()?.Category ?? "未分类";

            var activitiesTextList = chunks.Select((c, i) =>
            {
                var idx = i + 1;
                var startStr = c.Start.ToString("HH:mm", CultureInfo.InvariantCulture);
                var durationMinutes = (c.End - c.Start).TotalMinutes;
                var categoryName = !string.IsNullOrWhiteSpace(c.CategoryName) ? c.CategoryName : "未分类";
                var title = !string.IsNullOrWhiteSpace(c.Title)
                    ? c.Title
                    : (System.IO.Path.GetFileNameWithoutExtension(c.Path) ?? c.Path);
                var summary = !string.IsNullOrWhiteSpace(c.Summary) ? c.Summary : "无详情";

                return $"{idx}. {startStr} - {categoryName}: {title} ({durationMinutes:0}分钟)\n   {summary}";
            }).ToList();

            var activitiesList = string.Join("\n\n", activitiesTextList);

            var categoryLines = categoryBreakdown.Select(cb =>
            {
                var hours = cb.Minutes / 60.0;
                var percentage = totalMinutes > 0 ? (cb.Minutes / totalMinutes * 100.0) : 0.0;
                return $"  • {cb.Category}: {hours:0.0}小时 ({percentage:0}%)";
            });
            var categoryText = string.Join("\n", categoryLines);

            var userNotesSection = string.Empty;
            if (!string.IsNullOrWhiteSpace(userNotes))
            {
                userNotesSection = $"\n\n用户今天记录的总结：\n{userNotes}\n";
            }

            var prompt = $@"请为以下一天的活动生成一份富有洞察力和鼓励性的每日总结。

日期：{day:yyyy年MM月dd日}

活动列表：
{activitiesList}

统计数据：
• 总追踪时间：{totalHours:0.1}小时
• 生产时间：{productiveHours:0.1}小时
• 活动数量：{activityCount}个
• 主要分类：{topCategory}

分类时间分布：
{categoryText}
{userNotesSection}

请生成一份每日总结，包括：
1. **今日概览**：用2-3句话总结今天的主要成就和完成的任务
2. **时间分配分析**：分析时间如何分配在不同类别的活动中，指出重点领域
3. **生产力洞察**：提供关于工作模式、专注度和效率的洞察
4. **简短评价**：用温暖、鼓励的语气给出一句话评价，肯定今天的努力或提出改进建议

要求：
- 使用友好、温暖、鼓励的中文语气
- 保持简洁但富有洞察力
- 如果用户提供了笔记，要结合用户的反思进行分析
- 适当使用emoji增加亲和力
- 总结长度控制在4-6段话之内
";

            var cfg = _loadConfig();
            var providerName = cfg.Analysis.Provider;
            var provider = ProviderFactory.Create(providerName);

            var model = !string.IsNullOrWhiteSpace(cfg.Analysis.DailySummaryModelName)
                ? cfg.Analysis.DailySummaryModelName
                : cfg.Analysis.ModelName;

            var timeout = cfg.Analysis.LlmTimeoutSeconds;

            Logger.Info($"[Daily Summary] Using AI provider '{providerName}' model '{model}' timeout {timeout}s");

            cancellationToken.ThrowIfCancellationRequested();
            var result = await provider.GenerateTextAsync(prompt, model, timeout).ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(result))
            {
                Logger.Warn($"[Daily Summary] Empty result for {day:yyyy-MM-dd}");
                return null;
            }

            _storage.SaveDailySummary(
                day,
                result,
                userNotes,
                (int)totalMinutes,
                (int)productiveMinutes,
                activityCount,
                topCategory);

            Logger.Info($"[Daily Summary] Saved daily summary for {day:yyyy-MM-dd}. Length: {result.Length}");

            return result;
        }

        private static bool IsProductiveCategory(string? categoryName)
        {
            if (string.IsNullOrWhiteSpace(categoryName)) return false;

            var productive = new[]
            {
                "Work", "Coding", "Reading", "Study", "Writing", "Dev", "Project",
                "工作", "代码", "阅读", "学习", "写作", "开发", "项目"
            };

            return productive.Any(p => categoryName.Contains(p, StringComparison.OrdinalIgnoreCase));
        }
    }
}

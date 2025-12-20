using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;
using DayflowSharp.Models;
using System.Linq;
using DayflowSharp.Services.AI;
using System.Text.Json;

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
        private string _userNotes = string.Empty;

        [ObservableProperty]
        private DateTime selectedDate;

        partial void OnSelectedDateChanged(DateTime value)
        {
            // execute load command when SelectedDate changes
            LoadForDateCommand.Execute(value);
        }

        [RelayCommand]
        private void PrevDay()
        {
            SelectedDate = SelectedDate.AddDays(-1);
        }

        [RelayCommand]
        private void NextDay()
        {
            SelectedDate = SelectedDate.AddDays(1);
        }

        [RelayCommand]
        private void Today()
        {
            if (SelectedDate == DateTime.Today)
            {
                LoadForDateCommand.Execute(SelectedDate);
            }
            else
            {
                SelectedDate = DateTime.Today;
            }
        }

        [RelayCommand]
        private void DeleteActivity(TimelineActivity activity)
        {
            if (activity == null) return;
            
            // Remove from DB
            _storage.DeleteActivity(activity.Path);
            
            // Remove from UI
            Chunks.Remove(activity);
        }

        [RelayCommand]
        private void Save()
        {
            _storage.SaveDailySummary(SelectedDate, Summary, UserNotes);
        }

        [RelayCommand]
        private void LoadForDate(DateTime date)
        {
            Chunks.Clear();
            var activities = _storage.GetActivitiesForDate(date).ToList();
            foreach (var c in activities)
            {
                // Parse JSON content if present in Summary
                if (!string.IsNullOrWhiteSpace(c.Summary))
                {
                    var trimmed = c.Summary.Trim();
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
                                if (!string.IsNullOrWhiteSpace(t)) c.Title = t;
                            }
                            if (doc.RootElement.TryGetProperty("summary", out var summaryProp))
                            {
                                var s = summaryProp.GetString();
                                if (!string.IsNullOrWhiteSpace(s)) c.Summary = s;
                            }
                        }
                        catch { }
                    }
                }

                // Fallback for empty title
                if (string.IsNullOrEmpty(c.Title))
                {
                    c.Title = System.IO.Path.GetFileNameWithoutExtension(c.Path);
                }
                Chunks.Add(c);
            }

            var summaryEntity = _storage.GetDailySummary(date);
            if (summaryEntity != null)
            {
                Summary = summaryEntity.AiSummary ?? string.Empty;
                UserNotes = summaryEntity.UserNotes ?? string.Empty;
            }
            else
            {
                Summary = $"{date:yyyy-MM-dd} 共 {Chunks.Count} 个片段。";
                UserNotes = string.Empty;
            }
        }

        private bool IsProductiveCategory(string categoryName)
        {
            if (string.IsNullOrWhiteSpace(categoryName)) return false;
            // Simple heuristic for productive categories
            var productive = new[] { "Work", "Coding", "Reading", "Study", "Writing", "Dev", "Project", "工作", "代码", "阅读", "学习", "写作", "开发", "项目" };
            return productive.Any(p => categoryName.Contains(p, StringComparison.OrdinalIgnoreCase));
        }

        [RelayCommand]
        private async System.Threading.Tasks.Task GenerateSummaryAsync()
        {
            var date = SelectedDate;
            var chunks = _storage.GetActivitiesForDate(date).ToList();

            Logger.Info($"Starting analysis generation for date {date:yyyy-MM-dd}. Chunks: {chunks.Count}");

            if (chunks.Count == 0)
            {
                Summary = "今天没有记录到活动。";
                _storage.SaveDailySummary(date, Summary, UserNotes, 0, 0, 0, null);
                return;
            }

            // 1. Calculate Statistics
            double totalMinutes = chunks.Sum(c => (c.End - c.Start).TotalMinutes);
            double totalHours = totalMinutes / 60.0;
            int activityCount = chunks.Count;

            // Calculate productive time
            var productiveActivities = chunks.Where(c => IsProductiveCategory(c.CategoryName)).ToList();
            double productiveMinutes = productiveActivities.Sum(c => (c.End - c.Start).TotalMinutes);
            double productiveHours = productiveMinutes / 60.0;

            // Category breakdown
            var categoryBreakdown = chunks.GroupBy(c => !string.IsNullOrEmpty(c.CategoryName) ? c.CategoryName : "未分类")
                .Select(g => new { Category = g.Key, Minutes = g.Sum(c => (c.End - c.Start).TotalMinutes) })
                .OrderByDescending(x => x.Minutes)
                .ToList();
            
            var topCategory = categoryBreakdown.FirstOrDefault()?.Category ?? "未分类";

            // 2. Build Prompt
            // Build activities text
            var activitiesTextList = chunks.Select((c, i) =>
            {
                var idx = i + 1;
                var startStr = c.Start.ToString("HH:mm");
                var durationMinutes = (c.End - c.Start).TotalMinutes;
                var categoryName = !string.IsNullOrEmpty(c.CategoryName) ? c.CategoryName : "未分类";
                // Emoji heuristic could be added here, but for now just name
                var title = !string.IsNullOrEmpty(c.Title) ? c.Title : (System.IO.Path.GetFileNameWithoutExtension(c.Path) ?? c.Path);
                var summary = !string.IsNullOrEmpty(c.Summary) ? c.Summary : "无详情";
                
                return $"{idx}. {startStr} - {categoryName}: {title} ({durationMinutes:0}分钟)\n   {summary}";
            }).ToList();

            var activities_list = string.Join("\n\n", activitiesTextList);

            // Build category text
            var categoryLines = categoryBreakdown.Select(cb =>
            {
                var hours = cb.Minutes / 60.0;
                var percentage = totalMinutes > 0 ? (cb.Minutes / totalMinutes * 100.0) : 0.0;
                return $"  • {cb.Category}: {hours:0.0}小时 ({percentage:0}%)";
            });
            var category_text = string.Join("\n", categoryLines);

            var user_notes_section = "";
            if (!string.IsNullOrWhiteSpace(UserNotes))
            {
                user_notes_section = $"\n\n用户今天记录的总结：\n{UserNotes}\n";
            }

            var prompt = $@"请为以下一天的活动生成一份富有洞察力和鼓励性的每日总结。

日期：{date:yyyy年MM月dd日}

活动列表：
{activities_list}

统计数据：
• 总追踪时间：{totalHours:0.1}小时
• 生产时间：{productiveHours:0.1}小时
• 活动数量：{activityCount}个
• 主要分类：{topCategory}

分类时间分布：
{category_text}
{user_notes_section}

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

            try
            {
                var cfg = Config.Load();
                var providerName = cfg.Analysis.Provider;
                var provider = ProviderFactory.Create(providerName);
                var model = cfg.Analysis.ModelName;
                var timeout = cfg.Analysis.LlmTimeoutSeconds;

                Logger.Info($"Using AI provider '{providerName}' model '{model}' timeout {timeout}s");

                var result = await provider.GenerateTextAsync(prompt, model, timeout);

                Summary = result;
                Logger.Info($"Analysis generation succeeded for date {date:yyyy-MM-dd}. Result length: {result?.Length ?? 0}");

                // Save daily summary with stats
                _storage.SaveDailySummary(
                    date, 
                    result, 
                    UserNotes,
                    (int)totalMinutes,
                    (int)productiveMinutes,
                    activityCount,
                    topCategory
                );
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

using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;
using DayflowSharp.Models;
using System.Linq;
using DayflowSharp.Services.AI;
using System.Collections.Generic;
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

            // Remove from DB (merged rows may represent multiple underlying activities)
            var paths = activity.MergedPaths;
            if (paths != null && paths.Length > 0)
            {
                foreach (var p in paths)
                {
                    if (string.IsNullOrWhiteSpace(p)) continue;
                    _storage.DeleteActivity(p);
                }
            }
            else
            {
                _storage.DeleteActivity(activity.Path);
            }
            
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
            var merged = MergeForJournalDisplay(activities);
            foreach (var c in merged)
            {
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

        private static List<TimelineActivity> MergeForJournalDisplay(List<TimelineActivity> activities)
        {
            if (activities.Count <= 1) return activities;

            // Keep merging conservative to avoid combining different work under the same category.
            // Rule (方案A + extra safety): Category + Project + MainApp + Title must match, and gap <= 2 minutes.
            static string Norm(string s) => (s ?? string.Empty).Trim();

            static IReadOnlyList<string> ParseAppNames(string raw)
            {
                raw = (raw ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<string>();

                // Try JSON array first
                if (raw.StartsWith("["))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(raw);
                        if (doc.RootElement.ValueKind == JsonValueKind.Array)
                        {
                            var list = new List<string>();
                            foreach (var el in doc.RootElement.EnumerateArray())
                            {
                                if (el.ValueKind == JsonValueKind.String)
                                {
                                    var v = el.GetString();
                                    if (!string.IsNullOrWhiteSpace(v)) list.Add(v.Trim());
                                }
                            }
                            return list;
                        }
                    }
                    catch { }
                }

                // Fallback: comma/semicolon/pipe separated
                var parts = raw.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.Trim())
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .ToList();
                return parts;
            }

            static string GetMainApp(string appNames)
            {
                var apps = ParseAppNames(appNames);
                if (apps.Count == 0) return string.Empty;

                // "A" option: pick the most frequent within the list, tie-break by first appearance.
                var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var a in apps)
                {
                    if (counts.TryGetValue(a, out var n)) counts[a] = n + 1;
                    else counts[a] = 1;
                }

                string best = apps[0];
                var bestCount = counts.TryGetValue(best, out var bc) ? bc : 1;
                foreach (var a in apps)
                {
                    var c = counts[a];
                    if (c > bestCount)
                    {
                        best = a;
                        bestCount = c;
                    }
                }
                return best;
            }

            static bool SameKey(TimelineActivity a, TimelineActivity b)
            {
                if (!string.Equals(Norm(a.CategoryName), Norm(b.CategoryName), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(Norm(a.ProjectName), Norm(b.ProjectName), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(Norm(GetMainApp(a.AppNames)), Norm(GetMainApp(b.AppNames)), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(Norm(a.Title), Norm(b.Title), StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }

            var ordered = activities.OrderBy(a => a.Start).ToList();
            var result = new List<TimelineActivity>(ordered.Count);

            TimelineActivity current = CloneForMerge(ordered[0]);
            var paths = new List<string> { ordered[0].Path };

            for (int i = 1; i < ordered.Count; i++)
            {
                var next = ordered[i];
                var gap = next.Start - current.End;
                var canMerge = gap <= TimeSpan.FromMinutes(2) && gap >= TimeSpan.FromMinutes(-5) && SameKey(current, next);

                if (canMerge)
                {
                    if (next.End > current.End) current.End = next.End;
                    paths.Add(next.Path);
                    continue;
                }

                current.MergedPaths = paths.Distinct(StringComparer.OrdinalIgnoreCase).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
                result.Add(current);

                current = CloneForMerge(next);
                paths = new List<string> { next.Path };
            }

            current.MergedPaths = paths.Distinct(StringComparer.OrdinalIgnoreCase).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            result.Add(current);
            return result;

            static TimelineActivity CloneForMerge(TimelineActivity src)
            {
                // Shallow clone enough for display.
                return new TimelineActivity
                {
                    Path = src.Path,
                    Start = src.Start,
                    End = src.End,
                    Title = src.Title,
                    Summary = src.Summary,
                    Category = src.Category,
                    CategoryName = src.CategoryName,
                    Tags = src.Tags,
                    ProductivityScore = src.ProductivityScore,
                    ProjectName = src.ProjectName,
                    AppNames = src.AppNames,
                    CategoryColor = src.CategoryColor
                };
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

            // Task-level time allocation (merge adjacent same-task blocks)
            // Stable key: Category + Project + MainApp
            // SummaryMergeGapMinutes: 0 = merge as much as possible (do not break due to gap)
            int taskMergeGapMinutes = 10;
            try
            {
                var cfgForStats = Config.Load();
                taskMergeGapMinutes = cfgForStats?.Analysis?.SummaryMergeGapMinutes ?? 10;
            }
            catch { }

            var mergedTasks = MergeForSummary(chunks, taskMergeGapMinutes);
            var taskBreakdown = mergedTasks
                .GroupBy(t => new
                {
                    Category = string.IsNullOrWhiteSpace(t.CategoryName) ? "未分类" : t.CategoryName,
                    Project = string.IsNullOrWhiteSpace(t.ProjectName) ? "" : t.ProjectName,
                    MainApp = string.IsNullOrWhiteSpace(GetMainApp(t.AppNames)) ? "" : GetMainApp(t.AppNames)
                })
                .Select(g => new
                {
                    g.Key.Category,
                    g.Key.Project,
                    g.Key.MainApp,
                    Minutes = g.Sum(x => (x.End - x.Start).TotalMinutes)
                })
                .OrderByDescending(x => x.Minutes)
                .ToList();

            var taskLines = taskBreakdown.Take(12).Select(tb =>
            {
                var percentage = totalMinutes > 0 ? (tb.Minutes / totalMinutes * 100.0) : 0.0;
                var proj = string.IsNullOrWhiteSpace(tb.Project) ? "" : $" / {tb.Project}";
                var app = string.IsNullOrWhiteSpace(tb.MainApp) ? "" : $" / {tb.MainApp}";
                return $"  • {tb.Category}{proj}{app}: {tb.Minutes:0}分钟 ({percentage:0}%)";
            });
            var task_text = string.Join("\n", taskLines);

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

合并后的任务时间分布（按 同类+项目+主App 合并连续片段，便于时间分配分析）：
{task_text}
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

        private static List<TimelineActivity> MergeForSummary(List<TimelineActivity> activities, int gapMinutes)
        {
            if (activities.Count <= 1) return activities;
            if (gapMinutes < 0) gapMinutes = 5;
            if (gapMinutes == 0) gapMinutes = int.MaxValue;

            static string Norm(string? s) => (s ?? string.Empty).Trim();

            static bool SameTask(TimelineActivity a, TimelineActivity b)
            {
                if (!string.Equals(Norm(a.CategoryName), Norm(b.CategoryName), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(Norm(a.ProjectName), Norm(b.ProjectName), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(Norm(GetMainApp(a.AppNames)), Norm(GetMainApp(b.AppNames)), StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }

            var ordered = activities.OrderBy(a => a.Start).ToList();
            var merged = new List<TimelineActivity>(ordered.Count);

            var current = new TimelineActivity
            {
                Path = ordered[0].Path,
                Start = ordered[0].Start,
                End = ordered[0].End,
                Title = ordered[0].Title,
                Summary = ordered[0].Summary,
                Category = ordered[0].Category,
                CategoryName = ordered[0].CategoryName,
                Tags = ordered[0].Tags,
                ProductivityScore = ordered[0].ProductivityScore,
                ProjectName = ordered[0].ProjectName,
                AppNames = ordered[0].AppNames,
                CategoryColor = ordered[0].CategoryColor
            };

            for (int i = 1; i < ordered.Count; i++)
            {
                var next = ordered[i];
                var gap = next.Start - current.End;
                var canMerge = gap <= TimeSpan.FromMinutes(gapMinutes) && gap >= TimeSpan.FromMinutes(-5) && SameTask(current, next);

                if (canMerge)
                {
                    if (next.End > current.End) current.End = next.End;
                    continue;
                }

                merged.Add(current);
                current = new TimelineActivity
                {
                    Path = next.Path,
                    Start = next.Start,
                    End = next.End,
                    Title = next.Title,
                    Summary = next.Summary,
                    Category = next.Category,
                    CategoryName = next.CategoryName,
                    Tags = next.Tags,
                    ProductivityScore = next.ProductivityScore,
                    ProjectName = next.ProjectName,
                    AppNames = next.AppNames,
                    CategoryColor = next.CategoryColor
                };
            }

            merged.Add(current);
            return merged;
        }

        private static IReadOnlyList<string> ParseAppNames(string raw)
        {
            raw = (raw ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<string>();

            // Try JSON array first
            if (raw.StartsWith("["))
            {
                try
                {
                    using var doc = JsonDocument.Parse(raw);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        var list = new List<string>();
                        foreach (var el in doc.RootElement.EnumerateArray())
                        {
                            if (el.ValueKind == JsonValueKind.String)
                            {
                                var v = el.GetString();
                                if (!string.IsNullOrWhiteSpace(v)) list.Add(v.Trim());
                            }
                        }
                        return list;
                    }
                }
                catch { }
            }

            // Fallback: comma/semicolon/pipe separated
            return raw.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToList();
        }

        private static string GetMainApp(string appNames)
        {
            var apps = ParseAppNames(appNames);
            if (apps.Count == 0) return string.Empty;

            // "A" option: pick the most frequent; tie-break by first appearance.
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in apps)
            {
                if (counts.TryGetValue(a, out var n)) counts[a] = n + 1;
                else counts[a] = 1;
            }

            string best = apps[0];
            var bestCount = counts.TryGetValue(best, out var bc) ? bc : 1;
            foreach (var a in apps)
            {
                var c = counts[a];
                if (c > bestCount)
                {
                    best = a;
                    bestCount = c;
                }
            }
            return best;
        }
    }
}

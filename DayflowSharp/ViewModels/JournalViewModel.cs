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
using System.Threading;

namespace DayflowSharp.ViewModels
{
    public partial class JournalViewModel : ObservableObject
    {
        private readonly StorageService _storage;
        private readonly AnalysisSchedulerService _analysisService;
        private CancellationTokenSource? _summaryCts;

        public JournalViewModel(StorageService storage, AnalysisSchedulerService analysisService)
        {
            _storage = storage;
            _analysisService = analysisService;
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
            var dateDto = new DateTimeOffset(SelectedDate, DateTimeOffset.Now.Offset);
            _storage.SaveDailySummary(dateDto, Summary, UserNotes);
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

            var dateDto = new DateTimeOffset(date, DateTimeOffset.Now.Offset);
            var summaryEntity = _storage.GetDailySummary(dateDto);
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

            static bool SameKey(TimelineActivity a, TimelineActivity b)
            {
                if (!string.Equals(Norm(a.CategoryName), Norm(b.CategoryName), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(Norm(a.ProjectName), Norm(b.ProjectName), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(Norm(AppNameHelper.GetMainApp(a.AppNames)), Norm(AppNameHelper.GetMainApp(b.AppNames)), StringComparison.OrdinalIgnoreCase)) return false;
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
            _summaryCts?.Cancel();
            _summaryCts?.Dispose();
            _summaryCts = new CancellationTokenSource();
            var cancellationToken = _summaryCts.Token;

            var date = SelectedDate;
            try
            {
                var dateDto = new DateTimeOffset(date, DateTimeOffset.Now.Offset);
                var result = await _analysisService.GenerateDailySummaryForDateAsync(dateDto, UserNotes, cancellationToken);
                if (!string.IsNullOrWhiteSpace(result))
                {
                    Summary = result;
                    LoadForDateCommand.Execute(date);
                }
                else if (Chunks.Count == 0)
                {
                    Summary = "今天没有记录到活动。";
                    _storage.SaveDailySummary(dateDto, Summary, UserNotes, 0, 0, 0, null);
                }
            }
            catch (OperationCanceledException)
            {
                Summary = "已取消。";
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
                if (!string.Equals(Norm(AppNameHelper.GetMainApp(a.AppNames)), Norm(AppNameHelper.GetMainApp(b.AppNames)), StringComparison.OrdinalIgnoreCase)) return false;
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
    }
}

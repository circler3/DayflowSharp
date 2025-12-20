using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;
using DayflowSharp.Models;
using System.Linq;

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
            try
            {
                var date = SelectedDate.Date;
                var generator = new DailySummaryGenerator(_storage, Config.Load);
                var result = await generator.GenerateAndSaveAsync(date, UserNotes);

                Summary = result ?? string.Empty;
            }
            catch (Exception ex)
            {
                Summary = "生成失败：" + ex.Message;
                Logger.Error($"Daily summary generation failed: {ex.Message}");
            }
        }
    }
}

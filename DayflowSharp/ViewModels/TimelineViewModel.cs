using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;
using DayflowSharp.Models;
using System.Diagnostics;

namespace DayflowSharp.ViewModels
{
    public partial class TimelineViewModel : ObservableObject
    {
        private readonly StorageService _storage;

        public TimelineViewModel(StorageService storage)
        {
            _storage = storage;
            Activities = new ObservableCollection<TimelineActivity>();
            SelectedDate = DateTime.Today;
            LoadForDateCommand.Execute(SelectedDate);
        }

        [ObservableProperty]
        private ObservableCollection<TimelineActivity> activities;

        [ObservableProperty]
        private DateTime selectedDate;

        [ObservableProperty]
        private TimelineActivity? selectedActivity;

        partial void OnSelectedDateChanged(DateTime value)
        {
            // execute load command when SelectedDate changes
            LoadForDateCommand.Execute(value);
        }

        [RelayCommand]
        private void LoadForDate(DateTime date)
        {
            Activities.Clear();
            foreach (var a in _storage.GetActivitiesForDate(date))
            {
                Activities.Add(a);
            }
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
        private void OpenActivityFolder(TimelineActivity? activity)
        {
            if (activity == null) return;
            var path = activity.Path;
            if (string.IsNullOrEmpty(path)) return;
            if (path.StartsWith("memimg://", StringComparison.OrdinalIgnoreCase)) return;
            var dir = System.IO.Path.GetDirectoryName(path) ?? Config.ConfigDir;
            try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch { }
        }
    }
}

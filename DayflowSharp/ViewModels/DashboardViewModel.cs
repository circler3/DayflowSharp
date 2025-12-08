using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;

namespace DayflowSharp.ViewModels
{
    public partial class DashboardViewModel : ObservableObject
    {
        private readonly StorageService _storage;

        public DashboardViewModel(StorageService storage)
        {
            _storage = storage;
            Refresh();
        }

        [ObservableProperty]
        private int _count;

        [ObservableProperty]
        private TimeSpan _duration;

        [ObservableProperty]
        private int _idleDeleted;

        // Expose minutes as a read-write property so XAML can bind TwoWay/OneWayToSource if needed.
        public int DurationMinutes
        {
            get => (int)Math.Round(_duration.TotalMinutes);
            set => Duration = TimeSpan.FromMinutes(value);
        }

        // Called by the source-generated setter for Duration; notify DurationMinutes changed.
        partial void OnDurationChanged(TimeSpan value)
        {
            OnPropertyChanged(nameof(DurationMinutes));
        }

        [RelayCommand]
        private void Refresh()
        {
            var stats = _storage.GetTodayStats();
            Count = stats.Item1;
            Duration = stats.Item2;
            IdleDeleted = _storage.GetIdleDeletedCount(DateTime.Today);
        }
    }
}

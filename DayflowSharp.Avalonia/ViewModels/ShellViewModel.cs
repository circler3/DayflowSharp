using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.ViewModels;

namespace DayflowSharp.Avalonia.ViewModels;

public partial class ShellViewModel : ObservableObject
{
    public ShellViewModel(DashboardPageViewModel dashboard, TimelineViewModel timeline, JournalViewModel journal, SettingsViewModel settings)
    {
        Dashboard = dashboard;
        Timeline = timeline;
        Journal = journal;
        Settings = settings;
        Current = dashboard;
    }

    public DashboardPageViewModel Dashboard { get; }
    public TimelineViewModel Timeline { get; }
    public JournalViewModel Journal { get; }
    public SettingsViewModel Settings { get; }

    [ObservableProperty]
    private object current;

    [RelayCommand]
    private void ShowDashboard() => Current = Dashboard;

    [RelayCommand]
    private void ShowTimeline() => Current = Timeline;

    [RelayCommand]
    private void ShowJournal() => Current = Journal;

    [RelayCommand]
    private void ShowSettings() => Current = Settings;
}

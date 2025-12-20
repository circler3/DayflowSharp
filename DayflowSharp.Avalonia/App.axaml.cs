using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using System.Linq;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;
using DayflowSharp.Avalonia.Views;
using CommunityToolkit.Mvvm.Messaging;
using DayflowSharp.Mappers;
using DayflowSharp.Services;
using DayflowSharp.ViewModels;
using DayflowSharp.Avalonia.ViewModels;
using DayflowSharp.Avalonia.Services;
using DayflowSharp.Services.Data;
using DayflowSharp.Services.Recording;
using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace DayflowSharp.Avalonia;

public partial class App : Application
{
    private TrayIcon? _trayIcon;
    private bool _exitRequested;

    private RecordingOrchestrator? _recording;
    private DailySummarySchedulerService? _dailySummaryScheduler;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Avoid duplicate validations from both Avalonia and the CommunityToolkit. 
            // More info: https://docs.avaloniaui.net/docs/guides/development-guides/data-validation#manage-validationplugins
            DisableAvaloniaDataAnnotationValidation();

            var messenger = WeakReferenceMessenger.Default;

            // In Avalonia we don't embed a video preview player yet; open recordings with the OS default handler.
            messenger.Register<PlaybackMessage>(this, (_, msg) =>
            {
                if (string.IsNullOrWhiteSpace(msg.Path))
                {
                    return;
                }

                try
                {
                    Process.Start(new ProcessStartInfo(msg.Path) { UseShellExecute = true });
                }
                catch
                {
                    // ignore
                }
            });

            var playback = new PlaybackService(messenger);
            var mapper = new ActivityMapper();
            var storage = new StorageService(Config.ConfigDir, mapper);
            var dashboardViewModel = new DashboardPageViewModel(storage);
            var timelineViewModel = new TimelineViewModel(storage, playback);
            var journalViewModel = new JournalViewModel(storage);

            var getWindow = () => desktop.MainWindow;
            var dialogs = new AvaloniaUserDialogService(getWindow);
            var files = new AvaloniaFileDialogService(getWindow);
            var lifetime = new AvaloniaAppLifetimeService();
            var config = Config.Load();
            var settingsViewModel = new SettingsViewModel(config, storage, dialogs, files, lifetime);

            var autoBackup = new AutoBackupService();
            var scheduledAnalysis = new ScheduledAnalysisService(storage, Config.Load);
            _dailySummaryScheduler = new DailySummarySchedulerService(storage, Config.Load);
            _recording = new RecordingOrchestrator(storage, Config.Load);

            var shell = new ShellViewModel(dashboardViewModel, timelineViewModel, journalViewModel, settingsViewModel);

            desktop.MainWindow = new MainWindow
            {
                DataContext = shell,
            };

            ApplyTheme(config.Ui.Theme);

            _ = Task.Run(() => autoBackup.RunIfEnabledAsync(config, storage));
            scheduledAnalysis.Start();
            _dailySummaryScheduler.Start();
            _recording.Start();

            EnsureTrayIcon(desktop);
            UpdateTrayIconVisibility(config.Ui.MinimizeToTray);

            settingsViewModel.ConfigSaved += (_, _) =>
            {
                // Keep runtime behavior in sync with saved settings.
                UpdateTrayIconVisibility(config.Ui.MinimizeToTray);
                ApplyTheme(config.Ui.Theme);

                _ = Task.Run(() => autoBackup.RunIfEnabledAsync(config, storage));
                _dailySummaryScheduler.Reload();
                _recording.Restart();
            };

            desktop.MainWindow.Closing += (_, e) =>
            {
                if (_exitRequested)
                {
                    return;
                }

                if (config.Ui.MinimizeToTray)
                {
                    e.Cancel = true;
                    desktop.MainWindow.Hide();
                    EnsureTrayIcon(desktop);
                    UpdateTrayIconVisibility(true);
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ApplyTheme(string? theme)
    {
        RequestedThemeVariant = (theme ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "dark" => ThemeVariant.Dark,
            "light" => ThemeVariant.Light,
            _ => ThemeVariant.Default,
        };
    }

    private void EnsureTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (_trayIcon != null) return;

        var iconStream = AssetLoader.Open(new Uri("avares://DayflowSharp.Avalonia/Assets/App.ico"));
        var icon = new WindowIcon(iconStream);

        var menu = new NativeMenu();

        var openItem = new NativeMenuItem("打开 DayflowSharp");
        openItem.Click += (_, _) =>
        {
            var window = desktop.MainWindow;
            if (window == null) return;

            window.Show();
            window.WindowState = WindowState.Normal;
            window.Activate();
        };

        var exitItem = new NativeMenuItem("退出");
        exitItem.Click += (_, _) =>
        {
            _exitRequested = true;
            try { _recording?.Dispose(); } catch { }
            try { _dailySummaryScheduler?.Dispose(); } catch { }
            desktop.Shutdown();
        };

        menu.Items.Add(openItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new TrayIcon
        {
            Icon = icon,
            ToolTipText = "DayflowSharp",
            Menu = menu,
            IsVisible = false,
        };

        var icons = TrayIcon.GetIcons(this);
        if (icons == null)
        {
            icons = new TrayIcons();
            TrayIcon.SetIcons(this, icons);
        }

        icons.Add(_trayIcon);
    }

    private void UpdateTrayIconVisibility(bool visible)
    {
        if (_trayIcon == null) return;
        _trayIcon.IsVisible = visible;
    }

    private void DisableAvaloniaDataAnnotationValidation()
    {
        // Get an array of plugins to remove
        var dataValidationPluginsToRemove =
            BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

        // remove each entry found
        foreach (var plugin in dataValidationPluginsToRemove)
        {
            BindingPlugins.DataValidators.Remove(plugin);
        }
    }
}
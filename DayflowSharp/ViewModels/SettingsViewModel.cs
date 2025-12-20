using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DayflowSharp.ViewModels
{
    public partial class SettingsViewModel : ObservableObject
    {
        private DayflowSharp.Config _config;

        public event EventHandler? ConfigSaved;

        public SettingsViewModel()
        {
            _config = DayflowSharp.Config.Load();

            // Recording
            Fps = _config.Recording.Fps;
            ChunkDurationSeconds = _config.Recording.ChunkDurationSeconds;
            RetentionDays = _config.Recording.RetentionDays;
            VideoQuality = _config.Recording.VideoQuality;
            IgnoreIdle = _config.Recording.IgnoreIdle;
            IdleThresholdSeconds = _config.Recording.IdleThresholdSeconds;

            // Analysis
            AnalysisProvider = _config.Analysis.Provider;
            ModelName = _config.Analysis.ModelName;
            DailySummaryModelName = _config.Analysis.DailySummaryModelName;
            AnalysisIntervalMinutes = _config.Analysis.AnalysisIntervalMinutes;
            ContextWindowMinutes = _config.Analysis.ContextWindowMinutes;
            AutoCategorize = _config.Analysis.AutoCategorize;
            AutoDailySummary = _config.Analysis.AutoDailySummary;
            DailySummaryTime = _config.Analysis.DailySummaryTime;
            LlmTimeoutSeconds = _config.Analysis.LlmTimeoutSeconds;

            // UI
            Theme = _config.Ui.Theme;
            Language = _config.Ui.Language;
            ShowNotifications = _config.Ui.ShowNotifications;
            MinimizeToTray = _config.Ui.MinimizeToTray;

            // Data
            AutoBackup = _config.Data.AutoBackup;
        }

        // Recording properties
        [ObservableProperty]
        private double fps;

        [ObservableProperty]
        private int chunkDurationSeconds;

        [ObservableProperty]
        private int retentionDays;

        [ObservableProperty]
        private string videoQuality = "medium";

        [ObservableProperty]
        private bool ignoreIdle;

        [ObservableProperty]
        private int idleThresholdSeconds;

        // Analysis properties
        [ObservableProperty]
        private string analysisProvider = "ollama";

        [ObservableProperty]
        private string modelName = string.Empty;

        [ObservableProperty]
        private string dailySummaryModelName = string.Empty;

        [ObservableProperty]
        private int analysisIntervalMinutes;

        [ObservableProperty]
        private int contextWindowMinutes;

        [ObservableProperty]
        private bool autoCategorize;

        [ObservableProperty]
        private bool autoDailySummary;

        [ObservableProperty]
        private string dailySummaryTime = "22:00";

        [ObservableProperty]
        private int llmTimeoutSeconds;

        // UI properties
        [ObservableProperty]
        private string theme = "light";

        [ObservableProperty]
        private string language = "en";

        [ObservableProperty]
        private bool showNotifications;

        [ObservableProperty]
        private bool minimizeToTray;

        // Data properties
        [ObservableProperty]
        private bool autoBackup;

        [RelayCommand]
        private void BackupNow()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"DayflowSharp_backup_{DateTime.Now:yyyyMMdd}.db",
                DefaultExt = ".db",
                Filter = "Database files (.db)|*.db"
            };

            if (dlg.ShowDialog() == true)
            {
                try
                {
                    var storage = new DayflowSharp.Services.StorageService(DayflowSharp.Config.ConfigDir);
                    storage.BackupDatabase(dlg.FileName);
                    System.Windows.MessageBox.Show("备份成功！", "提示", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show($"备份失败: {ex.Message}", "错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
        }

        [RelayCommand]
        private void ImportDatabase()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                DefaultExt = ".db",
                Filter = "Database files (.db)|*.db"
            };

            if (dlg.ShowDialog() == true)
            {
                if (System.Windows.MessageBox.Show("导入数据库将覆盖当前数据，且需要重启应用。确定继续吗？", "警告", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) == System.Windows.MessageBoxResult.Yes)
                {
                    try
                    {
                        var storage = new DayflowSharp.Services.StorageService(DayflowSharp.Config.ConfigDir);
                        storage.ImportDatabase(dlg.FileName);
                        System.Windows.MessageBox.Show("导入成功！应用将重启。", "提示", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                        
                        // Restart app
                        System.Diagnostics.Process.Start(System.Environment.ProcessPath!);
                        System.Windows.Application.Current.Shutdown();
                    }
                    catch (Exception ex)
                    {
                        System.Windows.MessageBox.Show($"导入失败: {ex.Message}", "错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                    }
                }
            }
        }

        [RelayCommand]
        private void Save()
        {
            _config.Recording = _config.Recording with
            {
                Fps = this.Fps,
                ChunkDurationSeconds = this.ChunkDurationSeconds,
                RetentionDays = this.RetentionDays,
                VideoQuality = this.VideoQuality,
                IgnoreIdle = this.IgnoreIdle,
                IdleThresholdSeconds = this.IdleThresholdSeconds
            };

            _config.Analysis = _config.Analysis with
            {
                Provider = this.AnalysisProvider,
                ModelName = this.ModelName,
                DailySummaryModelName = this.DailySummaryModelName,
                AnalysisIntervalMinutes = this.AnalysisIntervalMinutes,
                ContextWindowMinutes = this.ContextWindowMinutes,
                AutoCategorize = this.AutoCategorize,
                AutoDailySummary = this.AutoDailySummary,
                DailySummaryTime = this.DailySummaryTime,
                LlmTimeoutSeconds = this.LlmTimeoutSeconds
            };

            _config.Ui = _config.Ui with
            {
                Theme = this.Theme,
                Language = this.Language,
                ShowNotifications = this.ShowNotifications,
                MinimizeToTray = this.MinimizeToTray
            };

            _config.Data = _config.Data with
            {
                AutoBackup = this.AutoBackup
            };

            _config.Save();
            ConfigSaved?.Invoke(this, EventArgs.Empty);
        }
    }
}

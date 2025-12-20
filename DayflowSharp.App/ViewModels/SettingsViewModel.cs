using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DayflowSharp.Services;
using DayflowSharp.Services.UI;

namespace DayflowSharp.ViewModels
{
    public partial class SettingsViewModel : ObservableObject
    {
        private readonly Config _config;
        private readonly StorageService _storage;
        private readonly IUserDialogService _dialogs;
        private readonly IFileDialogService _files;
        private readonly IAppLifetimeService _lifetime;

        public event EventHandler? ConfigSaved;

        public SettingsViewModel(
            Config config,
            StorageService storage,
            IUserDialogService dialogs,
            IFileDialogService files,
            IAppLifetimeService lifetime)
        {
            _config = config;
            _storage = storage;
            _dialogs = dialogs;
            _files = files;
            _lifetime = lifetime;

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
        private async System.Threading.Tasks.Task BackupNow()
        {
            var suggested = $"DayflowSharp_backup_{DateTime.Now:yyyyMMdd}.db";
            var path = await _files.PickSaveDatabasePathAsync(suggested);
            if (string.IsNullOrWhiteSpace(path)) return;

            try
            {
                _storage.BackupDatabase(path);
                await _dialogs.ShowInfoAsync("备份成功！", "提示");
            }
            catch (Exception ex)
            {
                await _dialogs.ShowErrorAsync($"备份失败: {ex.Message}", "错误");
            }
        }

        [RelayCommand]
        private async System.Threading.Tasks.Task ImportDatabase()
        {
            var path = await _files.PickOpenDatabasePathAsync();
            if (string.IsNullOrWhiteSpace(path)) return;

            var ok = await _dialogs.ConfirmAsync("导入数据库将覆盖当前数据，且需要重启应用。确定继续吗？", "警告");
            if (!ok) return;

            try
            {
                _storage.ImportDatabase(path);
                await _dialogs.ShowInfoAsync("导入成功！应用将重启。", "提示");

                await _lifetime.RestartAsync();
                _lifetime.Shutdown();
            }
            catch (Exception ex)
            {
                await _dialogs.ShowErrorAsync($"导入失败: {ex.Message}", "错误");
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

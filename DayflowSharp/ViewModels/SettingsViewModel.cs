using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using DayflowSharp.Services;
using DayflowSharp;

namespace DayflowSharp.ViewModels
{
    public partial class SettingsViewModel : ObservableObject
    {
        private DayflowSharp.Config _config;
        private readonly IMessenger? _messenger;

        private readonly StorageService? _storage;
        private readonly IDialogService _dialogs;
        private readonly IFileDialogService _fileDialogs;
        private readonly IAppLifetimeService _appLifetime;

        public event EventHandler? ConfigSaved;

        public SettingsViewModel(
            StorageService storage,
            IDialogService dialogs,
            IFileDialogService fileDialogs,
            IAppLifetimeService appLifetime,
            IMessenger messenger)
        {
            _storage = storage;
            _dialogs = dialogs;
            _fileDialogs = fileDialogs;
            _appLifetime = appLifetime;
            _messenger = messenger;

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
            SessionGapMinutes = _config.Analysis.SessionGapMinutes;
            SessionMaxMinutes = _config.Analysis.SessionMaxMinutes;
            SummaryMergeGapMinutes = _config.Analysis.SummaryMergeGapMinutes;
            AutoCategorize = _config.Analysis.AutoCategorize;
            AutoDailySummary = _config.Analysis.AutoDailySummary;
            DailySummaryTime = _config.Analysis.DailySummaryTime;
            LlmTimeoutSeconds = _config.Analysis.LlmTimeoutSeconds;
            MemImgAnalysisFrameCount = _config.Analysis.MemImgAnalysisFrameCount;

            // UI
            Theme = _config.Ui.Theme;
            Language = _config.Ui.Language;
            ShowNotifications = _config.Ui.ShowNotifications;
            MinimizeToTray = _config.Ui.MinimizeToTray;

            // Data
            AutoBackup = _config.Data.AutoBackup;
            StoreRecordingsInMemory = _config.Data.StoreRecordingsInMemory;
            TempMaxMegabytes = _config.Data.TempMaxMegabytes;
            TempMaxKeepMinutes = _config.Data.TempMaxKeepMinutes;
            MemImgRepresentativeFrameCount = _config.Data.MemImgRepresentativeFrameCount;
            UseInMemoryDatabase = _config.Data.UseInMemoryDatabase;
            DatabaseCheckpointMinutes = _config.Data.DatabaseCheckpointMinutes;
        }

        // Design-time / fallback constructor (no DB operations; avoids hard dependencies)
        public SettingsViewModel()
        {
            _storage = null;
            _dialogs = new WpfDialogService();
            _fileDialogs = new WpfFileDialogService();
            _appLifetime = new AppLifetimeService();
            _messenger = null;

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
            SessionGapMinutes = _config.Analysis.SessionGapMinutes;
            SessionMaxMinutes = _config.Analysis.SessionMaxMinutes;
            SummaryMergeGapMinutes = _config.Analysis.SummaryMergeGapMinutes;
            AutoCategorize = _config.Analysis.AutoCategorize;
            AutoDailySummary = _config.Analysis.AutoDailySummary;
            DailySummaryTime = _config.Analysis.DailySummaryTime;
            LlmTimeoutSeconds = _config.Analysis.LlmTimeoutSeconds;
            MemImgAnalysisFrameCount = _config.Analysis.MemImgAnalysisFrameCount;

            // UI
            Theme = _config.Ui.Theme;
            Language = _config.Ui.Language;
            ShowNotifications = _config.Ui.ShowNotifications;
            MinimizeToTray = _config.Ui.MinimizeToTray;

            // Data
            AutoBackup = _config.Data.AutoBackup;
            StoreRecordingsInMemory = _config.Data.StoreRecordingsInMemory;
            TempMaxMegabytes = _config.Data.TempMaxMegabytes;
            TempMaxKeepMinutes = _config.Data.TempMaxKeepMinutes;
            MemImgRepresentativeFrameCount = _config.Data.MemImgRepresentativeFrameCount;
            UseInMemoryDatabase = _config.Data.UseInMemoryDatabase;
            DatabaseCheckpointMinutes = _config.Data.DatabaseCheckpointMinutes;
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
        private int sessionGapMinutes;

        [ObservableProperty]
        private int sessionMaxMinutes;

        [ObservableProperty]
        private int summaryMergeGapMinutes;

        [ObservableProperty]
        private bool autoCategorize;

        [ObservableProperty]
        private bool autoDailySummary;

        [ObservableProperty]
        private string dailySummaryTime = "22:00";

        [ObservableProperty]
        private int llmTimeoutSeconds;

        [ObservableProperty]
        private int memImgAnalysisFrameCount;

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

        [ObservableProperty]
        private bool storeRecordingsInMemory;

        [ObservableProperty]
        private int tempMaxMegabytes;

        [ObservableProperty]
        private int tempMaxKeepMinutes;

        [ObservableProperty]
        private int memImgRepresentativeFrameCount;

        [ObservableProperty]
        private bool useInMemoryDatabase;

        [ObservableProperty]
        private int databaseCheckpointMinutes;

        partial void OnStoreRecordingsInMemoryChanged(bool value)
        {
            if (!value) UseInMemoryDatabase = false;
        }

        private static int Clamp123(int value)
        {
            if (value < 1) return 1;
            if (value > 3) return 3;
            return value;
        }

        private static int ClampCheckpointMinutes(int value)
        {
            // Keep it simple: must be at least 1 minute.
            if (value < 1) return 1;
            return value;
        }

        private static int ClampSessionGapMinutes(int value)
        {
            // Must be at least 1 minute.
            if (value < 1) return 1;
            return value;
        }

        private static int ClampSessionMaxMinutes(int value)
        {
            // 0 means unlimited.
            if (value < 0) return 0;
            if (value > 0 && value < 1) return 1;
            return value;
        }

        private static int ClampSummaryMergeGapMinutes(int value)
        {
            // 0 means "merge as much as possible" for daily-summary task aggregation.
            if (value < 0) return 0;
            if (value > 0 && value < 1) return 1;
            return value;
        }

        [RelayCommand]
        private void BackupNow()
        {
            if (_storage == null)
            {
                _dialogs.ShowError("备份功能暂不可用（未初始化存储服务）。");
                return;
            }

            var path = _fileDialogs.PickSaveFile(
                defaultFileName: $"dayflow_backup_{DateTime.Now:yyyyMMdd}.db",
                defaultExt: ".db",
                filter: "Database files (.db)|*.db");

            if (string.IsNullOrWhiteSpace(path)) return;

            try
            {
                _storage.BackupDatabase(path);
                _dialogs.ShowInfo("备份成功！");
            }
            catch (Exception ex)
            {
                _dialogs.ShowError($"备份失败: {ex.Message}");
            }
        }

        [RelayCommand]
        private void ImportDatabase()
        {
            if (_storage == null)
            {
                _dialogs.ShowError("导入功能暂不可用（未初始化存储服务）。");
                return;
            }

            var path = _fileDialogs.PickOpenFile(
                defaultExt: ".db",
                filter: "Database files (.db)|*.db");

            if (string.IsNullOrWhiteSpace(path)) return;

            if (!_dialogs.Confirm("导入数据库将覆盖当前数据，且需要重启应用。确定继续吗？", "警告")) return;

            try
            {
                _storage.ImportDatabase(path);
                _dialogs.ShowInfo("导入成功！应用将重启。", "提示");
                _appLifetime.RestartAndShutdown();
            }
            catch (Exception ex)
            {
                _dialogs.ShowError($"导入失败: {ex.Message}");
            }
        }

        [RelayCommand]
        private void OpenDataFolder()
        {
            _appLifetime.OpenFolder(AppPaths.DataDir);
        }

        [RelayCommand]
        private void Save()
        {
            var oldUseInMemoryDb = _config.Data.UseInMemoryDatabase;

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
                SessionGapMinutes = ClampSessionGapMinutes(this.SessionGapMinutes),
                SessionMaxMinutes = ClampSessionMaxMinutes(this.SessionMaxMinutes),
                SummaryMergeGapMinutes = ClampSummaryMergeGapMinutes(this.SummaryMergeGapMinutes),
                AutoCategorize = this.AutoCategorize,
                AutoDailySummary = this.AutoDailySummary,
                DailySummaryTime = this.DailySummaryTime,
                LlmTimeoutSeconds = this.LlmTimeoutSeconds,
                MemImgAnalysisFrameCount = Clamp123(this.MemImgAnalysisFrameCount)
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
                AutoBackup = this.AutoBackup,
                StoreRecordingsInMemory = this.StoreRecordingsInMemory,
                TempMaxMegabytes = this.TempMaxMegabytes,
                TempMaxKeepMinutes = this.TempMaxKeepMinutes,
                MemImgRepresentativeFrameCount = Clamp123(this.MemImgRepresentativeFrameCount),
                UseInMemoryDatabase = this.StoreRecordingsInMemory && this.UseInMemoryDatabase,
                DatabaseCheckpointMinutes = ClampCheckpointMinutes(this.DatabaseCheckpointMinutes)
            };

            _config.Save();
            ConfigSaved?.Invoke(this, EventArgs.Empty);
            try { _messenger?.Send(new ConfigSavedMessage()); } catch { }

            if (oldUseInMemoryDb != _config.Data.UseInMemoryDatabase)
            {
                _dialogs.ShowInfo("设置已保存。内存数据库模式的变更需要重启应用后生效。", "提示");
            }
        }
    }
}

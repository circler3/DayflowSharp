using DayflowSharp.Services;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using STimer = System.Timers.Timer;

namespace DayflowSharp
{
    public partial class MainWindow : Window
    {
        private NotifyIcon? _trayIcon;
        private Config _config;
        private Services.ScreenRecorder? _recorder;
        private Services.StorageService _storage;
        private ObservableCollection<string> _logCollection = new ObservableCollection<string>();

        private STimer? _cleanupTimer;

        private ScheduledAnalysisService? _scheduledAnalysis;
        private DailySummarySchedulerService? _dailySummaryScheduler;

        public MainWindow()
        {
            InitializeComponent();
            _config = Config.Load();
            SetupTray();
            _storage = new Services.StorageService(Config.ConfigDir);
            
            // Cleanup duplicates on startup
            var storage = _storage;
            Task.Run(() => storage.CleanupDuplicates());

            this.Loaded += (s, e) => { 
                InitializeLogs(); 
                InitializeEmbeddedViews();
                Task.Run(() => CheckAndPerformBackup());
            };
            StartRecorder();

            // Subscribe logger events
            Logger.LogAppended += OnLogAppended;

            // Setup scheduled analysis
            _scheduledAnalysis = new ScheduledAnalysisService(_storage, Config.Load);
            _scheduledAnalysis.Start();

            // Setup auto daily summary
            _dailySummaryScheduler = new DailySummarySchedulerService(_storage, Config.Load);
            _dailySummaryScheduler.Start();

            this.Closed += (_, _) =>
            {
                try { _scheduledAnalysis?.Dispose(); } catch { }
                try { _dailySummaryScheduler?.Dispose(); } catch { }
            };
        }

        private void CheckAndPerformBackup()
        {
            if (!_config.Data.AutoBackup) return;

            try
            {
                var backupDir = Path.Combine(Config.ConfigDir, "backups");
                Directory.CreateDirectory(backupDir);

                var todayBackupName = $"DayflowSharp_backup_{DateTime.Now:yyyyMMdd}.db";
                var backupPath = Path.Combine(backupDir, todayBackupName);

                if (!File.Exists(backupPath))
                {
                    _storage.BackupDatabase(backupPath);
                    Logger.Info($"[Backup] Auto backup created: {todayBackupName}");
                }

                // Cleanup old backups
                var retentionDays = _config.Data.BackupRetentionDays;
                if (retentionDays > 0)
                {
                    var files = Directory.GetFiles(backupDir, "DayflowSharp_backup_*.db");
                    foreach (var file in files)
                    {
                        var fi = new FileInfo(file);
                        if ((DateTime.Now - fi.CreationTime).TotalDays > retentionDays)
                        {
                            try { File.Delete(file); } catch { }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"[Backup] Auto backup failed: {ex.Message}");
            }
        }



        private void InitializeEmbeddedViews()
        {
            // Wire up SettingsViewModel save event (MVVM)
            if (SettingsViewControl != null && SettingsViewControl.DataContext is ViewModels.SettingsViewModel svm)
            {
                svm.ConfigSaved += (s, e) =>
                {
                    _config = Config.Load();
                    RestartRecorderIfNeeded();
                    UpdateDashboard();
                    _dailySummaryScheduler?.Reload();
                };
            }

            // Refresh dashboard VM via command if present
            if (DashboardViewControl != null && DashboardViewControl.DataContext is ViewModels.DashboardViewModel dvm)
            {
                dvm.RefreshCommand.Execute(null);
            }
        }

        private void InitializeLogs()
        {
            if (LogList != null)
            {
                var logs = Logger.GetAll();
                _logCollection = new ObservableCollection<string>(logs);
                LogList.ItemsSource = _logCollection;
                if (LogList.Items.Count > 0)
                    LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
            }
        }

        private void OnLogAppended(string line)
        {
            // marshal to UI thread
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (LogList != null)
                {
                    _logCollection.Add(line);
                    while (_logCollection.Count > Logger.MaxLines)
                    {
                        _logCollection.RemoveAt(0);
                    }
                    
                    if (LogList.Items.Count > 0)
                    {
                        LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
                    }
                }
            }));
        }

        private void ClearLogs_Click(object sender, RoutedEventArgs e)
        {
            Logger.Clear();
            _logCollection.Clear();
        }

        private void SaveLogs_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var path = Path.Combine(Config.ConfigDir, $"logs_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
                File.WriteAllLines(path, Logger.GetAll());
                System.Windows.MessageBox.Show($"日志已保存到 {path}");
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("保存日志失败: " + ex.Message);
            }
        }

        private void StartRecorder()
        {
            // Ensure previous instances are stopped
            try { _recorder?.Stop(); } catch { }
            try { _cleanupTimer?.Stop(); } catch { }

            var outDir = Path.Combine(Config.ConfigDir, "chunks", DateTime.Now.ToString("yyyyMMdd"));
            Directory.CreateDirectory(outDir);
            Func<bool> isIdle = () => _config.Recording.IgnoreIdle && Services.IdleService.IsIdle(_config.Recording.IdleThresholdSeconds);
            _recorder = new Services.ScreenRecorder(outDir, _config.Recording.Fps, _config.Recording.ChunkDurationSeconds, isIdle);
            _recorder.OnChunkSaved = (path, start, end) => _storage?.SaveChunkRecord(path, start, end);
            _recorder.OnIdleDeleted = (utcNow) => 
            {
                Dispatcher.BeginInvoke(new Action(() => UpdateDashboard()));
            };
            _recorder.Start();

            // Start periodic cleanup hourly
            var timer = new STimer(3600_000);
            timer.Elapsed += (s, e) =>
            {
                var chunksBaseDir = Path.Combine(Config.ConfigDir, "chunks");
                _storage?.CleanupOldRecordings(_config.Recording.RetentionDays, chunksBaseDir);
            };
            timer.AutoReset = true;
            timer.Start();
            _cleanupTimer = timer;
        }

        private void RestartRecorderIfNeeded()
        {
            _recorder?.Stop();
            _cleanupTimer?.Stop();
            StartRecorder();
            UpdateDashboard();
        }

        private void UpdateDashboard()
        {
            // trigger refresh on DashboardViewModel if available
            if (this.FindName("DashboardViewControl") is DayflowSharp.Views.DashboardView dv && dv.DataContext is ViewModels.DashboardViewModel dvm)
            {
                dvm.RefreshCommand.Execute(null);
            }
        }

        public Config GetConfig() => _config;

        private void SetupTray()
        {
            System.Drawing.Icon appIcon = System.Drawing.SystemIcons.Application;
            try
            {
                var iconUri = new Uri("pack://application:,,,/Assets/App.ico");
                var streamInfo = System.Windows.Application.GetResourceStream(iconUri);
                if (streamInfo != null)
                {
                    appIcon = new System.Drawing.Icon(streamInfo.Stream);
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to load tray icon: {ex.Message}");
            }

            _trayIcon = new NotifyIcon
            {
                Icon = appIcon,
                Text = "DayflowSharp",
                Visible = true
            };
            var contextMenu = new ContextMenuStrip();
            contextMenu.Items.Add("Show", null, (s, e) => Show());
            contextMenu.Items.Add("Exit", null, (s, e) => {
                _trayIcon.Visible = false;
                System.Windows.Application.Current.Shutdown();
            });
            _trayIcon.ContextMenuStrip = contextMenu;
        }
    
    }
}

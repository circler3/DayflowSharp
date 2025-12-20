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
        private NotifyIcon _trayIcon;
        private Config _config;
        private Services.ScreenRecorder? _recorder;
        private Services.StorageService? _storage;
        private ObservableCollection<string> _logCollection = new ObservableCollection<string>();

        private STimer? _cleanupTimer;

        // Analysis scheduler
        private STimer? _analysisTimer;
        private DateTime? _lastAnalysisRun;
        private bool _analysisRunning;

        public MainWindow()
        {
            InitializeComponent();
            _config = Config.Load();
            SetupTray();
            _storage = new Services.StorageService(Config.ConfigDir);
            
            // Cleanup duplicates on startup
            Task.Run(() => _storage.CleanupDuplicates());

            this.Loaded += (s, e) => { 
                InitializeLogs(); 
                InitializeEmbeddedViews();
                Task.Run(() => CheckAndPerformBackup());
            };
            StartRecorder();

            // Subscribe logger events
            Logger.LogAppended += OnLogAppended;

            // Setup scheduled analysis
            SetupAnalysisTimer();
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

        private void SetupAnalysisTimer()
        {
            // Run check every 30 seconds
            _analysisTimer = new STimer(30_000);
            _analysisTimer.AutoReset = true;
            _analysisTimer.Elapsed += async (s, e) =>
            {
                try
                {
                    if (_analysisRunning) return;

                    // reload config in case changed
                    try { _config = Config.Load(); } catch { }
                    if (_config?.Analysis == null) return;

                    var interval = _config.Analysis.AnalysisIntervalMinutes;
                    if (interval <= 0) return;

                    var now = DateTime.Now;
                    if (_lastAnalysisRun != null && (now - _lastAnalysisRun.Value).TotalMinutes < interval) return;

                    // Trigger analysis
                    _analysisRunning = true;
                    Logger.Info($"Scheduled analysis triggered at {now:yyyy-MM-dd HH:mm:ss}");
                    await Task.Run(async () => await GenerateAndSaveAnalysisAsync());
                    _lastAnalysisRun = DateTime.Now;
                    _analysisRunning = false;
                }
                catch (Exception ex)
                {
                    Logger.Error("Analysis timer error: " + ex.Message);
                    _analysisRunning = false;
                }
            };
            _analysisTimer.Start();
        }

        private async Task GenerateAndSaveAnalysisAsync()
        {
            try
            {
                if (_storage == null)
                {
                    Logger.Error("Storage service not initialized for analysis.");
                    return;
                }

                // Analyze today's unanalyzed chunks
                var date = DateTime.Today;
                var unanalyzedChunks = _storage.GetUnanalyzedChunks(date);
                Logger.Info($"[Scheduled Analysis] Found {unanalyzedChunks.Count} unanalyzed chunks for {date:yyyy-MM-dd}");

                if (!unanalyzedChunks.Any()) return;

                var cfg = Config.Load();
                var providerName = cfg.Analysis.Provider;
                var provider = Services.AI.ProviderFactory.Create(providerName);
                var model = cfg.Analysis.ModelName;
                var timeout = cfg.Analysis.LlmTimeoutSeconds;

                // Group chunks into sessions (e.g. max 15 minutes or break > 1 min)
                var sessions = new List<List<DayflowSharp.Models.RecordingChunkEntity>>();
                var currentSession = new List<DayflowSharp.Models.RecordingChunkEntity>();
                
                foreach (var chunk in unanalyzedChunks)
                {
                    if (currentSession.Count == 0)
                    {
                        currentSession.Add(chunk);
                    }
                    else
                    {
                        var last = currentSession.Last();
                        // If gap > 1 minute or session duration > 15 minutes, start new session
                        var gap = (chunk.StartTime - last.EndTime).TotalMinutes;
                        var sessionDuration = (last.EndTime - currentSession.First().StartTime).TotalMinutes;

                        if (gap > 1.0 || sessionDuration >= 15.0)
                        {
                            sessions.Add(currentSession);
                            currentSession = new List<DayflowSharp.Models.RecordingChunkEntity>();
                        }
                        currentSession.Add(chunk);
                    }
                }
                if (currentSession.Count > 0) sessions.Add(currentSession);

                Logger.Info($"[Scheduled Analysis] Grouped into {sessions.Count} sessions for analysis.");

                foreach (var session in sessions)
                {
                    try
                    {
                        var firstChunk = session.First();
                        var lastChunk = session.Last();
                        var startTime = firstChunk.StartTime;
                        var endTime = lastChunk.EndTime;
                        var duration = (endTime - startTime).TotalMinutes;

                        // Select 3 representative chunks for frame extraction
                        var selectedChunks = new List<DayflowSharp.Models.RecordingChunkEntity>();
                        if (session.Count <= 3)
                        {
                            selectedChunks.AddRange(session);
                        }
                        else
                        {
                            selectedChunks.Add(session.First());
                            selectedChunks.Add(session[session.Count / 2]);
                            selectedChunks.Add(session.Last());
                        }

                        // Extract 1 frame from each selected chunk
                        var imagesBase64 = new List<string>();
                        foreach (var chunk in selectedChunks)
                        {
                            var frames = Services.VideoFrameExtractor.ExtractFramesBase64(chunk.FilePath, 1);
                            if (frames.Any()) imagesBase64.Add(frames.First());
                        }

                        // Build prompt
                        var basePrompt = Services.AI.PromptTemplates.GetActivityAnalysisPrompt();
                        var sb = new System.Text.StringBuilder();
                        sb.AppendLine(basePrompt);
                        sb.AppendLine($"开始: {startTime:yyyy-MM-dd HH:mm:ss}");
                        sb.AppendLine($"结束: {endTime:yyyy-MM-dd HH:mm:ss}");
                        sb.AppendLine($"时长: {duration:N1} 分钟");
                        sb.AppendLine($"上下文: {firstChunk.FilePath} (等 {session.Count} 个片段)");

                        var prompt = sb.ToString();
                        Logger.Info($"[Scheduled Analysis] Analyzing session {startTime:HH:mm}-{endTime:HH:mm} ({session.Count} chunks, {imagesBase64.Count} frames)");

                        var result = await provider.GenerateTextAsync(prompt, model, timeout, imagesBase64);
                        if (string.IsNullOrWhiteSpace(result))
                        {
                            Logger.Warn($"[Scheduled Analysis] Empty result for session {startTime}");
                            continue;
                        }

                        // Try to parse JSON output from model
                        try
                        {
                            var json = result.Trim();
                            // Handle markdown code blocks
                            if (json.StartsWith("```"))
                            {
                                var lines = json.Split('\n');
                                if (lines.Length > 1)
                                {
                                    // Remove first and last line if they are code fences
                                    if (lines[0].Trim().StartsWith("```"))
                                    {
                                        json = string.Join("\n", lines.Skip(1));
                                    }
                                    // Re-check end after skip
                                    var endTrimmed = json.TrimEnd();
                                    if (endTrimmed.EndsWith("```"))
                                    {
                                        json = endTrimmed.Substring(0, endTrimmed.Length - 3);
                                    }
                                }
                                // Also try simple substring if regex/split is too complex
                                int start = json.IndexOf("{");
                                int end = json.LastIndexOf("}");
                                if (start >= 0 && end > start)
                                {
                                    json = json.Substring(start, end - start + 1);
                                }
                            }
                            else if (!json.StartsWith("{") && json.Contains("{"))
                            {
                                // Try to find JSON object in text
                                int start = json.IndexOf("{");
                                int end = json.LastIndexOf("}");
                                if (start >= 0 && end > start)
                                {
                                    json = json.Substring(start, end - start + 1);
                                }
                            }

                            using var doc = System.Text.Json.JsonDocument.Parse(json);
                            var root = doc.RootElement;
                            string title = string.Empty;
                            string summary = string.Empty;
                            string categoryRaw = string.Empty;
                            string? tags = null;
                            int? productivityScore = null;
                            string? projectName = null;
                            string? appNames = null;

                            if (root.ValueKind == System.Text.Json.JsonValueKind.Object)
                            {
                                if (root.TryGetProperty("title", out var t)) title = t.GetString() ?? string.Empty;
                                if (root.TryGetProperty("summary", out var s)) summary = s.GetString() ?? string.Empty;
                                if (root.TryGetProperty("category", out var c)) categoryRaw = c.GetString() ?? string.Empty;
                                
                                if (root.TryGetProperty("tags", out var tg) && tg.ValueKind == JsonValueKind.Array) 
                                    tags = tg.GetRawText(); // Store as JSON string
                                
                                if (root.TryGetProperty("productivity_score", out var ps))
                                {
                                    if (ps.ValueKind == JsonValueKind.Number && ps.TryGetInt32(out int score)) productivityScore = score;
                                }

                                if (root.TryGetProperty("project_name", out var pn)) projectName = pn.GetString();
                                
                                if (root.TryGetProperty("app_names", out var an) && an.ValueKind == JsonValueKind.Array)
                                    appNames = an.GetRawText();
                            }

                            // Fallback for empty title
                            if (string.IsNullOrWhiteSpace(title))
                            {
                                title = "未命名活动";
                            }

                            var category = Services.AI.PromptTemplates.ParseCategory(categoryRaw);

                            // Save structured analysis - use first chunk path as reference, but store time range
                            _storage.SaveActivityAnalysis(firstChunk.FilePath, title, summary, category, startTime, endTime, tags, productivityScore, projectName, appNames);
                            Logger.Info($"[Scheduled Analysis] Saved analysis for session {startTime:HH:mm}");
                        }
                        catch (Exception parseEx)
                        {
                            // If parsing fails, fallback to saving raw text as summary
                            Logger.Error($"[Scheduled Analysis] Failed to parse JSON: {parseEx.Message}");
                            _storage.SaveActivityAnalysis(firstChunk.FilePath, "分析结果(非JSON)", result.Trim(), "其他", startTime, endTime);
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Error($"[Scheduled Analysis] Failed to analyze session: {ex.Message}");
                        try 
                        {
                            // Mark as failed to avoid infinite retry loop? 
                            // For now, we just log. Next time it will be picked up again as unanalyzed.
                            // To prevent loop, maybe we should save a "Failed" activity?
                            // _storage.SaveActivityAnalysis(session.First().FilePath, "分析失败", ex.Message, "其他", session.First().StartTime, session.Last().EndTime);
                        }
                        catch {}
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"[Scheduled Analysis] Error: {ex.Message}");
            }
        }

        private void InitializeEmbeddedViews()
        {
            // Wire up SettingsViewModel save event (MVVM)
            if (SettingsViewControl != null && SettingsViewControl.DataContext is ViewModels.SettingsViewModel svm)
            {
                svm.ConfigSaved += (s, e) => { _config = Config.Load(); RestartRecorderIfNeeded(); UpdateDashboard(); };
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

    public record RecordingConfig(double Fps = 0.2, int ChunkDurationSeconds = 15, int RetentionDays = 3, string VideoQuality = "medium", bool IgnoreIdle = true, int IdleThresholdSeconds = 300);
    public record AnalysisConfig(string Provider = "ollama", string ModelName = "qwen3-vl:8b", string DailySummaryModelName = "qwen3-vl:8b", int AnalysisIntervalMinutes = 15, int ContextWindowMinutes = 60, bool AutoCategorize = true, bool AutoDailySummary = true, string DailySummaryTime = "22:00", int LlmTimeoutSeconds = 120);
    public record UIConfig(string Theme = "light", string Language = "en", bool ShowNotifications = true, bool MinimizeToTray = true);
    public record DataConfig(bool AutoBackup = false, int BackupRetentionDays = 7, string BackupPath = "");

    public class Config
    {
        public RecordingConfig Recording { get; set; } = new RecordingConfig();
        public AnalysisConfig Analysis { get; set; } = new AnalysisConfig();
        public UIConfig Ui { get; set; } = new UIConfig();
        public DataConfig Data { get; set; } = new DataConfig();

        // Base directory moved to executable's data folder
        public static string ConfigDir => Path.Combine(AppContext.BaseDirectory, "data");
        public static string ConfigPath => Path.Combine(ConfigDir, "config.json");

        public static Config Load()
        {
            try
            {
                Directory.CreateDirectory(ConfigDir);
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    return JsonSerializer.Deserialize<Config>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new Config();
                }
                else
                {
                    var cfg = new Config();
                    File.WriteAllText(ConfigPath, JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true }));
                    return cfg;
                }
            }
            catch
            {
                return new Config();
            }
        }

        public void Save()
        {
            Directory.CreateDirectory(ConfigDir);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}

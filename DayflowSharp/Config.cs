using System;
using System.IO;
using System.Text.Json;

namespace DayflowSharp
{
    public record RecordingConfig(double Fps = 0.2, int ChunkDurationSeconds = 15, int RetentionDays = 3, string VideoQuality = "medium", bool IgnoreIdle = true, int IdleThresholdSeconds = 300);
    public record AnalysisConfig(
        string Provider = "ollama",
        string ModelName = "qwen3-vl:8b",
        string DailySummaryModelName = "qwen3-vl:8b",
        int AnalysisIntervalMinutes = 15,
        int ContextWindowMinutes = 60,
        int SessionGapMinutes = 5,
        int SessionMaxMinutes = 0,
        int SummaryMergeGapMinutes = 10,
        bool AutoCategorize = true,
        bool AutoDailySummary = true,
        string DailySummaryTime = "22:00",
        int LlmTimeoutSeconds = 120,
        int MemImgAnalysisFrameCount = 1,
        bool EnableEmptyResultRetry = true,
        bool RetryWithoutImagesOnEmptyResult = true,
        bool EnableEmptyResultDiagnosticsLog = true);
    public record UIConfig(string Theme = "light", string Language = "en", bool ShowNotifications = true, bool MinimizeToTray = true);
    public record DataConfig(
        bool AutoBackup = false,
        int BackupRetentionDays = 7,
        string BackupPath = "",
        int MemImgRepresentativeFrameCount = 3,
        int DatabaseCheckpointMinutes = 24 * 60,
        int MemImgMaxKeepMinutes = 60,
        int MemImgMaxMegabytes = 0);

    public class Config
    {
        public RecordingConfig Recording { get; set; } = new RecordingConfig();
        public AnalysisConfig Analysis { get; set; } = new AnalysisConfig();
        public UIConfig Ui { get; set; } = new UIConfig();
        public DataConfig Data { get; set; } = new DataConfig();

        // Persist settings in a stable per-user location (not under bin/Debug/...)
        public static string ConfigDir => AppPaths.DataDir;
        public static string ConfigPath => AppPaths.ConfigPath;

        public static Config Load()
        {
            try
            {
                AppPaths.MigrateIfNeeded();
                Directory.CreateDirectory(ConfigDir);
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    return JsonSerializer.Deserialize<Config>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new Config();
                }

                var cfg = new Config();
                File.WriteAllText(ConfigPath, JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true }));
                return cfg;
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

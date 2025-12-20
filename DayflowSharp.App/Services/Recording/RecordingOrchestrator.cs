using System;
using System.IO;
using STimer = System.Timers.Timer;
using DayflowSharp.Services.Platform;

namespace DayflowSharp.Services.Recording
{
    public sealed class RecordingOrchestrator : IDisposable
    {
        private readonly StorageService _storage;
        private readonly Func<Config> _loadConfig;

        private ScreenRecorder? _recorder;
        private STimer? _cleanupTimer;

        public RecordingOrchestrator(StorageService storage, Func<Config> loadConfig)
        {
            _storage = storage;
            _loadConfig = loadConfig;
        }

        public void Start()
        {
            Restart();
        }

        public void Restart()
        {
            StopRecorder();
            StopCleanupTimer();

            var cfg = _loadConfig();

            var outDir = Path.Combine(Config.ConfigDir, "chunks", DateTime.Now.ToString("yyyyMMdd"));
            Directory.CreateDirectory(outDir);

            Func<bool> isIdle = () =>
                cfg.Recording.IgnoreIdle && OperatingSystem.IsWindows() && WindowsIdleService.IsIdle(cfg.Recording.IdleThresholdSeconds);

            _recorder = new ScreenRecorder(outDir, cfg.Recording.Fps, cfg.Recording.ChunkDurationSeconds, isIdle);
            _recorder.OnChunkSaved = (path, start, end) => _storage.SaveChunkRecord(path, start, end);
            _recorder.OnIdleDeleted = _ => { };
            _recorder.Start();

            // Hourly cleanup like WPF.
            _cleanupTimer = new STimer(3_600_000);
            _cleanupTimer.AutoReset = true;
            _cleanupTimer.Elapsed += (_, _) =>
            {
                try
                {
                    var latest = _loadConfig();
                    var chunksBaseDir = Path.Combine(Config.ConfigDir, "chunks");
                    _storage.CleanupOldRecordings(latest.Recording.RetentionDays, chunksBaseDir);
                }
                catch
                {
                    // ignore
                }
            };
            _cleanupTimer.Start();
        }

        public void Stop()
        {
            StopRecorder();
            StopCleanupTimer();
        }

        private void StopRecorder()
        {
            try { _recorder?.Stop(); } catch { }
            try { _recorder?.Dispose(); } catch { }
            _recorder = null;
        }

        private void StopCleanupTimer()
        {
            try { _cleanupTimer?.Stop(); } catch { }
            try { _cleanupTimer?.Dispose(); } catch { }
            _cleanupTimer = null;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}

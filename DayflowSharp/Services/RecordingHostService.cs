using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using STimer = System.Timers.Timer;

namespace DayflowSharp.Services
{
    public sealed class RecordingHostService : IDisposable
    {
        private readonly StorageService _storage;
        private readonly IMemoryMediaStore _memory;
        private readonly IMessenger _messenger;

        private ScreenRecorder? _recorder;
        private STimer? _cleanupTimer;
        private Config _config;

        public RecordingHostService(StorageService storage, IMemoryMediaStore memory, IMessenger messenger)
        {
            _storage = storage;
            _memory = memory;
            _messenger = messenger;
            _config = Config.Load();

            _messenger.Register<ConfigSavedMessage>(this, (_, __) => ReloadAndRestart());
        }

        public void Start()
        {
            // Cleanup duplicates on startup
            Task.Run(() => _storage.CleanupDuplicates());

            StartRecorder();
        }

        private void ReloadAndRestart()
        {
            try { _config = Config.Load(); } catch { }

            // simplest: restart recorder to apply config
            StopRecorder();
            StartRecorder();

            SendDashboardRefresh();
        }

        private void SendDashboardRefresh()
        {
            try
            {
                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher != null && !dispatcher.CheckAccess())
                {
                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { _messenger.Send(new DashboardRefreshMessage()); } catch { }
                    }));
                    return;
                }

                _messenger.Send(new DashboardRefreshMessage());
            }
            catch { }
        }

        private void StartRecorder()
        {
            StopRecorder();

            Func<bool> isIdle = () =>
                _config.Recording.IgnoreIdle && IdleService.IsIdle(_config.Recording.IdleThresholdSeconds);

            _recorder = new ScreenRecorder(
                _memory,
                _config.Recording.Fps,
                _config.Recording.ChunkDurationSeconds,
                isIdle);
            _recorder.OnChunkSaved = (path, start, end) => _storage.SaveChunkRecord(path, start.DateTime, end.DateTime); // backwards compat
            _recorder.OnChunkSavedWithInfo = (path, start, end, title, process) => _storage.SaveChunkRecord(path, start, end, title, process);
            _recorder.OnIdleDeleted = _ => SendDashboardRefresh();
            _recorder.Start();

            // Start periodic cleanup hourly
            _cleanupTimer = new STimer(3600_000);
            _cleanupTimer.AutoReset = true;
            _cleanupTimer.Elapsed += (_, __) =>
            {
                _storage.CleanupMemoryStore(_config.Data.MemImgMaxKeepMinutes, _config.Data.MemImgMaxMegabytes);
            };
            _cleanupTimer.Start();
        }

        private void StopRecorder()
        {
            try { _recorder?.Stop(); } catch { }
            _recorder = null;

            try { _cleanupTimer?.Stop(); } catch { }
            try { _cleanupTimer?.Dispose(); } catch { }
            _cleanupTimer = null;
        }

        public void Dispose()
        {
            _messenger.UnregisterAll(this);
            StopRecorder();
        }
    }
}

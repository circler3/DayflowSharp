using System;
using System.Threading;
using System.Threading.Tasks;
using STimer = System.Timers.Timer;

namespace DayflowSharp.Services
{
    public sealed class DatabaseCheckpointService : IDisposable
    {
        private readonly AppDatabase _db;
        private readonly Config _config;
        private STimer? _timer;
        private readonly SemaphoreSlim _gate = new(1, 1);

        public DatabaseCheckpointService(AppDatabase db, Config config)
        {
            _db = db;
            _config = config;
        }

        public void Start()
        {
            if (_timer != null) return;
            if (!_db.UseInMemory) return;

            var minutes = _config.Data.DatabaseCheckpointMinutes;
            if (minutes <= 0) minutes = 24 * 60;

            _timer = new STimer(minutes * 60_000);
            _timer.AutoReset = true;
            _timer.Elapsed += (_, __) => TryCheckpoint();
            _timer.Start();
        }

        private void TryCheckpoint()
        {
            if (!_gate.Wait(0)) return;

            _ = Task.Run(() =>
            {
                try { _db.CheckpointToDisk(); }
                catch (Exception ex) { Logger.Warn($"DatabaseCheckpointService checkpoint failed: {ex.Message}"); }
                finally { _gate.Release(); }
            });
        }

        public void Dispose()
        {
            try { _timer?.Stop(); } catch { }
            try { _timer?.Dispose(); } catch { }
            _timer = null;

            try { _db.CheckpointToDisk(); } catch { }
        }
    }
}

using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace DayflowSharp.Services
{
    public sealed class DailySummarySchedulerService : IDisposable
    {
        private readonly StorageService _storage;
        private readonly Func<Config> _loadConfig;
        private readonly DailySummaryGenerator _generator;

        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private System.Threading.Timer? _timer;

        public DailySummarySchedulerService(StorageService storage, Func<Config> loadConfig)
        {
            _storage = storage;
            _loadConfig = loadConfig;
            _generator = new DailySummaryGenerator(storage, loadConfig);
        }

        public void Start()
        {
            if (_timer != null)
            {
                return;
            }

            _timer = new System.Threading.Timer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            ScheduleNextRun();
        }

        public void Reload()
        {
            if (_timer == null)
            {
                return;
            }

            ScheduleNextRun();
        }

        public void Stop()
        {
            var timer = _timer;
            _timer = null;

            if (timer == null)
            {
                return;
            }

            try { timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan); } catch { }
            timer.Dispose();
        }

        private void OnTimer(object? state)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await RunOnceAsync().ConfigureAwait(false);
                }
                finally
                {
                    // Always reschedule after a tick, even if disabled/error.
                    ScheduleNextRun();
                }
            });
        }

        public async Task RunOnceAsync(CancellationToken cancellationToken = default)
        {
            if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                Config cfg;
                try
                {
                    cfg = _loadConfig();
                }
                catch (Exception ex)
                {
                    Logger.Warn($"[Daily Summary] Failed to load config: {ex.Message}");
                    return;
                }

                if (!cfg.Analysis.AutoDailySummary)
                {
                    Logger.Info("[Daily Summary] AutoDailySummary disabled; skipping run.");
                    return;
                }

                var date = DateTime.Today;
                var existing = _storage.GetDailySummary(date);
                if (existing != null && !string.IsNullOrWhiteSpace(existing.AiSummary))
                {
                    Logger.Info($"[Daily Summary] Already exists for {date:yyyy-MM-dd}; skipping.");
                    return;
                }

                await _generator.GenerateAndSaveAsync(date, userNotesOverride: null, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // ignore
            }
            catch (Exception ex)
            {
                Logger.Error($"[Daily Summary] Scheduler error: {ex.Message}");
            }
            finally
            {
                _gate.Release();
            }
        }

        private void ScheduleNextRun()
        {
            var timer = _timer;
            if (timer == null)
            {
                return;
            }

            DateTime next;
            try
            {
                var cfg = _loadConfig();
                var timeOfDay = ParseDailySummaryTime(cfg.Analysis.DailySummaryTime);
                next = ComputeNextOccurrence(DateTime.Now, timeOfDay);
            }
            catch
            {
                // Fall back: try again in 10 minutes.
                next = DateTime.Now.AddMinutes(10);
            }

            var delay = next - DateTime.Now;
            if (delay < TimeSpan.FromSeconds(1))
            {
                delay = TimeSpan.FromSeconds(1);
            }

            try
            {
                timer.Change(delay, Timeout.InfiniteTimeSpan);
                Logger.Info($"[Daily Summary] Next run scheduled at {next:yyyy-MM-dd HH:mm:ss}");
            }
            catch
            {
                // ignore
            }
        }

        private static DateTime ComputeNextOccurrence(DateTime now, TimeSpan timeOfDay)
        {
            var todayAt = now.Date.Add(timeOfDay);
            if (todayAt > now)
            {
                return todayAt;
            }

            return now.Date.AddDays(1).Add(timeOfDay);
        }

        private static TimeSpan ParseDailySummaryTime(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return new TimeSpan(22, 0, 0);
            }

            if (TimeSpan.TryParseExact(value.Trim(), "hh\\:mm", CultureInfo.InvariantCulture, out var ts))
            {
                return ts;
            }

            if (TimeSpan.TryParse(value.Trim(), CultureInfo.InvariantCulture, out ts))
            {
                return ts;
            }

            return new TimeSpan(22, 0, 0);
        }

        public void Dispose()
        {
            Stop();
            _gate.Dispose();
        }
    }
}

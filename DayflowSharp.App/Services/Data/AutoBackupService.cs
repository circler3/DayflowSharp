using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace DayflowSharp.Services.Data
{
    public class AutoBackupService
    {
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        public async Task RunIfEnabledAsync(Config config, StorageService storage, CancellationToken cancellationToken = default)
        {
            if (config?.Data?.AutoBackup != true)
            {
                return;
            }

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var backupDir = ResolveBackupDirectory(config);
                Directory.CreateDirectory(backupDir);

                var todayBackupName = $"DayflowSharp_backup_{DateTime.Now:yyyyMMdd}.db";
                var backupPath = Path.Combine(backupDir, todayBackupName);

                if (!File.Exists(backupPath))
                {
                    storage.BackupDatabase(backupPath);
                    Logger.Info($"[Backup] Auto backup created: {todayBackupName}");
                }

                CleanupOldBackups(backupDir, config.Data.BackupRetentionDays);
            }
            catch (OperationCanceledException)
            {
                // ignore
            }
            catch (Exception ex)
            {
                Logger.Error($"[Backup] Auto backup failed: {ex.Message}");
            }
            finally
            {
                _gate.Release();
            }
        }

        private static string ResolveBackupDirectory(Config config)
        {
            var configured = (config.Data.BackupPath ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(configured))
            {
                return Path.Combine(Config.ConfigDir, "backups");
            }

            // If user provides a relative path, keep it under the app data directory for safety.
            return Path.IsPathRooted(configured)
                ? configured
                : Path.Combine(Config.ConfigDir, configured);
        }

        private static void CleanupOldBackups(string backupDir, int retentionDays)
        {
            if (retentionDays <= 0)
            {
                return;
            }

            try
            {
                var files = Directory.GetFiles(backupDir, "DayflowSharp_backup_*.db");
                foreach (var file in files)
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        if ((DateTime.Now - fi.CreationTime).TotalDays > retentionDays)
                        {
                            File.Delete(file);
                        }
                    }
                    catch
                    {
                        // ignore individual file failures
                    }
                }
            }
            catch
            {
                // ignore cleanup failures
            }
        }
    }
}

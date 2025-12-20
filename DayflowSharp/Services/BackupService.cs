using System;
using System.IO;
using System.Threading.Tasks;

namespace DayflowSharp.Services
{
    public sealed class BackupService
    {
        private readonly StorageService _storage;

        public BackupService(StorageService storage)
        {
            _storage = storage;
        }

        public void Start()
        {
            Task.Run(() => CheckAndPerformBackup());
        }

        private void CheckAndPerformBackup()
        {
            var config = Config.Load();
            if (!config.Data.AutoBackup) return;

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

                var retentionDays = config.Data.BackupRetentionDays;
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
    }
}

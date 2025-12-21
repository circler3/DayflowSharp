using System;
using System.IO;
using System.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using DayflowSharp.Data;

namespace DayflowSharp.Services
{
    // Optional in-memory SQLite database with periodic checkpoints to disk.
    // Disk DB remains at AppPaths.DataDir\DayflowSharp.db.
    public sealed class AppDatabase : IDisposable
    {
        private readonly Config _config;
        private readonly string _diskDbPath;
        private readonly string _diskConnectionString;

        private readonly string _memoryConnectionString = "Data Source=file:dayflowsharp_memdb?mode=memory&cache=shared";
        private SqliteConnection? _keeper;
        private int _initialized;
        private readonly object _checkpointLock = new();

        public bool UseInMemory => _config.Data.UseInMemoryDatabase;
        public string DiskDbPath => _diskDbPath;
        public string ActiveConnectionString => UseInMemory ? _memoryConnectionString : _diskConnectionString;

        public AppDatabase(Config config)
        {
            _config = config;
            _diskDbPath = Path.Combine(AppPaths.DataDir, "DayflowSharp.db");
            _diskConnectionString = $"Data Source={_diskDbPath}";
        }

        public void Initialize()
        {
            if (Interlocked.Exchange(ref _initialized, 1) == 1) return;

            Directory.CreateDirectory(AppPaths.DataDir);

            if (!UseInMemory)
            {
                EnsureCreated(_diskConnectionString);
                return;
            }

            // 1) Open keeper connection to keep the shared in-memory DB alive.
            _keeper = new SqliteConnection(_memoryConnectionString);
            _keeper.Open();

            // 2) Load disk DB into memory (if file exists). If it's a first run, this just creates an empty DB.
            try
            {
                using var disk = new SqliteConnection(_diskConnectionString);
                disk.Open();

                // Copy disk -> memory
                disk.BackupDatabase(_keeper);
            }
            catch (Exception ex)
            {
                Logger.Warn($"AppDatabase: failed to load disk DB into memory: {ex.Message}");
            }

            // 3) Ensure schema exists in memory.
            EnsureCreated(_memoryConnectionString);
        }

        public AppDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(ActiveConnectionString)
                .Options;

            return new AppDbContext(options);
        }

        public void CheckpointToDisk()
        {
            if (!UseInMemory) return;
            if (_keeper == null) return;

            lock (_checkpointLock)
            {
                try
                {
                    Directory.CreateDirectory(AppPaths.DataDir);

                    using var disk = new SqliteConnection(_diskConnectionString);
                    disk.Open();

                    // Copy memory -> disk
                    _keeper.BackupDatabase(disk);
                }
                catch (Exception ex)
                {
                    Logger.Warn($"AppDatabase.CheckpointToDisk failed: {ex.Message}");
                }
            }
        }

        public void ReloadFromDisk()
        {
            if (!UseInMemory) return;
            if (_keeper == null) return;

            lock (_checkpointLock)
            {
                try
                {
                    using var disk = new SqliteConnection(_diskConnectionString);
                    disk.Open();

                    // Copy disk -> memory
                    disk.BackupDatabase(_keeper);

                    EnsureCreated(_memoryConnectionString);
                }
                catch (Exception ex)
                {
                    Logger.Warn($"AppDatabase.ReloadFromDisk failed: {ex.Message}");
                }
            }
        }

        private static void EnsureCreated(string connectionString)
        {
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>()
                    .UseSqlite(connectionString)
                    .Options;

                using var db = new AppDbContext(options);
                db.Database.EnsureCreated();
            }
            catch (Exception ex)
            {
                Logger.Warn($"AppDatabase.EnsureCreated failed: {ex.Message}");
            }
        }

        public void Dispose()
        {
            try { CheckpointToDisk(); } catch { }

            try { _keeper?.Close(); } catch { }
            try { _keeper?.Dispose(); } catch { }
            _keeper = null;
        }
    }
}

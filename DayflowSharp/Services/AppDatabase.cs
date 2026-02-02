using System;
using System.IO;
using System.Threading;
using Microsoft.EntityFrameworkCore;
using DayflowSharp.Data;

namespace DayflowSharp.Services
{
    // Simple disk-based SQLite database for persistent traces.
    public sealed class AppDatabase : IDisposable
    {
        private readonly string _diskDbPath;
        private readonly DbContextOptions<AppDbContext> _options;
        private int _initialized;

        public string DiskDbPath => _diskDbPath;

        public AppDatabase(Config config)
        {
            _diskDbPath = Path.Combine(AppPaths.DataDir, "DayflowSharp.db");
            _options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite($"Data Source={_diskDbPath}")
                .Options;
        }

        public void Initialize()
        {
            if (Interlocked.Exchange(ref _initialized, 1) == 1) return;
            Directory.CreateDirectory(AppPaths.DataDir);
            EnsureCreated();
        }

        public AppDbContext CreateDbContext() => new AppDbContext(_options);

        private void EnsureCreated()
        {
            try
            {
                using var db = new AppDbContext(_options);
                db.Database.EnsureCreated();
            }
            catch (Exception ex)
            {
                Logger.Warn($"AppDatabase.EnsureCreated failed: {ex}");
            }
        }

        public void Dispose()
        {
        }
    }
}

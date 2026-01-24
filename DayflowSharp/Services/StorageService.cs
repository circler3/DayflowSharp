using System;
using System.IO;
using System.Collections.Generic;
using DayflowSharp.Models;
using DayflowSharp.Data;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using DayflowSharp.Mappers;
using System.Data;

namespace DayflowSharp.Services
{
    public class StorageService
    {
        private readonly string _dbPath;
        public string DbPath => _dbPath;

        private readonly string _baseDir;
        private readonly ActivityMapper _mapper;
        private readonly IMemoryMediaStore? _memory;
        private readonly AppDatabase _database;

        // baseDir optional; default to executable 'data' folder
        public StorageService(string? baseDir = null, ActivityMapper? mapper = null, IMemoryMediaStore? memory = null, AppDatabase? database = null)
        {
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                AppPaths.MigrateIfNeeded();
                baseDir = AppPaths.DataDir;
            }

            Directory.CreateDirectory(baseDir);
            _baseDir = baseDir;
            _dbPath = Path.Combine(AppPaths.DataDir, "DayflowSharp.db");
            
            // Fallback if mapper not provided
            _mapper = mapper ?? new ActivityMapper();
            _memory = memory;

            _database = database ?? new AppDatabase(Config.Load());
            _database.Initialize();

            // ensure database and tables exist via EF migrations-style EnsureCreated
            using (var db = _database.CreateDbContext())
            {
                db.Database.EnsureCreated();
                
                // Safe migration for new columns
                try 
                {
                    var conn = db.Database.GetDbConnection();
                    bool wasOpen = conn.State == ConnectionState.Open;
                    if (!wasOpen) conn.Open();

                    try
                    {
                        var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.CommandText = "SELECT name FROM pragma_table_info('timeline_activities')";
                            using (var reader = cmd.ExecuteReader())
                            {
                                while (reader.Read())
                                {
                                    existingColumns.Add(reader.GetString(0));
                                }
                            }
                        }

                        using (var cmd = conn.CreateCommand())
                        {
                            if (!existingColumns.Contains("tags"))
                            {
                                cmd.CommandText = "ALTER TABLE timeline_activities ADD COLUMN tags TEXT";
                                cmd.ExecuteNonQuery();
                            }
                        }
                        using (var cmd = conn.CreateCommand())
                        {
                            if (!existingColumns.Contains("productivity_score"))
                            {
                                cmd.CommandText = "ALTER TABLE timeline_activities ADD COLUMN productivity_score INTEGER";
                                cmd.ExecuteNonQuery();
                            }
                        }
                        using (var cmd = conn.CreateCommand())
                        {
                            if (!existingColumns.Contains("project_name"))
                            {
                                cmd.CommandText = "ALTER TABLE timeline_activities ADD COLUMN project_name TEXT";
                                cmd.ExecuteNonQuery();
                            }
                        }
                        using (var cmd = conn.CreateCommand())
                        {
                            if (!existingColumns.Contains("app_names"))
                            {
                                cmd.CommandText = "ALTER TABLE timeline_activities ADD COLUMN app_names TEXT";
                                cmd.ExecuteNonQuery();
                            }
                        }
                        using (var cmd = conn.CreateCommand())
                        {
                            if (!existingColumns.Contains("window_title"))
                            {
                                cmd.CommandText = "ALTER TABLE timeline_activities ADD COLUMN window_title TEXT";
                                cmd.ExecuteNonQuery();
                            }
                        }
                    }
                    finally
                    {
                        if (!wasOpen) conn.Close();
                    }
                } 
                catch (Exception ex) 
                {
                    // Log migration error but don't crash
                    System.Diagnostics.Debug.WriteLine($"Migration error: {ex.Message}");
                }
            }
        }

        private bool IsChunkPathAvailable(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;

            if (path.StartsWith("memimg://", StringComparison.OrdinalIgnoreCase))
            {
                var id = path.Substring("memimg://".Length);
                return _memory != null && _memory.Contains(id);
            }

            try { return File.Exists(path); }
            catch { return false; }
        }

        public void PruneMissingRecordings(int retentionDays)
        {
            // Only prune by time window, no file check
            try
            {
                var expireDate = DateTimeOffset.Now.Date.AddDays(-retentionDays);
                using var db = _database.CreateDbContext();

                // Delete expired chunk records
                var expiredChunks = db.RecordingChunks.Where(r => r.StartTime < expireDate).ToList();
                if (expiredChunks.Count > 0)
                {
                    db.RecordingChunks.RemoveRange(expiredChunks);
                }

                // Clear TimelapsePath for expired activities
                var expiredActs = db.TimelineActivities.Where(a => a.StartTime < expireDate && !string.IsNullOrWhiteSpace(a.TimelapsePath)).ToList();
                foreach (var a in expiredActs)
                {
                    a.TimelapsePath = null;
                }

                if (expiredChunks.Count > 0 || expiredActs.Count > 0)
                {
                    db.SaveChanges();
                }
            }
            catch (Exception ex)
            {
                Logger.Warn($"PruneMissingRecordings failed: {ex}");
            }
        }

        public void SaveChunkRecord(string filePath, DateTimeOffset start, DateTimeOffset end, string? windowTitle = null, string? processName = null)
        {
            using var db = _database.CreateDbContext();
            var entity = new RecordingChunkEntity
            {
                FilePath = filePath,
                StartTime = start,
                EndTime = end,
                WindowTitle = windowTitle,
                ProcessName = processName
            };
            db.RecordingChunks.Add(entity);
            db.SaveChanges();
            
            // Note: We no longer create TimelineActivityEntity here. 
            // Analysis service will group chunks and create activities later.
        }

        public void CleanupOldRecordings(int retentionDays, string chunksBaseDir)
        {
            // 1. Calculate expiration date
            var expireDate = DateTime.Today.AddDays(-retentionDays);

            // 2. Delete expired chunk folders
            try
            {
                if (Directory.Exists(chunksBaseDir))
                {
                    foreach (var dir in Directory.GetDirectories(chunksBaseDir))
                    {
                        var name = Path.GetFileName(dir);
                        if (DateTime.TryParseExact(name, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var folderDate))
                        {
                            if (folderDate < expireDate)
                            {
                                try { Directory.Delete(dir, true); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }

            // 3. Delete DB records
            try
            {
                using var db = _database.CreateDbContext();
                // Compare with DateTime because expireDate is DateTime. Implicit conversion works if StartTime is DateTimeOffset? 
                // Better convert expireDate to DateTimeOffset
                var expireDto = new DateTimeOffset(expireDate, DateTimeOffset.Now.Offset);

                // Delete expired chunk records
                var expiredChunks = db.RecordingChunks.Where(r => r.StartTime < expireDto).ToList();
                if (expiredChunks.Count > 0)
                {
                    db.RecordingChunks.RemoveRange(expiredChunks);
                }

                // Clear timelapse path
                var expiredActs = db.TimelineActivities.Where(a => a.StartTime < expireDto && !string.IsNullOrWhiteSpace(a.TimelapsePath)).ToList();
                foreach (var a in expiredActs)
                {
                    a.TimelapsePath = null;
                }

                if (expiredChunks.Count > 0 || expiredActs.Count > 0)
                {
                    db.SaveChanges();
                }
            }
            catch { }
        }

        public void CleanupTempRecordings(int maxKeepMinutes, int maxMegabytes, string chunksBaseDir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(chunksBaseDir) || !Directory.Exists(chunksBaseDir)) return;

                var nowUtc = DateTime.Now;
                var maxBytes = maxMegabytes <= 0 ? 0 : (long)maxMegabytes * 1024L * 1024L;
                var cutoffUtc = maxKeepMinutes <= 0 ? DateTime.MaxValue : nowUtc.AddMinutes(-maxKeepMinutes);

                var files = Directory
                    .EnumerateFiles(chunksBaseDir, "*", SearchOption.AllDirectories)
                    .Select(p =>
                    {
                        try
                        {
                            var fi = new FileInfo(p);
                            return new { Path = p, fi.Length, LastWriteUtc = fi.LastWriteTimeUtc };
                        }
                        catch
                        {
                            return new { Path = p, Length = 0L, LastWriteUtc = DateTime.MinValue };
                        }
                    })
                    .ToList();

                if (files.Count == 0) return;

                var deleteSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // 1) Time-based cleanup
                if (maxKeepMinutes > 0)
                {
                    foreach (var f in files)
                    {
                        if (f.LastWriteUtc != DateTime.MinValue && f.LastWriteUtc < cutoffUtc)
                        {
                            deleteSet.Add(f.Path);
                        }
                    }
                }

                // 2) Size-based cleanup (delete oldest until within maxBytes)
                if (maxBytes > 0)
                {
                    long total = files.Sum(f => f.Length);
                    if (total > maxBytes)
                    {
                        foreach (var f in files.OrderBy(f => f.LastWriteUtc))
                        {
                            if (total <= maxBytes) break;
                            if (deleteSet.Add(f.Path))
                            {
                                total -= f.Length;
                            }
                        }
                    }
                }
                else if (maxMegabytes == 0)
                {
                    // 0 means keep nothing.
                    foreach (var f in files) deleteSet.Add(f.Path);
                }

                if (deleteSet.Count == 0) return;

                var toDelete = deleteSet.ToList();

                // Remove DB records first (chunks + activities)
                try
                {
                    using var db = _database.CreateDbContext();
                    var chunks = db.RecordingChunks.Where(r => toDelete.Contains(r.FilePath)).ToList();
                    if (chunks.Count > 0) db.RecordingChunks.RemoveRange(chunks);

                    var activities = db.TimelineActivities.Where(a => a.TimelapsePath != null && toDelete.Contains(a.TimelapsePath)).ToList();
                    
                    // Do NOT delete the activity record, just clear the path reference so we keep the analysis history
                    foreach (var activity in activities)
                    {
                        activity.TimelapsePath = null;
                    }
                    db.TimelineActivities.UpdateRange(activities);

                    if (chunks.Count > 0 || activities.Count > 0) db.SaveChanges();
                }
                catch (Exception ex)
                {
                    Logger.Warn($"CleanupTempRecordings: DB cleanup failed: {ex.Message}");
                }

                // Delete files on disk
                foreach (var p in toDelete)
                {
                    try
                    {
                        if (File.Exists(p)) File.Delete(p);
                    }
                    catch { }
                }

                // Remove empty directories
                try
                {
                    foreach (var dir in Directory.EnumerateDirectories(chunksBaseDir, "*", SearchOption.AllDirectories)
                        .OrderByDescending(d => d.Length))
                    {
                        try
                        {
                            if (!Directory.EnumerateFileSystemEntries(dir).Any())
                                Directory.Delete(dir, false);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            catch (Exception ex)
            {
                Logger.Warn($"CleanupTempRecordings failed: {ex.Message}");
            }
        }

        public void CleanupDuplicates()
        {
            try
            {
                using var db = _database.CreateDbContext();
                // Group by TimelapsePath to find duplicates
                var allActivities = db.TimelineActivities.ToList();
                var duplicates = allActivities
                    .GroupBy(x => x.TimelapsePath)
                    .Where(g => g.Count() > 1)
                    .ToList();

                if (duplicates.Any())
                {
                    foreach (var group in duplicates)
                    {
                        // Keep the one with content, or the latest one
                        var keep = group
                            .OrderByDescending(x => !string.IsNullOrWhiteSpace(x.Title)) // Prefer content
                            .ThenByDescending(x => x.Id) // Then latest ID
                            .First();
                        
                        var remove = group.Where(x => x.Id != keep.Id).ToList();
                        if (remove.Any())
                        {
                            db.TimelineActivities.RemoveRange(remove);
                        }
                    }
                    db.SaveChanges();
                    Logger.Info($"Cleaned up duplicate activities for {duplicates.Count} files.");
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to cleanup duplicates: {ex.Message}");
            }
        }

        public IEnumerable<(string path, DateTimeOffset start, DateTimeOffset end)> GetChunksForDate(DateTime date)
        {
            using var db = _database.CreateDbContext();
            // Create local range from input date
            var localStart = new DateTimeOffset(date.Date, DateTimeOffset.Now.Offset);
            var localEnd = localStart.AddDays(1);

            var q = db.RecordingChunks
                .Where(r => r.StartTime >= localStart && r.StartTime < localEnd)
                .OrderBy(r => r.StartTime)
                .Select(r => new { r.FilePath, r.StartTime, r.EndTime })
                .AsEnumerable();

            foreach (var row in q)
            {
                yield return (row.FilePath, row.StartTime, row.EndTime);
            }
        }

        public (int count, TimeSpan totalDuration) GetTodayStats()
        {
            var localStart = new DateTimeOffset(DateTime.Today, DateTimeOffset.Now.Offset);
            var localEnd = localStart.AddDays(1);

            using var db = _database.CreateDbContext();
            var q = db.RecordingChunks.Where(r => r.StartTime >= localStart && r.StartTime < localEnd).ToList();
            int count = 0; TimeSpan total = TimeSpan.Zero;
            foreach (var r in q)
            {
                count++;
                var s = r.StartTime;
                var e = r.EndTime;
                var dur = e - s;
                if (dur > TimeSpan.Zero) total += dur;
            }
            return (count, total);
        }

        // The user's database schema does not include a 'metrics' table. Provide stubs for compatibility.
        public int GetIdleDeletedCount(DateTime date)
        {
            // Not tracked in this schema
            return 0;
        }

        public void IncrementIdleDeleted(DateTime date)
        {
            // No-op for this schema
        }

        // Get chunks that are not yet covered by any timeline activity
        public List<RecordingChunkEntity> GetUnanalyzedChunks(DateTime date)
        {
            using var db = _database.CreateDbContext();
            
            var localStart = new DateTimeOffset(date.Date, DateTimeOffset.Now.Offset);
            var localEnd = localStart.AddDays(1);

            // Get all chunks for the day
            var chunks = db.RecordingChunks
                .AsNoTracking()
                .Where(r => r.StartTime >= localStart && r.StartTime < localEnd)
                .OrderBy(r => r.StartTime)
                .ToList();

            // Get all existing activities
            var activityRanges = db.TimelineActivities
                .AsNoTracking()
                .Where(a => a.StartTime >= localStart && a.StartTime < localEnd)
                .OrderBy(a => a.StartTime)
                .Select(a => new { a.StartTime, a.EndTime })
                .ToList();

            // Filter out chunks already covered by an activity (two-pointer sweep; both lists are ordered)
            var result = new List<RecordingChunkEntity>(chunks.Count);
            int j = 0;
            for (int i = 0; i < chunks.Count; i++)
            {
                var t = chunks[i].StartTime;
                var e = chunks[i].EndTime;

                while (j < activityRanges.Count && activityRanges[j].EndTime <= t)
                {
                    j++;
                }

                // Check overlap instead of just strict containment of StartTime
                // A chunk is considered covered if it overlaps significantly with an existing activity
                // Or simply if its StartTime is within an activity range.
                // The issue: if activity covers [17:00, 17:10) and chunk is [17:05, 17:06), it is covered.
                // But if next chunk is [17:10, 17:11), activity ends at 17:10 (exclusive usually if we talk about durations, but let's check logic)
                
                // Original logic: t >= act.StartTime && t < act.EndTime. 
                // Using strict inequality for EndTime is correct if EndTime is exclusive.
                
                var covered = j < activityRanges.Count && t >= activityRanges[j].StartTime && t < activityRanges[j].EndTime;
                if (!covered) result.Add(chunks[i]);
            }

            return result;
        }

        public void DeleteActivity(string timelapsePath)
        {
            try
            {
                using var db = _database.CreateDbContext();
                var activity = db.TimelineActivities.FirstOrDefault(t => t.TimelapsePath == timelapsePath);
                if (activity != null)
                {
                    db.TimelineActivities.Remove(activity);
                    db.SaveChanges();
                }
                
                // Also try to remove the recording chunk if it exists
                var chunk = db.RecordingChunks.FirstOrDefault(r => r.FilePath == timelapsePath);
                if (chunk != null)
                {
                    db.RecordingChunks.Remove(chunk);
                    db.SaveChanges();
                }

                // Optionally delete the file? 
                // For now, let's keep the file or maybe delete it. 
                // Usually "Delete" in UI implies deleting the record. 
                // If we want to save space, we should delete the file.
                if (File.Exists(timelapsePath))
                {
                    try { File.Delete(timelapsePath); } catch { }
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to delete activity: {ex.Message}");
            }
        }

        public IEnumerable<TimelineActivity> GetActivitiesForDate(DateTime date)
        {
            using var db = _database.CreateDbContext();
            // date.Date is 00:00:00, but it has Unspecified Kind if coming from DateTime.Today usually. 
            // DateTimeOffset.Now.Offset gives local offset.
            // If date is Unspecified, constructor DateTimeOffset(date, offset) assumes date is in that offset.
            // If date is Local, it works.
            
            var localStart = new DateTimeOffset(date.Date, DateTimeOffset.Now.Offset);
            var localEnd = localStart.AddDays(1);

            // Log for debugging timezone issues
            // Logger.Info($"GetActivitiesForDate: {date} -> {localStart} (Offset: {localStart.Offset})");

            var entities = db.TimelineActivities
                .AsNoTracking()
                .Include(a => a.Category)
                .Where(a => a.StartTime >= localStart && a.StartTime < localEnd)
                .OrderBy(a => a.StartTime)
                .ToList();

            return _mapper.EntityListToModelList(entities);
        }

        public IEnumerable<TimelineActivity> GetActivities(DateTime start, DateTime end)
        {
            using var db = _database.CreateDbContext();
            // Assuming start/end are Local if unspecified
            var s = start.Kind == DateTimeKind.Utc ? new DateTimeOffset(start) : new DateTimeOffset(start, DateTimeOffset.Now.Offset);
            var e = end.Kind == DateTimeKind.Utc ? new DateTimeOffset(end) : new DateTimeOffset(end, DateTimeOffset.Now.Offset);

            var entities = db.TimelineActivities
                .AsNoTracking()
                .Include(a => a.Category)
                .Where(a => a.StartTime >= s && a.StartTime < e)
                .OrderBy(a => a.StartTime)
                .ToList();

            return _mapper.EntityListToModelList(entities);
        }

        public DailySummaryEntity? GetDailySummary(DateTimeOffset date)
        {
            using var db = _database.CreateDbContext();
            // Normalize to midnight just in case, preserving offset
            var target = new DateTimeOffset(date.Date, date.Offset);
            return db.DailySummaries.AsNoTracking().FirstOrDefault(d => d.Date == target);
        }

        // Insert or update a daily summary record for the specified date
        public void SaveDailySummary(DateTimeOffset date, string? aiSummary, string? userNotes, 
            int? totalMinutes = null, int? productiveMinutes = null, int? activityCount = null, string? topCategory = null)
        {
            try
            {
                using var db = _database.CreateDbContext();
                // Normalize to midnight
                var target = new DateTimeOffset(date.Date, date.Offset);
                var existing = db.DailySummaries.FirstOrDefault(d => d.Date == target);
                if (existing != null)
                {
                    if (aiSummary != null) existing.AiSummary = aiSummary;
                    if (userNotes != null) existing.UserNotes = userNotes;
                    if (totalMinutes.HasValue) existing.TotalMinutes = totalMinutes.Value;
                    if (productiveMinutes.HasValue) existing.ProductiveMinutes = productiveMinutes.Value;
                    if (activityCount.HasValue) existing.ActivityCount = activityCount.Value;
                    if (topCategory != null) existing.TopCategory = topCategory;
                    
                    db.DailySummaries.Update(existing);
                }
                else
                {
                    var entity = new DailySummaryEntity
                    {
                        Date = target,
                        AiSummary = aiSummary,
                        UserNotes = userNotes,
                        TotalMinutes = totalMinutes,
                        ProductiveMinutes = productiveMinutes,
                        ActivityCount = activityCount,
                        TopCategory = topCategory
                    };
                    db.DailySummaries.Add(entity);
                }
                db.SaveChanges();
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to save daily summary: {ex.Message}");
            }
        }

        // Update TimelineActivityEntity.Summary by timelapse path
        public void UpdateActivitySummaryByPath(string timelapsePath, string summary)
        {
            try
            {
                using var db = _database.CreateDbContext();
                var entity = db.TimelineActivities.FirstOrDefault(t => t.TimelapsePath == timelapsePath);
                if (entity != null)
                {
                    entity.Summary = summary;
                    db.TimelineActivities.Update(entity);
                    db.SaveChanges();
                }
            }
            catch { }
        }

        // Save full analysis (title, summary, category) for an activity by timelapse path
        // If timelapsePath is null/empty, creates a new activity record without linking to a specific file (for grouped activities)
        public void SaveActivityAnalysis(string? timelapsePath, string title, string summary, string categoryName, DateTimeOffset? start = null, DateTimeOffset? end = null,
            string? tags = null, int? productivityScore = null, string? projectName = null, string? appNames = null, string? windowTitle = null)
        {
            try
            {
                using var db = _database.CreateDbContext();

                // Ensure category exists or create
                int? categoryId = null;
                if (!string.IsNullOrWhiteSpace(categoryName))
                {
                    var cat = db.TimelineCategories.FirstOrDefault(c => c.Name == categoryName);
                    if (cat == null)
                    {
                        cat = new TimelineCategoryEntity
                        {
                            Name = categoryName,
                            Color = string.Empty,
                            Icon = null
                        };
                        db.TimelineCategories.Add(cat);
                        db.SaveChanges();
                    }
                    categoryId = cat.Id;
                }

                TimelineActivityEntity? entity = null;
                if (!string.IsNullOrEmpty(timelapsePath))
                {
                    entity = db.TimelineActivities.FirstOrDefault(t => t.TimelapsePath == timelapsePath);
                }

                if (entity != null)
                {
                    entity.Title = title ?? entity.Title;
                    entity.Summary = summary ?? entity.Summary;
                    entity.CategoryId = categoryId ?? entity.CategoryId;
                    
                    if (tags != null) entity.Tags = tags;
                    if (productivityScore.HasValue) entity.ProductivityScore = productivityScore;
                    if (projectName != null) entity.ProjectName = projectName;
                    if (appNames != null) entity.AppNames = appNames;
                    if (windowTitle != null) entity.WindowTitle = windowTitle;

                    db.TimelineActivities.Update(entity);
                }
                else if (start.HasValue && end.HasValue)
                {
                    entity = new TimelineActivityEntity
                    {
                        TimelapsePath = timelapsePath ?? string.Empty, // Can be empty for grouped chunks
                        StartTime = start.Value,
                        EndTime = end.Value,
                        Title = title ?? "未命名活动",
                        Summary = summary ?? "",
                        CategoryId = categoryId,
                        Tags = tags,
                        ProductivityScore = productivityScore,
                        ProjectName = projectName,
                        AppNames = appNames,
                        WindowTitle = windowTitle
                    };
                    db.TimelineActivities.Add(entity);
                }
                
                db.SaveChanges();
            }
            catch (Exception ex)
            {
                Logger.Error($"SaveActivityAnalysis failed: {ex}");
            }
        }

        public void BackupDatabase(string destinationPath)
        {
            try
            {
                var dir = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                // If DB runs in memory, checkpoint first so the disk file is up-to-date.
                try { _database.CheckpointToDisk(); } catch { }
                
                // Use SqliteConnection to perform online backup if possible, or just file copy
                // File copy is simplest but requires no locks.
                // Let's try file copy first.
                File.Copy(_dbPath, destinationPath, true);
            }
            catch (Exception ex)
            {
                Logger.Error($"Backup failed: {ex.Message}");
                throw;
            }
        }

        public void ImportDatabase(string sourcePath)
        {
            try
            {
                // Clear connection pools to release file locks
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                
                File.Copy(sourcePath, _dbPath, true);

                // If DB runs in memory, reload it from disk.
                try { _database.ReloadFromDisk(); } catch { }
            }
            catch (Exception ex)
            {
                Logger.Error($"Import failed: {ex.Message}");
                throw;
            }
        }
    }
}

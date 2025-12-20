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

        // baseDir optional; default to executable 'data' folder
        public StorageService(string? baseDir = null, ActivityMapper? mapper = null)
        {
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                AppPaths.MigrateIfNeeded();
                baseDir = AppPaths.DataDir;
            }

            Directory.CreateDirectory(baseDir);
            _baseDir = baseDir;
            _dbPath = Path.Combine(baseDir, "DayflowSharp.db");
            
            // Fallback if mapper not provided
            _mapper = mapper ?? new ActivityMapper();

            // ensure database and tables exist via EF migrations-style EnsureCreated
            using (var db = new AppDbContext(baseDir))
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

        public void SaveChunkRecord(string filePath, DateTime start, DateTime end)
        {
            using var db = new AppDbContext(_baseDir);
            var entity = new RecordingChunkEntity
            {
                FilePath = filePath,
                StartTime = start,
                EndTime = end,
                CreatedAt = DateTime.UtcNow
            };
            db.RecordingChunks.Add(entity);
            db.SaveChanges();
            
            // Note: We no longer create TimelineActivityEntity here. 
            // Analysis service will group chunks and create activities later.
        }

        public void CleanupOldRecordings(int retentionDays, string chunksBaseDir)
        {
            // Delete chunk folders older than retention (same as before)
            try
            {
                if (Directory.Exists(chunksBaseDir))
                {
                    foreach (var dir in Directory.GetDirectories(chunksBaseDir))
                    {
                        var name = Path.GetFileName(dir);
                        if (DateTime.TryParseExact(name, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var folderDate))
                        {
                            if ((DateTime.Today - folderDate.Date).TotalDays > retentionDays)
                            {
                                try { Directory.Delete(dir, true); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }

            // Prune DB records whose files no longer exist
            try
            {
                using var db = new AppDbContext(_baseDir);
                var toDelete = db.RecordingChunks.Where(r => !File.Exists(r.FilePath)).ToList();
                if (toDelete.Any())
                {
                    db.RecordingChunks.RemoveRange(toDelete);
                    db.SaveChanges();
                }
            }
            catch { }
        }

        public void CleanupDuplicates()
        {
            try
            {
                using var db = new AppDbContext(_baseDir);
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

        public IEnumerable<(string path, DateTime start, DateTime end)> GetChunksForDate(DateTime date)
        {
            using var db = new AppDbContext(_baseDir);
            var dayStart = date.Date;
            var dayEnd = date.Date.AddDays(1);

            var q = db.RecordingChunks
                .Where(r => r.StartTime >= dayStart && r.StartTime < dayEnd)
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
            var date = DateTime.Today;
            using var db = new AppDbContext(_baseDir);
            var q = db.RecordingChunks.Where(r => r.StartTime >= date && r.StartTime < date.AddDays(1)).ToList();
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
            using var db = new AppDbContext(_baseDir);
            var dayStart = date.Date;
            var dayEnd = date.Date.AddDays(1);

            // Get all chunks for the day
            var chunks = db.RecordingChunks
                .Where(r => r.StartTime >= dayStart && r.StartTime < dayEnd)
                .OrderBy(r => r.StartTime)
                .ToList();

            // Get all existing activities
            var activities = db.TimelineActivities
                .Where(a => a.StartTime >= dayStart && a.StartTime < dayEnd)
                .ToList();

            // Filter out chunks that are already covered by an activity
            // A chunk is covered if its StartTime is within an activity's range
            var unanalyzed = new List<RecordingChunkEntity>();
            foreach (var chunk in chunks)
            {
                bool covered = activities.Any(a => chunk.StartTime >= a.StartTime && chunk.StartTime < a.EndTime);
                if (!covered)
                {
                    unanalyzed.Add(chunk);
                }
            }

            return unanalyzed;
        }

        public void DeleteActivity(string timelapsePath)
        {
            try
            {
                using var db = new AppDbContext(_baseDir);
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
            using var db = new AppDbContext(_baseDir);
            var dayStart = date.Date;
            var dayEnd = date.Date.AddDays(1);

            var entities = db.TimelineActivities
                .Include(a => a.Category)
                .Where(a => a.StartTime >= dayStart && a.StartTime < dayEnd)
                .OrderBy(a => a.StartTime)
                .ToList();

            return _mapper.EntityListToModelList(entities);
        }

        public IEnumerable<TimelineActivity> GetActivities(DateTime start, DateTime end)
        {
            using var db = new AppDbContext(_baseDir);
            var entities = db.TimelineActivities
                .Include(a => a.Category)
                .Where(a => a.StartTime >= start && a.StartTime < end)
                .OrderBy(a => a.StartTime)
                .ToList();

            return _mapper.EntityListToModelList(entities);
        }

        public DailySummaryEntity? GetDailySummary(DateTime date)
        {
            using var db = new AppDbContext(_baseDir);
            return db.DailySummaries.FirstOrDefault(d => d.Date == date.Date);
        }

        // Insert or update a daily summary record for the specified date
        public void SaveDailySummary(DateTime date, string? aiSummary, string? userNotes, 
            int? totalMinutes = null, int? productiveMinutes = null, int? activityCount = null, string? topCategory = null)
        {
            try
            {
                using var db = new AppDbContext(_baseDir);
                var day = date.Date;
                var existing = db.DailySummaries.FirstOrDefault(d => d.Date == day);
                if (existing != null)
                {
                    if (aiSummary != null) existing.AiSummary = aiSummary;
                    if (userNotes != null) existing.UserNotes = userNotes;
                    if (totalMinutes.HasValue) existing.TotalMinutes = totalMinutes.Value;
                    if (productiveMinutes.HasValue) existing.ProductiveMinutes = productiveMinutes.Value;
                    if (activityCount.HasValue) existing.ActivityCount = activityCount.Value;
                    if (topCategory != null) existing.TopCategory = topCategory;
                    
                    existing.UpdatedAt = DateTime.UtcNow;
                    db.DailySummaries.Update(existing);
                }
                else
                {
                    var entity = new DailySummaryEntity
                    {
                        Date = day,
                        AiSummary = aiSummary,
                        UserNotes = userNotes,
                        TotalMinutes = totalMinutes,
                        ProductiveMinutes = productiveMinutes,
                        ActivityCount = activityCount,
                        TopCategory = topCategory,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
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
                using var db = new AppDbContext(_baseDir);
                var entity = db.TimelineActivities.FirstOrDefault(t => t.TimelapsePath == timelapsePath);
                if (entity != null)
                {
                    entity.Summary = summary;
                    entity.UpdatedAt = DateTime.UtcNow;
                    db.TimelineActivities.Update(entity);
                    db.SaveChanges();
                }
            }
            catch { }
        }

        // Save full analysis (title, summary, category) for an activity by timelapse path
        // If timelapsePath is null/empty, creates a new activity record without linking to a specific file (for grouped activities)
        public void SaveActivityAnalysis(string? timelapsePath, string title, string summary, string categoryName, DateTime? start = null, DateTime? end = null,
            string? tags = null, int? productivityScore = null, string? projectName = null, string? appNames = null)
        {
            try
            {
                using var db = new AppDbContext(_baseDir);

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
                            Icon = null,
                            CreatedAt = DateTime.UtcNow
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

                    entity.UpdatedAt = DateTime.UtcNow;
                    db.TimelineActivities.Update(entity);
                }
                else if (start.HasValue && end.HasValue)
                {
                    // Create new grouped activity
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
                        CreatedAt = DateTime.UtcNow
                    };
                    db.TimelineActivities.Add(entity);
                }
                
                db.SaveChanges();
            }
            catch { }
        }

        public void BackupDatabase(string destinationPath)
        {
            try
            {
                var dir = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                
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
            }
            catch (Exception ex)
            {
                Logger.Error($"Import failed: {ex.Message}");
                throw;
            }
        }
    }
}

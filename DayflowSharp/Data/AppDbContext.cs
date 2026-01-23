using Microsoft.EntityFrameworkCore;
using DayflowSharp.Models;
using System.IO;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System;

namespace DayflowSharp.Data
{
    public class AppDbContext : DbContext
    {
        private readonly string _dbPath;
        public DbSet<TimelineActivityEntity> TimelineActivities { get; set; } = null!;
        public DbSet<TimelineCategoryEntity> TimelineCategories { get; set; } = null!;
        public DbSet<RecordingChunkEntity> RecordingChunks { get; set; } = null!;
        public DbSet<DailySummaryEntity> DailySummaries { get; set; } = null!;

        public AppDbContext(string baseDir)
        {
            Directory.CreateDirectory(baseDir);
            _dbPath = Path.Combine(baseDir, "DayflowSharp.db");
        }

        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
            _dbPath = string.Empty;
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (optionsBuilder.IsConfigured) return;
            if (!string.IsNullOrWhiteSpace(_dbPath))
            {
                optionsBuilder.UseSqlite($"Data Source={_dbPath}");
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var dateTimeConverter = new ValueConverter<DateTime, string>(
                v => v.ToString("o"),
                v => DateTime.Parse(v)
            );

            var dateTimeOffsetConverter = new ValueConverter<DateTimeOffset, string>(
                v => v.ToString("o"),
                v => DateTimeOffset.Parse(v)
            );

            modelBuilder.Entity<TimelineActivityEntity>(b =>
            {
                b.ToTable("timeline_activities");
                b.HasKey(e => e.Id);
                b.Property(e => e.StartTime).HasColumnName("start_time").HasConversion(dateTimeOffsetConverter);
                b.Property(e => e.EndTime).HasColumnName("end_time").HasConversion(dateTimeOffsetConverter);
                b.Property(e => e.Title).HasColumnName("title");
                b.Property(e => e.Summary).HasColumnName("summary");
                b.Property(e => e.CategoryId).HasColumnName("category_id");
                b.Property(e => e.TimelapsePath).HasColumnName("timelapse_path");
                
                b.Property(e => e.Tags).HasColumnName("tags");
                b.Property(e => e.ProductivityScore).HasColumnName("productivity_score");
                b.Property(e => e.ProjectName).HasColumnName("project_name");
                b.Property(e => e.AppNames).HasColumnName("app_names");
                b.Property(e => e.WindowTitle).HasColumnName("window_title");

                b.Property(e => e.CreatedAt).HasColumnName("created_at").HasConversion(dateTimeOffsetConverter);
                b.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasConversion(dateTimeOffsetConverter);
            });

            modelBuilder.Entity<TimelineCategoryEntity>(b =>
            {
                b.ToTable("timeline_categories");
                b.HasKey(e => e.Id);
                b.Property(e => e.Name).HasColumnName("name");
                b.Property(e => e.Color).HasColumnName("color");
                b.Property(e => e.Icon).HasColumnName("icon");
                b.Property(e => e.CreatedAt).HasColumnName("created_at").HasConversion(dateTimeOffsetConverter);
            });

            modelBuilder.Entity<RecordingChunkEntity>(b =>
            {
                b.ToTable("recording_chunks");
                b.HasKey(e => e.Id);
                b.Property(e => e.StartTime).HasColumnName("start_time").HasConversion(dateTimeOffsetConverter);
                b.Property(e => e.EndTime).HasColumnName("end_time").HasConversion(dateTimeOffsetConverter);
                b.Property(e => e.FilePath).HasColumnName("file_path");
                b.Property(e => e.DisplayId).HasColumnName("display_id");
                b.Property(e => e.FileSize).HasColumnName("file_size");
                b.Property(e => e.CreatedAt).HasColumnName("created_at").HasConversion(dateTimeOffsetConverter);
                b.Property(e => e.WindowTitle).HasColumnName("window_title");
                b.Property(e => e.ProcessName).HasColumnName("process_name");
            });

            modelBuilder.Entity<DailySummaryEntity>(b =>
            {
                b.ToTable("daily_summaries");
                b.HasKey(e => e.Id);
                b.Property(e => e.Date).HasColumnName("date"); // Using default date converter or implicit is fine, or explicit dateTimeConverter
                b.Property(e => e.AiSummary).HasColumnName("ai_summary");
                b.Property(e => e.UserNotes).HasColumnName("user_notes");
                b.Property(e => e.TotalMinutes).HasColumnName("total_minutes");
                b.Property(e => e.ProductiveMinutes).HasColumnName("productive_minutes");
                b.Property(e => e.ActivityCount).HasColumnName("activity_count");
                b.Property(e => e.TopCategory).HasColumnName("top_category");
                b.Property(e => e.CreatedAt).HasColumnName("created_at").HasConversion(dateTimeOffsetConverter);
                b.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasConversion(dateTimeOffsetConverter);
            });
        }
    }
}

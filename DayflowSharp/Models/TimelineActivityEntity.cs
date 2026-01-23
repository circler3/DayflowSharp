using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DayflowSharp.Models
{
    public class TimelineActivityEntity
    {
        [Key]
        public long Id { get; set; }
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Summary { get; set; }
        public int? CategoryId { get; set; }
        
        [ForeignKey("CategoryId")]
        public virtual TimelineCategoryEntity? Category { get; set; }

        [NotMapped]
        public string CategoryNameSafe => Category?.Name ?? string.Empty;

        [NotMapped]
        public string CategoryColorSafe => Category?.Color ?? string.Empty;

        [NotMapped]
        public string TimelapsePathSafe => TimelapsePath ?? string.Empty;

        [NotMapped]
        public string SummarySafe => Summary ?? string.Empty;

        [NotMapped]
        public string TagsSafe => Tags ?? string.Empty;

        [NotMapped]
        public int ProductivityScoreSafe => ProductivityScore ?? 0;

        [NotMapped]
        public string ProjectNameSafe => ProjectName ?? string.Empty;

        [NotMapped]
        public string AppNamesSafe => AppNames ?? string.Empty;

        [NotMapped]
        public string WindowTitleSafe => WindowTitle ?? string.Empty;

        public string? TimelapsePath { get; set; }
        
        // New structured data fields
        public string? Tags { get; set; } // JSON array or comma-separated
        public int? ProductivityScore { get; set; } // 1-10
        public string? ProjectName { get; set; }
        public string? AppNames { get; set; } // JSON array or comma-separated
        public string? WindowTitle { get; set; } // Main window title

        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}

using System;
using System.ComponentModel.DataAnnotations;

namespace DayflowSharp.Models
{
    public class DailySummaryEntity
    {
        [Key]
        public long Id { get; set; }
        public DateTime Date { get; set; }
        public string? AiSummary { get; set; }
        public string? UserNotes { get; set; }
        public int? TotalMinutes { get; set; }
        public int? ProductiveMinutes { get; set; }
        public int? ActivityCount { get; set; }
        public string? TopCategory { get; set; }
        public DateTimeOffset? CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}

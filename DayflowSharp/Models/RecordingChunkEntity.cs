using System;
using System.ComponentModel.DataAnnotations;

namespace DayflowSharp.Models
{
    public class RecordingChunkEntity
    {
        [Key]
        public long Id { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public string FilePath { get; set; } = string.Empty;
        public int? DisplayId { get; set; }
        public long? FileSize { get; set; }
        public DateTime? CreatedAt { get; set; }

        public string? WindowTitle { get; set; }
        public string? ProcessName { get; set; }
    }
}

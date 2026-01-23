using System;
using System.ComponentModel.DataAnnotations;

namespace DayflowSharp.Models
{
    public class TimelineCategoryEntity
    {
        [Key]
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public string? Icon { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }
}

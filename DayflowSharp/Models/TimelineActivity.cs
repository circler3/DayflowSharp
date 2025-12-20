using System;

namespace DayflowSharp.Models
{
    public class TimelineActivity
    {
        public string Path { get; set; } = string.Empty;
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        // original Category field kept for backward compatibility (can store id or name)
        public string Category { get; set; } = string.Empty;

        // New fields populated from timeline_categories
        public string CategoryName { get; set; } = string.Empty;

        public string Tags { get; set; } = string.Empty;
        public int ProductivityScore { get; set; }
        public string ProjectName { get; set; } = string.Empty;
        public string AppNames { get; set; } = string.Empty;

        private string _categoryColor = string.Empty;
        public string CategoryColor 
        { 
            get => string.IsNullOrWhiteSpace(_categoryColor) ? "#DDDDDD" : _categoryColor; 
            set => _categoryColor = value; 
        }
    }
}

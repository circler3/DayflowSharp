using Riok.Mapperly.Abstractions;
using DayflowSharp.Models;
using System.Collections.Generic;

namespace DayflowSharp.Mappers
{
    [Mapper]
    public partial class ActivityMapper
    {
        [MapProperty(nameof(TimelineActivityEntity.TimelapsePathSafe), nameof(TimelineActivity.Path))]
        [MapProperty(nameof(TimelineActivityEntity.StartTime), nameof(TimelineActivity.Start))]
        [MapProperty(nameof(TimelineActivityEntity.EndTime), nameof(TimelineActivity.End))]
        [MapProperty(nameof(TimelineActivityEntity.CategoryNameSafe), nameof(TimelineActivity.Category))]
        [MapProperty(nameof(TimelineActivityEntity.CategoryNameSafe), nameof(TimelineActivity.CategoryName))]
        [MapProperty(nameof(TimelineActivityEntity.CategoryColorSafe), nameof(TimelineActivity.CategoryColor))]
        [MapProperty(nameof(TimelineActivityEntity.SummarySafe), nameof(TimelineActivity.Summary))]
        [MapProperty(nameof(TimelineActivityEntity.TagsSafe), nameof(TimelineActivity.Tags))]
        [MapProperty(nameof(TimelineActivityEntity.ProductivityScoreSafe), nameof(TimelineActivity.ProductivityScore))]
        [MapProperty(nameof(TimelineActivityEntity.ProjectNameSafe), nameof(TimelineActivity.ProjectName))]
        [MapProperty(nameof(TimelineActivityEntity.AppNamesSafe), nameof(TimelineActivity.AppNames))]
        [MapProperty(nameof(TimelineActivityEntity.WindowTitleSafe), nameof(TimelineActivity.WindowTitle))]
        // Display-only properties
        [MapperIgnoreTarget(nameof(TimelineActivity.MergedPaths))]
        // Ignore source properties that are not mapped
        [MapperIgnoreSource(nameof(TimelineActivityEntity.Id))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.CategoryId))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.CreatedAt))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.UpdatedAt))]
        // Mapped via *Safe computed properties
        [MapperIgnoreSource(nameof(TimelineActivityEntity.TimelapsePath))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.Summary))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.Tags))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.ProductivityScore))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.ProjectName))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.AppNames))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.WindowTitle))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.Category))]
        public partial TimelineActivity EntityToModel(TimelineActivityEntity entity);

        public partial IEnumerable<TimelineActivity> EntityListToModelList(IEnumerable<TimelineActivityEntity> entities);
    }
}

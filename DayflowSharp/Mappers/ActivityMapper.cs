using Riok.Mapperly.Abstractions;
using DayflowSharp.Models;
using System.Collections.Generic;

namespace DayflowSharp.Mappers
{
    [Mapper]
    public partial class ActivityMapper
    {
        [MapProperty(nameof(TimelineActivityEntity.TimelapsePath), nameof(TimelineActivity.Path))]
        [MapProperty(nameof(TimelineActivityEntity.StartTime), nameof(TimelineActivity.Start))]
        [MapProperty(nameof(TimelineActivityEntity.EndTime), nameof(TimelineActivity.End))]
        [MapProperty(nameof(TimelineActivityEntity.Category.Name), nameof(TimelineActivity.CategoryName))]
        [MapProperty(nameof(TimelineActivityEntity.Category.Color), nameof(TimelineActivity.CategoryColor))]
        // Display-only properties
        [MapperIgnoreTarget(nameof(TimelineActivity.MergedPaths))]
        // Ignore source properties that are not mapped
        [MapperIgnoreSource(nameof(TimelineActivityEntity.Id))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.CategoryId))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.CreatedAt))]
        [MapperIgnoreSource(nameof(TimelineActivityEntity.UpdatedAt))]
        public partial TimelineActivity EntityToModel(TimelineActivityEntity entity);

        public partial IEnumerable<TimelineActivity> EntityListToModelList(IEnumerable<TimelineActivityEntity> entities);
    }
}

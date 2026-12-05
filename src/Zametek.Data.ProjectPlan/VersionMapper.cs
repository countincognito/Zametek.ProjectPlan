using Riok.Mapperly.Abstractions;
using Zametek.Common.ProjectPlan;

namespace Zametek.Data.ProjectPlan
{
    // Deep cloning is on because a property whose type is the same on both sides of a
    // version - a List of activity ids, of edge ids, of file paths - is otherwise
    // assigned across rather than copied, and the converted model turns out to be
    // holding the very lists the version it was converted from is holding. Nothing
    // depends on that today only because the intermediate versions in a conversion
    // chain are thrown away immediately; it is not a property worth relying on.
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.None, UseDeepCloning = true)]
    public partial class VersionMapper
    {
        // Files before v0.3.0 hold their dates and times without an offset from UTC, so upgrading one has to say where
        // they are: in the time zone a mapper is given, which for an upgrade is the zone of the clock it runs by. A
        // mapper given none reads them in the machine's.
        private readonly TimeZoneInfo m_LocalTimeZone;

        public VersionMapper()
            : this(TimeZoneInfo.Local)
        {
        }

        public VersionMapper(TimeZoneInfo localTimeZone)
        {
            ArgumentNullException.ThrowIfNull(localTimeZone);
            m_LocalTimeZone = localTimeZone;
        }

        public static string FromNullableToDefault(string? src)
            => src is null ? string.Empty : src;

        public static v0_1_0.EventModel FromNullableToDefault(v0_1_0.EventModel? src)
            => src is null ? new() : src;

        // ---------------------------------------------------------------------
        // v0.1.0 <-> Current
        // ---------------------------------------------------------------------

        public partial v0_1_0.ActivityEdgeModel FromCurrentToV0_1_0(ActivityEdgeModel src);

        [MapProperty(
            nameof(v0_1_0.ActivityEdgeModel.Content),
            nameof(ActivityEdgeModel.Content),
            Use = nameof(ActivityModelFromV0_1_0ToCurrentDisallowNull))]
        public partial ActivityEdgeModel FromV0_1_0ToCurrent(v0_1_0.ActivityEdgeModel src);

        public ActivityModel ActivityModelFromV0_1_0ToCurrentDisallowNull(v0_1_0.ActivityModel? src)
            => src is null ? new() : FromV0_1_0ToCurrent(src);

        public partial v0_1_0.ActivityModel FromCurrentToV0_1_0(ActivityModel src);
        public static DateTime FromCurrentToV0_1_0(DateTimeOffset value)
            => value.LocalDateTime; // or .UtcDateTime / .DateTime depending on your semantics

        public partial ActivityModel FromV0_1_0ToCurrent(v0_1_0.ActivityModel src);

        public partial v0_1_0.ActivityNodeModel FromCurrentToV0_1_0(ActivityNodeModel src);
        public partial ActivityNodeModel FromV0_1_0ToCurrent(v0_1_0.ActivityNodeModel src);

        public partial v0_1_0.ScheduledActivityModel FromCurrentToV0_1_0(ScheduledActivityModel src);
        public partial ScheduledActivityModel FromV0_1_0ToCurrent(v0_1_0.ScheduledActivityModel src);

        public partial v0_1_0.DependentActivityModel FromCurrentToV0_1_0(DependentActivityModel src);
        public partial DependentActivityModel FromV0_1_0ToCurrent(v0_1_0.DependentActivityModel src);

        public partial v0_1_0.ColorFormatModel FromCurrentToV0_1_0(ColorFormatModel src);
        public partial ColorFormatModel FromV0_1_0ToCurrent(v0_1_0.ColorFormatModel src);

        public partial v0_1_0.EdgeDashStyle FromCurrentToV0_1_0(EdgeDashStyle src);
        public partial EdgeDashStyle FromV0_1_0ToCurrent(v0_1_0.EdgeDashStyle src);

        public partial v0_1_0.EdgeType FromCurrentToV0_1_0(EdgeType src);
        public partial EdgeType FromV0_1_0ToCurrent(v0_1_0.EdgeType src);

        public partial v0_1_0.EdgeTypeFormatModel FromCurrentToV0_1_0(EdgeTypeFormatModel src);
        public partial EdgeTypeFormatModel FromV0_1_0ToCurrent(v0_1_0.EdgeTypeFormatModel src);

        public partial v0_1_0.EdgeWeightStyle FromCurrentToV0_1_0(EdgeWeightStyle src);
        public partial EdgeWeightStyle FromV0_1_0ToCurrent(v0_1_0.EdgeWeightStyle src);

        public partial v0_1_0.EventEdgeModel FromCurrentToV0_1_0(EventEdgeModel src);

        [MapProperty(
            nameof(v0_1_0.EventEdgeModel.Content),
            nameof(EventEdgeModel.Content),
            Use = nameof(EventModelFromV0_1_0ToCurrentDisallowNull))]
        public partial EventEdgeModel FromV0_1_0ToCurrent(v0_1_0.EventEdgeModel src);

        public EventModel EventModelFromV0_1_0ToCurrentDisallowNull(v0_1_0.EventModel? src)
            => src is null ? new() : FromV0_1_0ToCurrent(src);

        public partial v0_1_0.EventModel FromCurrentToV0_1_0(EventModel src);
        public partial EventModel FromV0_1_0ToCurrent(v0_1_0.EventModel src);

        public partial v0_1_0.EventNodeModel FromCurrentToV0_1_0(EventNodeModel src);
        public partial EventNodeModel FromV0_1_0ToCurrent(v0_1_0.EventNodeModel src);

        public partial v0_1_0.ArrowGraphModel FromCurrentToV0_1_0(ArrowGraphModel src);
        public partial ArrowGraphModel FromV0_1_0ToCurrent(v0_1_0.ArrowGraphModel src);

        public partial v0_1_0.VertexGraphModel FromCurrentToV0_1_0(VertexGraphModel src);
        public partial VertexGraphModel FromV0_1_0ToCurrent(v0_1_0.VertexGraphModel src);

        public partial v0_1_0.ResourceModel FromCurrentToV0_1_0(ResourceModel src);

        [MapProperty(
            nameof(v0_1_0.ResourceModel.ColorFormat),
            nameof(ResourceModel.ColorFormat),
            Use = nameof(ColorFormatModelFromV0_1_0ToCurrentDisallowNull))]
        public partial ResourceModel FromV0_1_0ToCurrent(v0_1_0.ResourceModel src);

        public ColorFormatModel ColorFormatModelFromV0_1_0ToCurrentDisallowNull(v0_1_0.ColorFormatModel? src)
            => src is null ? new() : FromV0_1_0ToCurrent(src);

        public partial v0_1_0.ResourceScheduleModel FromCurrentToV0_1_0(ResourceScheduleModel src);

        [MapProperty(
            nameof(v0_1_0.ResourceScheduleModel.Resource),
            nameof(ResourceScheduleModel.Resource),
            Use = nameof(ResourceModelFromV0_1_0ToCurrentDisallowNull))]
        public partial ResourceScheduleModel FromV0_1_0ToCurrent(v0_1_0.ResourceScheduleModel src);

        public ResourceModel ResourceModelFromV0_1_0ToCurrentDisallowNull(v0_1_0.ResourceModel? src)
            => src is null ? new() : FromV0_1_0ToCurrent(src);

        public partial v0_1_0.ActivitySeverityModel FromCurrentToV0_1_0(ActivitySeverityModel src);
        public partial ActivitySeverityModel FromV0_1_0ToCurrent(v0_1_0.ActivitySeverityModel src);

        public partial v0_1_0.ArrowGraphSettingsModel FromCurrentToV0_1_0(GraphSettingsModel src);
        public partial GraphSettingsModel FromV0_1_0ToCurrent(v0_1_0.ArrowGraphSettingsModel src);

        public partial v0_1_0.ResourceSettingsModel FromCurrentToV0_1_0(ResourceSettingsModel src);
        public partial ResourceSettingsModel FromV0_1_0ToCurrent(v0_1_0.ResourceSettingsModel src);


        // ---------------------------------------------------------------------
        // v0.2.1 <-> Current
        // ---------------------------------------------------------------------

        public partial v0_2_1.ActivityEdgeModel FromCurrentToV0_2_1(ActivityEdgeModel src);

        [MapProperty(
            nameof(v0_2_1.ActivityEdgeModel.Content),
            nameof(ActivityEdgeModel.Content),
            Use = nameof(ActivityModelFromV0_2_1ToCurrentDisallowNull))]
        public partial ActivityEdgeModel FromV0_2_1ToCurrent(v0_2_1.ActivityEdgeModel src);

        public ActivityModel ActivityModelFromV0_2_1ToCurrentDisallowNull(v0_2_1.ActivityModel? src)
            => src is null ? new() : FromV0_2_1ToCurrent(src);

        public partial v0_2_1.ActivityModel FromCurrentToV0_2_1(ActivityModel src);
        public partial ActivityModel FromV0_2_1ToCurrent(v0_2_1.ActivityModel src);

        public partial v0_2_1.ActivityNodeModel FromCurrentToV0_2_1(ActivityNodeModel src);
        public partial ActivityNodeModel FromV0_2_1ToCurrent(v0_2_1.ActivityNodeModel src);

        public partial v0_2_1.ScheduledActivityModel FromCurrentToV0_2_1(ScheduledActivityModel src);
        public partial ScheduledActivityModel FromV0_2_1ToCurrent(v0_2_1.ScheduledActivityModel src);

        public partial v0_2_1.DependentActivityModel FromCurrentToV0_2_1(DependentActivityModel src);
        public partial DependentActivityModel FromV0_2_1ToCurrent(v0_2_1.DependentActivityModel src);

        public partial v0_2_1.ArrowGraphModel FromCurrentToV0_2_1(ArrowGraphModel src);
        public partial ArrowGraphModel FromV0_2_1ToCurrent(v0_2_1.ArrowGraphModel src);

        public partial v0_2_1.GraphCompilationModel FromCurrentToV0_2_1(GraphCompilationModel src);
        public partial GraphCompilationModel FromV0_2_1ToCurrent(v0_2_1.GraphCompilationModel src);

        public partial v0_2_1.VertexGraphModel FromCurrentToV0_2_1(VertexGraphModel src);
        public partial VertexGraphModel FromV0_2_1ToCurrent(v0_2_1.VertexGraphModel src);

        public partial v0_2_1.ResourceModel FromCurrentToV0_2_1(ResourceModel src);
        public partial ResourceModel FromV0_2_1ToCurrent(v0_2_1.ResourceModel src);

        public partial v0_2_1.ResourceScheduleModel FromCurrentToV0_2_1(ResourceScheduleModel src);

        [MapProperty(
            nameof(v0_2_1.ResourceScheduleModel.Resource),
            nameof(ResourceScheduleModel.Resource),
            Use = nameof(ResourceModelFromV0_2_1ToCurrentDisallowNull))]
        public partial ResourceScheduleModel FromV0_2_1ToCurrent(v0_2_1.ResourceScheduleModel src);

        public ResourceModel ResourceModelFromV0_2_1ToCurrentDisallowNull(v0_2_1.ResourceModel? src)
            => src is null ? new() : FromV0_2_1ToCurrent(src);

        // ---------------------------------------------------------------------
        // v0.1.0 <-> v0.2.1
        // ---------------------------------------------------------------------

        public partial v0_2_1.ActivityEdgeModel FromV0_1_0ToV0_2_1(v0_1_0.ActivityEdgeModel src);
        public partial v0_1_0.ActivityEdgeModel FromV0_2_1ToV0_1_0(v0_2_1.ActivityEdgeModel src);

        public partial v0_2_1.ActivityModel FromV0_1_0ToV0_2_1(v0_1_0.ActivityModel src);
        public partial v0_1_0.ActivityModel FromV0_2_1ToV0_1_0(v0_2_1.ActivityModel src);

        public partial v0_2_1.ActivityNodeModel FromV0_1_0ToV0_2_1(v0_1_0.ActivityNodeModel src);
        public partial v0_1_0.ActivityNodeModel FromV0_2_1ToV0_1_0(v0_2_1.ActivityNodeModel src);

        public partial v0_2_1.ScheduledActivityModel FromV0_1_0ToV0_2_1(v0_1_0.ScheduledActivityModel src);
        public partial v0_1_0.ScheduledActivityModel FromV0_2_1ToV0_1_0(v0_2_1.ScheduledActivityModel src);

        public partial v0_2_1.DependentActivityModel FromV0_1_0ToV0_2_1(v0_1_0.DependentActivityModel src);
        public partial v0_1_0.DependentActivityModel FromV0_2_1ToV0_1_0(v0_2_1.DependentActivityModel src);

        public partial v0_2_1.ArrowGraphModel FromV0_1_0ToV0_2_1(v0_1_0.ArrowGraphModel src);
        public partial v0_1_0.ArrowGraphModel FromV0_2_1ToV0_1_0(v0_2_1.ArrowGraphModel src);

        public partial v0_2_1.VertexGraphModel FromV0_1_0ToV0_2_1(v0_1_0.VertexGraphModel src);
        public partial v0_1_0.VertexGraphModel FromV0_2_1ToV0_1_0(v0_2_1.VertexGraphModel src);

        public partial v0_2_1.ResourceModel FromV0_1_0ToV0_2_1(v0_1_0.ResourceModel src);
        public partial v0_1_0.ResourceModel FromV0_2_1ToV0_1_0(v0_2_1.ResourceModel src);

        public partial v0_2_1.ResourceScheduleModel FromV0_1_0ToV0_2_1(v0_1_0.ResourceScheduleModel src);
        public partial v0_1_0.ResourceScheduleModel FromV0_2_1ToV0_1_0(v0_2_1.ResourceScheduleModel src);


        // ---------------------------------------------------------------------
        // v0.3.0 <-> Current
        // ---------------------------------------------------------------------

        public partial v0_3_0.ActivitySeverityModel FromCurrentToV0_3_0(ActivitySeverityModel src);
        public partial ActivitySeverityModel FromV0_3_0ToCurrent(v0_3_0.ActivitySeverityModel src);

        public partial v0_3_0.ActivityEdgeModel FromCurrentToV0_3_0(ActivityEdgeModel src);
        public partial ActivityEdgeModel FromV0_3_0ToCurrent(v0_3_0.ActivityEdgeModel src);

        public partial v0_3_0.ActivityNodeModel FromCurrentToV0_3_0(ActivityNodeModel src);
        public partial ActivityNodeModel FromV0_3_0ToCurrent(v0_3_0.ActivityNodeModel src);

        public partial v0_3_0.ActivityModel FromCurrentToV0_3_0(ActivityModel src);
        public partial ActivityModel FromV0_3_0ToCurrent(v0_3_0.ActivityModel src);

        public partial v0_3_0.TrackerModel FromCurrentToV0_3_0(ActivityTrackerModel src);
        public partial ActivityTrackerModel FromV0_3_0ToCurrent(v0_3_0.TrackerModel src);

        public partial v0_3_0.DependentActivityModel FromCurrentToV0_3_0(DependentActivityModel src);
        public partial DependentActivityModel FromV0_3_0ToCurrent(v0_3_0.DependentActivityModel src);

        public partial v0_3_0.EventNodeModel FromCurrentToV0_3_0(EventNodeModel src);
        public partial EventNodeModel FromV0_3_0ToCurrent(v0_3_0.EventNodeModel src);

        public partial v0_3_0.ArrowGraphModel FromCurrentToV0_3_0(ArrowGraphModel src);
        public partial ArrowGraphModel FromV0_3_0ToCurrent(v0_3_0.ArrowGraphModel src);

        public partial v0_3_0.GraphCompilationErrorModel FromCurrentToV0_3_0(GraphCompilationErrorModel src);
        public partial GraphCompilationErrorModel FromV0_3_0ToCurrent(v0_3_0.GraphCompilationErrorModel src);

        public partial v0_3_0.GraphCompilationModel FromCurrentToV0_3_0(GraphCompilationModel src);
        public partial GraphCompilationModel FromV0_3_0ToCurrent(v0_3_0.GraphCompilationModel src);

        public partial v0_3_0.ResourceModel FromCurrentToV0_3_0(ResourceModel src);
        public partial ResourceModel FromV0_3_0ToCurrent(v0_3_0.ResourceModel src);

        public partial v0_3_0.ResourceScheduleModel FromCurrentToV0_3_0(ResourceScheduleModel src);
        public partial ResourceScheduleModel FromV0_3_0ToCurrent(v0_3_0.ResourceScheduleModel src);

        public partial v0_3_0.ProjectModel FromCurrentToV0_3_0(ProjectScenarioModel src);
        public partial ProjectScenarioModel FromV0_3_0ToCurrent(v0_3_0.ProjectModel src);


        // ---------------------------------------------------------------------
        // v0.2.1 <-> v0.3.0
        // ---------------------------------------------------------------------

        [MapProperty(
            nameof(v0_2_1.ActivityEdgeModel.Content),
            nameof(v0_3_0.ActivityEdgeModel.Content),
            Use = nameof(ActivityModelFromV0_2_1ToV0_3_0DisallowNull))]
        public partial v0_3_0.ActivityEdgeModel FromV0_2_1ToV0_3_0(v0_2_1.ActivityEdgeModel src);

        public v0_3_0.ActivityModel ActivityModelFromV0_2_1ToV0_3_0DisallowNull(v0_2_1.ActivityModel? src)
            => src is null ? new() : FromV0_2_1ToV0_3_0(src);

        // Every date and time a file before v0.3.0 holds becomes one with an offset here - the project's start, and each
        // activity's earliest start and latest finish. A time written without an offset is read in this mapper's time
        // zone, at the offset the zone has on that date rather than today. A time written with one was read by the JSON
        // reader as the same instant in the machine's zone, so it stays that instant, shown in this zone's offset. A time
        // written in UTC stays in UTC.
        public DateTimeOffset FromV0_2_1ToV0_3_0(DateTime value)
            => value.Kind switch
            {
                DateTimeKind.Utc => new DateTimeOffset(value),
                DateTimeKind.Local => TimeZoneInfo.ConvertTime(new DateTimeOffset(value), m_LocalTimeZone),
                _ => new DateTimeOffset(value, m_LocalTimeZone.GetUtcOffset(value)),
            };

        public partial v0_2_1.ActivityEdgeModel FromV0_3_0ToV0_2_1(v0_3_0.ActivityEdgeModel src);

        public partial v0_3_0.ActivityNodeModel FromV0_2_1ToV0_3_0(v0_2_1.ActivityNodeModel src);
        public partial v0_2_1.ActivityNodeModel FromV0_3_0ToV0_2_1(v0_3_0.ActivityNodeModel src);

        public partial v0_3_0.ActivityModel FromV0_2_1ToV0_3_0(v0_2_1.ActivityModel src);
        public partial v0_2_1.ActivityModel FromV0_3_0ToV0_2_1(v0_3_0.ActivityModel src);

        public partial v0_3_0.DependentActivityModel FromV0_2_1ToV0_3_0(v0_2_1.DependentActivityModel src);
        public partial v0_2_1.DependentActivityModel FromV0_3_0ToV0_2_1(v0_3_0.DependentActivityModel src);

        public partial v0_3_0.ArrowGraphModel FromV0_2_1ToV0_3_0(v0_2_1.ArrowGraphModel src);

        public partial v0_3_0.EventNodeModel FromV0_1_0ToV0_3_0(v0_1_0.EventNodeModel src);

        public partial v0_2_1.ArrowGraphModel FromV0_3_0ToV0_2_1(v0_3_0.ArrowGraphModel src);

        public partial v0_3_0.ResourceModel FromV0_2_1ToV0_3_0(v0_2_1.ResourceModel src);

        public static v0_1_0.ColorFormatModel FromV0_2_1ToV0_3_0(v0_1_0.ColorFormatModel? src)
            => src is null ? new() : src;

        public v0_3_0.ResourceModel FromV0_2_1NullableToV0_3_0(v0_2_1.ResourceModel? src)
            => src is null ? new() : FromV0_2_1ToV0_3_0(src);

        public partial v0_2_1.ResourceModel FromV0_3_0ToV0_2_1(v0_3_0.ResourceModel src);

        public partial v0_3_0.ResourceScheduleModel FromV0_2_1ToV0_3_0(v0_2_1.ResourceScheduleModel src);
        public partial v0_2_1.ResourceScheduleModel FromV0_3_0ToV0_2_1(v0_3_0.ResourceScheduleModel src);


        // ---------------------------------------------------------------------
        // v0.3.1 <-> Current and v0.3.0
        // ---------------------------------------------------------------------

        public partial v0_3_1.GraphCompilationModel FromCurrentToV0_3_1(GraphCompilationModel src);
        public partial GraphCompilationModel FromV0_3_1ToCurrent(v0_3_1.GraphCompilationModel src);

        public partial v0_3_1.GraphCompilationModel FromV0_3_0ToV0_3_1(v0_3_0.GraphCompilationModel src);
        public partial v0_3_0.GraphCompilationModel FromV0_3_1ToV0_3_0(v0_3_1.GraphCompilationModel src);

        public partial v0_3_1.ResourceModel FromCurrentToV0_3_1(ResourceModel src);
        public partial ResourceModel FromV0_3_1ToCurrent(v0_3_1.ResourceModel src);

        public partial v0_3_1.ResourceModel FromV0_1_0ToV0_3_1(v0_1_0.ResourceModel src);
        public partial v0_1_0.ResourceModel FromV0_3_1ToV0_1_0(v0_3_1.ResourceModel src);

        public partial v0_3_1.ResourceModel FromV0_3_0ToV0_3_1(v0_3_0.ResourceModel src);
        public partial v0_3_0.ResourceModel FromV0_3_1ToV0_3_0(v0_3_1.ResourceModel src);

        public partial v0_3_1.ResourceScheduleModel FromCurrentToV0_3_1(ResourceScheduleModel src);
        public partial ResourceScheduleModel FromV0_3_1ToCurrent(v0_3_1.ResourceScheduleModel src);

        public partial v0_3_1.ResourceScheduleModel FromV0_3_0ToV0_3_1(v0_3_0.ResourceScheduleModel src);
        public partial v0_3_0.ResourceScheduleModel FromV0_3_1ToV0_3_0(v0_3_1.ResourceScheduleModel src);

        public partial v0_3_1.ResourceSettingsModel FromCurrentToV0_3_1(ResourceSettingsModel src);
        public partial ResourceSettingsModel FromV0_3_1ToCurrent(v0_3_1.ResourceSettingsModel src);

        public partial v0_3_1.ResourceSettingsModel FromV0_1_0ToV0_3_1(v0_1_0.ResourceSettingsModel src);
        public partial v0_1_0.ResourceSettingsModel FromV0_3_1ToV0_1_0(v0_3_1.ResourceSettingsModel src);

        public partial v0_3_1.ProjectModel FromCurrentToV0_3_1(ProjectScenarioModel src);
        public partial ProjectScenarioModel FromV0_3_1ToCurrent(v0_3_1.ProjectModel src);


        // ---------------------------------------------------------------------
        // v0.3.2 <-> Current and v0.3.0/0.3.1
        // ---------------------------------------------------------------------

        public partial v0_3_2.ActivityEdgeModel FromCurrentToV0_3_2(ActivityEdgeModel src);
        public partial ActivityEdgeModel FromV0_3_2ToCurrent(v0_3_2.ActivityEdgeModel src);

        public partial v0_3_2.ActivityEdgeModel FromV0_3_0ToV0_3_2(v0_3_0.ActivityEdgeModel src);
        public partial v0_3_0.ActivityEdgeModel FromV0_3_2ToV0_3_0(v0_3_2.ActivityEdgeModel src);

        public partial v0_3_2.ActivityModel FromCurrentToV0_3_2(ActivityModel src);
        public partial ActivityModel FromV0_3_2ToCurrent(v0_3_2.ActivityModel src);

        public partial v0_3_2.ActivityModel FromV0_3_0ToV0_3_2(v0_3_0.ActivityModel src);
        public partial v0_3_0.ActivityModel FromV0_3_2ToV0_3_0(v0_3_2.ActivityModel src);

        public partial v0_3_2.ActivityNodeModel FromCurrentToV0_3_2(ActivityNodeModel src);
        public partial ActivityNodeModel FromV0_3_2ToCurrent(v0_3_2.ActivityNodeModel src);

        public partial v0_3_2.ActivityNodeModel FromV0_3_0ToV0_3_2(v0_3_0.ActivityNodeModel src);
        public partial v0_3_0.ActivityNodeModel FromV0_3_2ToV0_3_0(v0_3_2.ActivityNodeModel src);

        public partial v0_3_2.ArrowGraphModel FromCurrentToV0_3_2(ArrowGraphModel src);
        public partial ArrowGraphModel FromV0_3_2ToCurrent(v0_3_2.ArrowGraphModel src);

        public partial v0_3_2.ArrowGraphModel FromV0_3_0ToV0_3_2(v0_3_0.ArrowGraphModel src);
        public partial v0_3_0.ArrowGraphModel FromV0_3_2ToV0_3_0(v0_3_2.ArrowGraphModel src);

        public partial v0_3_2.DependentActivityModel FromCurrentToV0_3_2(DependentActivityModel src);
        public partial DependentActivityModel FromV0_3_2ToCurrent(v0_3_2.DependentActivityModel src);

        public partial v0_3_2.DependentActivityModel FromV0_3_0ToV0_3_2(v0_3_0.DependentActivityModel src);
        public partial v0_3_0.DependentActivityModel FromV0_3_2ToV0_3_0(v0_3_2.DependentActivityModel src);

        public partial v0_3_2.GraphCompilationModel FromCurrentToV0_3_2(GraphCompilationModel src);
        public partial GraphCompilationModel FromV0_3_2ToCurrent(v0_3_2.GraphCompilationModel src);

        public partial v0_3_2.GraphCompilationModel FromV0_3_1ToV0_3_2(v0_3_1.GraphCompilationModel src);
        public partial v0_3_1.GraphCompilationModel FromV0_3_2ToV0_3_1(v0_3_2.GraphCompilationModel src);

        public partial v0_3_2.ResourceModel FromCurrentToV0_3_2(ResourceModel src);
        public partial ResourceModel FromV0_3_2ToCurrent(v0_3_2.ResourceModel src);

        public partial v0_3_2.ResourceModel FromV0_3_1ToV0_3_2(v0_3_1.ResourceModel src);
        public partial v0_3_1.ResourceModel FromV0_3_2ToV0_3_1(v0_3_2.ResourceModel src);

        public partial v0_3_2.ResourceScheduleModel FromCurrentToV0_3_2(ResourceScheduleModel src);
        public partial ResourceScheduleModel FromV0_3_2ToCurrent(v0_3_2.ResourceScheduleModel src);

        public partial v0_3_2.ResourceScheduleModel FromV0_3_1ToV0_3_2(v0_3_1.ResourceScheduleModel src);
        public partial v0_3_1.ResourceScheduleModel FromV0_3_2ToV0_3_1(v0_3_2.ResourceScheduleModel src);

        public partial v0_3_2.ResourceSettingsModel FromCurrentToV0_3_2(ResourceSettingsModel src);
        public partial ResourceSettingsModel FromV0_3_2ToCurrent(v0_3_2.ResourceSettingsModel src);

        public partial v0_3_2.ResourceSettingsModel FromV0_3_1ToV0_3_2(v0_3_1.ResourceSettingsModel src);
        public partial v0_3_1.ResourceSettingsModel FromV0_3_2ToV0_3_1(v0_3_2.ResourceSettingsModel src);

        public partial v0_3_2.WorkStreamModel FromCurrentToV0_3_2(WorkStreamModel src);
        public partial WorkStreamModel FromV0_3_2ToCurrent(v0_3_2.WorkStreamModel src);

        public partial v0_3_2.WorkStreamSettingsModel FromCurrentToV0_3_2(WorkStreamSettingsModel src);
        public partial WorkStreamSettingsModel FromV0_3_2ToCurrent(v0_3_2.WorkStreamSettingsModel src);

        public partial v0_3_2.ProjectModel FromCurrentToV0_3_2(ProjectScenarioModel src);
        public partial ProjectScenarioModel FromV0_3_2ToCurrent(v0_3_2.ProjectModel src);


        // ---------------------------------------------------------------------
        // v0.4.0 <-> Current and v0.3.2
        // ---------------------------------------------------------------------

        public partial v0_4_0.ActivityEdgeModel FromCurrentToV0_4_0(ActivityEdgeModel src);
        public partial ActivityEdgeModel FromV0_4_0ToCurrent(v0_4_0.ActivityEdgeModel src);

        public partial v0_4_0.ActivityEdgeModel FromV0_3_2ToV0_4_0(v0_3_2.ActivityEdgeModel src);
        public partial v0_3_2.ActivityEdgeModel FromV0_4_0ToV0_3_2(v0_4_0.ActivityEdgeModel src);

        public partial v0_4_0.ActivityModel FromCurrentToV0_4_0(ActivityModel src);
        public partial ActivityModel FromV0_4_0ToCurrent(v0_4_0.ActivityModel src);

        public partial v0_4_0.ActivityModel FromV0_3_2ToV0_4_0(v0_3_2.ActivityModel src);
        public partial v0_3_2.ActivityModel FromV0_4_0ToV0_3_2(v0_4_0.ActivityModel src);

        public partial v0_4_0.ActivityNodeModel FromCurrentToV0_4_0(ActivityNodeModel src);
        public partial ActivityNodeModel FromV0_4_0ToCurrent(v0_4_0.ActivityNodeModel src);

        public partial v0_4_0.ActivityNodeModel FromV0_3_2ToV0_4_0(v0_3_2.ActivityNodeModel src);
        public partial v0_3_2.ActivityNodeModel FromV0_4_0ToV0_3_2(v0_4_0.ActivityNodeModel src);

        public partial v0_4_0.ActivityTrackerModel FromCurrentToV0_4_0(ActivityTrackerModel src);
        public partial ActivityTrackerModel FromV0_4_0ToCurrent(v0_4_0.ActivityTrackerModel src);

        public partial v0_4_0.ActivityTrackerModel FromV0_3_0ToV0_4_0(v0_3_0.TrackerModel src);
        public partial v0_3_0.TrackerModel FromV0_4_0ToV0_3_0(v0_4_0.ActivityTrackerModel src);

        public partial v0_4_0.DependentActivityModel FromCurrentToV0_4_0(DependentActivityModel src);
        public partial DependentActivityModel FromV0_4_0ToCurrent(v0_4_0.DependentActivityModel src);

        public partial v0_4_0.DependentActivityModel FromV0_3_2ToV0_4_0(v0_3_2.DependentActivityModel src);
        public partial v0_3_2.DependentActivityModel FromV0_4_0ToV0_3_2(v0_4_0.DependentActivityModel src);

        public partial v0_4_0.ScheduledActivityModel FromCurrentToV0_4_0(ScheduledActivityModel src);
        public partial ScheduledActivityModel FromV0_4_0ToCurrent(v0_4_0.ScheduledActivityModel src);

        public partial v0_4_0.ScheduledActivityModel FromV0_2_1ToV0_4_0(v0_2_1.ScheduledActivityModel src);
        public partial v0_2_1.ScheduledActivityModel FromV0_4_0ToV0_2_1(v0_4_0.ScheduledActivityModel src);

        public partial v0_4_0.ArrowGraphModel FromCurrentToV0_4_0(ArrowGraphModel src);
        public partial ArrowGraphModel FromV0_4_0ToCurrent(v0_4_0.ArrowGraphModel src);

        public partial v0_4_0.ArrowGraphModel FromV0_3_2ToV0_4_0(v0_3_2.ArrowGraphModel src);
        public partial v0_3_2.ArrowGraphModel FromV0_4_0ToV0_3_2(v0_4_0.ArrowGraphModel src);

        public partial v0_4_0.GraphCompilationModel FromCurrentToV0_4_0(GraphCompilationModel src);
        public partial GraphCompilationModel FromV0_4_0ToCurrent(v0_4_0.GraphCompilationModel src);

        public partial v0_4_0.GraphCompilationModel FromV0_3_2ToV0_4_0(v0_3_2.GraphCompilationModel src);
        public partial v0_3_2.GraphCompilationModel FromV0_4_0ToV0_3_2(v0_4_0.GraphCompilationModel src);

        public partial v0_4_0.ResourceModel FromCurrentToV0_4_0(ResourceModel src);
        public partial ResourceModel FromV0_4_0ToCurrent(v0_4_0.ResourceModel src);

        public partial v0_4_0.ResourceModel FromV0_3_2ToV0_4_0(v0_3_2.ResourceModel src);
        public partial v0_3_2.ResourceModel FromV0_4_0ToV0_3_2(v0_4_0.ResourceModel src);

        public partial v0_4_0.ResourceScheduleModel FromCurrentToV0_4_0(ResourceScheduleModel src);
        public partial ResourceScheduleModel FromV0_4_0ToCurrent(v0_4_0.ResourceScheduleModel src);

        public partial v0_4_0.ResourceScheduleModel FromV0_3_2ToV0_4_0(v0_3_2.ResourceScheduleModel src);
        public partial v0_3_2.ResourceScheduleModel FromV0_4_0ToV0_3_2(v0_4_0.ResourceScheduleModel src);

        public partial v0_4_0.ResourceSettingsModel FromCurrentToV0_4_0(ResourceSettingsModel src);
        public partial ResourceSettingsModel FromV0_4_0ToCurrent(v0_4_0.ResourceSettingsModel src);

        public partial v0_4_0.ResourceSettingsModel FromV0_3_2ToV0_4_0(v0_3_2.ResourceSettingsModel src);
        public partial v0_3_2.ResourceSettingsModel FromV0_4_0ToV0_3_2(v0_4_0.ResourceSettingsModel src);

        public partial v0_4_0.ResourceTrackerModel FromCurrentToV0_4_0(ResourceTrackerModel src);
        public partial ResourceTrackerModel FromV0_4_0ToCurrent(v0_4_0.ResourceTrackerModel src);

        public partial v0_4_0.ResourceActivityTrackerModel FromCurrentToV0_4_0(ResourceActivityTrackerModel src);
        public partial ResourceActivityTrackerModel FromV0_4_0ToCurrent(v0_4_0.ResourceActivityTrackerModel src);

        public partial v0_4_0.DisplaySettingsModel FromCurrentToV0_4_0(ProjectScenarioDisplaySettingsModel src);
        public partial ProjectScenarioDisplaySettingsModel FromV0_4_0ToCurrent(v0_4_0.DisplaySettingsModel src);

        public partial v0_4_0.ProjectModel FromCurrentToV0_4_0(ProjectScenarioModel src);
        public partial ProjectScenarioModel FromV0_4_0ToCurrent(v0_4_0.ProjectModel src);


        // ---------------------------------------------------------------------
        // v0.4.1 <-> Current and v0.4.0
        // ---------------------------------------------------------------------

        public partial v0_4_1.DisplaySettingsModel FromCurrentToV0_4_1(ProjectScenarioDisplaySettingsModel src);
        public partial ProjectScenarioDisplaySettingsModel FromV0_4_1ToCurrent(v0_4_1.DisplaySettingsModel src);

        public partial v0_4_1.DisplaySettingsModel FromV0_4_0ToV0_4_1(v0_4_0.DisplaySettingsModel src);
        public partial v0_4_0.DisplaySettingsModel FromV0_4_1ToV0_4_0(v0_4_1.DisplaySettingsModel src);

        public partial v0_4_1.ProjectModel FromCurrentToV0_4_1(ProjectScenarioModel src);
        public partial ProjectScenarioModel FromV0_4_1ToCurrent(v0_4_1.ProjectModel src);

        public partial v0_4_1.ProjectModel FromV0_4_0ToV0_4_1(v0_4_0.ProjectModel src);
        public partial v0_4_0.ProjectModel FromV0_4_1ToV0_4_0(v0_4_1.ProjectModel src);

        public partial v0_4_1.AppSettingsModel FromCurrentToV0_4_1(AppSettingsModel src);
        public partial AppSettingsModel FromV0_4_1ToCurrent(v0_4_1.AppSettingsModel src);


        // ---------------------------------------------------------------------
        // v0.4.2 <-> Current and v0.4.0/0.4.1
        // ---------------------------------------------------------------------

        public partial v0_4_2.DependentActivityModel FromCurrentToV0_4_2(DependentActivityModel src);
        public partial DependentActivityModel FromV0_4_2ToCurrent(v0_4_2.DependentActivityModel src);

        public partial v0_4_2.DependentActivityModel FromV0_4_0ToV0_4_2(v0_4_0.DependentActivityModel src);
        public partial v0_4_0.DependentActivityModel FromV0_4_2ToV0_4_0(v0_4_2.DependentActivityModel src);

        public partial v0_4_2.GraphCompilationModel FromCurrentToV0_4_2(GraphCompilationModel src);
        public partial GraphCompilationModel FromV0_4_2ToCurrent(v0_4_2.GraphCompilationModel src);

        public partial v0_4_2.GraphCompilationModel FromV0_4_0ToV0_4_2(v0_4_0.GraphCompilationModel src);
        public partial v0_4_0.GraphCompilationModel FromV0_4_2ToV0_4_0(v0_4_2.GraphCompilationModel src);

        public partial v0_4_2.ProjectModel FromCurrentToV0_4_2(ProjectScenarioModel src);
        public partial ProjectScenarioModel FromV0_4_2ToCurrent(v0_4_2.ProjectModel src);

        public partial v0_4_2.ProjectModel FromV0_4_1ToV0_4_2(v0_4_1.ProjectModel src);
        public partial v0_4_1.ProjectModel FromV0_4_2ToV0_4_1(v0_4_2.ProjectModel src);


        // ---------------------------------------------------------------------
        // v0.4.3 <-> Current and v0.4.2/0.4.0
        // ---------------------------------------------------------------------

        public partial v0_4_3.DependentActivityModel FromCurrentToV0_4_3(DependentActivityModel src);
        public partial DependentActivityModel FromV0_4_3ToCurrent(v0_4_3.DependentActivityModel src);

        public partial v0_4_3.DependentActivityModel FromV0_4_2ToV0_4_3(v0_4_2.DependentActivityModel src);
        public partial v0_4_2.DependentActivityModel FromV0_4_3ToV0_4_2(v0_4_3.DependentActivityModel src);

        public partial v0_4_3.GraphCompilationModel FromCurrentToV0_4_3(GraphCompilationModel src);
        public partial GraphCompilationModel FromV0_4_3ToCurrent(v0_4_3.GraphCompilationModel src);

        public partial v0_4_3.GraphCompilationModel FromV0_4_2ToV0_4_3(v0_4_2.GraphCompilationModel src);
        public partial v0_4_2.GraphCompilationModel FromV0_4_3ToV0_4_2(v0_4_3.GraphCompilationModel src);

        public partial v0_4_3.ResourceScheduleModel FromCurrentToV0_4_3(ResourceScheduleModel src);
        public partial ResourceScheduleModel FromV0_4_3ToCurrent(v0_4_3.ResourceScheduleModel src);

        public partial v0_4_3.ResourceScheduleModel FromV0_4_0ToV0_4_3(v0_4_0.ResourceScheduleModel src);
        public partial v0_4_0.ResourceScheduleModel FromV0_4_3ToV0_4_0(v0_4_3.ResourceScheduleModel src);

        public partial v0_4_3.ProjectModel FromCurrentToV0_4_3(ProjectScenarioModel src);
        public partial ProjectScenarioModel FromV0_4_3ToCurrent(v0_4_3.ProjectModel src);

        public partial v0_4_3.ProjectModel FromV0_4_2ToV0_4_3(v0_4_2.ProjectModel src);
        public partial v0_4_2.ProjectModel FromV0_4_3ToV0_4_2(v0_4_3.ProjectModel src);


        // ---------------------------------------------------------------------
        // v0.4.4 <-> Current and v0.4.0/0.4.1/0.4.3
        // ---------------------------------------------------------------------

        public partial v0_4_4.ActivityModel FromCurrentToV0_4_4(ActivityModel src);
        public partial ActivityModel FromV0_4_4ToCurrent(v0_4_4.ActivityModel src);

        public partial v0_4_4.ActivityModel FromV0_4_0ToV0_4_4(v0_4_0.ActivityModel src);
        public partial v0_4_0.ActivityModel FromV0_4_4ToV0_4_0(v0_4_4.ActivityModel src);

        public partial v0_4_4.ScheduledActivityModel FromCurrentToV0_4_4(ScheduledActivityModel src);
        public partial ScheduledActivityModel FromV0_4_4ToCurrent(v0_4_4.ScheduledActivityModel src);

        public partial v0_4_4.ScheduledActivityModel FromV0_4_0ToV0_4_4(v0_4_0.ScheduledActivityModel src);
        public partial v0_4_0.ScheduledActivityModel FromV0_4_4ToV0_4_0(v0_4_4.ScheduledActivityModel src);

        public partial v0_4_4.DependentActivityModel FromCurrentToV0_4_4(DependentActivityModel src);
        public partial DependentActivityModel FromV0_4_4ToCurrent(v0_4_4.DependentActivityModel src);

        public partial v0_4_4.DependentActivityModel FromV0_4_3ToV0_4_4(v0_4_3.DependentActivityModel src);
        public partial v0_4_3.DependentActivityModel FromV0_4_4ToV0_4_3(v0_4_4.DependentActivityModel src);

        public partial v0_4_4.GraphCompilationModel FromCurrentToV0_4_4(GraphCompilationModel src);
        public partial GraphCompilationModel FromV0_4_4ToCurrent(v0_4_4.GraphCompilationModel src);

        public partial v0_4_4.GraphCompilationModel FromV0_4_3ToV0_4_4(v0_4_3.GraphCompilationModel src);
        public partial v0_4_3.GraphCompilationModel FromV0_4_4ToV0_4_3(v0_4_4.GraphCompilationModel src);

        public partial v0_4_4.ResourceModel FromCurrentToV0_4_4(ResourceModel src);
        public partial ResourceModel FromV0_4_4ToCurrent(v0_4_4.ResourceModel src);

        public partial v0_4_4.ResourceModel FromV0_4_0ToV0_4_4(v0_4_0.ResourceModel src);
        public partial v0_4_0.ResourceModel FromV0_4_4ToV0_4_0(v0_4_4.ResourceModel src);

        public partial v0_4_4.ResourceScheduleModel FromCurrentToV0_4_4(ResourceScheduleModel src);
        public partial ResourceScheduleModel FromV0_4_4ToCurrent(v0_4_4.ResourceScheduleModel src);

        public partial v0_4_4.ResourceScheduleModel FromV0_4_3ToV0_4_4(v0_4_3.ResourceScheduleModel src);
        public partial v0_4_3.ResourceScheduleModel FromV0_4_4ToV0_4_3(v0_4_4.ResourceScheduleModel src);

        public partial v0_4_4.AppSettingsModel FromCurrentToV0_4_4(AppSettingsModel src);
        public partial AppSettingsModel FromV0_4_4ToCurrent(v0_4_4.AppSettingsModel src);

        public partial v0_4_4.AppSettingsModel FromV0_4_1ToV0_4_4(v0_4_1.AppSettingsModel src);
        public partial v0_4_1.AppSettingsModel FromV0_4_4ToV0_4_1(v0_4_4.AppSettingsModel src);

        public partial v0_4_4.DisplaySettingsModel FromCurrentToV0_4_4(ProjectScenarioDisplaySettingsModel src);
        public partial ProjectScenarioDisplaySettingsModel FromV0_4_4ToCurrent(v0_4_4.DisplaySettingsModel src);

        public partial v0_4_4.DisplaySettingsModel FromV0_4_1ToV0_4_4(v0_4_1.DisplaySettingsModel src);
        public partial v0_4_1.DisplaySettingsModel FromV0_4_4ToV0_4_1(v0_4_4.DisplaySettingsModel src);

        public partial v0_4_4.ResourceSettingsModel FromCurrentToV0_4_4(ResourceSettingsModel src);
        public partial ResourceSettingsModel FromV0_4_4ToCurrent(v0_4_4.ResourceSettingsModel src);

        public partial v0_4_4.ResourceSettingsModel FromV0_4_0ToV0_4_4(v0_4_0.ResourceSettingsModel src);
        public partial v0_4_0.ResourceSettingsModel FromV0_4_4ToV0_4_0(v0_4_4.ResourceSettingsModel src);

        public partial v0_4_4.ProjectModel FromCurrentToV0_4_4(ProjectScenarioModel src);
        public partial ProjectScenarioModel FromV0_4_4ToCurrent(v0_4_4.ProjectModel src);

        public partial v0_4_4.ProjectModel FromV0_4_3ToV0_4_4(v0_4_3.ProjectModel src);
        public partial v0_4_3.ProjectModel FromV0_4_4ToV0_4_3(v0_4_4.ProjectModel src);


        // ---------------------------------------------------------------------
        // v0.5.0 <-> Current and v0.4.4
        // ---------------------------------------------------------------------

        public partial v0_5_0.NodeBorderDashStyle FromCurrentToV0_5_0(NodeBorderDashStyle src);
        public partial NodeBorderDashStyle FromV0_5_0ToCurrent(v0_5_0.NodeBorderDashStyle src);

        public partial v0_5_0.NodeType FromCurrentToV0_5_0(NodeType src);
        public partial NodeType FromV0_5_0ToCurrent(v0_5_0.NodeType src);

        public partial v0_5_0.NodeTypeFormatModel FromCurrentToV0_5_0(NodeTypeFormatModel src);
        public partial NodeTypeFormatModel FromV0_5_0ToCurrent(v0_5_0.NodeTypeFormatModel src);

        public partial v0_5_0.NodeBorderWeightStyle FromCurrentToV0_5_0(NodeBorderWeightStyle src);
        public partial NodeBorderWeightStyle FromV0_5_0ToCurrent(v0_5_0.NodeBorderWeightStyle src);

        public partial v0_5_0.GraphSettingsModel FromCurrentToV0_5_0(GraphSettingsModel src);
        public partial GraphSettingsModel FromV0_5_0ToCurrent(v0_5_0.GraphSettingsModel src);

        public partial v0_5_0.DisplaySettingsModel FromCurrentToV0_5_0(ProjectScenarioDisplaySettingsModel src);
        public partial ProjectScenarioDisplaySettingsModel FromV0_5_0ToCurrent(v0_5_0.DisplaySettingsModel src);

        public partial v0_5_0.DisplaySettingsModel FromV0_4_4ToV0_5_0(v0_4_4.DisplaySettingsModel src);
        public partial v0_4_4.DisplaySettingsModel FromV0_5_0ToV0_4_4(v0_5_0.DisplaySettingsModel src);

        public partial v0_5_0.ProjectModel FromCurrentToV0_5_0(ProjectScenarioModel src);
        public partial ProjectScenarioModel FromV0_5_0ToCurrent(v0_5_0.ProjectModel src);

        public partial v0_5_0.ProjectModel FromV0_4_4ToV0_5_0(v0_4_4.ProjectModel src);
        public partial v0_4_4.ProjectModel FromV0_5_0ToV0_4_4(v0_5_0.ProjectModel src);

        // The headcount is new in v0.6.2, and the metrics of v0.5.0 have none.
        [MapperIgnoreSource(nameof(MetricsModel.Headcount))]
        public partial v0_5_0.MetricsModel FromCurrentToV0_5_0(MetricsModel src);
        [MapperIgnoreTarget(nameof(MetricsModel.Headcount))]
        public partial MetricsModel FromV0_5_0ToCurrent(v0_5_0.MetricsModel src);

        public partial v0_5_0.RisksModel FromCurrentToV0_5_0(RisksModel src);
        public partial RisksModel FromV0_5_0ToCurrent(v0_5_0.RisksModel src);

        public partial v0_5_0.CostsModel FromCurrentToV0_5_0(CostsModel src);
        public partial CostsModel FromV0_5_0ToCurrent(v0_5_0.CostsModel src);

        public partial v0_5_0.BillingsModel FromCurrentToV0_5_0(BillingsModel src);
        public partial BillingsModel FromV0_5_0ToCurrent(v0_5_0.BillingsModel src);

        public partial v0_5_0.MarginsModel FromCurrentToV0_5_0(MarginsModel src);
        public partial MarginsModel FromV0_5_0ToCurrent(v0_5_0.MarginsModel src);

        public partial v0_5_0.EffortsModel FromCurrentToV0_5_0(EffortsModel src);
        public partial EffortsModel FromV0_5_0ToCurrent(v0_5_0.EffortsModel src);

        public partial v0_5_0.NetworkModel FromCurrentToV0_5_0(NetworkModel src);
        public partial NetworkModel FromV0_5_0ToCurrent(v0_5_0.NetworkModel src);


        // ---------------------------------------------------------------------
        // v0.6.0 <-> Current and v0.5.0 / v0.4.4
        // ---------------------------------------------------------------------

        public partial v0_6_0.ActivityModel FromCurrentToV0_6_0(ActivityModel src);
        public partial ActivityModel FromV0_6_0ToCurrent(v0_6_0.ActivityModel src);

        public partial v0_6_0.ActivityModel FromV0_4_4ToV0_6_0(v0_4_4.ActivityModel src);
        public partial v0_4_4.ActivityModel FromV0_6_0ToV0_4_4(v0_6_0.ActivityModel src);

        public partial v0_6_0.DependentActivityModel FromCurrentToV0_6_0(DependentActivityModel src);
        public partial DependentActivityModel FromV0_6_0ToCurrent(v0_6_0.DependentActivityModel src);

        public partial v0_6_0.DependentActivityModel FromV0_4_4ToV0_6_0(v0_4_4.DependentActivityModel src);
        public partial v0_4_4.DependentActivityModel FromV0_6_0ToV0_4_4(v0_6_0.DependentActivityModel src);

        public static NonWorkingDayMode MapUseBusinessDays(bool useBusinessDays)
            => useBusinessDays ? NonWorkingDayMode.Weekends : NonWorkingDayMode.None;

        [MapProperty(nameof(v0_5_0.DisplaySettingsModel.UseBusinessDays), nameof(v0_6_0.ProjectScenarioDisplaySettingsModel.NonWorkingDayMode), Use = nameof(MapUseBusinessDays))]
        public partial v0_6_0.ProjectScenarioDisplaySettingsModel FromV0_5_0ToV0_6_0(v0_5_0.DisplaySettingsModel src);

        public partial v0_6_0.ProjectScenarioModel FromV0_5_0ToV0_6_0(v0_5_0.ProjectModel src);
        public partial v0_5_0.ProjectModel FromV0_6_0ToV0_5_0(v0_6_0.ProjectScenarioModel src);

        // The v0.6.0 models mirror the Current models 1:1, so require every target member to be
        // mapped on both directions. The class default is RequiredMappingStrategy.None (the version
        // mappings are intentionally asymmetric); these opt-ins flag any Current/v0.6.0 property that
        // is added later but not wired through the mapper.
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_0.ProjectModel FromCurrentToV0_6_0(ProjectModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectModel FromV0_6_0ToCurrent(v0_6_0.ProjectModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_0.ProjectScenarioModel FromCurrentToV0_6_0(ProjectScenarioModel src);
        // The graph layout and the per-resource metrics are new in v0.6.1, so a v0.6.0 scenario
        // carries neither: those targets are intentionally left at their (empty) defaults - the
        // graphs fall back to a fresh layout, and the first compile populates the resource metrics.
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        [MapperIgnoreTarget(nameof(ProjectScenarioModel.ArrowGraphLayout))]
        [MapperIgnoreTarget(nameof(ProjectScenarioModel.VertexGraphLayout))]
        [MapperIgnoreTarget(nameof(ProjectScenarioModel.ResourceMetrics))]
        [MapperIgnoreTarget(nameof(ProjectScenarioModel.SimulationSettings))]
        [MapperIgnoreTarget(nameof(ProjectScenarioModel.SimulationSummary))]
        [MapperIgnoreTarget(nameof(ProjectScenarioModel.EffectiveProjectStart))]
        public partial ProjectScenarioModel FromV0_6_0ToCurrent(v0_6_0.ProjectScenarioModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_0.ProjectScenarioNodeModel FromCurrentToV0_6_0(ProjectScenarioNodeModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectScenarioNodeModel FromV0_6_0ToCurrent(v0_6_0.ProjectScenarioNodeModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_0.ProjectScenarioFileModel FromCurrentToV0_6_0(ProjectScenarioFileModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectScenarioFileModel FromV0_6_0ToCurrent(v0_6_0.ProjectScenarioFileModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_0.ProjectScenarioTagModel FromCurrentToV0_6_0(ProjectScenarioTagModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectScenarioTagModel FromV0_6_0ToCurrent(v0_6_0.ProjectScenarioTagModel src);

        // v0.6.0 predates the split of the scenario chart Y metric into Y1/Y2 (with per-metric
        // curve fitting and show-names flags), so the old single-Y members bridge to the Y1
        // members. The Y2 members and the derivative display flags are new in v0.6.1: they carry
        // no v0.6.0 representation, so they are dropped on the way down and intentionally left at
        // their defaults on the way up.
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        [MapProperty(nameof(ProjectDisplaySettingsModel.ScenarioChartShowNamesY1), nameof(v0_6_0.ProjectDisplaySettingsModel.ScenarioChartShowNames))]
        [MapProperty(nameof(ProjectDisplaySettingsModel.ScenarioChartTrackedMetricY1Axis), nameof(v0_6_0.ProjectDisplaySettingsModel.ScenarioChartTrackedMetricYAxis))]
        [MapProperty(nameof(ProjectDisplaySettingsModel.ScenarioChartCurveFittingTypeY1), nameof(v0_6_0.ProjectDisplaySettingsModel.ScenarioChartCurveFittingType))]
        public partial v0_6_0.ProjectDisplaySettingsModel FromCurrentToV0_6_0(ProjectDisplaySettingsModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        [MapProperty(nameof(v0_6_0.ProjectDisplaySettingsModel.ScenarioChartShowNames), nameof(ProjectDisplaySettingsModel.ScenarioChartShowNamesY1))]
        [MapProperty(nameof(v0_6_0.ProjectDisplaySettingsModel.ScenarioChartTrackedMetricYAxis), nameof(ProjectDisplaySettingsModel.ScenarioChartTrackedMetricY1Axis))]
        [MapProperty(nameof(v0_6_0.ProjectDisplaySettingsModel.ScenarioChartCurveFittingType), nameof(ProjectDisplaySettingsModel.ScenarioChartCurveFittingTypeY1))]
        [MapperIgnoreTarget(nameof(ProjectDisplaySettingsModel.ScenarioChartShowNamesY2))]
        [MapperIgnoreTarget(nameof(ProjectDisplaySettingsModel.ScenarioChartTrackedMetricY2Axis))]
        [MapperIgnoreTarget(nameof(ProjectDisplaySettingsModel.ScenarioChartCurveFittingTypeY2))]
        [MapperIgnoreTarget(nameof(ProjectDisplaySettingsModel.ScenarioChartShowDerivativeY1))]
        [MapperIgnoreTarget(nameof(ProjectDisplaySettingsModel.ScenarioChartShowDerivativeY2))]
        [MapperIgnoreTarget(nameof(ProjectDisplaySettingsModel.ScenarioChartAbsoluteCurveFittingY1))]
        [MapperIgnoreTarget(nameof(ProjectDisplaySettingsModel.ScenarioChartAbsoluteCurveFittingY2))]
        public partial ProjectDisplaySettingsModel FromV0_6_0ToCurrent(v0_6_0.ProjectDisplaySettingsModel src);

        // The recently opened project file members and the compilation timeout are new in
        // v0.6.1: they carry no v0.6.0 representation, so they are dropped on the way down and
        // intentionally left at their defaults on the way up. The same is true of the members that
        // came into v0.6.1 later: the recovery copies and the place of the main window.
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_0.AppSettingsModel FromCurrentToV0_6_0(AppSettingsModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        [MapperIgnoreTarget(nameof(AppSettingsModel.MaxRecentProjectFilePaths))]
        [MapperIgnoreTarget(nameof(AppSettingsModel.RecentProjectFilePaths))]
        [MapperIgnoreTarget(nameof(AppSettingsModel.CompilationTimeoutMilliseconds))]
        [MapperIgnoreTarget(nameof(AppSettingsModel.KeepRecoveryCopy))]
        [MapperIgnoreTarget(nameof(AppSettingsModel.MainWindowPlacement))]
        public partial AppSettingsModel FromV0_6_0ToCurrent(v0_6_0.AppSettingsModel src);

        [MapProperty(nameof(v0_4_4.AppSettingsModel.DefaultUseBusinessDays), nameof(v0_6_0.AppSettingsModel.DefaultNonWorkingDayMode), Use = nameof(MapUseBusinessDays))]
        public partial v0_6_0.AppSettingsModel FromV0_4_4ToV0_6_0(v0_4_4.AppSettingsModel src);

        public partial v0_4_4.AppSettingsModel FromV0_6_0ToV0_4_4(v0_6_0.AppSettingsModel src);


        // ---------------------------------------------------------------------
        // v0.6.1 <-> Current and v0.6.0
        // ---------------------------------------------------------------------

        public partial v0_6_1.ActivityModel FromCurrentToV0_6_1(ActivityModel src);
        public partial ActivityModel FromV0_6_1ToCurrent(v0_6_1.ActivityModel src);

        public partial v0_6_1.ActivityModel FromV0_6_0ToV0_6_1(v0_6_0.ActivityModel src);
        public partial v0_6_0.ActivityModel FromV0_6_1ToV0_6_0(v0_6_1.ActivityModel src);

        public partial v0_6_1.DependentActivityModel FromCurrentToV0_6_1(DependentActivityModel src);
        public partial DependentActivityModel FromV0_6_1ToCurrent(v0_6_1.DependentActivityModel src);

        public partial v0_6_1.DependentActivityModel FromV0_6_0ToV0_6_1(v0_6_0.DependentActivityModel src);
        public partial v0_6_0.DependentActivityModel FromV0_6_1ToV0_6_0(v0_6_1.DependentActivityModel src);

        // The v0.6.1 resource models mirror the Current models 1:1 (v0.6.1 introduced its own resource
        // types so it can persist the new ActivityAllocationType), so the Current<->v0.6.1 pair opts into
        // Target-required mapping to flag any future drift. The v0.4.4<->v0.6.1 pair (used by the
        // v0.6.0<->v0.6.1 scenario chain, where resources are still stored as v0.4.4 models) stays at the
        // class default None: v0.4.4 has no ActivityAllocationType, so that target is intentionally left
        // at its default on the way up and dropped on the way down. IsHiddenFromCharts is new in v0.6.2: a v0.6.1 resource
        // has no such switch, and so the resource is shown.
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_1.ResourceModel FromCurrentToV0_6_1(ResourceModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        [MapperIgnoreTarget(nameof(ResourceModel.IsHiddenFromCharts))]
        public partial ResourceModel FromV0_6_1ToCurrent(v0_6_1.ResourceModel src);

        public partial v0_6_1.ResourceModel FromV0_4_4ToV0_6_1(v0_4_4.ResourceModel src);
        public partial v0_4_4.ResourceModel FromV0_6_1ToV0_4_4(v0_6_1.ResourceModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_1.ResourceSettingsModel FromCurrentToV0_6_1(ResourceSettingsModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ResourceSettingsModel FromV0_6_1ToCurrent(v0_6_1.ResourceSettingsModel src);

        public partial v0_6_1.ResourceSettingsModel FromV0_4_4ToV0_6_1(v0_4_4.ResourceSettingsModel src);
        public partial v0_4_4.ResourceSettingsModel FromV0_6_1ToV0_4_4(v0_6_1.ResourceSettingsModel src);

        public partial v0_6_1.ProjectScenarioModel FromV0_6_0ToV0_6_1(v0_6_0.ProjectScenarioModel src);
        public partial v0_6_0.ProjectScenarioModel FromV0_6_1ToV0_6_0(v0_6_1.ProjectScenarioModel src);

        public partial v0_6_1.ProjectScenarioFileModel FromV0_6_0ToV0_6_1(v0_6_0.ProjectScenarioFileModel src);
        public partial v0_6_0.ProjectScenarioFileModel FromV0_6_1ToV0_6_0(v0_6_1.ProjectScenarioFileModel src);

        // The v0.6.1 models mirror the Current models 1:1, so require every target member to be
        // mapped on both directions. The class default is RequiredMappingStrategy.None (the version
        // mappings are intentionally asymmetric); these opt-ins flag any Current/v0.6.1 property that
        // is added later but not wired through the mapper.
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_1.ProjectModel FromCurrentToV0_6_1(ProjectModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectModel FromV0_6_1ToCurrent(v0_6_1.ProjectModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_1.ProjectScenarioModel FromCurrentToV0_6_1(ProjectScenarioModel src);
        // The settings of the simulation, its last result and the effective start are new in v0.6.2, so a
        // v0.6.1 scenario carries none of them: those targets are intentionally left at their defaults (the
        // default settings, no result, and no effective start, which a load calculates again).
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        [MapperIgnoreTarget(nameof(ProjectScenarioModel.SimulationSettings))]
        [MapperIgnoreTarget(nameof(ProjectScenarioModel.SimulationSummary))]
        [MapperIgnoreTarget(nameof(ProjectScenarioModel.EffectiveProjectStart))]
        public partial ProjectScenarioModel FromV0_6_1ToCurrent(v0_6_1.ProjectScenarioModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_1.ProjectScenarioFileModel FromCurrentToV0_6_1(ProjectScenarioFileModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectScenarioFileModel FromV0_6_1ToCurrent(v0_6_1.ProjectScenarioFileModel src);

        // The v0.6.1 project display settings mirror the Current model 1:1 (v0.6.1 introduced its
        // own type so it can persist the Y1/Y2 scenario chart metrics and per-metric curve fitting).
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_1.ProjectDisplaySettingsModel FromCurrentToV0_6_1(ProjectDisplaySettingsModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectDisplaySettingsModel FromV0_6_1ToCurrent(v0_6_1.ProjectDisplaySettingsModel src);

        // Upgrading from v0.6.0: the old single Y metric (its curve fitting and its show-names
        // flag) becomes Y1; the Y2 members default to None/false and the derivative display flags
        // default to false.
        [MapProperty(nameof(v0_6_0.ProjectDisplaySettingsModel.ScenarioChartShowNames), nameof(v0_6_1.ProjectDisplaySettingsModel.ScenarioChartShowNamesY1))]
        [MapProperty(nameof(v0_6_0.ProjectDisplaySettingsModel.ScenarioChartTrackedMetricYAxis), nameof(v0_6_1.ProjectDisplaySettingsModel.ScenarioChartTrackedMetricY1Axis))]
        [MapProperty(nameof(v0_6_0.ProjectDisplaySettingsModel.ScenarioChartCurveFittingType), nameof(v0_6_1.ProjectDisplaySettingsModel.ScenarioChartCurveFittingTypeY1))]
        public partial v0_6_1.ProjectDisplaySettingsModel FromV0_6_0ToV0_6_1(v0_6_0.ProjectDisplaySettingsModel src);

        // The v0.6.1 app settings mirror the Current model 1:1 (v0.6.1 introduced its own type so
        // it can persist the recently opened project files and their display cap, and later the
        // compilation timeout, the recovery copies and the place of the main window).
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_1.AppSettingsModel FromCurrentToV0_6_1(AppSettingsModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial AppSettingsModel FromV0_6_1ToCurrent(v0_6_1.AppSettingsModel src);

        // The place of the main window has a type of its own in v0.6.1, so that a later change of
        // the Current type cannot change the stored one. The two are the same, member for member.
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_1.WindowPlacementModel FromCurrentToV0_6_1(WindowPlacementModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial WindowPlacementModel FromV0_6_1ToCurrent(v0_6_1.WindowPlacementModel src);

        // Upgrading from v0.6.0: the recently opened project file members and the compilation
        // timeout are new in v0.6.1, so they are intentionally left at their defaults (the
        // default cap, an empty list and the default timeout). The recovery copies stay on, and
        // the place of the main window stays null (nothing saved).
        public partial v0_6_1.AppSettingsModel FromV0_6_0ToV0_6_1(v0_6_0.AppSettingsModel src);


        // ---------------------------------------------------------------------
        // v0.6.2 <-> Current and v0.6.1
        // ---------------------------------------------------------------------

        // v0.6.2 adds the three estimates of a duration to the activities, and the switches that hide
        // parts of the plan from the Gantt chart and the resource chart: IsHiddenFromCharts of an
        // activity, a resource and a work stream, and GanttChartShowHidden and ResourceChartShowHidden
        // of the display settings. Its project, scenario, scenario file, dependent activity, activity,
        // resource, work stream and display settings models mirror the Current models 1:1, so the
        // Current<->v0.6.2 pairs opt into Target-required mapping to flag any future drift. Everything
        // else a scenario holds is still the model of the version that last changed it, and the
        // mappings for those are the ones above.
        //
        // The activity pair is required in one direction only. The Current activity also holds three
        // values that no stored version holds (the total slack, the latest start time and the earliest
        // finish time), because the compiler works them out again on load.
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.ActivityModel FromCurrentToV0_6_2(ActivityModel src);
        public partial ActivityModel FromV0_6_2ToCurrent(v0_6_2.ActivityModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.DependentActivityModel FromCurrentToV0_6_2(DependentActivityModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial DependentActivityModel FromV0_6_2ToCurrent(v0_6_2.DependentActivityModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.ProjectModel FromCurrentToV0_6_2(ProjectModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectModel FromV0_6_2ToCurrent(v0_6_2.ProjectModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.ProjectScenarioModel FromCurrentToV0_6_2(ProjectScenarioModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectScenarioModel FromV0_6_2ToCurrent(v0_6_2.ProjectScenarioModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.ProjectScenarioFileModel FromCurrentToV0_6_2(ProjectScenarioFileModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectScenarioFileModel FromV0_6_2ToCurrent(v0_6_2.ProjectScenarioFileModel src);

        // The metrics of v0.6.2 are those of v0.5.0 and the headcount.
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.MetricsModel FromCurrentToV0_6_2(MetricsModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial MetricsModel FromV0_6_2ToCurrent(v0_6_2.MetricsModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.HeadcountModel FromCurrentToV0_6_2(HeadcountModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial HeadcountModel FromV0_6_2ToCurrent(v0_6_2.HeadcountModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.ResourceModel FromCurrentToV0_6_2(ResourceModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ResourceModel FromV0_6_2ToCurrent(v0_6_2.ResourceModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.ResourceSettingsModel FromCurrentToV0_6_2(ResourceSettingsModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ResourceSettingsModel FromV0_6_2ToCurrent(v0_6_2.ResourceSettingsModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.WorkStreamModel FromCurrentToV0_6_2(WorkStreamModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial WorkStreamModel FromV0_6_2ToCurrent(v0_6_2.WorkStreamModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.WorkStreamSettingsModel FromCurrentToV0_6_2(WorkStreamSettingsModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial WorkStreamSettingsModel FromV0_6_2ToCurrent(v0_6_2.WorkStreamSettingsModel src);

        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial v0_6_2.ProjectScenarioDisplaySettingsModel FromCurrentToV0_6_2(ProjectScenarioDisplaySettingsModel src);
        [MapperRequiredMapping(RequiredMappingStrategy.Target)]
        public partial ProjectScenarioDisplaySettingsModel FromV0_6_2ToCurrent(v0_6_2.ProjectScenarioDisplaySettingsModel src);

        // Upgrading from v0.6.1: the estimates are new in v0.6.2, so they are intentionally left
        // null, and an activity follows its Duration. Going the other way drops them, and the
        // Duration that stays is the one the compiler scheduled. The scenario gains the settings of the
        // simulation and its last result in the same way, and loses them going the other way.
        public partial v0_6_2.ActivityModel FromV0_6_1ToV0_6_2(v0_6_1.ActivityModel src);
        public partial v0_6_1.ActivityModel FromV0_6_2ToV0_6_1(v0_6_2.ActivityModel src);

        public partial v0_6_2.DependentActivityModel FromV0_6_1ToV0_6_2(v0_6_1.DependentActivityModel src);
        public partial v0_6_1.DependentActivityModel FromV0_6_2ToV0_6_1(v0_6_2.DependentActivityModel src);

        public partial v0_6_2.ProjectScenarioModel FromV0_6_1ToV0_6_2(v0_6_1.ProjectScenarioModel src);
        public partial v0_6_1.ProjectScenarioModel FromV0_6_2ToV0_6_1(v0_6_2.ProjectScenarioModel src);

        public partial v0_6_2.ProjectScenarioFileModel FromV0_6_1ToV0_6_2(v0_6_1.ProjectScenarioFileModel src);
        public partial v0_6_1.ProjectScenarioFileModel FromV0_6_2ToV0_6_1(v0_6_2.ProjectScenarioFileModel src);

        // Upgrading from v0.6.1 (and from v0.3.2 for the work streams): the switches that hide parts of the plan from the
        // charts are new in v0.6.2, so they are intentionally left false, and the charts show each part. Going the other way
        // drops them.
        public partial v0_6_2.ResourceModel FromV0_6_1ToV0_6_2(v0_6_1.ResourceModel src);
        public partial v0_6_1.ResourceModel FromV0_6_2ToV0_6_1(v0_6_2.ResourceModel src);

        public partial v0_6_2.ResourceSettingsModel FromV0_6_1ToV0_6_2(v0_6_1.ResourceSettingsModel src);
        public partial v0_6_1.ResourceSettingsModel FromV0_6_2ToV0_6_1(v0_6_2.ResourceSettingsModel src);

        public partial v0_6_2.WorkStreamModel FromV0_3_2ToV0_6_2(v0_3_2.WorkStreamModel src);
        public partial v0_3_2.WorkStreamModel FromV0_6_2ToV0_3_2(v0_6_2.WorkStreamModel src);

        public partial v0_6_2.WorkStreamSettingsModel FromV0_3_2ToV0_6_2(v0_3_2.WorkStreamSettingsModel src);
        public partial v0_3_2.WorkStreamSettingsModel FromV0_6_2ToV0_3_2(v0_6_2.WorkStreamSettingsModel src);

        public partial v0_6_2.ProjectScenarioDisplaySettingsModel FromV0_6_1ToV0_6_2(v0_6_1.ProjectScenarioDisplaySettingsModel src);
        public partial v0_6_1.ProjectScenarioDisplaySettingsModel FromV0_6_2ToV0_6_1(v0_6_2.ProjectScenarioDisplaySettingsModel src);

        // The metrics of v0.6.1 are those of v0.5.0. An upgrade leaves the headcount empty, and the first compile works it
        // out. Going the other way drops it.
        [MapperIgnoreTarget(nameof(v0_6_2.MetricsModel.Headcount))]
        public partial v0_6_2.MetricsModel FromV0_5_0ToV0_6_2(v0_5_0.MetricsModel src);
        [MapperIgnoreSource(nameof(v0_6_2.MetricsModel.Headcount))]
        public partial v0_5_0.MetricsModel FromV0_6_2ToV0_5_0(v0_6_2.MetricsModel src);
    }
}

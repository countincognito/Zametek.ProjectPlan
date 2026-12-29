using Zametek.Maths.Graphs;

namespace Zametek.Common.ProjectPlan
{
    [Serializable]
    public record UpdateDependentActivityModel
    {
        public int Id { get; init; } = default;

        public string Name { get; init; } = string.Empty;
        public bool IsNameEdited { get; init; } = false;

        public string Notes { get; init; } = string.Empty;
        public bool IsNotesEdited { get; init; } = false;

        // The IDs that the edit adds to the list of the activity, removes from it, or gives it. The updates of one edit share
        // this list, and thus nothing changes it.
        public List<int> Dependencies { get; init; } = [];
        public DependenciesEditMode DependenciesEditMode { get; init; } = DependenciesEditMode.Add;
        public bool IsDependenciesEdited { get; init; } = false;

        public List<int> PlanningDependencies { get; init; } = [];
        public DependenciesEditMode PlanningDependenciesEditMode { get; init; } = DependenciesEditMode.Add;
        public bool IsPlanningDependenciesEdited { get; init; } = false;

        public List<int> TargetWorkStreams { get; init; } = [];
        public bool IsTargetWorkStreamsEdited { get; init; } = false;

        public List<int> TargetResources { get; init; } = [];
        public bool IsTargetResourcesEdited { get; init; } = false;

        public LogicalOperator TargetResourceOperator { get; init; } = LogicalOperator.AND;
        public bool IsTargetResourceOperatorEdited { get; init; } = false;

        public bool HasNoCost { get; init; } = default;
        public bool IsHasNoCostEdited { get; init; } = false;

        public bool HasNoBilling { get; init; } = default;
        public bool IsHasNoBillingEdited { get; init; } = false;

        public bool HasNoEffort { get; init; } = default;
        public bool IsHasNoEffortEdited { get; init; } = false;

        public bool HasNoRisk { get; init; } = default;
        public bool IsHasNoRiskEdited { get; init; } = false;

        public bool IsHiddenFromCharts { get; init; } = default;
        public bool IsIsHiddenFromChartsEdited { get; init; } = false;

        public bool OverrideColor { get; init; } = default;
        public bool IsOverrideColorEdited { get; init; } = false;

        public ColorFormatModel ColorFormat { get; init; } = new ColorFormatModel();
        public bool IsColorFormatEdited { get; init; } = false;
    }
}

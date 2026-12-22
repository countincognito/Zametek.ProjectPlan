using Zametek.Common.ProjectPlan;
using Zametek.Maths.Graphs;

namespace Zametek.Contract.ProjectPlan
{
    public interface IActivityEditViewModel
        : IDisposable
    {
        // The IDs as the user types them in the cell of an activity (1,2,3).
        string DependenciesString { get; set; }
        DependenciesEditMode DependenciesEditMode { get; set; }
        bool IsDependenciesActive { get; set; }

        string PlanningDependenciesString { get; set; }
        DependenciesEditMode PlanningDependenciesEditMode { get; set; }
        bool IsPlanningDependenciesActive { get; set; }

        IResourceSelectorViewModel ResourceSelector { get; }
        bool IsResourceSelectorActive { get; set; }

        IWorkStreamSelectorViewModel WorkStreamSelector { get; }
        bool IsWorkStreamSelectorActive { get; set; }

        bool HasNoCost { get; set; }
        bool IsHasNoCostActive { get; set; }

        bool HasNoBilling { get; set; }
        bool IsHasNoBillingActive { get; set; }

        bool HasNoEffort { get; set; }
        bool IsHasNoEffortActive { get; set; }

        bool HasNoRisk { get; set; }
        bool IsHasNoRiskActive { get; set; }

        bool IsHiddenFromCharts { get; set; }
        bool IsIsHiddenFromChartsActive { get; set; }

        LogicalOperator TargetResourceOperator { get; set; }
        bool IsTargetResourceOperatorActive { get; set; }

        bool OverrideColor { get; set; }
        bool IsOverrideColorActive { get; set; }

        ColorFormatModel ColorFormat { get; set; }
        bool IsColorFormatActive { get; set; }

        // The error of the first active field with a wrong text, with the name of the field, or null when there is none.
        string? FindError();

        // Throws when there is an error (FindError).
        UpdateDependentActivityModel BuildUpdateModel();
    }
}

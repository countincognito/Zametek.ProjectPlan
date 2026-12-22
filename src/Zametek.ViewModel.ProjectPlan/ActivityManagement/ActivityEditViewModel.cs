using ReactiveUI;
using System.Globalization;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;

namespace Zametek.ViewModel.ProjectPlan
{
    public class ActivityEditViewModel
        : ViewModelBase, IActivityEditViewModel
    {
        #region Ctors

        public ActivityEditViewModel(
            IEnumerable<ResourceModel> resources,
            IEnumerable<WorkStreamModel> workStreams)
        {
            ResourceSelector = new ResourceSelectorViewModel();
            IEnumerable<TargetResourceModel> targetResources = resources
                .Select(
                    x => new TargetResourceModel
                    {
                        Id = x.Id,
                        Name = x.Name,
                    });
            ResourceSelector.SetTargetResources(targetResources, []);

            m_ColorFormat = ColorHelper.None();

            WorkStreamSelector = new WorkStreamSelectorViewModel();
            IEnumerable<TargetWorkStreamModel> targetWorkStreams = workStreams
                .Select(
                    x => new TargetWorkStreamModel
                    {
                        Id = x.Id,
                        Name = x.Name,
                        IsPhase = x.IsPhase,
                    });
            WorkStreamSelector.SetTargetWorkStreams(targetWorkStreams, []);
        }

        #endregion

        #region Private Members

        private static string? FindError(bool isActive, string field, string? value)
        {
            if (!isActive || DependenciesStringValidationRule.ValidateIds(value).output is not null)
            {
                return null;
            }
            return string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_InvalidDependencies, field);
        }

        private static IList<int> IdsOf(bool isActive, string? value) =>
            isActive ? DependenciesStringValidationRule.ValidateIds(value).output ?? [] : [];

        #endregion

        #region IActivityManagerViewModel Members

        private string m_DependenciesString = string.Empty;
        public string DependenciesString
        {
            get => m_DependenciesString;
            set
            {
                m_DependenciesString = value;
                this.RaisePropertyChanged();
            }
        }

        private DependenciesEditMode m_DependenciesEditMode = DependenciesEditMode.Add;
        public DependenciesEditMode DependenciesEditMode
        {
            get => m_DependenciesEditMode;
            set
            {
                m_DependenciesEditMode = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsDependenciesActive;
        public bool IsDependenciesActive
        {
            get => m_IsDependenciesActive;
            set
            {
                m_IsDependenciesActive = value;
                this.RaisePropertyChanged();
            }
        }

        private string m_PlanningDependenciesString = string.Empty;
        public string PlanningDependenciesString
        {
            get => m_PlanningDependenciesString;
            set
            {
                m_PlanningDependenciesString = value;
                this.RaisePropertyChanged();
            }
        }

        private DependenciesEditMode m_PlanningDependenciesEditMode = DependenciesEditMode.Add;
        public DependenciesEditMode PlanningDependenciesEditMode
        {
            get => m_PlanningDependenciesEditMode;
            set
            {
                m_PlanningDependenciesEditMode = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsPlanningDependenciesActive;
        public bool IsPlanningDependenciesActive
        {
            get => m_IsPlanningDependenciesActive;
            set
            {
                m_IsPlanningDependenciesActive = value;
                this.RaisePropertyChanged();
            }
        }

        public IResourceSelectorViewModel ResourceSelector { get; }

        private bool m_IsResourceSelectorActive;
        public bool IsResourceSelectorActive
        {
            get => m_IsResourceSelectorActive;
            set
            {
                m_IsResourceSelectorActive = value;
                this.RaisePropertyChanged();
            }
        }

        public IWorkStreamSelectorViewModel WorkStreamSelector { get; }

        private bool m_IsWorkStreamSelectorActive;
        public bool IsWorkStreamSelectorActive
        {
            get => m_IsWorkStreamSelectorActive;
            set
            {
                m_IsWorkStreamSelectorActive = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_HasNoCost;
        public bool HasNoCost
        {
            get => m_HasNoCost;
            set
            {
                m_HasNoCost = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsHasNoCostActive;
        public bool IsHasNoCostActive
        {
            get => m_IsHasNoCostActive;
            set
            {
                m_IsHasNoCostActive = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_HasNoBilling;
        public bool HasNoBilling
        {
            get => m_HasNoBilling;
            set
            {
                m_HasNoBilling = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsHasNoBillingActive;
        public bool IsHasNoBillingActive
        {
            get => m_IsHasNoBillingActive;
            set
            {
                m_IsHasNoBillingActive = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_HasNoEffort;
        public bool HasNoEffort
        {
            get => m_HasNoEffort;
            set
            {
                m_HasNoEffort = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsHasNoEffortActive;
        public bool IsHasNoEffortActive
        {
            get => m_IsHasNoEffortActive;
            set
            {
                m_IsHasNoEffortActive = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_HasNoRisk;
        public bool HasNoRisk
        {
            get => m_HasNoRisk;
            set
            {
                m_HasNoRisk = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsHasNoRiskActive;
        public bool IsHasNoRiskActive
        {
            get => m_IsHasNoRiskActive;
            set
            {
                m_IsHasNoRiskActive = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsHiddenFromCharts;
        public bool IsHiddenFromCharts
        {
            get => m_IsHiddenFromCharts;
            set
            {
                m_IsHiddenFromCharts = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsIsHiddenFromChartsActive;
        public bool IsIsHiddenFromChartsActive
        {
            get => m_IsIsHiddenFromChartsActive;
            set
            {
                m_IsIsHiddenFromChartsActive = value;
                this.RaisePropertyChanged();
            }
        }

        private LogicalOperator m_TargetResourceOperator;
        public LogicalOperator TargetResourceOperator
        {
            get => m_TargetResourceOperator;
            set
            {
                m_TargetResourceOperator = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsTargetResourceOperatorActive;
        public bool IsTargetResourceOperatorActive
        {
            get => m_IsTargetResourceOperatorActive;
            set
            {
                m_IsTargetResourceOperatorActive = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_OverrideColor;
        public bool OverrideColor
        {
            get => m_OverrideColor;
            set
            {
                m_OverrideColor = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsOverrideColorActive;
        public bool IsOverrideColorActive
        {
            get => m_IsOverrideColorActive;
            set
            {
                m_IsOverrideColorActive = value;
                this.RaisePropertyChanged();
            }
        }

        private ColorFormatModel m_ColorFormat;
        public ColorFormatModel ColorFormat
        {
            get => m_ColorFormat;
            set
            {
                m_ColorFormat = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_IsColorFormatActive;
        public bool IsColorFormatActive
        {
            get => m_IsColorFormatActive;
            set
            {
                m_IsColorFormatActive = value;
                this.RaisePropertyChanged();
            }
        }

        public string? FindError() =>
            FindError(IsDependenciesActive, Resource.ProjectPlan.Labels.Label_Dependencies, DependenciesString)
                ?? FindError(IsPlanningDependenciesActive, Resource.ProjectPlan.Labels.Label_PlanningDependencies, PlanningDependenciesString);

        public UpdateDependentActivityModel BuildUpdateModel()
        {
            if (FindError() is string error)
            {
                throw new InvalidOperationException(error);
            }

            var updateModel = new UpdateDependentActivityModel
            {
                Name = string.Empty,
                IsNameEdited = false,

                Notes = string.Empty,
                IsNotesEdited = false,

                DependenciesEditMode = DependenciesEditMode,
                IsDependenciesEdited = IsDependenciesActive,

                PlanningDependenciesEditMode = PlanningDependenciesEditMode,
                IsPlanningDependenciesEdited = IsPlanningDependenciesActive,

                IsTargetWorkStreamsEdited = IsWorkStreamSelectorActive,

                IsTargetResourcesEdited = IsResourceSelectorActive,

                HasNoCost = HasNoCost,
                IsHasNoCostEdited = IsHasNoCostActive,

                HasNoBilling = HasNoBilling,
                IsHasNoBillingEdited = IsHasNoBillingActive,

                HasNoEffort = HasNoEffort,
                IsHasNoEffortEdited = IsHasNoEffortActive,

                HasNoRisk = HasNoRisk,
                IsHasNoRiskEdited = IsHasNoRiskActive,

                IsHiddenFromCharts = IsHiddenFromCharts,
                IsIsHiddenFromChartsEdited = IsIsHiddenFromChartsActive,

                TargetResourceOperator = TargetResourceOperator,
                IsTargetResourceOperatorEdited = IsTargetResourceOperatorActive,

                OverrideColor = OverrideColor,
                IsOverrideColorEdited = IsOverrideColorActive,

                ColorFormat = ColorFormat,
                IsColorFormatEdited = IsColorFormatActive,
            };
            updateModel.Dependencies.AddRange(IdsOf(IsDependenciesActive, DependenciesString));
            updateModel.PlanningDependencies.AddRange(IdsOf(IsPlanningDependenciesActive, PlanningDependenciesString));
            updateModel.TargetResources.AddRange(ResourceSelector.SelectedResourceIds);
            updateModel.TargetWorkStreams.AddRange(WorkStreamSelector.SelectedWorkStreamIds);
            return updateModel;
        }

        #endregion

        #region IDisposable Members

        private bool m_Disposed = false;

        protected virtual void Dispose(bool disposing)
        {
            if (m_Disposed)
            {
                return;
            }

            if (disposing)
            {
                // Dispose managed state (managed objects).
                //m_IsBusy?.Dispose();
            }

            // Free unmanaged resources (unmanaged objects) and override a finalizer below.
            // Set large fields to null.

            m_Disposed = true;
        }

        public void Dispose()
        {
            // Dispose of unmanaged resources.
            Dispose(true);
            // Suppress finalization.
            GC.SuppressFinalize(this);
        }

        #endregion
    }
}

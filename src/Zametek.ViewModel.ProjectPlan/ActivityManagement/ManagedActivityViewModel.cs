using ReactiveUI;
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;

namespace Zametek.ViewModel.ProjectPlan
{
    public class ManagedActivityViewModel
        : DataErrorViewModelBase, IManagedActivityViewModel, IEditableObject
    {
        #region Fields

        private readonly ICoreViewModel m_CoreViewModel;
        private DateTimeOffset? m_MinimumEarliestStartDateTime;
        private DateTimeOffset? m_MaximumLatestFinishDateTime;

        // The warning of a constraint date before the start of the project, or null. The calculator gives such a date day 0,
        // and the activity shows the start in place of the date. The warning stays until the constraint changes.
        private string? m_MinimumEarliestStartDateWarning;
        private string? m_MaximumLatestFinishDateWarning;

        private readonly IDateTimeCalculator m_DateTimeCalculator;
        private readonly VertexGraphCompiler m_VertexGraphCompiler;

        /// <summary>
        /// The leaf lock that makes writes to <see cref="DependentActivity"/> exclusive
        /// with the snapshot and publish steps of a compilation. Shared with every other
        /// activity and owned by the core view model, so one acquisition covers a whole
        /// snapshot or publish pass.
        /// </summary>
        /// <remarks>
        /// The rules that keep this lock safe (ARCHITECTURE section 7 rule 11): it is
        /// only ever held around writes to the activity's own state, never while raising
        /// a change notification, never while calling anything outside this class, and
        /// never while taking or holding another lock. Nothing it guards is reachable
        /// from a property getter, so it cannot appear in a lock cycle.
        /// </remarks>
        private readonly Lock m_DataLock;

        // Its two subscriptions deliver on the current thread, so the constructor makes them. What it starts is the
        // tracker set it makes for itself: see IStartSubscriptions.
        private readonly SubscriptionLifetime m_SubscriptionLifetime = new();
        private readonly IDisposable? m_DateTimeCalculatorDisplayModeSub;
        private readonly IDisposable? m_CompilationSub;

        #endregion

        #region Ctors

        public ManagedActivityViewModel(
            ICoreViewModel coreViewModel,
            IDependentActivity dependentActivity,
            IDateTimeCalculator dateTimeCalculator,
            VertexGraphCompiler vertexGraphCompiler,
            Lock dataLock,
            DateTimeOffset projectStart,
            IEnumerable<ActivityTrackerModel>? trackers,
            DateTimeOffset? minimumEarliestStartDateTime,
            DateTimeOffset? maximumLatestFinishDateTime)
            : base()
        {
            ArgumentNullException.ThrowIfNull(coreViewModel);
            ArgumentNullException.ThrowIfNull(dependentActivity);
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            ArgumentNullException.ThrowIfNull(vertexGraphCompiler);

            // Checked directly rather than through ArgumentNullException.ThrowIfNull,
            // which takes an object and so would convert the Lock (CS9216).
            if (dataLock is null)
            {
                throw new ArgumentNullException(nameof(dataLock));
            }

            m_CoreViewModel = coreViewModel;
            DependentActivity = dependentActivity;
            m_DateTimeCalculator = dateTimeCalculator;
            m_ProjectStart = projectStart;
            m_IsEditMuted = false;
            m_MinimumEarliestStartDateTime = minimumEarliestStartDateTime;
            m_MaximumLatestFinishDateTime = maximumLatestFinishDateTime;
            m_VertexGraphCompiler = vertexGraphCompiler;
            m_DataLock = dataLock;

            NormaliseEstimates();

            ResourceSelector = new ResourceSelectorViewModel();
            m_ResourceSettings = m_CoreViewModel.ResourceSettings;
            RefreshResourceSelector();

            WorkStreamSelector = new WorkStreamSelectorViewModel();
            m_WorkStreamSettings = m_CoreViewModel.WorkStreamSettings;
            RefreshWorkStreamSelector();

            // Write the seeded selections straight back into the underlying activity.
            // The selectors only keep target ids that exist in the current settings, so
            // this prunes ids referring to since-removed resources or work streams the
            // moment the activity is built, keeping the activity's target sets and its
            // selectors identical from birth. This write-back used to happen through
            // the deferred settings subscriptions (removed - see below), which left a
            // window where the compiler saw the unpruned sets.
            UpdateActivityTargetResources();
            UpdateActivityTargetWorkStreams();

            if (MinimumEarliestStartDateTime.HasValue)
            {
                SetMinimumEarliestStartTimes(MinimumEarliestStartDateTime, skipValidation: true);
            }
            else if (MinimumEarliestStartTime.HasValue)
            {
                SetMinimumEarliestStartTimes(MinimumEarliestStartTime);
            }

            if (MaximumLatestFinishDateTime.HasValue)
            {
                SetMaximumLatestFinishTimes(MaximumLatestFinishDateTime, skipValidation: true);
            }
            else if (MaximumLatestFinishTime.HasValue)
            {
                SetMaximumLatestFinishTimes(MaximumLatestFinishTime);
            }

            TrackerSet = new ActivityTrackerSetViewModel(
                m_CoreViewModel, DependentActivity.Id, trackers ?? []);

            // Nothing that mutates the underlying activity is observed here. The
            // CoreViewModel pushes every such change in synchronously, under its own
            // lock, so that it is ordered against a compile by m_Lock: resource and
            // work stream settings through SetResourceSettings/SetWorkStreamSettings,
            // and the project start and working calendar through SetProjectStart and
            // UpdateEarliestStartAndLatestFinishDateTimes.
            //
            // The settings pair used to arrive through subscriptions deferred to the UI
            // thread, which could clear and rebuild this activity's live target sets
            // while a compile on another thread was cloning them - the torn-HashSet
            // corruption diagnosed from the zametek-deadlock-2 dump. The project start
            // and calendar pair used to arrive through subscriptions observing on
            // Scheduler.CurrentThread, which runs inline only while nothing else holds
            // the thread's trampoline; a write made from inside another scheduled
            // delivery queued them behind it instead, so the compile the same setter
            // armed could start against a minimum earliest start time and maximum
            // latest finish time still measured along the previous calendar.
            //
            // What is left below touches none of it: the property helpers project values
            // for the view, and the one remaining date subscription only re-raises the
            // display properties when the way a date is rendered changes.

            m_ShowDates = this
                .WhenAnyValue(x => x.m_CoreViewModel.DisplaySettingsViewModel.ShowDates)
                .ToProperty(this, x => x.ShowDates);

            m_HasResources = this
                .WhenAnyValue(x => x.m_CoreViewModel.HasResources)
                .ToProperty(this, x => x.HasResources);

            m_HasWorkStreams = this
                .WhenAnyValue(x => x.m_CoreViewModel.HasWorkStreams)
                .ToProperty(this, x => x.HasWorkStreams);

            m_DateTimeCalculatorDisplayModeSub = this
                .WhenAnyValue(x => x.m_DateTimeCalculator.DisplayMode)
                //.ObserveOn(RxSchedulers.TaskpoolScheduler)
                .ObserveOn(Scheduler.CurrentThread)
                .Subscribe(_ => RefreshStartAndFinishValues());

            // Skip the initial value emitted at subscription, otherwise a newly
            // created activity would be marked as compiled without a compilation
            // having taken place. Stay on the current thread so the activity is
            // marked as compiled synchronously when a compilation is published;
            // deferring this (e.g. to the taskpool) leaves a window after a load
            // completes where the activity still reads as uncompiled, which
            // randomly arms a redundant auto-compile that marks the project
            // scenario as updated.
            m_CompilationSub = this
                .WhenAnyValue(x => x.m_CoreViewModel.GraphCompilation)
                .Skip(1)
                .ObserveOn(Scheduler.CurrentThread)
                .Subscribe(_ => SetAsCompiled());

            m_IsCompiled = false;
        }

        #endregion

        #region Properties

        private ResourceSettingsModel m_ResourceSettings;

        private WorkStreamSettingsModel m_WorkStreamSettings;

        public IDependentActivity DependentActivity { get; }

        #endregion

        #region Private Methods

        // A time beyond the largest time of the compiler has no date. The compiler refuses such a plan (P0080), but the finish
        // of the last compile follows a new duration before that. The calendar counts its days one at a time, on the UI
        // thread, and a duration of 1,000,000 days then stopped the application for more than half a minute for each date.
        private static bool HasDate(int? time) =>
            time is >= -GraphLimits.MaximumTimeValue and <= GraphLimits.MaximumTimeValue;

        // The number and the date of a constraint. A number beyond the largest time of the compiler stays as it is and has no
        // date (see HasDate), so that the compiler refuses it. The calendar counted to it and back: the load of a plan with a
        // constraint of 1,000,000 days took more than a minute, and a larger number went past the last date of .NET.
        private (int?, DateTimeOffset?) CalculateConstraint(int? input) =>
            input > GraphLimits.MaximumTimeValue
                ? (input, null)
                : m_DateTimeCalculator.CalculateTimeAndDateTime(ProjectStart, input);

        // Counts the numbers of the constraints again from their dates, for a new start or a new calendar. A constraint that has
        // a number and no date keeps its number. A count from the date that it does not have would remove the constraint.
        private void RecountConstraints(bool skipValidation = false, bool keepWarning = false)
        {
            if (m_MinimumEarliestStartDateTime.HasValue || !MinimumEarliestStartTime.HasValue)
            {
                SetMinimumEarliestStartTimes(m_MinimumEarliestStartDateTime, skipValidation, keepWarning);
            }

            if (m_MaximumLatestFinishDateTime.HasValue || !MaximumLatestFinishTime.HasValue)
            {
                SetMaximumLatestFinishTimes(m_MaximumLatestFinishDateTime, skipValidation, keepWarning);
            }
        }

        private void SetMinimumEarliestStartTimes(int? input)
        {
            (int? intValue, DateTimeOffset? dateTimeOffsetValue) = CalculateConstraint(input);

            // Validate integer value.
            ValidateMinimumEarliestStartTime(intValue);

            // A number counts from the start, and so it never gives a date before it.
            SetDateBeforeStartWarning(ref m_MinimumEarliestStartDateWarning, null, nameof(MinimumEarliestStartTime), nameof(MinimumEarliestStartDateTime));

            // Set integer and DateTimeOffset values.
            lock (m_DataLock)
            {
                DependentActivity.MinimumEarliestStartTime = intValue;
            }
            this.RaisePropertyChanged(nameof(MinimumEarliestStartTime));
            this.RaiseAndSetIfChanged(ref m_MinimumEarliestStartDateTime, dateTimeOffsetValue, nameof(MinimumEarliestStartDateTime));
            RefreshStartAndFinishValues();
        }

        private void SetMinimumEarliestStartTimes(DateTimeOffset? input, bool skipValidation = false, bool keepWarning = false)
        {
            (int? intValue, DateTimeOffset? dateTimeOffsetValue) = m_DateTimeCalculator.CalculateConstraintTimeAndDateTime(ProjectStart, input);

            if (!skipValidation)
            {
                // Validate integer value.
                ValidateMinimumEarliestStartTime(intValue);
            }

            if (!keepWarning)
            {
                SetDateBeforeStartWarning(ref m_MinimumEarliestStartDateWarning, input, nameof(MinimumEarliestStartTime), nameof(MinimumEarliestStartDateTime));
            }

            // Set integer and DateTimeOffset values.
            lock (m_DataLock)
            {
                DependentActivity.MinimumEarliestStartTime = intValue;
            }
            this.RaisePropertyChanged(nameof(MinimumEarliestStartTime));
            this.RaiseAndSetIfChanged(ref m_MinimumEarliestStartDateTime, dateTimeOffsetValue, nameof(MinimumEarliestStartDateTime));
            RefreshStartAndFinishValues();
        }

        private void SetMaximumLatestFinishTimes(int? input)
        {
            (int? intValue, DateTimeOffset? dateTimeOffsetValue) = CalculateConstraint(input);

            // Validate integer value.
            ValidateMaximumLatestFinishTime(intValue);

            // A number counts from the start, and so it never gives a date before it.
            SetDateBeforeStartWarning(ref m_MaximumLatestFinishDateWarning, null, nameof(MaximumLatestFinishTime), nameof(MaximumLatestFinishDateTime));

            // Set integer and DateTimeOffset values.
            lock (m_DataLock)
            {
                DependentActivity.MaximumLatestFinishTime = intValue;
            }
            this.RaisePropertyChanged(nameof(MaximumLatestFinishTime));
            this.RaiseAndSetIfChanged(ref m_MaximumLatestFinishDateTime, dateTimeOffsetValue, nameof(MaximumLatestFinishDateTime));
            RefreshStartAndFinishValues();
        }

        private void SetMaximumLatestFinishTimes(DateTimeOffset? input, bool skipValidation = false, bool keepWarning = false)
        {
            (int? intValue, DateTimeOffset? dateTimeOffsetValue) = m_DateTimeCalculator.CalculateConstraintTimeAndDateTime(ProjectStart, input);

            if (!skipValidation)
            {
                // Validate integer value.
                ValidateMaximumLatestFinishTime(intValue);
            }

            if (!keepWarning)
            {
                SetDateBeforeStartWarning(ref m_MaximumLatestFinishDateWarning, input, nameof(MaximumLatestFinishTime), nameof(MaximumLatestFinishDateTime));
            }

            // Set integer and DateTimeOffset values.
            lock (m_DataLock)
            {
                DependentActivity.MaximumLatestFinishTime = intValue;
            }
            this.RaisePropertyChanged(nameof(MaximumLatestFinishTime));
            this.RaiseAndSetIfChanged(ref m_MaximumLatestFinishDateTime, dateTimeOffsetValue, nameof(MaximumLatestFinishDateTime));
            RefreshStartAndFinishValues();
        }

        private void ValidateDuration(int input)
        {
            Validate(MinimumFreeSlack, MinimumEarliestStartTime, MaximumLatestFinishTime, input);
        }

        /// <summary>
        /// The one place where the estimates change. It moves the values that the rule asks to be
        /// moved, works out the duration that follows from them, checks that duration against the
        /// constraints, writes the four values together, and then announces them.
        /// </summary>
        /// <remarks>
        /// The four values are written under the leaf lock as one, so a compilation that takes its
        /// copy of the activity never sees a most likely duration of one edit with the duration of
        /// another. They are announced after the lock is released (ARCHITECTURE section 7 rules 6
        /// and 11).
        /// </remarks>
        private void ApplyEstimates(int mostLikely, int? ownOptimistic, int? ownPessimistic)
        {
            (int? optimistic, int? pessimistic) = EstimateHelper.PullToMostLikely(mostLikely, ownOptimistic, ownPessimistic);
            (int effectiveOptimistic, int effectiveMostLikely, int effectivePessimistic) =
                EstimateHelper.Effective(mostLikely, optimistic, pessimistic);
            int duration = EstimateHelper.ExpectedDuration(effectiveOptimistic, effectiveMostLikely, effectivePessimistic);

            ValidateDuration(duration);

            lock (m_DataLock)
            {
                DependentActivity.MostLikelyDuration = effectiveMostLikely;
                DependentActivity.OwnOptimisticDuration = optimistic;
                DependentActivity.OwnPessimisticDuration = pessimistic;
                DependentActivity.Duration = duration;
            }

            this.RaisePropertyChanged(nameof(MostLikelyDuration));
            this.RaisePropertyChanged(nameof(OwnOptimisticDuration));
            this.RaisePropertyChanged(nameof(OwnPessimisticDuration));
            this.RaisePropertyChanged(nameof(OptimisticDuration));
            this.RaisePropertyChanged(nameof(PessimisticDuration));
            this.RaisePropertyChanged(nameof(StandardDeviation));
            this.RaisePropertyChanged(nameof(HasOwnEstimates));
            this.RaisePropertyChanged(nameof(Duration));
            this.RaisePropertyChanged(nameof(IsDummy));
            this.RaisePropertyChanged(nameof(IsCritical));
            this.RaisePropertyChanged(nameof(EarliestFinishTime));
            this.RaisePropertyChanged(nameof(EarliestFinishDateTimeOffset));
            this.RaisePropertyChanged(nameof(LatestStartTime));
            this.RaisePropertyChanged(nameof(LatestStartDateTimeOffset));
            this.RaisePropertyChanged(nameof(TotalSlack));
            this.RaisePropertyChanged(nameof(InterferingSlack));
        }

        /// <summary>
        /// Brings the estimates of an activity that has just been made inside the rule, and its
        /// duration into line with them. The activity comes from a file, an import, a paste or a
        /// test, and it is only as consistent as its source. A model with no estimates is the
        /// common case, and for it this changes nothing: the duration is the most likely duration.
        /// </summary>
        /// <remarks>
        /// It announces nothing and checks nothing against the constraints: nobody is listening
        /// yet, and the constraints are not checked for the values that a plan was saved with
        /// either.
        /// </remarks>
        private void NormaliseEstimates()
        {
            lock (m_DataLock)
            {
                int mostLikely = Math.Max(0, DependentActivity.MostLikelyDuration);
                (int? optimistic, int? pessimistic) = EstimateHelper.PullToMostLikely(
                    mostLikely,
                    DependentActivity.OwnOptimisticDuration,
                    DependentActivity.OwnPessimisticDuration);
                (int effectiveOptimistic, _, int effectivePessimistic) =
                    EstimateHelper.Effective(mostLikely, optimistic, pessimistic);

                DependentActivity.MostLikelyDuration = mostLikely;
                DependentActivity.OwnOptimisticDuration = optimistic;
                DependentActivity.OwnPessimisticDuration = pessimistic;
                DependentActivity.Duration = EstimateHelper.ExpectedDuration(effectiveOptimistic, mostLikely, effectivePessimistic);
            }
        }

        private void ValidateMinimumFreeSlack(int? input)
        {
            Validate(input, MinimumEarliestStartTime, MaximumLatestFinishTime, Duration);
        }

        private void ValidateMinimumEarliestStartTime(int? input)
        {
            Validate(MinimumFreeSlack, input, MaximumLatestFinishTime, Duration);
        }

        private void ValidateMaximumLatestFinishTime(int? input)
        {
            Validate(MinimumFreeSlack, MinimumEarliestStartTime, input, Duration);
        }

        private void Validate(
            int? minimumFreeSlack,
            int? minimumEarliestStartTime,
            int? maximumLatestFinishTime,
            int duration)
        {
            ClearErrors(nameof(Duration));
            ClearErrors(nameof(MostLikelyDuration));
            ClearErrors(nameof(MinimumFreeSlack));
            ClearErrors(nameof(MinimumEarliestStartTime));
            ClearErrors(nameof(MinimumEarliestStartDateTime));
            ClearErrors(nameof(MaximumLatestFinishTime));
            ClearErrors(nameof(MaximumLatestFinishDateTime));

            {
                string? errorMessage = ConstraintsValidationRule.ValidateDuration(minimumEarliestStartTime, maximumLatestFinishTime, duration);
                if (errorMessage is not null)
                {
                    SetError(nameof(Duration), errorMessage);
                    SetError(nameof(MostLikelyDuration), errorMessage);
                    SetError(nameof(MinimumEarliestStartTime), errorMessage);
                    SetError(nameof(MinimumEarliestStartDateTime), errorMessage);
                    SetError(nameof(MaximumLatestFinishTime), errorMessage);
                    SetError(nameof(MaximumLatestFinishDateTime), errorMessage);
                }
            }

            {
                string? errorMessage = ConstraintsValidationRule.ValidateMinimumFreeSlack(minimumFreeSlack, minimumEarliestStartTime, maximumLatestFinishTime);
                if (errorMessage is not null)
                {
                    SetError(nameof(MinimumFreeSlack), errorMessage);
                    SetError(nameof(MinimumEarliestStartTime), errorMessage);
                    SetError(nameof(MinimumEarliestStartDateTime), errorMessage);
                    SetError(nameof(MaximumLatestFinishTime), errorMessage);
                    SetError(nameof(MaximumLatestFinishDateTime), errorMessage);
                }
            }

            // The checks above clear each error of the constraints, but a date before the start keeps its warning.
            ShowDateBeforeStartWarning(m_MinimumEarliestStartDateWarning, nameof(MinimumEarliestStartTime), nameof(MinimumEarliestStartDateTime));
            ShowDateBeforeStartWarning(m_MaximumLatestFinishDateWarning, nameof(MaximumLatestFinishTime), nameof(MaximumLatestFinishDateTime));
        }

        // Puts the warning of a date before the start of the project in place of the warning that the constraint had. A date
        // on the start or after it, and no date, have no warning. Each date of a plan is a day, and so the time of the day does
        // not count, as in the calculator.
        private void SetDateBeforeStartWarning(
            ref string? warning,
            DateTimeOffset? date,
            string timePropertyName,
            string dateTimePropertyName)
        {
            if (warning is not null)
            {
                ClearError(timePropertyName, warning);
                ClearError(dateTimePropertyName, warning);
            }

            warning = date.HasValue && date.GetValueOrDefault().Date < ProjectStart.Date
                ? string.Format(
                    CultureInfo.CurrentCulture,
                    Resource.ProjectPlan.Labels.Label_ConstraintDateBeforeProjectStart,
                    ProjectStart.ToString(@"d", CultureInfo.CurrentCulture))
                : null;

            ShowDateBeforeStartWarning(warning, timePropertyName, dateTimePropertyName);
        }

        private void ShowDateBeforeStartWarning(string? warning, string timePropertyName, string dateTimePropertyName)
        {
            if (warning is not null)
            {
                SetError(timePropertyName, warning);
                SetError(dateTimePropertyName, warning);
            }
        }

        private void UpdateActivityTargetResources()
        {
            // The set is cleared and refilled, so a compilation snapshotting it at the
            // wrong moment would clone a half-built set; the lock is what stops that.
            lock (m_DataLock)
            {
                DependentActivity.TargetResources.Clear();
                DependentActivity.TargetResources.UnionWith(ResourceSelector.SelectedResourceIds);
            }
            this.RaisePropertyChanged(nameof(TargetResources));
            this.RaisePropertyChanged(nameof(ResourceSelector));
            this.RaisePropertyChanged(nameof(AllocatedToResourcesString));
        }

        private void SetNewTargetResources()
        {
            UpdateActivityTargetResources();
            RefreshResourceSelector();
            UpdateActivityTargetResources();
        }

        private void RefreshResourceSelector()
        {
            var selectedTargetResources = new HashSet<int>(DependentActivity.TargetResources);

            IEnumerable<TargetResourceModel> targetResources = m_ResourceSettings
                .Resources.Select(
                    x => new TargetResourceModel
                    {
                        Id = x.Id,
                        Name = x.Name,
                    });

            ResourceSelector.SetTargetResources(targetResources, selectedTargetResources);
        }

        private void UpdateActivityTargetWorkStreams()
        {
            lock (m_DataLock)
            {
                DependentActivity.TargetWorkStreams.Clear();
                DependentActivity.TargetWorkStreams.UnionWith(WorkStreamSelector.SelectedWorkStreamIds);
            }
            this.RaisePropertyChanged(nameof(TargetWorkStreams));
            this.RaisePropertyChanged(nameof(WorkStreamSelector));
        }

        private void SetNewTargetWorkStreams()
        {
            UpdateActivityTargetWorkStreams();
            RefreshWorkStreamSelector();
            UpdateActivityTargetWorkStreams();
        }

        private void RefreshWorkStreamSelector()
        {
            var selectedTargetWorkStreams = new HashSet<int>(DependentActivity.TargetWorkStreams);

            IEnumerable<TargetWorkStreamModel> targetWorkStreams = m_WorkStreamSettings
                .WorkStreams.Select(
                    x => new TargetWorkStreamModel
                    {
                        Id = x.Id,
                        Name = x.Name,
                        IsPhase = x.IsPhase,
                    });

            WorkStreamSelector.SetTargetWorkStreams(targetWorkStreams, selectedTargetWorkStreams);
        }

        private void RefreshStartAndFinishValues()
        {
            this.RaisePropertyChanged(nameof(EarliestStartTime));
            this.RaisePropertyChanged(nameof(LatestStartTime));
            this.RaisePropertyChanged(nameof(EarliestFinishTime));
            this.RaisePropertyChanged(nameof(LatestFinishTime));
            this.RaisePropertyChanged(nameof(EarliestStartDateTimeOffset));
            this.RaisePropertyChanged(nameof(LatestStartDateTimeOffset));
            this.RaisePropertyChanged(nameof(EarliestFinishDateTimeOffset));
            this.RaisePropertyChanged(nameof(LatestFinishDateTimeOffset));
            this.RaisePropertyChanged(nameof(MinimumEarliestStartTime));
            this.RaisePropertyChanged(nameof(MinimumEarliestStartDateTime));
            this.RaisePropertyChanged(nameof(MaximumLatestFinishTime));
            this.RaisePropertyChanged(nameof(MaximumLatestFinishDateTime));
        }

        private void SetAsCompiled()
        {
            m_IsCompiled = true;
            this.RaisePropertyChanged(nameof(IsIsolated));
            this.RaisePropertyChanged(nameof(AllocatedToResourcesString));
        }

        #endregion

        #region IManagedActivityViewModel Members

        public int DisplayOrder
        {
            get => DependentActivity.DisplayOrder;
            set
            {
                DependentActivity.DisplayOrder = value;
                this.RaisePropertyChanged();
            }
        }

        public bool IsIsolated => m_VertexGraphCompiler.IsIsolated(Id);

        private bool m_IsCompiled;
        public bool IsCompiled
        {
            get => m_IsCompiled;
            private set
            {
                m_IsCompiled = value;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(AllocatedToResourcesString));
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowDates;
        public bool ShowDates => m_ShowDates.Value;

        private readonly ObservableAsPropertyHelper<bool> m_HasResources;
        public bool HasResources => m_HasResources.Value;

        private readonly ObservableAsPropertyHelper<bool> m_HasWorkStreams;
        public bool HasWorkStreams => m_HasWorkStreams.Value;

        private DateTimeOffset m_ProjectStart;
        /// <summary>
        /// The project start this activity's dates are measured from. Written only by
        /// <see cref="SetProjectStart"/>, which the core view model calls synchronously.
        /// </summary>
        public DateTimeOffset ProjectStart
        {
            get => m_ProjectStart;
            private set
            {
                this.RaiseAndSetIfChanged(ref m_ProjectStart, value);
                RefreshStartAndFinishValues();
                //this.RaisePropertyChanged(nameof(EarliestStartDateTimeOffset));
                //this.RaisePropertyChanged(nameof(LatestStartDateTimeOffset));
                //this.RaisePropertyChanged(nameof(EarliestFinishDateTimeOffset));
                //this.RaisePropertyChanged(nameof(LatestFinishDateTimeOffset));
                RecountConstraints();
            }
        }

        public string DependenciesString
        {
            get => string.Join(DependenciesStringValidationRule.Separator, Dependencies.OrderBy(x => x));
            set
            {
                //ClearErrors();
                (IEnumerable<int>? updatedDependencies, string? _) = DependenciesStringValidationRule.Validate(value, Id);
                //if (errorMessage is not null)
                //{
                //    SetError(nameof(DependenciesString), errorMessage);
                //}

                if (updatedDependencies is not null)
                {
                    // This rewrites the activity's own dependency sets as well as the
                    // graph edges, so it is a write to the data a compilation snapshots.
                    lock (m_DataLock)
                    {
                        m_VertexGraphCompiler.SetUserDependencies(Id, [.. updatedDependencies], PlanningDependencies);
                    }
                }
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(Dependencies));
            }
        }

        public string PlanningDependenciesString
        {
            get => string.Join(DependenciesStringValidationRule.Separator, PlanningDependencies.OrderBy(x => x));
            set
            {
                //ClearErrors();
                (IEnumerable<int>? updatedPlanningDependencies, string? _) = DependenciesStringValidationRule.Validate(value, Id);
                //if (errorMessage is not null)
                //{
                //    SetError(nameof(DependenciesString), errorMessage);
                //}

                if (updatedPlanningDependencies is not null)
                {
                    lock (m_DataLock)
                    {
                        m_VertexGraphCompiler.SetUserDependencies(Id, Dependencies, [.. updatedPlanningDependencies]);
                    }
                }
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(PlanningDependencies));
            }
        }

        public string ResourceDependenciesString => string.Join(DependenciesStringValidationRule.Separator, ResourceDependencies.OrderBy(x => x));

        public string SuccessorsString => string.Join(DependenciesStringValidationRule.Separator, Successors.OrderBy(x => x));

        public int Id => DependentActivity.Id;

        public bool CanBeRemoved => DependentActivity.CanBeRemoved;

        public string? Name
        {
            get => DependentActivity.Name;
            set
            {
                lock (m_DataLock)
                {
                    DependentActivity.Name = value;
                }
                this.RaisePropertyChanged();
            }
        }

        public string? Notes
        {
            get => DependentActivity.Notes;
            set
            {
                lock (m_DataLock)
                {
                    DependentActivity.Notes = value;
                }
                this.RaisePropertyChanged();
            }
        }

        public HashSet<int> TargetWorkStreams => DependentActivity.TargetWorkStreams;

        public HashSet<int> TargetResources => DependentActivity.TargetResources;

        public LogicalOperator TargetResourceOperator
        {
            get => DependentActivity.TargetResourceOperator;
            set
            {
                lock (m_DataLock)
                {
                    DependentActivity.TargetResourceOperator = value;
                }
                this.RaisePropertyChanged();
            }
        }

        public HashSet<int> AllocatedToResources => DependentActivity.AllocatedToResources;

        public string AllocatedToResourcesString
        {
            get
            {
                HashSet<int> allocatedToResources = AllocatedToResources;

                if (!m_CoreViewModel.HasResources)
                {
                    return string.Join(
                        DependenciesStringValidationRule.Separator,
                        allocatedToResources.Order());
                }

                return ResourceSelector.GetAllocatedToResourcesString(allocatedToResources);
            }
        }

        public bool IsDummy => DependentActivity.IsDummy;

        public bool HasNoCost
        {
            get => DependentActivity.HasNoCost;
            set
            {
                if (DependentActivity.HasNoCost != value)
                {
                    BeginEdit();
                    lock (m_DataLock)
                    {
                        DependentActivity.HasNoCost = value;
                    }
                    EndEdit();
                }
                this.RaisePropertyChanged();
            }
        }

        public bool HasNoBilling
        {
            get => DependentActivity.HasNoBilling;
            set
            {
                if (DependentActivity.HasNoBilling != value)
                {
                    BeginEdit();
                    lock (m_DataLock)
                    {
                        DependentActivity.HasNoBilling = value;
                    }
                    EndEdit();
                }
                this.RaisePropertyChanged();
            }
        }

        public bool HasNoEffort
        {
            get => DependentActivity.HasNoEffort;
            set
            {
                if (DependentActivity.HasNoEffort != value)
                {
                    BeginEdit();
                    lock (m_DataLock)
                    {
                        DependentActivity.HasNoEffort = value;
                    }
                    EndEdit();
                }
                this.RaisePropertyChanged();
            }
        }

        public bool HasNoRisk
        {
            get => DependentActivity.HasNoRisk;
            set
            {
                if (DependentActivity.HasNoRisk != value)
                {
                    BeginEdit();
                    lock (m_DataLock)
                    {
                        DependentActivity.HasNoRisk = value;
                    }
                    EndEdit();
                }
                this.RaisePropertyChanged();
            }
        }

        // Not an edit (BeginEdit and EndEdit): the commit of an edit marks the outputs as stale and compiles, and no compile
        // reads the switch. The core marks the scenario as changed and tells the two charts. A muted change (the dialog of
        // the activities) leaves that to the core.
        public bool IsHiddenFromCharts
        {
            get => DependentActivity.IsHiddenFromCharts;
            set
            {
                if (DependentActivity.IsHiddenFromCharts == value)
                {
                    return;
                }
                lock (m_DataLock)
                {
                    DependentActivity.IsHiddenFromCharts = value;
                }
                this.RaisePropertyChanged();

                if (!IsEditMuted)
                {
                    m_CoreViewModel.NoteChartVisibilityChanged();
                }
            }
        }

        /// <summary>
        /// The duration that the compiler schedules: the PERT expected duration of the estimates,
        /// rounded to a whole day. For an activity that has no estimates of its own it is the most
        /// likely duration.
        /// </summary>
        /// <remarks>
        /// Setting it sets the most likely duration, which is what a caller that sets a duration
        /// means. The duration that the activity then has is the one that its estimates give, and
        /// that is the value that was set only when the activity has no estimates of its own. A drag
        /// of the end of a bar on the Gantt chart does not set it: it moves all three estimates
        /// (<see cref="MoveEstimatesForDuration"/>).
        /// </remarks>
        public int Duration
        {
            get => DependentActivity.Duration;
            set => MostLikelyDuration = value;
        }

        /// <summary>
        /// The duration that the user expects the activity to take most often. A value that moves
        /// past an optimistic or a pessimistic duration that the user gave moves that duration to
        /// the same value.
        /// </summary>
        public int MostLikelyDuration
        {
            get => DependentActivity.MostLikelyDuration;
            set => ApplyEstimates(Math.Max(0, value), OwnOptimisticDuration, OwnPessimisticDuration);
        }

        public int? OwnOptimisticDuration
        {
            get => DependentActivity.OwnOptimisticDuration;
            set => ApplyEstimates(MostLikelyDuration, value, OwnPessimisticDuration);
        }

        public int? OwnPessimisticDuration
        {
            get => DependentActivity.OwnPessimisticDuration;
            set => ApplyEstimates(MostLikelyDuration, OwnOptimisticDuration, value);
        }

        public int OptimisticDuration
        {
            get => EstimateHelper.Effective(MostLikelyDuration, OwnOptimisticDuration, OwnPessimisticDuration).Optimistic;
            set
            {
                ClearErrors(nameof(OptimisticDuration));

                int mostLikely = MostLikelyDuration;
                int limited = Math.Clamp(value, 0, mostLikely);
                if (limited != value)
                {
                    SetError(
                        nameof(OptimisticDuration),
                        mostLikely == 0
                            ? Resource.ProjectPlan.Labels.Label_OptimisticAndPessimisticMustBeZeroWhenMostLikelyIsZero
                            : Resource.ProjectPlan.Labels.Label_OptimisticMustBeBetweenZeroAndMostLikely);
                }

                ApplyEstimates(mostLikely, limited, OwnPessimisticDuration);
            }
        }

        public int PessimisticDuration
        {
            get => EstimateHelper.Effective(MostLikelyDuration, OwnOptimisticDuration, OwnPessimisticDuration).Pessimistic;
            set
            {
                ClearErrors(nameof(PessimisticDuration));

                int mostLikely = MostLikelyDuration;
                int limited = mostLikely == 0 ? 0 : Math.Max(value, mostLikely);
                if (limited != value)
                {
                    SetError(
                        nameof(PessimisticDuration),
                        mostLikely == 0
                            ? Resource.ProjectPlan.Labels.Label_OptimisticAndPessimisticMustBeZeroWhenMostLikelyIsZero
                            : Resource.ProjectPlan.Labels.Label_PessimisticMustBeGreaterThanOrEqualToMostLikely);
                }

                ApplyEstimates(mostLikely, OwnOptimisticDuration, limited);
            }
        }

        public double StandardDeviation
        {
            get
            {
                (int optimistic, _, int pessimistic) =
                    EstimateHelper.Effective(MostLikelyDuration, OwnOptimisticDuration, OwnPessimisticDuration);
                return EstimateHelper.StandardDeviation(optimistic, pessimistic);
            }
        }

        public bool HasOwnEstimates => OwnOptimisticDuration.HasValue || OwnPessimisticDuration.HasValue;

        public void ResetEstimates()
        {
            ClearErrors(nameof(OptimisticDuration));
            ClearErrors(nameof(PessimisticDuration));
            ApplyEstimates(MostLikelyDuration, null, null);
        }

        public void MoveEstimatesForDuration(int duration)
        {
            (int mostLikely, int? optimistic, int? pessimistic) =
                EstimateHelper.MoveForDuration(MostLikelyDuration, OwnOptimisticDuration, OwnPessimisticDuration, duration);
            ApplyEstimates(mostLikely, optimistic, pessimistic);
        }

        public int? TotalSlack => DependentActivity.TotalSlack;

        public int? FreeSlack
        {
            get => DependentActivity.FreeSlack;
            set
            {
                lock (m_DataLock)
                {
                    DependentActivity.FreeSlack = value;
                }
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(InterferingSlack));
                this.RaisePropertyChanged(nameof(DependenciesString));
                this.RaisePropertyChanged(nameof(PlanningDependenciesString));
                this.RaisePropertyChanged(nameof(ResourceDependenciesString));
                this.RaisePropertyChanged(nameof(SuccessorsString));
            }
        }

        public int? InterferingSlack => DependentActivity.InterferingSlack;

        public bool IsCritical => DependentActivity.IsCritical;

        public int? EarliestStartTime
        {
            get => DependentActivity.EarliestStartTime;
            set
            {
                lock (m_DataLock)
                {
                    DependentActivity.EarliestStartTime = value;
                }
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(EarliestStartDateTimeOffset));
                this.RaisePropertyChanged(nameof(EarliestFinishTime));
                this.RaisePropertyChanged(nameof(EarliestFinishDateTimeOffset));
                this.RaisePropertyChanged(nameof(TotalSlack));
                this.RaisePropertyChanged(nameof(IsCritical));
                this.RaisePropertyChanged(nameof(InterferingSlack));
                this.RaisePropertyChanged(nameof(DependenciesString));
                this.RaisePropertyChanged(nameof(PlanningDependenciesString));
                this.RaisePropertyChanged(nameof(ResourceDependenciesString));
                this.RaisePropertyChanged(nameof(SuccessorsString));
            }
        }

        public DateTimeOffset? EarliestStartDateTimeOffset
        {
            get
            {
                if (HasDate(EarliestStartTime))
                {
                    if (MinimumEarliestStartDateTime.HasValue)
                    {
                        return m_DateTimeCalculator.DisplayEarliestStartDate(
                            MinimumEarliestStartDateTime.GetValueOrDefault(),
                            m_DateTimeCalculator.AddDays(
                                ProjectStart,
                                EarliestStartTime.GetValueOrDefault()),
                            Duration);
                    }

                    return m_DateTimeCalculator.DisplayEarliestStartDate(
                        ProjectStart,
                        m_DateTimeCalculator.AddDays(
                            ProjectStart,
                            EarliestStartTime.GetValueOrDefault()),
                        Duration);
                }
                return null;
            }
        }

        public int? LatestStartTime => DependentActivity.LatestStartTime;

        public DateTimeOffset? LatestStartDateTimeOffset
        {
            get
            {
                if (HasDate(LatestStartTime))
                {
                    return m_DateTimeCalculator.DisplayLatestStartDate(
                        EarliestStartDateTimeOffset.GetValueOrDefault(),
                        m_DateTimeCalculator.AddDays(
                            ProjectStart,
                            LatestStartTime.GetValueOrDefault()),
                        Duration);
                }
                return null;
            }
        }

        public int? EarliestFinishTime => DependentActivity.EarliestFinishTime;

        public DateTimeOffset? EarliestFinishDateTimeOffset
        {
            get
            {
                if (HasDate(EarliestFinishTime))
                {
                    return m_DateTimeCalculator.DisplayFinishDate(
                        EarliestStartDateTimeOffset.GetValueOrDefault(),
                        m_DateTimeCalculator.AddDays(
                            ProjectStart,
                            EarliestFinishTime.GetValueOrDefault()),
                        Duration);
                }
                return null;
            }
        }

        public int? LatestFinishTime
        {
            get => DependentActivity.LatestFinishTime;
            set
            {
                lock (m_DataLock)
                {
                    DependentActivity.LatestFinishTime = value;
                }
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(LatestFinishDateTimeOffset));
                this.RaisePropertyChanged(nameof(LatestStartTime));
                this.RaisePropertyChanged(nameof(LatestStartDateTimeOffset));
                this.RaisePropertyChanged(nameof(TotalSlack));
                this.RaisePropertyChanged(nameof(IsCritical));
                this.RaisePropertyChanged(nameof(InterferingSlack));
                this.RaisePropertyChanged(nameof(DependenciesString));
                this.RaisePropertyChanged(nameof(PlanningDependenciesString));
                this.RaisePropertyChanged(nameof(ResourceDependenciesString));
                this.RaisePropertyChanged(nameof(SuccessorsString));
            }
        }

        public DateTimeOffset? LatestFinishDateTimeOffset
        {
            get
            {
                if (HasDate(LatestFinishTime))
                {
                    return m_DateTimeCalculator.DisplayFinishDate(
                        LatestStartDateTimeOffset.GetValueOrDefault(),
                        m_DateTimeCalculator.AddDays(
                            ProjectStart,
                            LatestFinishTime.GetValueOrDefault()),
                        Duration);
                }
                return null;
            }
        }

        public int? MinimumFreeSlack
        {
            get => DependentActivity.MinimumFreeSlack;
            set
            {
                if (value.HasValue && value < 0)
                {
                    value = 0;
                }

                ValidateMinimumFreeSlack(value);

                lock (m_DataLock)
                {
                    DependentActivity.MinimumFreeSlack = value;
                }
                this.RaisePropertyChanged();
            }
        }

        public int? MinimumEarliestStartTime
        {
            get => DependentActivity.MinimumEarliestStartTime;
            set => SetMinimumEarliestStartTimes(value);
        }

        public DateTime? MinimumEarliestStartDateTime
        {
            get => m_MinimumEarliestStartDateTime?.DateTime;
            set
            {
                // Convert to local now using TimeProvider as we do not know
                // if the input is provided as just a datetime from XAML.
                DateTimeOffset? input = value is null ? null : m_DateTimeCalculator.GetLocal(value.Value);
                SetMinimumEarliestStartTimes(input);
            }
        }

        public int? MaximumLatestFinishTime
        {
            get => DependentActivity.MaximumLatestFinishTime;
            set => SetMaximumLatestFinishTimes(value);
        }

        public DateTime? MaximumLatestFinishDateTime
        {
            get
            {
                if (m_MaximumLatestFinishDateTime.HasValue)
                {
                    return m_DateTimeCalculator.MaximumLatestFinishDateOut(
                        EarliestStartDateTimeOffset.GetValueOrDefault(),
                        m_MaximumLatestFinishDateTime.GetValueOrDefault(),
                        Duration).DateTime;
                }

                return null;
            }
            set
            {
                // Convert to local now using TimeProvider as we do not know
                // if the input is provided as just a datetime from XAML.
                DateTimeOffset? input = value is null ? null : m_DateTimeCalculator.GetLocal(value.Value);

                if (input.HasValue)
                {
                    input = m_DateTimeCalculator.MaximumLatestFinishDateIn(
                        EarliestStartDateTimeOffset.GetValueOrDefault(),
                        input.GetValueOrDefault(),
                        Duration);
                }

                SetMaximumLatestFinishTimes(input);
            }
        }

        // The maximum latest finish date as the plan keeps it: the first day after the last day of work, which is the
        // value of MaximumLatestFinishDateTime in the default display mode. The build of a scenario for a save reads this,
        // so that it does not have to change the display mode of the date calculator.
        public DateTime? StoredMaximumLatestFinishDateTime => m_MaximumLatestFinishDateTime?.DateTime;

        public IResourceSelectorViewModel ResourceSelector { get; }

        public IWorkStreamSelectorViewModel WorkStreamSelector { get; }

        public bool OverrideColor
        {
            get => DependentActivity.OverrideColor;
            set
            {
                if (DependentActivity.OverrideColor != value)
                {
                    BeginEdit();
                    lock (m_DataLock)
                    {
                        DependentActivity.OverrideColor = value;
                    }
                    EndEdit();
                }
                this.RaisePropertyChanged();
            }
        }

        public ColorFormatModel ColorFormat
        {
            get => DependentActivity.ColorFormat;
            set
            {
                if (DependentActivity.ColorFormat != value)
                {
                    BeginEdit();
                    lock (m_DataLock)
                    {
                        DependentActivity.ColorFormat = value;
                    }
                    EndEdit();
                }
                this.RaisePropertyChanged();
            }
        }

        public IActivityTrackerSetViewModel TrackerSet { get; }

        public List<ActivityTrackerModel> Trackers => TrackerSet.Trackers;

        public HashSet<int> Dependencies => DependentActivity.Dependencies;

        public HashSet<int> PlanningDependencies => DependentActivity.PlanningDependencies;

        public HashSet<int> ResourceDependencies => DependentActivity.ResourceDependencies;

        public HashSet<int> Successors => DependentActivity.Successors;

        public void SetAsReadOnly()
        {
            lock (m_DataLock)
            {
                DependentActivity.SetAsReadOnly();
            }
        }

        public void SetAsRemovable()
        {
            lock (m_DataLock)
            {
                DependentActivity.SetAsRemovable();
            }
        }

        /// <summary>
        /// Absorbs new resource settings: stores them, rebuilds the resource selector,
        /// and reconciles the activity's target resources against the resources that
        /// now exist. The CoreViewModel invokes this synchronously, under its lock,
        /// whenever its resource settings change - always before a compile can start
        /// against the new settings. It must never be deferred to another thread: the
        /// target sets belong to the live activity that the compiler clones, and a
        /// deferred mutation can tear those clones mid-copy.
        /// </summary>
        public void SetResourceSettings(ResourceSettingsModel resourceSettings)
        {
            ArgumentNullException.ThrowIfNull(resourceSettings);
            m_ResourceSettings = resourceSettings;
            SetNewTargetResources();
        }

        /// <summary>
        /// The work stream counterpart to <see cref="SetResourceSettings"/>.
        /// </summary>
        public void SetWorkStreamSettings(WorkStreamSettingsModel workStreamSettings)
        {
            ArgumentNullException.ThrowIfNull(workStreamSettings);
            m_WorkStreamSettings = workStreamSettings;
            SetNewTargetWorkStreams();
        }

        /// <summary>
        /// Absorbs a new project start: the date every one of this activity's times is
        /// measured from, so moving it changes the minimum earliest start time and
        /// maximum latest finish time the compiler reads. Synchronous for the same
        /// reason as <see cref="SetResourceSettings"/> - those two are live compiler
        /// inputs, and the caller arms a compile immediately afterwards.
        /// </summary>
        public void SetProjectStart(DateTimeOffset projectStart)
        {
            ProjectStart = projectStart;
        }

        /// <summary>
        /// Recalculates the times derived from the stored dates, for when the working
        /// calendar changes underneath them rather than the dates themselves: a holiday
        /// added or removed, or a switch of non-working day mode. The stored dates are
        /// what the plan holds, and the integers the compiler reads are counted along
        /// the calendar between them and the project start, so a calendar change alone
        /// makes those integers wrong. Validation is skipped: nothing the user typed has
        /// changed, so a recount must not start reporting errors against values that
        /// were accepted when they were entered. The warning of a date before the start
        /// of the project stays as it is too: the stored date is then the start, and
        /// it no longer shows what the user gave.
        /// </summary>
        public void UpdateEarliestStartAndLatestFinishDateTimes()
        {
            RefreshStartAndFinishValues();
            RecountConstraints(skipValidation: true, keepWarning: true);
        }

        public DependentActivityModel DeepCopy()
        {
            var activityModel = new ActivityModel
            {
                Id = Id,
                DisplayOrder = DisplayOrder,
                Name = Name ?? string.Empty,
                TargetWorkStreams = [.. TargetWorkStreams],
                TargetResources = [.. TargetResources],
                TargetResourceOperator = TargetResourceOperator,
                AllocatedToResources = [.. AllocatedToResources],
                CanBeRemoved = CanBeRemoved,
                HasNoCost = HasNoCost,
                HasNoBilling = HasNoBilling,
                HasNoEffort = HasNoEffort,
                HasNoRisk = HasNoRisk,
                Duration = Duration,
                MostLikelyDuration = MostLikelyDuration,
                OptimisticDuration = OwnOptimisticDuration,
                PessimisticDuration = OwnPessimisticDuration,
                FreeSlack = FreeSlack,
                TotalSlack = TotalSlack,
                EarliestStartTime = EarliestStartTime,
                LatestStartTime = LatestStartTime,
                EarliestFinishTime = EarliestFinishTime,
                LatestFinishTime = LatestFinishTime,
                MinimumFreeSlack = MinimumFreeSlack,
                MinimumEarliestStartTime = MinimumEarliestStartTime,
                MinimumEarliestStartDateTime = MinimumEarliestStartDateTime,
                MaximumLatestFinishTime = MaximumLatestFinishTime,
                MaximumLatestFinishDateTime = MaximumLatestFinishDateTime,
                OverrideColor = OverrideColor,
                ColorFormat = ColorFormat,
                Notes = Notes ?? string.Empty,
                Trackers = TrackerSet.CloneTrackers(),
            };

            return new DependentActivityModel
            {
                Activity = activityModel,
                Dependencies = [.. Dependencies],
                PlanningDependencies = [.. PlanningDependencies],
                ResourceDependencies = [.. ResourceDependencies],
                Successors = [.. Successors],
            };
        }

        /// <summary>
        /// Takes an independent copy of the underlying activity. This is the input half
        /// of a compilation: the compiler is given these copies rather than the live
        /// activities, so nothing it does can be disturbed by an edit made while it runs,
        /// and no edit can observe the half-written state it would otherwise leave behind.
        /// <see cref="SetCompiledValues"/> is the output half.
        /// </summary>
        /// <remarks>
        /// The trackers are read from the tracker set rather than the underlying activity,
        /// because the tracker set is where they are actually maintained. That read is
        /// outside the lock, as the tracker set guards its own state; trackers are
        /// immutable records, so the copy is coherent whatever else is happening.
        /// </remarks>
        public object CloneObject()
        {
            IDependentActivity activity;

            lock (m_DataLock)
            {
                activity = (IDependentActivity)DependentActivity.CloneObject();
            }

            activity.Trackers.Clear();
            activity.Trackers.AddRange(Trackers);
            return activity;
        }

        /// <summary>
        /// Absorbs the results of a compilation from the compiled copy of this activity.
        /// The output half of the pair described on <see cref="CloneObject"/>.
        /// </summary>
        /// <remarks>
        /// Every value a compilation produces is applied here, and nothing else is: the
        /// times and slack it calculates, the resources it allocated the activity to, the
        /// dependencies that allocation implies, and the successors it derived. The
        /// activity's own inputs - duration, targets, constraints, the dependencies the
        /// user set - are not touched, because a compilation never changes them, and
        /// writing them back would overwrite any edit made while it ran.
        /// <para>
        /// The times go through this view model's own setters rather than straight into
        /// the underlying activity, because those setters are how a compilation's results
        /// have always reached the view: the compiler held the view models themselves as
        /// its graph, so calculating a time called the setter, which announced it along
        /// with everything derived from it. Compiling a copy of the plan must not lose
        /// that, or the grid keeps showing the values from the compilation before.
        /// </para>
        /// <para>
        /// The collections are written first, because the setters that follow announce the
        /// properties derived from them. They are the only part written directly, as they
        /// have no setter of their own; the announcements the times make cover them.
        /// </para>
        /// <para>
        /// None of this arms another compilation. That happens only when an activity is
        /// marked uncompiled, which is a consequence of an edit being committed
        /// (IEditableObject.EndEdit), never of a value being announced.
        /// </para>
        /// </remarks>
        public void SetCompiledValues(IDependentActivity compiledActivity)
        {
            ArgumentNullException.ThrowIfNull(compiledActivity);

            if (compiledActivity.Id != Id)
            {
                throw new ArgumentException(
                    $@"The compiled activity must be the compiled copy of this activity, but its ID is {compiledActivity.Id} and this activity's ID is {Id}.",
                    nameof(compiledActivity));
            }

            lock (m_DataLock)
            {
                DependentActivity.AllocatedToResources.Clear();
                DependentActivity.AllocatedToResources.UnionWith(compiledActivity.AllocatedToResources);

                DependentActivity.ResourceDependencies.Clear();
                DependentActivity.ResourceDependencies.UnionWith(compiledActivity.ResourceDependencies);

                DependentActivity.Successors.Clear();
                DependentActivity.Successors.UnionWith(compiledActivity.Successors);
            }

            // Outside the lock: these announce, and nothing may be announced while the
            // lock is held (ARCHITECTURE section 7 rules 6 and 11).
            EarliestStartTime = compiledActivity.EarliestStartTime;
            LatestFinishTime = compiledActivity.LatestFinishTime;
            FreeSlack = compiledActivity.FreeSlack;
        }

        #endregion

        #region IEditableObject Members

        private bool m_IsDirty;

        public void BeginEdit()
        {
            // Bug Fix: Windows Controls call EndEdit twice; Once
            // from IEditableCollectionView, and once from BindingGroup.
            // This makes sure it only happens once after a BeginEdit.
            m_IsDirty = true;
        }

        public void EndEdit()
        {
            if (m_IsDirty)
            {
                m_IsDirty = false;
                UpdateActivityTargetResources();
                UpdateActivityTargetWorkStreams();
                TrackerSet.RefreshIndex();

                // First, before anything announces the edit: a compilation that is running has not seen it, and
                // must not be able to publish and call the plan current in between (ARCHITECTURE section 7 rule 14).
                // The wait for the core lock that the next line makes used to order the edit after the compilation.
                if (!IsEditMuted)
                {
                    m_CoreViewModel.NoteInputsChanged();
                }

                m_CoreViewModel.IsProjectScenarioUpdated = true;

                if (!IsEditMuted)
                {
                    IsCompiled = false;
                }
            }
        }

        public void CancelEdit()
        {
            m_IsDirty = false;
        }

        #endregion

        #region IMuteEdits Members

        private bool m_IsEditMuted;
        public bool IsEditMuted
        {
            get => m_IsEditMuted;
            set => this.RaiseAndSetIfChanged(ref m_IsEditMuted, value);
        }

        #endregion

        #region IStartSubscriptions Members

        public void StartSubscriptions()
        {
            if (!m_SubscriptionLifetime.TryStart())
            {
                return;
            }

            TrackerSet.StartSubscriptions();
        }

        #endregion

        #region IKillSubscriptions Members

        public void KillSubscriptions()
        {
            m_SubscriptionLifetime.Kill();
            m_DateTimeCalculatorDisplayModeSub?.Dispose();
            m_CompilationSub?.Dispose();
            TrackerSet.KillSubscriptions();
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
                KillSubscriptions();
                TrackerSet.Dispose();
                m_ShowDates?.Dispose();
                m_HasResources?.Dispose();
                m_HasWorkStreams?.Dispose();
            }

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

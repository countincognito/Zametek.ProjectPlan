using Avalonia;
using ReactiveUI;
using ScottPlot;
using ScottPlot.Plottables;
using System.Data;
using System.Globalization;
using System.Reactive;
using System.Reactive.Linq;
using System.Text;
using System.Windows.Input;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace Zametek.ViewModel.ProjectPlan
{
    public class GanttChartManagerViewModel
        : ToolViewModelBase, IGanttChartManagerViewModel, IScottPlotViewModel
    {
        #region Fields

        private readonly Lock m_Lock;

        private static readonly IList<IFileFilter> s_ExportFileFilters =
            [
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImageJpegFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_ImageJpegFilePattern
                    ]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImagePngFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_ImagePngFilePattern
                    ]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImageBmpFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_ImageBmpFilePattern
                    ]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImageWebpFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_ImageWebpFilePattern
                    ]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImageSvgFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_ImageSvgFilePattern
                    ]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_PdfFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_PdfFilePattern
                    ]
                }
            ];

        private readonly ICoreViewModel m_CoreViewModel;
        private readonly ISettingService m_SettingService;
        private readonly IDialogService m_DialogService;
        private readonly IDateTimeCalculator m_DateTimeCalculator;
        private readonly IScottPlotImageExporter m_ScottPlotImageExporter;

        // Reclaims the unmanaged Skia memory of each plot this view model replaces.
        private readonly PlotRetirer m_PlotRetirer;

        // The reactive pipelines, made by StartSubscriptions and not by the constructor: see IStartSubscriptions.
        private readonly SubscriptionLifetime m_SubscriptionLifetime = new();
        private IDisposable? m_BuildGanttChartPlotModelSub;

        // The work stream of an activity that targets none, for the chart that groups by work stream.
        private static readonly IReadOnlyCollection<int> s_DefaultWorkStream = [default];

        private const double c_ExportLabelHeightCorrection = 1.2;
        private const double c_YAxisMinimum = -1.0;
        private const double c_BarSize = 0.5;
        private const double c_TrackerCorrection = c_BarSize / 2.0;

        private const double c_ArrowHeadDelta = 0.03;
        private const float c_ArrowHeadWidth = 6.0f;
        private const float c_ArrowHeadLength = 14.0f;
        private const float c_ArrowHeadHeight = 8.0f;

        private const float c_VerticalLineWidth = 2.0f;

        #endregion

        #region Ctors

        public GanttChartManagerViewModel(
            ICoreViewModel coreViewModel,
            ISettingService settingService,
            IDialogService dialogService,
            IDateTimeCalculator dateTimeCalculator,
            IScottPlotImageExporter scottPlotImageExporter,
            IUIDispatcher uiDispatcher)
        {
            ArgumentNullException.ThrowIfNull(coreViewModel);
            ArgumentNullException.ThrowIfNull(settingService);
            ArgumentNullException.ThrowIfNull(dialogService);
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            ArgumentNullException.ThrowIfNull(scottPlotImageExporter);
            ArgumentNullException.ThrowIfNull(uiDispatcher);
            m_Lock = new();
            m_CoreViewModel = coreViewModel;
            m_SettingService = settingService;
            m_DialogService = dialogService;
            m_DateTimeCalculator = dateTimeCalculator;
            m_ScottPlotImageExporter = scottPlotImageExporter;

            ActivitySelector = new GanttActivitySelectorViewModel(m_CoreViewModel, uiDispatcher);

            m_GanttChartPlotModel = new Plot();
            m_PlotRetirer = new PlotRetirer(uiDispatcher);

            ResetGanttChartCommand = ReactiveCommand.CreateFromTask(ResetGanttChartAsync);
            ChangeGroupByModeCommand = ReactiveCommand.CreateFromTask<GroupByMode>(ChangeGroupByModeAsync);
            ChangeAnnotationStyleCommand = ReactiveCommand.CreateFromTask<AnnotationStyle>(ChangeAnnotationStyleAsync);

            {
                ReactiveCommand<RxVoid, RxVoid> saveGanttChartImageFileCommand = ReactiveCommand.CreateFromTask(SaveGanttChartImageFileAsync);
                SaveGanttChartImageFileCommand = saveGanttChartImageFileCommand;
            }

            m_IsBusy = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.IsBusy)
                .ToProperty(this, rcm => rcm.IsBusy);

            m_HasStaleOutputs = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.HasStaleOutputs)
                .ToProperty(this, rcm => rcm.HasStaleOutputs);

            m_HasCompilationErrors = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.HasCompilationErrors)
                .ToProperty(this, rcm => rcm.HasCompilationErrors);

            m_GroupByMode = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartGroupByMode)
                .ToProperty(this, rcm => rcm.GroupByMode);

            m_AnnotationStyle = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartAnnotationStyle)
                .ToProperty(this, rcm => rcm.AnnotationStyle);

            m_ShowGroupLabels = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowGroupLabels)
                .ToProperty(this, rcm => rcm.ShowGroupLabels);

            m_ShowProjectFinish = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowProjectFinish)
                .ToProperty(this, rcm => rcm.ShowProjectFinish);

            m_ShowTracking = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowTracking)
                .ToProperty(this, rcm => rcm.ShowTracking);

            m_ShowToday = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowToday)
                .ToProperty(this, rcm => rcm.ShowToday);

            m_ShowMilestones = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowMilestones)
                .ToProperty(this, rcm => rcm.ShowMilestones);

            m_ShowSlack = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowSlack)
                .ToProperty(this, rcm => rcm.ShowSlack);

            m_ShowHidden = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowHidden)
                .ToProperty(this, rcm => rcm.ShowHidden);

            m_ShowNonWorkingDays = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowNonWorkingDays)
                .ToProperty(this, rcm => rcm.ShowNonWorkingDays);

            m_ShowDates = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.ShowDates)
                .ToProperty(this, rcm => rcm.ShowDates);

            m_IsGrouped = this
                .WhenAnyValue(
                    rcm => rcm.GroupByMode,
                    (groupByMode) => groupByMode != GroupByMode.None)
                .ToProperty(this, rcm => rcm.IsGrouped);

            m_IsAnnotated = this
                .WhenAnyValue(
                    rcm => rcm.AnnotationStyle,
                    (annotationStyle) => annotationStyle != AnnotationStyle.None)
                .ToProperty(this, rcm => rcm.IsAnnotated);

            // We need to use an enum because raised changes on bools aren't always captured.
            // https://github.com/reactiveui/ReactiveUI/issues/3846
            m_BoolAccumulator = this
                .WhenAnyValue(
                    rcm => rcm.ShowDates,
                    rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.UseClassicDates,
                    rcm => rcm.ShowGroupLabels,
                    rcm => rcm.ShowProjectFinish,
                    rcm => rcm.ShowTracking,
                    rcm => rcm.ShowToday,
                    rcm => rcm.ShowMilestones,
                    rcm => rcm.ShowSlack,
                    rcm => rcm.ShowNonWorkingDays,
                    rcm => rcm.ShowHidden,
                    (x, _, _, _, _, _, _, _, _, _) =>
                    {
                        if (m_BoolAccumulator is null
                            || m_BoolAccumulator.Value == BoolToggle.Up)
                        {
                            return BoolToggle.Down;
                        }
                        return BoolToggle.Up;
                    })
                .ToProperty(this, rcm => rcm.BoolAccumulator);

            Id = Resource.ProjectPlan.Titles.Title_GanttChartView;
            Title = Resource.ProjectPlan.Titles.Title_GanttChartView;
        }

        #endregion

        #region Properties

        private readonly ObservableAsPropertyHelper<BoolToggle> m_BoolAccumulator;
        public BoolToggle BoolAccumulator => m_BoolAccumulator.Value;

        private Plot m_GanttChartPlotModel;
        public Plot GanttChartPlotModel
        {
            get
            {
                return m_GanttChartPlotModel;
            }
            private set
            {
                lock (m_Lock)
                {
                    this.RaiseAndSetIfChanged(ref m_GanttChartPlotModel, value);
                }
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_IsGrouped;
        public bool IsGrouped => m_IsGrouped.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsAnnotated;
        public bool IsAnnotated => m_IsAnnotated.Value;

        public object? ImageBounds { get; set; }

        #endregion

        #region Private Methods

        private async Task BuildGanttChartPlotModelAsync()
        {
            try
            {
                // Plot models are plain ScottPlot objects with no UI-thread
                // affinity, so build on the subscription's taskpool thread; the
                // property raise marshals to the UI through the binding, and
                // PlotRetirer keeps the outgoing plot alive until the UI has
                // moved on.
                lock (m_Lock)
                {
                    BuildGanttChartPlotModel();
                }
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private static Plot BuildGanttChartPlotModelInternal(
            IDateTimeCalculator dateTimeCalculator,
            ResourceSeriesSetModel resourceSeriesSet,
            ResourceSettingsModel resourceSettingsSettings,
            GraphSettingsModel graphSettings,
            WorkStreamSettingsModel workStreamSettings,
            DateTimeOffset projectStart,
            string projectFinish,
            int? duration,
            DateTimeOffset today,
            bool showToday,
            bool showMilestones,
            bool showSlack,
            bool showDates,
            bool showNonWorkingDays,
            IGraphCompilation<int, int, int, IDependentActivity> graphCompilation,
            GroupByMode groupByMode,
            AnnotationStyle annotationStyle,
            bool labelGroups,
            bool showProjectFinish,
            bool showTracking,
            IEnumerable<int> highlightActivityConnections,
            HiddenFromCharts hidden,
            BaseTheme baseTheme)
        {
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            ArgumentNullException.ThrowIfNull(resourceSeriesSet);
            ArgumentNullException.ThrowIfNull(resourceSettingsSettings);
            ArgumentNullException.ThrowIfNull(graphSettings);
            ArgumentNullException.ThrowIfNull(workStreamSettings);
            ArgumentNullException.ThrowIfNull(graphCompilation);
            ArgumentNullException.ThrowIfNull(hidden);

            // A hidden activity has no bar, and no connection arrow to it or from it: its selection shows nothing.
            highlightActivityConnections = [.. highlightActivityConnections.Where(x => !hidden.IsActivityHidden(x))];

            var plotModel = new Plot();

            foreach (var grid in plotModel.Axes.AllGrids)
            {
                grid.YAxisStyle.IsVisible = false;
            }

            if (!graphCompilation.DependentActivities.Any())
            {
                return plotModel.SetBaseTheme(baseTheme);
            }

            int startTime = resourceSeriesSet.ResourceSchedules
                .Select(x => x.StartTime)
                .DefaultIfEmpty().Max();

            int finishTime = resourceSeriesSet.ResourceSchedules
                .Select(x => x.FinishTime)
                .DefaultIfEmpty().Max();

            if (duration is not null
                && duration > finishTime)
            {
                finishTime = duration.GetValueOrDefault();
            }

            IXAxis xAxis = BuildResourceChartXAxis(plotModel, dateTimeCalculator, startTime, finishTime, showDates, projectStart);
            double minXValue = xAxis.Min;
            double maxXValue = xAxis.Max;

            if (double.IsNegativeInfinity(minXValue)
                || double.IsPositiveInfinity(minXValue))
            {
                minXValue = 0;
            }
            if (double.IsNegativeInfinity(maxXValue)
                || double.IsPositiveInfinity(maxXValue))
            {
                maxXValue = 0;
            }

            var colorFormatLookup = new SlackColorFormatLookup(graphSettings.ActivitySeverities);
            string startEndFormat = showDates ? DateTimeCalculator.DateFormat : "0";

            var bars = new List<Bar>();
            var highlights = new List<IPlottable>();
            var labels = new List<string>();

            // True when the build leaves out a part that the chart shows with "Show Hidden" on: then the chart says that it
            // does not show some parts (T086). A switch that changes nothing in this chart gives no note.
            bool leavesSomethingOut = false;

            // Pad out the bottom of the chart.
            bars.Add(BuildEmptyBar(maxXValue));
            labels.Add(string.Empty);

            switch (groupByMode)
            {
                case GroupByMode.None:
                    {
                        // Add all the activities (in reverse display order).

                        leavesSomethingOut |= graphCompilation
                            .DependentActivities
                            .Any(x => !x.IsDummy && hidden.IsActivityHidden(x.Id));

                        IOrderedEnumerable<IDependentActivity> orderedActivities = graphCompilation
                            .DependentActivities
                            .Where(x => !x.IsDummy && !hidden.IsActivityHidden(x.Id))
                            .OrderByDescending(x => x.EarliestStartTime)
                            .ThenByDescending(x => x.TotalSlack);

                        foreach (IDependentActivity activity in orderedActivities)
                        {
                            int activityStartTime = activity.EarliestStartTime ?? 0;
                            int activityFinishTime = activity.EarliestFinishTime ?? 0;

                            if (showSlack)
                            {
                                // Extend the annotation to the latest finish time of the last activity, if it has one.
                                if (activity.LatestFinishTime.HasValue
                                    && activityFinishTime < activity.LatestFinishTime)
                                {
                                    activityFinishTime = activity.LatestFinishTime.GetValueOrDefault();
                                }
                            }

                            int minimumY = labels.Count;

                            AddBarItemToSeries(
                                dateTimeCalculator,
                                projectStart,
                                showDates,
                                showTracking,
                                colorFormatLookup,
                                bars,
                                labels,
                                highlights,
                                activity,
                                highlightActivityConnections);

                            switch (annotationStyle)
                            {
                                case AnnotationStyle.None:
                                    break;
                                case AnnotationStyle.Plain:
                                    {
                                        Color resourceColor = Colors.Blue;
                                        Color fillColor = resourceColor.WithAlpha(ColorHelper.AnnotationATransparent);

                                        AddAnnotationToPlot(
                                            dateTimeCalculator,
                                            projectStart,
                                            showDates,
                                            labelGroups,
                                            plotModel,
                                            minXValue,
                                            bars,
                                            labels,
                                            activity.Name ?? string.Empty,
                                            activityStartTime,
                                            activityFinishTime,
                                            minimumY,
                                            resourceColor,
                                            fillColor);
                                    }
                                    break;
                                case AnnotationStyle.Color:
                                    {
                                        Avalonia.Media.Color slackColor = colorFormatLookup.FindSlackColor(activity.TotalSlack);
                                        Color resourceColor = ColorHelper.AvaloniaColorToScottPlotColor(slackColor);
                                        Color fillColor = resourceColor.WithAlpha(ColorHelper.AnnotationALight);

                                        AddAnnotationToPlot(
                                            dateTimeCalculator,
                                            projectStart,
                                            showDates,
                                            labelGroups,
                                            plotModel,
                                            minXValue,
                                            bars,
                                            labels,
                                            activity.Name ?? string.Empty,
                                            activityStartTime,
                                            activityFinishTime,
                                            minimumY,
                                            resourceColor,
                                            fillColor);
                                    }
                                    break;
                                default:
                                    throw new ArgumentOutOfRangeException(nameof(annotationStyle));
                            }
                        }

                        // Add an extra row for padding.
                        // This item will appear at the top of the grouping.

                        bars.Add(BuildEmptyBar(minXValue));
                        labels.Add(string.Empty);
                    }

                    break;
                case GroupByMode.Resource:
                    {
                        // Find all the resource series with at least 1 scheduled activity, but those of the hidden resources.

                        leavesSomethingOut |= resourceSeriesSet.Combined
                            .Any(x => x.ResourceSchedule.ScheduledActivities.Count != 0
                                && (hidden.IsResourceHidden(x.ResourceSchedule.Resource.Id)
                                    || x.ResourceSchedule.ScheduledActivities.Any(y => hidden.IsActivityHidden(y.Id))));

                        IEnumerable<ResourceSeriesModel> scheduledResourceSeriesSet = resourceSeriesSet.Combined
                            .Where(x => x.ResourceSchedule.ScheduledActivities.Count != 0
                                && !hidden.IsResourceHidden(x.ResourceSchedule.Resource.Id));

                        // Record the resource name, and the scheduled activities (in order). A hidden activity is in no
                        // group, and a group with no activity that the chart shows is not in the chart.

                        var scheduledResourceActivitiesSet =
                            new List<(string ResourceName, ColorFormatModel ColorFormat, int DisplayOrder, IList<ScheduledActivityModel> ScheduledActivities)>();

                        foreach (ResourceSeriesModel resourceSeries in scheduledResourceSeriesSet)
                        {
                            IList<ScheduledActivityModel> orderedScheduledActivities = [.. resourceSeries
                                    .ResourceSchedule.ScheduledActivities
                                    .Where(x => !hidden.IsActivityHidden(x.Id))
                                    .OrderByDescending(x => x.StartTime)];

                            if (orderedScheduledActivities.Count == 0)
                            {
                                continue;
                            }

                            scheduledResourceActivitiesSet.Add(
                                (resourceSeries.Title, resourceSeries.ColorFormat, resourceSeries.DisplayOrder, orderedScheduledActivities));
                        }

                        // Order the set according to the display order, followed by the start times of the first activity for each resource.

                        IList<(string, ColorFormatModel, int, IList<ScheduledActivityModel>)> orderedScheduledResourceActivitiesSet = scheduledResourceActivitiesSet
                            .OrderBy(x => x.DisplayOrder)
                            .ThenBy(x => x.ScheduledActivities.OrderBy(y => y.StartTime)
                                .FirstOrDefault()?.StartTime ?? 0)
                            .ThenByDescending(x => x.ScheduledActivities.OrderBy(y => y.FinishTime)
                                .LastOrDefault()?.FinishTime ?? 0)
                            .ToList();

                        Dictionary<int, IDependentActivity> activityLookup = graphCompilation.DependentActivities.ToDictionary(x => x.Id);

                        foreach ((string resourceName, ColorFormatModel colorFormat, int displayOrder, IList<ScheduledActivityModel> scheduledActivities) in orderedScheduledResourceActivitiesSet)
                        {
                            IEnumerable<ScheduledActivityModel> orderedScheduledActivities = scheduledActivities;

                            ScheduledActivityModel? firstItem = orderedScheduledActivities.OrderBy(x => x.StartTime).FirstOrDefault();
                            ScheduledActivityModel? lastItem = orderedScheduledActivities.OrderByDescending(x => x.FinishTime).FirstOrDefault();

                            int resourceStartTime = firstItem?.StartTime ?? 0;
                            int resourceFinishTime = lastItem?.FinishTime ?? 0;

                            if (showSlack)
                            {
                                // Extend the annotation to the latest finish time of the last activity, if it has one.
                                if (lastItem is not null)
                                {
                                    if (activityLookup.TryGetValue(lastItem.Id, out IDependentActivity? activity)
                                        && activity.LatestFinishTime.HasValue
                                        && resourceFinishTime < activity.LatestFinishTime)
                                    {
                                        resourceFinishTime = activity.LatestFinishTime.GetValueOrDefault();
                                    }
                                }
                            }

                            int minimumY = labels.Count;

                            // Now add the scheduled activities (again, in reverse display order).

                            foreach (ScheduledActivityModel scheduledActivity in orderedScheduledActivities)
                            {
                                if (activityLookup.TryGetValue(scheduledActivity.Id, out IDependentActivity? activity))
                                {
                                    AddBarItemToSeries(
                                        dateTimeCalculator,
                                        projectStart,
                                        showDates,
                                        showTracking,
                                        colorFormatLookup,
                                        bars,
                                        labels,
                                        highlights,
                                        activity,
                                        highlightActivityConnections);
                                }
                            }

                            switch (annotationStyle)
                            {
                                case AnnotationStyle.None:
                                    break;
                                case AnnotationStyle.Plain:
                                    {
                                        Color resourceColor = Colors.Blue;
                                        Color fillColor = resourceColor.WithAlpha(ColorHelper.AnnotationATransparent);

                                        AddAnnotationToPlot(
                                            dateTimeCalculator,
                                            projectStart,
                                            showDates,
                                            labelGroups,
                                            plotModel,
                                            minXValue,
                                            bars,
                                            labels,
                                            resourceName,
                                            resourceStartTime,
                                            resourceFinishTime,
                                            minimumY,
                                            resourceColor,
                                            fillColor);
                                    }
                                    break;
                                case AnnotationStyle.Color:
                                    {
                                        Color resourceColor = ColorHelper.ColorFormatToScottPlotColor(colorFormat);
                                        Color fillColor = resourceColor.WithAlpha(ColorHelper.AnnotationALight);

                                        AddAnnotationToPlot(
                                            dateTimeCalculator,
                                            projectStart,
                                            showDates,
                                            labelGroups,
                                            plotModel,
                                            minXValue,
                                            bars,
                                            labels,
                                            resourceName,
                                            resourceStartTime,
                                            resourceFinishTime,
                                            minimumY,
                                            resourceColor,
                                            fillColor);
                                    }
                                    break;
                                default:
                                    throw new ArgumentOutOfRangeException(nameof(annotationStyle));
                            }
                        }

                        // Add an extra row for padding.
                        // This item will appear at the top of the grouping.

                        bars.Add(BuildEmptyBar(minXValue));
                        labels.Add(string.Empty);
                    }

                    break;
                case GroupByMode.WorkStream:
                    {
                        // Pivot the scheduled activities so that they are grouped by work stream IDs.

                        // Gather all the used work stream

                        var workStreamLookup = new Dictionary<int, WorkStreamModel>
                        {
                            // Include a catch-all work stream as default.

                            [default] =
                            new()
                            {
                                Id = default,
                                Name = Resource.ProjectPlan.Labels.Label_DefaultWorkStream,
                                ColorFormat = ColorHelper.Black(),
                                DisplayOrder = -1
                            }
                        };

                        foreach (WorkStreamModel workStream in workStreamSettings.WorkStreams)
                        {
                            workStreamLookup[workStream.Id] = workStream;
                        }

                        // Go through all the activities (in reverse display order).

                        IOrderedEnumerable<IDependentActivity> orderedActivities = graphCompilation
                            .DependentActivities
                            .OrderByDescending(x => x.EarliestStartTime)
                            .ThenByDescending(x => x.TotalSlack);

                        // Create a scheduled activity lookup.

                        Dictionary<int, ScheduledActivityModel> scheduledActivityLookup = resourceSeriesSet.Combined
                            .SelectMany(x => x.ResourceSchedule.ScheduledActivities)
                            .DistinctBy(x => x.Id)
                            .ToDictionary(x => x.Id);

                        // Split the activities according to work stream ID.

                        Dictionary<int, IList<ScheduledActivityModel>> activitiesByWorkStream = [];

                        foreach (IDependentActivity activity in orderedActivities)
                        {
                            if (!scheduledActivityLookup.ContainsKey(activity.Id))
                            {
                                continue;
                            }

                            if (hidden.IsActivityHidden(activity.Id))
                            {
                                leavesSomethingOut = true;
                                continue;
                            }

                            ScheduledActivityModel scheduledActivity = scheduledActivityLookup[activity.Id];

                            // If no work streams are targetted, then use the default. The set of the activity belongs
                            // to the compilation, which other threads read and clone: the default goes into a set of
                            // this build, and never into the set of the activity.

                            IReadOnlyCollection<int> targetWorkStreams = activity.TargetWorkStreams.Count == 0
                                ? s_DefaultWorkStream
                                : activity.TargetWorkStreams;

                            // Cycle through each work stream and add the scheduled activity where required. A hidden work
                            // stream has no group. An activity that is not hidden has a work stream that is not hidden.

                            foreach (int workStreamId in targetWorkStreams)
                            {
                                if (hidden.IsWorkStreamHidden(workStreamId))
                                {
                                    leavesSomethingOut = true;
                                    continue;
                                }

                                if (!activitiesByWorkStream.TryGetValue(workStreamId, out IList<ScheduledActivityModel>? scheduledActivities))
                                {
                                    scheduledActivities = [];
                                    activitiesByWorkStream.Add(workStreamId, scheduledActivities);
                                }

                                scheduledActivities.Add(scheduledActivity);
                            }
                        }

                        // Check all the work stream IDs that are used can be found in the lookup.
                        // Otherwise return early.

                        if (!activitiesByWorkStream.Keys.ToHashSet().IsSubsetOf(workStreamLookup.Keys))
                        {
                            return plotModel.SetBaseTheme(baseTheme);
                        }

                        // Order the set according to display order, followed by the start times of the first activity for each work stream.

                        IList<(int WorkStreamId, IList<ScheduledActivityModel>)> orderedActivitiesByWorkStream = activitiesByWorkStream
                            .OrderBy(x => workStreamLookup[x.Key].DisplayOrder)
                            .ThenBy(x => x.Value.OrderBy(y => y.StartTime)
                                .FirstOrDefault()?.StartTime ?? 0)
                            .ThenByDescending(x => x.Value.OrderBy(y => y.FinishTime)
                                .LastOrDefault()?.FinishTime ?? 0)
                            .Select(x => (x.Key, x.Value))
                            .ToList();

                        Dictionary<int, IDependentActivity> workStreamActivityLookup = graphCompilation.DependentActivities.ToDictionary(x => x.Id);

                        foreach ((int workStreamId, IList<ScheduledActivityModel> scheduledActivities) in orderedActivitiesByWorkStream)
                        {
                            IEnumerable<ScheduledActivityModel> orderedScheduledActivities = scheduledActivities;

                            ScheduledActivityModel? firstItem = orderedScheduledActivities.OrderBy(x => x.StartTime).FirstOrDefault();
                            ScheduledActivityModel? lastItem = orderedScheduledActivities.OrderByDescending(x => x.FinishTime).FirstOrDefault();

                            int workStreamStartTime = firstItem?.StartTime ?? 0;
                            int workStreamFinishTime = lastItem?.FinishTime ?? 0;

                            if (showSlack)
                            {
                                // Extend the annotation to the latest finish time of the last activity, if it has one.
                                if (lastItem is not null)
                                {
                                    if (workStreamActivityLookup.TryGetValue(lastItem.Id, out IDependentActivity? activity)
                                        && activity.LatestFinishTime.HasValue
                                        && workStreamFinishTime < activity.LatestFinishTime)
                                    {
                                        workStreamFinishTime = activity.LatestFinishTime.GetValueOrDefault();
                                    }
                                }
                            }

                            int minimumY = labels.Count;

                            // Now add the scheduled activities (again, in reverse display order).

                            foreach (ScheduledActivityModel scheduledActivity in orderedScheduledActivities)
                            {
                                if (workStreamActivityLookup.TryGetValue(scheduledActivity.Id, out IDependentActivity? activity))
                                {
                                    AddBarItemToSeries(
                                        dateTimeCalculator,
                                        projectStart,
                                        showDates,
                                        showTracking,
                                        colorFormatLookup,
                                        bars,
                                        labels,
                                        highlights,
                                        activity,
                                        highlightActivityConnections);
                                }
                            }

                            switch (annotationStyle)
                            {
                                case AnnotationStyle.None:
                                    break;
                                case AnnotationStyle.Plain:
                                    {
                                        WorkStreamModel workStreamModel = workStreamLookup[workStreamId];
                                        Color workStreamColor = Colors.Blue;
                                        Color fillColor = workStreamColor.WithAlpha(ColorHelper.AnnotationATransparent);

                                        AddAnnotationToPlot(
                                            dateTimeCalculator,
                                            projectStart,
                                            showDates,
                                            labelGroups,
                                            plotModel,
                                            minXValue,
                                            bars,
                                            labels,
                                            workStreamModel.Name,
                                            workStreamStartTime,
                                            workStreamFinishTime,
                                            minimumY,
                                            workStreamColor,
                                            fillColor);
                                    }
                                    break;
                                case AnnotationStyle.Color:
                                    {
                                        WorkStreamModel workStreamModel = workStreamLookup[workStreamId];
                                        Color workStreamColor = ColorHelper.ColorFormatToScottPlotColor(workStreamModel.ColorFormat);
                                        Color fillColor = workStreamColor.WithAlpha(ColorHelper.AnnotationALight);

                                        AddAnnotationToPlot(
                                            dateTimeCalculator,
                                            projectStart,
                                            showDates,
                                            labelGroups,
                                            plotModel,
                                            minXValue,
                                            bars,
                                            labels,
                                            workStreamModel.Name,
                                            workStreamStartTime,
                                            workStreamFinishTime,
                                            minimumY,
                                            workStreamColor,
                                            fillColor);
                                    }
                                    break;
                                default:
                                    throw new ArgumentOutOfRangeException(nameof(annotationStyle));
                            }
                        }

                        // Add an extra row for padding.
                        // This item will appear at the top of the grouping.

                        bars.Add(BuildEmptyBar(minXValue));
                        labels.Add(string.Empty);
                    }

                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(groupByMode), @$"{Resource.ProjectPlan.Messages.Message_UnknownGroupByMode} {groupByMode}");
            }

            // Collect non-working day shade rectangles when the x-axis is date-based.
            // These are inserted behind all other plottables after the bar plot is created.
            var nonWorkingDayShades = new List<IPlottable>();

            if (showDates && showNonWorkingDays)
            {
                DateTime iterDate = DateTime.FromOADate(minXValue).Date;
                DateTime endDate = DateTime.FromOADate(maxXValue).Date;
                double shadingTop = labels.Count + 1.0;

                while (iterDate < endDate)
                {
                    DateTimeOffset iterDateOffset = dateTimeCalculator.GetLocal(iterDate);

                    if (dateTimeCalculator.IsNonWorkingDay(iterDateOffset))
                    {
                        nonWorkingDayShades.Add(new HolidayRectangle
                        {
                            X1 = iterDate.ToOADate(),
                            X2 = iterDate.ToOADate() + 1.0,
                            Y1 = 1,
                            Y2 = shadingTop,
                            FillColor = Colors.Black.WithAlpha(ColorHelper.AnnotationAHoliday),
                            LineColor = Colors.Transparent,
                            LineWidth = 0,
                        });
                    }

                    iterDate = iterDate.AddDays(1);
                }
            }

            // Add an extra row for to ensure the graph has a right edge near the project finish time.
            bars.Add(BuildEmptyBar(maxXValue));

            if (showProjectFinish)
            {
                var projectFinishDisplay = new StringBuilder(Resource.ProjectPlan.Labels.Label_ProjectFinish);
                projectFinishDisplay.Append(' ');
                projectFinishDisplay.Append(projectFinish);

                double finishTimeX = ChartHelper.CalculateChartFinishTimeXValue(
                    finishTime,
                    showDates,
                    projectStart,
                    dateTimeCalculator);
                double finishTimeY = labels.Count;

                Annotation annotation = plotModel.Add.Annotation(projectFinishDisplay.ToString(), Alignment.UpperRight);
                annotation.LabelBackgroundColor = Colors.Transparent;
                annotation.LabelBorderColor = Colors.Transparent;
                annotation.LabelShadowColor = Colors.Transparent;
            }

            // Enumerate the bar series and set the position of each bar.
            for (int i = 0; i < bars.Count; i++)
            {
                var bar = bars[i];
                bar.Position = i + 1;
            }

            BarPlot barPlot = plotModel.Add.Bars(bars);
            barPlot.Horizontal = true;

            // Non-working day shades go at the lowest level so they render behind everything.
            for (int i = 0; i < nonWorkingDayShades.Count; i++)
            {
                plotModel.PlottableList.Insert(i, nonWorkingDayShades[i]);
            }

            // Highlights (above the bar plot).
            plotModel.PlottableList.AddRange(highlights);

            if (showToday)
            {
                (int? intValue, _) = dateTimeCalculator.CalculateTimeAndDateTime(projectStart, today);

                if (intValue is not null)
                {
                    double todayTimeX = ChartHelper.CalculateChartStartTimeXValue(
                        intValue.GetValueOrDefault(),
                        showDates,
                        projectStart,
                        dateTimeCalculator);

                    plotModel.Add.VerticalLine(
                        todayTimeX,
                        width: c_VerticalLineWidth,
                        pattern: LinePattern.Dotted);
                }
            }

            if (showMilestones)
            {
                leavesSomethingOut |= graphCompilation
                    .DependentActivities
                    .Any(x => x.Duration == 0 && hidden.IsActivityHidden(x.Id));

                List<IDependentActivity> milestones = [.. graphCompilation
                    .DependentActivities
                    .OrderBy(x => x.EarliestStartTime)
                    .Where(x => x.Duration == 0 && !hidden.IsActivityHidden(x.Id))];

                var milestoneArrows = new List<AnnotatedArrow>();

                foreach (IDependentActivity milestone in milestones)
                {
                    int id = milestone.Id;
                    string formattedId = id.ToString(CultureInfo.InvariantCulture);
                    string label = string.IsNullOrWhiteSpace(milestone.Name) ? formattedId : $"{milestone.Name} ({formattedId})";

                    double milestoneTimeX = ChartHelper.CalculateChartStartTimeXValue(
                        milestone.EarliestStartTime.GetValueOrDefault(),
                        showDates,
                        projectStart,
                        dateTimeCalculator);

                    // When no activity connections are selected.
                    bool hasNoHighlightActivityConnections = !highlightActivityConnections.Any();

                    // When the activity is highlighted as a connection.
                    bool highlightAsActivity = highlightActivityConnections.Contains(id);

                    AnnotatedArrow milestoneArrow = MilestoneAnnotation(
                        milestoneTimeX,
                        c_ArrowHeadHeight,
                        label,
                        hasNoHighlightActivityConnections || highlightAsActivity ? Colors.Yellow : Colors.White);

                    milestoneArrows.Add(milestoneArrow);
                }

                plotModel.PlottableList.AddRange(milestoneArrows);
            }

            // Style the plot so the bars start on the left edge.
            plotModel.Axes.Margins(left: 0, right: 0, bottom: 0, top: 0);

            BuildResourceChartYAxis(plotModel, labels);

            plotModel.Axes.AutoScale();

            if (leavesSomethingOut)
            {
                plotModel.ShowFilteredNote();
            }

            return plotModel.SetBaseTheme(baseTheme);
        }

        private static void AddAnnotationToPlot(
            IDateTimeCalculator dateTimeCalculator,
            DateTimeOffset projectStart,
            bool showDates,
            bool labelGroups,
            Plot plotModel,
            double minimumXValue,
            List<Bar> bars,
            List<string> labels,
            string resourceName,
            int startTime,
            int finishTime,
            int minimumY,
            Color strokeColor,
            Color fillColor)
        {
            // Add an extra row for padding.
            // IntervalBarItems are added in reverse order to how they will be displayed.
            // So, this item will appear at the bottom of the grouping.

            bars.Add(BuildEmptyBar(minimumXValue));
            labels.Add(string.Empty);

            int maximumY = labels.Count;

            AddAnnotationToPlot(
                dateTimeCalculator,
                projectStart,
                showDates,
                labelGroups,
                plotModel,
                bars,
                labels,
                resourceName,
                startTime,
                finishTime,
                minimumY,
                maximumY,
                strokeColor,
                fillColor);
        }

        private static Bar BuildEmptyBar(double minValue)
        {
            return new Bar
            {
                ValueBase = minValue,
                Value = minValue,
                LineColor = Colors.Transparent,
                FillColor = Colors.Transparent,
                Size = c_BarSize
            };
        }

        private static void AddAnnotationToPlot(
            IDateTimeCalculator dateTimeCalculator,
            DateTimeOffset projectStart,
            bool showDates,
            bool labelGroups,
            Plot plotModel,
            List<Bar> series,
            List<string> labels,
            string itemName,
            int itemStartTime,
            int itemFinishTime,
            int minimumY,
            int maximumY,
            Color strokeColor,
            Color fillColor)
        {
            double minimumX = ChartHelper.CalculateChartStartTimeXValue(
                itemStartTime,
                showDates,
                projectStart,
                dateTimeCalculator);
            double maximumX = ChartHelper.CalculateChartFinishTimeXValue(
                itemFinishTime,
                showDates,
                projectStart,
                dateTimeCalculator);

            AnnotatedRectangle rp = new()
            {
                Annotation = itemName,
                X1 = minimumX,
                X2 = maximumX,
                Y1 = minimumY,
                Y2 = maximumY,
                LineColor = strokeColor,
                FillColor = fillColor,
                LineWidth = 1,
            };

            plotModel.PlottableList.Add(rp);

            if (labelGroups)
            {
                Text text = plotModel.Add.Text(itemName, minimumX, maximumY);

                text.OffsetY = -PlotHelper.FontOffset;
                text.LabelBackgroundColor = Colors.Transparent;
                text.LabelFontSize = PlotHelper.FontSize;

                series.Add(BuildEmptyBar(minimumX));
                labels.Add(string.Empty);
            }
        }

        private static void AddBarItemToSeries(
            IDateTimeCalculator dateTimeCalculator,
            DateTimeOffset projectStart,
            bool showDates,
            bool showTracking,
            SlackColorFormatLookup colorFormatLookup,
            List<Bar> series,
            List<string> labels,
            List<IPlottable> highlights,
            IDependentActivity activity,
            IEnumerable<int> highlightActivityConnections)
        {
            if (activity.EarliestStartTime.HasValue
                && activity.EarliestFinishTime.HasValue
                && activity.Duration > 0)
            {
                string id = activity.Id.ToString(CultureInfo.InvariantCulture);
                string label = string.IsNullOrWhiteSpace(activity.Name) ? id : $"{activity.Name} ({id})";
                Avalonia.Media.Color slackColor = colorFormatLookup.FindSlackColor(activity.TotalSlack);

                Color backgroundColor = Colors.White.WithAlpha(ColorHelper.AnnotationATrackerOverlay);

                double start = ChartHelper.CalculateChartStartTimeXValue(
                    activity.EarliestStartTime.GetValueOrDefault(),
                    showDates,
                    projectStart,
                    dateTimeCalculator);
                double end = ChartHelper.CalculateChartFinishTimeXValue(
                    activity.EarliestFinishTime.GetValueOrDefault(),
                    showDates,
                    projectStart,
                    dateTimeCalculator);

                // When no activity connections are selected.
                bool hasNoHighlightActivityConnections = !highlightActivityConnections.Any();

                // When the activity is highlighted as a connection.
                bool highlightAsActivity = highlightActivityConnections.Contains(activity.Id);

                // When the activity is highlighted as a successor.
                bool highlightAsSuccessor = activity.Dependencies.Union(activity.PlanningDependencies)
                    .Intersect(highlightActivityConnections)
                    .Any();

                // When the activity is highlighted as a dependency.
                bool highlightAsDependency = activity.Successors
                    .Intersect(highlightActivityConnections)
                    .Any();

                // Only use the slack color if the activity is not
                // highlighted as an activity or a connection.
                if (hasNoHighlightActivityConnections
                    || highlightAsActivity
                    || highlightAsSuccessor
                    || highlightAsDependency)
                {
                    backgroundColor = ColorHelper.AvaloniaColorToScottPlotColor(slackColor);

                    if (activity.OverrideColor)
                    {
                        backgroundColor = ColorHelper.ColorFormatToScottPlotColor(activity.ColorFormat);
                    }
                }

                string from = ChartHelper.FormatStartScheduleOutput(
                     activity.EarliestStartTime.GetValueOrDefault(),
                     showDates,
                     projectStart,
                     activity.Duration,
                     dateTimeCalculator);
                string to = ChartHelper.FormatFinishScheduleOutput(
                    activity.EarliestFinishTime.GetValueOrDefault(),
                    showDates,
                    projectStart,
                    activity.Duration,
                    dateTimeCalculator);

                string barAnnotation = NewLineHelper.JoinLines(
                    $"{Resource.ProjectPlan.Labels.Label_Activity}: {label}",
                    $"{Resource.ProjectPlan.Labels.Label_Start}: {from}",
                    $"{Resource.ProjectPlan.Labels.Label_End}: {to}");

                // The shortest bar that a drag of its end can give: the three estimates move together, and they stop where
                // the optimistic duration reaches 0, or the most likely reaches 1.
                int minimumDuration = EstimateHelper.ShortestDurationOfADrag(
                    activity.MostLikelyDuration,
                    activity.OwnOptimisticDuration,
                    activity.OwnPessimisticDuration);
                double minimumEnd = ChartHelper.CalculateChartFinishTimeXValue(
                    activity.EarliestStartTime.GetValueOrDefault() + minimumDuration,
                    showDates,
                    projectStart,
                    dateTimeCalculator);

                var item = new AnnotatedBar
                {
                    Annotation = barAnnotation,
                    ActivityId = activity.Id,
                    StartTime = activity.EarliestStartTime,
                    Duration = activity.Duration,
                    MinimumDuration = minimumDuration,
                    MinimumValue = minimumEnd,
                    ValueBase = start,
                    Value = end,
                    FillColor = backgroundColor,
                    Size = c_BarSize,
                };

                series.Add(item);
                labels.Add(label);

                int labelCount = labels.Count;

                if (highlightAsDependency)
                {
                    Arrow arrow = ForwardArrowHeadAnnotation(start, labelCount, Colors.Blue);
                    highlights.Add(arrow);
                }
                if (highlightAsActivity)
                {
                    double xPosition = (start + end) / 2.0;
                    Arrow fArrow = UpArrowHeadAnnotation(xPosition, labelCount, Colors.Yellow);
                    highlights.Add(fArrow);
                    Arrow bArrow = DownArrowHeadAnnotation(xPosition, labelCount, Colors.Yellow);
                    highlights.Add(bArrow);

                }
                if (highlightAsSuccessor)
                {
                    Arrow arrow = BackwardArrowHeadAnnotation(end, labelCount, Colors.Red);
                    highlights.Add(arrow);
                }

                if (showTracking)
                {
                    // Get the tracker with the highest Time value.
                    ActivityTrackerModel? lastTracker = activity.Trackers.LastOrDefault();

                    if (lastTracker is not null)
                    {
                        // The edge is where the completed working days end, and not a share of the width of the bar: with
                        // dates on, the bar includes its non-working days.
                        double edge = ChartHelper.CalculateChartTrackedProgressXValue(
                            activity.EarliestStartTime.GetValueOrDefault(),
                            activity.EarliestFinishTime.GetValueOrDefault(),
                            lastTracker.PercentageComplete,
                            showDates,
                            projectStart,
                            dateTimeCalculator);

                        highlights.Add(TrackerAnnotation(start, edge, labelCount));
                    }
                }
            }
        }

        private static Arrow ForwardArrowHeadAnnotation(
            double start,
            int labelCount,
            Color color)
        {
            return HorizontalArrowHeadAnnotation(start, startDelta: -c_ArrowHeadDelta, labelCount, color);
        }

        private static Arrow BackwardArrowHeadAnnotation(
            double start,
            int labelCount,
            Color color)
        {
            return HorizontalArrowHeadAnnotation(start, startDelta: c_ArrowHeadDelta, labelCount, color);
        }

        private static Arrow HorizontalArrowHeadAnnotation(
            double start,
            double startDelta,
            int labelCount,
            Color color)
        {
            double Y = labelCount;
            var startPoint = new Coordinates(start + startDelta, Y);
            var endPoint = new Coordinates(start, Y);

            return new Arrow
            {
                Base = startPoint,
                Tip = endPoint,
                ArrowLineColor = color,
                ArrowFillColor = color,
                ArrowShape = ArrowShape.Arrowhead.GetShape(),
                ArrowheadWidth = c_ArrowHeadWidth,
                ArrowheadLength = c_ArrowHeadLength,
                ArrowLineWidth = 1.0f,
            };
        }

        private static Arrow UpArrowHeadAnnotation(
            double start,
            int labelCount,
            Color color)
        {
            return VerticalArrowHeadAnnotation(start, -1, labelCount, color);
        }

        private static Arrow DownArrowHeadAnnotation(
            double start,
            int labelCount,
            Color color)
        {
            return VerticalArrowHeadAnnotation(start, 1, labelCount, color);
        }

        private static Arrow VerticalArrowHeadAnnotation(
            double start,
            int startDelta,
            int labelCount,
            Color color)
        {
            double Y = labelCount;
            var startPoint = new Coordinates(start, Y);
            var endPoint = new Coordinates(start, Y + startDelta);

            return new Arrow
            {
                Base = endPoint,
                Tip = startPoint,
                ArrowLineColor = color,
                ArrowFillColor = color,
                ArrowShape = ArrowShape.Arrowhead.GetShape(),
                ArrowheadWidth = c_ArrowHeadWidth,
                ArrowheadLength = c_ArrowHeadLength,
                ArrowLineWidth = 1.0f,
            };
        }

        private static AnnotatedArrow MilestoneAnnotation(
            double start,
            float startDelta,
            string label,
            Color color)
        {
            double Y = 0.0;
            var startPoint = new Coordinates(start, Y);
            var endPoint = new Coordinates(start, Y + startDelta);

            return new AnnotatedArrow
            {
                Annotation = label,
                Base = endPoint,
                Tip = startPoint,
                ArrowLineColor = color,
                ArrowFillColor = color,
                ArrowShape = ArrowShape.Arrowhead.GetShape(),
                ArrowheadWidth = c_ArrowHeadWidth,
                ArrowheadLength = c_ArrowHeadLength,
                ArrowLineWidth = 1.0f,
            };
        }

        private static Rectangle TrackerAnnotation(
            double start,
            double edge,
            int labelCount)
        {
            Color strokeColor = Colors.Black;
            Color fillColor = Colors.White.WithAlpha(ColorHelper.AnnotationATrackerOverlay);
            double minY = labelCount - c_TrackerCorrection;
            double maxY = labelCount + c_TrackerCorrection;

            return new Rectangle
            {
                X1 = start,
                X2 = edge,
                Y1 = minY,
                Y2 = maxY,
                FillColor = fillColor,
                LineColor = strokeColor,
                LineWidth = 1,
            };
        }

        private static IXAxis BuildResourceChartXAxis(
            Plot plotModel,
            IDateTimeCalculator dateTimeCalculator,
            int startTime,
            int finishTime,
            bool showDates,
            DateTimeOffset projectStart)
        {
            ArgumentNullException.ThrowIfNull(plotModel);
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);

            IXAxis xAxis = plotModel.Axes.Bottom;

            if (finishTime != default)
            {
                double minValue = ChartHelper.CalculateChartStartTimeXValue(startTime - 1, showDates, projectStart, dateTimeCalculator);
                double maxValue = ChartHelper.CalculateChartFinishTimeXValue(finishTime + 1, showDates, projectStart, dateTimeCalculator);

                if (showDates)
                {
                    // Setup the plot to display X axis tick labels using date time format.
                    xAxis = plotModel.Axes.DateTimeTicksBottom();
                }

                xAxis.Min = minValue;
                xAxis.Max = maxValue;
            }

            xAxis.Label.Text = Resource.ProjectPlan.Labels.Label_TimeAxisTitle;
            xAxis.Label.FontSize = PlotHelper.FontSize;
            xAxis.Label.Bold = false;
            return xAxis;
        }

        private static IYAxis BuildResourceChartYAxis(
            Plot plotModel,
            List<string> labels)
        {
            ArgumentNullException.ThrowIfNull(plotModel);
            ArgumentNullException.ThrowIfNull(labels);

            IYAxis yAxis = plotModel.Axes.Left;

            double minValue = c_YAxisMinimum;
            double maxValue = labels.Count;

            yAxis.Min = minValue;
            yAxis.Max = maxValue;
            yAxis.Label.Text = Resource.ProjectPlan.Labels.Label_GanttAxisTitle;
            yAxis.Label.FontSize = PlotHelper.FontSize;
            yAxis.Label.Bold = false;

            double[] tickPositions = [.. Enumerable.Range(1, labels.Count).Select(Convert.ToDouble)];
            string[] tickLabels = [.. labels];
            plotModel.Axes.Left.SetTicks(tickPositions, tickLabels);

            return yAxis;
        }

        private async Task ResetGanttChartAsync()
        {
            try
            {
                GanttChartPlotModel.Axes.AutoScale();
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private async Task ChangeGroupByModeAsync(GroupByMode groupByMode)
        {
            try
            {
                GroupByMode = groupByMode;
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private async Task ChangeAnnotationStyleAsync(AnnotationStyle annotationStyle)
        {
            try
            {
                AnnotationStyle = annotationStyle;
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private async Task SaveGanttChartImageFileAsync()
        {
            try
            {
                string title = m_SettingService.ProjectTitle;
                title = string.IsNullOrWhiteSpace(title) ? Resource.ProjectPlan.Titles.Title_UntitledProject : title;
                string ganttOutputFile = $@"{title}{Resource.ProjectPlan.Suffixes.Suffix_GanttChart}";
                string directory = m_SettingService.ProjectDirectory;
                string? filename = await m_DialogService.ShowSaveFileDialogAsync(ganttOutputFile, directory, s_ExportFileFilters);

                if (!string.IsNullOrWhiteSpace(filename))
                {
                    // The size of the chart on the screen is the size of the image. A chart that the screen has not shown has no
                    // size, and the save wrote no file and said nothing.
                    if (ImageBounds is not Rect bounds)
                    {
                        throw new InvalidOperationException(Resource.ProjectPlan.Messages.Message_ChartHasNoSize);
                    }

                    int boundedWidth = Math.Abs(Convert.ToInt32(bounds.Width));
                    int boundedHeight = Math.Abs(Convert.ToInt32(bounds.Height));
                    ChartImageFormat format = FileFormatHelper.GetChartImageFormat(filename);

                    await FileStreamHelper.SaveAsync(
                        filename,
                        stream => WriteGanttChartImageAsync(stream, format, boundedWidth, boundedHeight));
                }
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        #endregion

        #region IGanttChartManagerViewModel Members

        private readonly ObservableAsPropertyHelper<bool> m_IsBusy;
        public bool IsBusy => m_IsBusy.Value;

        private readonly ObservableAsPropertyHelper<bool> m_HasStaleOutputs;
        public bool HasStaleOutputs => m_HasStaleOutputs.Value;

        private readonly ObservableAsPropertyHelper<bool> m_HasCompilationErrors;
        public bool HasCompilationErrors => m_HasCompilationErrors.Value;

        private readonly ObservableAsPropertyHelper<GroupByMode> m_GroupByMode;
        public GroupByMode GroupByMode
        {
            get => m_GroupByMode.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartGroupByMode = value;
            }
        }

        private readonly ObservableAsPropertyHelper<AnnotationStyle> m_AnnotationStyle;
        public AnnotationStyle AnnotationStyle
        {
            get => m_AnnotationStyle.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartAnnotationStyle = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowGroupLabels;
        public bool ShowGroupLabels
        {
            get => m_ShowGroupLabels.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowGroupLabels = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowProjectFinish;
        public bool ShowProjectFinish
        {
            get => m_ShowProjectFinish.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowProjectFinish = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowTracking;
        public bool ShowTracking
        {
            get => m_ShowTracking.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowTracking = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowToday;
        public bool ShowToday
        {
            get => m_ShowToday.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowToday = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowMilestones;
        public bool ShowMilestones
        {
            get => m_ShowMilestones.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowMilestones = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowSlack;
        public bool ShowSlack
        {
            get => m_ShowSlack.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowSlack = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowNonWorkingDays;
        public bool ShowNonWorkingDays
        {
            get => m_ShowNonWorkingDays.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowNonWorkingDays = value;
            }
        }

        // The chart shows the activities, resources and work streams that are hidden from the charts too.
        private readonly ObservableAsPropertyHelper<bool> m_ShowHidden;
        public bool ShowHidden
        {
            get => m_ShowHidden.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.GanttChartShowHidden = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowDates;
        public bool ShowDates => m_ShowDates.Value;

        public DateTimeOffset ProjectStart => m_CoreViewModel.ProjectStart;

        public IActivitySelectorViewModel ActivitySelector { get; }

        public ICommand ResetGanttChartCommand { get; }

        public ICommand SaveGanttChartImageFileCommand { get; }

        public ICommand ChangeGroupByModeCommand { get; }

        public ICommand ChangeAnnotationStyleCommand { get; }

        public async Task WriteGanttChartImageAsync(
            Stream stream,
            ChartImageFormat format,
            int width,
            int height)
        {
            int calculatedHeight = CalculatedExportHeight(height);
            await m_ScottPlotImageExporter.WritePlotImageAsync(GanttChartPlotModel, stream, format, width, calculatedHeight);
        }

        // The exported/copied image shows every bar at a readable fixed height (so a large chart is not
        // squashed), falling back to the on-screen height when that is taller. Shared by the file save
        // and the clipboard copy so the two match.
        private int CalculatedExportHeight(int height)
        {
            int calculatedHeight = 0;

            if (GanttChartPlotModel.GetPlottables<BarPlot>().FirstOrDefault() is BarPlot barPlot)
            {
                int barCount = barPlot.Bars.Count;
                calculatedHeight = Convert.ToInt32(barPlot.Axes.YAxis.TickLabelStyle.FontSize * barCount * c_ExportLabelHeightCorrection);
            }

            if (calculatedHeight <= height)
            {
                calculatedHeight = height;
            }

            return calculatedHeight;
        }

        public void SetActivityDuration(int activityId, int newDuration)
        {
            lock (m_Lock)
            {
                m_CoreViewModel.SetActivityDuration(activityId, newDuration);
            }
        }

        public void BuildGanttChartPlotModel()
        {
            CascadeDiagnostics.RecordBuild($@"{nameof(GanttChartManagerViewModel)}.{nameof(BuildGanttChartPlotModel)}");
            Plot? plotModel = null;

            lock (m_Lock)
            {
                plotModel = BuildGanttChartPlotModelInternal(
                    m_DateTimeCalculator,
                    m_CoreViewModel.ResourceSeriesSet,
                    m_CoreViewModel.ResourceSettings,
                    m_CoreViewModel.GraphSettings,
                    m_CoreViewModel.WorkStreamSettings,
                    m_CoreViewModel.ProjectStart,
                    m_CoreViewModel.ProjectFinish,
                    m_CoreViewModel.Metrics?.Network?.Duration,
                    m_CoreViewModel.Today,
                    ShowToday,
                    ShowMilestones,
                    ShowSlack,
                    ShowDates,
                    ShowNonWorkingDays,
                    m_CoreViewModel.GraphCompilation,
                    GroupByMode,
                    AnnotationStyle,
                    ShowGroupLabels,
                    ShowProjectFinish,
                    ShowTracking,
                    ActivitySelector.SelectedActivityIds,
                    ShowHidden ? HiddenFromCharts.None : HiddenFromCharts.Find(m_CoreViewModel),
                    m_CoreViewModel.BaseTheme);
            }

            plotModel ??= new Plot();
            Plot outgoing = GanttChartPlotModel;
            GanttChartPlotModel = plotModel;
            m_PlotRetirer.Retire(outgoing);
        }

        #endregion

        #region IScottPlotViewModel Members

        // Render the current Gantt chart to PNG bytes for the clipboard, using the same sizing as the
        // file export (whole chart). Returns null when there is nothing measurable to render yet.
        public async Task<byte[]?> RenderChartImageAsync()
        {
            if (ImageBounds is not Rect bounds)
            {
                return null;
            }

            int width = Math.Abs(Convert.ToInt32(bounds.Width));
            int height = Math.Abs(Convert.ToInt32(bounds.Height));

            if (width <= 0 || height <= 0)
            {
                return null;
            }

            int calculatedHeight = CalculatedExportHeight(height);
            return await m_ScottPlotImageExporter.RenderPlotImageAsync(GanttChartPlotModel, width, calculatedHeight);
        }

        public Task ReportErrorAsync(string message)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(message);
            return m_DialogService.ShowErrorAsync(
                Resource.ProjectPlan.Titles.Title_Error,
                string.Empty,
                message);
        }

        #endregion

        #region IStartSubscriptions Members

        public void StartSubscriptions()
        {
            if (!m_SubscriptionLifetime.TryStart())
            {
                return;
            }

            // The selector it made for itself starts first, as it was made first.
            ActivitySelector.StartSubscriptions();

            m_BuildGanttChartPlotModelSub = this
                .WhenAnyValue(
                    // The settled signal: one raise per compile, after every
                    // compilation output (resource series, metrics, project
                    // finish) is in place - so one compile means one rebuild.
                    rcm => rcm.m_CoreViewModel.CompilationOutputRevision,
                    rcm => rcm.m_CoreViewModel.ChartVisibilityRevision,
                    rcm => rcm.m_CoreViewModel.ResourceSettings,
                    rcm => rcm.m_CoreViewModel.GraphSettings,
                    rcm => rcm.m_CoreViewModel.ProjectStart,
                    rcm => rcm.m_CoreViewModel.Today,
                    rcm => rcm.m_CoreViewModel.BaseTheme,
                    rcm => rcm.GroupByMode,
                    rcm => rcm.AnnotationStyle,
                    rcm => rcm.BoolAccumulator,
                    rcm => rcm.ActivitySelector.TargetActivitiesString,
                    (x, _, _, _, _, _, _, _, _, _, _) => x) // Do this as a workaround because WhenAnyValue cannot handle this many individual inputs.
                .MuteWhile(this.WhenAnyValue(rcm => rcm.m_CoreViewModel.IsBulkUpdating)) // Conflate redundant notifications while a project scenario is loaded/reset.
                .ObserveOn(RxSchedulers.TaskpoolScheduler)
                .Subscribe(async _ => await BuildGanttChartPlotModelAsync());
        }

        #endregion

        #region IKillSubscriptions Members

        public void KillSubscriptions()
        {
            m_SubscriptionLifetime.Kill();
            ActivitySelector.KillSubscriptions();
            m_BuildGanttChartPlotModelSub?.Dispose();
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
                m_PlotRetirer.Dispose();
                m_GanttChartPlotModel.Dispose();
                m_IsBusy?.Dispose();
                m_HasStaleOutputs?.Dispose();
                m_HasCompilationErrors?.Dispose();
                m_GroupByMode?.Dispose();
                m_AnnotationStyle?.Dispose();
                m_ShowGroupLabels?.Dispose();
                m_ShowProjectFinish?.Dispose();
                m_ShowTracking?.Dispose();
                m_ShowToday?.Dispose();
                m_ShowMilestones?.Dispose();
                m_ShowSlack?.Dispose();
                m_ShowNonWorkingDays?.Dispose();
                m_ShowHidden?.Dispose();
                m_ShowDates?.Dispose();
                m_IsGrouped?.Dispose();
                m_IsAnnotated?.Dispose();
                m_BoolAccumulator?.Dispose();
                ActivitySelector?.Dispose();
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

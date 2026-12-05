using Avalonia;
using ReactiveUI;
using ScottPlot;
using ScottPlot.DataSources;
using ScottPlot.Plottables;
using System.Data;
using System.Globalization;
using System.Reactive;
using System.Reactive.Linq;
using System.Windows.Input;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace Zametek.ViewModel.ProjectPlan
{
    public class ResourceChartManagerViewModel
        : ToolViewModelBase, IResourceChartManagerViewModel, IScottPlotViewModel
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
        private IDisposable? m_BuildResourceChartPlotModelSub;

        private const float c_ScatterLineWidth = 5.0f;

        private const float c_VerticalLineWidth = 2.0f;

        #endregion

        #region Ctors

        public ResourceChartManagerViewModel(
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
            m_ResourceChartPlotModel = new Plot();
            m_PlotRetirer = new PlotRetirer(uiDispatcher);

            ResetResourceChartCommand = ReactiveCommand.Create(ResetResourceChart);

            {
                ReactiveCommand<RxVoid, RxVoid> saveResourceChartImageFileCommand = ReactiveCommand.CreateFromTask(SaveResourceChartImageFileAsync);
                SaveResourceChartImageFileCommand = saveResourceChartImageFileCommand;
            }

            ChangeAllocationModeCommand = ReactiveCommand.CreateFromTask<AllocationMode>(ChangeAllocationModeAsync);
            ChangeScheduleModeCommand = ReactiveCommand.CreateFromTask<ScheduleMode>(ChangeScheduleModeAsync);
            ChangeDisplayStyleCommand = ReactiveCommand.CreateFromTask<DisplayStyle>(ChangeDisplayStyleAsync);

            m_IsBusy = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.IsBusy)
                .ToProperty(this, rcm => rcm.IsBusy);

            m_HasStaleOutputs = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.HasStaleOutputs)
                .ToProperty(this, rcm => rcm.HasStaleOutputs);

            m_HasCompilationErrors = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.HasCompilationErrors)
                .ToProperty(this, rcm => rcm.HasCompilationErrors);

            m_AllocationMode = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.ResourceChartAllocationMode)
                .ToProperty(this, rcm => rcm.AllocationMode);

            m_ScheduleMode = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.ResourceChartScheduleMode)
                .ToProperty(this, rcm => rcm.ScheduleMode);

            m_DisplayStyle = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.ResourceChartDisplayStyle)
                .ToProperty(this, rcm => rcm.DisplayStyle);

            m_ShowToday = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.ResourceChartShowToday)
                .ToProperty(this, rcm => rcm.ShowToday);

            m_ShowMilestones = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.ResourceChartShowMilestones)
                .ToProperty(this, rcm => rcm.ShowMilestones);

            m_ShowHidden = this
                .WhenAnyValue(rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.ResourceChartShowHidden)
                .ToProperty(this, rcm => rcm.ShowHidden);

            Id = Resource.ProjectPlan.Titles.Title_ResourceChartView;
            Title = Resource.ProjectPlan.Titles.Title_ResourceChartView;
        }

        #endregion

        #region Properties

        private Plot m_ResourceChartPlotModel;
        public Plot ResourceChartPlotModel
        {
            get
            {
                return m_ResourceChartPlotModel;
            }
            private set
            {
                lock (m_Lock)
                {
                    this.RaiseAndSetIfChanged(ref m_ResourceChartPlotModel, value);
                }
            }
        }

        public object? ImageBounds { get; set; }

        #endregion

        #region Private Methods

        private async Task BuildResourceChartPlotModelAsync()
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
                    BuildResourceChartPlotModel();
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

        private static Plot BuildResourceChartPlotModelInternal(
            IDateTimeCalculator dateTimeCalculator,
            ResourceSeriesSetModel resourceSeriesSet,
            bool showDates,
            DateTimeOffset projectStart,
            DateTimeOffset today,
            IGraphCompilation<int, int, int, IDependentActivity> graphCompilation,
            AllocationMode allocationMode,
            ScheduleMode scheduleMode,
            DisplayStyle displayStyle,
            bool showToday,
            bool showMilestones,
            HiddenFromCharts hidden,
            BaseTheme baseTheme)
        {
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            ArgumentNullException.ThrowIfNull(resourceSeriesSet);
            ArgumentNullException.ThrowIfNull(graphCompilation);
            ArgumentNullException.ThrowIfNull(hidden);
            var plotModel = new Plot();
            plotModel.HideGrid();

            // Select the type of allocation to be displayed.

            Func<ResourceScheduleModel, List<bool>>? allocationFunction = null;

            allocationFunction = allocationMode switch
            {
                AllocationMode.Resource => model => model.ResourceAllocation,
                AllocationMode.Cost => model => model.CostAllocation,
                AllocationMode.Billing => model => model.BillingAllocation,
                AllocationMode.Effort => model => model.EffortAllocation,
                AllocationMode.Activity => model => model.ActivityAllocation,
                _ => throw new ArgumentOutOfRangeException(nameof(allocationMode), @$"{Resource.ProjectPlan.Messages.Message_UnknownAllocationMode} {allocationMode}"),
            };

            // Select the type of schedule to be displayed.

            Func<ResourceSeriesSetModel, List<ResourceSeriesModel>>? scheduleFunction = null;

            scheduleFunction = scheduleMode switch
            {
                ScheduleMode.Combined => model => model.Combined,
                ScheduleMode.Scheduled => model => model.Scheduled,
                ScheduleMode.Unscheduled => model => model.Unscheduled,
                _ => throw new ArgumentOutOfRangeException(nameof(scheduleMode), @$"{Resource.ProjectPlan.Messages.Message_UnknownScheduleMode} {scheduleMode}"),
            };

            // Now build the plot.

            if (scheduleFunction(resourceSeriesSet).Count == 0)
            {
                return plotModel.SetBaseTheme(baseTheme);
            }

            // A hidden resource has no series, and nor has a resource whose activities are all hidden (see IsSeriesHidden).
            // When the chart has no series, it keeps its frame and the whole project on its time axis (see below).
            List<ResourceSeriesModel> allResourceSeries = scheduleFunction(resourceSeriesSet);
            List<ResourceSeriesModel> resourceSeries = [.. allResourceSeries
                .Where(x => !hidden.IsSeriesHidden(x, allocationMode))
                .OrderBy(x => x.DisplayOrder)];

            // True when the build leaves out a part that the chart shows with "Show Hidden" on: a series, the days of a hidden
            // activity, or the line of a hidden milestone. Then the chart says that it does not show some parts (T086). A
            // switch that changes nothing in this chart gives no note.
            bool leavesSomethingOut = resourceSeries.Count < allResourceSeries.Count;
            int finishTime = resourceSeriesSet.ResourceSchedules.Select(x => x.FinishTime).DefaultIfEmpty().Max();

            BuildResourceChartXAxis(plotModel, dateTimeCalculator, finishTime, showDates, projectStart);

            plotModel.Legend.OutlineWidth = 1;
            plotModel.Legend.BackgroundColor = Colors.Transparent;
            plotModel.Legend.ShadowColor = Colors.Transparent;
            plotModel.Legend.ShadowOffset = new(0, 0);

            // ScottPlot gives a legend at the edge of the plot a size that is not a number when it has no item. Then the
            // plot has no area for its data, and it shows nothing: no frame and no axis. Thus, a chart with no series has
            // no legend. Each series has a title, and so an item in the legend.
            if (resourceSeries.Count > 0)
            {
                plotModel.ShowLegend(Edge.Right);
            }

            var scatters = new List<Scatter>();
            var labels = new List<string>();

            if (resourceSeries.Any())
            {
                IList<int> total1 = [];
                IList<int> total2 = [];

                foreach (ResourceSeriesModel series in resourceSeries)
                {
                    if (series != null)
                    {
                        var color = ColorHelper.ColorFormatToScottPlotColor(series.ColorFormat);

                        // A copy, with no day of a hidden activity: the lists of the series are those of the Gantt chart,
                        // the metrics and the exports too.
                        List<bool> wholeAllocation = allocationFunction(series.ResourceSchedule);
                        List<bool> allocation = hidden.VisibleAllocation(series, allocationMode, wholeAllocation);
                        leavesSomethingOut |= !allocation.SequenceEqual(wholeAllocation);

                        IList<double> xs = [];
                        IList<double> ys = [];

                        switch (displayStyle)
                        {
                            case DisplayStyle.Slanted:
                                {
                                    if (allocation.Count != 0)
                                    {
                                        // Mark the start of the plot.
                                        xs.Add(ChartHelper.CalculateChartStartTimeXValue(0, showDates, projectStart, dateTimeCalculator));
                                        ys.Add(0.0);

                                        for (int i = 0; i < allocation.Count; i++)
                                        {
                                            bool allocationExists = allocation[i];

                                            if (i >= total1.Count)
                                            {
                                                total1.Add(0);
                                            }

                                            int dayNumber = i + 1;

                                            xs.Add(ChartHelper.CalculateChartStartTimeXValue(dayNumber, showDates, projectStart, dateTimeCalculator));
                                            total1[i] += allocationExists ? 1 : 0;
                                            ys.Add(total1[i]);
                                        }
                                    }
                                }
                                break;
                            case DisplayStyle.Block:
                                {
                                    if (allocation.Count != 0)
                                    {
                                        for (int i = 0; i < allocation.Count; i++)
                                        {
                                            bool allocationExists = allocation[i];

                                            // First point.
                                            int dayNumber = i;

                                            if (dayNumber >= total1.Count)
                                            {
                                                total1.Add(0);
                                            }

                                            xs.Add(ChartHelper.CalculateChartStartTimeXValue(dayNumber, showDates, projectStart, dateTimeCalculator));
                                            total1[dayNumber] += allocationExists ? 1 : 0;
                                            ys.Add(total1[dayNumber]);

                                            // Second point.
                                            if (dayNumber >= total2.Count)
                                            {
                                                total2.Add(0);
                                            }

                                            dayNumber++;

                                            if (dayNumber >= total2.Count)
                                            {
                                                total2.Add(0);
                                            }

                                            xs.Add(ChartHelper.CalculateChartStartTimeXValue(dayNumber, showDates, projectStart, dateTimeCalculator));
                                            total2[dayNumber] += allocationExists ? 1 : 0;
                                            ys.Add(total2[dayNumber]);
                                        }
                                    }
                                }
                                break;
                            default:
                                throw new ArgumentOutOfRangeException(nameof(displayStyle), @$"{Resource.ProjectPlan.Messages.Message_UnknownDisplayStyle} {displayStyle}");
                        }

                        ScatterSourceDoubleArray source = new([.. xs], [.. ys]);
                        Scatter scatter = new(source)
                        {
                            LegendText = series.Title,
                            LineColor = color,
                            LineWidth = c_ScatterLineWidth,
                            MarkerFillColor = color,
                            MarkerLineColor = color,
                            MarkerSize = 0,
                            FillY = true,
                            FillYColor = color,
                        };

                        scatters.Add(scatter);
                        labels.Add(series.Title);
                    }
                }
            }

            scatters.Reverse();
            plotModel.PlottableList.AddRange(scatters);

            if (scatters.Count == 0)
            {
                // With no series, the axes scale to a rectangle that shows nothing. It goes from the start to the finish of
                // the project, and from 0 to 1. Thus, the time axis keeps the whole project, as it does with a series. This
                // is also true when the user resets the chart, and when the chart shows only the line of today or of a
                // milestone.
                Rectangle wholeProject = plotModel.Add.Rectangle(
                    ChartHelper.CalculateChartStartTimeXValue(0, showDates, projectStart, dateTimeCalculator),
                    ChartHelper.CalculateChartFinishTimeXValue(finishTime, showDates, projectStart, dateTimeCalculator),
                    0.0,
                    1.0);
                wholeProject.FillColor = Colors.Transparent;
                wholeProject.LineWidth = 0;
            }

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

                var milestoneLines = new List<AnnotatedVerticalLine>();

                foreach (IDependentActivity milestone in milestones)
                {
                    string id = milestone.Id.ToString(CultureInfo.InvariantCulture);
                    string label = string.IsNullOrWhiteSpace(milestone.Name) ? id : $"{milestone.Name} ({id})";

                    double milestoneTimeX = ChartHelper.CalculateChartStartTimeXValue(
                        milestone.EarliestStartTime.GetValueOrDefault(),
                        showDates,
                        projectStart,
                        dateTimeCalculator);

                    AnnotatedVerticalLine milestoneLine = MilestoneAnnotation(
                        milestoneTimeX,
                        c_VerticalLineWidth,
                        label,
                        Colors.White);

                    milestoneLines.Add(milestoneLine);
                }

                plotModel.PlottableList.AddRange(milestoneLines);
            }

            // Style the plot so the bars start on the left edge.
            plotModel.Axes.Margins(left: 0, right: 0, bottom: 0, top: 0);

            IYAxis yAxis = BuildResourceChartYAxis(plotModel);

            // Each series that the chart shows adds 0 or 1 on a day. Thus, the top of the resource axis can be the count of
            // these series, and the ticks go from 0 to that count, both included. With no series, the ticks are 0 and 1, as
            // the axis goes from 0 to 1 (see the rectangle above). A tick above the highest headcount is outside the axis,
            // and so the chart does not draw it.
            int top = Math.Max(1, labels.Count);
            int[] ticks = [.. Enumerable.Range(0, top + 1)];

            yAxis.SetTicks(
                [.. ticks.Select(Convert.ToDouble)],
                [.. ticks.Select(x => x.ToString(CultureInfo.InvariantCulture))]);

            plotModel.Axes.AutoScale();

            if (leavesSomethingOut)
            {
                plotModel.ShowFilteredNote();
            }

            return plotModel.SetBaseTheme(baseTheme);
        }
        private static AnnotatedVerticalLine MilestoneAnnotation(
            double start,
            float width,
            string label,
            Color color)
        {
            return new AnnotatedVerticalLine
            {
                Annotation = label,
                LineWidth = width,
                LineColor = color,
                LabelBackgroundColor = color,
                LinePattern = LinePattern.Dashed,
                X = start,
            };
        }

        private static IXAxis BuildResourceChartXAxis(
            Plot plotModel,
            IDateTimeCalculator dateTimeCalculator,
            int finishTime,
            bool showDates,
            DateTimeOffset projectStart)
        {
            ArgumentNullException.ThrowIfNull(plotModel);
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);

            IXAxis xAxis = plotModel.Axes.Bottom;

            if (finishTime != default)
            {
                double minValue = ChartHelper.CalculateChartStartTimeXValue(0, showDates, projectStart, dateTimeCalculator);
                double maxValue = ChartHelper.CalculateChartFinishTimeXValue(finishTime, showDates, projectStart, dateTimeCalculator);

                if (showDates)
                {
                    // Setup the plot to display X axis tick labels using date time format.
                    xAxis = plotModel.Axes.DateTimeTicksBottom();
                }

                xAxis.Min = minValue;
                xAxis.Max = maxValue;
                xAxis.Label.Text = Resource.ProjectPlan.Labels.Label_TimeAxisTitle;
                xAxis.Label.FontSize = PlotHelper.FontSize;
                xAxis.Label.Bold = false;
            }

            return xAxis;
        }

        private static IYAxis BuildResourceChartYAxis(Plot plotModel)
        {
            ArgumentNullException.ThrowIfNull(plotModel);
            IYAxis yAxis = plotModel.Axes.Left;
            yAxis.Min = 0.0;
            yAxis.Label.Text = Resource.ProjectPlan.Labels.Label_ResourcesAxisTitle;
            yAxis.Label.FontSize = PlotHelper.FontSize;
            yAxis.Label.Bold = false;
            return yAxis;
        }

        private void ResetResourceChart()
        {
            ResourceChartPlotModel.Axes.AutoScale();
        }

        private async Task ChangeAllocationModeAsync(AllocationMode allocationMode)
        {
            try
            {
                AllocationMode = allocationMode;
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private async Task ChangeScheduleModeAsync(ScheduleMode scheduleMode)
        {
            try
            {
                ScheduleMode = scheduleMode;
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private async Task ChangeDisplayStyleAsync(DisplayStyle displayStyle)
        {
            try
            {
                DisplayStyle = displayStyle;
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private async Task SaveResourceChartImageFileAsync()
        {
            try
            {
                string title = m_SettingService.ProjectTitle;
                title = string.IsNullOrWhiteSpace(title) ? Resource.ProjectPlan.Titles.Title_UntitledProject : title;
                string resourceOutputFile = $@"{title}{Resource.ProjectPlan.Suffixes.Suffix_ResourceChart}";
                string directory = m_SettingService.ProjectDirectory;
                string? filename = await m_DialogService.ShowSaveFileDialogAsync(resourceOutputFile, directory, s_ExportFileFilters);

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
                        stream => WriteResourceChartImageAsync(stream, format, boundedWidth, boundedHeight));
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

        #region IResourceChartManagerViewModel Members

        private readonly ObservableAsPropertyHelper<bool> m_IsBusy;
        public bool IsBusy => m_IsBusy.Value;

        private readonly ObservableAsPropertyHelper<bool> m_HasStaleOutputs;
        public bool HasStaleOutputs => m_HasStaleOutputs.Value;

        private readonly ObservableAsPropertyHelper<bool> m_HasCompilationErrors;
        public bool HasCompilationErrors => m_HasCompilationErrors.Value;

        private readonly ObservableAsPropertyHelper<AllocationMode> m_AllocationMode;
        public AllocationMode AllocationMode
        {
            get => m_AllocationMode.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.ResourceChartAllocationMode = value;
            }
        }

        private readonly ObservableAsPropertyHelper<ScheduleMode> m_ScheduleMode;
        public ScheduleMode ScheduleMode
        {
            get => m_ScheduleMode.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.ResourceChartScheduleMode = value;
            }
        }

        private readonly ObservableAsPropertyHelper<DisplayStyle> m_DisplayStyle;
        public DisplayStyle DisplayStyle
        {
            get => m_DisplayStyle.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.ResourceChartDisplayStyle = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowToday;
        public bool ShowToday
        {
            get => m_ShowToday.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.ResourceChartShowToday = value;
            }
        }

        // The chart shows the activities, resources and work streams that are hidden from the charts too.
        private readonly ObservableAsPropertyHelper<bool> m_ShowHidden;
        public bool ShowHidden
        {
            get => m_ShowHidden.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.ResourceChartShowHidden = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowMilestones;
        public bool ShowMilestones
        {
            get => m_ShowMilestones.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.ResourceChartShowMilestones = value;
            }
        }

        public ICommand ResetResourceChartCommand { get; }

        public ICommand SaveResourceChartImageFileCommand { get; }

        public ICommand ChangeAllocationModeCommand { get; }

        public ICommand ChangeScheduleModeCommand { get; }

        public ICommand ChangeDisplayStyleCommand { get; }

        public async Task WriteResourceChartImageAsync(
            Stream stream,
            ChartImageFormat format,
            int width,
            int height)
        {
            await m_ScottPlotImageExporter.WritePlotImageAsync(ResourceChartPlotModel, stream, format, width, height);
        }

        public void BuildResourceChartPlotModel()
        {
            CascadeDiagnostics.RecordBuild($@"{nameof(ResourceChartManagerViewModel)}.{nameof(BuildResourceChartPlotModel)}");
            Plot? plotModel = null;

            lock (m_Lock)
            {
                if (!HasCompilationErrors)
                {
                    plotModel = BuildResourceChartPlotModelInternal(
                        m_DateTimeCalculator,
                        m_CoreViewModel.ResourceSeriesSet,
                        m_CoreViewModel.DisplaySettingsViewModel.ShowDates,
                        m_CoreViewModel.ProjectStart,
                        m_CoreViewModel.Today,
                        m_CoreViewModel.GraphCompilation,
                        AllocationMode,
                        ScheduleMode,
                        DisplayStyle,
                        ShowToday,
                        ShowMilestones,
                        ShowHidden ? HiddenFromCharts.None : HiddenFromCharts.Find(m_CoreViewModel),
                        m_CoreViewModel.BaseTheme);
                }
            }

            plotModel ??= new Plot();
            Plot outgoing = ResourceChartPlotModel;
            ResourceChartPlotModel = plotModel;
            m_PlotRetirer.Retire(outgoing);
        }

        #endregion

        #region IScottPlotViewModel Members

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

            return await m_ScottPlotImageExporter.RenderPlotImageAsync(ResourceChartPlotModel, width, height);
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

            m_BuildResourceChartPlotModelSub = this
                .WhenAnyValue(
                    rcm => rcm.m_CoreViewModel.ResourceSeriesSet,
                    rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.ShowDates,
                    rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.UseClassicDates,
                    rcm => rcm.m_CoreViewModel.DisplaySettingsViewModel.NonWorkingDayMode,
                    rcm => rcm.m_CoreViewModel.ProjectStart,
                    rcm => rcm.m_CoreViewModel.Today,
                    rcm => rcm.AllocationMode,
                    rcm => rcm.ScheduleMode,
                    rcm => rcm.DisplayStyle,
                    rcm => rcm.ShowToday,
                    rcm => rcm.ShowMilestones,
                    rcm => rcm.m_CoreViewModel.BaseTheme,
                    // Do this as a workaround because WhenAnyValue cannot handle this many individual inputs.
                    (x, _, _, _, _, _, _, _, _, _, _, _) => Unit.Default)
                // WhenAnyValue takes 12 inputs at most: the switches that hide parts of the plan come in a second stream.
                // Its first value is skipped: the first value of the first stream starts the first build, which reads the
                // switches as they are. Without the skip, the chart built twice when its subscriptions started.
                .Merge(this.WhenAnyValue(
                    rcm => rcm.m_CoreViewModel.ChartVisibilityRevision,
                    rcm => rcm.ShowHidden,
                    (_, _) => Unit.Default).Skip(1))
                .MuteWhile(this.WhenAnyValue(rcm => rcm.m_CoreViewModel.IsBulkUpdating)) // Conflate redundant notifications while a project scenario is loaded/reset.
                .ObserveOn(RxSchedulers.TaskpoolScheduler)
                .Subscribe(async _ => await BuildResourceChartPlotModelAsync());
        }

        #endregion

        #region IKillSubscriptions Members

        public void KillSubscriptions()
        {
            m_SubscriptionLifetime.Kill();
            m_BuildResourceChartPlotModelSub?.Dispose();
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
                m_ResourceChartPlotModel.Dispose();
                m_IsBusy?.Dispose();
                m_HasStaleOutputs?.Dispose();
                m_HasCompilationErrors?.Dispose();
                m_AllocationMode?.Dispose();
                m_ScheduleMode?.Dispose();
                m_DisplayStyle?.Dispose();
                m_ShowToday?.Dispose();
                m_ShowMilestones?.Dispose();
                m_ShowHidden?.Dispose();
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

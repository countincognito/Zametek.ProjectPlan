using Avalonia;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ScottPlot;
using System.Diagnostics;
using System.Globalization;
using System.Reactive;
using System.Reactive.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Input;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace Zametek.ViewModel.ProjectPlan
{
    /// <summary>
    /// The Monte Carlo simulation of the schedule: it runs the simulation and presents what it found. It is the dock
    /// "Simulation Chart", and the docks "Simulation" (<see cref="SimulationManagerViewModel"/>) and "Simulation
    /// Metrics" (<see cref="SimulationMetricManagerViewModel"/>) are views of the same object, which the three docks share.
    /// </summary>
    /// <remarks>
    /// The panel is not part of the build cascade. A simulation costs about as much as a compile for each
    /// iteration, and it takes seconds to minutes, so it runs only when the user asks. It takes a copy of the
    /// plan under the locks of the core (the same rules as the snapshot of a compilation: refer to
    /// ARCHITECTURE section 7), runs on the task pool, and never touches the live activities again. The result
    /// is marked as stale when the plan compiles again, and the user runs it again if they want it.
    /// </remarks>
    public class SimulationChartManagerViewModel
        : ToolViewModelBase, ISimulationChartManagerViewModel, IScottPlotViewModel
    {
        #region Fields

        private readonly Lock m_Lock;

        private static readonly IList<IFileFilter> s_ImageExportFileFilters =
            [
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImageJpegFileType,
                    Patterns = [Resource.ProjectPlan.Filters.Filter_ImageJpegFilePattern]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImagePngFileType,
                    Patterns = [Resource.ProjectPlan.Filters.Filter_ImagePngFilePattern]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImageBmpFileType,
                    Patterns = [Resource.ProjectPlan.Filters.Filter_ImageBmpFilePattern]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImageWebpFileType,
                    Patterns = [Resource.ProjectPlan.Filters.Filter_ImageWebpFilePattern]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ImageSvgFileType,
                    Patterns = [Resource.ProjectPlan.Filters.Filter_ImageSvgFilePattern]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_PdfFileType,
                    Patterns = [Resource.ProjectPlan.Filters.Filter_PdfFilePattern]
                }
            ];

        private static readonly IList<IFileFilter> s_CsvExportFileFilters =
            [
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_CsvFileType,
                    Patterns = [Resource.ProjectPlan.Filters.Filter_CsvFilePattern]
                }
            ];

        private static readonly IList<IFileFilter> s_WorkbookExportFileFilters =
            [
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ExcelFileType,
                    Patterns = [Resource.ProjectPlan.Filters.Filter_ExcelXlsxFilePattern]
                }
            ];

        // The shape value that the modified beta-PERT distribution has when the user does not change it: the usual 4.
        private const double c_DefaultModifiedBetaShape = 4.0;

        // The progress is reported at most this often, in ticks of the stopwatch.
        private static readonly long s_ProgressInterval = Stopwatch.Frequency / 10;

        // The progress is written to the log at most this often. The log is how a run of zpp, or of a server, which has no
        // progress bar, shows that it has not stopped.
        private static readonly long s_LogInterval = 2 * Stopwatch.Frequency;

        private readonly ICoreViewModel m_CoreViewModel;
        private readonly ISettingService m_SettingService;
        private readonly IDialogService m_DialogService;
        private readonly IDateTimeCalculator m_DateTimeCalculator;
        private readonly IScottPlotImageExporter m_ScottPlotImageExporter;

        // What a bound control shows can only be changed on the UI thread. A run reports its progress from the threads
        // of the simulation, and the presentation is made on the task pool, and so what they produce is handed to
        // the UI thread here, in order.
        private readonly IUIDispatcher m_UiDispatcher;

        private readonly ILogger<SimulationChartManagerViewModel> m_Logger;
        private long m_LastLogTicks;

        // Reclaims the unmanaged Skia memory of each plot this view model replaces.
        private readonly PlotRetirer m_PlotRetirer;

        // The reactive pipelines, made by StartSubscriptions and not by the constructor: see IStartSubscriptions.
        private readonly SubscriptionLifetime m_SubscriptionLifetime = new();
        private IDisposable? m_BuildPresentationSub;
        private IDisposable? m_SettingsSub;
        private IDisposable? m_SummarySub;
        private IDisposable? m_ScenarioSub;

        // The run that is in progress, if there is one.
        private int m_RunGate;
        private CancellationTokenSource? m_RunCancellation;
        private long m_LastProgressTicks;

        // What the last run of this session found, and what the CSV files need that the summary does not hold. The
        // iterations are not in a project file, and so a result that was loaded has none of them: m_ResultSummary is
        // the summary that m_Result belongs to.
        private SimulationResult<int>? m_Result;
        private SimulationSummaryModel? m_ResultSummary;
        private IReadOnlyDictionary<int, string> m_ActivityNames = new Dictionary<int, string>();

        // The summary that the tables and the chart show, and the revision of the scenario that the run in progress
        // belongs to.
        private SimulationSummaryModel? m_PresentedSummary;
        private int m_RunScenarioRevision;

        #endregion

        #region Ctors

        public SimulationChartManagerViewModel(
            ICoreViewModel coreViewModel,
            ISettingService settingService,
            IDialogService dialogService,
            IDateTimeCalculator dateTimeCalculator,
            IScottPlotImageExporter scottPlotImageExporter,
            IUIDispatcher uiDispatcher,
            ILogger<SimulationChartManagerViewModel> logger)
        {
            ArgumentNullException.ThrowIfNull(coreViewModel);
            ArgumentNullException.ThrowIfNull(settingService);
            ArgumentNullException.ThrowIfNull(dialogService);
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            ArgumentNullException.ThrowIfNull(scottPlotImageExporter);
            ArgumentNullException.ThrowIfNull(uiDispatcher);
            ArgumentNullException.ThrowIfNull(logger);
            m_Lock = new();
            m_CoreViewModel = coreViewModel;
            m_SettingService = settingService;
            m_DialogService = dialogService;
            m_DateTimeCalculator = dateTimeCalculator;
            m_ScottPlotImageExporter = scottPlotImageExporter;
            m_UiDispatcher = uiDispatcher;
            m_Logger = logger;
            m_SimulationChartPlotModel = BuildEmptyPlotModel(coreViewModel.BaseTheme);
            m_PlotRetirer = new PlotRetirer(uiDispatcher);

            m_StatusText = Resource.ProjectPlan.Labels.Label_SimulationNoResult;

            m_IsBusy = this
                .WhenAnyValue(ssm => ssm.m_CoreViewModel.IsBusy)
                .ToProperty(this, ssm => ssm.IsBusy);

            m_HasStaleOutputs = this
                .WhenAnyValue(ssm => ssm.m_CoreViewModel.HasStaleOutputs)
                .ToProperty(this, ssm => ssm.HasStaleOutputs);

            m_HasCompilationErrors = this
                .WhenAnyValue(ssm => ssm.m_CoreViewModel.HasCompilationErrors)
                .ToProperty(this, ssm => ssm.HasCompilationErrors);

            m_IsModifiedBetaDistribution = this
                .WhenAnyValue(ssm => ssm.m_CoreViewModel.SimulationSettings, (SimulationSettingsModel settings) => settings.Distribution == DurationDistribution.ModifiedBetaPert)
                .ToProperty(this, ssm => ssm.IsModifiedBetaDistribution);

            m_ShowDates = this
                .WhenAnyValue(ssm => ssm.m_CoreViewModel.DisplaySettingsViewModel.ShowDates)
                .ToProperty(this, ssm => ssm.ShowDates);

            m_HasResult = this
                .WhenAnyValue(ssm => ssm.m_CoreViewModel.SimulationSummary, (SimulationSummaryModel? summary) => summary is not null && summary.HasResult)
                .ToProperty(this, ssm => ssm.HasResult);

            // The result belongs to the plan only while the plan has not compiled again.
            m_IsResultStale = this
                .WhenAnyValue(
                    ssm => ssm.HasResult,
                    ssm => ssm.ResultRevision,
                    ssm => ssm.m_CoreViewModel.CompilationOutputRevision,
                    ssm => ssm.m_CoreViewModel.HasStaleOutputs,
                    (hasResult, resultRevision, revision, hasStaleOutputs) => hasResult && (hasStaleOutputs || resultRevision != revision))
                .ToProperty(this, ssm => ssm.IsResultStale);

            // The commands come after the properties that they observe: a command reads them as soon as it is made.
            // A plan with no activities is told to the user when they ask, and not by a button that does nothing.
            // What a command can do reaches it through the dispatcher: see ForTheUiThread.
            IObservable<bool> canRun = ForTheUiThread(this
                .WhenAnyValue(
                    ssm => ssm.IsRunning,
                    ssm => ssm.m_CoreViewModel.HasCompilationErrors,
                    (isRunning, hasErrors) => !isRunning && !hasErrors));

            RunSimulationCommand = ReactiveCommand.CreateFromTask(() => RunSimulationAsync(), canRun);

            CancelSimulationCommand = ReactiveCommand.Create(
                CancelSimulation,
                ForTheUiThread(this.WhenAnyValue(ssm => ssm.IsRunning)));

            // The result itself, and not HasResult: a scenario also saves and exports a result in which no iteration is valid.
            IObservable<bool> canClear = ForTheUiThread(this
                .WhenAnyValue(
                    ssm => ssm.IsRunning,
                    ssm => ssm.m_CoreViewModel.SimulationSummary,
                    (bool isRunning, SimulationSummaryModel? summary) => !isRunning && summary is not null));

            {
                ReactiveCommand<RxVoid, RxVoid> clearSimulationResultCommand = ReactiveCommand.CreateFromTask(ClearSimulationResultAsync, canClear);
                ClearSimulationResultCommand = clearSimulationResultCommand;
            }

            ResetSimulationChartCommand = ReactiveCommand.Create(ResetSimulationChart);

            {
                ReactiveCommand<RxVoid, RxVoid> saveSimulationChartImageFileCommand = ReactiveCommand.CreateFromTask(SaveSimulationChartImageFileAsync);
                SaveSimulationChartImageFileCommand = saveSimulationChartImageFileCommand;
            }

            {
                ReactiveCommand<RxVoid, RxVoid> exportCsvFilesCommand = ReactiveCommand.CreateFromTask(ExportCsvFilesAsync, ForTheUiThread(this.WhenAnyValue(ssm => ssm.HasResult)));
                ExportCsvFilesCommand = exportCsvFilesCommand;
            }

            {
                ReactiveCommand<RxVoid, RxVoid> exportWorkbookCommand = ReactiveCommand.CreateFromTask(ExportWorkbookAsync, ForTheUiThread(this.WhenAnyValue(ssm => ssm.HasResult)));
                ExportWorkbookCommand = exportWorkbookCommand;
            }

            Id = Resource.ProjectPlan.Titles.Title_SimulationChart;
            Title = Resource.ProjectPlan.Titles.Title_SimulationChart;
        }

        #endregion

        #region Properties

        private Plot m_SimulationChartPlotModel;
        public Plot SimulationChartPlotModel
        {
            get
            {
                return m_SimulationChartPlotModel;
            }
            private set
            {
                lock (m_Lock)
                {
                    this.RaiseAndSetIfChanged(ref m_SimulationChartPlotModel, value);
                }
            }
        }

        public object? ImageBounds { get; set; }

        // The revision of the compilation outputs that the plan was at when the result was made.
        private int m_ResultRevision;
        private int ResultRevision
        {
            get => m_ResultRevision;
            set => this.RaiseAndSetIfChanged(ref m_ResultRevision, value);
        }

        #endregion

        #region Private Methods

        // A command tells the button or the menu item that handles it when it can or cannot run, and it does so on the
        // thread that changed what it observes. A button and a menu item belong to the UI thread, and the core changes
        // the result and the compilation errors on other threads (a project closes on the task pool). This hands each
        // state to the dispatcher, which runs it on the UI thread on the desktop and inline in a job, and in the order
        // that the states came.
        private IObservable<bool> ForTheUiThread(IObservable<bool> state)
        {
            return Observable.Create<bool>(observer =>
                state.Subscribe(
                    value => m_UiDispatcher.Defer(() => observer.OnNext(value)),
                    observer.OnError,
                    observer.OnCompleted));
        }

        private static ulong NewSeed()
        {
            Span<byte> bytes = stackalloc byte[sizeof(ulong)];
            RandomNumberGenerator.Fill(bytes);
            return BitConverter.ToUInt64(bytes);
        }

        // The first problem with the settings, or null when there is none.
        private string? FindInvalidSetting()
        {
            if (Iterations < 1 || Iterations > GraphLimits.MaximumSimulationIterations)
            {
                return string.Format(
                    CultureInfo.CurrentCulture,
                    Resource.ProjectPlan.Messages.Message_SimulationIterationsOutOfRange,
                    GraphLimits.MaximumSimulationIterations);
            }

            if (Distribution == DurationDistribution.ModifiedBetaPert
                && (double.IsNaN(ModifiedBetaShape) || double.IsInfinity(ModifiedBetaShape) || ModifiedBetaShape <= 0.0))
            {
                return Resource.ProjectPlan.Messages.Message_SimulationShapeOutOfRange;
            }

            return null;
        }

        private void ReportProgress(int done, int total, Stopwatch stopwatch, IProgress<int>? observer)
        {
            long now = Stopwatch.GetTimestamp();
            long last = Interlocked.Read(ref m_LastProgressTicks);

            // Many threads report at the same time, and a report that came less than a tenth of a second after
            // the last one is dropped, unless it is the last of the run.
            if (done < total
                && (now - last < s_ProgressInterval || Interlocked.CompareExchange(ref m_LastProgressTicks, now, last) != last))
            {
                return;
            }

            double fraction = Math.Clamp(done / (double)total, 0.0, 1.0);
            TimeSpan elapsed = stopwatch.Elapsed;
            TimeSpan remaining = fraction > 0.0
                ? TimeSpan.FromTicks((long)(elapsed.Ticks * ((1.0 / fraction) - 1.0)))
                : TimeSpan.Zero;

            string text = string.Format(
                CultureInfo.CurrentCulture,
                Resource.ProjectPlan.Labels.Label_SimulationProgress,
                done,
                total,
                FormatDuration(remaining));

            SetStatus(fraction, text);

            // The caller who asked to be told is told as often as the panel is. It runs on a thread of the simulation, and so
            // whatever it does must not stop the run.
            if (observer is not null)
            {
                try
                {
                    observer.Report(done);
                }
                catch (Exception ex)
                {
                    m_Logger.LogDebug(ex, "Simulation: the observer of the progress failed");
                }
            }

            // Rarely, and not at the end, which the log says in its own words.
            long lastLog = Interlocked.Read(ref m_LastLogTicks);
            if (done < total
                && now - lastLog >= s_LogInterval
                && Interlocked.CompareExchange(ref m_LastLogTicks, now, lastLog) == lastLog)
            {
                m_Logger.LogInformation("Simulation: {Progress}", text);
            }
        }

        // The progress and what it says change together, on the UI thread, and in the order in which they were
        // reported: the last word of a run (done, or cancelled) must not be overwritten by a report that was still
        // on its way.
        private void SetStatus(double progress, string text)
        {
            m_UiDispatcher.Defer(() =>
            {
                Progress = progress;
                StatusText = text;
            });
        }

        private static string FormatDuration(TimeSpan duration)
        {
            if (duration.TotalSeconds < 1.0)
            {
                return string.Format(CultureInfo.CurrentCulture, @"{0:0.0} s", duration.TotalSeconds);
            }
            if (duration.TotalMinutes < 1.0)
            {
                return string.Format(CultureInfo.CurrentCulture, @"{0:0} s", duration.TotalSeconds);
            }
            if (duration.TotalHours < 1.0)
            {
                return string.Format(CultureInfo.CurrentCulture, @"{0}:{1:00}", (int)duration.TotalMinutes, duration.Seconds);
            }
            return string.Format(CultureInfo.CurrentCulture, @"{0}:{1:00}:{2:00}", (int)duration.TotalHours, duration.Minutes, duration.Seconds);
        }

        // The simulation itself. It runs on the task pool: a copy of the plan, the simulator, and the statistics.
        private SimulationOutcome Simulate(
            SimulationSettings settings,
            int? targetFinishTime,
            IProgress<int> progress,
            CancellationToken cancellationToken)
        {
            SimulationInputModel input = m_CoreViewModel.CaptureSimulationInput();
            List<IDependentActivity> activities = [.. input.Activities.Cast<IDependentActivity>()];

            // The plan can have changed since its last compile, when automatic compilation is off. The compile of the
            // simulator sees the expected durations only, and thus this checks the estimates, as a compile does.
            if (EstimateLimitCheck.FindProblem(activities) is not null)
            {
                throw new InvalidOperationException(Resource.ProjectPlan.Messages.Message_SimulationCompilationErrors);
            }

            // The plan is scheduled with the builders of the application, and the first check of the plan is a compile by
            // the compiler of the application. These are the builders and the compiler that a compile uses. A
            // simulation then schedules in the same way as the compile does, also when the builder has other engines.
            // The activities are copies of the ones that a compile takes (see CaptureSimulationInput), so they have
            // the activity type of the application.
            var simulator = new ScheduleSimulator<int, int, int, IDependentActivity>(
                activities,
                input.Resources,
                input.WorkStreams,
                input.Estimates,
                new VertexGraphFactory());

            if (simulator.CompilationErrors.Count > 0)
            {
                throw new InvalidOperationException(Resource.ProjectPlan.Messages.Message_SimulationCompilationErrors);
            }

            SimulationResult<int> result = simulator.Run(settings, progress, cancellationToken);

            SimulationSummaryModel summary = SimulationAnalyzer.Analyze(
                result,
                input.ActivityNames,
                simulator.PlannedFinishTime,
                targetFinishTime,
                settings);

            return new SimulationOutcome(result, summary, input.ActivityNames, input.CompilationOutputRevision);
        }

        private sealed record SimulationOutcome(
            SimulationResult<int> Result,
            SimulationSummaryModel Summary,
            IReadOnlyDictionary<int, string> ActivityNames,
            int CompilationOutputRevision);

        // The date on which a project that takes the given days finishes, as the display shows it: the day that the
        // last of its days ends on, in the working calendar of the settings.
        private DateTimeOffset FinishDateOf(int days, DateTimeOffset projectStart)
        {
            DateTimeOffset finish = m_DateTimeCalculator.AddDays(projectStart, days);
            return m_DateTimeCalculator.DisplayFinishDate(finish, finish, 1);
        }

        // The finish time of the first day that finishes on the given date or after it: the inverse of FinishDateOf.
        // The finish dates never go back as the days go up, and so a search that halves the range finds it.
        private int DaysOfFinishDate(DateTimeOffset date)
        {
            DateTimeOffset projectStart = m_CoreViewModel.ProjectStart;
            int low = 0;
            int high = GraphLimits.MaximumTimeValue;

            while (low < high)
            {
                int middle = low + ((high - low) / 2);

                if (FinishDateOf(middle, projectStart).Date >= date.Date)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return low;
        }

        // The finish time as the user reads it: the day number, and the date as well when the dates are on display.
        private string FormatFinish(int days, bool showDates, DateTimeOffset projectStart)
        {
            string number = days.ToString(CultureInfo.CurrentCulture);

            if (!showDates)
            {
                return number;
            }

            string date = FinishDateOf(days, projectStart).ToString(DateTimeCalculator.DateFormat);
            return $@"{number} ({date})";
        }

        private List<SimulationStatisticModel> BuildStatistics(
            SimulationSummaryModel summary,
            bool showDates,
            DateTimeOffset projectStart)
        {
            var statistics = new List<SimulationStatisticModel>();

            void Add(string name, string value) => statistics.Add(new SimulationStatisticModel { Name = name, Value = value });

            // How the run was set up comes first. The settings of the scenario can be other than these, because a person can
            // change them after the run, and so the result says which values made it.
            Add(Resource.ProjectPlan.Labels.Label_SimulationSeed, summary.Seed.ToString(CultureInfo.CurrentCulture));
            Add(Resource.ProjectPlan.Labels.Label_SimulationDistribution, StringConverters.DurationDistributionValue(summary.Distribution));

            if (summary.ModifiedBetaShape is double shape)
            {
                Add(Resource.ProjectPlan.Labels.Label_SimulationShape, shape.ToString(CultureInfo.CurrentCulture));
            }

            Add(
                Resource.ProjectPlan.Labels.Label_SimulationIterationCount,
                summary.ValidIterationCount.ToString(CultureInfo.CurrentCulture));

            // The failed iterations, as a count and a share of all the iterations, and why they failed. The statistics that
            // follow are of the valid iterations only. An iteration that missed a maximum latest finish time is a late one, and
            // so the statistics are then too early. A reason that no iteration had has no row.
            if (summary.FailedIterationCount > 0)
            {
                Add(
                    Resource.ProjectPlan.Labels.Label_SimulationFailedIterations,
                    CountAndShare(summary.FailedIterationCount, summary.IterationCount));
            }

            if (summary.ResourceSchedulingStallIterationCount > 0)
            {
                Add(
                    Resource.ProjectPlan.Labels.Label_SimulationFailedResourceScheduling,
                    CountAndShare(summary.ResourceSchedulingStallIterationCount, summary.IterationCount));
            }

            if (summary.MaximumTimeValueExceededIterationCount > 0)
            {
                Add(
                    Resource.ProjectPlan.Labels.Label_SimulationFailedTimeLimit,
                    CountAndShare(summary.MaximumTimeValueExceededIterationCount, summary.IterationCount));
            }

            foreach (SimulationActivityCriticalityModel activity in summary.Activities
                .Where(x => x.MaximumLatestFinishTimeMissCount > 0)
                .OrderByDescending(x => x.MaximumLatestFinishTimeMissCount)
                .ThenBy(x => x.ActivityId))
            {
                Add(
                    $@"{Resource.ProjectPlan.Labels.Label_SimulationMissedMaximumLatestFinishTime}: {activity.Name}",
                    CountAndShare(activity.MaximumLatestFinishTimeMissCount, summary.IterationCount));
            }

            // The rows above give the counts. This row says what they mean for the statistics that follow: an iteration that
            // missed a maximum latest finish time is a late one, and it is in none of them.
            if (summary.InvalidConstraintsIterationCount > 0)
            {
                Add(
                    Resource.ProjectPlan.Labels.Label_SimulationWarning,
                    Resource.ProjectPlan.Labels.Label_SimulationStatisticsTooEarly);
            }

            if (!summary.HasResult)
            {
                return statistics;
            }

            Add(Resource.ProjectPlan.Labels.Label_SimulationPlannedFinish, FormatFinish(summary.PlannedFinishTime, showDates, projectStart));
            Add(Resource.ProjectPlan.Labels.Label_SimulationMean, summary.Mean.ToString(@"0.0", CultureInfo.CurrentCulture));
            Add(Resource.ProjectPlan.Labels.Label_SimulationStandardDeviation, summary.StandardDeviation.ToString(@"0.00", CultureInfo.CurrentCulture));
            Add(Resource.ProjectPlan.Labels.Label_SimulationEarliest, FormatFinish(summary.Minimum, showDates, projectStart));
            Add(Resource.ProjectPlan.Labels.Label_SimulationLatest, FormatFinish(summary.Maximum, showDates, projectStart));

            foreach (SimulationPercentileModel percentile in summary.Percentiles)
            {
                Add(
                    string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Labels.Label_SimulationPercentile, percentile.Percentile),
                    FormatFinish(percentile.FinishTime, showDates, projectStart));
            }

            if (summary.TargetFinishTime is int target && summary.TargetProbability is double probability)
            {
                Add(
                    $@"{Resource.ProjectPlan.Labels.Label_SimulationTargetProbability}: {FormatFinish(target, showDates, projectStart)}",
                    probability.ToString(@"P1", CultureInfo.CurrentCulture));
            }

            return statistics;
        }

        // A count of iterations and its share of all the iterations: 82 (41.0 %).
        private static string CountAndShare(int count, int iterationCount)
        {
            string share = ((double)count / iterationCount).ToString(@"P1", CultureInfo.CurrentCulture);
            return $@"{count.ToString(CultureInfo.CurrentCulture)} ({share})";
        }

        private async Task ClearSimulationResultAsync()
        {
            try
            {
                // The question is about the result of the scenario that is open now. A scenario that loads while the question is
                // open keeps its result.
                int scenarioRevision = m_CoreViewModel.ProjectScenarioRevision;

                bool confirmation = await m_DialogService.ShowConfirmationAsync(
                    Resource.ProjectPlan.Titles.Title_ClearSimulationResult,
                    string.Empty,
                    Resource.ProjectPlan.Messages.Message_ClearSimulationResult);

                if (!confirmation)
                {
                    return;
                }

                // The pipeline of the result (StartSubscriptions) empties the tables and the chart, and drops the iterations. The
                // core takes its lock for this, and the UI thread does not wait for it.
                await Task.Run(() => m_CoreViewModel.TrySetSimulationSummary(null, scenarioRevision));
            }
            catch (Exception ex)
            {
                await ReportErrorAsync(ex.Message);
            }
        }

        private void ResetSimulationChart()
        {
            SimulationChartPlotModel.Axes.AutoScale();
        }

        private async Task SaveSimulationChartImageFileAsync()
        {
            try
            {
                string title = m_SettingService.ProjectTitle;
                title = string.IsNullOrWhiteSpace(title) ? Resource.ProjectPlan.Titles.Title_UntitledProject : title;
                string outputFile = $@"{title}{Resource.ProjectPlan.Suffixes.Suffix_SimulationChart}";
                string directory = m_SettingService.ProjectDirectory;
                string? filename = await m_DialogService.ShowSaveFileDialogAsync(outputFile, directory, s_ImageExportFileFilters);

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
                        stream => WriteSimulationChartImageAsync(stream, format, boundedWidth, boundedHeight));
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

        // The CSV files are written side by side, under one name that the user chooses: the name, then a word
        // for what the file holds.
        private async Task ExportCsvFilesAsync()
        {
            try
            {
                SimulationSummaryModel? summary;
                SimulationResult<int>? result;
                IReadOnlyDictionary<int, string> names;

                lock (m_Lock)
                {
                    summary = Summary;
                    result = ReferenceEquals(m_ResultSummary, summary) ? m_Result : null;
                    names = m_ActivityNames;
                }

                if (summary is null)
                {
                    return;
                }

                string title = m_SettingService.ProjectTitle;
                title = string.IsNullOrWhiteSpace(title) ? Resource.ProjectPlan.Titles.Title_UntitledProject : title;
                string outputFile = $@"{title}{Resource.ProjectPlan.Suffixes.Suffix_SimulationCsv}.{Resource.ProjectPlan.Filters.Filter_CsvFileExtension}";
                string directory = m_SettingService.ProjectDirectory;
                string? filename = await m_DialogService.ShowSaveFileDialogAsync(outputFile, directory, s_CsvExportFileFilters);

                if (string.IsNullOrWhiteSpace(filename))
                {
                    return;
                }

                string baseName = Path.Combine(
                    Path.GetDirectoryName(filename) ?? string.Empty,
                    Path.GetFileNameWithoutExtension(filename));

                // The iterations are not in a project file. A result that was loaded has the four files, and a run in this
                // session has the fifth too.
                (string Suffix, SimulationCsvFile File)[] files =
                [
                    (Resource.ProjectPlan.Suffixes.Suffix_SimulationStatistics, SimulationCsvFile.Statistics),
                    (Resource.ProjectPlan.Suffixes.Suffix_SimulationHistogram, SimulationCsvFile.Histogram),
                    (Resource.ProjectPlan.Suffixes.Suffix_SimulationPaths, SimulationCsvFile.Paths),
                    (Resource.ProjectPlan.Suffixes.Suffix_SimulationActivities, SimulationCsvFile.Activities),
                    .. result is null ? Array.Empty<(string, SimulationCsvFile)>() : [(Resource.ProjectPlan.Suffixes.Suffix_SimulationIterations, SimulationCsvFile.Iterations)],
                ];

                await Task.Run(() =>
                {
                    foreach ((string suffix, SimulationCsvFile file) in files)
                    {
                        FileStreamHelper.Save(
                            $@"{baseName}{suffix}.{Resource.ProjectPlan.Filters.Filter_CsvFileExtension}",
                            stream => WriteCsv(stream, file, summary, result, names));
                    }
                });

                await m_DialogService.ShowInfoAsync(
                    Resource.ProjectPlan.Titles.Title_SimulationChart,
                    string.Empty,
                    string.Format(
                        CultureInfo.CurrentCulture,
                        Resource.ProjectPlan.Messages.Message_SimulationFilesSaved,
                        files.Length,
                        Path.GetDirectoryName(filename) ?? string.Empty));
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        // The result as one workbook, in the file that the user chooses.
        private async Task ExportWorkbookAsync()
        {
            try
            {
                lock (m_Lock)
                {
                    if (Summary is null)
                    {
                        return;
                    }
                }

                string title = m_SettingService.ProjectTitle;
                title = string.IsNullOrWhiteSpace(title) ? Resource.ProjectPlan.Titles.Title_UntitledProject : title;
                string outputFile = $@"{title}{Resource.ProjectPlan.Suffixes.Suffix_SimulationWorkbook}.{Resource.ProjectPlan.Filters.Filter_ProjectXlsxFileExtension}";
                string directory = m_SettingService.ProjectDirectory;
                string? filename = await m_DialogService.ShowSaveFileDialogAsync(outputFile, directory, s_WorkbookExportFileFilters);

                if (string.IsNullOrWhiteSpace(filename))
                {
                    return;
                }

                await Task.Run(() => FileStreamHelper.Save(filename, stream => WriteWorkbook(stream)));

                await m_DialogService.ShowInfoAsync(
                    Resource.ProjectPlan.Titles.Title_SimulationChart,
                    string.Empty,
                    string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_SimulationWorkbookSaved, filename));
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        // The result as one workbook: the settings of the scenario, the result, and the iterations when this session made the result.
        private void WriteWorkbook(Stream stream)
        {
            SimulationSummaryModel? summary;
            SimulationResult<int>? result;
            IReadOnlyDictionary<int, string> names;

            lock (m_Lock)
            {
                summary = Summary;
                result = ReferenceEquals(m_ResultSummary, summary) ? m_Result : null;
                names = m_ActivityNames;
            }

            if (summary is null)
            {
                throw new InvalidOperationException(Resource.ProjectPlan.Messages.Message_SimulationNoResult);
            }

            SimulationWorkbook.Write(stream, m_CoreViewModel.SimulationSettings, summary, result, names, m_DateTimeCalculator.GetLocalNow());
        }

        // One CSV file, as the panel saves it. A byte order mark leads, so that Excel reads the names of the activities as
        // UTF-8.
        private static void WriteCsv(
            Stream stream,
            SimulationCsvFile file,
            SimulationSummaryModel summary,
            SimulationResult<int>? result,
            IReadOnlyDictionary<int, string> names)
        {
            using var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true);

            switch (file)
            {
                case SimulationCsvFile.Statistics:
                    SimulationCsvWriter.WriteStatistics(writer, summary);
                    break;
                case SimulationCsvFile.Histogram:
                    SimulationCsvWriter.WriteHistogram(writer, summary);
                    break;
                case SimulationCsvFile.Paths:
                    SimulationCsvWriter.WritePaths(writer, summary);
                    break;
                case SimulationCsvFile.Activities:
                    SimulationCsvWriter.WriteActivities(writer, summary);
                    break;
                case SimulationCsvFile.Iterations:
                    SimulationCsvWriter.WriteIterations(
                        writer,
                        result ?? throw new InvalidOperationException(Resource.ProjectPlan.Messages.Message_SimulationNoIterations),
                        names);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(file), file, null);
            }
        }

        #endregion

        #region ISimulationChartManagerViewModel Members

        private readonly ObservableAsPropertyHelper<bool> m_IsBusy;
        public bool IsBusy => m_IsBusy.Value;

        private readonly ObservableAsPropertyHelper<bool> m_HasStaleOutputs;
        public bool HasStaleOutputs => m_HasStaleOutputs.Value;

        private readonly ObservableAsPropertyHelper<bool> m_HasCompilationErrors;
        public bool HasCompilationErrors => m_HasCompilationErrors.Value;

        // The settings are the scenario's, and the core owns them: a project file holds them. A property here reads
        // them from the core and writes them to it, and says that it changed when the core changes (a scenario that
        // loads has other settings).
        private void ChangeSettings(Func<SimulationSettingsModel, SimulationSettingsModel> change, string name)
        {
            SimulationSettingsModel before = m_CoreViewModel.SimulationSettings;
            SimulationSettingsModel after = change(before);

            if (after == before)
            {
                return;
            }

            this.RaisePropertyChanging(name);
            m_CoreViewModel.SimulationSettings = after;
            this.RaisePropertyChanged(name);
        }

        public int Iterations
        {
            get => m_CoreViewModel.SimulationSettings.Iterations;
            set => ChangeSettings(x => x with { Iterations = value }, nameof(Iterations));
        }

        public bool UseRandomSeed
        {
            get => m_CoreViewModel.SimulationSettings.UseRandomSeed;
            set => ChangeSettings(x => x with { UseRandomSeed = value }, nameof(UseRandomSeed));
        }

        public ulong Seed
        {
            get => m_CoreViewModel.SimulationSettings.Seed;
            set => ChangeSettings(x => x with { Seed = value }, nameof(Seed));
        }

        public DurationDistribution Distribution
        {
            get => m_CoreViewModel.SimulationSettings.Distribution;
            set => ChangeSettings(x => x with { Distribution = value }, nameof(Distribution));
        }

        private readonly ObservableAsPropertyHelper<bool> m_IsModifiedBetaDistribution;
        public bool IsModifiedBetaDistribution => m_IsModifiedBetaDistribution.Value;

        public double ModifiedBetaShape
        {
            get => m_CoreViewModel.SimulationSettings.ModifiedBetaShape;
            set => ChangeSettings(x => x with { ModifiedBetaShape = value }, nameof(ModifiedBetaShape));
        }

        // The target that a run uses. When the settings give the target as a date (a file can), it is the finish time of the
        // end of that date in the calendar of now, and the date stays in the settings. A number from the user is a new
        // target: it takes the place of the date. A number that is the one that the date gives changes nothing.
        public int? TargetFinishTime
        {
            get => SimulationTargetHelper.Resolve(m_CoreViewModel.SimulationSettings, m_DateTimeCalculator, m_CoreViewModel.ProjectStart);
            set
            {
                if (value != TargetFinishTime)
                {
                    ChangeSettings(x => x with { TargetFinishTime = value, TargetFinishDateTime = null }, nameof(TargetFinishTime));
                }

                this.RaisePropertyChanged(nameof(TargetFinishDate));
            }
        }

        // The settings changed under the panel (a scenario loaded or reset): every property that reads them says so.
        private void RaiseSettingsChanged()
        {
            this.RaisePropertyChanged(nameof(Iterations));
            this.RaisePropertyChanged(nameof(UseRandomSeed));
            this.RaisePropertyChanged(nameof(Seed));
            this.RaisePropertyChanged(nameof(Distribution));
            this.RaisePropertyChanged(nameof(ModifiedBetaShape));
            this.RaisePropertyChanged(nameof(TargetFinishTime));
            this.RaisePropertyChanged(nameof(TargetFinishDate));
        }

        private readonly ObservableAsPropertyHelper<bool> m_ShowDates;
        public bool ShowDates => m_ShowDates.Value;

        public DateTimeOffset? TargetFinishDate
        {
            get => TargetFinishTime is int days ? FinishDateOf(days, m_CoreViewModel.ProjectStart) : null;
            set => TargetFinishTime = value is DateTimeOffset date ? DaysOfFinishDate(date) : null;
        }

        private int m_MaxDegreeOfParallelism = -1;
        public int MaxDegreeOfParallelism
        {
            get => Volatile.Read(ref m_MaxDegreeOfParallelism);
            set
            {
                if (value < -1 || value == 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, Resource.ProjectPlan.Messages.Message_SimulationThreadsOutOfRange);
                }

                Volatile.Write(ref m_MaxDegreeOfParallelism, value);
            }
        }

        private bool m_IsRunning;
        public bool IsRunning
        {
            get => m_IsRunning;
            private set => this.RaiseAndSetIfChanged(ref m_IsRunning, value);
        }

        private double m_Progress;
        public double Progress
        {
            get => m_Progress;
            private set => this.RaiseAndSetIfChanged(ref m_Progress, value);
        }

        private string m_StatusText;
        public string StatusText
        {
            get => m_StatusText;
            private set => this.RaiseAndSetIfChanged(ref m_StatusText, value);
        }

        private readonly ObservableAsPropertyHelper<bool> m_HasResult;
        public bool HasResult => m_HasResult.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsResultStale;
        public bool IsResultStale => m_IsResultStale.Value;

        // What the last run found, or what the project file held: the scenario's, and the core owns it.
        public SimulationSummaryModel? Summary => m_CoreViewModel.SimulationSummary;

        private IReadOnlyList<SimulationStatisticModel> m_Statistics = [];
        public IReadOnlyList<SimulationStatisticModel> Statistics
        {
            get => m_Statistics;
            private set => this.RaiseAndSetIfChanged(ref m_Statistics, value);
        }

        private IReadOnlyList<SimulationPathModel> m_Paths = [];
        public IReadOnlyList<SimulationPathModel> Paths
        {
            get => m_Paths;
            private set => this.RaiseAndSetIfChanged(ref m_Paths, value);
        }

        private IReadOnlyList<SimulationActivityCriticalityModel> m_Activities = [];
        public IReadOnlyList<SimulationActivityCriticalityModel> Activities
        {
            get => m_Activities;
            private set => this.RaiseAndSetIfChanged(ref m_Activities, value);
        }

        public ICommand RunSimulationCommand { get; }

        public ICommand CancelSimulationCommand { get; }

        public ICommand ClearSimulationResultCommand { get; }

        public ICommand ResetSimulationChartCommand { get; }

        public ICommand SaveSimulationChartImageFileCommand { get; }

        public ICommand ExportCsvFilesCommand { get; }

        public ICommand ExportWorkbookCommand { get; }

        public Task RunSimulationAsync()
        {
            return RunSimulationAsync(CancellationToken.None);
        }

        public Task RunSimulationAsync(CancellationToken cancellationToken)
        {
            return RunAsync(cancellationToken, useSavedSeed: false, observer: null);
        }

        public Task RunSimulationWithSavedSeedAsync(CancellationToken cancellationToken, IProgress<int>? progress = null)
        {
            return RunAsync(cancellationToken, useSavedSeed: true, progress);
        }

        private async Task RunAsync(
            CancellationToken cancellationToken,
            bool useSavedSeed,
            IProgress<int>? observer)
        {
            // One run at a time. A second request while a run is in progress does nothing.
            if (Interlocked.CompareExchange(ref m_RunGate, 1, 0) != 0)
            {
                return;
            }

            CancellationTokenSource? cancellation = null;

            try
            {
                string? invalidSetting = FindInvalidSetting();

                if (invalidSetting is not null)
                {
                    await ReportErrorAsync(invalidSetting);
                    return;
                }

                if (HasCompilationErrors)
                {
                    await ReportErrorAsync(Resource.ProjectPlan.Messages.Message_SimulationCompilationErrors);
                    return;
                }

                if (m_CoreViewModel.RawActivities.Count == 0)
                {
                    await ReportErrorAsync(Resource.ProjectPlan.Messages.Message_SimulationNoActivities);
                    return;
                }

                // The seed that the run uses is shown, so that a result the user likes can be made again.
                // A run that is told to use the saved seed leaves the settings as the scenario has them, "New seed each run" with
                // them, and so a run of a saved scenario repeats.
                ulong seed = UseRandomSeed && !useSavedSeed ? NewSeed() : Seed;
                Seed = seed;

                // The run belongs to the scenario that is open now. If a scenario loads or resets while it goes on, it stops,
                // and what it found is thrown away.
                int scenarioRevision = m_CoreViewModel.ProjectScenarioRevision;
                Volatile.Write(ref m_RunScenarioRevision, scenarioRevision);

                var settings = new SimulationSettings
                {
                    Iterations = Iterations,
                    Seed = seed,
                    Distribution = Distribution,
                    ModifiedBetaShape = Distribution == DurationDistribution.ModifiedBetaPert
                        ? ModifiedBetaShape
                        : c_DefaultModifiedBetaShape,
                    RecordCriticalActivities = true,
                    RecordCriticalPaths = true,
                    MaxDegreeOfParallelism = MaxDegreeOfParallelism,
                };
                int? target = TargetFinishTime;

                cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                Volatile.Write(ref m_RunCancellation, cancellation);

                IsRunning = true;
                SetStatus(0.0, string.Empty);
                Interlocked.Exchange(ref m_LastProgressTicks, 0);

                m_Logger.LogInformation(
                    "Simulation: {Iterations} iterations, seed {Seed}, {Distribution}, {Threads} threads",
                    settings.Iterations,
                    settings.Seed,
                    settings.Distribution,
                    settings.MaxDegreeOfParallelism < 0 ? Environment.ProcessorCount : settings.MaxDegreeOfParallelism);

                var stopwatch = Stopwatch.StartNew();
                Interlocked.Exchange(ref m_LastLogTicks, Stopwatch.GetTimestamp());
                var progress = new CallbackProgress(done => ReportProgress(done, settings.Iterations, stopwatch, observer));
                CancellationToken token = cancellation.Token;

                SimulationOutcome outcome = await Task.Run(() => Simulate(settings, target, progress, token), token);

                stopwatch.Stop();
                m_Logger.LogInformation("Simulation: done in {Elapsed}", FormatDuration(stopwatch.Elapsed));

                // The scenario was replaced while the run went on: the result is not the scenario's, and nobody sees it.
                if (m_CoreViewModel.ProjectScenarioRevision != scenarioRevision)
                {
                    throw new OperationCanceledException(token);
                }

                SimulationResult<int>? resultBefore;
                SimulationSummaryModel? resultSummaryBefore;
                IReadOnlyDictionary<int, string> activityNamesBefore;
                SimulationSummaryModel? presentedSummaryBefore;
                int resultRevisionBefore = ResultRevision;

                lock (m_Lock)
                {
                    resultBefore = m_Result;
                    resultSummaryBefore = m_ResultSummary;
                    activityNamesBefore = m_ActivityNames;
                    presentedSummaryBefore = m_PresentedSummary;
                    m_Result = outcome.Result;
                    m_ResultSummary = outcome.Summary;
                    m_ActivityNames = outcome.ActivityNames;
                    m_PresentedSummary = outcome.Summary;
                }

                ResultRevision = outcome.CompilationOutputRevision;

                // The comparison above and a write here would be two steps, and a scenario can load or reset between them.
                // It would then get the result of the scenario before it, and the next save would write that result to
                // the file. So the core compares the revision and writes in one step.
                if (!m_CoreViewModel.TrySetSimulationSummary(outcome.Summary, scenarioRevision))
                {
                    lock (m_Lock)
                    {
                        // Only when nothing else changed them since: the panel holds what it held before the run.
                        if (ReferenceEquals(m_ResultSummary, outcome.Summary))
                        {
                            m_Result = resultBefore;
                            m_ResultSummary = resultSummaryBefore;
                            m_ActivityNames = activityNamesBefore;
                            m_PresentedSummary = presentedSummaryBefore;
                        }
                    }

                    ResultRevision = resultRevisionBefore;
                    throw new OperationCanceledException(token);
                }

                BuildPresentation();

                SetStatus(
                    1.0,
                    string.Format(
                        CultureInfo.CurrentCulture,
                        Resource.ProjectPlan.Labels.Label_SimulationDone,
                        FormatDuration(stopwatch.Elapsed)));
            }
            catch (OperationCanceledException)
            {
                SetStatus(0.0, Resource.ProjectPlan.Labels.Label_SimulationCancelled);
            }
            catch (Exception ex)
            {
                SetStatus(0.0, string.Empty);
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
            finally
            {
                Volatile.Write(ref m_RunCancellation, null);
                cancellation?.Dispose();
                IsRunning = false;
                Volatile.Write(ref m_RunGate, 0);
            }
        }

        public void CancelSimulation()
        {
            CancellationTokenSource? cancellation;

            // The core can ask for this while it holds its lock (a scenario resets), and so it takes no lock of its own.
            cancellation = Volatile.Read(ref m_RunCancellation);

            try
            {
                cancellation?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The run finished while the request was on its way, and there is nothing left to cancel.
            }
        }

        public DateOnly GetFinishDate(int finishTime)
        {
            return DateOnly.FromDateTime(FinishDateOf(finishTime, m_CoreViewModel.ProjectStart).DateTime);
        }

        public async Task WriteSimulationChartImageAsync(
            Stream stream,
            ChartImageFormat format,
            int width,
            int height)
        {
            await m_ScottPlotImageExporter.WritePlotImageAsync(SimulationChartPlotModel, stream, format, width, height);
        }

        public Task WriteSimulationCsvAsync(
            Stream stream,
            SimulationCsvFile file)
        {
            ArgumentNullException.ThrowIfNull(stream);

            if (file is not (SimulationCsvFile.Statistics or SimulationCsvFile.Histogram or SimulationCsvFile.Paths or SimulationCsvFile.Activities or SimulationCsvFile.Iterations))
            {
                throw new ArgumentOutOfRangeException(nameof(file), file, null);
            }

            SimulationSummaryModel? summary;
            SimulationResult<int>? result;
            IReadOnlyDictionary<int, string> names;

            lock (m_Lock)
            {
                summary = Summary;
                result = ReferenceEquals(m_ResultSummary, summary) ? m_Result : null;
                names = m_ActivityNames;
            }

            if (summary is null)
            {
                throw new InvalidOperationException(Resource.ProjectPlan.Messages.Message_SimulationNoResult);
            }

            WriteCsv(stream, file, summary, result, names);
            return Task.CompletedTask;
        }

        public Task WriteSimulationWorkbookAsync(Stream stream)
        {
            ArgumentNullException.ThrowIfNull(stream);

            WriteWorkbook(stream);
            return Task.CompletedTask;
        }

        // Presents the summary that the view model holds: the statistics as text, the tables and the chart. This
        // runs when a run finishes, and again when the display settings change what the numbers look like. It can
        // run on any thread, and what it makes is handed to the UI thread.
        public void BuildPresentation()
        {
            SimulationSummaryModel? summary = Summary;
            m_PresentedSummary = summary;

            IReadOnlyList<SimulationStatisticModel> statistics = [];
            IReadOnlyList<SimulationPathModel> paths = [];
            IReadOnlyList<SimulationActivityCriticalityModel> activities = [];

            if (summary is not null)
            {
                statistics = BuildStatistics(
                    summary,
                    m_CoreViewModel.DisplaySettingsViewModel.ShowDates,
                    m_CoreViewModel.ProjectStart);
                paths = summary.Paths;
                activities = summary.Activities;
            }

            m_UiDispatcher.Defer(() =>
            {
                Statistics = statistics;
                Paths = paths;
                Activities = activities;
            });

            BuildSimulationChartPlotModel();
        }

        public void BuildSimulationChartPlotModel()
        {
            CascadeDiagnostics.RecordBuild($@"{nameof(SimulationChartManagerViewModel)}.{nameof(BuildSimulationChartPlotModel)}");
            Plot? plotModel = null;

            lock (m_Lock)
            {
                SimulationSummaryModel? summary = Summary;

                if (summary is not null && summary.HasResult)
                {
                    plotModel = SimulationChartBuilder.Build(
                        summary,
                        m_DateTimeCalculator,
                        m_CoreViewModel.DisplaySettingsViewModel.ShowDates,
                        m_CoreViewModel.ProjectStart,
                        m_CoreViewModel.BaseTheme);
                }
            }

            // A chart without a result has the theme too: the chart shows it at the start and after a reset.
            Plot incoming = plotModel ?? BuildEmptyPlotModel(m_CoreViewModel.BaseTheme);

            m_UiDispatcher.Defer(() =>
            {
                if (m_Disposed)
                {
                    incoming.Dispose();
                    return;
                }

                Plot outgoing = SimulationChartPlotModel;
                SimulationChartPlotModel = incoming;
                m_PlotRetirer.Retire(outgoing);
            });
        }

        private static Plot BuildEmptyPlotModel(BaseTheme baseTheme)
        {
            var plotModel = new Plot();
            plotModel.HideGrid();
            return plotModel.SetBaseTheme(baseTheme);
        }

        private sealed class CallbackProgress
            : IProgress<int>
        {
            private readonly Action<int> m_Callback;

            public CallbackProgress(Action<int> callback)
            {
                m_Callback = callback;
            }

            public void Report(int value) => m_Callback(value);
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

            return await m_ScottPlotImageExporter.RenderPlotImageAsync(SimulationChartPlotModel, width, height);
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

            // The numbers on display depend on the display settings (days or dates, the working calendar, the
            // theme), and a result that is already there is presented again when they change.
            m_BuildPresentationSub = this
                .WhenAnyValue(
                    ssm => ssm.m_CoreViewModel.DisplaySettingsViewModel.ShowDates,
                    ssm => ssm.m_CoreViewModel.DisplaySettingsViewModel.UseClassicDates,
                    ssm => ssm.m_CoreViewModel.DisplaySettingsViewModel.NonWorkingDayMode,
                    ssm => ssm.m_CoreViewModel.ProjectStart,
                    ssm => ssm.m_CoreViewModel.BaseTheme,
                    (showDates, _, _, _, _) => showDates)
                .MuteWhile(this.WhenAnyValue(ssm => ssm.m_CoreViewModel.IsBulkUpdating)) // Conflate redundant notifications while a project scenario is loaded/reset.
                .ObserveOn(RxSchedulers.TaskpoolScheduler)
                .Subscribe(_ => BuildPresentation());

            // The settings are the scenario's, and a scenario that loads or resets has other settings.
            m_SettingsSub = this
                .WhenAnyValue(ssm => ssm.m_CoreViewModel.SimulationSettings)
                .MuteWhile(this.WhenAnyValue(ssm => ssm.m_CoreViewModel.IsBulkUpdating))
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(_ => RaiseSettingsChanged());

            // The result is the scenario's too. One that this panel made is presented already, and it is out of date if
            // the plan compiled since the run began. One that a file held, or none because the scenario reset, is not
            // from a run: it is not out of date, because the file is trusted and there is no newer plan to disagree
            // with, and it is presented unless the pipeline above has presented it already.
            m_SummarySub = this
                .WhenAnyValue(ssm => ssm.m_CoreViewModel.SimulationSummary)
                .Select(summary => ValueTuple.Create(summary)) // A result can be none, and a sequence on a scheduler holds values that are not.
                .MuteWhile(this.WhenAnyValue(ssm => ssm.m_CoreViewModel.IsBulkUpdating))
                .ObserveOn(RxSchedulers.TaskpoolScheduler)
                .Subscribe(change =>
                {
                    SimulationSummaryModel? summary = change.Item1;
                    bool isFromRun;

                    lock (m_Lock)
                    {
                        isFromRun = summary is not null && ReferenceEquals(summary, m_ResultSummary);

                        if (!isFromRun)
                        {
                            // The iterations of a run that the scenario no longer holds are not kept.
                            m_Result = null;
                            m_ResultSummary = null;
                            m_ActivityNames = new Dictionary<int, string>();
                        }
                    }

                    if (isFromRun)
                    {
                        return;
                    }

                    ResultRevision = m_CoreViewModel.CompilationOutputRevision;

                    if (!ReferenceEquals(summary, m_PresentedSummary))
                    {
                        BuildPresentation();
                    }

                    m_UiDispatcher.Defer(() =>
                    {
                        if (!IsRunning)
                        {
                            Progress = 0.0;
                            StatusText = summary is null ? Resource.ProjectPlan.Labels.Label_SimulationNoResult : string.Empty;
                        }
                    });
                });

            // A run belongs to one scenario. When the scenario loads, resets or closes, the run stops.
            m_ScenarioSub = this
                .WhenAnyValue(ssm => ssm.m_CoreViewModel.ProjectScenarioRevision)
                .ObserveOn(RxSchedulers.TaskpoolScheduler)
                .Subscribe(revision =>
                {
                    if (Volatile.Read(ref m_RunCancellation) is not null
                        && Volatile.Read(ref m_RunScenarioRevision) != revision)
                    {
                        CancelSimulation();
                    }
                });
        }

        #endregion

        #region IKillSubscriptions Members

        public void KillSubscriptions()
        {
            m_SubscriptionLifetime.Kill();
            m_BuildPresentationSub?.Dispose();
            m_SettingsSub?.Dispose();
            m_SummarySub?.Dispose();
            m_ScenarioSub?.Dispose();
            CancelSimulation();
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
                m_SimulationChartPlotModel.Dispose();
                m_IsBusy?.Dispose();
                m_HasStaleOutputs?.Dispose();
                m_HasCompilationErrors?.Dispose();
                m_IsModifiedBetaDistribution?.Dispose();
                m_ShowDates?.Dispose();
                m_HasResult?.Dispose();
                m_IsResultStale?.Dispose();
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

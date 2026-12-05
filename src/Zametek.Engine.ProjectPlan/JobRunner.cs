using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using System.Text;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;
using Zametek.ViewModel.ProjectPlan;

namespace Zametek.Engine.ProjectPlan
{
    /// <summary>
    /// Runs plans through the view models, headless: open or import the plan, compile it, build its outputs, and hand
    /// each output to the job's sink. Every job gets a scope of its own - the project, the view models and everything
    /// that depends on them - which is disposed when the job ends, so one job leaves nothing behind for the next.
    /// </summary>
    public class JobRunner
    {
        #region Fields

        // The CSV files of a simulation, each with the output it is, in the order the job produces them.
        private static readonly (SimulationCsvFile File, JobOutput Output)[] s_SimulationCsvOutputs =
        [
            (SimulationCsvFile.Statistics, JobOutput.SimulationStatistics),
            (SimulationCsvFile.Histogram, JobOutput.SimulationHistogram),
            (SimulationCsvFile.Paths, JobOutput.SimulationPaths),
            (SimulationCsvFile.Activities, JobOutput.SimulationActivities),
            (SimulationCsvFile.Iterations, JobOutput.SimulationIterations),
        ];

        private readonly IServiceScopeFactory m_ScopeFactory;

        // The processors, shared by the simulations that the jobs of this runner run at one time.
        private readonly SimulationProcessorShare m_ProcessorShare;

        #endregion

        #region Ctors

        public JobRunner(IServiceScopeFactory scopeFactory)
            : this(scopeFactory, new SimulationProcessorShare())
        {
        }

        // A runner whose jobs share the processors as the given share says. A test uses it to share fewer, or more, than the
        // machine has.
        internal JobRunner(
            IServiceScopeFactory scopeFactory,
            SimulationProcessorShare processorShare)
        {
            ArgumentNullException.ThrowIfNull(scopeFactory);
            ArgumentNullException.ThrowIfNull(processorShare);
            m_ScopeFactory = scopeFactory;
            m_ProcessorShare = processorShare;
        }

        #endregion

        #region Public Members

        /// <summary>
        /// Lists the scenarios of a project file, without processing any of them. A file the engine cannot read is
        /// <see cref="ProjectNotReadableException"/>, and so is a file whose nodes have a problem: two nodes with one id, or
        /// a node that is a parent of itself.
        /// </summary>
        public async Task<IReadOnlyList<ScenarioSummary>> ListScenariosAsync(
            Stream input,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(input);
            cancellationToken.ThrowIfCancellationRequested();

            await using AsyncServiceScope scope = m_ScopeFactory.CreateAsyncScope();
            IProjectFileOpen projectFileOpen = scope.ServiceProvider.GetRequiredService<IProjectFileOpen>();
            ProjectModel projectModel = await OpenProjectAsync(projectFileOpen, input);

            // The list needs the nodes only. A problem of a scenario does not stop it, because the list loads no scenario.
            List<PlanProblem> problems = PlanCheck.FindNodeProblems(projectModel);

            if (problems.Count > 0)
            {
                throw new ProjectNotReadableException(PlanProblemText.BuildHeader(problems.Count), problems);
            }

            return ScenarioSelector.ListScenarios(projectModel);
        }

        /// <summary>
        /// Runs one job. A chart or graph that cannot be produced does not stop it: the error is reported through the
        /// sink, as the desktop reports it in a dialog, the remaining outputs are still produced, and the job completes
        /// with errors. Anything else the job cannot get past, it throws - an input it cannot read
        /// (<see cref="ProjectNotReadableException"/>), a scenario it cannot select
        /// (<see cref="ScenarioSelectionException"/>), a compilation that runs out of time
        /// (<see cref="GraphCompilationTimeoutException"/>), or a project or scenario export the sink cannot store -
        /// and whatever the sink stored before that stays where it is. Cancelling the token stops the job before the
        /// next step it would take, with an <see cref="OperationCanceledException"/>: a step already under way - reading
        /// the plan, compiling it, producing an output - runs to its end first. An output that the cancel came during is
        /// not stored, and a job that is cancelled in its last step stops after it too and gives no result, because its
        /// calendar stopped and gave wrong dates (see DateTimeCalculator.WorkCancellation). The outputs that the sink
        /// stored before the cancel stay where they are. A simulation is the exception: it stops between two chunks of its
        /// iterations, and the job stops with it. The settings of a simulation are the scenario's, and so a request that asks of it what the scenario
        /// cannot give (its outputs without a result, or a run with more iterations than it may have) is found out only
        /// after the plan is in, and it is a <see cref="SimulationException"/>.
        /// </summary>
        public async Task<JobResult> RunAsync(
            JobRequest request,
            IJobSink sink,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(sink);
            cancellationToken.ThrowIfCancellationRequested();

            await using AsyncServiceScope scope = m_ScopeFactory.CreateAsyncScope();
            IServiceProvider services = scope.ServiceProvider;

            // First, so that whatever the job reports reaches this job's sink, and whatever it stamps is stamped
            // with the time it runs at.
            JobDialogService dialogService = services.GetRequiredService<JobDialogService>();
            dialogService.Sink = sink;
            services.GetRequiredService<JobClock>().Now = request.Now;

            // The calendar of the job stops when the job is cancelled or runs out of time. Its work in the load held a job for
            // minutes, past its time limit (see DateTimeCalculator.WorkCancellation).
            if (services.GetRequiredService<IDateTimeCalculator>() is DateTimeCalculator calendar)
            {
                calendar.WorkCancellation = cancellationToken;
            }

            return await RunAsync(request, sink, dialogService, services, m_ProcessorShare, cancellationToken);
        }

        #endregion

        #region Private Members

        // The project in the stream or, when the engine cannot read it, ProjectNotReadableException, in the reader's own
        // words.
        private static async Task<ProjectModel> OpenProjectAsync(
            IProjectFileOpen projectFileOpen,
            Stream input)
        {
            try
            {
                return await projectFileOpen.OpenProjectFileAsync(input);
            }
            catch (Exception ex) when (IsUnreadable(ex))
            {
                throw new ProjectNotReadableException(ex.Message, ex);
            }
        }

        // The workbook's scenario or, when the engine cannot read it, ProjectNotReadableException.
        private static ProjectScenarioImportModel ImportProjectScenario(
            IProjectScenarioFileImport projectFileImport,
            Stream input,
            ProjectScenarioImportFormat importFormat,
            CancellationToken cancellationToken)
        {
            try
            {
                return projectFileImport.ImportProjectScenarioFile(input, importFormat, cancellationToken);
            }
            catch (Exception ex) when (IsUnreadable(ex))
            {
                throw new ProjectNotReadableException(ex.Message, ex);
            }
        }

        // The item of Files that the load loads, when the check before the load finds no problem in the project and in that
        // scenario; else ProjectNotReadableException, with each problem.
        private static int? CheckProject(ProjectModel projectModel)
        {
            List<PlanProblem> problems = PlanCheck.FindProjectProblems(projectModel);
            int? scenarioToLoad = PlanCheck.IndexOfScenarioToLoad(projectModel);

            if (scenarioToLoad is int index)
            {
                problems.AddRange(PlanCheck.FindScenarioProblems(projectModel, index));
            }

            if (problems.Count > 0)
            {
                throw new ProjectNotReadableException(PlanProblemText.BuildHeader(problems.Count), problems);
            }

            return scenarioToLoad;
        }

        // What a compile gives for a plan out of the limits of the compiler (P0080), without the load and the compile.
        private static JobResult LimitsResult(IReadOnlyList<string> violations)
        {
            var error = new GraphCompilationError(GraphCompilationErrorCode.P0080, PlanCheck.BuildLimitsMessage(violations));

            return new JobResult
            {
                Status = JobStatus.CompilationErrors,
                CompilationOutput = OutputManagerViewModel.BuildCompilationErrorsText([error]),
                CompilationErrors = [new JobCompilationError(error.ErrorCode.ToString(), error.ErrorMessage)],
            };
        }

        // Whether an exception from a reader says that the file cannot be read. A job that was cancelled, or that ran out
        // of memory, has not met a file it cannot read.
        private static bool IsUnreadable(Exception ex)
        {
            return ex is not (OperationCanceledException or OutOfMemoryException);
        }

        private static async Task<JobResult> RunAsync(
            JobRequest request,
            IJobSink sink,
            JobDialogService dialogService,
            IServiceProvider services,
            SimulationProcessorShare processorShare,
            CancellationToken cancellationToken)
        {
            // The view models are resolved and never started (see IStartSubscriptions): a job invokes every build
            // step itself, so no reactive pipeline of theirs exists to run alongside it.
            IProjectScenarioManagerViewModel project = services.GetRequiredService<IProjectScenarioManagerViewModel>();
            ICoreViewModel core = services.GetRequiredService<ICoreViewModel>();
            IMetricManagerViewModel metrics = services.GetRequiredService<IMetricManagerViewModel>();
            IOutputManagerViewModel outputs = services.GetRequiredService<IOutputManagerViewModel>();

            ISettingService settingService = services.GetRequiredService<ISettingService>();

            // Applied before anything is loaded, because opening a project compiles
            // the scenario it lands on.
            settingService.CompilationTimeoutMilliseconds = request.CompileTimeoutMilliseconds;

            core.AutoCompile = false;

            // The tracked scenarios of a project file, and the metrics of each that the job compiled before its own.
            IReadOnlyList<ScenarioSummary> trackedScenarios = [];
            Guid loadedScenarioId = Guid.Empty;
            Dictionary<Guid, (JobMetrics? Metrics, IReadOnlyList<JobCompilationError> Errors)> trackedMetrics = [];

            // The ids of the plan that match nothing: the job goes on, and its result gives them.
            IReadOnlyList<PlanProblem> warnings = [];

            // Plan in.
            if (request.ImportFormat is ProjectScenarioImportFormat importFormat)
            {
                // An import lands in the current scenario of the open project.
                // The desktop always has one - every new project starts with a
                // Base scenario - so start the project the same way here.
                // Without it the import would reach the core but not the
                // project, and a saved project would hold no scenario at all.
                project.ResetProject();

                // Read after the reset, which gives the Base scenario a new id.
                IProjectScenarioFileImport projectFileImport = services.GetRequiredService<IProjectScenarioFileImport>();
                Guid projectScenarioId = settingService.ScenarioId;
                string projectScenarioTitle = settingService.ScenarioTitle;
                ProjectScenarioImportModel projectImport = ImportProjectScenario(projectFileImport, request.Input, importFormat, cancellationToken);

                // The check before the load, as for a project file: an import out of the limits of the compiler gets P0080
                // without the load, which takes seconds and gigabytes for a plan of that size.
                if (PlanCheck.FindLimitViolations(projectImport) is { Count: > 0 } importViolations)
                {
                    return LimitsResult(importViolations);
                }

                core.ProcessProjectScenarioImport(projectImport, projectScenarioId, projectScenarioTitle);

                // A calendar that stopped in the load gave wrong dates (see DateTimeCalculator.WorkCancellation).
                cancellationToken.ThrowIfCancellationRequested();
            }
            else
            {
                IProjectFileOpen projectFileOpen = services.GetRequiredService<IProjectFileOpen>();
                ProjectModel projectModel = await OpenProjectAsync(projectFileOpen, request.Input);

                if (request.Scenario is not null)
                {
                    // Re-point the project's current-scenario marker before any
                    // processing: ProcessProject loads whichever scenario Current
                    // names, so this is the entire mechanism of scenario selection.
                    projectModel = projectModel with { Current = ScenarioSelector.ResolveScenarioId(projectModel, request.Scenario) };
                }

                // The check before the load. A plan that the load cannot get past, or that would give what the plan does not
                // say, is refused with each problem. A plan out of the limits of the compiler gets P0080 without the load.
                if (CheckProject(projectModel) is int scenarioToLoad)
                {
                    warnings = PlanCheck.FindScenarioWarnings(projectModel, scenarioToLoad);

                    if (PlanCheck.FindLimitViolations(projectModel.Files[scenarioToLoad].Scenario) is { Count: > 0 } violations)
                    {
                        return LimitsResult(violations) with { Warnings = warnings };
                    }
                }

                project.ProcessProject(projectModel);

                // A calendar that stopped in the load gave wrong dates (see DateTimeCalculator.WorkCancellation).
                cancellationToken.ThrowIfCancellationRequested();

                // The other tracked scenarios, compiled before the job's own, when the request asks or the scenario chart
                // plots them.
                loadedScenarioId = settingService.ScenarioId;
                trackedScenarios = [.. ScenarioSelector.ListScenarios(projectModel).Where(x => x.IsTracked)];

                if (request.CompileTracked || request.ScenarioChart is not null)
                {
                    trackedMetrics = CompileTrackedScenarios(
                        project,
                        core,
                        metrics,
                        projectModel,
                        [.. trackedScenarios.Where(x => x.Id != loadedScenarioId).Select(x => x.Id)],
                        loadedScenarioId,
                        cancellationToken);
                }
            }

            // Base theme.
            {
                core.BaseTheme = request.BaseTheme;
            }

            // Simulation settings. They are the scenario's, and the request can give others in their place. What the request
            // asks of the simulation is checked now, before the plan compiles, so that a request that cannot be done fails
            // at once.
            {
                if (request.SimulationSettings is SimulationSettingsModel simulationSettings)
                {
                    core.SimulationSettings = simulationSettings;
                }

                ValidateSimulation(request, core);
            }

            // Compile.
            {
                cancellationToken.ThrowIfCancellationRequested();

                // We do not need to call ReviseTrackers since this is a one step
                // process (i.e. we are not changing any tracker UI elements).

                core.RunCompile();
                outputs.BuildCompilationOutput();

                if (core.HasCompilationErrors)
                {
                    // The errors come from the calendar too (P0080 for a run of days off), and a calendar that stopped in the
                    // compile gave wrong ones (see DateTimeCalculator.WorkCancellation).
                    cancellationToken.ThrowIfCancellationRequested();

                    return new JobResult
                    {
                        Status = JobStatus.CompilationErrors,
                        CompilationOutput = outputs.CompilationOutput,
                        CompilationErrors = [.. core.GraphCompilation.CompilationErrors.Select(x => new JobCompilationError(x.ErrorCode.ToString(), x.ErrorMessage))],
                        Warnings = warnings,
                    };
                }

                // Mirrors the order of CoreViewModel.RunBuildCascade, which is what
                // builds these outputs in the desktop app after each compile.
                core.BuildArrowGraph();
                core.BuildVertexGraph();
                core.BuildResourceSeriesSet();
                core.BuildTrackingSeriesSet();
                core.BuildNetworkMetrics();
                core.BuildRiskMetrics();
                core.BuildFinancialMetrics();
            }

            // Simulation. A run goes before the project and the scenario are written, so that they hold its result, and before
            // the other outputs. The outputs of the simulation come last, and the statistics of a result that the scenario
            // held are there without a run.
            ISimulationChartManagerViewModel? simulation = null;
            bool simulationRan = false;
            bool hasSimulationResult = false;

            if (request.RunSimulation)
            {
                cancellationToken.ThrowIfCancellationRequested();

                simulation = services.GetRequiredService<ISimulationChartManagerViewModel>();
                SimulationSummaryModel? earlier = core.SimulationSummary;

                // The threads of the run: those the request limits it to, or else its share of the processors with the other
                // simulations that run now. The result is the same for any number of them.
                using SimulationProcessorShare.Lease share = processorShare.Begin();
                simulation.MaxDegreeOfParallelism = request.MaximumSimulationThreads ?? share.Threads;

                int iterations = core.SimulationSettings.Iterations;
                IProgress<int>? progress = request.Progress is IProgress<JobProgress> observer
                    ? new IterationProgress(done => observer.Report(new JobProgress(done, iterations)))
                    : null;

                await simulation.RunSimulationWithSavedSeedAsync(cancellationToken, progress);

                // A run that was cancelled has no result, and the job stops with it. A run that failed has told the dialog
                // service why, and the result that the scenario had before it is not the result of this job.
                cancellationToken.ThrowIfCancellationRequested();

                simulationRan = true;
                hasSimulationResult = core.SimulationSummary is not null
                    && !ReferenceEquals(core.SimulationSummary, earlier);
            }
            else if (core.SimulationSummary is not null)
            {
                simulation = services.GetRequiredService<ISimulationChartManagerViewModel>();
                simulation.BuildPresentation();
                hasSimulationResult = true;
            }

            // Project and scenario out. Either one failing stops the job.
            {
                if (request.SaveProject)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    IProjectFileSave projectFileSave = services.GetRequiredService<IProjectFileSave>();
                    ProjectModel projectModel = project.BuildProject();
                    await sink.WriteOutputAsync(
                        JobOutput.Project,
                        ThrowIfCancelledAfter(stream => projectFileSave.SaveProjectFileAsync(projectModel, stream), cancellationToken));
                }
                if (request.ExportFormat is ProjectScenarioExportFormat exportFormat)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    IProjectScenarioFileExport projectFileExport = services.GetRequiredService<IProjectScenarioFileExport>();
                    ProjectScenarioModel projectScenarioModel = core.BuildProjectScenario();
                    await sink.WriteOutputAsync(
                        JobOutput.ScenarioExport,
                        ThrowIfCancelledAfter(
                            stream =>
                            {
                                projectFileExport.ExportProjectScenarioFile(
                                    projectScenarioModel,
                                    core.ResourceSeriesSet,
                                    core.TrackingSeriesSet,
                                    core.DisplaySettingsViewModel.ShowDates,
                                    stream,
                                    exportFormat);
                                return Task.CompletedTask;
                            },
                            cancellationToken));
                }
            }

            // Chart and graph exports. Each manager view model is resolved only
            // when its export was requested - construction is not free, and a
            // typical run wants at most one or two of them.

            // Gantt chart export.
            if (request.GanttChart is ChartOutputRequest ganttChart)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IGanttChartManagerViewModel gantt = services.GetRequiredService<IGanttChartManagerViewModel>();

                await WriteChartAsync(
                    dialogService,
                    sink,
                    JobOutput.GanttChart,
                    ganttChart,
                    gantt.BuildGanttChartPlotModel,
                    gantt.WriteGanttChartImageAsync,
                    cancellationToken);
            }

            // Arrow graph export.
            if (request.ArrowGraph is GraphOutputRequest arrowGraph)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IArrowGraphManagerViewModel arrow = services.GetRequiredService<IArrowGraphManagerViewModel>();

                await WriteGraphAsync(
                    dialogService,
                    sink,
                    JobOutput.ArrowGraph,
                    arrowGraph,
                    arrow.WriteFixedLayoutArrowGraphImageAsync,
                    cancellationToken);
            }

            // Vertex graph export.
            if (request.VertexGraph is GraphOutputRequest vertexGraph)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IVertexGraphManagerViewModel vertex = services.GetRequiredService<IVertexGraphManagerViewModel>();

                await WriteGraphAsync(
                    dialogService,
                    sink,
                    JobOutput.VertexGraph,
                    vertexGraph,
                    vertex.WriteFixedLayoutVertexGraphImageAsync,
                    cancellationToken);
            }

            // Resource chart export.
            if (request.ResourceChart is ChartOutputRequest resourceChart)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IResourceChartManagerViewModel resources = services.GetRequiredService<IResourceChartManagerViewModel>();

                await WriteChartAsync(
                    dialogService,
                    sink,
                    JobOutput.ResourceChart,
                    resourceChart,
                    resources.BuildResourceChartPlotModel,
                    resources.WriteResourceChartImageAsync,
                    cancellationToken);
            }

            // EV chart export.
            if (request.EarnedValueChart is ChartOutputRequest earnedValueChart)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IEarnedValueChartManagerViewModel ev = services.GetRequiredService<IEarnedValueChartManagerViewModel>();

                await WriteChartAsync(
                    dialogService,
                    sink,
                    JobOutput.EarnedValueChart,
                    earnedValueChart,
                    ev.BuildEarnedValueChartPlotModel,
                    ev.WriteEarnedValueChartImageAsync,
                    cancellationToken);
            }

            // The data of the scenario chart, when the job compiled the tracked scenarios: the chart plots it, and the result
            // gives it.
            ScenarioChartDataModel? scenarioChartData = null;
            IScenarioChartManagerViewModel? scenarios = null;

            if (request.CompileTracked || request.ScenarioChart is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();

                scenarios = services.GetRequiredService<IScenarioChartManagerViewModel>();

                // The tracked-metrics set the chart plots is normally assembled by
                // a reactive pipeline that a job never starts, so build it
                // explicitly first.
                project.BuildTrackedMetrics();
                scenarioChartData = scenarios.BuildScenarioChartData();
            }

            // Scenario chart export, and its data as two CSV files: the points and the fits.
            if (request.ScenarioChart is ChartOutputRequest scenarioChart
                && scenarios is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();

                await WriteChartAsync(
                    dialogService,
                    sink,
                    JobOutput.ScenarioChart,
                    scenarioChart,
                    scenarios.BuildScenarioChartPlotModel,
                    scenarios.WriteScenarioChartImageAsync,
                    cancellationToken);
                await WriteCsvAsync(
                    dialogService,
                    sink,
                    JobOutput.ScenarioChartPoints,
                    writer => ScenarioChartCsvWriter.WritePoints(writer, scenarioChartData),
                    cancellationToken);
                await WriteCsvAsync(
                    dialogService,
                    sink,
                    JobOutput.ScenarioChartFits,
                    writer => ScenarioChartCsvWriter.WriteFits(writer, scenarioChartData),
                    cancellationToken);
            }

            // The data of the compiled scenario as CSV files: the table of the critical path method, the series of the
            // resources, and the series of the earned value.
            if (request.DataFiles)
            {
                ProjectScenarioModel projectScenario = core.BuildProjectScenario();

                await WriteCsvAsync(
                    dialogService,
                    sink,
                    JobOutput.Schedule,
                    writer => ScheduleCsvWriter.WriteSchedule(writer, projectScenario.DependentActivities),
                    cancellationToken);
                await WriteCsvAsync(
                    dialogService,
                    sink,
                    JobOutput.ResourceSeries,
                    writer => ScheduleCsvWriter.WriteResourceSeries(writer, core.ResourceSeriesSet),
                    cancellationToken);
                await WriteCsvAsync(
                    dialogService,
                    sink,
                    JobOutput.EarnedValueSeries,
                    writer => ScheduleCsvWriter.WriteEarnedValueSeries(writer, core.TrackingSeriesSet),
                    cancellationToken);
            }

            // The chart and the CSV files of the simulation, and its statistics. A result that a run of the job made is the one they
            // come from, or else the one that the scenario held. A project file does not hold the iterations of a run, and so a
            // job that did not run the simulation has no file of them.
            JobSimulationMetrics? simulationMetrics = null;

            if (simulation is not null
                && hasSimulationResult)
            {
                simulationMetrics = JobSimulationMetrics.From(simulation);

                if (request.SimulationChart is ChartOutputRequest simulationChart)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    await WriteChartAsync(
                        dialogService,
                        sink,
                        JobOutput.SimulationChart,
                        simulationChart,
                        simulation.BuildSimulationChartPlotModel,
                        simulation.WriteSimulationChartImageAsync,
                        cancellationToken);
                }

                foreach ((SimulationCsvFile file, JobOutput output) in s_SimulationCsvOutputs)
                {
                    if (request.SimulationCsvFiles.HasFlag(file)
                        && (simulationRan || file != SimulationCsvFile.Iterations))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        await WriteReportedOutputAsync(
                            dialogService,
                            sink,
                            output,
                            stream => simulation.WriteSimulationCsvAsync(stream, file),
                            cancellationToken);
                    }
                }

                if (request.SimulationWorkbook)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    await WriteReportedOutputAsync(
                        dialogService,
                        sink,
                        JobOutput.SimulationWorkbook,
                        stream => simulation.WriteSimulationWorkbookAsync(stream),
                        cancellationToken);
                }
            }

            // A chart or graph export that fails does not throw: WriteReportedOutputAsync
            // reports the failure through the dialog service, as the desktop does. The
            // remaining outputs have still been produced, but the job as a whole has failed.
            JobMetrics jobMetrics = JobMetrics.From(metrics);

            // No step comes after the last one to stop before, and a calendar that stopped in it gave wrong dates to its output
            // and to the metrics (see DateTimeCalculator.WorkCancellation).
            cancellationToken.ThrowIfCancellationRequested();

            return new JobResult
            {
                Status = dialogService.HasShownErrors ? JobStatus.CompletedWithErrors : JobStatus.Succeeded,
                Metrics = jobMetrics,
                Simulation = simulationMetrics,
                TrackedScenarios = request.CompileTracked
                    ? [
                        .. trackedScenarios.Select(x => x.Id == loadedScenarioId
                            ? new JobTrackedScenario(x.Path, x.Id, true, jobMetrics)
                            : trackedMetrics.TryGetValue(x.Id, out (JobMetrics? Metrics, IReadOnlyList<JobCompilationError> Errors) tracked)
                                ? new JobTrackedScenario(x.Path, x.Id, false, tracked.Metrics) { Errors = tracked.Errors }
                                : new JobTrackedScenario(x.Path, x.Id, false, null)),
                    ]
                    : null,
                ScenarioChart = scenarioChartData,
                Warnings = warnings,
            };
        }

        // Compiles each of the other tracked scenarios of the project, one at a time, and keeps its new metrics in the project:
        // the job loads the scenario as the desktop does when a person opens it, compiles it, and builds its metrics, as it
        // does for its own scenario. A scenario that does not compile gets the empty metrics of a plan that does not compile,
        // as in the desktop, and the chart of the scenarios plots each value that it does not have as 0. A scenario that the
        // file has no data for is not loaded: a project
        // loads another scenario in its place. The job then loads its own scenario again, from the project that holds the new
        // metrics. Returns the metrics of each scenario that it compiled, or null for one that did not compile.
        private static Dictionary<Guid, (JobMetrics? Metrics, IReadOnlyList<JobCompilationError> Errors)> CompileTrackedScenarios(
            IProjectScenarioManagerViewModel project,
            ICoreViewModel core,
            IMetricManagerViewModel metrics,
            ProjectModel projectModel,
            IReadOnlyList<Guid> scenarioIds,
            Guid loadedScenarioId,
            CancellationToken cancellationToken)
        {
            var compiled = new Dictionary<Guid, (JobMetrics? Metrics, IReadOnlyList<JobCompilationError> Errors)>();
            List<Guid> withData = [.. scenarioIds.Where(x => projectModel.Files.Any(file => file.NodeId == x))];

            if (withData.Count == 0)
            {
                return compiled;
            }

            foreach (Guid scenarioId in withData)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // A tracked scenario that the check before the load refuses, or that is out of the limits of the compiler, does
                // not compile, and the job does not load it: the load cannot get past some of them.
                int index = projectModel.Files.FindLastIndex(x => x?.NodeId == scenarioId);
                List<PlanProblem> problems = PlanCheck.FindScenarioProblems(projectModel, index);

                if (problems.Count > 0)
                {
                    compiled[scenarioId] = (null, [.. problems.Select(x => new JobCompilationError(x.Code, $@"{x.Pointer}: {x.Detail}"))]);
                    continue;
                }

                List<string> violations = PlanCheck.FindLimitViolations(projectModel.Files[index].Scenario);

                if (violations.Count > 0)
                {
                    compiled[scenarioId] = (null, [new JobCompilationError(GraphCompilationErrorCode.P0080.ToString(), PlanCheck.BuildLimitsMessage(violations))]);
                    continue;
                }

                project.ProcessProject(projectModel with { Current = scenarioId });

                // A load keeps the metrics that the file holds (see CoreViewModel.ProcessProjectScenario), and so the job
                // compiles again and builds them, as for its own scenario.
                try
                {
                    core.RunCompile();
                }
                catch (GraphCompilationTimeoutException ex)
                {
                    // A tracked scenario that passes the limit of a compile does not compile, as one with errors does not, and
                    // the job goes on (COMMAND-LINE.md, exit codes). Before, the exception left the loop and ended the job with
                    // exit code 4, with no outputs and no name of the scenario (from the review of src, test and pkg). The
                    // compile published nothing, and so the project gets the empty metrics of a plan that does not compile
                    // for the scenario: the chart of the scenarios then has no stale point for it.
                    compiled[scenarioId] = (null, [new JobCompilationError(JobCompilationError.CompilationTimedOutCode, ex.Message)]);
                    projectModel = projectModel with
                    {
                        Files = [.. projectModel.Files.Select((file, i) => i == index
                            ? file with { Scenario = file.Scenario with { Metrics = new(), ResourceMetrics = [] } }
                            : file)],
                    };
                    continue;
                }

                core.BuildResourceSeriesSet();
                core.BuildNetworkMetrics();
                core.BuildRiskMetrics();
                core.BuildFinancialMetrics();

                compiled[scenarioId] = core.HasCompilationErrors
                    ? (null, [.. core.GraphCompilation.CompilationErrors.Select(x => new JobCompilationError(x.ErrorCode.ToString(), x.ErrorMessage))])
                    : (JobMetrics.From(metrics), []);
                projectModel = project.BuildProject();
            }

            cancellationToken.ThrowIfCancellationRequested();
            project.ProcessProject(projectModel with { Current = loadedScenarioId });

            return compiled;
        }

        // What the request asks of the simulation, checked against the scenario that the job has loaded. A run needs settings that
        // a run can use, and no more iterations than the request allows. The outputs of a simulation need a result: the run of
        // the job, or one that the scenario holds.
        private static void ValidateSimulation(
            JobRequest request,
            ICoreViewModel core)
        {
            if (request.RunSimulation)
            {
                SimulationSettingsModel settings = core.SimulationSettings;

                if (settings.Iterations < 1
                    || settings.Iterations > GraphLimits.MaximumSimulationIterations)
                {
                    throw new SimulationException(
                        string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_SimulationIterationsOutOfRange, GraphLimits.MaximumSimulationIterations),
                        SimulationFailure.InvalidSettings);
                }

                if (settings.Distribution == DurationDistribution.ModifiedBetaPert
                    && (double.IsNaN(settings.ModifiedBetaShape) || double.IsInfinity(settings.ModifiedBetaShape) || settings.ModifiedBetaShape <= 0.0))
                {
                    throw new SimulationException(Resource.ProjectPlan.Messages.Message_SimulationShapeOutOfRange, SimulationFailure.InvalidSettings);
                }

                if (request.MaximumSimulationThreads is int threads
                    && (threads < -1 || threads == 0))
                {
                    throw new SimulationException(Resource.ProjectPlan.Messages.Message_SimulationThreadsOutOfRange, SimulationFailure.InvalidSettings);
                }

                if (request.MaximumSimulationIterations is int maximum
                    && settings.Iterations > maximum)
                {
                    throw new SimulationException(
                        string.Format(CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_SimulationIterationsAboveLimit, settings.Iterations, maximum),
                        SimulationFailure.IterationsAboveLimit);
                }

                return;
            }

            if ((request.SimulationChart is not null || request.SimulationCsvFiles != SimulationCsvFile.None || request.SimulationWorkbook)
                && core.SimulationSummary is null)
            {
                throw new SimulationException(Resource.ProjectPlan.Messages.Message_SimulationOutputsNeedAResult, SimulationFailure.NoResult);
            }
        }

        // The iterations that have run, as a callback: Progress<T> would post them to the context that made it.
        private sealed class IterationProgress
            : IProgress<int>
        {
            private readonly Action<int> m_Callback;

            public IterationProgress(Action<int> callback)
            {
                m_Callback = callback;
            }

            public void Report(int value) => m_Callback(value);
        }

        private static async Task WriteChartAsync(
            IDialogService dialogService,
            IJobSink sink,
            JobOutput output,
            ChartOutputRequest chart,
            Action buildPlotModel,
            Func<Stream, ChartImageFormat, int, int, Task> writePlotImageAsync,
            CancellationToken cancellationToken)
        {
            buildPlotModel();

            await WriteReportedOutputAsync(
                dialogService,
                sink,
                output,
                stream => writePlotImageAsync(stream, chart.Format, chart.Width, chart.Height),
                cancellationToken);
        }

        // A CSV file, in UTF-8 with a byte order mark, as the CSV files of the simulation are written.
        private static async Task WriteCsvAsync(
            IDialogService dialogService,
            IJobSink sink,
            JobOutput output,
            Action<TextWriter> write,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await WriteReportedOutputAsync(
                dialogService,
                sink,
                output,
                stream =>
                {
                    using var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true);
                    write(writer);
                    return Task.CompletedTask;
                },
                cancellationToken);
        }

        private static async Task WriteGraphAsync(
            IDialogService dialogService,
            IJobSink sink,
            JobOutput output,
            GraphOutputRequest graph,
            Func<Stream, GraphExportFormat, Task> writeGraphImageAsync,
            CancellationToken cancellationToken)
        {
            await WriteReportedOutputAsync(
                dialogService,
                sink,
                output,
                stream => writeGraphImageAsync(stream, graph.Format),
                cancellationToken);
        }

        // A chart or graph export that fails is reported rather than thrown, as the desktop reports it in a dialog and
        // carries on, so that the remaining exports still run and the metrics are still taken. The job then completes
        // with errors. A job being cancelled is not an export failing: if the write or the sink gives up on an output
        // because the job was cancelled, the job stops.
        private static async Task WriteReportedOutputAsync(
            IDialogService dialogService,
            IJobSink sink,
            JobOutput output,
            Func<Stream, Task> write,
            CancellationToken cancellationToken)
        {
            try
            {
                await sink.WriteOutputAsync(output, ThrowIfCancelledAfter(write, cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                await dialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        // Each write that the job gives to a sink. It renders the output, and then it throws an OperationCanceledException
        // if the job was cancelled: a calendar that the cancel stopped gave wrong dates to what the render made (see
        // DateTimeCalculator.WorkCancellation), and a sink stores nothing of a write that throws (IJobSink). The check is
        // after the render and not before it, because the cancel that it is for comes while the render runs. An output
        // that was rendered before the cancel is stored, and the job stops at its next check.
        private static Func<Stream, Task> ThrowIfCancelledAfter(
            Func<Stream, Task> write,
            CancellationToken cancellationToken)
        {
            return async stream =>
            {
                await write(stream);
                cancellationToken.ThrowIfCancellationRequested();
            };
        }

        #endregion
    }
}

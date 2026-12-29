using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shouldly;
using System.IO.Compression;
using System.Text;
using Xunit;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;
using Zametek.ViewModel.ProjectPlan;
using Zametek.ViewModel.ProjectPlan.Tests;

namespace Zametek.Engine.ProjectPlan.Tests
{
    /// <summary>
    /// Runs whole jobs from bytes in to bytes out: what each request produces,
    /// in what order, how a job ends when an output fails or the plan does not
    /// compile, and that each job leaves nothing behind for the next.
    /// </summary>
    public class JobRunnerTests
    {
        // A fixed clock, so that two runs of the same job save the same project and
        // export the same workbook: saving stamps the scenario's ModifiedOn, and
        // exporting stamps the workbook.
        private static readonly DateTimeOffset s_Now = new(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);

        private static readonly Guid s_AlphaId = Guid.Parse(@"8f4d2f43-4c1b-4f16-9df8-40e1a2b3c4d5");
        private static readonly Guid s_BetaId = Guid.Parse(@"17c3e2d9-95a4-4b47-b7ff-51f0a1b2c3d4");

        public JobRunnerTests()
        {
            ProjectPlanEngine.Initialize();
        }

        private static string AssetPath(string filename)
        {
            return Path.Combine(AppContext.BaseDirectory, @"Assets", filename);
        }

        private static ServiceProvider BuildServices(Action<IServiceCollection>? configure = null)
        {
            IServiceCollection services = new ServiceCollection()
                .AddProjectPlanEngine()
                .AddSingleton<TimeProvider>(new FixedTimeProvider(s_Now));
            configure?.Invoke(services);
            return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        }

        private static async Task<(JobResult Result, MemoryJobSink Sink)> RunAsync(
            JobRunner runner,
            string asset,
            Func<Stream, JobRequest> buildRequest,
            MemoryJobSink? sink = null,
            CancellationToken cancellationToken = default)
        {
            sink ??= new MemoryJobSink();
            await using FileStream input = File.OpenRead(AssetPath(asset));
            JobResult result = await runner.RunAsync(buildRequest(input), sink, cancellationToken);
            return (result, sink);
        }

        public static TheoryData<JobOutput> EveryOutputKind
        {
            get
            {
                var data = new TheoryData<JobOutput>();
                foreach (JobOutput output in Enum.GetValues<JobOutput>())
                {
                    data.Add(output);
                }
                return data;
            }
        }

        // Keeps each time as it was written, offset and all, rather than turning it into a local DateTime.
        private static JObject ParseProject(byte[] project)
        {
            using var reader = new JsonTextReader(new StringReader(Encoding.UTF8.GetString(project)))
            {
                DateParseHandling = DateParseHandling.DateTimeOffset,
            };
            return JObject.Load(reader);
        }

        private static JobRequest EveryOutput(Stream input)
        {
            return new JobRequest
            {
                Input = input,
                SaveProject = true,
                ExportFormat = ProjectScenarioExportFormat.Xlsx,
                GanttChart = new ChartOutputRequest(ChartImageFormat.Svg, 800, 600),
                ArrowGraph = new GraphOutputRequest(GraphExportFormat.Svg),
                VertexGraph = new GraphOutputRequest(GraphExportFormat.GraphML),
                ResourceChart = new ChartOutputRequest(ChartImageFormat.Png, 800, 600),
                EarnedValueChart = new ChartOutputRequest(ChartImageFormat.Svg, 800, 600),
                ScenarioChart = new ChartOutputRequest(ChartImageFormat.Svg, 800, 600),
                DataFiles = true,
                RunSimulation = true,
                SimulationSettings = new SimulationSettingsModel { Iterations = 200, Seed = 7, TargetFinishTime = 5 },
                SimulationChart = new ChartOutputRequest(ChartImageFormat.Svg, 800, 600),
                SimulationCsvFiles = SimulationCsvFile.All,
                SimulationWorkbook = true,
            };
        }

        [Fact]
        public async Task RunAsync_Given_TheDataFiles_Then_ProducesTheScheduleTheResourcesAndTheEarnedValueAsCsv()
        {
            await using ServiceProvider services = BuildServices();

            (JobResult result, MemoryJobSink sink) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"estimated.zpp",
                input => new JobRequest { Input = input, DataFiles = true });

            result.Status.ShouldBe(JobStatus.Succeeded);
            sink.Outputs.Select(x => x.Output).ShouldBe([JobOutput.Schedule, JobOutput.ResourceSeries, JobOutput.EarnedValueSeries]);

            // Each is UTF-8 with a byte order mark, as the CSV files of the simulation are.
            foreach ((_, byte[] content) in sink.Outputs)
            {
                content.Take(3).ShouldBe([(byte)0xEF, (byte)0xBB, (byte)0xBF]);
            }

            static string[][] Rows(byte[] file) =>
                [.. Encoding.UTF8.GetString(file, 3, file.Length - 3).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(','))];

            // A row for each activity, and the total slack of each is its latest start minus its earliest start. The project
            // finishes when the last activity does.
            string[][] schedule = Rows(sink[JobOutput.Schedule]);
            schedule[0][..9].ShouldBe([@"Id", @"Name", @"Duration", @"EarliestStartTime", @"EarliestFinishTime", @"LatestStartTime", @"LatestFinishTime", @"TotalSlack", @"FreeSlack"]);
            schedule.Length.ShouldBeGreaterThan(2);
            foreach (string[] row in schedule.Skip(1))
            {
                (int.Parse(row[5], System.Globalization.CultureInfo.InvariantCulture) - int.Parse(row[3], System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(int.Parse(row[7], System.Globalization.CultureInfo.InvariantCulture), row[1]);
            }
            schedule.Skip(1).Max(x => int.Parse(x[4], System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(result.Metrics.ShouldNotBeNull().NetworkDuration.ShouldNotBeNull());

            // A row for each day and resource, and on each day the number of resources that are allocated is at most the peak headcount.
            string[][] resources = Rows(sink[JobOutput.ResourceSeries]);
            resources[0].ShouldBe([@"Time", @"ResourceId", @"Resource", @"Allocated", @"Activity", @"Effort", @"Cost"]);
            resources.Skip(1).GroupBy(x => x[0]).Max(x => x.Count(y => y[3] == @"true")).ShouldBe(result.Metrics.PeakHeadcount.ShouldNotBeNull());

            string[][] earnedValue = Rows(sink[JobOutput.EarnedValueSeries]);
            earnedValue[0].ShouldBe([@"Series", @"Time", @"ActivityId", @"ActivityName", @"Value", @"ValuePercentage"]);
            earnedValue.Skip(1).ShouldContain(x => x[0] == @"Plan");
        }

        [Fact]
        public async Task RunAsync_Given_ProjectFile_Then_SucceedsWithTheCurrentScenariosMetrics()
        {
            await using ServiceProvider services = BuildServices();

            (JobResult result, MemoryJobSink sink) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"two-scenarios.zpp",
                input => new JobRequest { Input = input });

            result.Status.ShouldBe(JobStatus.Succeeded);
            result.CompilationOutput.ShouldBeEmpty();
            result.CompilationErrors.ShouldBeEmpty();
            result.Metrics.ShouldNotBeNull().NetworkDuration.ShouldBe(5);
            sink.Outputs.ShouldBeEmpty();
            sink.Messages.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_ProjectFile_Then_TheFinishIsGivenAsDaysAndAsADate()
        {
            // Five days from the plan's start, 1 January 2024, in a calendar that works every day. The plan shows its
            // finish as days; the metrics give both, whichever the plan shows.
            await using ServiceProvider services = BuildServices();

            (JobResult result, _) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"two-scenarios.zpp",
                input => new JobRequest { Input = input });

            JobMetrics metrics = result.Metrics.ShouldNotBeNull();
            metrics.ProjectFinish.ShouldBe(@"5");
            metrics.ProjectStartDate.ShouldBe(new DateOnly(2024, 1, 1));
            metrics.ProjectFinishDays.ShouldBe(5);
            metrics.ProjectFinishDate.ShouldBe(new DateOnly(2024, 1, 6));
        }

        [Fact]
        public async Task RunAsync_Given_APlanOverTheLimitsOfTheCompiler_Then_P0080WithoutTheLoad()
        {
            // 2001 activities, which the compiler refuses (P0080). The load of such a plan took seconds before the compile
            // refused it: the check counts them first, and the job gives what the compile gives.
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"two-scenarios.zpp")));
            plan[@"Files"]![0]![@"Scenario"]![@"DependentActivities"] = new JArray(
                Enumerable.Range(1, GraphLimits.MaximumActivityCount + 1).Select(x => new JObject { [@"Activity"] = new JObject { [@"Id"] = x, [@"Duration"] = 1 } }));
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input }, new MemoryJobSink());

            result.Status.ShouldBe(JobStatus.CompilationErrors);
            JobCompilationError error = result.CompilationErrors.ShouldHaveSingleItem();
            error.Code.ShouldBe(@"P0080");
            error.Message.ShouldContain(@"The number of activities is 2001, which exceeds the maximum supported count of 2000");
            result.CompilationOutput.ShouldContain($@">{Resource.ProjectPlan.Messages.Message_Error}: P0080");
            result.Metrics.ShouldBeNull();
        }

        // A small plan with one of these took all the memory of the computer, or more than a minute, or failed the load.
        [Theory]
        [InlineData(@"Duration")]
        [InlineData(@"MinimumEarliestStartTime")]
        [InlineData(@"MaximumLatestFinishTime")]
        [InlineData(@"MinimumFreeSlack")]
        public async Task RunAsync_Given_ATimeOfTheLargestWholeNumber_Then_P0080(string member)
        {
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"two-scenarios.zpp")));
            var activity = new JObject { [@"Id"] = 1, [@"Duration"] = 1 };
            activity[member] = int.MaxValue;
            plan[@"Files"]![0]![@"Scenario"]![@"DependentActivities"] = new JArray(new JObject { [@"Activity"] = activity });
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input }, new MemoryJobSink());

            result.Status.ShouldBe(JobStatus.CompilationErrors);
            result.CompilationErrors.ShouldHaveSingleItem().Code.ShouldBe(@"P0080");
        }

        // The compiler knows the expected duration only, and thus this plan compiled. The simulation then took the activity as
        // certain, with no message.
        [Fact]
        public async Task RunAsync_Given_AnEstimateAboveTheLimitAndASimulation_Then_P0080AndNoSimulation()
        {
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"estimated.zpp")));
            JToken activity = plan[@"Files"]![0]![@"Scenario"]![@"DependentActivities"]![0]![@"Activity"]!;
            activity[@"Id"]!.Value<int>().ShouldBe(1, @"precondition: the first activity");
            activity[@"PessimisticDuration"] = 150_000;
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(
                new JobRequest { Input = input, RunSimulation = true, SimulationSettings = new SimulationSettingsModel { Iterations = 200, Seed = 7 } },
                new MemoryJobSink());

            result.Status.ShouldBe(JobStatus.CompilationErrors);
            JobCompilationError error = result.CompilationErrors.ShouldHaveSingleItem();
            error.Code.ShouldBe(@"P0080");
            error.Message.ShouldContain(@"Activity 1 -> PessimisticDuration is 150000, which is outside the supported range of 0 to 100000");
            result.Simulation.ShouldBeNull();
        }

        // The import of 10,000 activities took 9.6 s and 14.8 GB of allocations before the compile refused it. The check
        // counts first. The item that is not there shows that the job does not load the import: the load fails on it.
        [Fact]
        public async Task RunAsync_Given_AnImportOverTheLimitsOfTheCompiler_Then_P0080WithoutTheLoad()
        {
            var import = new ProjectScenarioImportModel
            {
                DependentActivities =
                [
                    .. Enumerable.Range(1, GraphLimits.MaximumActivityCount).Select(x => new DependentActivityModel { Activity = new ActivityModel { Id = x, Duration = 1 } }),
                    null!,
                ],
            };
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IProjectScenarioFileImport>(_ => new FixedProjectScenarioFileImport(import)));

            (JobResult result, _) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"two-scenarios.zpp",
                input => new JobRequest { Input = input, ImportFormat = ProjectScenarioImportFormat.Xlsx });

            result.Status.ShouldBe(JobStatus.CompilationErrors);
            JobCompilationError error = result.CompilationErrors.ShouldHaveSingleItem();
            error.Code.ShouldBe(@"P0080");
            error.Message.ShouldContain(@"The number of activities is 2001, which exceeds the maximum supported count of 2000");
            result.CompilationOutput.ShouldContain($@">{Resource.ProjectPlan.Messages.Message_Error}: P0080");
            result.Metrics.ShouldBeNull();
        }

        // An import within the limits is loaded and compiled, as before.
        [Fact]
        public async Task RunAsync_Given_AnImportAtTheLimitsOfTheCompiler_Then_ItCompiles()
        {
            var import = new ProjectScenarioImportModel
            {
                ProjectStart = s_Now,
                Today = s_Now,
                DependentActivities = [.. Enumerable.Range(1, 50).Select(x => new DependentActivityModel { Activity = new ActivityModel { Id = x, Duration = 1 } })],
                WorkStreams = [.. Enumerable.Range(1, GraphLimits.MaximumWorkStreamCount).Select(x => new WorkStreamModel { Id = x, Name = $@"Stream {x}" })],
            };
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IProjectScenarioFileImport>(_ => new FixedProjectScenarioFileImport(import)));

            (JobResult result, _) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"two-scenarios.zpp",
                input => new JobRequest { Input = input, ImportFormat = ProjectScenarioImportFormat.Xlsx });

            result.Status.ShouldBe(JobStatus.Succeeded);
            result.Metrics.ShouldNotBeNull();
        }

        [Fact]
        public async Task RunAsync_Given_APlanThatTheCheckBeforeTheLoadRefuses_Then_ProjectNotReadableWithEachProblem()
        {
            // The load of this plan failed with an exception (B8 of the stress test of 0.11.0-beta.1).
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"two-scenarios.zpp")));
            plan[@"Files"]![0]![@"Scenario"]![@"DisplaySettings"]![@"NonWorkingDayMode"] = 7;
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(
                () => services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input }, new MemoryJobSink()));

            ex.PlanProblems.ShouldNotBeNull().Select(x => (x.Pointer, x.Code))
                .ShouldBe([(@"/Files/0/Scenario/DisplaySettings/NonWorkingDayMode", @"notAllowed")]);
            ex.ImportProblems.ShouldBeNull();
        }

        [Fact]
        public async Task RunAsync_Given_ATrackedNodeThatIsItsOwnParent_Then_ProjectNotReadableAndNoWaitForEver()
        {
            // The path of a tracked node went from parent to parent with no end, under the lock of the scenario manager (from
            // the review of src, test and pkg).
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"two-scenarios.zpp")));
            plan[@"Nodes"]![0]![@"ParentId"] = s_AlphaId.ToString();
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            Task<JobResult> run = services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input, CompileTracked = true }, new MemoryJobSink());
            (await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(60)))).ShouldBe(run, @"the job did not end");

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(() => run);
            ex.PlanProblems.ShouldNotBeNull().Select(x => (x.Pointer, x.Code)).ShouldBe([(@"/Nodes/0/ParentId", @"notAllowed")]);
        }

        [Fact]
        public async Task ListScenariosAsync_Given_TwoNodesWithOneId_Then_ProjectNotReadableAtTheSecond()
        {
            // The list made a dictionary of the nodes by id, and it threw ArgumentException: the server answered 500, and zpp
            // gave exit code 1 with the text of .NET (from the review of src, test and pkg).
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"two-scenarios.zpp")));
            plan[@"Nodes"]![1]![@"Id"] = s_AlphaId.ToString();
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(
                () => services.GetRequiredService<JobRunner>().ListScenariosAsync(input));

            ex.PlanProblems.ShouldNotBeNull().Select(x => (x.Pointer, x.Code)).ShouldBe([(@"/Nodes/1/Id", @"duplicateId")]);
        }

        [Fact]
        public async Task ListScenariosAsync_Given_AProblemOfAScenarioOnly_Then_ListsTheScenarios()
        {
            // The list loads no scenario, and so only a problem of the nodes stops it.
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"two-scenarios.zpp")));
            plan[@"Files"]![0]![@"Scenario"]![@"DisplaySettings"]![@"NonWorkingDayMode"] = 7;
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            IReadOnlyList<ScenarioSummary> scenarios = await services.GetRequiredService<JobRunner>().ListScenariosAsync(input);

            scenarios.Select(x => x.Id).ShouldBe([s_AlphaId, s_BetaId]);
        }

        [Fact]
        public async Task RunAsync_Given_ATrackedScenarioThatTheCheckRefuses_Then_ItHasNoMetricsAndTheJobGoesOn()
        {
            // The job loaded each tracked scenario, and a tracked scenario that the load could not get past stopped the job.
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"stale-tracked.zpp")));
            plan[@"Files"]!.Single(x => (string?)x[@"NodeId"] == s_BetaId.ToString())[@"Scenario"]![@"DisplaySettings"]![@"NonWorkingDayMode"] = 7;
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input, CompileTracked = true }, new MemoryJobSink());

            result.Status.ShouldBe(JobStatus.Succeeded);
            IReadOnlyList<JobTrackedScenario> tracked = result.TrackedScenarios.ShouldNotBeNull();
            JobTrackedScenario beta = tracked.Single(x => x.Id == s_BetaId);
            beta.Metrics.ShouldBeNull();
            beta.Errors.ShouldBe([new JobCompilationError(@"notAllowed", @"/Files/1/Scenario/DisplaySettings/NonWorkingDayMode: must be one of: 0 (None), 1 (Weekends), 2 (CustomCalendar)")]);
            tracked.Single(x => x.Id == s_AlphaId).Metrics.ShouldNotBeNull();
        }

        [Fact]
        public async Task RunAsync_Given_ATrackedScenarioThatDoesNotCompile_Then_ItsErrorsSayWhy()
        {
            // Its metrics were null, and nothing said why (C23 of the stress test of 0.11.0-beta.1).
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"stale-tracked.zpp")));
            plan[@"Files"]!.Single(x => (string?)x[@"NodeId"] == s_BetaId.ToString())[@"Scenario"]![@"DependentActivities"]![0]![@"Dependencies"] = new JArray(42);
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input, CompileTracked = true }, new MemoryJobSink());

            result.Status.ShouldBe(JobStatus.Succeeded);
            IReadOnlyList<JobTrackedScenario> tracked = result.TrackedScenarios.ShouldNotBeNull();
            tracked.Single(x => x.Id == s_BetaId).Errors.Select(x => x.Code).ShouldBe([@"P0010"]);
            tracked.Single(x => x.Id == s_AlphaId).Errors.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_ATargetResourceThatNoResourceHas_Then_AWarningAtItsPlace()
        {
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"two-scenarios.zpp")));
            plan[@"Files"]![0]![@"Scenario"]![@"DependentActivities"]![0]![@"Activity"]![@"TargetResources"] = new JArray(99);
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input }, new MemoryJobSink());

            result.Status.ShouldBe(JobStatus.Succeeded);
            result.Warnings.Select(x => (x.Pointer, x.Code)).ShouldBe([(@"/Files/0/Scenario/DependentActivities/0/Activity/TargetResources/0", @"notFound")]);
        }

        [Fact]
        public async Task RunAsync_Given_AConstraintDateBeforeTheStart_Then_AWarningAtItsPlace()
        {
            // The calendar gives such a date day 0, and so a minimum EST has no effect (phase 3 of the zpp skill).
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(File.ReadAllText(AssetPath(@"two-scenarios.zpp")));
            plan[@"Files"]![0]![@"Scenario"]![@"DependentActivities"]![0]![@"Activity"]![@"MinimumEarliestStartDateTime"] = @"2023-12-01T00:00:00+00:00";
            await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input }, new MemoryJobSink());

            result.Status.ShouldBe(JobStatus.Succeeded);
            result.Warnings.Select(x => (x.Pointer, x.Code)).ShouldBe([(@"/Files/0/Scenario/DependentActivities/0/Activity/MinimumEarliestStartDateTime", @"outOfRange")]);
        }

        [Fact]
        public async Task RunAsync_Given_EveryOutput_Then_ProducesEachOnceInOrder()
        {
            await using ServiceProvider services = BuildServices();

            (JobResult result, MemoryJobSink sink) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"two-scenarios.zpp",
                EveryOutput);

            result.Status.ShouldBe(JobStatus.Succeeded);
            sink.Outputs.Select(x => x.Output).ShouldBe(Enum.GetValues<JobOutput>());
            sink.Outputs.ShouldAllBe(x => x.Content.Length > 0);
            sink.Messages.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_ScenarioName_Then_ProcessesThatScenario()
        {
            await using ServiceProvider services = BuildServices();

            (JobResult result, MemoryJobSink sink) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"two-scenarios.zpp",
                input => new JobRequest { Input = input, Scenario = @"beta", SaveProject = true });

            result.Status.ShouldBe(JobStatus.Succeeded);
            result.Metrics.ShouldNotBeNull().NetworkDuration.ShouldBe(10);

            // The project saves with the scenario the job loaded as its current one.
            JObject saved = JObject.Parse(Encoding.UTF8.GetString(sink[JobOutput.Project]));
            saved[@"Current"]!.ToString().ShouldBe(s_BetaId.ToString());
        }

        [Fact]
        public async Task RunAsync_Given_UnknownScenario_Then_ThrowsBeforeProducingAnything()
        {
            await using ServiceProvider services = BuildServices();
            var sink = new MemoryJobSink();

            ScenarioSelectionException ex = await Should.ThrowAsync<ScenarioSelectionException>(
                () => RunAsync(
                    services.GetRequiredService<JobRunner>(),
                    @"two-scenarios.zpp",
                    input => new JobRequest { Input = input, Scenario = @"No Such Scenario", SaveProject = true },
                    sink));

            ex.Failure.ShouldBe(ScenarioSelectionFailure.NoMatch);
            ex.Selector.ShouldBe(@"No Such Scenario");
            sink.Outputs.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_AFileThatIsNotAProject_Then_ThrowsProjectNotReadableInTheReadersWords()
        {
            await using ServiceProvider services = BuildServices();
            var sink = new MemoryJobSink();
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(@"This is not a plan."));

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(
                () => services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input, SaveProject = true }, sink));

            // What zpp has always printed for such a file is the reader's own message.
            ex.InnerException.ShouldNotBeNull();
            ex.Message.ShouldNotBeNullOrWhiteSpace();
            ex.Message.ShouldBe(ex.InnerException.Message);
            sink.Outputs.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_AFileThatIsNotAWorkbook_Then_ThrowsProjectNotReadable()
        {
            await using ServiceProvider services = BuildServices();
            var sink = new MemoryJobSink();
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(@"This is not a workbook."));

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(
                () => services.GetRequiredService<JobRunner>().RunAsync(
                    new JobRequest { Input = input, ImportFormat = ProjectScenarioImportFormat.Xlsx, SaveProject = true },
                    sink));

            ex.InnerException.ShouldNotBeNull();
            ex.Message.ShouldBe(ex.InnerException.Message);
            sink.Outputs.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_AReaderThatFails_Then_ThrowsProjectNotReadableWithItsMessage()
        {
            var failure = new InvalidOperationException(@"The file is of a version nobody knows.");
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IProjectFileOpen>(_ => new FailingProjectFileOpen(failure)));

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(
                () => RunAsync(
                    services.GetRequiredService<JobRunner>(),
                    @"two-scenarios.zpp",
                    input => new JobRequest { Input = input }));

            ex.Message.ShouldBe(failure.Message);
            ex.InnerException.ShouldBeSameAs(failure);
        }

        [Fact]
        public async Task RunAsync_Given_AWorkbookReaderThatFails_Then_ThrowsProjectNotReadableWithItsMessage()
        {
            var failure = new InvalidDataException(@"The workbook has no sheets.");
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IProjectScenarioFileImport>(_ => new FailingProjectScenarioFileImport(failure)));

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(
                () => RunAsync(
                    services.GetRequiredService<JobRunner>(),
                    @"two-scenarios.zpp",
                    input => new JobRequest { Input = input, ImportFormat = ProjectScenarioImportFormat.Xlsx }));

            ex.Message.ShouldBe(failure.Message);
            ex.InnerException.ShouldBeSameAs(failure);
        }

        // A workbook that has problems in its cells is not imported. The job says so as it says a file that it cannot read, and the
        // exception that it throws holds the problems, so that a host can say where each is.
        [Fact]
        public async Task RunAsync_Given_AWorkbookWithProblems_Then_ThrowsProjectNotReadableThatHoldsTheProblems()
        {
            var failure = new ScenarioImportException(
                @"The workbook has problems.",
                [new ImportIssue { Code = ImportIssueCodes.NotANumber, Message = @"Not a number.", Sheet = @"Resources", Row = 2, Column = 3 }],
                5);
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IProjectScenarioFileImport>(_ => new FailingProjectScenarioFileImport(failure)));

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(
                () => RunAsync(
                    services.GetRequiredService<JobRunner>(),
                    @"two-scenarios.zpp",
                    input => new JobRequest { Input = input, ImportFormat = ProjectScenarioImportFormat.Xlsx }));

            ex.Message.ShouldBe(failure.Message);
            ScenarioImportException problems = ex.ImportProblems.ShouldNotBeNull();
            problems.ShouldBeSameAs(failure);
            problems.TotalCount.ShouldBe(5);
        }

        // The reader of a workbook stops between two rows when the job is cancelled: the job gives it its cancellation.
        [Fact]
        public async Task RunAsync_Given_AnImport_Then_TheReaderGetsTheCancellationOfTheJob()
        {
            using var cancellation = new CancellationTokenSource();
            var import = new CancellingProjectScenarioFileImport(cancellation);
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IProjectScenarioFileImport>(_ => import));

            await Should.ThrowAsync<OperationCanceledException>(
                () => RunAsync(
                    services.GetRequiredService<JobRunner>(),
                    @"two-scenarios.zpp",
                    input => new JobRequest { Input = input, ImportFormat = ProjectScenarioImportFormat.Xlsx },
                    cancellationToken: cancellation.Token));

            import.Token.ShouldBe(cancellation.Token);
        }

        [Fact]
        public async Task RunAsync_Given_AReaderThatFailsForAnotherReason_Then_ThereAreNoProblemsOfCellsInTheException()
        {
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IProjectScenarioFileImport>(_ => new FailingProjectScenarioFileImport(new InvalidDataException(@"Damaged."))));

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(
                () => RunAsync(
                    services.GetRequiredService<JobRunner>(),
                    @"two-scenarios.zpp",
                    input => new JobRequest { Input = input, ImportFormat = ProjectScenarioImportFormat.Xlsx }));

            ex.ImportProblems.ShouldBeNull();
        }

        [Theory]
        [InlineData(typeof(OperationCanceledException))]
        [InlineData(typeof(OutOfMemoryException))]
        public async Task RunAsync_Given_AReaderThatIsCancelledOrRunsOutOfMemory_Then_ThrowsItAsItIs(Type kind)
        {
            // Neither is a file the engine cannot read: a job that was cancelled is cancelled, and one that ran out of
            // memory failed, whatever it was reading.
            var failure = (Exception)Activator.CreateInstance(kind)!;
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IProjectFileOpen>(_ => new FailingProjectFileOpen(failure)));

            Exception thrown = await Should.ThrowAsync<Exception>(
                () => RunAsync(
                    services.GetRequiredService<JobRunner>(),
                    @"two-scenarios.zpp",
                    input => new JobRequest { Input = input }));

            thrown.ShouldBeAssignableTo(kind);
            thrown.ShouldNotBeOfType<ProjectNotReadableException>();
        }

        [Fact]
        public async Task RunAsync_Given_AnActivityThatIsHiddenFromTheCharts_Then_TheImageOfTheGanttChartHasNoBarOfIt()
        {
            // The images of a job come from the view models of the application, and so they follow the switches that hide
            // parts of the plan with no more work: zpp, and the server, which runs the same jobs.
            await using ServiceProvider services = BuildServices();

            async Task<string> GanttChartAsync(bool hide)
            {
                JObject plan = JObject.Parse(await File.ReadAllTextAsync(AssetPath(@"estimated.zpp")));
                string current = (string)plan[@"Current"]!;
                JToken docs = plan[@"Files"]!
                    .Single(x => (string)x[@"NodeId"]! == current)[@"Scenario"]![@"DependentActivities"]!
                    .Single(x => (string)x[@"Activity"]![@"Name"]! == @"Docs")[@"Activity"]!;
                docs[@"IsHiddenFromCharts"] = hide;
                await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));
                var sink = new MemoryJobSink();

                JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(
                    new JobRequest { Input = input, GanttChart = new ChartOutputRequest(ChartImageFormat.Svg, 800, 600) },
                    sink);

                result.Status.ShouldBe(JobStatus.Succeeded);
                return Encoding.UTF8.GetString(sink[JobOutput.GanttChart]);
            }

            (await GanttChartAsync(hide: false)).ShouldContain(@"Docs (");
            (await GanttChartAsync(hide: true)).ShouldNotContain(@"Docs (");
        }

        [Fact]
        public async Task RunAsync_Given_AnActivityThatIsHiddenFromTheCharts_Then_TheImagesOfTheChartsSayThatTheyDoNotShowIt()
        {
            // The note of T086 is in the image itself: zpp and the server write it too. With "Show Hidden" on, or with no
            // hidden part, an image has no note.
            await using ServiceProvider services = BuildServices();
            string note = Resource.ProjectPlan.Labels.Label_FilteredChartNote;

            async Task<(string Gantt, string Resources)> ChartsAsync(bool hide, bool showHidden)
            {
                JObject plan = JObject.Parse(await File.ReadAllTextAsync(AssetPath(@"estimated.zpp")));
                string current = (string)plan[@"Current"]!;
                JToken scenario = plan[@"Files"]!.Single(x => (string)x[@"NodeId"]! == current)[@"Scenario"]!;
                scenario[@"DependentActivities"]!
                    .Single(x => (string)x[@"Activity"]![@"Name"]! == @"Docs")[@"Activity"]![@"IsHiddenFromCharts"] = hide;
                JObject displaySettings = (JObject?)scenario[@"DisplaySettings"] ?? throw new InvalidOperationException(@"No display settings.");
                displaySettings[@"GanttChartShowHidden"] = showHidden;
                displaySettings[@"ResourceChartShowHidden"] = showHidden;
                await using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));
                var sink = new MemoryJobSink();

                JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(
                    new JobRequest
                    {
                        Input = input,
                        GanttChart = new ChartOutputRequest(ChartImageFormat.Svg, 800, 600),
                        ResourceChart = new ChartOutputRequest(ChartImageFormat.Svg, 800, 600),
                    },
                    sink);

                result.Status.ShouldBe(JobStatus.Succeeded);
                return (Encoding.UTF8.GetString(sink[JobOutput.GanttChart]), Encoding.UTF8.GetString(sink[JobOutput.ResourceChart]));
            }

            (string gantt, string resources) = await ChartsAsync(hide: false, showHidden: false);
            gantt.ShouldNotContain(note);
            resources.ShouldNotContain(note);

            (gantt, resources) = await ChartsAsync(hide: true, showHidden: false);
            gantt.ShouldContain(note);
            resources.ShouldContain(note);

            (gantt, resources) = await ChartsAsync(hide: true, showHidden: true);
            gantt.ShouldNotContain(note);
            resources.ShouldNotContain(note);
        }

        [Fact]
        public async Task RunAsync_Given_BrokenPlan_Then_ReportsCompilationErrorsAndProducesNothing()
        {
            await using ServiceProvider services = BuildServices();

            (JobResult result, MemoryJobSink sink) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"broken-dependency.zpp",
                EveryOutput);

            result.Status.ShouldBe(JobStatus.CompilationErrors);
            result.CompilationOutput.ShouldNotBeNullOrWhiteSpace();
            result.Metrics.ShouldBeNull();
            sink.Outputs.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_BrokenPlan_Then_ListsEachCompilationErrorWithItsCode()
        {
            await using ServiceProvider services = BuildServices();

            (JobResult result, _) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"broken-dependency.zpp",
                input => new JobRequest { Input = input });

            JobCompilationError error = result.CompilationErrors.ShouldHaveSingleItem();
            error.Code.ShouldBe(@"P0010");
            error.Message.ShouldContain(@"999 is invalid but referenced by: 1");

            // What zpp prints is made of the same errors.
            result.CompilationOutput.ShouldContain(error.Code);
            result.CompilationOutput.ShouldContain(error.Message);
        }

        [Fact]
        public async Task RunAsync_Given_APlanWithTwoKindsOfError_Then_ListsBothInTheOrderTheyArePrinted()
        {
            // An activity that depends on one that is not there, and two that depend on each other.
            await using ServiceProvider services = BuildServices();
            JObject plan = JObject.Parse(await File.ReadAllTextAsync(AssetPath(@"broken-dependency.zpp")));
            var activities = (JArray)plan[@"Files"]![0]![@"Scenario"]![@"DependentActivities"]!;

            foreach ((int id, int dependency) in new[] { (2, 3), (3, 2) })
            {
                JToken activity = activities[0].DeepClone();
                activity[@"Activity"]![@"Id"] = id;
                activity[@"Activity"]![@"Name"] = $@"Task {id}";
                activity[@"Dependencies"] = new JArray(dependency);
                activities.Add(activity);
            }

            using var input = new MemoryStream(Encoding.UTF8.GetBytes(plan.ToString()));

            JobResult result = await services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input }, new MemoryJobSink());

            result.CompilationErrors.Select(x => x.Code).ShouldBe([@"P0010", @"P0020"]);
            result.CompilationErrors[0].Message.ShouldContain(@"999 is invalid but referenced by: 1");
            result.CompilationErrors[1].Message.ShouldContain(@"3 -> 2");

            foreach (JobCompilationError error in result.CompilationErrors)
            {
                result.CompilationOutput.ShouldContain(error.Message);
            }
        }

        [Fact]
        public async Task RunAsync_Given_ChartTheSinkRefuses_Then_ReportsItAndProducesTheRest()
        {
            // As the desktop reports a chart it cannot save in a dialog and carries
            // on, so the job reports it and produces the outputs after it.
            await using ServiceProvider services = BuildServices();
            var sink = new MemoryJobSink();
            sink.FailingOutputs.Add(JobOutput.GanttChart);

            (JobResult result, _) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"two-scenarios.zpp",
                EveryOutput,
                sink);

            result.Status.ShouldBe(JobStatus.CompletedWithErrors);
            result.Metrics.ShouldNotBeNull();
            sink.Outputs.Select(x => x.Output).ShouldBe(Enum.GetValues<JobOutput>().Where(x => x != JobOutput.GanttChart));
            JobMessage message = sink.Messages.ShouldHaveSingleItem();
            message.Kind.ShouldBe(JobMessageKind.Error);
            message.Title.ShouldBe(Resource.ProjectPlan.Titles.Title_Error);
            message.Message.ShouldBe($@"{JobOutput.GanttChart} refused");
        }

        [Theory]
        [InlineData(JobOutput.Project)]
        [InlineData(JobOutput.ScenarioExport)]
        public async Task RunAsync_Given_ProjectOrExportTheSinkRefuses_Then_ThrowsAndProducesNothingAfter(JobOutput refused)
        {
            await using ServiceProvider services = BuildServices();
            var sink = new MemoryJobSink();
            sink.FailingOutputs.Add(refused);

            await Should.ThrowAsync<IOException>(
                () => RunAsync(
                    services.GetRequiredService<JobRunner>(),
                    @"two-scenarios.zpp",
                    EveryOutput,
                    sink));

            // Only what came before it in the job's order was produced.
            sink.Outputs.Select(x => x.Output).ShouldBe(Enum.GetValues<JobOutput>().TakeWhile(x => x != refused));
        }

        [Fact]
        public async Task RunAsync_Given_Import_Then_SavesItAsTheBaseScenario()
        {
            await using ServiceProvider services = BuildServices();
            JobRunner runner = services.GetRequiredService<JobRunner>();

            (_, MemoryJobSink exported) = await RunAsync(
                runner,
                @"two-scenarios.zpp",
                input => new JobRequest { Input = input, ExportFormat = ProjectScenarioExportFormat.Xlsx });

            var sink = new MemoryJobSink();
            using var workbook = new MemoryStream(exported[JobOutput.ScenarioExport]);
            JobResult result = await runner.RunAsync(
                new JobRequest { Input = workbook, ImportFormat = ProjectScenarioImportFormat.Xlsx, SaveProject = true },
                sink);

            result.Status.ShouldBe(JobStatus.Succeeded);
            result.Metrics.ShouldNotBeNull().NetworkDuration.ShouldBe(5);

            // Imported into a new project's Base scenario, as the desktop imports it.
            JObject saved = JObject.Parse(Encoding.UTF8.GetString(sink[JobOutput.Project]));
            JToken node = saved[@"Nodes"]!.ShouldHaveSingleItem();
            node[@"Name"]!.ToString().ShouldBe(Resource.ProjectPlan.Labels.Label_BaseNode);
            saved[@"Current"]!.ToString().ShouldBe(node[@"Id"]!.ToString());
            saved[@"Files"]!.ShouldHaveSingleItem()[@"NodeId"]!.ToString().ShouldBe(node[@"Id"]!.ToString());
        }

        [Fact]
        public async Task RunAsync_Given_Now_Then_WhatTheJobStampsIsStampedWithIt()
        {
            // Nowhere near the host's clock, so neither could pass for the other.
            var now = new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.FromHours(-5));
            await using ServiceProvider services = BuildServices();

            (_, MemoryJobSink sink) = await RunAsync(
                services.GetRequiredService<JobRunner>(),
                @"two-scenarios.zpp",
                input => new JobRequest { Input = input, Now = now, SaveProject = true, ExportFormat = ProjectScenarioExportFormat.Xlsx });

            // The scenario the job saved was modified then...
            JObject saved = ParseProject(sink[JobOutput.Project]);
            JToken current = saved[@"Nodes"]!.Single(x => x[@"Id"]!.ToString() == saved[@"Current"]!.ToString());
            current[@"ModifiedOn"]!.Value<DateTimeOffset>().ShouldBe(now);

            // ...and the workbook it exported was created then, every part of it written then as the host's clock
            // tells it (a zip holds only the local time, to two seconds).
            using var workbook = new ZipArchive(new MemoryStream(sink[JobOutput.ScenarioExport]), ZipArchiveMode.Read);
            XlsxPackageReader.Read(sink[JobOutput.ScenarioExport]).Created.ShouldBe(new DateTime(2001, 2, 3, 9, 5, 6, DateTimeKind.Utc));
            workbook.Entries.Select(x => x.LastWriteTime.DateTime).Distinct()
                .ShouldBe([TimeZoneInfo.ConvertTime(now, TimeZoneInfo.Local).DateTime]);
        }

        [Fact]
        public async Task RunAsync_Given_TheSameNowOnDifferentClocks_Then_TheSameOutputs()
        {
            var now = new DateTimeOffset(2026, 9, 27, 12, 0, 0, TimeSpan.FromHours(1));
            await using ServiceProvider services = BuildServices();
            await using ServiceProvider later = BuildServices(x => x.AddSingleton<TimeProvider>(new FixedTimeProvider(s_Now.AddDays(1))));

            JobRequest Request(Stream input) =>
                new() { Input = input, Now = now, SaveProject = true, ExportFormat = ProjectScenarioExportFormat.Xlsx };
            (_, MemoryJobSink first) = await RunAsync(services.GetRequiredService<JobRunner>(), @"two-scenarios.zpp", Request);
            (_, MemoryJobSink second) = await RunAsync(later.GetRequiredService<JobRunner>(), @"two-scenarios.zpp", Request);

            second[JobOutput.Project].ShouldBe(first[JobOutput.Project]);
            second[JobOutput.ScenarioExport].ShouldBe(first[JobOutput.ScenarioExport]);
        }

        [Fact]
        public async Task RunAsync_Given_ImportAtNow_Then_TheNewProjectWasCreatedThen()
        {
            var now = new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.FromHours(-5));
            await using ServiceProvider services = BuildServices();
            JobRunner runner = services.GetRequiredService<JobRunner>();
            (_, MemoryJobSink exported) = await RunAsync(
                runner,
                @"two-scenarios.zpp",
                input => new JobRequest { Input = input, ExportFormat = ProjectScenarioExportFormat.Xlsx });

            var sink = new MemoryJobSink();
            using var workbook = new MemoryStream(exported[JobOutput.ScenarioExport]);
            await runner.RunAsync(
                new JobRequest { Input = workbook, ImportFormat = ProjectScenarioImportFormat.Xlsx, Now = now, SaveProject = true },
                sink);

            JToken node = ParseProject(sink[JobOutput.Project])[@"Nodes"]!.ShouldHaveSingleItem();
            node[@"CreatedOn"]!.Value<DateTimeOffset>().ShouldBe(now);
            node[@"ModifiedOn"]!.Value<DateTimeOffset>().ShouldBe(now);
        }

        [Fact]
        public async Task RunAsync_Given_Input_Then_LeavesItOpenForTheCaller()
        {
            await using ServiceProvider services = BuildServices();
            await using FileStream input = File.OpenRead(AssetPath(@"two-scenarios.zpp"));

            await services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input }, new MemoryJobSink());

            input.CanRead.ShouldBeTrue();
        }

        [Fact]
        public async Task RunAsync_Given_EarlierJob_Then_SameResultAsOnAFreshRunner()
        {
            // A job that switched scenario and theme, produced every output and
            // had one of them refused must leave nothing behind that the next job
            // could see.
            await using ServiceProvider used = BuildServices();
            JobRunner usedRunner = used.GetRequiredService<JobRunner>();
            var refusing = new MemoryJobSink();
            refusing.FailingOutputs.Add(JobOutput.GanttChart);
            (JobResult earlier, _) = await RunAsync(
                usedRunner,
                @"two-scenarios.zpp",
                input => EveryOutput(input) with { Scenario = @"Beta", BaseTheme = BaseTheme.Dark },
                refusing);
            earlier.Status.ShouldBe(JobStatus.CompletedWithErrors);

            (JobResult afterAnother, MemoryJobSink afterAnotherSink) = await RunAsync(usedRunner, @"two-scenarios.zpp", EveryOutput);

            await using ServiceProvider fresh = BuildServices();
            (JobResult alone, MemoryJobSink aloneSink) = await RunAsync(fresh.GetRequiredService<JobRunner>(), @"two-scenarios.zpp", EveryOutput);

            afterAnother.ShouldBe(alone);
            afterAnotherSink.Outputs.Select(x => x.Output).ShouldBe(aloneSink.Outputs.Select(x => x.Output));

            foreach ((JobOutput output, byte[] content) in afterAnotherSink.Outputs)
            {
                content.ShouldBe(aloneSink[output], output.ToString());
            }
        }

        [Fact]
        public async Task RunAsync_Given_TwoJobs_Then_EachRunsInItsOwnScopeDisposedAtItsEnd()
        {
            var probes = new List<ScrollManagerProbe>();
            await using ServiceProvider services = BuildServices(x =>
                x.AddScoped<IDataGridScrollManager>(_ =>
                {
                    var probe = new ScrollManagerProbe();
                    probes.Add(probe);
                    return probe;
                }));
            JobRunner runner = services.GetRequiredService<JobRunner>();

            await RunAsync(runner, @"two-scenarios.zpp", input => new JobRequest { Input = input });
            await RunAsync(runner, @"two-scenarios.zpp", input => new JobRequest { Input = input });

            probes.Count.ShouldBe(2);
            probes.ShouldAllBe(x => x.IsDisposed);
        }

        [Fact]
        public async Task RunAsync_Given_ACancelledToken_Then_ThrowsBeforeReadingThePlan()
        {
            await using ServiceProvider services = BuildServices();
            var sink = new MemoryJobSink();
            await using FileStream input = File.OpenRead(AssetPath(@"two-scenarios.zpp"));

            await Should.ThrowAsync<OperationCanceledException>(
                () => services.GetRequiredService<JobRunner>().RunAsync(EveryOutput(input), sink, new CancellationToken(canceled: true)));

            input.Position.ShouldBe(0);
            sink.Outputs.ShouldBeEmpty();
            sink.Messages.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_CancellationWhileThePlanIsRead_Then_ItIsReadAndNotCompiled()
        {
            // The check after the load stops the job, and so the compile never starts.
            CompileRecordingOutputManagerViewModel? outputs = null;
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IOutputManagerViewModel>(provider =>
                outputs = new CompileRecordingOutputManagerViewModel(ActivatorUtilities.CreateInstance<OutputManagerViewModel>(provider))));
            using var cancellation = new CancellationTokenSource();
            using var input = new CancellingStream(await File.ReadAllBytesAsync(AssetPath(@"two-scenarios.zpp")), cancellation);

            await Should.ThrowAsync<OperationCanceledException>(
                () => services.GetRequiredService<JobRunner>().RunAsync(new JobRequest { Input = input }, new MemoryJobSink(), cancellation.Token));

            input.Position.ShouldBe(input.Length);
            outputs.ShouldNotBeNull().HasCompiled.ShouldBeFalse();
        }

        [Fact]
        public async Task RunAsync_Given_CancellationWhileThePlanIsCompiled_Then_NothingIsProduced()
        {
            // The compile under way runs to its end, and the project it would have saved is never started. The job is
            // cancelled at a point only the job reaches: when it builds the compilation output, which it does itself
            // right after it compiles, through its own handle on the output manager. The view models build things of
            // their own accord too, on other threads and as often as the threads allow - one more of them, or one
            // fewer, from one run to the next - so counting what they build cannot say where the job has got to.
            // What is built after the job was cancelled is told from all that by the flow it is built in: the
            // metrics the job still builds are the whole of the rest of its compile.
            var tail = new CompileTail();
            using var cancellation = new CancellationTokenSource();
            await using ServiceProvider services = BuildServices(x =>
            {
                x.AddScoped<IMetricCalculationService>(provider => new TailCountingMetricCalculationService(
                    ActivatorUtilities.CreateInstance<MetricCalculationService>(provider), tail));
                x.AddScoped<IOutputManagerViewModel>(provider => new CancellingOutputManagerViewModel(
                    ActivatorUtilities.CreateInstance<OutputManagerViewModel>(provider), cancellation, tail));
            });
            var sink = new MemoryJobSink();

            await Should.ThrowAsync<OperationCanceledException>(
                () => RunAsync(
                    services.GetRequiredService<JobRunner>(),
                    @"two-scenarios.zpp",
                    input => new JobRequest { Input = input, SaveProject = true },
                    sink,
                    cancellation.Token));

            sink.Outputs.ShouldBeEmpty();
            tail.MetricsBuilt.ShouldBe((Network: 1, Risk: 1, Financial: 1));
        }

        [Theory]
        [MemberData(nameof(EveryOutputKind))]
        public async Task RunAsync_Given_CancellationWhileAnOutputIsRendered_Then_ItIsNotStoredAndTheOutputsBeforeItAre(JobOutput cancelledDuring)
        {
            // The render under way runs to its end, but the sink stores none of it, and the next output is never started.
            // A calendar that the cancel stopped counts each day that remains as a working day
            // (DateTimeCalculator.WorkCancellation), and so the dates of that output can be wrong. The cancel comes at the
            // first bytes of the render, and thus after any check that the job makes before the render.
            await using ServiceProvider services = BuildServices();
            using var cancellation = new CancellationTokenSource();
            var sink = new MemoryJobSink
            {
                OnRender = output =>
                {
                    if (output == cancelledDuring)
                    {
                        cancellation.Cancel();
                    }
                },
            };

            await Should.ThrowAsync<OperationCanceledException>(
                () => RunAsync(services.GetRequiredService<JobRunner>(), @"two-scenarios.zpp", EveryOutput, sink, cancellation.Token));

            sink.Outputs.Select(x => x.Output).ShouldBe(Enum.GetValues<JobOutput>().TakeWhile(x => x != cancelledDuring));
            sink.Outputs.ShouldAllBe(x => x.Content.Length > 0);
            sink.Messages.ShouldBeEmpty();
        }

        [Theory]
        [MemberData(nameof(EveryOutputKind))]
        public async Task RunAsync_Given_CancellationAfterAnOutputIsRendered_Then_ItIsStoredAndTheJobStopsAtTheNextCheck(JobOutput cancelledAfter)
        {
            // The output was rendered before the cancel, and so its dates are correct: the sink stores it. The next output
            // is never started, and a job that is cancelled after its last output stops with no result, because the
            // calendar stopped and its metrics can be wrong.
            await using ServiceProvider services = BuildServices();
            using var cancellation = new CancellationTokenSource();
            var sink = new MemoryJobSink
            {
                OnRendered = output =>
                {
                    if (output == cancelledAfter)
                    {
                        cancellation.Cancel();
                    }
                },
            };

            await Should.ThrowAsync<OperationCanceledException>(
                () => RunAsync(services.GetRequiredService<JobRunner>(), @"two-scenarios.zpp", EveryOutput, sink, cancellation.Token));

            sink.Outputs.Select(x => x.Output).ShouldBe(Enum.GetValues<JobOutput>().TakeWhile(x => x != cancelledAfter).Append(cancelledAfter));
            sink.Messages.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_CancellationWhileAJobWithNoOutputIsCompiled_Then_TheJobStopsWithNoResult()
        {
            // A job that asks only for the metrics has no step after its compile. It stops before it gives its metrics,
            // because a calendar that the cancel stopped can give them wrong dates.
            using var cancellation = new CancellationTokenSource();
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IOutputManagerViewModel>(provider =>
                new CancellingOutputManagerViewModel(ActivatorUtilities.CreateInstance<OutputManagerViewModel>(provider), cancellation, new CompileTail())));

            await Should.ThrowAsync<OperationCanceledException>(
                () => RunAsync(services.GetRequiredService<JobRunner>(), @"two-scenarios.zpp", input => new JobRequest { Input = input }, cancellationToken: cancellation.Token));
        }

        [Fact]
        public async Task RunAsync_Given_CancellationWhileAPlanWithErrorsIsCompiled_Then_TheJobStopsWithNoResult()
        {
            // The errors of a compile come from a calendar too: a calendar that the cancel stopped finds no run of days
            // off, and so a plan with no working day gets no P0080.
            using var cancellation = new CancellationTokenSource();
            await using ServiceProvider services = BuildServices(x => x.AddScoped<IOutputManagerViewModel>(provider =>
                new CancellingOutputManagerViewModel(ActivatorUtilities.CreateInstance<OutputManagerViewModel>(provider), cancellation, new CompileTail())));
            var sink = new MemoryJobSink();

            await Should.ThrowAsync<OperationCanceledException>(
                () => RunAsync(services.GetRequiredService<JobRunner>(), @"broken-dependency.zpp", EveryOutput, sink, cancellation.Token));

            sink.Outputs.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_TheSinkGivesUpOnAChartBecauseTheJobWasCancelled_Then_TheJobStopsWithoutReportingIt()
        {
            // A chart the sink cannot store is reported, and the job carries on - but not when the job itself is what
            // stopped it.
            await using ServiceProvider services = BuildServices();
            using var cancellation = new CancellationTokenSource();
            var sink = new MemoryJobSink
            {
                OnWrite = output =>
                {
                    if (output == JobOutput.GanttChart)
                    {
                        cancellation.Cancel();
                        cancellation.Token.ThrowIfCancellationRequested();
                    }
                },
            };

            await Should.ThrowAsync<OperationCanceledException>(
                () => RunAsync(services.GetRequiredService<JobRunner>(), @"two-scenarios.zpp", EveryOutput, sink, cancellation.Token));

            sink.Outputs.Select(x => x.Output).ShouldBe(Enum.GetValues<JobOutput>().TakeWhile(x => x != JobOutput.GanttChart));
            sink.Messages.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunAsync_Given_TheSinkCancelsAChartOfItsOwnAccord_Then_ItIsReportedAndTheJobCarriesOn()
        {
            // Cancelled, but not by the job: that is a chart the sink could not store, like any other.
            await using ServiceProvider services = BuildServices();
            var sink = new MemoryJobSink
            {
                OnWrite = output =>
                {
                    if (output == JobOutput.GanttChart)
                    {
                        throw new OperationCanceledException();
                    }
                },
            };

            (JobResult result, _) = await RunAsync(services.GetRequiredService<JobRunner>(), @"two-scenarios.zpp", EveryOutput, sink);

            result.Status.ShouldBe(JobStatus.CompletedWithErrors);
            sink.Outputs.Select(x => x.Output).ShouldBe(Enum.GetValues<JobOutput>().Where(x => x != JobOutput.GanttChart));
            sink.Messages.ShouldHaveSingleItem().Kind.ShouldBe(JobMessageKind.Error);
        }

        [Fact]
        public async Task ListScenariosAsync_Given_ACancelledToken_Then_ThrowsBeforeReadingThePlan()
        {
            await using ServiceProvider services = BuildServices();
            await using FileStream input = File.OpenRead(AssetPath(@"two-scenarios.zpp"));

            await Should.ThrowAsync<OperationCanceledException>(
                () => services.GetRequiredService<JobRunner>().ListScenariosAsync(input, new CancellationToken(canceled: true)));

            input.Position.ShouldBe(0);
        }

        [Fact]
        public async Task ListScenariosAsync_Given_AFileThatIsNotAProject_Then_ThrowsProjectNotReadable()
        {
            await using ServiceProvider services = BuildServices();
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(@"This is not a plan."));

            ProjectNotReadableException ex = await Should.ThrowAsync<ProjectNotReadableException>(
                () => services.GetRequiredService<JobRunner>().ListScenariosAsync(input));

            ex.InnerException.ShouldNotBeNull();
            ex.Message.ShouldBe(ex.InnerException.Message);
        }

        [Fact]
        public async Task ListScenariosAsync_Given_ProjectFile_Then_ListsItsScenarios()
        {
            await using ServiceProvider services = BuildServices();
            await using FileStream input = File.OpenRead(AssetPath(@"two-scenarios.zpp"));

            IReadOnlyList<ScenarioSummary> scenarios = await services.GetRequiredService<JobRunner>().ListScenariosAsync(input);

            scenarios.ShouldBe(
            [
                new ScenarioSummary(@"Alpha", s_AlphaId, IsTracked: true, IsCurrent: true),
                new ScenarioSummary(@"Beta", s_BetaId, IsTracked: false, IsCurrent: false),
            ]);
            input.CanRead.ShouldBeTrue();
        }

        [Fact]
        public void AddProjectPlanEngine_Then_EveryServiceCanBeBuiltWithValidScopes()
        {
            // Each registration's dependencies are registered, and nothing shared
            // between jobs depends on anything that belongs to one job.
            Should.NotThrow(() =>
            {
                using ServiceProvider services = new ServiceCollection()
                    .AddProjectPlanEngine()
                    .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
            });
        }

        private sealed class FixedTimeProvider(DateTimeOffset now)
            : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => now;
        }

        // What the job builds from the moment it is cancelled, kept apart from what else is built meanwhile. Start is
        // called in the flow of the job, and an async-local value flows into whatever that flow goes on to do, and
        // into nothing that was started before: not the work the view models queue when they are made, which may
        // run at any time, on any thread.
        private sealed class CompileTail
        {
            private readonly AsyncLocal<bool> m_IsTail = new();
            private int m_NetworkMetrics;
            private int m_RiskMetrics;
            private int m_FinancialMetrics;

            public (int Network, int Risk, int Financial) MetricsBuilt =>
                (Volatile.Read(ref m_NetworkMetrics), Volatile.Read(ref m_RiskMetrics), Volatile.Read(ref m_FinancialMetrics));

            public void Start() => m_IsTail.Value = true;

            public void NetworkMetricsBuilt() => Count(ref m_NetworkMetrics);

            public void RiskMetricsBuilt() => Count(ref m_RiskMetrics);

            public void FinancialMetricsBuilt() => Count(ref m_FinancialMetrics);

            private void Count(ref int built)
            {
                if (m_IsTail.Value)
                {
                    Interlocked.Increment(ref built);
                }
            }
        }

        // Works out a plan's metrics as the engine does, counting those built in the tail of the job's compile.
        private sealed class TailCountingMetricCalculationService(
            IMetricCalculationService metrics,
            CompileTail tail)
            : IMetricCalculationService
        {
            public NetworkModel BuildNetworkMetrics(
                IGraphCompilation<int, int, int, IDependentActivity> graphCompilation,
                bool hasCompilationErrors,
                DateTimeOffset projectStart,
                int? startTime,
                int? finishTime)
            {
                tail.NetworkMetricsBuilt();
                return metrics.BuildNetworkMetrics(graphCompilation, hasCompilationErrors, projectStart, startTime, finishTime);
            }

            public RisksModel BuildRiskMetrics(
                IGraphCompilation<int, int, int, IDependentActivity> graphCompilation,
                bool hasCompilationErrors,
                IEnumerable<ActivitySeverityModel> activitySeverities)
            {
                tail.RiskMetricsBuilt();
                return metrics.BuildRiskMetrics(graphCompilation, hasCompilationErrors, activitySeverities);
            }

            public (CostsModel costs, BillingsModel billings, MarginsModel margins, EffortsModel efforts, List<ResourceMetricsModel> resourceMetrics)
                BuildFinancialMetrics(
                ResourceSeriesSetModel resourceSeriesSet,
                bool hasCompilationErrors)
            {
                tail.FinancialMetricsBuilt();
                return metrics.BuildFinancialMetrics(resourceSeriesSet, hasCompilationErrors);
            }

            // Built with the financial metrics, from the same resource series, and so not counted on its own.
            public HeadcountModel BuildHeadcountMetrics(
                ResourceSeriesSetModel resourceSeriesSet,
                bool hasCompilationErrors) =>
                metrics.BuildHeadcountMetrics(resourceSeriesSet, hasCompilationErrors);
        }

        // The output manager as the job sees it, which cancels the job when the job builds the compilation output: the
        // job does that itself, once, right after it compiles. The output manager's own reactive work builds it
        // through the class, not through this interface, so it never reaches here.
        private sealed class CancellingOutputManagerViewModel(
            IOutputManagerViewModel outputs,
            CancellationTokenSource cancellation,
            CompileTail tail)
            : IOutputManagerViewModel
        {
            public bool IsBusy => outputs.IsBusy;

            public bool HasStaleOutputs => outputs.HasStaleOutputs;

            public bool HasCompilationErrors => outputs.HasCompilationErrors;

            public string CompilationOutput => outputs.CompilationOutput;

            public void BuildCompilationOutput()
            {
                outputs.BuildCompilationOutput();
                cancellation.Cancel();
                tail.Start();
            }

            public void StartSubscriptions() => outputs.StartSubscriptions();

            public void KillSubscriptions() => outputs.KillSubscriptions();

            public void Dispose() => outputs.Dispose();
        }

        // The output manager as the job sees it, which records that the job compiled: the job builds the compilation output
        // itself, once, right after it compiles (see CancellingOutputManagerViewModel).
        private sealed class CompileRecordingOutputManagerViewModel(IOutputManagerViewModel outputs)
            : IOutputManagerViewModel
        {
            public bool HasCompiled { get; private set; }

            public bool IsBusy => outputs.IsBusy;

            public bool HasStaleOutputs => outputs.HasStaleOutputs;

            public bool HasCompilationErrors => outputs.HasCompilationErrors;

            public string CompilationOutput => outputs.CompilationOutput;

            public void BuildCompilationOutput()
            {
                outputs.BuildCompilationOutput();
                HasCompiled = true;
            }

            public void StartSubscriptions() => outputs.StartSubscriptions();

            public void KillSubscriptions() => outputs.KillSubscriptions();

            public void Dispose() => outputs.Dispose();
        }

        // A plan that cancels the job as soon as the job starts to read it.
        private sealed class CancellingStream(byte[] content, CancellationTokenSource cancellation)
            : MemoryStream(content)
        {
            public override int Read(byte[] buffer, int offset, int count)
            {
                cancellation.Cancel();
                return base.Read(buffer, offset, count);
            }

            public override int Read(Span<byte> buffer)
            {
                cancellation.Cancel();
                return base.Read(buffer);
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                cancellation.Cancel();
                return base.ReadAsync(buffer, offset, count, cancellationToken);
            }

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                cancellation.Cancel();
                return base.ReadAsync(buffer, cancellationToken);
            }
        }

        // The reader of projects, failing with whatever it is told to fail with.
        private sealed class FailingProjectFileOpen(Exception exception)
            : IProjectFileOpen
        {
            public Task<ProjectModel> OpenProjectFileAsync(Stream stream) => Task.FromException<ProjectModel>(exception);
        }

        // The reader of workbooks, likewise.
        private sealed class FailingProjectScenarioFileImport(Exception exception)
            : IProjectScenarioFileImport
        {
            public ProjectScenarioImportModel ImportProjectScenarioFile(Stream stream, ProjectScenarioImportFormat format, CancellationToken cancellationToken = default) => throw exception;
        }

        // The reader of workbooks, which keeps the cancellation that it gets, and stops as a reader does that is cancelled
        // between two rows.
        private sealed class CancellingProjectScenarioFileImport(CancellationTokenSource cancellation)
            : IProjectScenarioFileImport
        {
            public CancellationToken Token { get; private set; }

            public ProjectScenarioImportModel ImportProjectScenarioFile(Stream stream, ProjectScenarioImportFormat format, CancellationToken cancellationToken = default)
            {
                Token = cancellationToken;
                cancellation.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
                return new ProjectScenarioImportModel();
            }
        }

        // The reader of workbooks, which gives the import that it is told to give.
        private sealed class FixedProjectScenarioFileImport(ProjectScenarioImportModel import)
            : IProjectScenarioFileImport
        {
            public ProjectScenarioImportModel ImportProjectScenarioFile(Stream stream, ProjectScenarioImportFormat format, CancellationToken cancellationToken = default) => import;
        }

        private sealed class ScrollManagerProbe
            : IDataGridScrollManager
        {
            public bool IsDisposed { get; private set; }

            public object? GetScrollItem(string name) => null;

            public void SetScrollItem(string name, object? item)
            {
            }

            public void ClearScrollItems()
            {
            }

            public void Dispose() => IsDisposed = true;
        }
    }
}

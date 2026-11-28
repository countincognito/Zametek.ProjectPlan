using Newtonsoft.Json.Linq;
using Shouldly;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using Zametek.Engine.ProjectPlan;
using Zametek.ViewModel.ProjectPlan;

namespace Zametek.ProjectPlan.CommandLine.Tests
{
    /// <summary>
    /// Tests for zpp serve's API when a request cannot be answered: each kind of problem it answers with, with the status
    /// that says why and the type that tells it from the others, what each lists and what none says - nothing of the
    /// server - and what every response, a problem or not, carries: its request's id.
    /// </summary>
    [Collection(ProgramExitCodeTests.CollectionName)]
    public class ProjectProblemsTests
        : IClassFixture<EngineFixture>, IAsyncLifetime
    {
        private const string c_ApiKey = @"s3cr3t-k3y";
        private const string c_StatusTypeBase = @"https://tools.ietf.org/html/rfc9110#section-";

        private static readonly Regex s_RequestId = new(@"^[0-9a-f]{32}$");

        private static readonly ServeLimits s_Limits = new();

        private readonly EngineFixture m_Engine;
        private RunningServer? m_Server;

        public ProjectProblemsTests(EngineFixture engine)
        {
            m_Engine = engine;
        }

        private RunningServer Server => m_Server ?? throw new InvalidOperationException();

        public async Task InitializeAsync()
        {
            m_Server = await RunningServer.StartAsync(m_Engine.JobRunner, new ServeSettings { Limits = s_Limits });
        }

        public async Task DisposeAsync()
        {
            if (m_Server is not null)
            {
                await m_Server.DisposeAsync();
            }
        }

        private static byte[] Asset(string filename)
        {
            return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, @"Assets", filename));
        }

        private static byte[] TwoScenarios()
        {
            return Asset(@"two-scenarios.zpp");
        }

        // The two scenarios' project, changed as the test needs it.
        private static byte[] TwoScenarios(Action<JObject> change)
        {
            JObject plan = JObject.Parse(Encoding.UTF8.GetString(TwoScenarios()));
            change(plan);
            return Encoding.UTF8.GetBytes(plan.ToString());
        }

        // The project that the first plan of the two scenarios' - an activity that depends on one that is not there - has
        // two kinds of error: and a cycle among two more.
        private static byte[] PlanWithTwoKindsOfError()
        {
            JObject plan = JObject.Parse(Encoding.UTF8.GetString(Asset(@"broken-dependency.zpp")));
            var activities = (JArray)plan[@"Files"]![0]![@"Scenario"]![@"DependentActivities"]!;

            foreach ((int id, int dependency) in new[] { (2, 3), (3, 2) })
            {
                JToken activity = activities[0].DeepClone();
                activity[@"Activity"]![@"Id"] = id;
                activity[@"Activity"]![@"Name"] = $@"Task {id}";
                activity[@"Dependencies"] = new JArray(dependency);
                activities.Add(activity);
            }

            return Encoding.UTF8.GetBytes(plan.ToString());
        }

        private async Task<(HttpResponseMessage Response, ProblemResponse Problem)> CompileAsync(
            byte[] plan,
            string filename = @"plan.zpp",
            CompileOptions? options = null,
            string part = @"project",
            string query = @"",
            RunningServer? server = null)
        {
            using var content = RunningServer.CompileContent(plan, filename, options, part);
            HttpResponseMessage response = await (server ?? Server).Client.PostAsync($@"/v1/projects/compile{query}", content);
            return (response, await RunningServer.ReadProblemAsync(response));
        }

        private async Task<(HttpResponseMessage Response, ProblemResponse Problem)> CompileJsonAsync(
            string optionsJson,
            string query = @"")
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            content.Add(new StringContent(optionsJson, Encoding.UTF8, @"application/json"), @"options");
            HttpResponseMessage response = await Server.Client.PostAsync($@"/v1/projects/compile{query}", content);
            return (response, await RunningServer.ReadProblemAsync(response));
        }

        private static string[] Where(ProblemResponse problem)
        {
            return [.. problem.Errors.ShouldNotBeNull().Select(x => $@"{x.Pointer ?? x.Parameter} {x.Code}")];
        }

        [Fact]
        public async Task Compile_Given_APlanThatDoesNotCompile_Then_UnprocessableListingTheCompilersErrors()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(Asset(@"broken-dependency.zpp"), @"broken-dependency.zpp");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.CompilationFailed));
            problem.Title.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeTitleCompilationFailed);
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeProjectHasACompilationError);
            ProblemError error = problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem();
            error.Pointer.ShouldBe(@"#/project");
            error.Code.ShouldBe(@"P0010");
            error.Detail.ShouldContain(@"999 is invalid but referenced by: 1");
            error.Detail.ShouldBe(error.Detail.TrimEnd());
            // Its lines end as everything the server says does, whatever system the compiler wrote them on.
            error.Detail.ShouldContain("\n");
            error.Detail.ShouldNotContain("\r");
            problem.Console.ShouldBeNull();
            problem.Metrics.ShouldBeNull();
            problem.Outputs.ShouldBeNull();
            problem.Warnings.ShouldBeNull();
        }

        [Fact]
        public async Task Compile_Given_AMaximumFinishDateBeforeTheStart_Then_TheProblemHasTheErrorAndTheWarning()
        {
            // The calendar gives the date day 0, and the activity, which takes time, cannot finish by it. C0010 names the
            // activity, and only the warning names the date (phase 3 of the zpp skill).
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(Asset(@"maximum-finish-date-before-start.zpp"), @"maximum-finish-date-before-start.zpp");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.CompilationFailed));
            Where(problem).ShouldBe([@"#/project C0010"]);
            problem.Warnings.ShouldNotBeNull().Select(x => $@"{x.Pointer} {x.Code}")
                .ShouldBe([@"#/project/Files/0/Scenario/DependentActivities/0/Activity/MaximumLatestFinishDateTime outOfRange"]);
        }

        [Fact]
        public async Task Compile_Given_APlanWithTwoKindsOfError_Then_ListsBothWithTheirCodes()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(PlanWithTwoKindsOfError());
            using HttpResponseMessage _ = response;

            problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeProjectHasCompilationErrors, 2));
            Where(problem).ShouldBe([@"#/project P0010", @"#/project P0020"]);
        }

        [Fact]
        public async Task Compile_Given_APlanThatDoesNotCompileAndTheConsole_Then_TheConsoleHasTheCompilersReportAndExitCode3()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(Asset(@"broken-dependency.zpp"), @"broken-dependency.zpp", query: @"?include=console");
            using HttpResponseMessage _ = response;

            ConsoleResponse console = problem.Console.ShouldNotBeNull();
            console.ExitCode.ShouldBe((int)ExitCode.CompilationErrors);
            JobTranscriptEntry entry = console.Transcript.ShouldHaveSingleItem();
            entry.Kind.ShouldBe(JobTranscriptKind.Display);
            entry.HasErrors.ShouldBeTrue();
            entry.Text.ShouldBe(console.StandardOutput[NewLineHelper.NewLine.Length..^NewLineHelper.NewLine.Length]);
        }

        [Fact]
        public async Task Compile_Given_AFileThatIsNotAProject_Then_UnprocessableSayingSoWithoutTheReadersWords()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(Encoding.UTF8.GetBytes(@"This is not a plan."), @"plan.zpp", query: @"?include=console");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ProjectNotReadable));
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeProjectNotReadable);
            ProblemError error = problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem();
            error.Pointer.ShouldBe(@"#/project");
            error.Code.ShouldBe(@"unreadable");
            error.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeProjectNotReadable);

            // What zpp prints is in the console, which the request asked for: the reader's words, as zpp has always said them.
            ConsoleResponse console = problem.Console.ShouldNotBeNull();
            console.ExitCode.ShouldBe((int)ExitCode.Failure);
            console.StandardError.ShouldNotBeNullOrWhiteSpace();
            console.Transcript.ShouldHaveSingleItem().Kind.ShouldBe(JobTranscriptKind.ErrorLine);
            problem.Detail.ShouldNotBeNull().ShouldNotContain(console.StandardError.Trim());
        }

        [Fact]
        public async Task Compile_Given_AFileThatIsNotAWorkbook_Then_UnprocessableNamingTheImport()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(Encoding.UTF8.GetBytes(@"This is not a workbook."), @"plan.xlsx", part: @"import");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ProjectNotReadable));
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeWorkbookNotReadable);
            Where(problem).ShouldBe([@"#/import unreadable"]);
        }

        // The load of the first four plans failed with an exception, and the answer was 500 (B8 of the stress test of
        // 0.11.0-beta.1). The last two loaded, and gave a result that the plan does not say (A5 and A7). The check before the
        // load gives each problem, with its place in the project.
        [Theory]
        [InlineData(@"no start", @"#/project/Files/0/Scenario/ProjectStart required")]
        [InlineData(@"a date in 9999", @"#/project/Files/0/Scenario/DependentActivities/0/Activity/MaximumLatestFinishDateTime outOfRange")]
        [InlineData(@"two resources with one id", @"#/project/Files/0/Scenario/ResourceSettings/Resources/2/Id duplicateId")]
        [InlineData(@"a mode that does not exist", @"#/project/Files/0/Scenario/DisplaySettings/NonWorkingDayMode notAllowed")]
        [InlineData(@"two activities with one id", @"#/project/Files/0/Scenario/DependentActivities/1/Activity/Id duplicateId")]
        [InlineData(@"no data", @"#/project/Files hasNoData")]
        public async Task Compile_Given_APlanThatTheCheckBeforeTheLoadRefuses_Then_UnprocessableWithThePlaceOfEachProblem(string change, string expected)
        {
            byte[] plan = TwoScenarios(project =>
            {
                var alpha = (JObject)project[@"Files"]![0]![@"Scenario"]!;
                switch (change)
                {
                    case @"no start":
                        alpha.Remove(@"ProjectStart");
                        break;
                    case @"a date in 9999":
                        alpha[@"DependentActivities"]![0]![@"Activity"]![@"MaximumLatestFinishDateTime"] = @"9999-12-31T00:00:00+00:00";
                        break;
                    case @"two resources with one id":
                        alpha[@"ResourceSettings"] = JObject.Parse(@"{ ""Resources"": [ { ""Id"": 1 }, { ""Id"": 2 }, { ""Id"": 1 } ] }");
                        break;
                    case @"a mode that does not exist":
                        alpha[@"DisplaySettings"]![@"NonWorkingDayMode"] = 7;
                        break;
                    case @"two activities with one id":
                        ((JArray)alpha[@"DependentActivities"]!).Add(JObject.Parse(@"{ ""Activity"": { ""Id"": 1, ""Duration"": 2 } }"));
                        break;
                    case @"no data":
                        project[@"Files"] = new JArray();
                        break;
                }
            });

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(plan, query: @"?include=console");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ProjectNotReadable));
            Where(problem).ShouldBe([expected]);
            problem.Console.ShouldNotBeNull().ExitCode.ShouldBe((int)ExitCode.Failure);
        }

        [Fact]
        public async Task Compile_Given_AMultipartBodyWithNoClosingBoundary_Then_BadRequestAndTheServerGoesOn()
        {
            // The reader of the parts threw an IOException, and the answer was 500 (B8 of the stress test of 0.11.0-beta.1).
            using ByteArrayContent content = RunningServer.RawMultipart(@"cut", closed: false, (@"project", @"plan.zpp", TwoScenarios()));
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/compile", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.MalformedRequest));
            Where(problem).ShouldBe([@"# invalidFormat"]);

            // The server answers the next request.
            using var next = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using HttpResponseMessage answer = await Server.Client.PostAsync(@"/v1/projects/compile", next);
            answer.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        [Fact]
        public async Task Compile_Given_TwoProjectParts_Then_UnprocessableNamingThePart()
        {
            // The server compiled the first part and ignored the second (C14 of the stress test of 0.11.0-beta.1). A second
            // part is probably a mistake of the client.
            using var content = RunningServer.CompileContent(TwoScenarios(), @"one.zpp");
            content.Add(new ByteArrayContent(TwoScenarios()), @"project", @"two.zpp");

            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/compile", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            Where(problem).ShouldBe([@"#/project notAllowed"]);
        }

        [Fact]
        public async Task ListScenarios_Given_AFileThatIsNotAProject_Then_Unprocessable()
        {
            using var content = RunningServer.CompileContent(Encoding.UTF8.GetBytes(@"This is not a plan."), @"plan.zpp");
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/scenarios", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ProjectNotReadable));
            Where(problem).ShouldBe([@"#/project unreadable"]);
        }

        [Theory]
        [InlineData(@"Gamma", @"notFound")]
        [InlineData(@"Alpha", @"ambiguous")]
        [InlineData(@"Beta", @"hasNoData")]
        public async Task Compile_Given_AScenarioThatCannotBeSelected_Then_UnprocessableSayingWhy(string selector, string code)
        {
            // Two scenarios named Alpha for the second, and the file of the second scenario gone for the third.
            byte[] plan = code switch
            {
                @"ambiguous" => TwoScenarios(x => x[@"Nodes"]![1]![@"Name"] = @"Alpha"),
                @"hasNoData" => TwoScenarios(x => ((JArray)x[@"Files"]!)[1].Remove()),
                _ => TwoScenarios(),
            };

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(
                plan,
                options: new CompileOptions { Scenario = selector },
                query: @"?include=console");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ScenarioNotSelectable));
            ProblemError error = problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem();
            error.Pointer.ShouldBe(@"#/options/scenario");
            error.Code.ShouldBe(code);
            error.Detail.ShouldContain(selector);
            problem.Detail.ShouldBe(error.Detail);
            problem.Console.ShouldNotBeNull().ExitCode.ShouldBe((int)ExitCode.Failure);
        }

        [Fact]
        public async Task Compile_Given_ACompilationThatRunsOutOfTime_Then_UnprocessableWithExitCode4()
        {
            await using FailingEngine engine = FailingEngine.WithACompilationThatRunsOutOfTime();
            await using RunningServer server = await RunningServer.StartAsync(engine.JobRunner);

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(TwoScenarios(), query: @"?include=console", server: server);
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.CompilationTimedOut));
            problem.Title.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeTitleCompilationTimedOut);
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeCompilationTimedOut);
            problem.Errors.ShouldBeNull();

            ConsoleResponse console = problem.Console.ShouldNotBeNull();
            console.ExitCode.ShouldBe((int)ExitCode.CompilationTimeout);
            console.StandardError.ShouldNotBeNullOrWhiteSpace();
        }

        [Fact]
        public async Task Compile_Given_AnOutputThatCannotBeProduced_Then_ServerErrorWithTheOthersAndTheMetrics()
        {
            await using FailingEngine engine = FailingEngine.WithAGanttChartThatCannotBeDrawn();
            await using RunningServer server = await RunningServer.StartAsync(engine.JobRunner);

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(
                TwoScenarios(),
                options: new CompileOptions
                {
                    Outputs = new OutputsOptions
                    {
                        Project = new ProjectOptions(),
                        GanttChart = new ChartOptions { Format = PlotExport.Png, Width = 100, Height = 100 },
                        ArrowGraph = new GraphOptions { Format = GraphExport.Svg },
                    },
                },
                server: server);
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.OutputFailed));
            problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeOutputFailed, @"gantt chart"));
            ProblemError error = problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem();
            error.Pointer.ShouldBe(@"#/options/outputs/ganttChart");
            error.Code.ShouldBe(@"failed");

            // What was produced, and the metrics, are in it as extension members.
            problem.Metrics.ShouldNotBeNull().NetworkDuration.ShouldBe(5);
            problem.Outputs.ShouldNotBeNull().Select(x => x.Kind).ShouldBe([JobOutput.Project, JobOutput.ArrowGraph]);
            problem.Outputs.ShouldAllBe(x => x.Content != null && x.Content.Length > 0);
            problem.Console.ShouldBeNull();
            problem.Warnings.ShouldBeNull();
        }

        [Fact]
        public async Task Compile_Given_AnOutputThatCannotBeProducedAndAConstraintDateBeforeTheStart_Then_TheProblemHasTheWarning()
        {
            // The project compiled, and so the problem has what the answer of a compile has: also its warnings.
            await using FailingEngine engine = FailingEngine.WithAGanttChartThatCannotBeDrawn();
            await using RunningServer server = await RunningServer.StartAsync(engine.JobRunner);
            JObject plan = JObject.Parse(Encoding.UTF8.GetString(TwoScenarios()));
            plan[@"Files"]![0]![@"Scenario"]![@"DependentActivities"]![0]![@"Activity"]![@"MinimumEarliestStartDateTime"] = @"2023-12-01T00:00:00+00:00";

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(
                Encoding.UTF8.GetBytes(plan.ToString()),
                options: new CompileOptions { Outputs = new OutputsOptions { GanttChart = new ChartOptions { Format = PlotExport.Png, Width = 100, Height = 100 } } },
                server: server);
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.OutputFailed));
            problem.Warnings.ShouldNotBeNull().Select(x => $@"{x.Pointer} {x.Code}")
                .ShouldBe([@"#/project/Files/0/Scenario/DependentActivities/0/Activity/MinimumEarliestStartDateTime outOfRange"]);
        }

        [Fact]
        public async Task Compile_Given_AnOutputThatCannotBeProducedAndTheConsole_Then_TheConsoleSaysSoWithExitCode1()
        {
            await using FailingEngine engine = FailingEngine.WithAGanttChartThatCannotBeDrawn();
            await using RunningServer server = await RunningServer.StartAsync(engine.JobRunner);

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(
                TwoScenarios(),
                options: new CompileOptions { Outputs = new OutputsOptions { GanttChart = new ChartOptions { Format = PlotExport.Png, Width = 100, Height = 100 } } },
                query: @"?include=console",
                server: server);
            using HttpResponseMessage _ = response;

            ConsoleResponse console = problem.Console.ShouldNotBeNull();
            console.ExitCode.ShouldBe((int)ExitCode.Failure);
            console.StandardError.ShouldNotBeNullOrWhiteSpace();
        }

        [Fact]
        public async Task Compile_Given_AFailureNobodyExpected_Then_ServerErrorThatSaysNothingOfIt()
        {
            await using FailingEngine engine = FailingEngine.ThatFailsUnexpectedly();
            await using RunningServer server = await RunningServer.StartAsync(engine.JobRunner);

            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using HttpResponseMessage response = await server.Client.PostAsync(@"/v1/projects/compile?include=console", content);
            string json = await response.Content.ReadAsStringAsync();
            ProblemResponse problem = JsonSerializer.Deserialize<ProblemResponse>(json, ProjectEndpoints.JsonOptions).ShouldNotBeNull();

            response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.UnexpectedError));
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeUnexpectedError);
            problem.Errors.ShouldBeNull();

            // Not what the exception says, nor its type, nor the path it names - not even in the console, which says only that
            // the server failed, and which request it was.
            json.ShouldNotContain(FailingEngine.Secret);
            json.ShouldNotContain(@"InvalidOperationException");
            ConsoleResponse console = problem.Console.ShouldNotBeNull();
            console.ExitCode.ShouldBe((int)ExitCode.Failure);
            console.StandardError.ShouldContain(problem.TraceId);
        }

        [Fact]
        public async Task Compile_Given_AFailureNobodyExpectedOnAListing_Then_ServerError()
        {
            await using FailingEngine engine = FailingEngine.ThatFailsUnexpectedly();
            await using RunningServer server = await RunningServer.StartAsync(engine.JobRunner);

            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using HttpResponseMessage response = await server.Client.PostAsync(@"/v1/projects/scenarios", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.UnexpectedError));
        }

        [Fact]
        public async Task Compile_Given_AJobThatRunsOutOfTime_Then_ServiceUnavailableAndToldToWait()
        {
            // A limit of no time at all is one no job can keep to. The time of a job starts before the server reads the body
            // of the request, and so the server stops the request there.
            await using RunningServer server = await RunningServer.StartAsync(
                m_Engine.JobRunner,
                new ServeSettings { Limits = s_Limits with { JobTimeoutSeconds = 0 } });

            (HttpResponseMessage compile, ProblemResponse compileProblem) = await CompileAsync(TwoScenarios(), server: server);
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using HttpResponseMessage scenarios = await server.Client.PostAsync(@"/v1/projects/scenarios", content);
            ProblemResponse scenariosProblem = await RunningServer.ReadProblemAsync(scenarios);
            using HttpResponseMessage _ = compile;

            foreach ((HttpResponseMessage response, ProblemResponse problem) in new[] { (compile, compileProblem), (scenarios, scenariosProblem) })
            {
                response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
                response.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(TimeSpan.FromSeconds(JobServer.RetryAfterSeconds));
                problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.JobTimeout));
                problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeUploadTimedOut, 0));

                // The job reads no more of the body, and so the server closes the connection after the answer. The answer
                // says so, and the client sends its next request on a new connection. Without it, the client sent the next
                // request on the connection that the server closed, and it got no answer.
                response.Headers.ConnectionClose.ShouldBe(true);
            }
        }

        // A custom calendar with 1,000 holidays FREQ=DAILY and no end held a job for minutes in its load. The calendar reads
        // each rule for each range of 30 days that it counts, from the start of the rule, and with no working day it counts on
        // to the end of each run of days off. The time limit of a job did not stop the load (from the review of the branch:
        // more than 3 minutes on 2026-11-24). The calendar now stops at the time limit of the job, and so does the load.
        [Fact]
        public async Task Compile_Given_ALoadThatRunsOutOfTime_Then_ServiceUnavailableInTheTimeOfTheJob()
        {
            await using RunningServer server = await RunningServer.StartAsync(
                m_Engine.JobRunner,
                new ServeSettings { Limits = s_Limits with { JobTimeoutSeconds = 2 } });
            byte[] plan = TwoScenarios(x =>
            {
                foreach (JToken file in (JArray)x[@"Files"]!)
                {
                    JToken scenario = file[@"Scenario"]!;

                    // The load counts the finish of the metrics in the file, and so their duration makes the count long.
                    foreach (JToken activity in (JArray)scenario[@"DependentActivities"]!)
                    {
                        activity[@"Activity"]![@"Duration"] = 100;
                    }

                    scenario[@"Metrics"] ??= new JObject();
                    scenario[@"Metrics"]![@"Network"] = new JObject { [@"Duration"] = 100 };
                    scenario[@"DisplaySettings"] ??= new JObject();
                    scenario[@"DisplaySettings"]![@"NonWorkingDayMode"] = 2;
                    scenario[@"HolidaySettings"] = new JObject
                    {
                        [@"Holidays"] = new JArray(Enumerable.Range(1, HolidayRuleCheck.MaximumHolidayCount).Select(id => new JObject
                        {
                            [@"Id"] = id,
                            [@"Name"] = $@"Day {id}",
                            [@"RecurrencePattern"] = @"FREQ=DAILY",
                        })),
                    };
                }
            });
            var watch = System.Diagnostics.Stopwatch.StartNew();

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(plan, server: server).WaitAsync(TimeSpan.FromMinutes(1));
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.JobTimeout));
            problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeJobTimedOut, 2));
            watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
        }

        // The longest time limit of a job is one that the server can start its timers for: the one of each job, and the
        // one of its stop, which lets the jobs that run finish in that time.
        [Fact]
        public async Task Post_Given_TheLongestTimeOfAJob_Then_TheJobsRun()
        {
            RunningServer server = await RunningServer.StartAsync(
                m_Engine.JobRunner,
                new ServeSettings { Limits = s_Limits with { JobTimeoutSeconds = ServeLimits.MaximumJobTimeoutSeconds } });

            await using (server)
            {
                using var compileContent = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
                using HttpResponseMessage compile = await server.Client.PostAsync(@"/v1/projects/compile", compileContent);
                using var scenariosContent = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
                using HttpResponseMessage scenarios = await server.Client.PostAsync(@"/v1/projects/scenarios", scenariosContent);

                compile.StatusCode.ShouldBe(HttpStatusCode.OK);
                scenarios.StatusCode.ShouldBe(HttpStatusCode.OK);
            }
        }

        // A client that sends its body slowly holds a place of a job. The time limit of a job starts before the server
        // reads the body. Thus, the server stops the request after that time, and the place is free again.
        [Theory]
        [InlineData(@"/v1/projects/compile")]
        [InlineData(@"/v1/projects/scenarios")]
        public async Task Post_Given_ABodyThatDoesNotArrive_Then_TheTimeLimitOfAJobStopsTheRequestAndItsPlaceIsFree(string path)
        {
            await using RunningServer server = await RunningServer.StartAsync(
                m_Engine.JobRunner,
                new ServeSettings { Limits = s_Limits with { JobTimeoutSeconds = 3, MaxJobs = 1, MaxQueue = 0 } });
            var address = new Uri(server.Address);
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(address.Host, address.Port);
            NetworkStream stream = tcp.GetStream();

            // The start of a request of 100,000 bytes: its head, and the first bytes of its one part. No more bytes come.
            string start =
                $"POST {path} HTTP/1.1\r\nHost: {address.Authority}\r\nAccept: application/json\r\n"
                + "Content-Type: multipart/form-data; boundary=x\r\nContent-Length: 100000\r\n\r\n"
                + "--x\r\nContent-Disposition: form-data; name=\"project\"; filename=\"plan.zpp\"\r\n\r\n{";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(start));

            // The answer comes while the body is not complete. Without the time limit, the server waits for the body.
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var answer = new StringBuilder();
            var buffer = new byte[8192];

            // The server closes the connection after its answer, because the rest of the body did not come.
            try
            {
                while (true)
                {
                    int read = await stream.ReadAsync(buffer, limit.Token);

                    if (read == 0)
                    {
                        break;
                    }

                    answer.Append(Encoding.UTF8.GetString(buffer, 0, read));
                }
            }
            catch (IOException)
            {
            }

            answer.ToString().ShouldStartWith(@"HTTP/1.1 503");
            answer.ToString().ShouldContain(@"Retry-After: 5");
            answer.ToString().ShouldContain(ProblemHelper.GetType(ProblemKind.JobTimeout));
            answer.ToString().ShouldContain(string.Format(Resource.ProjectPlan.Messages.Message_ServeUploadTimedOut, 3));
            answer.ToString().ShouldContain("\r\nConnection: close\r\n");

            // The server has one place for a job and no queue: the next request gets that place.
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using HttpResponseMessage next = await server.Client.PostAsync(@"/v1/projects/scenarios", content);

            next.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        [Fact]
        public async Task Compile_Given_ABodyThatIsNotMultipart_Then_UnsupportedMediaType()
        {
            using var content = new StringContent(@"{}", Encoding.UTF8, @"application/json");
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/compile", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
            problem.Type.ShouldBe($@"{c_StatusTypeBase}15.5.16");
            problem.Title.ShouldBe(@"Unsupported Media Type");
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeRequestNotMultipartCompile);
        }

        [Fact]
        public async Task ListScenarios_Given_ABodyThatIsNotMultipart_Then_UnsupportedMediaType()
        {
            using var content = new StringContent(@"{}", Encoding.UTF8, @"application/json");
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/scenarios", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeRequestNotMultipartScenarios);
        }

        // A form that is not multipart is a form for the framework too, but the operations take only multipart/form-data.
        [Theory]
        [InlineData(@"/v1/projects/compile")]
        [InlineData(@"/v1/projects/scenarios")]
        public async Task Post_Given_AFormThatIsNotMultipart_Then_UnsupportedMediaType(string path)
        {
            using var content = new FormUrlEncodedContent([new KeyValuePair<string, string>(@"project", @"{}")]);
            using HttpResponseMessage response = await Server.Client.PostAsync(path, content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
            problem.Detail.ShouldBe(path.EndsWith(@"/compile", StringComparison.Ordinal)
                ? Resource.ProjectPlan.Messages.Message_ServeRequestNotMultipartCompile
                : Resource.ProjectPlan.Messages.Message_ServeRequestNotMultipartScenarios);
        }

        // The case of the letters of a media type is not important (RFC 9110).
        [Fact]
        public async Task ListScenarios_Given_MultipartInCapitals_Then_TheScenarios()
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            content.Headers.ContentType!.MediaType = @"Multipart/Form-Data";
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/scenarios", content);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // The server reads a body of application/x-www-form-urlencoded with a reader that the time limit of a job cannot
        // stop. Thus, it refuses such a request before it reads the body, and the request does not hold a place of a job
        // while its body arrives.
        [Theory]
        [InlineData(@"/v1/projects/compile")]
        [InlineData(@"/v1/projects/scenarios")]
        public async Task Post_Given_AFormThatIsNotMultipartAndABodyThatDoesNotArrive_Then_UnsupportedMediaTypeAtOnce(string path)
        {
            var address = new Uri(Server.Address);
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(address.Host, address.Port);
            NetworkStream stream = tcp.GetStream();

            // The start of a request of 100,000 bytes: its head, and the first bytes of its body. No more bytes come.
            string start =
                $"POST {path} HTTP/1.1\r\nHost: {address.Authority}\r\nAccept: application/json\r\n"
                + "Content-Type: application/x-www-form-urlencoded\r\nContent-Length: 100000\r\n\r\nproject=";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(start));

            // The head of the answer comes while the body is not complete. The time limit of a job (2 minutes) is not
            // what answers.
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var answer = new StringBuilder();
            var buffer = new byte[8192];

            while (!answer.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                int read = await stream.ReadAsync(buffer, limit.Token);

                if (read == 0)
                {
                    break;
                }

                answer.Append(Encoding.UTF8.GetString(buffer, 0, read));
            }

            answer.ToString().ShouldStartWith(@"HTTP/1.1 415");
        }

        [Theory]
        [InlineData(@"/v1/projects/compile")]
        [InlineData(@"/v1/projects/scenarios")]
        public async Task Post_Given_AnAcceptThatNothingOfferedMeets_Then_NotAcceptable(string path)
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
            request.Headers.Accept.ParseAdd(@"text/html");
            using HttpResponseMessage response = await Server.Client.SendAsync(request);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.NotAcceptable);
            problem.Type.ShouldBe($@"{c_StatusTypeBase}15.5.7");
            problem.Detail.ShouldStartWith(@"The server can answer as application/json");
        }

        [Fact]
        public async Task ListScenarios_Given_ThatAZipIsAskedFor_Then_NotAcceptable()
        {
            // A listing is JSON only.
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using var request = new HttpRequestMessage(HttpMethod.Post, @"/v1/projects/scenarios") { Content = content };
            request.Headers.Accept.ParseAdd(@"application/zip");
            using HttpResponseMessage response = await Server.Client.SendAsync(request);

            response.StatusCode.ShouldBe(HttpStatusCode.NotAcceptable);
        }

        [Fact]
        public async Task Compile_Given_ARequestLargerThanTheLimit_Then_PayloadTooLarge()
        {
            await using RunningServer server = await RunningServer.StartAsync(m_Engine.JobRunner, new ServeSettings { Limits = s_Limits with { MaxUploadMegabytes = 1 } });

            // Asking to continue first, so that the server answers before the request is sent in full.
            using var request = new HttpRequestMessage(HttpMethod.Post, @"/v1/projects/compile")
            {
                Content = RunningServer.CompileContent(new byte[2 * 1024 * 1024], @"large.zpp"),
            };
            request.Headers.ExpectContinue = true;
            using HttpResponseMessage response = await server.Client.SendAsync(request);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
            problem.Type.ShouldBe($@"{c_StatusTypeBase}15.5.14");
            problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeRequestTooLarge, 1));
        }

        [Fact]
        public async Task Compile_Given_OptionsLargerThanOptionsAre_Then_PayloadTooLarge()
        {
            string options = $@"{{""scenario"":""{new string('x', CompileOptionsHelper.MaxOptionsBytes)}""}}";

            (HttpResponseMessage response, ProblemResponse problem) = await CompileJsonAsync(options);
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
            Where(problem).ShouldBe([@"#/options tooLarge"]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Compile_Given_OptionsOfExactlyTheLargestSize_Then_ReadThemAndOneByteMoreIsTooLarge(bool asFile)
        {
            // {"scenario":""} is 15 bytes before the name that fills it to the size: a scenario that is not there, which is
            // a problem for the job to find, and not for the request to be refused for.
            string Options(int bytes) => $@"{{""scenario"":""{new string('x', bytes - 15)}""}}";

            async Task<HttpResponseMessage> PostAsync(string options)
            {
                using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");

                if (asFile)
                {
                    content.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(options)), @"options", @"options.json");
                }
                else
                {
                    content.Add(new StringContent(options, Encoding.UTF8, @"application/json"), @"options");
                }

                return await Server.Client.PostAsync(@"/v1/projects/compile", content);
            }

            using HttpResponseMessage atTheLimit = await PostAsync(Options(CompileOptionsHelper.MaxOptionsBytes));
            using HttpResponseMessage overTheLimit = await PostAsync(Options(CompileOptionsHelper.MaxOptionsBytes + 1));

            atTheLimit.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await RunningServer.ReadProblemAsync(atTheLimit)).Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ScenarioNotSelectable));
            overTheLimit.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
            Where(await RunningServer.ReadProblemAsync(overTheLimit)).ShouldBe([@"#/options tooLarge"]);
        }

        [Fact]
        public async Task Compile_Given_NoProject_Then_UnprocessableNamingThePartThatIsRequired()
        {
            using var content = new MultipartFormDataContent { { new StringContent(@"{}", Encoding.UTF8, @"application/json"), @"options" } };
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/compile", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ValidationFailed));
            problem.Title.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeTitleValidationFailed);
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeRequestHasAProblem);
            ProblemError error = problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem();
            error.Pointer.ShouldBe(@"#/project");
            error.Code.ShouldBe(@"required");
            error.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeErrorProjectRequired);
        }

        [Fact]
        public async Task Compile_Given_BothAProjectAndAnImport_Then_Unprocessable()
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            content.Add(new ByteArrayContent(TwoScenarios()), @"import", @"plan.xlsx");
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/compile", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            Where(problem).ShouldBe([@"#/import notAllowed"]);
        }

        [Fact]
        public async Task Compile_Given_AProjectThatIsAFieldAndNotAFile_Then_Unprocessable()
        {
            using var content = new MultipartFormDataContent { { new StringContent(@"{}"), @"project" } };
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/compile", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            Where(problem).ShouldBe([@"#/project wrongType"]);
        }

        [Fact]
        public async Task Compile_Given_APartTheEndpointDoesNotTake_Then_Unprocessable()
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            content.Add(new StringContent(@"red"), @"colour");
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/compile", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            Where(problem).ShouldBe([@"#/colour unknownProperty"]);
            problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem().Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeErrorPartNotKnown, @"colour"));
        }

        [Fact]
        public async Task ListScenarios_Given_PartsOtherThanTheProject_Then_UnprocessableNamingEach()
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp", new CompileOptions { Scenario = @"Beta" });
            content.Add(new ByteArrayContent(TwoScenarios()), @"import", @"plan.xlsx");
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/scenarios", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            Where(problem).ShouldBe([@"#/options unknownProperty", @"#/import unknownProperty"], ignoreOrder: true);
        }

        [Fact]
        public async Task ListScenarios_Given_NoProject_Then_Unprocessable()
        {
            using var content = new MultipartFormDataContent { { new StringContent(@"x"), @"colour" } };
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/scenarios", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            Where(problem).ShouldBe([@"#/colour unknownProperty", @"#/project required"], ignoreOrder: true);
            problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeRequestHasProblems, 2));
        }

        [Fact]
        public async Task Compile_Given_APlanWithoutAName_Then_UnprocessableBecauseItsOutputsAreNamedAfterIt()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(TwoScenarios(), @".zpp");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            Where(problem).ShouldBe([@"#/project required"]);
            problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem().Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeErrorFileNeedsName);
        }

        [Theory]
        [InlineData(@"plan.mpp")]
        [InlineData(@"plan.xml")]
        [InlineData(@"plan.csv")]
        public async Task Compile_Given_AnImportThatIsNotAWorkbook_Then_UnsupportedMediaType(string filename)
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(TwoScenarios(), filename, part: @"import");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
            problem.Type.ShouldBe($@"{c_StatusTypeBase}15.5.16");
            problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeCannotImport, filename));
            Where(problem).ShouldBe([@"#/import unsupportedFormat"]);
        }

        [Fact]
        public async Task Compile_Given_AnImportWithAPathThatIsNotAWorkbook_Then_TheDetailNamesTheFileAlone()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(TwoScenarios(), @"some/where/else/plan.mpp", part: @"import");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
            problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeCannotImport, @"plan.mpp"));
            problem.Detail.ShouldNotBeNull().ShouldNotContain(@"where");
        }

        [Fact]
        public async Task Compile_Given_ASeveralProblemsInTheOptions_Then_UnprocessableListingEveryOne()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileJsonAsync(
                @"{""compileTimeout"":""PT0S"",""outputs"":{""ganttChart"":{""format"":""png"",""width"":99999,""height"":600},""ev"":{}},""colour"":""red""}");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ValidationFailed));
            problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeRequestHasProblems, 4));
            Where(problem).ShouldBe(
            [
                @"#/options/compileTimeout outOfRange",
                @"#/options/outputs/ganttChart/width outOfRange",
                @"#/options/outputs/ev unknownProperty",
                @"#/options/colour unknownProperty",
            ]);

            // Not the parser's words, which name the server's types.
            string[] details = [.. problem.Errors.ShouldNotBeNull().Select(x => x.Detail)];
            details.ShouldAllBe(x => !x.Contains(@"Zametek") && !x.Contains(@".NET") && !x.Contains(@"System."));
            details[1].ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeErrorPixelsOutOfRange, s_Limits.MaxChartWidth));
        }

        [Theory]
        [InlineData(@"{")]
        [InlineData(@"")]
        [InlineData(@"not json")]
        public async Task Compile_Given_OptionsThatAreNotJson_Then_BadRequest(string options)
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileJsonAsync(options);
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.MalformedRequest));
            problem.Title.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeTitleMalformedRequest);
            Where(problem).ShouldBe([@"#/options invalidFormat"]);
            problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem().Detail.ShouldStartWith(@"must be valid JSON (line 1, position ");
        }

        [Fact]
        public async Task Compile_Given_AScenarioAndAnImport_Then_UnprocessableBecauseOnlyAProjectHasScenarios()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(
                TwoScenarios(),
                @"plan.xlsx",
                new CompileOptions { Scenario = @"Beta" },
                @"import");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            Where(problem).ShouldBe([@"#/options/scenario notAllowedWithImport"]);
        }

        [Fact]
        public async Task Compile_Given_ThatAnIncludeIsNotOneTheAnswerHas_Then_BadRequestNamingTheParameter()
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using HttpResponseMessage response = await Server.Client.PostAsync(@"/v1/projects/compile?include=console,metrics", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.MalformedRequest));
            ProblemError error = problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem();
            error.Parameter.ShouldBe(@"include");
            error.Pointer.ShouldBeNull();
            error.Code.ShouldBe(@"notAllowed");
            error.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeErrorIncludeNotKnown, @"metrics"));
        }

        [Theory]
        [InlineData(@"?include=Console", @"Console")]
        [InlineData(@"?include=CONSOLE", @"CONSOLE")]
        [InlineData(@"?include=console,Console", @"Console")]
        public async Task Compile_Given_AnIncludeInAnotherCaseThanTheAnswerHas_Then_BadRequestBecauseValuesAreMatchedAsWritten(string query, string value)
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using HttpResponseMessage response = await Server.Client.PostAsync($@"/v1/projects/compile{query}", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            ProblemError error = problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem();
            error.Parameter.ShouldBe(@"include");
            error.Code.ShouldBe(@"notAllowed");
            error.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeErrorIncludeNotKnown, value));
        }

        [Theory]
        [InlineData(@"?limit=5", @"limit")]
        [InlineData(@"?Include=console", @"Include")]
        [InlineData(@"?fields=metrics", @"fields")]
        public async Task Compile_Given_AParameterTheEndpointDoesNotTake_Then_BadRequestSoThatAMisspeltOneIsNotIgnored(string query, string parameter)
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using HttpResponseMessage response = await Server.Client.PostAsync($@"/v1/projects/compile{query}", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            Where(problem).ShouldBe([$@"{parameter} unknownProperty"]);
        }

        [Fact]
        public async Task Compile_Given_ProblemsOfBothKinds_Then_BadRequestStillListingThemAll()
        {
            // A parameter that is wrong - which a client cannot mend by changing what it says - and options that are not
            // valid: the more general of the two statuses, and every problem.
            (HttpResponseMessage response, ProblemResponse problem) = await CompileJsonAsync(
                @"{""baseTheme"":""Sepia"",""now"":""yesterday""}",
                @"?include=everything");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.MalformedRequest));
            problem.Detail.ShouldBe(string.Format(Resource.ProjectPlan.Messages.Message_ServeRequestHasProblems, 3));
            Where(problem).ShouldBe([@"include notAllowed", @"#/options/baseTheme notAllowed", @"#/options/now invalidFormat"]);
        }

        [Fact]
        public async Task Compile_Given_OptionsInTheWrongCase_Then_UnprocessableBecauseNamesAndValuesAreMatchedAsWritten()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileJsonAsync(@"{""Scenario"":""Beta"",""baseTheme"":""Dark""}");
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            Where(problem).ShouldBe([@"#/options/Scenario unknownProperty", @"#/options/baseTheme notAllowed"]);
        }

        [Fact]
        public async Task Post_Given_NoKey_Then_UnauthorizedAsAProblem()
        {
            await using RunningServer server = await RunningServer.StartAsync(m_Engine.JobRunner, new ServeSettings { ApiKey = c_ApiKey });

            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            using HttpResponseMessage response = await server.Client.PostAsync(@"/v1/projects/compile", content);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            response.Headers.WwwAuthenticate.ShouldHaveSingleItem().Scheme.ShouldBe(@"Bearer");
            problem.Type.ShouldBe($@"{c_StatusTypeBase}15.5.2");
            problem.Title.ShouldBe(@"Unauthorized");
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeApiKeyRequired);
        }

        [Fact]
        public async Task Get_Given_APathThatIsNotOne_Then_NotFoundAsAProblem()
        {
            using HttpResponseMessage response = await Server.Client.GetAsync(@"/v1/nothing");
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            problem.Type.ShouldBe($@"{c_StatusTypeBase}15.5.5");
            problem.Title.ShouldBe(@"Not Found");
            problem.Detail.ShouldBeNull();
        }

        [Fact]
        public async Task Get_Given_AMethodThePathDoesNotTake_Then_MethodNotAllowedWithWhatItTakes()
        {
            using HttpResponseMessage response = await Server.Client.GetAsync(@"/v1/projects/compile");
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
            response.Content.Headers.Allow.ShouldBe([@"POST", @"OPTIONS"], ignoreOrder: true);
            problem.Type.ShouldBe($@"{c_StatusTypeBase}15.5.6");
        }

        [Fact]
        public async Task Every_Given_AnyResponse_Then_CarriesItsRequestIdAndNosniff()
        {
            // An answer, a problem, an unknown path, a method that is not taken, the server's own account of itself, and a
            // probe of its health.
            using HttpResponseMessage answer = await PostCompileAsync();
            using HttpResponseMessage problem = await Server.Client.PostAsync(@"/v1/projects/compile", new MultipartFormDataContent());
            using HttpResponseMessage notFound = await Server.Client.GetAsync(@"/v1/nothing");
            using HttpResponseMessage notAllowed = await Server.Client.GetAsync(@"/v1/projects/compile");
            using HttpResponseMessage info = await Server.Client.GetAsync(@"/v1/info");
            using HttpResponseMessage health = await Server.Client.GetAsync(@"/health/live");

            HttpResponseMessage[] responses = [answer, problem, notFound, notAllowed, info, health];
            string[] ids = [.. responses.Select(x => x.Headers.GetValues(ResponseHeadersMiddleware.RequestIdHeader).ShouldHaveSingleItem())];

            ids.ShouldAllBe(x => s_RequestId.IsMatch(x));
            ids.Distinct().Count().ShouldBe(ids.Length);
            responses.ShouldAllBe(x => x.Headers.GetValues(@"X-Content-Type-Options").Single() == @"nosniff");
            responses.ShouldAllBe(x => !x.Headers.Contains(@"Zpp-Job-Id"));
        }

        [Fact]
        public async Task Every_Given_AnAnswerFromTheApi_Then_IsNotToBeStored()
        {
            using HttpResponseMessage answer = await PostCompileAsync();
            using HttpResponseMessage problem = await Server.Client.PostAsync(@"/v1/projects/compile", new MultipartFormDataContent());
            using HttpResponseMessage notFound = await Server.Client.GetAsync(@"/v1/nothing");
            using HttpResponseMessage notAllowed = await Server.Client.GetAsync(@"/v1/projects/compile");

            foreach (HttpResponseMessage response in new[] { answer, problem, notFound, notAllowed })
            {
                response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
            }
        }

        [Fact]
        public async Task Every_Given_ATraceparent_Then_TheRequestKeepsItsTraceId()
        {
            const string traceId = @"4bf92f3577b34da6a3ce929d0e0e4736";
            using var content = new MultipartFormDataContent();
            using var request = new HttpRequestMessage(HttpMethod.Post, @"/v1/projects/compile") { Content = content };
            request.Headers.Add(@"traceparent", $@"00-{traceId}-00f067aa0ba902b7-01");
            using HttpResponseMessage response = await Server.Client.SendAsync(request);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            response.Headers.GetValues(ResponseHeadersMiddleware.RequestIdHeader).ShouldHaveSingleItem().ShouldBe(traceId);
            problem.TraceId.ShouldBe(traceId);
        }

        [Theory]
        [InlineData(@"garbage")]
        [InlineData(@"00-4bf92f3577b34da6a3ce929d0e0e4736-0000000000000000-01")]
        [InlineData(@"ff-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01")]
        public async Task Every_Given_ATraceparentThatIsNotValid_Then_TheRequestGetsATraceIdOfItsOwn(string traceparent)
        {
            using var content = new MultipartFormDataContent();
            using var request = new HttpRequestMessage(HttpMethod.Post, @"/v1/projects/compile") { Content = content };
            request.Headers.Add(@"traceparent", traceparent);
            using HttpResponseMessage response = await Server.Client.SendAsync(request);
            ProblemResponse problem = await RunningServer.ReadProblemAsync(response);

            string requestId = response.Headers.GetValues(ResponseHeadersMiddleware.RequestIdHeader).ShouldHaveSingleItem();
            requestId.ShouldMatch(s_RequestId.ToString());
            requestId.ShouldNotBe(@"4bf92f3577b34da6a3ce929d0e0e4736");
            problem.TraceId.ShouldBe(requestId);
        }

        private async Task<HttpResponseMessage> PostCompileAsync()
        {
            using var content = RunningServer.CompileContent(TwoScenarios(), @"two-scenarios.zpp");
            return await Server.Client.PostAsync(@"/v1/projects/compile", content);
        }
    }
}

using Shouldly;
using System.Net;
using Xunit;
using Zametek.Common.ProjectPlan;
using Zametek.Engine.ProjectPlan;
using Zametek.ViewModel.ProjectPlan;
using Zametek.ViewModel.ProjectPlan.Tests;
using static Zametek.ViewModel.ProjectPlan.Tests.XlsxCellSpec;

namespace Zametek.ProjectPlan.CommandLine.Tests
{
    /// <summary>
    /// Tests for zpp serve's answer to a workbook that has problems in its cells: the import is cancelled, and the problem that
    /// the server answers with lists each of them, with the place of each, up to a limit that it says.
    /// </summary>
    [Collection(ProgramExitCodeTests.CollectionName)]
    public class ProjectImportProblemsTests
        : IClassFixture<EngineFixture>, IAsyncLifetime
    {
        private const int c_Limit = 100;

        private static readonly string s_Activities = Resource.ProjectPlan.Reporting.Reporting_WorksheetActivities;

        private readonly EngineFixture m_Engine;
        private RunningServer? m_Server;

        public ProjectImportProblemsTests(EngineFixture engine)
        {
            m_Engine = engine;
        }

        public async Task InitializeAsync()
        {
            m_Server = await RunningServer.StartAsync(m_Engine.JobRunner);
        }

        public async Task DisposeAsync()
        {
            if (m_Server is not null)
            {
                await m_Server.DisposeAsync();
            }
        }

        // A workbook of activities, each with a Duration that is not a number.
        private static byte[] WorkbookWithProblems(int count) =>
            new XlsxPackageBuilder()
                .Sheet(s_Activities, s =>
                {
                    s.Row(1, ("A", TitleOf(nameof(ActivityModel.Id))), ("B", TitleOf(nameof(ActivityModel.Name))), ("C", TitleOf(nameof(ActivityModel.Duration))));

                    for (int i = 0; i < count; i++)
                    {
                        s.Row(i + 2, ("A", NumberOf(i + 1)), ("B", TextOf($@"Task {i + 1}")), ("C", TextOf(@"soon")));
                    }
                })
                .Build();

        private async Task<(HttpResponseMessage Response, ProblemResponse Problem)> CompileAsync(byte[] workbook)
        {
            using var content = RunningServer.CompileContent(workbook, @"plan.xlsx", null, @"import");
            HttpResponseMessage response = await m_Server!.Client.PostAsync(@"/v1/projects/compile?include=console", content);
            return (response, await RunningServer.ReadProblemAsync(response));
        }

        [Fact]
        public async Task Compile_Given_AWorkbookWithProblems_Then_UnprocessableWithAnErrorForEachProblem()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(WorkbookWithProblems(3));
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ProjectNotReadable));
            problem.Detail.ShouldBe(ImportIssueText.BuildHeader(3));

            // Each problem is an error at the import, with its kind as the code and its place in the words.
            problem.Errors.ShouldNotBeNull().Select(x => (x.Pointer, x.Code, x.Detail)).ShouldBe(
            [
                (@"#/import", ImportIssueCodes.NotAWholeNumber, @"Activities!C2 (Duration, Task 1): ""soon"" is not a whole number."),
                (@"#/import", ImportIssueCodes.NotAWholeNumber, @"Activities!C3 (Duration, Task 2): ""soon"" is not a whole number."),
                (@"#/import", ImportIssueCodes.NotAWholeNumber, @"Activities!C4 (Duration, Task 3): ""soon"" is not a whole number."),
            ]);

            // What zpp prints, and the exit code that it ends with.
            ConsoleResponse console = problem.Console.ShouldNotBeNull();
            console.ExitCode.ShouldBe((int)ExitCode.Failure);
            console.StandardOutput.ShouldBeEmpty();
            console.StandardError.TrimEnd().Split('\n').ShouldBe(
            [
                ImportIssueText.BuildHeader(3),
                @"Activities!C2 (Duration, Task 1): ""soon"" is not a whole number.",
                @"Activities!C3 (Duration, Task 2): ""soon"" is not a whole number.",
                @"Activities!C4 (Duration, Task 3): ""soon"" is not a whole number.",
            ]);
            console.Transcript.Count.ShouldBe(4);
            console.Transcript.ShouldAllBe(x => x.Kind == JobTranscriptKind.ErrorLine);
        }

        // The dates of an import get the checks that the dates of a project file get (PlanDateCheck). A workbook with the project
        // start 9999-12-31 ended zpp with exit code 1 and the text of a .NET exception (from the review of 0.11.0-beta.2).
        [Fact]
        public async Task Compile_Given_AProjectStartThatTheCalendarCannotCountFrom_Then_UnprocessableWithAnErrorAtItsCell()
        {
            byte[] workbook = new XlsxPackageBuilder()
                .Sheet(Resource.ProjectPlan.Reporting.Reporting_WorksheetGeneral, s => s
                    .Row(1, ("A", TitleOf(nameof(ProjectScenarioImportModel.ProjectStart))))
                    .Row(2, ("A", DateOf(new DateTime(9999, 12, 31)))))
                .Sheet(s_Activities, s => s
                    .Row(1, ("A", TitleOf(nameof(ActivityModel.Id))), ("B", TitleOf(nameof(ActivityModel.Duration))))
                    .Row(2, ("A", NumberOf(1.0)), ("B", NumberOf(3.0))))
                .Build();

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(workbook);
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ProjectNotReadable));
            problem.Detail.ShouldBe(ImportIssueText.BuildHeader(1));
            ProblemError error = problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem();
            error.Pointer.ShouldBe(@"#/import");
            error.Code.ShouldBe(ImportIssueCodes.OutOfRange);
            error.Detail.ShouldStartWith(@"General!A2 (ProjectStart): ");
            error.Detail.ShouldContain(@"1900-01-01");
            error.Detail.ShouldContain(@"2999-12-31");

            ConsoleResponse console = problem.Console.ShouldNotBeNull();
            console.ExitCode.ShouldBe((int)ExitCode.Failure);
            console.StandardError.TrimEnd().Split('\n').ShouldBe([ImportIssueText.BuildHeader(1), error.Detail]);
        }

        [Fact]
        public async Task Compile_Given_AConstraintDateTooFarFromTheStart_Then_UnprocessableWithAnErrorAtItsCell()
        {
            byte[] workbook = new XlsxPackageBuilder()
                .Sheet(Resource.ProjectPlan.Reporting.Reporting_WorksheetGeneral, s => s
                    .Row(1, ("A", TitleOf(nameof(ProjectScenarioImportModel.ProjectStart))))
                    .Row(2, ("A", DateOf(new DateTime(2026, 1, 5)))))
                .Sheet(s_Activities, s => s
                    .Row(1, ("A", TitleOf(nameof(ActivityModel.Id))), ("B", TitleOf(nameof(ActivityModel.Name))), ("C", TitleOf(nameof(ActivityModel.Duration))), ("D", TitleOf(nameof(ActivityModel.MinimumEarliestStartDateTime))))
                    .Row(2, ("A", NumberOf(1.0)), ("B", TextOf(@"Task 1")), ("C", NumberOf(3.0)), ("D", DateOf(new DateTime(9999, 12, 31)))))
                .Build();

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(workbook);
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            ProblemError error = problem.Errors.ShouldNotBeNull().ShouldHaveSingleItem();
            error.Code.ShouldBe(ImportIssueCodes.OutOfRange);
            error.Detail.ShouldStartWith(@"Activities!D2 (MinimumEarliestStartDateTime, Task 1): ");
            problem.Console.ShouldNotBeNull().ExitCode.ShouldBe((int)ExitCode.Failure);
        }

        // A workbook can have thousands of problems, and a response lists the first of them and says how many there are.
        [Fact]
        public async Task Compile_Given_ManyProblems_Then_TheErrorsAreTheFirstHundredAndTheDetailSaysSo()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(WorkbookWithProblems(c_Limit + 50));
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Detail.ShouldBe($@"{ImportIssueText.BuildHeader(c_Limit + 50)} {ImportIssueText.BuildListed(c_Limit)}");

            IReadOnlyList<ProblemError> errors = problem.Errors.ShouldNotBeNull();
            errors.Count.ShouldBe(c_Limit);
            errors[0].Detail.ShouldStartWith(@"Activities!C2 ");
            errors[^1].Detail.ShouldStartWith($@"Activities!C{c_Limit + 1} ");

            string[] lines = problem.Console.ShouldNotBeNull().StandardError.TrimEnd().Split('\n');
            lines.Length.ShouldBe(c_Limit + 2);
            lines[^1].ShouldBe(@"And 50 more.");
        }

        // A file that is not a workbook at all is the one problem that is not in a cell, and the answer to it is the one that it
        // has always been (see ProjectProblemsTests).
        [Fact]
        public async Task Compile_Given_AFileThatIsNotAWorkbook_Then_TheErrorIsUnreadableAndNotAProblemOfACell()
        {
            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(System.Text.Encoding.UTF8.GetBytes(@"This is not a workbook."));
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Detail.ShouldBe(Resource.ProjectPlan.Messages.Message_ServeWorkbookNotReadable);
            problem.Errors.ShouldNotBeNull().Select(x => (x.Pointer, x.Code)).ShouldBe([(@"#/import", @"unreadable")]);
        }

        // A workbook above a limit of the import: one error, and the import stops at once.
        [Fact]
        public async Task Compile_Given_AWorkbookWithMoreRowsThanTheImportReads_Then_UnprocessableWithOneError()
        {
            byte[] workbook = new XlsxPackageBuilder()
                .Sheet(s_Activities, s =>
                {
                    s.Row(1, ("A", TitleOf(nameof(ActivityModel.Id))));

                    for (int i = 0; i < 10_001; i++)
                    {
                        s.Row(i + 2, ("A", NumberOf(i + 1)));
                    }
                })
                .Build();

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(workbook);
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ProjectNotReadable));
            problem.Detail.ShouldBe(ImportIssueText.BuildHeader(1));
            problem.Errors.ShouldNotBeNull().Select(x => (x.Pointer, x.Code, x.Detail)).ShouldBe(
            [
                (@"#/import", ImportIssueCodes.TooManyRows, @"Activities: The sheet has more than 10,000 rows that hold a value. The import reads no sheet that has more."),
            ]);
            problem.Console.ShouldNotBeNull().ExitCode.ShouldBe((int)ExitCode.Failure);
        }

        // A formula with no kept result: one error at its cell, and the import stops at once. The import does not calculate
        // formulas, and thus the second formula is not a problem.
        [Fact]
        public async Task Compile_Given_AWorkbookWithFormulasThatHaveNoKeptResult_Then_UnprocessableWithOneErrorAtTheFirst()
        {
            byte[] workbook = new XlsxPackageBuilder()
                .Sheet(s_Activities, s => s
                    .Row(1, ("A", TitleOf(nameof(ActivityModel.Id))), ("B", TitleOf(nameof(ActivityModel.Duration))))
                    .Row(2, ("A", NumberOf(1)), ("B", FormulaOnly(@"2+3")))
                    .Row(3, ("A", NumberOf(2)), ("B", FormulaOnly(@"3+4"))))
                .Build();

            (HttpResponseMessage response, ProblemResponse problem) = await CompileAsync(workbook);
            using HttpResponseMessage _ = response;

            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            problem.Type.ShouldBe(ProblemHelper.GetType(ProblemKind.ProjectNotReadable));
            problem.Detail.ShouldBe(ImportIssueText.BuildHeader(1));
            problem.Errors.ShouldNotBeNull().Select(x => (x.Pointer, x.Code, x.Detail)).ShouldBe(
            [
                (@"#/import", ImportIssueCodes.FormulaWithoutResult, @"Activities!B2 (Duration): The cell holds a formula with no result in the file, and the import does not calculate formulas. Open the workbook in Excel and save it, or replace the formulas with their values."),
            ]);
            problem.Console.ShouldNotBeNull().ExitCode.ShouldBe((int)ExitCode.Failure);
        }
    }
}

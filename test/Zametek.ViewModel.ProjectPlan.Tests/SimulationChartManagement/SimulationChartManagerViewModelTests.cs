using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ReactiveUI;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Xunit;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;
using static Zametek.ViewModel.ProjectPlan.Tests.SequencerScopes;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// The panel that runs a simulation of the schedule: what a run finds, what it leaves alone, and when its
    /// result stops belonging to the plan.
    /// </summary>
    /// <remarks>
    /// The core is not started, so a test drives it explicitly (a scenario load compiles, the setters say what
    /// changed). The test about a plan that compiles again is the exception: it starts the core, so that a compile
    /// settles the outputs as it does in the application. The sample plan of the application has no estimates, so a
    /// copy of it is given an optimistic duration of 0.75 and a pessimistic duration of 1.6 times its duration.
    /// </remarks>
    public class SimulationChartManagerViewModelTests
    {
        private const int c_Iterations = 200;

        private static async Task<ProjectScenarioModel> LoadSampleWithEstimatesAsync()
        {
            ProjectScenarioModel scenario = await CoreViewModelFixture.LoadProjectScenarioAsync(@"sample_v0_6_1.zpp");

            return scenario with
            {
                DependentActivities =
                [
                    .. scenario.DependentActivities.Select(x => x with
                    {
                        Activity = x.Activity with
                        {
                            MostLikelyDuration = x.Activity.Duration,
                            OptimisticDuration = (int)Math.Round(x.Activity.Duration * 0.75, MidpointRounding.AwayFromZero),
                            PessimisticDuration = (int)Math.Round(x.Activity.Duration * 1.6, MidpointRounding.AwayFromZero),
                        },
                    }),
                ],
            };
        }

        // A panel over a core that holds the sample plan, compiled.
        private sealed class Harness
            : IDisposable
        {
            public CoreViewModel Core { get; }

            public RecordingDialogService Dialogs { get; }

            public SimulationChartManagerViewModel Panel { get; }

            private Harness(CoreViewModel core, RecordingDialogService dialogs, SimulationChartManagerViewModel panel)
            {
                Core = core;
                Dialogs = dialogs;
                Panel = panel;
            }

            public static async Task<Harness> MakeAsync(
                ProjectScenarioModel? scenario = null,
                IUIDispatcher? dispatcher = null,
                BaseTheme baseTheme = BaseTheme.Light,
                ILogger<SimulationChartManagerViewModel>? logger = null)
            {
                CoreViewModel core = CoreViewModelFixture.Create();
                core.BaseTheme = baseTheme;
                core.GraphSettings = CoreViewModelFixture.DefaultGraphSettings;
                core.ProcessProjectScenario(scenario ?? await LoadSampleWithEstimatesAsync(), Guid.NewGuid(), @"Test");
                core.RunCompile();

                var dialogs = new RecordingDialogService();
                var panel = new SimulationChartManagerViewModel(
                    core,
                    CoreViewModelFixture.CreateSettingService(),
                    dialogs,
                    new DateTimeCalculator(TimeProvider.System),
                    new ScottPlotImageExporter(),
                    dispatcher ?? CoreViewModelFixture.CreateUIDispatcher(),
                    logger ?? NullLogger<SimulationChartManagerViewModel>.Instance);

                return new Harness(core, dialogs, panel);
            }

            public void Dispose()
            {
                Panel.Dispose();
                Core.Dispose();
            }
        }

        // A logger that keeps the text of each line it is given.
        private sealed class ListLogger
            : ILogger<SimulationChartManagerViewModel>
        {
            public List<string> Lines { get; } = [];

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (Lines)
                {
                    Lines.Add(formatter(state, exception));
                }
            }
        }

        // A dialog service that remembers the errors it was asked to show, and answers a save dialog with a file, and a
        // question with yes or no. A question stays open while a test has a gate for it.
        internal sealed class RecordingDialogService
            : IDialogService
        {
            public List<string> Errors { get; } = [];

            public List<string> Infos { get; } = [];

            public string? SaveFilename { get; set; }

            public List<(string Title, string Message)> Questions { get; } = [];

            public bool Confirms { get; set; }

            public TaskCompletionSource<bool>? ConfirmationGate { get; set; }

            public object Parent { set { } }

            public Task ShowNotificationAsync(string title, string header, string message) => Task.CompletedTask;

            public Task ShowErrorAsync(string title, string header, string message)
            {
                Errors.Add(message);
                return Task.CompletedTask;
            }

            public Task ShowWarningAsync(string title, string header, string message) => Task.CompletedTask;

            public Task ShowInfoAsync(string title, string header, string message, bool showMainPageLink = false)
            {
                Infos.Add(message);
                return Task.CompletedTask;
            }

            public Task ShowInfoAsync(string title, string header, string message, double height, double width, bool showMainPageLink = false) => Task.CompletedTask;

            public Task<bool> ShowContextAsync(string title, string header, string message, object context) => Task.FromResult(false);

            public Task<bool> ShowContextAsync(string title, string header, string message, object context, double height, double width) => Task.FromResult(false);

            public Task<bool> ShowConfirmationAsync(string title, string header, string message)
            {
                Questions.Add((title, message));
                return ConfirmationGate?.Task ?? Task.FromResult(Confirms);
            }

            public Task<int> ShowChoiceAsync(string title, string header, string message, IReadOnlyList<string> choices) => Task.FromResult(-1);

            public Task<string?> ShowOpenFileDialogAsync(string initialDirectory, IList<IFileFilter> fileFilters) => Task.FromResult<string?>(null);

            public Task<string?> ShowSaveFileDialogAsync(string initialFilename, string initialDirectory, IList<IFileFilter> fileFilters) =>
                Task.FromResult(SaveFilename);
        }

        [Fact]
        public async Task RunSimulationAsync_Given_ACompiledPlan_Then_HasAResultThatTheTablesAndTheChartShow()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 7;

            await panel.RunSimulationAsync();

            harness.Dialogs.Errors.ShouldBeEmpty();
            panel.IsRunning.ShouldBeFalse();
            panel.HasResult.ShouldBeTrue();
            panel.Progress.ShouldBe(1.0);
            panel.Summary.ShouldNotBeNull();
            panel.Summary.IterationCount.ShouldBe(c_Iterations);
            panel.Summary.ValidIterationCount.ShouldBe(c_Iterations);
            panel.Summary.Mean.ShouldBeGreaterThan(0.0);
            panel.Statistics.ShouldNotBeEmpty();
            panel.Statistics.Select(x => x.Name).ShouldContain(Resource.ProjectPlan.Labels.Label_SimulationMean);
            panel.Paths.ShouldNotBeEmpty();
            panel.Activities.ShouldNotBeEmpty();
            panel.SimulationChartPlotModel.GetPlottables().ShouldNotBeEmpty();
            panel.StatusText.ShouldStartWith(Resource.ProjectPlan.Labels.Label_SimulationDone.Split('{')[0]);
        }

        [Fact]
        public async Task RunSimulationAsync_Given_ARun_Then_TheResultKeepsTheSeedTheDistributionAndTheShapeOfTheRun()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 7;
            panel.Distribution = DurationDistribution.ModifiedBetaPert;
            panel.ModifiedBetaShape = 6.5;

            await panel.RunSimulationAsync();

            harness.Dialogs.Errors.ShouldBeEmpty();
            SimulationSummaryModel summary = panel.Summary.ShouldNotBeNull();
            (summary.Seed, summary.Distribution, summary.ModifiedBetaShape).ShouldBe((7UL, DurationDistribution.ModifiedBetaPert, (double?)6.5));
            panel.Statistics[0].ShouldBe(new SimulationStatisticModel { Name = Resource.ProjectPlan.Labels.Label_SimulationSeed, Value = 7UL.ToString(System.Globalization.CultureInfo.CurrentCulture) });
            panel.Statistics[1].Name.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationDistribution);
            panel.Statistics[1].Value.ShouldBe(StringConverters.DurationDistributionValue(DurationDistribution.ModifiedBetaPert));
            panel.Statistics[2].Name.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationShape);
            panel.Statistics[2].Value.ShouldBe(6.5.ToString(System.Globalization.CultureInfo.CurrentCulture));
        }

        [Fact]
        public async Task RunSimulationAsync_Given_TheSamplePlan_Then_NoTwoPathsOfTheTableHaveTheSameActivities()
        {
            // In the sample plan, one resource does some activities in turn that the plan also ties through a milestone.
            // The library gives one path for each chain of activities, and not one for each kind of link at such a step
            // (Zametek.Maths.Graphs 4.0.1). Thus, the weight of a chain is not split, and the table shows each chain once.
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 7;

            await panel.RunSimulationAsync();

            harness.Dialogs.Errors.ShouldBeEmpty();
            string[] chains = [.. panel.Summary.ShouldNotBeNull().Paths.Select(x => x.IdLabel.Replace(@" ~> ", @" > ", StringComparison.Ordinal))];
            chains.ShouldNotBeEmpty();
            chains.Distinct(StringComparer.Ordinal).Count().ShouldBe(chains.Length, string.Join(Environment.NewLine, chains));
        }

        [Fact]
        public async Task RunSimulationAsync_Given_ADistributionWithoutAShapeValue_Then_TheResultHasNoShapeValue()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 7;
            panel.Distribution = DurationDistribution.Triangular;
            panel.ModifiedBetaShape = 6.5; // The setting always has one. The run does not use it.

            await panel.RunSimulationAsync();

            panel.Summary.ShouldNotBeNull().ModifiedBetaShape.ShouldBeNull();
            panel.Statistics.Select(x => x.Name).ShouldNotContain(Resource.ProjectPlan.Labels.Label_SimulationShape);
        }

        [Fact]
        public async Task Settings_Given_AChangeAfterTheRun_Then_TheResultStillSaysWhichValuesMadeIt()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 7;
            panel.Distribution = DurationDistribution.Triangular;
            await panel.RunSimulationAsync();

            panel.Seed = 99;
            panel.Distribution = DurationDistribution.Uniform;

            SimulationSummaryModel summary = harness.Core.SimulationSummary.ShouldNotBeNull();
            (summary.Seed, summary.Distribution).ShouldBe((7UL, DurationDistribution.Triangular));
            harness.Core.SimulationSettings.Seed.ShouldBe(99UL);
        }

        private sealed class CountingProgress
            : IProgress<int>
        {
            private readonly List<int> m_Reports = [];
            private readonly bool m_Throws;

            public CountingProgress(bool throws = false)
            {
                m_Throws = throws;
            }

            public IReadOnlyList<int> Reports
            {
                get
                {
                    lock (m_Reports)
                    {
                        return [.. m_Reports];
                    }
                }
            }

            public void Report(int value)
            {
                lock (m_Reports)
                {
                    m_Reports.Add(value);
                }

                if (m_Throws)
                {
                    throw new InvalidOperationException("The observer is broken.");
                }
            }
        }

        [Fact]
        public async Task RunSimulationWithSavedSeedAsync_Given_AnObserver_Then_IsToldHowManyIterationsHaveRunUpToAllOfThem()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = 2000;
            var progress = new CountingProgress();

            await panel.RunSimulationWithSavedSeedAsync(CancellationToken.None, progress);

            harness.Dialogs.Errors.ShouldBeEmpty();
            progress.Reports.ShouldNotBeEmpty();
            progress.Reports.ShouldAllBe(x => x >= 1 && x <= 2000);
            progress.Reports.Max().ShouldBe(2000);
        }

        [Fact]
        public async Task RunSimulationWithSavedSeedAsync_Given_AnObserverThatThrows_Then_TheRunStillFindsItsResult()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;

            await panel.RunSimulationWithSavedSeedAsync(CancellationToken.None, new CountingProgress(throws: true));

            harness.Dialogs.Errors.ShouldBeEmpty();
            panel.HasResult.ShouldBeTrue();
            panel.Summary.ShouldNotBeNull().ValidIterationCount.ShouldBe(c_Iterations);
        }

        [Fact]
        public async Task MaxDegreeOfParallelism_Given_NothingSet_Then_IsAllTheProcessors()
        {
            using Harness harness = await Harness.MakeAsync();

            harness.Panel.MaxDegreeOfParallelism.ShouldBe(-1);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-2)]
        public async Task MaxDegreeOfParallelism_Given_AValueThatIsNotValid_Then_Refuses(int threads)
        {
            using Harness harness = await Harness.MakeAsync();

            Should.Throw<ArgumentOutOfRangeException>(() => harness.Panel.MaxDegreeOfParallelism = threads);

            harness.Panel.MaxDegreeOfParallelism.ShouldBe(-1);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public async Task RunSimulationAsync_Given_ALimitOnTheThreads_Then_RunsWithThemAndFindsWhatItFindsWithAnyOther(int threads)
        {
            var logger = new ListLogger();
            using Harness limited = await Harness.MakeAsync(logger: logger);
            using Harness unlimited = await Harness.MakeAsync();

            foreach (SimulationChartManagerViewModel panel in new[] { limited.Panel, unlimited.Panel })
            {
                panel.Iterations = c_Iterations;
                panel.UseRandomSeed = false;
                panel.Seed = 5;
            }

            limited.Panel.MaxDegreeOfParallelism = threads;
            await limited.Panel.RunSimulationAsync();
            await unlimited.Panel.RunSimulationAsync();

            limited.Dialogs.Errors.ShouldBeEmpty();
            logger.Lines.ShouldContain(x => x.Contains($@"{threads} threads", System.StringComparison.Ordinal));

            // The result does not depend on the number of threads: the same numbers, the same paths and the same bins.
            SimulationSummaryModel one = limited.Panel.Summary.ShouldNotBeNull();
            SimulationSummaryModel other = unlimited.Panel.Summary.ShouldNotBeNull();
            (one.Mean, one.StandardDeviation, one.Minimum, one.Maximum).ShouldBe((other.Mean, other.StandardDeviation, other.Minimum, other.Maximum));
            one.Percentiles.ShouldBe(other.Percentiles);
            one.Paths.ShouldBe(other.Paths);
            one.Activities.ShouldBe(other.Activities);
            one.Bins.Select(x => (x.FirstFinishTime, x.Count, string.Join(',', x.PathGroupWeights)))
                .ShouldBe(other.Bins.Select(x => (x.FirstFinishTime, x.Count, string.Join(',', x.PathGroupWeights))));
        }

        [Theory]
        [InlineData(BaseTheme.Light)]
        [InlineData(BaseTheme.Dark)]
        public async Task SimulationChartPlotModel_Given_NoResultYet_Then_HasTheBackgroundOfTheTheme(BaseTheme theme)
        {
            // The first chart that the panel shows is one that was made before any result: it must have the theme already.
            using Harness harness = await Harness.MakeAsync(baseTheme: theme);
            var expected = theme == BaseTheme.Dark ? ColorHelper.ScottPlotDarkThemeBackgroundColor : ColorHelper.ScottPlotLightThemeBackgroundColor;

            harness.Panel.HasResult.ShouldBeFalse();
            harness.Panel.SimulationChartPlotModel.GetPlottables().ShouldBeEmpty();
            harness.Panel.SimulationChartPlotModel.FigureBackground.Color.ShouldBe(expected);
        }

        [Theory]
        [InlineData(BaseTheme.Light)]
        [InlineData(BaseTheme.Dark)]
        public async Task BuildSimulationChartPlotModel_Given_NoResult_Then_BuildsAnEmptyChartWithTheBackgroundOfTheTheme(BaseTheme theme)
        {
            using Harness harness = await Harness.MakeAsync(baseTheme: theme);
            var expected = theme == BaseTheme.Dark ? ColorHelper.ScottPlotDarkThemeBackgroundColor : ColorHelper.ScottPlotLightThemeBackgroundColor;
            ScottPlot.Plot before = harness.Panel.SimulationChartPlotModel;

            harness.Panel.BuildSimulationChartPlotModel();

            // A new chart took the place of the first, and it has the theme as well.
            harness.Panel.SimulationChartPlotModel.ShouldNotBeSameAs(before);
            harness.Panel.SimulationChartPlotModel.GetPlottables().ShouldBeEmpty();
            harness.Panel.SimulationChartPlotModel.FigureBackground.Color.ShouldBe(expected);
        }

        // A dispatcher that holds what it is given until it is told to run it, as the thread of the UI does.
        private sealed class QueueingUIDispatcher
            : IUIDispatcher
        {
            private readonly Queue<Action> m_Actions = new();
            private readonly object m_Lock = new();

            public int Pending
            {
                get
                {
                    lock (m_Lock)
                    {
                        return m_Actions.Count;
                    }
                }
            }

            public Task InvokeAsync(Action action)
            {
                action();
                return Task.CompletedTask;
            }

            public void Defer(Action action)
            {
                lock (m_Lock)
                {
                    m_Actions.Enqueue(action);
                }
            }

            public void RunAll()
            {
                while (true)
                {
                    Action action;
                    lock (m_Lock)
                    {
                        if (m_Actions.Count == 0)
                        {
                            return;
                        }
                        action = m_Actions.Dequeue();
                    }
                    action();
                }
            }
        }

        [Fact]
        public async Task ExportCsvFilesCommand_Given_TheResultIsClearedOnAnotherThread_Then_TheMenuItemIsToldOnTheUiThread()
        {
            // A project closes on a thread of the task pool, and it clears the result there. A menu item that is open handles
            // CanExecuteChanged, and it is owned by the UI thread: it threw "The calling thread cannot access this object
            // because a different thread owns it". The state of the command goes to the dispatcher, and the command raises
            // the event there.
            var dispatcher = new QueueingUIDispatcher();
            using Harness harness = await Harness.MakeAsync(dispatcher: dispatcher);
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            await panel.RunSimulationAsync();
            dispatcher.RunAll();
            ICommand command = panel.ExportCsvFilesCommand;
            command.CanExecute(null).ShouldBeTrue();
            var raisedOn = new List<int>();
            command.CanExecuteChanged += (_, _) =>
            {
                lock (raisedOn)
                {
                    raisedOn.Add(Environment.CurrentManagedThreadId);
                }
            };

            await Task.Run(harness.Core.ResetProjectScenario);

            panel.HasResult.ShouldBeFalse();
            lock (raisedOn)
            {
                raisedOn.ShouldBeEmpty();
            }
            dispatcher.Pending.ShouldBeGreaterThan(0);

            int uiThread = Environment.CurrentManagedThreadId;
            dispatcher.RunAll();

            lock (raisedOn)
            {
                raisedOn.ShouldNotBeEmpty();
                raisedOn.ShouldAllBe(x => x == uiThread);
            }
            command.CanExecute(null).ShouldBeFalse();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_ARunOnAnotherThread_Then_TheButtonsAreToldOnTheUiThread()
        {
            // The same for the buttons of the dock "Simulation": a run that starts and ends on a thread of the pool changes
            // IsRunning there, and with it what the buttons Run and Cancel can do.
            var dispatcher = new QueueingUIDispatcher();
            using Harness harness = await Harness.MakeAsync(dispatcher: dispatcher);
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            dispatcher.RunAll();
            var raisedOn = new List<int>();

            void Record(object? sender, EventArgs e)
            {
                lock (raisedOn)
                {
                    raisedOn.Add(Environment.CurrentManagedThreadId);
                }
            }

            panel.RunSimulationCommand.CanExecuteChanged += Record;
            panel.CancelSimulationCommand.CanExecuteChanged += Record;

            await Task.Run(() => panel.RunSimulationAsync());

            lock (raisedOn)
            {
                raisedOn.ShouldBeEmpty();
            }

            int uiThread = Environment.CurrentManagedThreadId;
            dispatcher.RunAll();

            lock (raisedOn)
            {
                raisedOn.ShouldAllBe(x => x == uiThread);
            }

            // The run is over: Run can run and Cancel cannot.
            panel.RunSimulationCommand.CanExecute(null).ShouldBeTrue();
            panel.CancelSimulationCommand.CanExecute(null).ShouldBeFalse();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_AUIThread_Then_EverythingThatIsBoundIsChangedThereAndInOrder()
        {
            // The progress comes from the threads of the simulation, and a control can be changed only on the thread
            // of the UI. What a run changes for the UI is handed to that thread, and the last word stays the last.
            var dispatcher = new QueueingUIDispatcher();
            using Harness harness = await Harness.MakeAsync(dispatcher: dispatcher);
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 6;
            string before = panel.StatusText;
            IReadOnlyList<SimulationStatisticModel> statisticsBefore = panel.Statistics;
            var changed = new List<string>();
            panel.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

            await panel.RunSimulationAsync();

            // The run is over, and none of what the UI shows has changed.
            panel.HasResult.ShouldBeTrue();
            dispatcher.Pending.ShouldBeGreaterThan(0);
            panel.StatusText.ShouldBe(before);
            panel.Statistics.ShouldBeSameAs(statisticsBefore);
            changed.ShouldNotContain(nameof(SimulationChartManagerViewModel.StatusText));
            changed.ShouldNotContain(nameof(SimulationChartManagerViewModel.Progress));
            changed.ShouldNotContain(nameof(SimulationChartManagerViewModel.Statistics));

            dispatcher.RunAll();

            panel.Progress.ShouldBe(1.0);
            panel.StatusText.ShouldStartWith(Resource.ProjectPlan.Labels.Label_SimulationDone.Split('{')[0]);
            panel.Statistics.ShouldNotBeEmpty();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_TheSameSeedTwice_Then_GivesTheSameResult()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 11;

            await panel.RunSimulationAsync();
            SimulationSummaryModel first = panel.Summary!;
            await panel.RunSimulationAsync();
            SimulationSummaryModel second = panel.Summary!;

            second.Mean.ShouldBe(first.Mean);
            second.StandardDeviation.ShouldBe(first.StandardDeviation);
            second.Percentiles.Select(x => x.FinishTime).ShouldBe(first.Percentiles.Select(x => x.FinishTime));
            second.Paths.Select(x => x.Label).ShouldBe(first.Paths.Select(x => x.Label));
        }

        [Fact]
        public async Task RunSimulationAsync_Given_ARandomSeed_Then_ShowsTheSeedItUsedAndThatSeedRepeatsTheResult()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = true;
            panel.Seed = 0;

            await panel.RunSimulationAsync();
            ulong seedOfFirstRun = panel.Seed;
            SimulationSummaryModel first = panel.Summary!;

            await panel.RunSimulationAsync();
            panel.Seed.ShouldNotBe(seedOfFirstRun);

            panel.UseRandomSeed = false;
            panel.Seed = seedOfFirstRun;
            await panel.RunSimulationAsync();

            panel.Summary!.Mean.ShouldBe(first.Mean);
            panel.Summary.Percentiles.Select(x => x.FinishTime).ShouldBe(first.Percentiles.Select(x => x.FinishTime));
        }

        [Fact]
        public async Task RunSimulationAsync_Given_ATarget_Then_TheStatisticsHaveTheChanceOfMeetingIt()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 3;
            panel.TargetFinishTime = 10_000;

            await panel.RunSimulationAsync();

            panel.Summary!.TargetProbability.ShouldBe(1.0);
            panel.Statistics.ShouldContain(x => x.Name.StartsWith(Resource.ProjectPlan.Labels.Label_SimulationTargetProbability));
        }

        // Three activities in a chain: 2 days, then 2 to 12 days (4 is the expected duration), then 4 days, and the last must
        // finish by day 10. The plan finishes on day 10. An iteration in which the second activity takes more than 4 days
        // cannot finish the third by its maximum latest finish time, and fails.
        private static ProjectScenarioModel ChainWithAMaximumThatSomeIterationsMiss()
        {
            ProjectScenarioModel scenario = CoreViewModelFixture.CreateProjectScenario(3);

            return scenario with
            {
                DependentActivities =
                [
                    .. scenario.DependentActivities.Select(x => x.Activity.Id switch
                    {
                        2 => x with
                        {
                            Activity = x.Activity with
                            {
                                Duration = 4,
                                OptimisticDuration = 2,
                                MostLikelyDuration = 3,
                                PessimisticDuration = 12,
                            },
                        },
                        3 => x with { Activity = x.Activity with { MaximumLatestFinishTime = 10 } },
                        _ => x,
                    }),
                ],
            };
        }

        [Fact]
        public async Task RunSimulationAsync_Given_AMaximumThatSomeIterationsMiss_Then_TheStatisticsSayHowManyFailedAndWhy()
        {
            using Harness harness = await Harness.MakeAsync(ChainWithAMaximumThatSomeIterationsMiss());
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 7;

            await panel.RunSimulationAsync();

            harness.Dialogs.Errors.ShouldBeEmpty();
            panel.Summary.ShouldNotBeNull();
            int failed = panel.Summary.FailedIterationCount;
            failed.ShouldBeGreaterThan(0);
            failed.ShouldBeLessThan(c_Iterations);
            panel.Summary.InvalidConstraintsIterationCount.ShouldBe(failed);
            (panel.Summary.ResourceSchedulingStallIterationCount, panel.Summary.MaximumTimeValueExceededIterationCount).ShouldBe((0, 0));

            // The count and the share of all the iterations: the statistics are of the others, and those are the early ones.
            string countAndShare =
                $@"{failed.ToString(System.Globalization.CultureInfo.CurrentCulture)} ({((double)failed / c_Iterations).ToString(@"P1", System.Globalization.CultureInfo.CurrentCulture)})";
            panel.Statistics.ShouldContain(new SimulationStatisticModel
            {
                Name = Resource.ProjectPlan.Labels.Label_SimulationFailedIterations,
                Value = countAndShare,
            });
            panel.Statistics.ShouldContain(new SimulationStatisticModel
            {
                Name = $@"{Resource.ProjectPlan.Labels.Label_SimulationMissedMaximumLatestFinishTime}: Activity 3",
                Value = countAndShare,
            });

            // The row after them says what the counts mean for the statistics that follow.
            panel.Statistics.ShouldContain(new SimulationStatisticModel
            {
                Name = Resource.ProjectPlan.Labels.Label_SimulationWarning,
                Value = Resource.ProjectPlan.Labels.Label_SimulationStatisticsTooEarly,
            });

            // A reason that no iteration had has no row.
            panel.Statistics.Select(x => x.Name).ShouldNotContain(Resource.ProjectPlan.Labels.Label_SimulationFailedResourceScheduling);
            panel.Statistics.Select(x => x.Name).ShouldNotContain(Resource.ProjectPlan.Labels.Label_SimulationFailedTimeLimit);

            // The activity is in the table of the activities with its misses.
            panel.Activities.Single(x => x.ActivityId == 3).MaximumLatestFinishTimeMissCount.ShouldBe(failed);
        }

        [Fact]
        public async Task RunSimulationAsync_Given_NoIterationThatMissesAMaximum_Then_TheStatisticsHaveNoWarning()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 5;

            await panel.RunSimulationAsync();

            panel.Summary.ShouldNotBeNull().InvalidConstraintsIterationCount.ShouldBe(0);
            panel.Statistics.ShouldNotBeEmpty();
            panel.Statistics.Select(x => x.Name).ShouldNotContain(Resource.ProjectPlan.Labels.Label_SimulationWarning);
        }

        [Fact]
        public async Task RunSimulationAsync_Given_TheModifiedBetaDistribution_Then_UsesItsShapeValue()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 5;

            panel.Distribution = DurationDistribution.BetaPert;
            await panel.RunSimulationAsync();
            double betaPert = panel.Summary!.StandardDeviation;

            panel.Distribution = DurationDistribution.ModifiedBetaPert;
            panel.IsModifiedBetaDistribution.ShouldBeTrue();
            panel.ModifiedBetaShape = 40.0;
            await panel.RunSimulationAsync();
            double tight = panel.Summary!.StandardDeviation;

            panel.ModifiedBetaShape = 1.0;
            await panel.RunSimulationAsync();
            double loose = panel.Summary!.StandardDeviation;

            // A larger shape value draws closer to the most likely duration.
            tight.ShouldBeLessThan(loose);
            betaPert.ShouldBeGreaterThan(0.0);
        }

        [Fact]
        public async Task RunSimulationAsync_Given_APlanThatCompilesAgain_Then_TheResultIsStaleUntilItRunsAgain()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync();

            // The core is started, so that a compile settles its outputs as it does in the application. Starting it queues
            // a cascade for the compilation that the harness made. The cascade runs now, so that it cannot move the
            // revision of the outputs under the result of the simulation later.
            harness.Core.StartSubscriptions();
            Drain(main, pool);

            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 1;
            panel.IsResultStale.ShouldBeFalse();

            await panel.RunSimulationAsync();
            panel.IsResultStale.ShouldBeFalse();

            // The plan has changed and the outputs no longer match it.
            harness.Core.HasStaleOutputs = true;
            panel.IsResultStale.ShouldBeTrue();

            // The outputs match the plan again, and so the result is not stale.
            harness.Core.HasStaleOutputs = false;
            panel.IsResultStale.ShouldBeFalse();

            // A compile builds the outputs again, and a new revision of them says that the result is of the plan that
            // was there before.
            harness.Core.RunCompile();
            Drain(main, pool);
            panel.IsResultStale.ShouldBeTrue();

            await panel.RunSimulationAsync();
            panel.IsResultStale.ShouldBeFalse();
        }

        [Fact]
        public async Task IsResultStale_Given_AMillionCompilesSinceTheRun_Then_TheResultIsStillStale()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync();
            harness.Core.StartSubscriptions();
            Drain(main, pool);

            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 1;
            await panel.RunSimulationAsync();
            panel.IsResultStale.ShouldBeFalse();

            // One more compile makes it a million since the run. The revision must not come back to that of the result: this
            // is why it has no wrap (ARCHITECTURE section 9).
            RevisionCounters.SetCompilationOutputRevision(harness.Core, harness.Core.CompilationOutputRevision + 999_999);
            harness.Core.RunCompile();
            Drain(main, pool);

            panel.IsResultStale.ShouldBeTrue("the revision came back to that of the result");
        }

        [Fact]
        public async Task IsResultStale_Given_ARolloverSinceTheRun_Then_TheResultIsStaleUntilItRunsAgain()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync();
            harness.Core.StartSubscriptions();
            Drain(main, pool);

            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 1;

            // A compile takes the revision to the end of its range, with a raise, so that the panel has seen it.
            RevisionCounters.SetCompilationOutputRevision(harness.Core, int.MaxValue - 1);
            harness.Core.RunCompile();
            Drain(main, pool);
            harness.Core.CompilationOutputRevision.ShouldBe(int.MaxValue);

            await panel.RunSimulationAsync();
            panel.IsResultStale.ShouldBeFalse();

            // The revision of the plan is now the smallest number there is, and that of the result is the largest.
            harness.Core.RunCompile();
            Drain(main, pool);
            harness.Core.CompilationOutputRevision.ShouldBe(int.MinValue);
            panel.IsResultStale.ShouldBeTrue();

            await panel.RunSimulationAsync();
            panel.IsResultStale.ShouldBeFalse();
        }

        [Fact]
        public async Task ProcessProjectScenario_Given_AResult_Then_TheScenarioThatLoadsHasNoneAndThePanelIsClear()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 5;
            panel.TargetFinishTime = 40;
            await panel.RunSimulationAsync();
            panel.HasResult.ShouldBeTrue();

            harness.Core.ProcessProjectScenario(await LoadSampleWithEstimatesAsync(), Guid.NewGuid(), @"Other");

            // The scenario that loaded is a scenario of its own: its settings are its own, and it has no result.
            harness.Core.SimulationSummary.ShouldBeNull();
            harness.Core.SimulationSettings.ShouldBe(new SimulationSettingsModel());
            panel.Summary.ShouldBeNull();
            panel.HasResult.ShouldBeFalse();
            panel.Iterations.ShouldBe(new SimulationSettingsModel().Iterations);
            panel.TargetFinishTime.ShouldBeNull();
            panel.UseRandomSeed.ShouldBeTrue();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_AScenarioThatResetsWhileTheRunGivesItsResult_Then_TheNewScenarioDoesNotGetTheResult()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 5;
            bool wasReset = false;

            // The panel sets the revision of its result after it compared the revision of the scenario with the one of the
            // run, and before it gives the result to the core. A scenario that resets at that moment is a new scenario.
            panel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == @"ResultRevision" && !wasReset)
                {
                    wasReset = true;
                    harness.Core.ResetProjectScenario();
                }
            };

            await panel.RunSimulationAsync();

            wasReset.ShouldBeTrue();
            harness.Core.SimulationSummary.ShouldBeNull();
            panel.Summary.ShouldBeNull();
            panel.StatusText.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationCancelled);
            harness.Dialogs.Errors.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_AnEditAndACompile_Then_TheNextRunUsesTheEditedPlan()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 9;

            await panel.RunSimulationAsync();
            double before = panel.Summary!.Mean;
            int plannedBefore = panel.Summary.PlannedFinishTime;

            // Lengthen the first activity a great deal, and compile.
            IManagedActivityViewModel first = harness.Core.RawActivities.First();
            harness.Core.SetActivityDuration(first.Id, first.MostLikelyDuration + 500);
            harness.Core.RunCompile();

            await panel.RunSimulationAsync();

            panel.Summary!.PlannedFinishTime.ShouldBeGreaterThan(plannedBefore);
            panel.Summary.Mean.ShouldBeGreaterThan(before);
        }

        [Fact]
        public async Task CancelSimulation_Given_ARunInProgress_Then_StopsItAndKeepsTheEarlierResult()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 2;
            await panel.RunSimulationAsync();
            SimulationSummaryModel? earlier = panel.Summary;

            // A run that would take minutes.
            panel.Iterations = GraphLimits.MaximumSimulationIterations;
            Task run = panel.RunSimulationAsync();
            panel.IsRunning.ShouldBeTrue();
            panel.CancelSimulation();
            await run;

            panel.IsRunning.ShouldBeFalse();
            panel.StatusText.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationCancelled);
            panel.Summary.ShouldBeSameAs(earlier);
            harness.Dialogs.Errors.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_ARunInProgress_Then_AnotherRunDoesNothing()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = GraphLimits.MaximumSimulationIterations;

            Task first = panel.RunSimulationAsync();
            Task second = panel.RunSimulationAsync();
            await second;
            panel.IsRunning.ShouldBeTrue();

            panel.CancelSimulation();
            await first;
            panel.IsRunning.ShouldBeFalse();
            harness.Dialogs.Errors.ShouldBeEmpty();
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        [InlineData(GraphLimits.MaximumSimulationIterations + 1)]
        public async Task RunSimulationAsync_Given_AnIterationCountOutOfRange_Then_ReportsItAndRunsNothing(int iterations)
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = iterations;

            await panel.RunSimulationAsync();

            harness.Dialogs.Errors.Count.ShouldBe(1);
            panel.HasResult.ShouldBeFalse();
            panel.IsRunning.ShouldBeFalse();
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(-1.0)]
        [InlineData(double.NaN)]
        public async Task RunSimulationAsync_Given_AShapeValueThatIsNotAboveZero_Then_ReportsItAndRunsNothing(double shape)
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.Distribution = DurationDistribution.ModifiedBetaPert;
            panel.ModifiedBetaShape = shape;

            await panel.RunSimulationAsync();

            harness.Dialogs.Errors.Count.ShouldBe(1);
            panel.HasResult.ShouldBeFalse();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_APlanWithCompilationErrors_Then_ReportsItAndTheCommandCannotRun()
        {
            // Two activities that depend on each other.
            ProjectScenarioModel scenario = CoreViewModelFixture.CreateProjectScenario(2) with
            {
                DependentActivities =
                [
                    new DependentActivityModel { Activity = new ActivityModel { Id = 1, DisplayOrder = 1, Name = "A", Duration = 3 }, Dependencies = [2] },
                    new DependentActivityModel { Activity = new ActivityModel { Id = 2, DisplayOrder = 2, Name = "B", Duration = 4 }, Dependencies = [1] },
                ],
            };
            using Harness harness = await Harness.MakeAsync(scenario);
            harness.Core.HasCompilationErrors.ShouldBeTrue();

            await harness.Panel.RunSimulationAsync();

            harness.Dialogs.Errors.ShouldContain(Resource.ProjectPlan.Messages.Message_SimulationCompilationErrors);
            harness.Panel.HasResult.ShouldBeFalse();
            harness.Panel.RunSimulationCommand.CanExecute(null).ShouldBeFalse();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_AnEstimateAboveTheLimitSinceTheLastCompile_Then_ReportsItAndHasNoResult()
        {
            // With automatic compilation off, the last compile still has no errors. The simulation took the activity as
            // certain, because no estimate can be above the limit, and it gave a result with no message.
            using Harness harness = await Harness.MakeAsync();
            harness.Core.AutoCompile = false;
            harness.Core.RawActivities.First(x => x.MostLikelyDuration > 0).PessimisticDuration = 150_000;
            harness.Core.HasCompilationErrors.ShouldBeFalse(@"precondition: no compile since the change");
            harness.Panel.Iterations = c_Iterations;

            await harness.Panel.RunSimulationAsync();

            harness.Dialogs.Errors.ShouldBe([Resource.ProjectPlan.Messages.Message_SimulationCompilationErrors]);
            harness.Panel.HasResult.ShouldBeFalse();
            harness.Core.SimulationSummary.ShouldBeNull();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_APlanWithNoActivities_Then_ReportsIt()
        {
            ProjectScenarioModel scenario = CoreViewModelFixture.CreateProjectScenario(1) with { DependentActivities = [] };
            using Harness harness = await Harness.MakeAsync(scenario);

            await harness.Panel.RunSimulationAsync();

            harness.Dialogs.Errors.ShouldContain(Resource.ProjectPlan.Messages.Message_SimulationNoActivities);
            harness.Panel.HasResult.ShouldBeFalse();
            harness.Panel.IsRunning.ShouldBeFalse();
        }

        [Fact]
        public async Task RunSimulationCommand_Given_ACompiledPlan_Then_CanRunAndRunsTheSimulation()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.CancelSimulationCommand.CanExecute(null).ShouldBeFalse();

            panel.RunSimulationCommand.CanExecute(null).ShouldBeTrue();
            panel.RunSimulationCommand.Execute(null);

            // The command runs the task and gives no handle to it, so the test waits for the result.
            DateTime deadline = DateTime.UtcNow.AddSeconds(60);
            while (!panel.HasResult && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20, CancellationToken.None);
            }

            panel.HasResult.ShouldBeTrue();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(10)]
        [InlineData(57)]
        [InlineData(224)]
        public async Task TargetFinishDate_Given_ATargetInDays_Then_IsTheDateThoseDaysFinishOnAndTheOtherWayRound(int days)
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            var changed = new List<string>();
            panel.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

            panel.TargetFinishTime = days;
            DateTimeOffset? date = panel.TargetFinishDate;

            date.ShouldNotBeNull();
            changed.ShouldContain(nameof(SimulationChartManagerViewModel.TargetFinishDate));

            // The date is the one that the statistics show for the same number of days.
            panel.TargetFinishTime = null;
            panel.TargetFinishDate.ShouldBeNull();
            panel.TargetFinishDate = date;
            panel.TargetFinishTime.ShouldBe(days);
        }

        [Theory]
        [InlineData(3)]
        [InlineData(20)]
        [InlineData(100)]
        public async Task TargetFinishDate_Given_ThePlanSkipsTheWeekends_Then_TheDatesAndTheDaysStillMatch(int days)
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            harness.Core.DisplaySettingsViewModel.NonWorkingDayMode = NonWorkingDayMode.Weekends;

            panel.TargetFinishTime = days;
            DateTimeOffset? date = panel.TargetFinishDate;
            date.ShouldNotBeNull();
            panel.TargetFinishTime = null;
            panel.TargetFinishDate = date;

            // A day that finishes on a working day has its own date, and so it comes back as itself.
            panel.TargetFinishTime.ShouldBe(days);
        }

        [Fact]
        public async Task TargetFinishDate_Given_ADateBeforeTheStartOfThePlan_Then_IsTheFirstDay()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;

            panel.TargetFinishDate = harness.Core.ProjectStart.AddYears(-3);

            panel.TargetFinishTime.ShouldBe(0);
        }

        [Fact]
        public async Task TargetFinishTime_Given_SettingsWithATargetDate_Then_IsTheDaysUpToTheEndOfThatDate()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            DateTimeOffset date = harness.Core.ProjectStart.AddDays(41);

            // Each day is a working day here: by the end of the 42nd day of the plan, 42 days of work are possible.
            harness.Core.SimulationSettings = harness.Core.SimulationSettings with { TargetFinishTime = 7, TargetFinishDateTime = date };

            panel.TargetFinishTime.ShouldBe(42);

            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 5;
            await panel.RunSimulationAsync();

            panel.Summary.ShouldNotBeNull().TargetFinishTime.ShouldBe(42);
            panel.Summary.TargetProbability.ShouldNotBeNull();
            harness.Core.SimulationSettings.TargetFinishDateTime.ShouldBe(date);
        }

        [Fact]
        public async Task TargetFinishTime_Given_ANumberFromTheUserAfterATargetDate_Then_TheNumberIsTheTargetAndTheDateIsGone()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            harness.Core.SimulationSettings = harness.Core.SimulationSettings with { TargetFinishDateTime = harness.Core.ProjectStart.AddDays(41) };

            panel.TargetFinishTime = 50;

            panel.TargetFinishTime.ShouldBe(50);
            harness.Core.SimulationSettings.TargetFinishDateTime.ShouldBeNull();
            harness.Core.SimulationSettings.TargetFinishTime.ShouldBe(50);
        }

        [Fact]
        public async Task TargetFinishTime_Given_TheSameNumberFromTheUserAsTheTargetDateGives_Then_TheDateStays()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            DateTimeOffset date = harness.Core.ProjectStart.AddDays(41);
            harness.Core.SimulationSettings = harness.Core.SimulationSettings with { TargetFinishDateTime = date };

            // A binding that writes back the value that it read is not a change of the target.
            panel.TargetFinishTime = 42;

            harness.Core.SimulationSettings.TargetFinishDateTime.ShouldBe(date);
        }

        [Fact]
        public async Task ShowDates_Given_TheDisplaySetting_Then_FollowsIt()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            harness.Core.DisplaySettingsViewModel.ShowDates = false;
            panel.ShowDates.ShouldBeFalse();

            harness.Core.DisplaySettingsViewModel.ShowDates = true;

            panel.ShowDates.ShouldBeTrue();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_DatesOnDisplay_Then_TheStatisticsShowTheDatesAsWell()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            harness.Core.DisplaySettingsViewModel.ShowDates = true;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 8;
            panel.TargetFinishDate = harness.Core.ProjectStart.AddDays(300);

            await panel.RunSimulationAsync();

            SimulationStatisticModel mean = panel.Statistics.Single(x => x.Name == Resource.ProjectPlan.Labels.Label_SimulationPlannedFinish);
            mean.Value.ShouldContain("(");
            panel.Summary!.TargetFinishTime.ShouldNotBeNull();
        }

        [Fact]
        public async Task ExportCsvFilesCommand_Given_AResult_Then_WritesFiveFilesNextToTheNameThatTheUserChose()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 4;
            panel.ExportCsvFilesCommand.CanExecute(null).ShouldBeFalse();
            await panel.RunSimulationAsync();
            panel.ExportCsvFilesCommand.CanExecute(null).ShouldBeTrue();

            string directory = Path.Combine(Path.GetTempPath(), $@"simulation-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            try
            {
                harness.Dialogs.SaveFilename = Path.Combine(directory, @"plan.csv");

                panel.ExportCsvFilesCommand.Execute(null);

                DateTime deadline = DateTime.UtcNow.AddSeconds(60);
                while (harness.Dialogs.Infos.Count == 0 && harness.Dialogs.Errors.Count == 0 && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(20, CancellationToken.None);
                }

                harness.Dialogs.Errors.ShouldBeEmpty();
                Directory.GetFiles(directory).Select(Path.GetFileName).Order().ShouldBe(
                [
                    "plan-activities.csv",
                    "plan-histogram.csv",
                    "plan-iterations.csv",
                    "plan-paths.csv",
                    "plan-statistics.csv",
                ]);
                File.ReadAllLines(Path.Combine(directory, @"plan-statistics.csv"))[0].ShouldContain("Statistic,Value");
                File.ReadAllLines(Path.Combine(directory, @"plan-iterations.csv")).Length.ShouldBe(c_Iterations + 1);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        private static readonly string[] s_WorkbookSheets =
        [
            "Simulation Settings",
            "Simulation Statistics",
            "Simulation Percentiles",
            "Simulation Histogram",
            "Simulation Paths",
            "Simulation Criticalities",
        ];

        [Fact]
        public async Task WriteSimulationWorkbookAsync_Given_ARun_Then_WritesTheSheetsOfTheResultAndOneForTheIterations()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 4;
            await panel.RunSimulationAsync();
            using var stream = new MemoryStream();

            await panel.WriteSimulationWorkbookAsync(stream);

            XlsxBook book = XlsxPackageReader.Read(stream.ToArray());
            book.SheetNames.ShouldBe([.. s_WorkbookSheets, "Simulation Iterations"]);
            book.Sheet("Simulation Iterations")!.LastRow.ShouldBe(c_Iterations + 1);
            book.Sheet("Simulation Settings")!.Cell("D2")!.Text.ShouldBe("4");
        }

        [Fact]
        public async Task WriteSimulationWorkbookAsync_Given_AResultThatAFileHeld_Then_HasNoSheetForTheIterations()
        {
            using Harness harness = await Harness.MakeAsync(await MakeScenarioWithAResultAsync());
            using var stream = new MemoryStream();

            await harness.Panel.WriteSimulationWorkbookAsync(stream);

            XlsxPackageReader.Read(stream.ToArray()).SheetNames.ShouldBe(s_WorkbookSheets);
        }

        [Fact]
        public async Task WriteSimulationWorkbookAsync_Given_NoResult_Then_Throws()
        {
            using Harness harness = await Harness.MakeAsync();
            using var stream = new MemoryStream();

            InvalidOperationException ex = await Should.ThrowAsync<InvalidOperationException>(() => harness.Panel.WriteSimulationWorkbookAsync(stream));

            ex.Message.ShouldBe(Resource.ProjectPlan.Messages.Message_SimulationNoResult);
            stream.Length.ShouldBe(0);
        }

        [Fact]
        public async Task ExportWorkbookCommand_Given_AResult_Then_WritesOneFileWithTheNameThatTheUserChose()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 4;
            panel.ExportWorkbookCommand.CanExecute(null).ShouldBeFalse();
            await panel.RunSimulationAsync();
            panel.ExportWorkbookCommand.CanExecute(null).ShouldBeTrue();

            string directory = Path.Combine(Path.GetTempPath(), $@"simulation-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            try
            {
                string filename = Path.Combine(directory, @"plan-simulation.xlsx");
                harness.Dialogs.SaveFilename = filename;

                panel.ExportWorkbookCommand.Execute(null);

                DateTime deadline = DateTime.UtcNow.AddSeconds(60);
                while (harness.Dialogs.Infos.Count == 0 && harness.Dialogs.Errors.Count == 0 && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(20, CancellationToken.None);
                }

                harness.Dialogs.Errors.ShouldBeEmpty();
                Directory.GetFiles(directory).Select(Path.GetFileName).ShouldBe(["plan-simulation.xlsx"]);
                harness.Dialogs.Infos.ShouldHaveSingleItem().ShouldBe(string.Format(System.Globalization.CultureInfo.CurrentCulture, Resource.ProjectPlan.Messages.Message_SimulationWorkbookSaved, filename));
                XlsxPackageReader.Read(File.ReadAllBytes(filename)).SheetNames.ShouldContain("Simulation Iterations");
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task ExportWorkbookCommand_Given_AUserWhoChoosesNoFile_Then_WritesNothingAndSaysNothing()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            await panel.RunSimulationAsync();
            harness.Dialogs.SaveFilename = null;

            panel.ExportWorkbookCommand.Execute(null);
            await Task.Delay(300, CancellationToken.None);

            harness.Dialogs.Errors.ShouldBeEmpty();
            harness.Dialogs.Infos.ShouldBeEmpty();
        }

        [Theory]
        [InlineData(SimulationCsvFile.Statistics, "Statistic,Value")]
        [InlineData(SimulationCsvFile.Histogram, "FirstFinishTime,LastFinishTime,Count,Share,CumulativeShare")]
        [InlineData(SimulationCsvFile.Paths, "Rank,Path,HasResourceLinks,Iterations,Share")]
        [InlineData(SimulationCsvFile.Activities, "ActivityId,Name,CriticalIterations,CriticalityIndex")]
        [InlineData(SimulationCsvFile.Iterations, "Iteration,FinishTime,CriticalPaths")]
        public async Task WriteSimulationCsvAsync_Given_AResult_Then_WritesTheFileWithTheByteOrderMarkTheDialogGives(SimulationCsvFile file, string header)
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 4;
            await panel.RunSimulationAsync();

            using var stream = new MemoryStream();
            await panel.WriteSimulationCsvAsync(stream, file);

            byte[] bytes = stream.ToArray();
            bytes.Take(3).ShouldBe([(byte)0xEF, (byte)0xBB, (byte)0xBF]);
            System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split('\n')[0].ShouldStartWith(header);
        }

        [Fact]
        public async Task WriteSimulationCsvAsync_Given_ARun_Then_TheSameBytesAsTheFilesOfTheExport()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 4;
            await panel.RunSimulationAsync();

            string directory = Path.Combine(Path.GetTempPath(), $@"simulation-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            try
            {
                harness.Dialogs.SaveFilename = Path.Combine(directory, @"plan.csv");
                panel.ExportCsvFilesCommand.Execute(null);

                DateTime deadline = DateTime.UtcNow.AddSeconds(60);
                while (harness.Dialogs.Infos.Count == 0 && harness.Dialogs.Errors.Count == 0 && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(20, CancellationToken.None);
                }

                foreach ((SimulationCsvFile file, string suffix) in new[]
                {
                    (SimulationCsvFile.Statistics, Resource.ProjectPlan.Suffixes.Suffix_SimulationStatistics),
                    (SimulationCsvFile.Histogram, Resource.ProjectPlan.Suffixes.Suffix_SimulationHistogram),
                    (SimulationCsvFile.Paths, Resource.ProjectPlan.Suffixes.Suffix_SimulationPaths),
                    (SimulationCsvFile.Activities, Resource.ProjectPlan.Suffixes.Suffix_SimulationActivities),
                    (SimulationCsvFile.Iterations, Resource.ProjectPlan.Suffixes.Suffix_SimulationIterations),
                })
                {
                    using var stream = new MemoryStream();
                    await panel.WriteSimulationCsvAsync(stream, file);

                    stream.ToArray().ShouldBe(File.ReadAllBytes(Path.Combine(directory, $@"plan{suffix}.csv")), file.ToString());
                }
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task WriteSimulationCsvAsync_Given_NoResult_Then_Throws()
        {
            using Harness harness = await Harness.MakeAsync();
            using var stream = new MemoryStream();

            InvalidOperationException ex = await Should.ThrowAsync<InvalidOperationException>(() => harness.Panel.WriteSimulationCsvAsync(stream, SimulationCsvFile.Statistics));

            ex.Message.ShouldBe(Resource.ProjectPlan.Messages.Message_SimulationNoResult);
            stream.Length.ShouldBe(0);
        }

        [Theory]
        [InlineData(SimulationCsvFile.None)]
        [InlineData(SimulationCsvFile.Statistics | SimulationCsvFile.Paths)]
        [InlineData(SimulationCsvFile.All)]
        [InlineData((SimulationCsvFile)64)]
        public async Task WriteSimulationCsvAsync_Given_NotExactlyOneFile_Then_Throws(SimulationCsvFile file)
        {
            using Harness harness = await Harness.MakeAsync();
            harness.Panel.Iterations = c_Iterations;
            await harness.Panel.RunSimulationAsync();
            using var stream = new MemoryStream();

            await Should.ThrowAsync<ArgumentOutOfRangeException>(() => harness.Panel.WriteSimulationCsvAsync(stream, file));

            stream.Length.ShouldBe(0);
        }

        [Fact]
        public async Task GetFinishDate_Given_ADayCount_Then_TheDateTheDisplayShowsForIt()
        {
            using Harness harness = await Harness.MakeAsync();
            harness.Core.DisplaySettingsViewModel.ShowDates = true;
            SimulationChartManagerViewModel panel = harness.Panel;

            // The date a target of that many days is shown as, and the days that a date gives back.
            DateOnly date = panel.GetFinishDate(40);
            panel.TargetFinishDate = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

            // Days that a calendar with weekends skipped gives the same date are the same target, so it is the first of them.
            int days = panel.TargetFinishTime.ShouldNotBeNull();
            days.ShouldBeLessThanOrEqualTo(40);
            panel.GetFinishDate(days).ShouldBe(date);
            panel.GetFinishDate(0).ShouldBeLessThanOrEqualTo(date);
        }

        [Fact]
        public async Task WriteSimulationChartImageAsync_Given_AResult_Then_WritesAnImage()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            await panel.RunSimulationAsync();

            using var stream = new MemoryStream();
            await panel.WriteSimulationChartImageAsync(stream, ChartImageFormat.Png, 800, 500);

            stream.Length.ShouldBeGreaterThan(1000);
            stream.ToArray()[1].ShouldBe((byte)'P');
        }

        [Fact]
        public async Task RunSimulationAsync_Given_ATokenThatIsAlreadyCancelled_Then_DoesNotRunAndSaysSo()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = GraphLimits.MaximumSimulationIterations;
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();

            await panel.RunSimulationAsync(cancellation.Token);

            panel.IsRunning.ShouldBeFalse();
            panel.HasResult.ShouldBeFalse();
            panel.Summary.ShouldBeNull();
            panel.StatusText.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationCancelled);
            harness.Dialogs.Errors.ShouldBeEmpty();
        }

        [Fact]
        public async Task RunSimulationAsync_Given_ATokenThatIsCancelledWhileItRuns_Then_StopsBeforeItsLastIteration()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = GraphLimits.MaximumSimulationIterations;
            using var cancellation = new CancellationTokenSource();

            Task run = panel.RunSimulationAsync(cancellation.Token);
            await cancellation.CancelAsync();
            await run;

            panel.IsRunning.ShouldBeFalse();
            panel.Summary.ShouldBeNull();
            panel.StatusText.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationCancelled);
        }

        [Fact]
        public async Task Dispose_Given_ARunInProgress_Then_CancelsIt()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = GraphLimits.MaximumSimulationIterations;
            Task run = panel.RunSimulationAsync();

            panel.KillSubscriptions();
            await run;

            panel.IsRunning.ShouldBeFalse();
            panel.StatusText.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationCancelled);
        }

        #region The simulation as part of the scenario

        // A scenario as a project file holds it after a run: the settings the run used, and what it found.
        private static async Task<ProjectScenarioModel> MakeScenarioWithAResultAsync()
        {
            using Harness source = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = source.Panel;
            panel.Iterations = c_Iterations;
            panel.Distribution = DurationDistribution.ModifiedBetaPert;
            panel.ModifiedBetaShape = 6.0;
            panel.UseRandomSeed = false;
            panel.Seed = 11;
            panel.TargetFinishTime = 40;

            await panel.RunSimulationAsync();

            source.Dialogs.Errors.ShouldBeEmpty();
            return source.Core.BuildProjectScenario();
        }

        [Fact]
        public async Task BuildProjectScenario_Given_TheSettingsAndAResult_Then_TheScenarioHoldsThem()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.Distribution = DurationDistribution.ModifiedBetaPert;
            panel.ModifiedBetaShape = 6.0;
            panel.UseRandomSeed = false;
            panel.Seed = 3;
            panel.TargetFinishTime = 30;
            await panel.RunSimulationAsync();

            ProjectScenarioModel scenario = harness.Core.BuildProjectScenario();

            scenario.SimulationSettings.ShouldBe(new SimulationSettingsModel
            {
                Iterations = c_Iterations,
                Distribution = DurationDistribution.ModifiedBetaPert,
                ModifiedBetaShape = 6.0,
                Seed = 3,
                UseRandomSeed = false,
                TargetFinishTime = 30,
            });
            scenario.SimulationSummary.ShouldBeSameAs(panel.Summary);
            scenario.SimulationSummary.ShouldNotBeNull();
            scenario.SimulationSummary.TargetFinishTime.ShouldBe(30);
        }

        [Fact]
        public async Task BuildProjectScenario_Given_NoRun_Then_TheScenarioHoldsTheDefaultsAndNoResult()
        {
            using Harness harness = await Harness.MakeAsync();

            ProjectScenarioModel scenario = harness.Core.BuildProjectScenario();

            scenario.SimulationSettings.ShouldBe(new SimulationSettingsModel());
            scenario.SimulationSummary.ShouldBeNull();
        }

        [Fact]
        public async Task SimulationSettings_Given_AChangeOrAResult_Then_TheScenarioIsModifiedAndALoadLeavesItAsItWas()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            harness.Core.IsProjectScenarioUpdated = false;

            // A setting is a part of the scenario, as the display settings are.
            panel.Iterations = c_Iterations + 1;
            harness.Core.IsProjectScenarioUpdated.ShouldBeTrue();

            // A result is too.
            panel.Iterations = c_Iterations;
            harness.Core.IsProjectScenarioUpdated = false;
            await panel.RunSimulationAsync();
            harness.Core.IsProjectScenarioUpdated.ShouldBeTrue();

            // A scenario that loads is as the file has it, and so it is not modified.
            ProjectScenarioModel saved = harness.Core.BuildProjectScenario();
            harness.Core.ProcessProjectScenario(saved, Guid.NewGuid(), @"Other");
            harness.Core.IsProjectScenarioUpdated.ShouldBeFalse();
        }

        [Fact]
        public async Task ProcessProjectScenario_Given_AScenarioThatHoldsAResult_Then_ThePanelShowsItAsTheScenarioHasItAndItIsNotStale()
        {
            ProjectScenarioModel saved = await MakeScenarioWithAResultAsync();
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync(saved);
            SimulationChartManagerViewModel panel = harness.Panel;

            // The harness compiles after the load, and a compile is an edit as far as the scenario is concerned. What is
            // asked here is whether showing the result is one.
            harness.Core.IsProjectScenarioUpdated = false;
            panel.StartSubscriptions();
            Drain(main, pool);

            // The settings are the scenario's.
            panel.Iterations.ShouldBe(c_Iterations);
            panel.Distribution.ShouldBe(DurationDistribution.ModifiedBetaPert);
            panel.ModifiedBetaShape.ShouldBe(6.0);
            panel.UseRandomSeed.ShouldBeFalse();
            panel.Seed.ShouldBe(11UL);
            panel.TargetFinishTime.ShouldBe(40);

            // So is the result, and the tables and the chart show it. A file is trusted: nothing says that the result
            // is out of date, as nothing says so of the metrics of a file.
            panel.HasResult.ShouldBeTrue();
            panel.Summary.ShouldBe(saved.SimulationSummary);
            panel.Statistics.ShouldNotBeEmpty();
            panel.Paths.ShouldNotBeEmpty();
            panel.Activities.ShouldNotBeEmpty();
            panel.SimulationChartPlotModel.GetPlottables().ShouldNotBeEmpty();
            panel.IsResultStale.ShouldBeFalse();
            harness.Core.IsProjectScenarioUpdated.ShouldBeFalse();
        }

        [Fact]
        public async Task ProcessProjectScenario_Given_AResultOnShowAndAScenarioWithNone_Then_ThePanelsAreClear()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync(await MakeScenarioWithAResultAsync());
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.StartSubscriptions();
            Drain(main, pool);
            panel.HasResult.ShouldBeTrue();
            panel.Statistics.ShouldNotBeEmpty();

            harness.Core.ProcessProjectScenario(await LoadSampleWithEstimatesAsync(), Guid.NewGuid(), @"Other");
            Drain(main, pool);

            panel.Summary.ShouldBeNull();
            panel.HasResult.ShouldBeFalse();
            panel.IsResultStale.ShouldBeFalse();
            panel.Statistics.ShouldBeEmpty();
            panel.Paths.ShouldBeEmpty();
            panel.Activities.ShouldBeEmpty();
            panel.SimulationChartPlotModel.GetPlottables().ShouldBeEmpty();
            panel.Progress.ShouldBe(0.0);
            panel.StatusText.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationNoResult);
            panel.Iterations.ShouldBe(new SimulationSettingsModel().Iterations);
        }

        [Fact]
        public async Task ResetProjectScenario_Given_AResult_Then_ThePanelsAreClear()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync(await MakeScenarioWithAResultAsync());
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.StartSubscriptions();
            Drain(main, pool);
            panel.HasResult.ShouldBeTrue();

            // A project that is closed resets the scenario.
            harness.Core.ResetProjectScenario();
            Drain(main, pool);

            panel.Summary.ShouldBeNull();
            panel.HasResult.ShouldBeFalse();
            panel.Statistics.ShouldBeEmpty();
            panel.SimulationChartPlotModel.GetPlottables().ShouldBeEmpty();
            panel.StatusText.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationNoResult);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ProcessProjectScenario_Given_ARunInProgress_Then_TheRunStopsAndLeavesNoResult(bool acrossARollover)
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.StartSubscriptions();
            Drain(main, pool);

            if (acrossARollover)
            {
                RevisionCounters.SetProjectScenarioRevision(harness.Core, int.MaxValue);
            }

            panel.Iterations = GraphLimits.MaximumSimulationIterations;
            Task run = panel.RunSimulationAsync();
            panel.IsRunning.ShouldBeTrue();

            // The scenario that the run belongs to is replaced. The run stops, and what it would have found is nobody's.
            harness.Core.ProcessProjectScenario(await LoadSampleWithEstimatesAsync(), Guid.NewGuid(), @"Other");
            Drain(main, pool);

            // A run that does not stop goes on for all its iterations, and then finds at its end that the scenario is gone. The
            // limit makes this a failure. Without it, the test only takes minutes and passes.
            await run.WaitAsync(TimeSpan.FromSeconds(60));

            panel.IsRunning.ShouldBeFalse();
            panel.Summary.ShouldBeNull();
            panel.HasResult.ShouldBeFalse();
            panel.StatusText.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationCancelled);
            harness.Dialogs.Errors.ShouldBeEmpty();
        }

        [Fact]
        public async Task ExportCsvFilesCommand_Given_AResultThatAFileHeld_Then_WritesTheFourFilesAndNotTheIterations()
        {
            using Harness harness = await Harness.MakeAsync(await MakeScenarioWithAResultAsync());
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.ExportCsvFilesCommand.CanExecute(null).ShouldBeTrue();

            string directory = Path.Combine(Path.GetTempPath(), $@"simulation-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            try
            {
                harness.Dialogs.SaveFilename = Path.Combine(directory, @"plan.csv");

                panel.ExportCsvFilesCommand.Execute(null);

                DateTime deadline = DateTime.UtcNow.AddSeconds(60);
                while (harness.Dialogs.Infos.Count == 0 && harness.Dialogs.Errors.Count == 0 && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(20, CancellationToken.None);
                }

                harness.Dialogs.Errors.ShouldBeEmpty();
                Directory.GetFiles(directory).Select(Path.GetFileName).Order().ShouldBe(
                [
                    "plan-activities.csv",
                    "plan-histogram.csv",
                    "plan-paths.csv",
                    "plan-statistics.csv",
                ]);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task WriteSimulationCsvAsync_Given_AResultThatAFileHeld_Then_TheIterationsAreNotThere()
        {
            using Harness harness = await Harness.MakeAsync(await MakeScenarioWithAResultAsync());
            using var stream = new MemoryStream();

            // The other four files come from the summary.
            await harness.Panel.WriteSimulationCsvAsync(stream, SimulationCsvFile.Statistics);
            stream.Length.ShouldBeGreaterThan(0);

            using var iterations = new MemoryStream();
            InvalidOperationException ex = await Should.ThrowAsync<InvalidOperationException>(() => harness.Panel.WriteSimulationCsvAsync(iterations, SimulationCsvFile.Iterations));

            ex.Message.ShouldBe(Resource.ProjectPlan.Messages.Message_SimulationNoIterations);
        }

        [Fact]
        public async Task RunSimulationWithSavedSeedAsync_Given_NewSeedEachRun_Then_UsesTheSavedSeedAndLeavesTheSettingsAlone()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = true;
            panel.Seed = 42;

            await panel.RunSimulationWithSavedSeedAsync(CancellationToken.None);
            SimulationSummaryModel first = panel.Summary.ShouldNotBeNull();
            await panel.RunSimulationWithSavedSeedAsync(CancellationToken.None);

            // The seed is the one that is saved, and so the run repeats: "New seed each run" is still on, and the seed is the same.
            panel.Seed.ShouldBe(42UL);
            panel.UseRandomSeed.ShouldBeTrue();
            harness.Core.SimulationSettings.Seed.ShouldBe(42UL);
            panel.Summary.ShouldNotBeNull().Mean.ShouldBe(first.Mean);
            panel.Summary.Percentiles.Select(x => x.FinishTime).ShouldBe(first.Percentiles.Select(x => x.FinishTime));
        }

        [Fact]
        public async Task RunSimulationAsync_Given_NewSeedEachRun_Then_TheSeedOfTheRunIsSaved()
        {
            // The run of the panel is not the same: it draws a seed, and shows it, so that a result that is liked can be made again.
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = true;
            panel.Seed = 42;

            await panel.RunSimulationAsync();

            panel.Seed.ShouldNotBe(42UL);
            harness.Core.SimulationSettings.Seed.ShouldBe(panel.Seed);
        }

        [Fact]
        public async Task BuildPresentation_Given_AResultThatTheScenarioHolds_Then_ThePanelHasTheTablesOfIt()
        {
            // A job never starts the panel, and a result that a project file held has no run to present it.
            using Harness harness = await Harness.MakeAsync(await MakeScenarioWithAResultAsync());
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.Statistics.ShouldBeEmpty();

            panel.BuildPresentation();

            panel.Statistics.ShouldNotBeEmpty();
            panel.Paths.ShouldNotBeEmpty();
            panel.Activities.ShouldNotBeEmpty();
            panel.SimulationChartPlotModel.GetPlottables().ShouldNotBeEmpty();
        }

        #endregion

        #region The removal of the result

        // Executes the command as the button does, and waits for its end. The pumps give the results of the command.
        private static async Task ClearAsync(Harness harness, MainThreadSequencerScope main, TaskpoolSequencerScope pool)
        {
            harness.Panel.ClearSimulationResultCommand.CanExecute(null).ShouldBeTrue(@"the button is on");
            harness.Panel.ClearSimulationResultCommand.Execute(null);
            await UntilItEndsAsync(harness, main, pool);
        }

        // The command cannot run while it runs. After it ends, it can run only if there is a result.
        private static async Task UntilItEndsAsync(Harness harness, MainThreadSequencerScope main, TaskpoolSequencerScope pool)
        {
            bool isExecuting = true;
            using IDisposable sub = ((ReactiveCommand<RxVoid, RxVoid>)harness.Panel.ClearSimulationResultCommand).IsExecuting.Subscribe(x => isExecuting = x);
            DateTime deadline = DateTime.UtcNow.AddSeconds(60);

            do
            {
                await Task.Delay(5);
                Drain(main, pool);
                DateTime.UtcNow.ShouldBeLessThan(deadline, @"the command did not end");
            }
            while (isExecuting);
        }

        [Fact]
        public async Task ClearSimulationResultCommand_Given_ARun_Then_CanRunOnlyWithAResultAndWithNoRunInProgress()
        {
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.ClearSimulationResultCommand.CanExecute(null).ShouldBeFalse(@"there is no result");

            panel.Iterations = c_Iterations;
            await panel.RunSimulationAsync();
            panel.ClearSimulationResultCommand.CanExecute(null).ShouldBeTrue();

            // The earlier result stays while another run is in progress.
            panel.Iterations = GraphLimits.MaximumSimulationIterations;
            Task run = panel.RunSimulationAsync();
            panel.IsRunning.ShouldBeTrue();
            panel.Summary.ShouldNotBeNull();
            panel.ClearSimulationResultCommand.CanExecute(null).ShouldBeFalse(@"a run is in progress");

            panel.CancelSimulation();
            await run.WaitAsync(TimeSpan.FromSeconds(60));
            panel.ClearSimulationResultCommand.CanExecute(null).ShouldBeTrue();
        }

        [Fact]
        public async Task ClearSimulationResultCommand_Given_AResultWithNoValidIteration_Then_ClearsIt()
        {
            // The scenario saves and exports such a result, and the panel says that it has none (HasResult).
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync();
            harness.Panel.StartSubscriptions();
            harness.Core.SimulationSummary = new SimulationSummaryModel { IterationCount = c_Iterations, FailedIterationCount = c_Iterations };
            Drain(main, pool);
            harness.Panel.HasResult.ShouldBeFalse();
            harness.Dialogs.Confirms = true;

            await ClearAsync(harness, main, pool);

            harness.Core.SimulationSummary.ShouldBeNull();
            harness.Panel.ClearSimulationResultCommand.CanExecute(null).ShouldBeFalse();
        }

        [Fact]
        public async Task ClearSimulationResultCommand_Given_ANo_Then_NothingChanges()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync(await MakeScenarioWithAResultAsync());
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.StartSubscriptions();
            Drain(main, pool);
            harness.Core.IsProjectScenarioUpdated = false;
            SimulationSummaryModel summary = panel.Summary.ShouldNotBeNull();
            harness.Dialogs.Confirms = false;

            await ClearAsync(harness, main, pool);

            harness.Dialogs.Questions.ShouldHaveSingleItem().ShouldBe((
                Resource.ProjectPlan.Titles.Title_ClearSimulationResult,
                Resource.ProjectPlan.Messages.Message_ClearSimulationResult));
            panel.Summary.ShouldBeSameAs(summary);
            panel.Statistics.ShouldNotBeEmpty();
            harness.Core.IsProjectScenarioUpdated.ShouldBeFalse();
        }

        [Fact]
        public async Task ClearSimulationResultCommand_Given_AYes_Then_TheResultGoesAndTheSettingsStay()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = await Harness.MakeAsync();
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.StartSubscriptions();
            Drain(main, pool);
            panel.Iterations = c_Iterations;
            panel.UseRandomSeed = false;
            panel.Seed = 5;
            panel.TargetFinishTime = 40;
            await panel.RunSimulationAsync();
            Drain(main, pool);
            SimulationSettingsModel settings = harness.Core.SimulationSettings;
            using (var iterations = new MemoryStream())
            {
                await panel.WriteSimulationCsvAsync(iterations, SimulationCsvFile.Iterations);
                iterations.Length.ShouldBeGreaterThan(0, @"precondition: the panel holds the iterations of the run");
            }
            harness.Core.IsProjectScenarioUpdated = false;
            harness.Dialogs.Confirms = true;

            await ClearAsync(harness, main, pool);

            harness.Dialogs.Errors.ShouldBeEmpty();
            harness.Core.BuildProjectScenario().SimulationSummary.ShouldBeNull();
            harness.Core.SimulationSettings.ShouldBe(settings);
            harness.Core.IsProjectScenarioUpdated.ShouldBeTrue(@"the scenario has another content than its file");
            panel.HasResult.ShouldBeFalse();
            panel.IsResultStale.ShouldBeFalse();
            panel.Statistics.ShouldBeEmpty();
            panel.Paths.ShouldBeEmpty();
            panel.Activities.ShouldBeEmpty();
            panel.SimulationChartPlotModel.GetPlottables().ShouldBeEmpty();
            panel.StatusText.ShouldBe(Resource.ProjectPlan.Labels.Label_SimulationNoResult);
            panel.ClearSimulationResultCommand.CanExecute(null).ShouldBeFalse();
            panel.ExportCsvFilesCommand.CanExecute(null).ShouldBeFalse();

            // The iterations are not in the scenario, and the panel dropped them too.
            harness.Core.SimulationSummary = new SimulationSummaryModel { IterationCount = 1, ValidIterationCount = 1 };
            Drain(main, pool);
            using var none = new MemoryStream();
            InvalidOperationException ex = await Should.ThrowAsync<InvalidOperationException>(() => panel.WriteSimulationCsvAsync(none, SimulationCsvFile.Iterations));
            ex.Message.ShouldBe(Resource.ProjectPlan.Messages.Message_SimulationNoIterations);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ClearSimulationResultCommand_Given_APlanThatASimulationCannotRun_Then_TheResultStillGoes(bool hasErrors)
        {
            // A copy of a scenario keeps the result. With no activities, or with errors, no run could replace it.
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            ProjectScenarioModel saved = await MakeScenarioWithAResultAsync();
            using Harness harness = await Harness.MakeAsync(saved with
            {
                DependentActivities = hasErrors
                    ? [
                        new DependentActivityModel { Activity = new ActivityModel { Id = 1, DisplayOrder = 1, Name = "A", Duration = 3 }, Dependencies = [2] },
                        new DependentActivityModel { Activity = new ActivityModel { Id = 2, DisplayOrder = 2, Name = "B", Duration = 4 }, Dependencies = [1] },
                    ]
                    : [],
            });
            SimulationChartManagerViewModel panel = harness.Panel;
            panel.StartSubscriptions();
            Drain(main, pool);
            harness.Core.HasCompilationErrors.ShouldBe(hasErrors);
            panel.HasResult.ShouldBeTrue();
            await panel.RunSimulationAsync();
            harness.Dialogs.Errors.ShouldHaveSingleItem(@"precondition: a run is refused");
            panel.HasResult.ShouldBeTrue(@"precondition: the result stays");
            harness.Dialogs.Confirms = true;

            await ClearAsync(harness, main, pool);

            harness.Core.SimulationSummary.ShouldBeNull();
            panel.Statistics.ShouldBeEmpty();
        }

        [Fact]
        public async Task ClearSimulationResultCommand_Given_AScenarioThatLoadsWhileTheQuestionIsOpen_Then_ThatScenarioKeepsItsResult()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            ProjectScenarioModel saved = await MakeScenarioWithAResultAsync();
            using Harness harness = await Harness.MakeAsync(saved);
            harness.Panel.StartSubscriptions();
            Drain(main, pool);
            harness.Dialogs.ConfirmationGate = new TaskCompletionSource<bool>();
            harness.Panel.ClearSimulationResultCommand.Execute(null);
            harness.Dialogs.Questions.ShouldHaveSingleItem();

            harness.Core.ProcessProjectScenario(saved, Guid.NewGuid(), @"Other");
            Drain(main, pool);
            harness.Dialogs.ConfirmationGate.SetResult(true);
            await UntilItEndsAsync(harness, main, pool);

            harness.Core.SimulationSummary.ShouldBe(saved.SimulationSummary);
            harness.Panel.Statistics.ShouldNotBeEmpty();
            harness.Core.IsProjectScenarioUpdated.ShouldBeFalse();
        }

        #endregion
    }
}

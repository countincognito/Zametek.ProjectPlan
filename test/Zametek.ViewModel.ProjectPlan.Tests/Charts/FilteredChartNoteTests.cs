using ScottPlot;
using ScottPlot.Plottables;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// The Gantt chart and the resource chart say when they do not show some parts of the plan (T086): a line above the data
    /// area, in the image too. The note shows only when "Show Hidden" of that chart is off and the build of that chart left
    /// something out. A switch that leaves nothing out of a chart gives no note on that chart. The plan:
    /// <list type="bullet">
    /// <item>1: two days on the Direct resource 1, in the work streams A and B.</item>
    /// <item>2: three days on resource 2, of the type None, in the work stream A.</item>
    /// <item>3: two days on resource 1, after activity 1, with no work stream.</item>
    /// <item>4: two days on the Indirect resource 3.</item>
    /// <item>5: a milestone after activity 2, on no resource.</item>
    /// </list>
    /// The work stream "Empty" has no activity. One test has a plan with no Indirect resource and no activity 4.
    /// </summary>
    public class FilteredChartNoteTests
    {
        // The words of the maintainer (2026-12-04).
        private const string c_Note = @"Filtered: hidden parts are not shown";

        private const int c_A = 1;
        private const int c_B = 2;
        private const int c_Empty = 3;

        private const string c_Direct = @"Direct";
        private const string c_Other = @"Other";
        private const string c_Indirect = @"Indirect";

        // Gantt chart.

        [Theory]
        [InlineData(GroupByMode.None)]
        [InlineData(GroupByMode.Resource)]
        [InlineData(GroupByMode.WorkStream)]
        public void Gantt_Given_NoHiddenPart_Then_NoNote(GroupByMode groupByMode)
        {
            using Harness harness = new(Plan());
            harness.Core.DisplaySettingsViewModel.GanttChartShowMilestones = true;

            harness.Gantt(groupByMode).ShouldBeNull();
        }

        [Theory]
        [InlineData(GroupByMode.None)]
        [InlineData(GroupByMode.Resource)]
        [InlineData(GroupByMode.WorkStream)]
        public void Gantt_Given_AHiddenActivity_Then_TheNote(GroupByMode groupByMode)
        {
            using Harness harness = new(Plan(hiddenActivities: [1]));

            harness.Gantt(groupByMode).ShouldBe(c_Note);
            harness.GanttBarIds().ShouldNotContain(1, "precondition: the chart left out the bar");
        }

        [Theory]
        [InlineData(GroupByMode.None)]
        [InlineData(GroupByMode.Resource)]
        [InlineData(GroupByMode.WorkStream)]
        public void Gantt_Given_AHiddenActivityAndShowHidden_Then_NoNote(GroupByMode groupByMode)
        {
            using Harness harness = new(Plan(hiddenActivities: [1]));
            harness.Core.DisplaySettingsViewModel.GanttChartShowHidden = true;

            harness.Gantt(groupByMode).ShouldBeNull();
            harness.GanttBarIds().ShouldContain(1, "precondition: the chart shows the hidden activity");
        }

        [Theory]
        [InlineData(GroupByMode.None)]
        [InlineData(GroupByMode.Resource)]
        [InlineData(GroupByMode.WorkStream)]
        public void Gantt_Given_AHiddenResource_Then_TheNote(GroupByMode groupByMode)
        {
            // Activity 2 is on resource 2 only, and so it is hidden too. In the groups of resources, the group goes.
            using Harness harness = new(Plan(hiddenResources: [2]));

            harness.Gantt(groupByMode).ShouldBe(c_Note);
        }

        [Theory]
        [InlineData(GroupByMode.None, false)]
        [InlineData(GroupByMode.Resource, false)]
        [InlineData(GroupByMode.WorkStream, true)]
        public void Gantt_Given_AHiddenWorkStreamWhoseActivityIsAlsoInAShownOne_Then_TheNoteOnlyInTheGroupsOfWorkStreams(
            GroupByMode groupByMode,
            bool hasNote)
        {
            // Activity 1 is in A and B, and so it is not hidden. Only the groups of work streams lose something: the group B.
            using Harness harness = new(Plan(hiddenWorkStreams: [c_B]));

            harness.Gantt(groupByMode).ShouldBe(hasNote ? c_Note : null);
            harness.GanttBarIds().ShouldContain(1, "precondition: activity 1 is not hidden");
        }

        [Theory]
        [InlineData(GroupByMode.None)]
        [InlineData(GroupByMode.Resource)]
        [InlineData(GroupByMode.WorkStream)]
        public void Gantt_Given_AHiddenWorkStreamWithNoActivity_Then_NoNote(GroupByMode groupByMode)
        {
            using Harness harness = new(Plan(hiddenWorkStreams: [c_Empty]));
            harness.Core.DisplaySettingsViewModel.GanttChartShowMilestones = true;

            harness.Gantt(groupByMode).ShouldBeNull();
        }

        [Theory]
        [InlineData(GroupByMode.None, false, false)]
        [InlineData(GroupByMode.None, true, true)]
        [InlineData(GroupByMode.Resource, false, false)]
        [InlineData(GroupByMode.Resource, true, true)]
        public void Gantt_Given_AHiddenMilestone_Then_TheNoteOnlyWithShowMilestones(GroupByMode groupByMode, bool showMilestones, bool hasNote)
        {
            // A milestone has no bar: only "Show Milestones" draws it, as an arrow.
            using Harness harness = new(Plan(hiddenActivities: [5]));
            harness.Core.DisplaySettingsViewModel.GanttChartShowMilestones = showMilestones;

            harness.Gantt(groupByMode).ShouldBe(hasNote ? c_Note : null);

            harness.Core.DisplaySettingsViewModel.GanttChartShowHidden = true;
            harness.Gantt(groupByMode).ShouldBeNull();
            harness.GanttBarIds().ShouldNotContain(5, "precondition: the milestone has no bar");
            harness.GanttChart.GanttChartPlotModel.GetPlottables<AnnotatedArrow>().Any().ShouldBe(showMilestones, "precondition");
        }

        // Resource chart.

        [Fact]
        public void ResourceChart_Given_NoHiddenPart_Then_NoNote()
        {
            using Harness harness = new(Plan());
            harness.Core.DisplaySettingsViewModel.ResourceChartShowMilestones = true;

            harness.ResourceChart().ShouldBeNull();
            harness.Legend().ShouldBe([c_Direct, c_Indirect, c_Other], "precondition: each series");
        }

        [Fact]
        public void ResourceChart_Given_AHiddenResource_Then_TheNote()
        {
            using Harness harness = new(Plan(hiddenResources: [2]));

            harness.ResourceChart().ShouldBe(c_Note);
            harness.Legend().ShouldBe([c_Direct, c_Indirect], "precondition: the chart left out the series");
        }

        [Fact]
        public void ResourceChart_Given_AHiddenActivityOfASeriesThatStays_Then_TheNote()
        {
            // The chart takes the days of activity 1 out of the series of resource 1, which keeps activity 3.
            using Harness harness = new(Plan(hiddenActivities: [1]));

            harness.ResourceChart().ShouldBe(c_Note);
            harness.Legend().ShouldBe([c_Direct, c_Indirect, c_Other], "precondition: each series stays");
        }

        [Theory]
        [InlineData(AllocationMode.Resource, false)]
        [InlineData(AllocationMode.Cost, false)]
        [InlineData(AllocationMode.Activity, true)]
        public void ResourceChart_Given_TheHiddenActivityOfAnIndirectResource_Then_TheNoteOnlyWhenTheChartTakesItsDaysOut(
            AllocationMode allocationMode,
            bool hasNote)
        {
            // An Indirect resource works on each day of its range: only the mode Activity takes the days of a hidden activity
            // out, and then the series has no activity left, and it goes.
            using Harness harness = new(Plan(hiddenActivities: [4]));
            harness.Core.DisplaySettingsViewModel.ResourceChartAllocationMode = allocationMode;

            harness.ResourceChart().ShouldBe(hasNote ? c_Note : null);
            harness.Legend().Contains(c_Indirect).ShouldBe(!hasNote, "precondition");
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public void ResourceChart_Given_AHiddenMilestone_Then_TheNoteOnlyWithShowMilestones(bool showMilestones, bool hasNote)
        {
            using Harness harness = new(Plan(hiddenActivities: [5]));
            harness.Core.DisplaySettingsViewModel.ResourceChartShowMilestones = showMilestones;

            harness.ResourceChart().ShouldBe(hasNote ? c_Note : null);
        }

        [Fact]
        public void ResourceChart_Given_AHiddenResourceAndShowHidden_Then_NoNote()
        {
            using Harness harness = new(Plan(hiddenResources: [2]));
            harness.Core.DisplaySettingsViewModel.ResourceChartShowHidden = true;

            harness.ResourceChart().ShouldBeNull();
            harness.Legend().ShouldContain(c_Other, "precondition: the chart shows the hidden resource");
        }

        [Theory]
        [InlineData(c_Empty)]
        [InlineData(c_B)]
        public void ResourceChart_Given_AHiddenWorkStreamThatHidesNoActivity_Then_NoNote(int workStreamId)
        {
            // The resource chart has no groups of work streams: a work stream changes it only through its hidden activities.
            using Harness harness = new(Plan(hiddenWorkStreams: [workStreamId]));
            harness.Core.DisplaySettingsViewModel.ResourceChartShowMilestones = true;

            harness.ResourceChart().ShouldBeNull();
        }

        [Fact]
        public void ResourceChart_Given_EachResourceHidden_Then_TheEmptyChartHasTheNote()
        {
            using Harness harness = new(Plan(hiddenResources: [1, 2, 3]));

            harness.ResourceChart().ShouldBe(c_Note);
            harness.Legend().ShouldBeEmpty("precondition: no series");
        }

        [Fact]
        public void ResourceChart_Given_AScheduleModeWithNoSeries_Then_NoNote()
        {
            // With no Indirect resource, the mode Unscheduled has no series. The chart has nothing to show in this mode, with
            // each part shown too: it leaves nothing out.
            using Harness harness = new(Plan(hiddenResources: [2], withIndirect: false));
            harness.Core.ResourceSeriesSet.Unscheduled.ShouldBeEmpty("precondition: no series in the mode Unscheduled");
            harness.Core.DisplaySettingsViewModel.ResourceChartScheduleMode = ScheduleMode.Unscheduled;

            harness.ResourceChart().ShouldBeNull();
        }

        // Both charts.

        [Theory]
        [InlineData(BaseTheme.Light)]
        [InlineData(BaseTheme.Dark)]
        public void Charts_Given_TheNote_Then_ItIsALineAboveTheDataAreaInTheStyleOfTheAxisTitles(BaseTheme baseTheme)
        {
            using Harness harness = new(Plan(hiddenResources: [2]));
            harness.Core.BaseTheme = baseTheme;
            harness.Gantt(GroupByMode.None).ShouldBe(c_Note, "precondition");
            harness.ResourceChart().ShouldBe(c_Note, "precondition");

            foreach (Plot plot in new[] { harness.GanttChart.GanttChartPlotModel, harness.ResourceChartManager.ResourceChartPlotModel })
            {
                LabelStyle note = plot.Axes.Title.Label;
                LabelStyle axisTitle = plot.Axes.Bottom.Label;

                note.FontSize.ShouldBe(axisTitle.FontSize);
                note.FontSize.ShouldBe(PlotHelper.FontSize);
                note.Bold.ShouldBeFalse();
                note.ForeColor.ShouldBe(axisTitle.ForeColor);
                note.FontName.ShouldBe(axisTitle.FontName);
                note.BackgroundColor.ShouldBe(axisTitle.BackgroundColor, "no fill");
                note.BorderColor.ShouldBe(axisTitle.BorderColor, "no box");
            }
        }

        [Fact]
        public void Charts_Given_TheNote_Then_ItTakesALineAboveTheDataAreaAndNothingElseMoves()
        {
            using Harness harness = new(Plan(hiddenResources: [2]));
            harness.Gantt(GroupByMode.None).ShouldBe(c_Note, "precondition");
            harness.ResourceChart().ShouldBe(c_Note, "precondition");

            foreach (Plot plot in new[] { harness.GanttChart.GanttChartPlotModel, harness.ResourceChartManager.ResourceChartPlotModel })
            {
                PixelRect withNote = DataRect(plot);
                plot.Axes.Title.IsVisible = false;
                PixelRect withNoNote = DataRect(plot);

                withNote.Top.ShouldBeGreaterThan(withNoNote.Top);
                (withNote.Left, withNote.Right, withNote.Bottom).ShouldBe((withNoNote.Left, withNoNote.Right, withNoNote.Bottom));
            }
        }

        [Fact]
        public void Charts_Given_ASwitchThatChangesWithNoCompile_Then_TheNoteComesAndGoes()
        {
            using var main = new MainThreadSequencerScope();
            using var pool = new TaskpoolSequencerScope();
            using Harness harness = new(Plan());
            harness.Core.AutoCompile = false;
            harness.GanttChart.StartSubscriptions();
            harness.ResourceChartManager.StartSubscriptions();
            SequencerScopes.Drain(main, pool);
            int compilations = harness.Core.CompilationOutputRevision;

            Note(harness.GanttChart.GanttChartPlotModel).ShouldBeNull();
            Note(harness.ResourceChartManager.ResourceChartPlotModel).ShouldBeNull();

            // The switch of an activity, in the grid.
            harness.Core.RawActivities.Single(x => x.Id == 1).IsHiddenFromCharts = true;
            SequencerScopes.Drain(main, pool);
            Note(harness.GanttChart.GanttChartPlotModel).ShouldBe(c_Note);
            Note(harness.ResourceChartManager.ResourceChartPlotModel).ShouldBe(c_Note);

            // "Show Hidden" of one chart.
            harness.Core.DisplaySettingsViewModel.ResourceChartShowHidden = true;
            SequencerScopes.Drain(main, pool);
            Note(harness.GanttChart.GanttChartPlotModel).ShouldBe(c_Note);
            Note(harness.ResourceChartManager.ResourceChartPlotModel).ShouldBeNull();

            // The switch off again.
            harness.Core.DisplaySettingsViewModel.ResourceChartShowHidden = false;
            harness.Core.RawActivities.Single(x => x.Id == 1).IsHiddenFromCharts = false;
            SequencerScopes.Drain(main, pool);
            Note(harness.GanttChart.GanttChartPlotModel).ShouldBeNull();
            Note(harness.ResourceChartManager.ResourceChartPlotModel).ShouldBeNull();

            // A resource, as its manager gives it to the core.
            harness.Core.SetResourceChartVisibility(new Dictionary<int, bool> { [2] = true });
            SequencerScopes.Drain(main, pool);
            Note(harness.GanttChart.GanttChartPlotModel).ShouldBe(c_Note);
            Note(harness.ResourceChartManager.ResourceChartPlotModel).ShouldBe(c_Note);

            harness.Core.CompilationOutputRevision.ShouldBe(compilations, "no switch compiles");
        }

        // The text of the note on the plot, or null with no note.
        private static string? Note(Plot plot) =>
            plot.Axes.Title.IsVisible && !string.IsNullOrWhiteSpace(plot.Axes.Title.Label.Text)
                ? plot.Axes.Title.Label.Text
                : null;

        private static PixelRect DataRect(Plot plot)
        {
            plot.RenderInMemory(800, 600);
            return plot.RenderManager.LastRender.DataRect;
        }

        private static ProjectScenarioModel Plan(
            int[]? hiddenActivities = null,
            int[]? hiddenResources = null,
            int[]? hiddenWorkStreams = null,
            bool withIndirect = true)
        {
            ProjectScenarioModel scenario = CoreViewModelFixture.CreateProjectScenario(0);
            hiddenActivities ??= [];
            hiddenResources ??= [];
            hiddenWorkStreams ??= [];

            DependentActivityModel Activity(int id, int duration, int[] resources, int[] workStreams, int[]? dependencies = null) => new()
            {
                Dependencies = [.. dependencies ?? []],
                Activity = new ActivityModel
                {
                    Id = id,
                    DisplayOrder = id,
                    Name = duration == 0 ? $@"Milestone {id}" : $@"Activity {id}",
                    Duration = duration,
                    TargetResources = [.. resources],
                    TargetWorkStreams = [.. workStreams],
                    IsHiddenFromCharts = hiddenActivities.Contains(id),
                },
            };

            ResourceModel Resource(int id, string name, InterActivityAllocationType type) => new()
            {
                Id = id,
                Name = name,
                DisplayOrder = id,
                ColorFormat = ColorHelper.Random(),
                InterActivityAllocationType = type,
                IsHiddenFromCharts = hiddenResources.Contains(id),
            };

            WorkStreamModel WorkStream(int id, string name) => new()
            {
                Id = id,
                Name = name,
                DisplayOrder = id,
                IsHiddenFromCharts = hiddenWorkStreams.Contains(id),
            };

            return scenario with
            {
                DependentActivities =
                [
                    Activity(1, 2, [1], [c_A, c_B]),
                    Activity(2, 3, [2], [c_A]),
                    Activity(3, 2, [1], [], dependencies: [1]),
                    .. withIndirect ? [Activity(4, 2, [3], [])] : Array.Empty<DependentActivityModel>(),
                    Activity(5, 0, [], [], dependencies: [2]),
                ],
                ResourceSettings = scenario.ResourceSettings with
                {
                    Resources =
                    [
                        Resource(1, c_Direct, InterActivityAllocationType.Direct),
                        Resource(2, c_Other, InterActivityAllocationType.None),
                        .. withIndirect ? [Resource(3, c_Indirect, InterActivityAllocationType.Indirect)] : Array.Empty<ResourceModel>(),
                    ],
                },
                WorkStreamSettings = new WorkStreamSettingsModel
                {
                    WorkStreams = [WorkStream(c_A, @"A"), WorkStream(c_B, @"B"), WorkStream(c_Empty, @"Empty")],
                },
            };
        }

        private sealed class Harness
            : IDisposable
        {
            public Harness(ProjectScenarioModel plan)
            {
                Core = CoreViewModelFixture.Create();
                Core.ProcessProjectScenario(plan, Guid.NewGuid(), @"Plan");
                Core.BuildResourceSeriesSet();

                var calculator = new DateTimeCalculator(TimeProvider.System);
                GanttChart = new GanttChartManagerViewModel(
                    Core,
                    CoreViewModelFixture.CreateSettingService(),
                    CoreViewModelFixture.CreateDialogService(),
                    calculator,
                    new ScottPlotImageExporter(),
                    CoreViewModelFixture.CreateUIDispatcher());
                ResourceChartManager = new ResourceChartManagerViewModel(
                    Core,
                    CoreViewModelFixture.CreateSettingService(),
                    CoreViewModelFixture.CreateDialogService(),
                    calculator,
                    new ScottPlotImageExporter(),
                    CoreViewModelFixture.CreateUIDispatcher());
            }

            public CoreViewModel Core { get; }

            public GanttChartManagerViewModel GanttChart { get; }

            public ResourceChartManagerViewModel ResourceChartManager { get; }

            // The note of the Gantt chart, built in this mode of groups.
            public string? Gantt(GroupByMode groupByMode)
            {
                Core.DisplaySettingsViewModel.GanttChartGroupByMode = groupByMode;
                GanttChart.BuildGanttChartPlotModel();
                return Note(GanttChart.GanttChartPlotModel);
            }

            // The activities with a bar in the last build of the Gantt chart.
            public int[] GanttBarIds() =>
                [.. GanttChart.GanttChartPlotModel.GetPlottables<BarPlot>().SelectMany(x => x.Bars).OfType<AnnotatedBar>()
                    .Select(x => x.ActivityId).Where(x => x != 0).Distinct().Order()];

            // The note of the resource chart.
            public string? ResourceChart()
            {
                ResourceChartManager.BuildResourceChartPlotModel();
                return Note(ResourceChartManager.ResourceChartPlotModel);
            }

            // The series in the last build of the resource chart.
            public string[] Legend() =>
                [.. ResourceChartManager.ResourceChartPlotModel.GetPlottables<Scatter>().Select(x => x.LegendText).Order()];

            public void Dispose()
            {
                ResourceChartManager.Dispose();
                GanttChart.Dispose();
                Core.Dispose();
            }
        }
    }
}

using ScottPlot;
using ScottPlot.Plottables;
using Shouldly;
using System;
using System.Linq;
using Xunit;
using Zametek.Common.ProjectPlan;
using Zametek.Maths.Graphs;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// The ticks of the resource axis of the resource chart (T085). Each series adds 0 or 1 on a day, and so the top of the
    /// axis can be the count of the series that the chart shows. The ticks go from 0 to that count, both included. In the
    /// plan of these tests, each resource has one activity from day 0, and so day 0 has the highest headcount (except in the
    /// plan of the last test). ScottPlot draws only the ticks inside the axis, and so each test also reads the ticks when the
    /// user zooms out: these are all the ticks of the chart.
    /// </summary>
    public class ResourceChartTickTests
    {
        [Fact]
        public void BuildResourceChartPlotModel_Given_NoSeriesToShow_Then_TheTicksAre0And1()
        {
            // Each resource is hidden. The chart keeps its frame, with a resource axis from 0 to 1.
            using Harness harness = new(resources: 3, hiddenResources: [1, 2, 3]);

            harness.Build().ShouldBe(0, "precondition: no series");

            harness.Ticks().ShouldBe([(0.0, @"0"), (1.0, @"1")]);
            harness.Top().ShouldBe(1.0);
            harness.TicksZoomedOut().ShouldBe([(0.0, @"0"), (1.0, @"1")]);
        }

        [Fact]
        public void BuildResourceChartPlotModel_Given_OneSeries_Then_TheTicksAre0And1AndTheTopHasATick()
        {
            using Harness harness = new(resources: 1, hiddenResources: []);

            harness.Build().ShouldBe(1, "precondition: one series");

            harness.Ticks().ShouldBe([(0.0, @"0"), (1.0, @"1")]);
            harness.Top().ShouldBe(1.0);
            harness.TicksZoomedOut().ShouldBe([(0.0, @"0"), (1.0, @"1")]);
        }

        [Fact]
        public void BuildResourceChartPlotModel_Given_ThreeSeriesThatWorkOnTheSameDay_Then_TheTicksGoFrom0To3AndTheTopHasATick()
        {
            using Harness harness = new(resources: 3, hiddenResources: []);

            harness.Build().ShouldBe(3, "precondition: three series");

            harness.Ticks().ShouldBe([(0.0, @"0"), (1.0, @"1"), (2.0, @"2"), (3.0, @"3")]);
            harness.Top().ShouldBe(3.0);
            harness.TicksZoomedOut().ShouldBe([(0.0, @"0"), (1.0, @"1"), (2.0, @"2"), (3.0, @"3")]);
        }

        [Fact]
        public void BuildResourceChartPlotModel_Given_ThreeSeriesWithOneHidden_Then_TheTicksGoFrom0ToTheCountOfTheShownSeries()
        {
            using Harness harness = new(resources: 3, hiddenResources: [3]);

            harness.Build().ShouldBe(2, "precondition: two series are shown");

            harness.Ticks().ShouldBe([(0.0, @"0"), (1.0, @"1"), (2.0, @"2")]);
            harness.Top().ShouldBe(2.0);
            harness.TicksZoomedOut().ShouldBe([(0.0, @"0"), (1.0, @"1"), (2.0, @"2")]);

            // With "Show Hidden", the chart shows the third series again, and its tick too.
            harness.Core.DisplaySettingsViewModel.ResourceChartShowHidden = true;
            harness.Build().ShouldBe(3, "precondition: three series with Show Hidden");

            harness.Ticks().ShouldBe([(0.0, @"0"), (1.0, @"1"), (2.0, @"2"), (3.0, @"3")]);
            harness.Top().ShouldBe(3.0);
            harness.TicksZoomedOut().ShouldBe([(0.0, @"0"), (1.0, @"1"), (2.0, @"2"), (3.0, @"3")]);
        }

        [Fact]
        public void BuildResourceChartPlotModel_Given_ThreeSeriesOneAfterTheOther_Then_TheTicksGoTo3AndTheChartDrawsOnlyThoseInsideTheAxis()
        {
            // The three activities follow each other, and so the highest headcount is 1. The ticks 2 and 3 are above the
            // top of the axis, and the chart does not draw them until the user zooms out.
            using Harness harness = new(resources: 3, hiddenResources: [], oneAfterTheOther: true);

            harness.Build().ShouldBe(3, "precondition: three series");

            harness.Top().ShouldBe(1.0);
            harness.Ticks().ShouldBe([(0.0, @"0"), (1.0, @"1")]);
            harness.TicksZoomedOut().ShouldBe([(0.0, @"0"), (1.0, @"1"), (2.0, @"2"), (3.0, @"3")]);
        }

        private sealed class Harness
            : IDisposable
        {
            public Harness(int resources, int[] hiddenResources, bool oneAfterTheOther = false)
            {
                Core = CoreViewModelFixture.Create();
                Core.ProcessProjectScenario(Plan(resources, oneAfterTheOther), Guid.NewGuid(), @"Plan");
                Core.BuildResourceSeriesSet();

                if (hiddenResources.Length > 0)
                {
                    Core.SetResourceChartVisibility(hiddenResources.ToDictionary(x => x, _ => true));
                }

                ResourceChart = new ResourceChartManagerViewModel(
                    Core,
                    CoreViewModelFixture.CreateSettingService(),
                    CoreViewModelFixture.CreateDialogService(),
                    new DateTimeCalculator(TimeProvider.System),
                    new ScottPlotImageExporter(),
                    CoreViewModelFixture.CreateUIDispatcher());
            }

            public CoreViewModel Core { get; }

            public ResourceChartManagerViewModel ResourceChart { get; }

            // The count of the series that the chart shows.
            public int Build()
            {
                ResourceChart.BuildResourceChartPlotModel();
                return ResourceChart.ResourceChartPlotModel.GetPlottables<Scatter>().Count();
            }

            // The ticks that the chart draws on the resource axis. The tick generator of ScottPlot gives them only after a
            // render, and it gives only the ticks inside the axis.
            public (double Position, string Label)[] Ticks()
            {
                Plot plot = ResourceChart.ResourceChartPlotModel;
                plot.RenderInMemory(600, 400);
                return [.. plot.Axes.Left.TickGenerator.Ticks.Select(x => (x.Position, x.Label))];
            }

            // All the ticks of the resource axis: the user zooms out until the axis goes from -1 to 100.
            public (double Position, string Label)[] TicksZoomedOut()
            {
                ResourceChart.ResourceChartPlotModel.Axes.SetLimitsY(-1.0, 100.0);
                return Ticks();
            }

            public double Top() => ResourceChart.ResourceChartPlotModel.Axes.GetLimits().Top;

            public void Dispose()
            {
                ResourceChart.Dispose();
                Core.Dispose();
            }

            // Resource n works on activity n, of two days. With no dependency, each activity goes from day 0 to day 1. One
            // after the other, each activity depends on the one before it.
            private static ProjectScenarioModel Plan(int resources, bool oneAfterTheOther)
            {
                ProjectScenarioModel scenario = CoreViewModelFixture.CreateProjectScenario(0);
                int[] ids = [.. Enumerable.Range(1, resources)];

                return scenario with
                {
                    DependentActivities =
                    [
                        .. ids.Select(id => new DependentActivityModel
                        {
                            Dependencies = oneAfterTheOther && id > 1 ? [id - 1] : [],
                            Activity = new ActivityModel
                            {
                                Id = id,
                                DisplayOrder = id,
                                Name = $@"Activity {id}",
                                Duration = 2,
                                TargetResources = [id],
                            },
                        }),
                    ],
                    ResourceSettings = scenario.ResourceSettings with
                    {
                        Resources =
                        [
                            .. ids.Select(id => new ResourceModel
                            {
                                Id = id,
                                Name = $@"Resource {id}",
                                DisplayOrder = id,
                                ColorFormat = ColorHelper.Random(),
                                InterActivityAllocationType = InterActivityAllocationType.Direct,
                            }),
                        ],
                    },
                };
            }
        }
    }
}

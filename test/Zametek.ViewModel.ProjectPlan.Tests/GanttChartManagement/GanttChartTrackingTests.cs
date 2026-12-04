using ScottPlot.Plottables;
using Shouldly;
using System;
using System.Linq;
using Xunit;
using Zametek.Common.ProjectPlan;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// The overlay of the tracked progress on a Gantt bar (T096, issue 126). With dates on, its right edge is where the
    /// completed working days of the activity end, and not a share of the calendar days of the bar.
    /// </summary>
    public class GanttChartTrackingTests
    {
        private static readonly DateTimeOffset s_Monday = new(2026, 1, 5, 0, 0, 0, TimeSpan.Zero);

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BuildGanttChartPlotModel_Given_TrackersOnBarsOverAWeekend_Then_EachOverlayEndsWhereItsCompletedWorkingDaysEnd(bool showDates)
        {
            // In the mode Weekends, from Monday 5 January 2026 (d0):
            // - activity 2 (days 2 to 8, Wednesday to the next Thursday) is 50 % done: 3 days, which end on Friday. Thus, the
            //   overlay ends on the next Monday (d0 + 7). Before, it ended on Sunday (d0 + 6).
            // - activity 4 (days 3 to 6, Thursday to the next Tuesday) is 50 % done: 1.5 days, to Friday at 12:00
            //   (d0 + 4.5). Before, it ended on Saturday at 12:00 (d0 + 5.5).
            // - activities 1 and 3 have no tracker, and so no overlay.
            // With dates off, the axis counts working days, and each edge is a share of the bar, as before.
            using CoreViewModel core = CoreViewModelFixture.Create();
            core.RequestedProjectStart = s_Monday;
            core.GraphSettings = CoreViewModelFixture.DefaultGraphSettings;
            core.DisplaySettingsViewModel.NonWorkingDayMode = NonWorkingDayMode.Weekends;
            core.DisplaySettingsViewModel.ShowDates = showDates;
            core.DisplaySettingsViewModel.GanttChartShowTracking = true;
            core.AddManagedActivities(
            [
                new DependentActivityModel { Activity = new ActivityModel { Id = 1, DisplayOrder = 1, Duration = 2 } },
                new DependentActivityModel
                {
                    Dependencies = [1],
                    Activity = new ActivityModel { Id = 2, DisplayOrder = 2, Duration = 6, Trackers = [Tracker(2, 50)] },
                },
                new DependentActivityModel { Activity = new ActivityModel { Id = 3, DisplayOrder = 3, Duration = 3 } },
                new DependentActivityModel
                {
                    Dependencies = [3],
                    Activity = new ActivityModel { Id = 4, DisplayOrder = 4, Duration = 3, Trackers = [Tracker(4, 50)] },
                },
            ]);
            core.RunCompile();
            core.ProjectStart.Date.ShouldBe(s_Monday.Date, "precondition: day 0 is the Monday");

            var calculator = new DateTimeCalculator(TimeProvider.System)
            {
                ProjectStart = s_Monday,
                NonWorkingDayMode = NonWorkingDayMode.Weekends,
            };
            using var gantt = new GanttChartManagerViewModel(
                core,
                CoreViewModelFixture.CreateSettingService(),
                CoreViewModelFixture.CreateDialogService(),
                calculator,
                new ScottPlotImageExporter(),
                CoreViewModelFixture.CreateUIDispatcher());

            gantt.BuildGanttChartPlotModel();

            AnnotatedBar[] bars = [.. gantt.GanttChartPlotModel.GetPlottables<BarPlot>().First().Bars.OfType<AnnotatedBar>()];
            Rectangle[] overlays = [.. gantt.GanttChartPlotModel.GetPlottables<Rectangle>().Where(x => x.GetType() == typeof(Rectangle))];

            double d0 = showDates ? s_Monday.Date.ToOADate() : 0.0;
            (double Start, double End)[] expected = showDates
                ? [(d0 + 2, d0 + 7), (d0 + 3, d0 + 4.5)]
                : [(2, 5), (3, 4.5)];
            bars.Single(x => x.ActivityId == 2).ValueBase.ShouldBe(expected[0].Start, "precondition: the start of the bar of activity 2");
            bars.Single(x => x.ActivityId == 4).ValueBase.ShouldBe(expected[1].Start, "precondition: the start of the bar of activity 4");

            overlays.Select(x => (x.X1, x.X2)).OrderBy(x => x.X1).ShouldBe(expected);
        }

        private static ActivityTrackerModel Tracker(int activityId, int percentageComplete) =>
            new() { Time = 0, ActivityId = activityId, PercentageComplete = percentageComplete };
    }
}

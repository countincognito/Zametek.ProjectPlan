using Shouldly;
using System;
using System.Linq;
using Xunit;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// A constraint above the largest time of the compiler. The calendar counted to its date and back, one day at a time: the
    /// load of a plan with a constraint of 1,000,000 days took more than a minute, and the load of a plan with the largest
    /// whole number failed. Such a constraint now has a number and no date, and the compiler refuses it.
    /// </summary>
    public class ManagedActivityConstraintBeyondLimitTests
    {
        private const int c_ActivityId = 3;

        private static readonly DateTimeOffset s_ProjectStart = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

        [Theory]
        [InlineData(GraphLimits.MaximumTimeValue + 1)]
        [InlineData(1_000_000)]
        [InlineData(int.MaxValue)]
        public void ProcessProjectScenario_Given_AMinimumEarliestStartTimeAboveTheLimit_Then_TheCompileGivesP0080(int time)
        {
            using CoreViewModel core = Load(minimumEarliestStartTime: time);
            IManagedActivityViewModel activity = ActivityOf(core);

            activity.MinimumEarliestStartTime.ShouldBe(time);
            activity.MinimumEarliestStartDateTime.ShouldBeNull();
            core.GraphCompilation.CompilationErrors.Select(x => x.ErrorCode).ShouldBe([GraphCompilationErrorCode.P0080]);
        }

        [Theory]
        [InlineData(GraphLimits.MaximumTimeValue + 1)]
        [InlineData(1_000_000)]
        [InlineData(int.MaxValue)]
        public void ProcessProjectScenario_Given_AMaximumLatestFinishTimeAboveTheLimit_Then_TheCompileGivesP0080(int time)
        {
            using CoreViewModel core = Load(maximumLatestFinishTime: time);
            IManagedActivityViewModel activity = ActivityOf(core);

            activity.MaximumLatestFinishTime.ShouldBe(time);
            activity.MaximumLatestFinishDateTime.ShouldBeNull();
            core.GraphCompilation.CompilationErrors.Select(x => x.ErrorCode).ShouldBe([GraphCompilationErrorCode.P0080]);
        }

        [Fact]
        public void SetProjectStartAndCalendar_Given_ConstraintsAboveTheLimit_Then_TheyKeepTheirNumbers()
        {
            // A new start and a new calendar count the numbers again from the dates. These constraints have none, and a count
            // from no date would remove them: the plan would then compile without them.
            using CoreViewModel core = Load(minimumEarliestStartTime: 1_000_000, maximumLatestFinishTime: 2_000_000);
            IManagedActivityViewModel activity = ActivityOf(core);

            activity.SetProjectStart(s_ProjectStart.AddDays(7));
            activity.UpdateEarliestStartAndLatestFinishDateTimes();

            activity.MinimumEarliestStartTime.ShouldBe(1_000_000);
            activity.MaximumLatestFinishTime.ShouldBe(2_000_000);
        }

        [Fact]
        public void Constraints_Given_NumbersAboveTheLimit_Then_ANumberInsideItHasADateAgainAndNoNumberRemovesThem()
        {
            using CoreViewModel core = Load(minimumEarliestStartTime: 1_000_000, maximumLatestFinishTime: 2_000_000);
            IManagedActivityViewModel activity = ActivityOf(core);

            activity.MinimumEarliestStartTime = 10;
            activity.MaximumLatestFinishTime = null;

            activity.MinimumEarliestStartTime.ShouldBe(10);
            activity.MinimumEarliestStartDateTime.ShouldBe(new DateTime(2024, 1, 11));
            activity.MaximumLatestFinishTime.ShouldBeNull();
            activity.MaximumLatestFinishDateTime.ShouldBeNull();
        }

        #region Helpers

        private static IManagedActivityViewModel ActivityOf(CoreViewModel core) => core.RawActivities.Single(x => x.Id == c_ActivityId);

        // Three activities in a chain, with a calendar that works every day. The constraints are on the last one.
        private static CoreViewModel Load(
            int? minimumEarliestStartTime = null,
            int? maximumLatestFinishTime = null)
        {
            ProjectScenarioModel scenario = CoreViewModelFixture.CreateProjectScenario(3);
            CoreViewModel core = CoreViewModelFixture.Create();
            core.ProcessProjectScenario(
                scenario with
                {
                    ProjectStart = s_ProjectStart,
                    Today = s_ProjectStart,
                    DependentActivities =
                    [
                        .. scenario.DependentActivities.Select(x => x with
                        {
                            Activity = x.Activity with
                            {
                                TargetResources = [],
                                MinimumEarliestStartTime = x.Activity.Id == c_ActivityId ? minimumEarliestStartTime : null,
                                MaximumLatestFinishTime = x.Activity.Id == c_ActivityId ? maximumLatestFinishTime : null,
                            },
                        }),
                    ],
                    DisplaySettings = scenario.DisplaySettings with { NonWorkingDayMode = NonWorkingDayMode.None },
                },
                Guid.NewGuid(),
                @"Plan");
            return core;
        }

        #endregion
    }
}

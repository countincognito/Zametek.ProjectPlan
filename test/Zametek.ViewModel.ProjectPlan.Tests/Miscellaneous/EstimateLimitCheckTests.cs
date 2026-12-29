using Shouldly;
using System;
using System.Linq;
using Xunit;
using Zametek.Maths.Graphs;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// The check on its own, with activities that hold estimates as a file can give them. The activities of the core are
    /// pulled into the rule O &lt;= ML &lt;= P when they load, and CoreViewModelEstimateLimitTests has the tests with them.
    /// </summary>
    public class EstimateLimitCheckTests
    {
        private const int c_AboveLimit = GraphLimits.MaximumTimeValue + 1;

        private static DependentActivity Activity(int id, int mostLikely, int? optimistic, int? pessimistic) =>
            new(id, duration: 1, canBeRemoved: false)
            {
                MostLikelyDuration = mostLikely,
                OwnOptimisticDuration = optimistic,
                OwnPessimisticDuration = pessimistic,
            };

        [Fact]
        public void FindProblem_Given_NoList_Then_Throws()
        {
            Should.Throw<ArgumentNullException>(() => EstimateLimitCheck.FindProblem(null!));
        }

        [Fact]
        public void FindProblem_Given_NoActivities_Then_ThereIsNone()
        {
            EstimateLimitCheck.FindProblem([]).ShouldBeNull();
        }

        [Theory]
        // A milestone takes no time, and so its own estimates do not count.
        [InlineData(0, null, c_AboveLimit)]
        [InlineData(0, c_AboveLimit, c_AboveLimit)]
        // An optimistic duration above the most likely duration is the most likely duration.
        [InlineData(5, c_AboveLimit, 6)]
        // The compiler names the duration of an activity that has no estimates of its own.
        [InlineData(c_AboveLimit, null, null)]
        public void FindProblem_Given_NoEffectiveEstimateAboveTheLimit_Then_ThereIsNone(int mostLikely, int? optimistic, int? pessimistic)
        {
            EstimateLimitCheck.FindProblem([Activity(1, mostLikely, optimistic, pessimistic)]).ShouldBeNull();
        }

        [Fact]
        public void FindProblem_Given_APessimisticDurationBelowTheMostLikelyDuration_Then_ItHasTheValueThatTheScheduleUses()
        {
            string problem = EstimateLimitCheck.FindProblem([Activity(1, 2, 1, 3), Activity(2, c_AboveLimit, null, 5)]).ShouldNotBeNull();

            problem.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Skip(1).ShouldBe(
            [
                @"Activity 2 -> MostLikelyDuration is 100001, which is outside the supported range of 0 to 100000",
                @"Activity 2 -> PessimisticDuration is 100001, which is outside the supported range of 0 to 100000",
            ]);
        }
    }
}

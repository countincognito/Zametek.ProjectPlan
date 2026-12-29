using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Zametek.Common.ProjectPlan;
using Zametek.Maths.Graphs;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// A plan with an estimate above the largest time of the compiler does not compile. The compiler knows the expected
    /// duration only. A plan with a pessimistic duration of 150,000 days compiled, because its expected duration was below the
    /// limit, and the simulation then took the activity as certain, with no message.
    /// </summary>
    public class CoreViewModelEstimateLimitTests
    {
        private const int c_Limit = GraphLimits.MaximumTimeValue;

        [Fact]
        public void RunCompile_Given_APessimisticDurationAboveTheLimit_Then_P0080NamesItAndThereIsNoSchedule()
        {
            using CoreViewModel core = Compile(new ActivityModel { Id = 1, OptimisticDuration = 5, MostLikelyDuration = 10, PessimisticDuration = 150_000 });

            core.RawActivities.Single().Duration.ShouldBeLessThan(c_Limit, @"precondition: the compiler takes the duration");
            core.HasCompilationErrors.ShouldBeTrue();
            IGraphCompilationError error = core.GraphCompilation.CompilationErrors.ShouldHaveSingleItem();
            error.ErrorCode.ShouldBe(GraphCompilationErrorCode.P0080);
            LinesOf(error).ShouldBe(
            [
                Resource.ProjectPlan.Messages.Message_PlanLimitsExceeded,
                @"Activity 1 -> PessimisticDuration is 150000, which is outside the supported range of 0 to 100000",
            ]);
            core.GraphCompilation.ResourceSchedules.ShouldBeEmpty();
            core.GraphCompilation.DependentActivities.Select(x => x.Id).ShouldBe([1]);
        }

        [Fact]
        public void RunCompile_Given_AMostLikelyDurationAboveTheLimitAndAnOptimisticDuration_Then_P0080NamesTheMostLikelyDuration()
        {
            using CoreViewModel core = Compile(new ActivityModel { Id = 1, OptimisticDuration = 0, MostLikelyDuration = c_Limit + 1 });

            core.RawActivities.Single().Duration.ShouldBeLessThan(c_Limit, @"precondition: the compiler takes the duration");

            // The pessimistic duration follows the most likely duration, and the activity does not hold one.
            LinesOf(core.GraphCompilation.CompilationErrors.ShouldHaveSingleItem()).Skip(1)
                .ShouldBe([@"Activity 1 -> MostLikelyDuration is 100001, which is outside the supported range of 0 to 100000"]);
        }

        [Fact]
        public void RunCompile_Given_EachEstimateAboveTheLimit_Then_TheErrorOfTheCompilerStaysAndP0080NamesEachOfThem()
        {
            using CoreViewModel core = Compile(new ActivityModel { Id = 1, OptimisticDuration = 100_001, MostLikelyDuration = 100_002, PessimisticDuration = 100_003 });

            List<IGraphCompilationError> errors = [.. core.GraphCompilation.CompilationErrors];
            errors.Select(x => x.ErrorCode).ShouldBe([GraphCompilationErrorCode.P0080, GraphCompilationErrorCode.P0080]);
            errors[0].ErrorMessage.ShouldContain(@"Activity 1 -> Duration is 100002");
            LinesOf(errors[1]).Skip(1).ShouldBe(
            [
                @"Activity 1 -> OptimisticDuration is 100001, which is outside the supported range of 0 to 100000",
                @"Activity 1 -> MostLikelyDuration is 100002, which is outside the supported range of 0 to 100000",
                @"Activity 1 -> PessimisticDuration is 100003, which is outside the supported range of 0 to 100000",
            ]);
        }

        [Theory]
        [InlineData(1, 1, c_Limit)]
        [InlineData(0, c_Limit, c_Limit)]
        [InlineData(c_Limit, c_Limit, c_Limit)]
        // A milestone has no uncertainty, and so it takes 0 days.
        [InlineData(0, 0, 150_000)]
        // An optimistic duration above the most likely duration is the most likely duration.
        [InlineData(150_000, 5, 6)]
        public void RunCompile_Given_EstimatesInTheLimit_Then_ThePlanCompiles(int optimistic, int mostLikely, int pessimistic)
        {
            using CoreViewModel core = Compile(new ActivityModel { Id = 1, OptimisticDuration = optimistic, MostLikelyDuration = mostLikely, PessimisticDuration = pessimistic });

            core.GraphCompilation.CompilationErrors.ShouldBeEmpty();
            core.HasCompilationErrors.ShouldBeFalse();
        }

        [Theory]
        [InlineData(null)]
        [InlineData(150_000)]
        public void RunCompile_Given_ADurationAboveTheLimitAndNoEstimates_Then_OnlyTheCompilerNamesIt(int? mostLikely)
        {
            using CoreViewModel core = Compile(new ActivityModel { Id = 1, Duration = 150_000, MostLikelyDuration = mostLikely });

            LinesOf(core.GraphCompilation.CompilationErrors.ShouldHaveSingleItem()).Skip(1)
                .ShouldBe([@"Activity 1 -> Duration is 150000, which is outside the supported range of 0 to 100000"]);
        }

        [Fact]
        public void RunCompile_Given_ADurationAndAnEstimateOfTwoActivitiesAboveTheLimit_Then_TheErrorsNameBoth()
        {
            using CoreViewModel core = Compile(
                new ActivityModel { Id = 1, Duration = 150_000 },
                new ActivityModel { Id = 2, MostLikelyDuration = 10, PessimisticDuration = 160_000 });

            List<IGraphCompilationError> errors = [.. core.GraphCompilation.CompilationErrors];
            errors.Select(x => x.ErrorCode).ShouldBe([GraphCompilationErrorCode.P0080, GraphCompilationErrorCode.P0080]);
            LinesOf(errors[0]).Skip(1).ShouldHaveSingleItem().ShouldStartWith(@"Activity 1 -> Duration is 150000,");
            LinesOf(errors[1]).Skip(1).ShouldHaveSingleItem().ShouldStartWith(@"Activity 2 -> PessimisticDuration is 160000,");
        }

        [Fact]
        public void RunCompile_Given_AnotherErrorToo_Then_BothErrorsAreThereAndTheOtherOneIsTheFirst()
        {
            using CoreViewModel core = Compile(
            [
                new DependentActivityModel { Activity = new ActivityModel { Id = 1, MostLikelyDuration = 10, PessimisticDuration = 150_000 }, Dependencies = [99] },
            ]);

            core.GraphCompilation.CompilationErrors.Select(x => x.ErrorCode)
                .ShouldBe([GraphCompilationErrorCode.P0010, GraphCompilationErrorCode.P0080]);
        }

        [Fact]
        public void RunCompile_Given_AnEstimateAboveTheLimit_Then_TheErrorHasTheWordsOfTheCompiler()
        {
            // The texts of the compiler are internal, and so the application has its own copy of them.
            using CoreViewModel byTheCompiler = Compile(new ActivityModel { Id = 7, Duration = 150_000 });
            using CoreViewModel byTheCheck = Compile(new ActivityModel { Id = 7, MostLikelyDuration = 10, PessimisticDuration = 150_000 });

            string expected = byTheCompiler.GraphCompilation.CompilationErrors.ShouldHaveSingleItem().ErrorMessage
                .Replace(@" Duration ", @" PessimisticDuration ", StringComparison.Ordinal);

            byTheCheck.GraphCompilation.CompilationErrors.ShouldHaveSingleItem().ErrorMessage.ShouldBe(expected);
        }

        [Fact]
        public void RunCompile_Given_ACorrectionOfTheEstimate_Then_ThePlanCompilesAgain()
        {
            using CoreViewModel core = Compile(new ActivityModel { Id = 1, OptimisticDuration = 5, MostLikelyDuration = 10, PessimisticDuration = 150_000 });
            core.HasCompilationErrors.ShouldBeTrue();

            core.RawActivities.Single().PessimisticDuration = 15;
            core.RunCompile();

            core.HasCompilationErrors.ShouldBeFalse();
            core.GraphCompilation.ResourceSchedules.ShouldNotBeEmpty();
        }

        #region Helpers

        private static CoreViewModel Compile(params ActivityModel[] activities) =>
            Compile([.. activities.Select(x => new DependentActivityModel { Activity = x })]);

        private static CoreViewModel Compile(IReadOnlyList<DependentActivityModel> activities)
        {
            CoreViewModel core = CoreViewModelFixture.Create();
            core.RequestedProjectStart = new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero);
            core.GraphSettings = CoreViewModelFixture.DefaultGraphSettings;
            core.AddManagedActivities(activities);
            core.RunCompile();
            return core;
        }

        private static string[] LinesOf(IGraphCompilationError error) =>
            error.ErrorMessage.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        #endregion
    }
}

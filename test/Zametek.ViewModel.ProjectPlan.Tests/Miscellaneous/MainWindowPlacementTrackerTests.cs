using Shouldly;
using Xunit;
using Zametek.Common.ProjectPlan;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// The tracker keeps the normal place and size of the main window for the save at the close. Only a window in the
    /// normal state changes them: the values of a maximized or a minimized window are not the normal ones.
    /// </summary>
    public class MainWindowPlacementTrackerTests
    {
        private static readonly WindowPlacementModel s_Start = new()
        {
            X = 200,
            Y = 100,
            Width = 1280,
            Height = 800,
        };

        [Fact]
        public void ToSave_Given_NoValueAtTheStartAndNothingSeen_Then_Nothing()
        {
            var tracker = new MainWindowPlacementTracker(null);

            tracker.ToSave(isMaximized: false).ShouldBeNull();
            tracker.ToSave(isMaximized: true).ShouldBeNull();
        }

        [Fact]
        public void ToSave_Given_TheValueOfTheStartAndNothingSeen_Then_TheValueOfTheStart()
        {
            var tracker = new MainWindowPlacementTracker(s_Start);

            tracker.ToSave(isMaximized: false).ShouldBe(s_Start);
            tracker.ToSave(isMaximized: true).ShouldBe(s_Start with { IsMaximized = true });
        }

        // The start gives the normal bounds of a window that opens maximized. The flag of the save comes from the close.
        [Fact]
        public void ToSave_Given_AStartValueThatSaysMaximized_Then_TheCloseDecidesTheState()
        {
            var tracker = new MainWindowPlacementTracker(s_Start with { IsMaximized = true });

            tracker.NormalBounds.ShouldBe(s_Start, @"normal bounds are not maximized");
            tracker.ToSave(isMaximized: false)!.IsMaximized.ShouldBeFalse();
        }

        [Fact]
        public void Observe_Given_AWindowInTheNormalState_Then_ItsPlaceAndSizeAreSaved()
        {
            var tracker = new MainWindowPlacementTracker(s_Start);

            tracker.Observe(300, 150, 1000, 700, isNormal: true);

            tracker.ToSave(isMaximized: false).ShouldBe(new WindowPlacementModel { X = 300, Y = 150, Width = 1000, Height = 700 });
        }

        [Fact]
        public void Observe_Given_NoValueAtTheStartAndAWindowInTheNormalState_Then_ItsPlaceAndSizeAreSaved()
        {
            var tracker = new MainWindowPlacementTracker(null);

            tracker.Observe(26, 26, 1024, 768, isNormal: true);

            tracker.ToSave(isMaximized: true).ShouldBe(new WindowPlacementModel { X = 26, Y = 26, Width = 1024, Height = 768, IsMaximized = true });
        }

        // What Windows gives at a maximize and at a minimize, when the check sees the state that comes after the change.
        [Theory]
        [InlineData(-8, -8, 1920, 1017)]
        [InlineData(-32000, -32000, 160, 0)]
        [InlineData(300, 150, 1000, 700)]
        public void Observe_Given_AWindowThatIsNotInTheNormalState_Then_TheNormalBoundsStay(int x, int y, double width, double height)
        {
            var tracker = new MainWindowPlacementTracker(s_Start);

            tracker.Observe(x, y, width, height, isNormal: false);

            tracker.ToSave(isMaximized: true).ShouldBe(s_Start with { IsMaximized = true });
        }

        [Theory]
        [InlineData(0.0, 700.0)]
        [InlineData(1000.0, 0.0)]
        [InlineData(double.NaN, 700.0)]
        [InlineData(1000.0, double.PositiveInfinity)]
        public void Observe_Given_ASizeThatIsNotASize_Then_TheNormalBoundsStay(double width, double height)
        {
            var tracker = new MainWindowPlacementTracker(s_Start);

            tracker.Observe(300, 150, width, height, isNormal: true);

            tracker.ToSave(isMaximized: false).ShouldBe(s_Start);
        }

        [Fact]
        public void Constructor_Given_AStartValueThatIsNotUsable_Then_NoValue()
        {
            var tracker = new MainWindowPlacementTracker(s_Start with { Width = double.NaN });

            tracker.NormalBounds.ShouldBeNull();
            tracker.ToSave(isMaximized: false).ShouldBeNull();
        }
    }
}

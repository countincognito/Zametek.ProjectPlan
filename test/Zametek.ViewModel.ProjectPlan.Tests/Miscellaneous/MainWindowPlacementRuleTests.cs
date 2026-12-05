using Shouldly;
using System.Collections.Generic;
using Xunit;
using Zametek.Common.ProjectPlan;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// The start of the main window from the value that the last close saved (T095). The place is in physical pixels, the
    /// size in device-independent units. The place is used only when, on one screen of today, the full height of the title
    /// strip (30 units) and at least 100 units of its width are in the working area. The size is limited to the working
    /// area. A value that is not a place and a size gives the start of before the setting.
    /// </summary>
    public class MainWindowPlacementRuleTests
    {
        // A screen of 1920 x 1080 with a task bar of 40 pixels, at a scaling of 1.
        private static readonly ScreenWorkingArea s_Primary = new(0, 0, 1920, 1040, 1.0, IsPrimary: true);

        // A second screen of the same size, to the left of the primary screen.
        private static readonly ScreenWorkingArea s_Left = new(-1920, 0, 1920, 1040, 1.0, IsPrimary: false);

        // A screen of 2880 x 1620 at a scaling of 1.5: 1920 x 1040 units of working area.
        private static readonly ScreenWorkingArea s_Scaled = new(0, 0, 2880, 1560, 1.5, IsPrimary: true);

        private static WindowPlacementModel Placement(
            double x,
            double y,
            double width = 800.0,
            double height = 600.0,
            bool isMaximized = false) =>
            new()
            {
                X = x,
                Y = y,
                Width = width,
                Height = height,
                IsMaximized = isMaximized,
            };

        [Fact]
        public void Decide_Given_NoValue_Then_TheStartIsAsBefore()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(null, [s_Primary]);

            start.ShouldBeSameAs(MainWindowStart.AsBefore);
            start.UsesPlace.ShouldBeFalse();
            start.Width.ShouldBeNull();
            start.Height.ShouldBeNull();
            start.IsMaximized.ShouldBeFalse();
            start.NormalBounds.ShouldBeNull();
        }

        [Fact]
        public void Decide_Given_APlaceOnTheOnlyScreen_Then_ThePlaceAndTheSize()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(200, 100, 1280, 800), [s_Primary]);

            start.UsesPlace.ShouldBeTrue();
            start.X.ShouldBe(200);
            start.Y.ShouldBe(100);
            start.Width.ShouldBe(1280.0);
            start.Height.ShouldBe(800.0);
            start.IsMaximized.ShouldBeFalse();
            start.NormalBounds.ShouldBe(Placement(200, 100, 1280, 800));
        }

        [Fact]
        public void Decide_Given_APlaceOnASecondScreenThatIsThere_Then_ThePlace()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(-1500, 100, 1280, 800), [s_Primary, s_Left]);

            start.UsesPlace.ShouldBeTrue();
            start.X.ShouldBe(-1500);
            start.Y.ShouldBe(100);
            start.Width.ShouldBe(1280.0);
            start.Height.ShouldBe(800.0);
        }

        // The screen of the last close is gone: the window system gives the place, the size stays, and the saved place
        // stays in the normal bounds, for the day that the screen is there again.
        [Fact]
        public void Decide_Given_ThePlaceOfAScreenThatIsGone_Then_TheWindowSystemGivesThePlace()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(-1500, 100, 1280, 800), [s_Primary]);

            start.UsesPlace.ShouldBeFalse();
            start.X.ShouldBe(0);
            start.Y.ShouldBe(0);
            start.Width.ShouldBe(1280.0);
            start.Height.ShouldBe(800.0);
            start.IsMaximized.ShouldBeFalse();
            start.NormalBounds.ShouldBe(Placement(-1500, 100, 1280, 800));
        }

        // A window of 800 units on the screen of 1920 x 1040: the strip is 800 x 30 pixels, and 100 pixels of its width
        // must be on the screen.
        [Theory]
        [InlineData(1820, 100, true)]
        [InlineData(1821, 100, false)]
        [InlineData(-700, 100, true)]
        [InlineData(-701, 100, false)]
        [InlineData(500, 1010, true)]
        [InlineData(500, 1011, false)]
        [InlineData(500, 0, true)]
        [InlineData(500, -1, false)]
        public void Decide_Given_ATitleStripAtTheEdgeOfTheScreen_Then_ThePlaceOnlyWhenEnoughOfItIsOn(int x, int y, bool usesPlace)
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(x, y), [s_Primary]);

            start.UsesPlace.ShouldBe(usesPlace);
            start.Width.ShouldBe(800.0);
            start.Height.ShouldBe(600.0);
        }

        // A window that is narrower than the minimum: its full width must be on the screen.
        [Theory]
        [InlineData(1870, true)]
        [InlineData(1871, false)]
        public void Decide_Given_AWindowNarrowerThanTheMinimum_Then_ItsFullWidthMustBeOn(int x, bool usesPlace)
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(x, 100, width: 50), [s_Primary]);

            start.UsesPlace.ShouldBe(usesPlace);
        }

        [Fact]
        public void Decide_Given_APlaceAboveTheTopOfEveryScreen_Then_TheWindowSystemGivesThePlace()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(-1000, -200), [s_Primary, s_Left]);

            start.UsesPlace.ShouldBeFalse();
            start.Width.ShouldBe(800.0);
            start.Height.ShouldBe(600.0);
        }

        [Fact]
        public void Decide_Given_APlaceFarAway_Then_TheWindowSystemGivesThePlace()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(2_000_000_000, -2_000_000_000), [s_Primary, s_Left]);

            start.UsesPlace.ShouldBeFalse();
            start.Width.ShouldBe(800.0);
            start.Height.ShouldBe(600.0);
        }

        [Fact]
        public void Decide_Given_ASizeLargerThanTheScreen_Then_TheSizeIsLimitedToTheWorkingArea()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(0, 0, 5000, 3000), [s_Primary]);

            start.UsesPlace.ShouldBeTrue();
            start.Width.ShouldBe(1920.0);
            start.Height.ShouldBe(1040.0);
            start.NormalBounds.ShouldBe(Placement(0, 0, 1920, 1040));
        }

        // With no place, the size is limited to the primary screen, where the window system puts a new window.
        [Fact]
        public void Decide_Given_ASizeLargerThanTheScreenAndNoPlace_Then_TheSizeIsLimitedToThePrimaryScreen()
        {
            var small = new ScreenWorkingArea(1920, 0, 1280, 984, 1.0, IsPrimary: false);

            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(-5000, 100, 5000, 3000), [small, s_Primary]);

            start.UsesPlace.ShouldBeFalse();
            start.Width.ShouldBe(1920.0);
            start.Height.ShouldBe(1040.0);
        }

        // The strip is on two screens: 40 pixels on the primary screen, 760 on the screen to the right. The screen with the
        // most of the strip gives the limit of the size.
        [Fact]
        public void Decide_Given_AStripOnTwoScreens_Then_TheScreenWithTheMostOfItLimitsTheSize()
        {
            var right = new ScreenWorkingArea(1920, 0, 1280, 720, 1.0, IsPrimary: false);

            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(1880, 100, 800, 900), [s_Primary, right]);

            start.UsesPlace.ShouldBeTrue();
            start.X.ShouldBe(1880);
            start.Width.ShouldBe(800.0);
            start.Height.ShouldBe(720.0);
        }

        [Fact]
        public void Decide_Given_ClosedMaximized_Then_MaximizedWithTheNormalPlaceAndSize()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(200, 100, 1280, 800, isMaximized: true), [s_Primary]);

            start.IsMaximized.ShouldBeTrue();
            start.UsesPlace.ShouldBeTrue();
            start.X.ShouldBe(200);
            start.Y.ShouldBe(100);
            start.Width.ShouldBe(1280.0);
            start.Height.ShouldBe(800.0);
            start.NormalBounds.ShouldBe(Placement(200, 100, 1280, 800));
            start.NormalBounds!.IsMaximized.ShouldBeFalse();
        }

        [Fact]
        public void Decide_Given_ClosedMaximizedOnAScreenThatIsGone_Then_MaximizedWhereTheWindowSystemPutsIt()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(-1500, 100, 1280, 800, isMaximized: true), [s_Primary]);

            start.IsMaximized.ShouldBeTrue();
            start.UsesPlace.ShouldBeFalse();
            start.Width.ShouldBe(1280.0);
        }

        // Values from outside: the settings file can hold any number.
        [Theory]
        [InlineData(double.NaN, 0.0, 800.0, 600.0)]
        [InlineData(0.0, double.NaN, 800.0, 600.0)]
        [InlineData(0.0, 0.0, double.NaN, 600.0)]
        [InlineData(0.0, 0.0, 800.0, double.NaN)]
        [InlineData(double.PositiveInfinity, 0.0, 800.0, 600.0)]
        [InlineData(0.0, double.NegativeInfinity, 800.0, 600.0)]
        [InlineData(0.0, 0.0, double.PositiveInfinity, 600.0)]
        [InlineData(0.0, 0.0, 800.0, double.PositiveInfinity)]
        [InlineData(0.0, 0.0, 0.0, 600.0)]
        [InlineData(0.0, 0.0, 800.0, 0.0)]
        [InlineData(0.0, 0.0, -800.0, 600.0)]
        [InlineData(0.0, 0.0, 800.0, -600.0)]
        [InlineData(1e12, 0.0, 800.0, 600.0)]
        [InlineData(0.0, -1e12, 800.0, 600.0)]
        [InlineData(2147483648.0, 0.0, 800.0, 600.0)]
        public void Decide_Given_NumbersThatAreNotAPlaceAndASize_Then_TheStartIsAsBefore(double x, double y, double width, double height)
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(x, y, width, height, isMaximized: true), [s_Primary]);

            start.ShouldBeSameAs(MainWindowStart.AsBefore);
        }

        [Fact]
        public void Decide_Given_AHugeSize_Then_TheSizeOfTheWorkingArea()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(0, 0, 1e300, double.MaxValue), [s_Primary]);

            start.UsesPlace.ShouldBeTrue();
            start.Width.ShouldBe(1920.0);
            start.Height.ShouldBe(1040.0);
        }

        // At a scaling of 1.5, 800 units are 1200 pixels, the strip is 45 pixels high, and 150 pixels of it must be on
        // the screen.
        [Theory]
        [InlineData(2730, 100, true)]
        [InlineData(2731, 100, false)]
        [InlineData(-1050, 100, true)]
        [InlineData(-1051, 100, false)]
        [InlineData(500, 1515, true)]
        [InlineData(500, 1516, false)]
        public void Decide_Given_AScalingOf1Point5_Then_TheStripIsMeasuredInUnits(int x, int y, bool usesPlace)
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(x, y), [s_Scaled]);

            start.UsesPlace.ShouldBe(usesPlace);
            start.Width.ShouldBe(800.0);
        }

        [Fact]
        public void Decide_Given_AScalingOf1Point5AndASizeLargerThanTheScreen_Then_TheLimitIsInUnits()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(0, 0, 2500, 1300), [s_Scaled]);

            start.Width.ShouldBe(1920.0);
            start.Height.ShouldBe(1040.0);
        }

        [Fact]
        public void Decide_Given_APlaceThatIsNotAWholePixel_Then_TheNearestPixel()
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(200.4, 99.6), [s_Primary]);

            start.X.ShouldBe(200);
            start.Y.ShouldBe(100);
            start.NormalBounds.ShouldBe(Placement(200, 100));
        }

        // No screen, a screen with no width, one with no height, one with a scaling of zero, and one with no scaling.
        private static readonly List<ScreenWorkingArea>[] s_NoUsableScreen =
        [
            [],
            [new(0, 0, 0, 1040, 1.0, true)],
            [new(0, 0, 1920, -1, 1.0, true)],
            [new(0, 0, 1920, 1040, 0.0, true)],
            [new(0, 0, 1920, 1040, double.NaN, true)],
        ];

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public void Decide_Given_NoUsableScreen_Then_TheStartIsAsBefore(int index)
        {
            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(200, 100), s_NoUsableScreen[index]);

            start.ShouldBeSameAs(MainWindowStart.AsBefore);
        }

        [Fact]
        public void Decide_Given_AScreenThatIsNotUsableAndOneThatIs_Then_OnlyTheUsableOneCounts()
        {
            var broken = new ScreenWorkingArea(0, 0, 1920, 1040, double.NaN, IsPrimary: true);

            MainWindowStart start = MainWindowPlacementRule.Decide(Placement(-1500, 100), [broken, s_Left]);

            start.UsesPlace.ShouldBeTrue();
            start.X.ShouldBe(-1500);
        }
    }
}

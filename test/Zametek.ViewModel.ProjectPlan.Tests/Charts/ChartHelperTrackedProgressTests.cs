using Shouldly;
using System;
using System.Linq;
using Xunit;
using Zametek.Common.ProjectPlan;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// Where the edge of the tracked progress is on a Gantt bar (T096, issue 126). The completed working days go from the
    /// start of the bar, and a part of a day goes inside the working day that it is in. Thus, with dates on, the edge is
    /// never on a day that is not a working day. When the completed days end just before such a day, the edge is at the
    /// start of the next working day, as the end of a bar and the line of today are. The project starts on Monday 5 January
    /// 2026 (d0 in the comments), and in the mode Weekends, d0 + 5 and d0 + 6 are the first weekend.
    /// </summary>
    public class ChartHelperTrackedProgressTests
    {
        private const double c_Tolerance = 1e-9;

        private static readonly DateTimeOffset s_Monday = new(2026, 1, 5, 0, 0, 0, TimeSpan.Zero);

        [Theory]
        // Half of 6 days from Monday is 3 days, and so the edge is on Thursday at 00:00. Before, it was at d0 + 4, half of
        // the 8 calendar days of the bar.
        [InlineData(0, 6, 50, 3.0)]
        // Half of 6 days from Wednesday is 3 days, which end on Friday, and so the edge is on the next Monday. Before, it
        // was at d0 + 6, a Sunday.
        [InlineData(2, 8, 50, 7.0)]
        // Half of 3 days from Thursday is 1.5 days, and so the edge is on Friday at 12:00. Before, it was at d0 + 5.5, a
        // Saturday.
        [InlineData(3, 6, 50, 4.5)]
        // A part of a day goes into the working day that it is in, also into the last one before a weekend: 0.99 of a
        // day from Friday is still on Friday.
        [InlineData(4, 7, 33, 4.99)]
        // All 5 days of a bar from Monday to Friday end where the bar ends, on the next Monday.
        [InlineData(0, 5, 100, 7.0)]
        // 4 of the 5 days end on Thursday, and so the edge is on Friday at 00:00.
        [InlineData(0, 5, 80, 4.0)]
        public void CalculateChartTrackedProgressXValue_Given_WeekendsAndDates_Then_TheEdgeIsWhereTheCompletedWorkingDaysEnd(
            int earliestStartTime,
            int earliestFinishTime,
            int percentageComplete,
            double expectedDays)
        {
            DateTimeCalculator calculator = Calendar(NonWorkingDayMode.Weekends);
            ChartHelper.CalculateChartStartTimeXValue(0, true, s_Monday, calculator).ShouldBe(X(0), "precondition: X of d0");

            double edge = ChartHelper.CalculateChartTrackedProgressXValue(
                earliestStartTime, earliestFinishTime, percentageComplete, true, s_Monday, calculator);

            edge.ShouldBe(X(expectedDays), c_Tolerance);
        }

        [Theory]
        [InlineData(0, 6)]
        [InlineData(2, 8)]
        [InlineData(3, 6)]
        [InlineData(4, 5)]
        public void CalculateChartTrackedProgressXValue_Given_0And100PercentOfABarOverAWeekend_Then_TheStartAndTheEndOfTheBar(
            int earliestStartTime,
            int earliestFinishTime)
        {
            DateTimeCalculator calculator = Calendar(NonWorkingDayMode.Weekends);
            double start = ChartHelper.CalculateChartStartTimeXValue(earliestStartTime, true, s_Monday, calculator);
            double end = ChartHelper.CalculateChartFinishTimeXValue(earliestFinishTime, true, s_Monday, calculator);
            (end - start).ShouldBeGreaterThan(earliestFinishTime - earliestStartTime, "precondition: the bar goes over a weekend");

            ChartHelper.CalculateChartTrackedProgressXValue(earliestStartTime, earliestFinishTime, 0, true, s_Monday, calculator)
                .ShouldBe(start);
            ChartHelper.CalculateChartTrackedProgressXValue(earliestStartTime, earliestFinishTime, 100, true, s_Monday, calculator)
                .ShouldBe(end);
        }

        [Theory]
        // The holiday is on Wednesday (d0 + 2), and Saturday and Sunday are working days. Half of 4 days from Monday is 2
        // days, Monday and Tuesday, and so the edge is on Thursday at 00:00. Before, it was at d0 + 2.5, inside the holiday.
        [InlineData(0, 4, 50, 3.0)]
        // Half of 3 days from Tuesday is 1.5 days: Tuesday, and half of Thursday.
        [InlineData(1, 4, 50, 3.5)]
        // All 4 days from Monday end on Saturday at 00:00, where the bar ends.
        [InlineData(0, 4, 100, 5.0)]
        public void CalculateChartTrackedProgressXValue_Given_ACustomCalendarWithAHolidayInTheBar_Then_TheHolidayIsNotAWorkingDay(
            int earliestStartTime,
            int earliestFinishTime,
            int percentageComplete,
            double expectedDays)
        {
            DateTimeCalculator calculator = Calendar(NonWorkingDayMode.CustomCalendar, s_Monday.AddDays(2));
            calculator.IsNonWorkingDay(s_Monday.AddDays(2)).ShouldBeTrue("precondition: the holiday");
            calculator.IsNonWorkingDay(s_Monday.AddDays(5)).ShouldBeFalse("precondition: Saturday is a working day");

            double edge = ChartHelper.CalculateChartTrackedProgressXValue(
                earliestStartTime, earliestFinishTime, percentageComplete, true, s_Monday, calculator);

            edge.ShouldBe(X(expectedDays), c_Tolerance);
        }

        [Fact]
        public void CalculateChartTrackedProgressXValue_Given_DatesOff_Then_TheEdgeIsAShareOfTheBarAsBefore()
        {
            // With dates off, the axis counts working days, and the edge was correct. Each calendar gives the same edge.
            foreach (NonWorkingDayMode mode in Enum.GetValues<NonWorkingDayMode>())
            {
                DateTimeCalculator calculator = Calendar(mode, s_Monday.AddDays(2));

                foreach ((int earliestStartTime, int earliestFinishTime, int percentageComplete) in Cases())
                {
                    double start = earliestStartTime;
                    double end = earliestFinishTime;

                    ChartHelper.CalculateChartTrackedProgressXValue(
                            earliestStartTime, earliestFinishTime, percentageComplete, false, s_Monday, calculator)
                        .ShouldBe(Before(start, end, percentageComplete), c_Tolerance, $@"{mode}, {earliestStartTime} to {earliestFinishTime}, {percentageComplete} %");
                }
            }
        }

        [Fact]
        public void CalculateChartTrackedProgressXValue_Given_DatesOnAndNoNonWorkingDays_Then_TheEdgeIsAShareOfTheBarAsBefore()
        {
            // With no day off, a calendar day is a working day, and the edge was correct.
            DateTimeCalculator calculator = Calendar(NonWorkingDayMode.None);

            foreach ((int earliestStartTime, int earliestFinishTime, int percentageComplete) in Cases())
            {
                double start = ChartHelper.CalculateChartStartTimeXValue(earliestStartTime, true, s_Monday, calculator);
                double end = ChartHelper.CalculateChartFinishTimeXValue(earliestFinishTime, true, s_Monday, calculator);

                ChartHelper.CalculateChartTrackedProgressXValue(
                        earliestStartTime, earliestFinishTime, percentageComplete, true, s_Monday, calculator)
                    .ShouldBe(Before(start, end, percentageComplete), c_Tolerance, $@"{earliestStartTime} to {earliestFinishTime}, {percentageComplete} %");
            }
        }

        [Fact]
        public void CalculateChartTrackedProgressXValue_Given_100Days_Then_EachPercentIsOneWholeDay()
        {
            // 29 % of 100 days is 29 days. A calculation with 0.29, which a double cannot hold, gives 28.999999999999996.
            DateTimeCalculator calculator = Calendar(NonWorkingDayMode.Weekends);

            foreach (int percentageComplete in Enumerable.Range(0, 101))
            {
                ChartHelper.CalculateChartTrackedProgressXValue(3, 103, percentageComplete, false, s_Monday, calculator)
                    .ShouldBe(3.0 + percentageComplete, $@"{percentageComplete} %");
                ChartHelper.CalculateChartTrackedProgressXValue(3, 103, percentageComplete, true, s_Monday, calculator)
                    .ShouldBe(ChartHelper.CalculateChartStartTimeXValue(3 + percentageComplete, true, s_Monday, calculator), $@"{percentageComplete} %");
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CalculateChartTrackedProgressXValue_Given_APercentageOutside0To100_Then_TheEdgeStaysOnTheBar(bool showDates)
        {
            // The grid of the trackers takes 0 to 100 only, but a file can hold any whole number. Before, the edge went past
            // the end of the bar, or before its start.
            DateTimeCalculator calculator = Calendar(NonWorkingDayMode.Weekends);
            double start = ChartHelper.CalculateChartStartTimeXValue(2, showDates, s_Monday, calculator);
            double end = ChartHelper.CalculateChartFinishTimeXValue(8, showDates, s_Monday, calculator);

            ChartHelper.CalculateChartTrackedProgressXValue(2, 8, 150, showDates, s_Monday, calculator).ShouldBe(end);
            ChartHelper.CalculateChartTrackedProgressXValue(2, 8, int.MaxValue, showDates, s_Monday, calculator).ShouldBe(end);
            ChartHelper.CalculateChartTrackedProgressXValue(2, 8, -50, showDates, s_Monday, calculator).ShouldBe(start);
            ChartHelper.CalculateChartTrackedProgressXValue(2, 8, int.MinValue, showDates, s_Monday, calculator).ShouldBe(start);
        }

        [Fact]
        public void CalculateChartTrackedProgressXValue_Given_NoCalculator_Then_Throws()
        {
            Should.Throw<ArgumentNullException>(() => ChartHelper.CalculateChartTrackedProgressXValue(0, 1, 50, false, s_Monday, null!));
        }

        // The edge as TrackerAnnotation calculated it before T096: a share of the width of the bar.
        private static double Before(double start, double end, int percentageComplete) =>
            start + ((end - start) * percentageComplete / 100);

        // Bars with 1 to 23 days, from different days of the week, at each percentage from 0 to 100.
        private static (int EarliestStartTime, int EarliestFinishTime, int PercentageComplete)[] Cases() =>
            [.. from earliestStartTime in new[] { 0, 2, 4, 9 }
                from duration in new[] { 1, 3, 6, 7, 23 }
                from percentageComplete in Enumerable.Range(0, 101)
                select (earliestStartTime, earliestStartTime + duration, percentageComplete)];

        // The X of a moment that is a number of days after d0, with dates on. One unit of the axis is one day.
        private static double X(double days) => s_Monday.Date.ToOADate() + days;

        private static DateTimeCalculator Calendar(NonWorkingDayMode mode, params DateTimeOffset[] holidays)
        {
            var calculator = new DateTimeCalculator(TimeProvider.System)
            {
                ProjectStart = s_Monday,
            };
            calculator.SetNonWorkingDayCalendarEvents(
                [.. holidays.Select((x, i) => new HolidayModel { Id = i + 1, StartDateTime = x, RecurrencePattern = @"FREQ=DAILY;COUNT=1" })]);
            calculator.NonWorkingDayMode = mode;
            return calculator;
        }
    }
}

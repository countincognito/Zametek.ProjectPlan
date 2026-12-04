using System.Globalization;
using Zametek.Contract.ProjectPlan;

namespace Zametek.ViewModel.ProjectPlan
{
    public static class ChartHelper
    {

        private static readonly DateTime s_TimeOrigin = new(1899, 12, 31, 0, 0, 0, DateTimeKind.Local);

        public static string FormatStartScheduleOutput(
            int days,
            bool showDates,
            DateTimeOffset projectStart,
            int duration,
            IDateTimeCalculator dateTimeCalculator)
        {
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            if (showDates)
            {
                return StartDateTimeOffset(
                        days,
                        projectStart,
                        duration,
                        dateTimeCalculator)
                    .ToString(DateTimeCalculator.DateFormat);
            }
            return days.ToString(CultureInfo.InvariantCulture);
        }

        public static string FormatFinishScheduleOutput(
            int days,
            bool showDates,
            DateTimeOffset projectStart,
            int duration,
            IDateTimeCalculator dateTimeCalculator)
        {
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            if (showDates)
            {
                return FinishDateTimeOffset(
                        days,
                        projectStart,
                        duration,
                        dateTimeCalculator)
                    .ToString(DateTimeCalculator.DateFormat);
            }
            return days.ToString(CultureInfo.InvariantCulture);
        }

        public static double CalculateChartStartTimeXValue(
            int days,
            bool showDates,
            DateTimeOffset projectStart,
            IDateTimeCalculator dateTimeCalculator)
        {
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            double output = days;
            if (showDates)
            {
                output = ToDouble(
                    dateTimeCalculator.AddDays(
                        projectStart.Date,
                        days)
                    .Date);
            }
            return output;
        }

        public static double CalculateChartFinishTimeXValue(
            int days,
            bool showDates,
            DateTimeOffset projectStart,
            IDateTimeCalculator dateTimeCalculator)
        {
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            double output = days;
            if (showDates)
            {
                output = ToDouble(
                    dateTimeCalculator.AddDays(
                        projectStart.Date,
                        days)
                    .Date);
            }
            return output;
        }

        /// <summary>
        /// The X value of the right edge of the tracked progress on the bar of an activity. The edge is where the completed
        /// working days end, from the start of the bar. The completed days are a share of the working days of the bar,
        /// which is its earliest finish time minus its earliest start time. A whole day goes to the start of the next working
        /// day, as the end of a bar does. Thus, when the completed days end just before a day that is not a working day, the
        /// edge is at the start of the next working day. A part of a day goes inside the working day that it is in, because
        /// one unit of the axis is one day. A share of the width of the bar is not correct with dates on: the bar then
        /// includes its non-working days.
        /// </summary>
        /// <remarks>
        /// The percentage is kept between 0 and 100, and so the edge stays on the bar. The grid of the trackers takes only 0
        /// to 100, but a file can hold any whole number. The calculation of the whole days uses whole numbers, and so 29 %
        /// of 100 days is 29 days, and not 28.999999999999996.
        /// </remarks>
        public static double CalculateChartTrackedProgressXValue(
            int earliestStartTime,
            int earliestFinishTime,
            int percentageComplete,
            bool showDates,
            DateTimeOffset projectStart,
            IDateTimeCalculator dateTimeCalculator)
        {
            ArgumentNullException.ThrowIfNull(dateTimeCalculator);
            long completed = (long)(earliestFinishTime - earliestStartTime) * Math.Clamp(percentageComplete, 0, 100);
            int wholeDays = (int)(completed / 100);
            double partOfADay = (completed % 100) / 100.0;
            return CalculateChartStartTimeXValue(
                    earliestStartTime + wholeDays,
                    showDates,
                    projectStart,
                    dateTimeCalculator)
                + partOfADay;
        }

        private static DateTimeOffset StartDateTimeOffset(
            int days,
            DateTimeOffset projectStart,
            int duration,
            IDateTimeCalculator dateTimeCalculator)
        {
            return dateTimeCalculator.DisplayEarliestStartDate(
                projectStart.Date,
                dateTimeCalculator.AddDays(
                    projectStart.Date,
                    days),
                duration);
        }

        private static DateTimeOffset FinishDateTimeOffset(
            int days,
            DateTimeOffset projectStart,
            int duration,
            IDateTimeCalculator dateTimeCalculator)
        {
            DateTimeOffset start = StartDateTimeOffset(
                days,
                projectStart,
                duration,
                dateTimeCalculator);

            return dateTimeCalculator.DisplayFinishDate(
                start,
                dateTimeCalculator.AddDays(
                    projectStart.Date,
                    days),
                duration);
        }

        private static double ToDouble(DateTime value)
        {
            var span = value - s_TimeOrigin;
            return span.TotalDays + 1;
        }
    }
}

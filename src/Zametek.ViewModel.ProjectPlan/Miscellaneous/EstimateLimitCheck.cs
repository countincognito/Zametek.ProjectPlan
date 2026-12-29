using System.Globalization;
using System.Text;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using Zametek.Maths.Graphs;

namespace Zametek.ViewModel.ProjectPlan
{
    /// <summary>
    /// Finds the estimates that are above the largest time of the compiler. The compiler knows the expected duration only,
    /// and this can be inside the limit when an estimate is not. A plan with a pessimistic duration of 150,000 days, a typing
    /// error for 15, compiled. No estimate of a simulation can be above the limit, and thus the simulation took the activity
    /// as certain, with no message (from the stress test of 0.11.0-rc.2).
    /// </summary>
    public static class EstimateLimitCheck
    {
        /// <summary>
        /// The message of P0080 for the estimates that are above the limit, in the words of the compiler, or null when there
        /// is none.
        /// </summary>
        /// <remarks>
        /// The check looks only at an activity that has an optimistic or a pessimistic duration of its own. The duration of
        /// any other activity is its most likely duration, and the compiler names it. The values are those that the schedule
        /// uses (<see cref="EstimateHelper.Effective"/>), and so a milestone has none above the limit. An estimate that
        /// follows the most likely duration is not named, because the activity does not hold it.
        /// </remarks>
        public static string? FindProblem(IEnumerable<IDependentActivity> activities)
        {
            ArgumentNullException.ThrowIfNull(activities);

            var output = new StringBuilder();

            foreach (IDependentActivity activity in activities)
            {
                if (activity.OwnOptimisticDuration is null
                    && activity.OwnPessimisticDuration is null)
                {
                    continue;
                }

                (int optimistic, int mostLikely, int pessimistic) = EstimateHelper.Effective(
                    activity.MostLikelyDuration,
                    activity.OwnOptimisticDuration,
                    activity.OwnPessimisticDuration);

                if (activity.OwnOptimisticDuration is not null)
                {
                    AddValue(output, activity.Id, nameof(ActivityModel.OptimisticDuration), optimistic);
                }

                AddValue(output, activity.Id, nameof(ActivityModel.MostLikelyDuration), mostLikely);

                if (activity.OwnPessimisticDuration is not null)
                {
                    AddValue(output, activity.Id, nameof(ActivityModel.PessimisticDuration), pessimistic);
                }
            }

            return output.Length == 0 ? null : output.ToString();
        }

        private static void AddValue(
            StringBuilder output,
            int activityId,
            string name,
            int value)
        {
            if (value <= GraphLimits.MaximumTimeValue)
            {
                return;
            }

            if (output.Length == 0)
            {
                output.AppendLine(Resource.ProjectPlan.Messages.Message_PlanLimitsExceeded);
            }

            output.AppendLine(string.Format(
                CultureInfo.CurrentCulture,
                Resource.ProjectPlan.Messages.Message_PlanActivityValueOutOfRange,
                activityId,
                name,
                value,
                GraphLimits.MinimumTimeValue,
                GraphLimits.MaximumTimeValue));
        }
    }
}

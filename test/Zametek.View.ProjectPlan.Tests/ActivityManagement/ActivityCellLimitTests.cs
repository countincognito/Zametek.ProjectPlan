using Avalonia.Controls;
using Avalonia.VisualTree;
using Shouldly;
using Ursa.Controls;
using Xunit;
using Zametek.Maths.Graphs;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// The cells of the grid of the activities that hold a number of days. The compiler refuses a time above its limit, and a
    /// cell without that limit let a user type a duration that stopped the application for more than half a minute.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class ActivityCellLimitTests
    {
        private const string c_ActivitiesGrid = @"ActivitiesGrid";

        private readonly ApplicationFixture m_Fixture;

        public ActivityCellLimitTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        [Fact]
        public Task Cells_Given_ANumberOfDays_Then_TheirLimitIsTheLimitOfTheCompiler() =>
            m_Fixture.RunAsync(async app =>
            {
                await app.ShowTabAsync(app.Activities);
                DataGrid grid = app.GridOnShow(c_ActivitiesGrid);
                grid.SelectedIndex = 0;
                await app.SettleAsync();
                int cells = 0;

                foreach (DataGridColumn column in grid.Columns.Where(x => x.IsVisible && !x.IsReadOnly))
                {
                    grid.ScrollIntoView(grid.SelectedItem, column);
                    grid.CurrentColumn = column;
                    await app.SettleAsync();
                    grid.BeginEdit();
                    await app.SettleAsync();

                    foreach (NumericIntUpDown cell in grid.GetVisualDescendants().OfType<NumericIntUpDown>())
                    {
                        cells++;
                        cell.Minimum.ShouldBe(0, $@"the cell at column {column.DisplayIndex}");
                        cell.Maximum.ShouldBe(GraphLimits.MaximumTimeValue, $@"the cell at column {column.DisplayIndex}");

                        cell.Value = 1_000_000;
                        cell.Value.ShouldBe(GraphLimits.MaximumTimeValue, $@"the cell at column {column.DisplayIndex}");
                    }

                    grid.CancelEdit();
                    await app.SettleAsync();
                }

                // The three durations, the minimum free slack, the minimum earliest start and the maximum latest finish.
                cells.ShouldBe(6);
            });
    }
}

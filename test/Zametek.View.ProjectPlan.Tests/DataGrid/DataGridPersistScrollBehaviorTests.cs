using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Dock.Model.Core;
using Shouldly;
using System.ComponentModel;
using Xunit;
using Zametek.Contract.ProjectPlan;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// A grid shows the same top row again when its tab comes back on show. Dock keeps the view of a tab that is not on show,
    /// and so the behavior of a grid detaches and attaches again at each change of tab. These tests work the real application on
    /// the plan of the fixture: it has 46 activities and 15 resources. The Activities tab and the Gantt Chart tab are in the same
    /// dock, and so are the Resource Settings tab and the Resource Metrics tab.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class DataGridPersistScrollBehaviorTests
    {
        private const string c_ActivitiesGrid = @"ActivitiesGrid";
        private const string c_ResourcesGrid = @"ResourcesGrid";
        private const int c_NotchesToTheTop = 100;

        private readonly ApplicationFixture m_Fixture;

        public DataGridPersistScrollBehaviorTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        private static int IdOf(object item) => item switch
        {
            IManagedActivityViewModel activity => activity.Id,
            IManagedResourceViewModel resource => resource.Id,
            _ => throw new InvalidOperationException(@"This is not an item of a grid that these tests use."),
        };

        private static int TopIdOf(ApplicationDriver app, string gridName) => IdOf(app.TopItemOf(gridName));

        // Scrolls down from the top, and gives the id of the new top row.
        private static async Task<int> ScrollFromTheTopAsync(ApplicationDriver app, string gridName, int notches)
        {
            await app.WheelAsync(gridName, -c_NotchesToTheTop);
            if (notches != 0)
            {
                await app.WheelAsync(gridName, notches);
            }

            return TopIdOf(app, gridName);
        }

        // Shows the other tab and then the tab of the grid again.
        private static async Task ChangeTabAndComeBackAsync(ApplicationDriver app, object tab, object otherTab)
        {
            await app.ShowTabAsync(otherTab);
            await app.ShowTabAsync(tab);
        }

        // Puts the grid back at the top and the dock back on the tab that it showed before the test.
        private static async Task RestoreAsync(ApplicationDriver app, string gridName, object tab, IDockable? tabBefore)
        {
            await app.ShowTabAsync(tab);
            await app.WheelAsync(gridName, -c_NotchesToTheTop);
            if (tabBefore is not null)
            {
                await app.ShowTabAsync(tabBefore);
            }
        }

        [Fact]
        public Task ActivitiesGrid_Given_ThreeRoundTripsWithADifferentRow_Then_EachReturnShowsTheRowOfTheLastScroll() =>
            m_Fixture.RunAsync(async app =>
            {
                IDockable? tabBefore = ApplicationDriver.TabOnShowBeside(app.Activities);
                try
                {
                    await app.ShowTabAsync(app.Activities);
                    int firstId = await ScrollFromTheTopAsync(app, c_ActivitiesGrid, 0);

                    await app.WheelAsync(c_ActivitiesGrid, 5);
                    int first = TopIdOf(app, c_ActivitiesGrid);
                    first.ShouldNotBe(firstId, @"precondition: the wheel scrolls the grid");
                    await ChangeTabAndComeBackAsync(app, app.Activities, app.Gantt);
                    TopIdOf(app, c_ActivitiesGrid).ShouldBe(first, @"the top row after the first return");

                    await app.WheelAsync(c_ActivitiesGrid, 7);
                    int second = TopIdOf(app, c_ActivitiesGrid);
                    second.ShouldNotBe(first, @"precondition: the second scroll moves the grid");
                    await ChangeTabAndComeBackAsync(app, app.Activities, app.Gantt);
                    TopIdOf(app, c_ActivitiesGrid).ShouldBe(second, @"the top row after the second return");

                    await app.WheelAsync(c_ActivitiesGrid, -4);
                    int third = TopIdOf(app, c_ActivitiesGrid);
                    third.ShouldNotBe(second, @"precondition: the third scroll moves the grid");
                    await ChangeTabAndComeBackAsync(app, app.Activities, app.Gantt);
                    TopIdOf(app, c_ActivitiesGrid).ShouldBe(third, @"the top row after the third return");
                }
                finally
                {
                    await RestoreAsync(app, c_ActivitiesGrid, app.Activities, tabBefore);
                }
            });

        [Fact]
        public Task ActivitiesGrid_Given_ASortByIdDescending_Then_TheReturnShowsTheItemThatWasTheTopRow() =>
            m_Fixture.RunAsync(async app =>
            {
                IDockable? tabBefore = ApplicationDriver.TabOnShowBeside(app.Activities);
                try
                {
                    await app.ShowTabAsync(app.Activities);
                    app.GridOnShow(c_ActivitiesGrid).Columns[0].Sort(ListSortDirection.Descending);
                    await app.SettleAsync();
                    int highestId = await ScrollFromTheTopAsync(app, c_ActivitiesGrid, 0);
                    highestId.ShouldBe(app.Core.RawActivities.Max(x => x.Id), @"precondition: the sort puts the highest id at the top");

                    int top = await ScrollFromTheTopAsync(app, c_ActivitiesGrid, 12);

                    // The restore scrolls to the last item and then up to the kept item. When the return shows the items in their
                    // own order, the kept item can come to the top only if enough items come after it.
                    List<int> ids = [.. app.GridOnShow(c_ActivitiesGrid).ItemsSource.ShouldNotBeNull().Cast<object>().Select(IdOf)];
                    int position = ids.IndexOf(top);
                    position.ShouldBeGreaterThan(0, @"precondition: the top row is not the first item of the list");
                    (ids.Count - position).ShouldBeGreaterThanOrEqualTo(
                        app.CompleteRowCountOf(c_ActivitiesGrid),
                        @"precondition: the top row can also be at the top in the order of the list");

                    // The row of the sorted grid at the place of the top row shows a different item in the order of the list.
                    int place = ids.Count(x => x > top);
                    ids[place].ShouldNotBe(top, @"precondition: the sort moves the top row");

                    await ChangeTabAndComeBackAsync(app, app.Activities, app.Gantt);

                    TopIdOf(app, c_ActivitiesGrid).ShouldBe(top, @"the top row after the return to the sorted grid");
                }
                finally
                {
                    await app.ShowTabAsync(app.Activities);
                    app.GridOnShow(c_ActivitiesGrid).Columns[0].ClearSort();
                    await RestoreAsync(app, c_ActivitiesGrid, app.Activities, tabBefore);
                }
            });

        [Fact]
        public Task ActivitiesGrid_Given_AChangeOfTabBeforeTheRestore_Then_TheGridKeepsTheRowOfTheLastScroll() =>
            m_Fixture.RunAsync(async app =>
            {
                IDockable? tabBefore = ApplicationDriver.TabOnShowBeside(app.Activities);
                DataGrid? grid = null;
                bool? isOnShowAfterTheChange = null;
                int? topAtTheDetach = null;

                // The behavior posts the restore when the grid is loaded. This handler comes before the handler of the behavior,
                // and it changes the tab. Dock takes the grid out of the visual tree later, from a queue of its own.
                void ChangeTabWhenLoaded(object? sender, RoutedEventArgs e)
                {
                    grid!.Loaded -= ChangeTabWhenLoaded;
                    grid.DetachedFromVisualTree += ReadTheTopRow;
                    var gantt = (IDockable)app.Gantt;
                    gantt.Factory.ShouldNotBeNull().SetActiveDockable(gantt);
                    isOnShowAfterTheChange = TopLevel.GetTopLevel(grid) is not null;
                }

                void ReadTheTopRow(object? sender, VisualTreeAttachmentEventArgs e)
                {
                    grid!.DetachedFromVisualTree -= ReadTheTopRow;
                    topAtTheDetach = IdOf(ApplicationDriver.TopItemOf(grid));
                }

                try
                {
                    await app.ShowTabAsync(app.Activities);
                    grid = app.GridOnShow(c_ActivitiesGrid);
                    int firstId = await ScrollFromTheTopAsync(app, c_ActivitiesGrid, 0);
                    int kept = await ScrollFromTheTopAsync(app, c_ActivitiesGrid, 9);
                    kept.ShouldNotBe(firstId, @"precondition: the wheel scrolls the grid");
                    await app.ShowTabAsync(app.Gantt);

                    grid.Loaded += ChangeTabWhenLoaded;
                    await app.ShowTabAsync(app.Activities);
                    await app.UntilAsync(() => topAtTheDetach is not null, @"the change of tab when the grid is loaded");
                    isOnShowAfterTheChange.ShouldBe(true, @"precondition: the handler of the behavior saw the event Loaded");
                    topAtTheDetach.ShouldBe(firstId, @"precondition: the tab changed before the restore");

                    await app.ShowTabAsync(app.Activities);

                    TopIdOf(app, c_ActivitiesGrid).ShouldBe(kept, @"the top row after a change of tab before the restore");
                }
                finally
                {
                    if (grid is not null)
                    {
                        grid.Loaded -= ChangeTabWhenLoaded;
                        grid.DetachedFromVisualTree -= ReadTheTopRow;
                    }

                    await RestoreAsync(app, c_ActivitiesGrid, app.Activities, tabBefore);
                }
            });

        [Fact]
        public Task ResourcesGrid_Given_TwoRoundTripsWithADifferentRow_Then_EachReturnShowsTheRowOfTheLastScroll() =>
            m_Fixture.RunAsync(async app =>
            {
                IDockable? tabBefore = ApplicationDriver.TabOnShowBeside(app.Resources);
                try
                {
                    await app.ShowTabAsync(app.Resources);
                    int firstId = await ScrollFromTheTopAsync(app, c_ResourcesGrid, 0);

                    int first = await ScrollFromTheTopAsync(app, c_ResourcesGrid, 2);
                    first.ShouldNotBe(firstId, @"precondition: the wheel scrolls the grid");
                    await ChangeTabAndComeBackAsync(app, app.Resources, app.ResourceMetrics);
                    TopIdOf(app, c_ResourcesGrid).ShouldBe(first, @"the top row after the first return");

                    await app.WheelAsync(c_ResourcesGrid, 2);
                    int second = TopIdOf(app, c_ResourcesGrid);
                    second.ShouldNotBe(first, @"precondition: the second scroll moves the grid");
                    await ChangeTabAndComeBackAsync(app, app.Resources, app.ResourceMetrics);
                    TopIdOf(app, c_ResourcesGrid).ShouldBe(second, @"the top row after the second return");
                }
                finally
                {
                    await RestoreAsync(app, c_ResourcesGrid, app.Resources, tabBefore);
                }
            });
    }
}

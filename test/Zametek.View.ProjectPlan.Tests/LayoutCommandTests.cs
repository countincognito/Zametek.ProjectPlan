using Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using ReactiveUI;
using Shouldly;
using System.Globalization;
using System.Text.Json;
using System.Windows.Input;
using Xunit;
using Zametek.ViewModel.ProjectPlan;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// The items Save Layout and Reset Layout of the menu "Settings", through their commands. The Dock objects and the windows of
    /// the layout belong to the UI thread, and a tab that floats has a window of its own.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class LayoutCommandTests
    {
        private const string c_ActivitiesGrid = @"ActivitiesGrid";

        private readonly ApplicationFixture m_Fixture;

        public LayoutCommandTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        /// <summary>
        /// Counts the ends of the runs of a command.
        /// </summary>
        private sealed class RunEnds
            : IObserver<bool>
        {
            private bool m_IsExecuting;

            public int Count { get; private set; }

            public void OnNext(bool value)
            {
                if (m_IsExecuting && !value)
                {
                    Count++;
                }
                m_IsExecuting = value;
            }

            public void OnError(Exception error)
            {
            }

            public void OnCompleted()
            {
            }
        }

        /// <summary>
        /// Executes the command as the menu does, and waits for the end of the run.
        /// </summary>
        private static async Task RunAsync(ApplicationDriver app, ICommand command, string what)
        {
            var ends = new RunEnds();
            using IDisposable subscription = ((IReactiveCommand)command).IsExecuting.Subscribe(ends);
            command.Execute(null);
            await app.UntilAsync(() => ends.Count > 0, what);
        }

        private static MainViewModel MainOf(ApplicationDriver app) => (MainViewModel)app.Main;

        private static IRootDock LayoutOf(ApplicationDriver app) => MainOf(app).Layout.ShouldNotBeNull();

        /// <summary>
        /// The docks and the tabs of a layout: the type, the Id and the proportion of each dock, its tab on show, and its tabs in
        /// sequence. For the root, also the number of its windows.
        /// </summary>
        private static string Shape(IDockable dockable) => dockable switch
        {
            IRootDock root => $@"{Dock(root)}w{root.Windows?.Count ?? 0}",
            IDock dock => Dock(dock),
            _ => dockable.Id,
        };

        private static string Dock(IDock dock) =>
            string.Create(
                CultureInfo.InvariantCulture,
                $@"{dock.GetType().Name}:{dock.Id}:{dock.Proportion:0.###}<{dock.ActiveDockable?.Id}>[{string.Join(@",", (dock.VisibleDockables ?? []).Select(Shape))}]");

        /// <summary>
        /// Floats the tab as the item Float of the menu of its dock does, and gives the window of the tab.
        /// </summary>
        private static async Task<Window> FloatAsync(ApplicationDriver app, object toolViewModel)
        {
            var tool = (IDockable)toolViewModel;
            await app.ShowTabAsync(tool);
            tool.Factory.ShouldNotBeNull().FloatDockable(tool);
            await app.SettleAsync();

            IDockWindow window = (LayoutOf(app).Windows ?? []).ShouldHaveSingleItem();
            var host = (Window)window.Host.ShouldNotBeNull();
            host.IsVisible.ShouldBeTrue();
            DockLayoutHelper.CollectToolIds(window.Layout).ShouldBe([tool.Id]);
            return host;
        }

        /// <summary>
        /// The places of the columns in the markup, in the sequence that the grid shows them.
        /// </summary>
        private static List<int> ColumnOrderOf(DataGrid grid) =>
            [.. grid.Columns.Select((column, place) => (column.DisplayIndex, place)).OrderBy(x => x.DisplayIndex).Select(x => x.place)];

        /// <summary>
        /// The elements of the first array with this name in the saved layout. Newtonsoft keeps the type of a list, and so it can
        /// put the elements in "$values".
        /// </summary>
        private static List<JsonElement> SavedArray(string savedLayout, string name)
        {
            static JsonElement? Find(JsonElement element, string name)
            {
                if (element.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty property in element.EnumerateObject())
                    {
                        if (property.Name == name)
                        {
                            return property.Value;
                        }
                        if (Find(property.Value, name) is JsonElement found)
                        {
                            return found;
                        }
                    }
                }
                else if (element.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in element.EnumerateArray())
                    {
                        if (Find(item, name) is JsonElement found)
                        {
                            return found;
                        }
                    }
                }
                return null;
            }

            using JsonDocument document = JsonDocument.Parse(savedLayout);
            JsonElement array = Find(document.RootElement, name).ShouldNotBeNull($@"the array {name} of the saved layout");

            if (array.ValueKind == JsonValueKind.Object
                && array.TryGetProperty(@"$values", out JsonElement values))
            {
                array = values;
            }

            array.ValueKind.ShouldBe(JsonValueKind.Array);
            return [.. array.EnumerateArray().Select(x => x.Clone())];
        }

        [Fact]
        public Task ResetLayoutCommand_Given_AFloatingTab_Then_TheWindowClosesAndTheLayoutIsTheDefault() =>
            m_Fixture.RunAsync(async app =>
            {
                // A reset with no floating tab gives the default layout.
                await RunAsync(app, app.Main.ResetLayoutCommand, @"the first reset");
                app.ShouldHaveNoErrors();
                string defaultShape = Shape(LayoutOf(app));

                Window floating = await FloatAsync(app, app.Activities);
                Shape(LayoutOf(app)).ShouldNotBe(defaultShape);

                await RunAsync(app, app.Main.ResetLayoutCommand, @"the reset with a floating tab");

                app.ShouldHaveNoErrors();
                (LayoutOf(app).Windows ?? []).ShouldBeEmpty();
                floating.IsVisible.ShouldBeFalse();
                Shape(LayoutOf(app)).ShouldBe(defaultShape);

                // The tab is in the main window again.
                await app.ShowTabAsync(app.Activities);
                app.GridOnShow(c_ActivitiesGrid).ShouldNotBeNull();
            });

        [Fact]
        public Task ResetLayoutCommand_Given_AChangeOfTheColumnOrder_Then_TheGridHasTheDefaultOrder() =>
            m_Fixture.RunAsync(async app =>
            {
                await RunAsync(app, app.Main.ResetLayoutCommand, @"the first reset");
                await app.ShowTabAsync(app.Activities);
                DataGrid before = app.GridOnShow(c_ActivitiesGrid);
                List<int> defaultOrder = ColumnOrderOf(before);
                defaultOrder.Count.ShouldBeGreaterThan(3);

                // The second column moves to the fourth place, as a drag of its header does, and the grid keeps the change.
                before.Columns[1].DisplayIndex = 3;
                await app.SettleAsync();
                ColumnOrderOf(before).ShouldNotBe(defaultOrder);
                app.GridLayouts.GetDataGridModel(c_ActivitiesGrid).Columns[1].DisplayIndex.ShouldBe(3);

                await RunAsync(app, app.Main.ResetLayoutCommand, @"the reset");

                app.ShouldHaveNoErrors();
                await app.ShowTabAsync(app.Activities);
                DataGrid after = app.GridOnShow(c_ActivitiesGrid);
                ColumnOrderOf(after).ShouldBe(defaultOrder);
                app.GridLayouts.GetDataGridModel(c_ActivitiesGrid).Columns[1].DisplayIndex.ShouldBe(1);

                // The order stays after a change of tab.
                await app.ShowTabAsync(app.Gantt);
                await app.ShowTabAsync(app.Activities);
                ColumnOrderOf(app.GridOnShow(c_ActivitiesGrid)).ShouldBe(defaultOrder);
            });

        [Fact]
        public Task SaveLayoutCommand_Given_AFloatingTab_Then_TheUIThreadSavesTheWindow() =>
            m_Fixture.RunAsync(async app =>
            {
                try
                {
                    await FloatAsync(app, app.Activities);
                    app.Settings.DockLayoutSavesOnTheUIThread.Clear();

                    await RunAsync(app, app.Main.SaveLayoutCommand, @"the save");

                    app.ShouldHaveNoErrors();
                    app.Settings.DockLayoutSavesOnTheUIThread.ShouldBe([true]);
                    JsonElement window = SavedArray(app.Settings.DockLayout, @"Windows").ShouldHaveSingleItem();
                    window.GetRawText().ShouldContain(((IDockable)app.Activities).Id);
                }
                finally
                {
                    // The next test starts with the default layout.
                    await RunAsync(app, app.Main.ResetLayoutCommand, @"the reset after the test");
                }
            });
    }
}

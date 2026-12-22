using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Xaml.Interactions.DragAndDrop;
using Avalonia.Xaml.Interactivity;
using Dock.Model.Core;
using Shouldly;
using System.Collections;
using Xunit;
using Zametek.Contract.ProjectPlan;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// A row of a grid moves by its ID cell only. Each row had the drag behavior, and the behavior saw the pointer before the
    /// editor of an open cell. Thus, a drag over the text of an editor moved the row, and it selected no text. These tests
    /// send the pointer to the three grids of the real application that can move a row.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class DataGridRowDragTests
    {
        private const string c_ActivitiesGrid = @"ActivitiesGrid";
        private const string c_ResourcesGrid = @"ResourcesGrid";
        private const string c_WorkStreamsGrid = @"WorkStreamsGrid";
        private const string c_Text = @"abcdefghijklmnopqrstuvwxyz";
        private const int c_IdColumn = 0;
        private const int c_NotchesToTheTop = 100;

        // The plan of the fixture has one work stream. The first number is enough for a move. The second number is more than
        // the grid can show at one time, and thus a scroll uses its rows again.
        private const int c_SomeWorkStreams = 4;
        private const int c_ManyWorkStreams = 20;

        private readonly ApplicationFixture m_Fixture;

        public DataGridRowDragTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        /// <summary>
        /// Counts the drags that start, and keeps the item of the last one.
        /// </summary>
        private sealed class DragProbe
            : IDragHandler
        {
            public int Starts { get; private set; }

            public object? Item { get; private set; }

            public void Clear()
            {
                Starts = 0;
                Item = null;
            }

            public void BeforeDragDrop(object? sender, PointerEventArgs e, object? context)
            {
                Starts++;
                Item = context;
            }

            public void AfterDragDrop(object? sender, PointerEventArgs e, object? context)
            {
            }
        }

        /// <summary>
        /// One of the three grids, on show, and the pointer over it.
        /// </summary>
        private sealed class GridOnShow
        {
            private readonly ApplicationDriver m_App;
            private readonly string m_Name;

            public GridOnShow(ApplicationDriver app, string name)
            {
                m_App = app;
                m_Name = name;
            }

            public DragProbe Probe { get; } = new();

            private DataGrid Grid => m_App.GridOnShow(m_Name);

            public List<object> Items => [.. ((IEnumerable)Grid.ItemsSource).Cast<object>()];

            // The rows that the grid shows, from the top, without a row that is above the top edge in part.
            public List<DataGridRow> Rows => [.. Grid.GetVisualDescendants().OfType<DataGridRow>()
                .Where(x => x.IsVisible && x.Bounds.Top >= 0)
                .OrderBy(x => x.Bounds.Top)];

            // A row that is on show has its cells, and thus the behaviors in them.
            public List<(Control Control, ContextDragBehavior Behavior)> DragBehaviors =>
                [.. Grid.GetVisualDescendants().OfType<Control>()
                    .SelectMany(x => (x.GetValue(Interaction.BehaviorsProperty) ?? []).OfType<ContextDragBehavior>().Select(y => (x, y)))];

            public Control ContentOf(DataGridRow row, int column) => Grid.Columns[column].GetCellContent(row).ShouldNotBeNull();

            public DataGridCell CellOf(DataGridRow row, int column) =>
                ContentOf(row, column).FindAncestorOfType<DataGridCell>(includeSelf: true).ShouldNotBeNull();

            /// <summary>
            /// Opens the editor of a text with two clicks, as the user does it: the first one selects the row.
            /// </summary>
            public async Task<TextBox> OpenEditorAsync(DataGridCell cell)
            {
                for (int click = 0; click < 2; click++)
                {
                    Point point = PointIn(cell, cell.Bounds.Width / 2);
                    m_App.Window.MouseMove(point);
                    m_App.Window.MouseDown(point, MouseButton.Left);
                    m_App.Window.MouseUp(point, MouseButton.Left);
                    await m_App.SettleAsync();
                }

                return cell.GetVisualDescendants().OfType<TextBox>().ShouldHaveSingleItem(@"two clicks open the editor");
            }

            /// <summary>
            /// Presses at this distance from the left edge of the control, moves in small steps, and lets the button go. The
            /// probe then has the drags that this started.
            /// </summary>
            public async Task DragAsync(Control control, double from, Vector by, System.Action? beforeTheRelease = null)
            {
                foreach ((_, ContextDragBehavior behavior) in DragBehaviors)
                {
                    behavior.Handler = Probe;
                }

                const int steps = 10;
                Probe.Clear();
                Point start = PointIn(control, from);

                try
                {
                    m_App.Window.MouseMove(start);
                    m_App.Window.MouseDown(start, MouseButton.Left);

                    for (int step = 1; step <= steps; step++)
                    {
                        m_App.Window.MouseMove(start + by * step / steps, RawInputModifiers.LeftMouseButton);
                        await Task.Yield();
                    }

                    await m_App.SettleAsync();
                    beforeTheRelease?.Invoke();
                }
                finally
                {
                    m_App.Window.MouseUp(start + by, MouseButton.Left);
                    await m_App.SettleAsync();

                    foreach ((_, ContextDragBehavior behavior) in DragBehaviors)
                    {
                        behavior.Handler = null;
                    }
                }
            }

            private Point PointIn(Control control, double fromTheLeft) =>
                control.TranslatePoint(new Point(fromTheLeft, control.Bounds.Height / 2), m_App.Window).ShouldNotBeNull();

            public Task WheelAsync(int notches) => m_App.WheelAsync(m_Name, notches);

            public void CancelEdit() => Grid.CancelEdit();
        }

        private static object ManagerOf(ApplicationDriver app, string gridName) => gridName switch
        {
            c_ActivitiesGrid => app.Activities,
            c_ResourcesGrid => app.Resources,
            c_WorkStreamsGrid => app.WorkStreams,
            _ => throw new ArgumentOutOfRangeException(nameof(gridName), gridName, null),
        };

        // The column of the name. Its editor is a text box in each of the three grids.
        private static int NameColumnOf(string gridName) => gridName == c_WorkStreamsGrid ? 4 : 1;

        private static void SetName(object? item, string name)
        {
            switch (item)
            {
                case IManagedActivityViewModel activity:
                    activity.Name = name;
                    break;
                case IManagedResourceViewModel resource:
                    resource.Name = name;
                    break;
                case IManagedWorkStreamViewModel workStream:
                    workStream.Name = name;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(item), item, null);
            }
        }

        private static async Task AddWorkStreamsAsync(ApplicationDriver app, int count)
        {
            for (int added = app.WorkStreams.RawWorkStreams.Count; added < count; added++)
            {
                app.WorkStreams.AddManagedWorkStreamCommand.Execute(null);

                while (app.WorkStreams.RawWorkStreams.Count == added)
                {
                    Dispatcher.UIThread.RunJobs();
                    await Task.Delay(5);
                }
            }

            await app.SettleAsync();
        }

        private Task RunAsync(string gridName, int workStreams, Func<GridOnShow, Task> test) =>
            m_Fixture.RunAsync(async app =>
            {
                object manager = ManagerOf(app, gridName);
                IDockable tabBefore = ApplicationDriver.TabOnShowBeside(manager).ShouldNotBeNull();
                bool autoCompileBefore = app.Main.AutoCompile;
                app.Main.AutoCompile = false;
                await app.ShowTabAsync(manager);
                var grid = new GridOnShow(app, gridName);

                try
                {
                    await AddWorkStreamsAsync(app, workStreams);
                    await grid.WheelAsync(-c_NotchesToTheTop);
                    await test(grid);
                }
                finally
                {
                    // The application stays for the next test.
                    grid.CancelEdit();
                    await grid.WheelAsync(-c_NotchesToTheTop);
                    app.Main.AutoCompile = autoCompileBefore;
                    await app.ShowTabAsync(tabBefore);
                }
            });

        private static void ShouldShowTheLine(DataGridRow row, string side, Thickness thickness)
        {
            row.Classes.ShouldContain(side, @"the row below the pointer shows where the other row goes");
            Border line = AdornerLayer.GetAdorner(row).ShouldBeOfType<Border>(@"the grid has the class that draws the line");
            line.BorderThickness.ShouldBe(thickness);
            line.BorderBrush.ShouldBeAssignableTo<ISolidColorBrush>().ShouldNotBeNull(@"a line with no brush does not show")
                .Color.A.ShouldBeGreaterThan((byte)0);
        }

        [Theory]
        [InlineData(c_ActivitiesGrid)]
        [InlineData(c_ResourcesGrid)]
        [InlineData(c_WorkStreamsGrid)]
        public Task Drag_Given_TheTextOfAnOpenEditor_Then_ItSelectsTextAndMovesNoRow(string gridName) =>
            RunAsync(gridName, c_SomeWorkStreams, async grid =>
            {
                List<object> before = grid.Items;
                DataGridRow row = grid.Rows[1];
                SetName(row.DataContext, c_Text);
                TextBox editor = await grid.OpenEditorAsync(grid.CellOf(row, NameColumnOf(gridName)));
                editor.Text.ShouldBe(c_Text);

                // The first action after the editor opens, and then once more, up and to the left.
                foreach ((double from, Vector by) in new[] { (6.0, new Vector(60, 0)), (70.0, new Vector(-50, -20)) })
                {
                    string selected = string.Empty;

                    await grid.DragAsync(editor, from, by, () => selected = editor.SelectedText);

                    grid.Probe.Starts.ShouldBe(0, @"a drag in an editor does not move the row");
                    selected.Length.ShouldBeGreaterThan(3, @"the drag selects the text that it goes over");
                    c_Text.ShouldContain(selected);
                    editor.SelectedText.ShouldBe(selected, @"the text stays selected after the release");
                }

                grid.Items.ShouldBe(before);
            });

        [Theory]
        [InlineData(c_ActivitiesGrid)]
        [InlineData(c_ResourcesGrid)]
        [InlineData(c_WorkStreamsGrid)]
        public Task Drag_Given_AnIdCell_Then_TheRowGoesToTheCellOfTheRelease(string gridName) =>
            RunAsync(gridName, c_SomeWorkStreams, async grid =>
            {
                DataGridCell cell = grid.CellOf(grid.Rows[1], c_IdColumn);

                // From the number, and from the empty part of the cell at its right.
                foreach (double from in new[] { 8.0, cell.Bounds.Width - 6 })
                {
                    DataGridRow row = grid.Rows[1];
                    object item = row.DataContext.ShouldNotBeNull();

                    // The release is over another column of the next row.
                    await grid.DragAsync(grid.CellOf(row, c_IdColumn), from, new Vector(80, row.Bounds.Height + 8), () =>
                        ShouldShowTheLine(grid.Rows[2], @"DraggingDown", new Thickness(0, 0, 0, 2)));

                    grid.Probe.Starts.ShouldBe(1);
                    grid.Probe.Item.ShouldBeSameAs(item);
                    grid.Items.IndexOf(item).ShouldBe(2, @"the row goes below the row of the release");
                }
            });

        [Theory]
        [InlineData(c_ActivitiesGrid)]
        [InlineData(c_ResourcesGrid)]
        [InlineData(c_WorkStreamsGrid)]
        public Task Drag_Given_ARowThatAScrollUsedAgain_Then_TheItemIsTheOneThatTheRowShows(string gridName) =>
            RunAsync(gridName, c_ManyWorkStreams, async grid =>
            {
                Dictionary<DataGridRow, object?> itemsBefore = grid.Rows.ToDictionary(x => x, x => x.DataContext);
                bool IsUsedAgain(DataGridRow row) =>
                    itemsBefore.TryGetValue(row, out object? itemBefore) && !ReferenceEquals(itemBefore, row.DataContext);

                for (int turn = 0; turn < 10 && !IsUsedAgain(grid.Rows[2]); turn++)
                {
                    await grid.WheelAsync(5);
                }

                DataGridRow row = grid.Rows[2];
                IsUsedAgain(row).ShouldBeTrue(@"precondition: the scroll gave the row another item");
                object item = row.DataContext.ShouldNotBeNull();
                int place = grid.Items.IndexOf(item);

                await grid.DragAsync(grid.CellOf(row, c_IdColumn), 8, new Vector(80, -row.Bounds.Height - 8), () =>
                    ShouldShowTheLine(grid.Rows[1], @"DraggingUp", new Thickness(0, 2, 0, 0)));

                grid.Probe.Starts.ShouldBe(1);
                grid.Probe.Item.ShouldBeSameAs(item);
                grid.Items.IndexOf(item).ShouldBe(place - 1, @"the row goes above the row of the release");
            });

        [Theory]
        [InlineData(c_ActivitiesGrid)]
        [InlineData(c_ResourcesGrid)]
        [InlineData(c_WorkStreamsGrid)]
        public Task Drag_Given_AnotherCell_Then_NoRowMoves(string gridName) =>
            RunAsync(gridName, c_SomeWorkStreams, async grid =>
            {
                List<object> before = grid.Items;
                DataGridRow row = grid.Rows[1];

                await grid.DragAsync(grid.CellOf(row, NameColumnOf(gridName)), 20, new Vector(0, row.Bounds.Height + 8));

                grid.Probe.Starts.ShouldBe(0);
                grid.Items.ShouldBe(before);

                // The other columns too: only the content of an ID cell has the behavior, and each row has it one time.
                List<Control> idCells = [.. grid.Rows.Select(x => grid.ContentOf(x, c_IdColumn))];
                List<Control> dragged = [.. grid.DragBehaviors.Select(x => x.Control)];
                idCells.ShouldBeSubsetOf(dragged);
                dragged.ShouldAllBe(x => x.FindAncestorOfType<DataGridCell>() != null && ReferenceEquals(
                    x, grid.ContentOf(x.FindAncestorOfType<DataGridRow>()!, c_IdColumn)));
            });
    }
}

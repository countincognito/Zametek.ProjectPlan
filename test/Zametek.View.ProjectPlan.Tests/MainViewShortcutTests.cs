using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using ReactiveUI;
using Shouldly;
using System.Windows.Input;
using Xunit;
using Zametek.Contract.ProjectPlan;
using Zametek.ViewModel.ProjectPlan;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// The shortcuts of the main view, with real keys in the real application. A key goes to the element with the focus, and
    /// then up through its parents. When nothing has the focus, the key goes to the window only. The shortcuts were on the view
    /// only, below the window, and thus they did nothing directly after the start and after a click on a button that turns
    /// itself off.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class MainViewShortcutTests
    {
        private const string c_ActivitiesGrid = @"ActivitiesGrid";

        // More than the size of a double click, which is 4 units for a mouse.
        private const double c_ClickDistance = 16.0;

        private readonly ApplicationFixture m_Fixture;
        private int m_ClickSide = 1;

        public MainViewShortcutTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        public enum FocusPlace
        {
            Nowhere,
            Cell,
            Tab,
        }

        /// <summary>
        /// Runs a test with a copy of the plan open, because Ctrl+S writes the file of the open plan.
        /// </summary>
        private Task RunAsync(Func<ApplicationDriver, string, Task> test) =>
            m_Fixture.RunAsync(async app =>
            {
                string root = Directory.CreateTempSubdirectory(@"zpp-shortcuts-").FullName;

                try
                {
                    string path = Path.Combine(root, @"plan.zpp");
                    File.Copy(Path.Combine(AppContext.BaseDirectory, @"TestFiles", @"sample_v0_6_1.zpp"), path);
                    await app.Main.OpenProjectFileAsync(path);
                    await app.SettleAsync();
                    app.ShouldHaveNoErrors();
                    await test(app, path);
                }
                finally
                {
                    // The application stays for the next test.
                    await app.Main.ClearRecentProjectFilePathsAsync();
                    Directory.Delete(root, recursive: true);
                }
            });

        private static MainView ViewOf(ApplicationDriver app) => app.Window.GetVisualDescendants().OfType<MainView>().Single();

        private static IInputElement? FocusedElementOf(ApplicationDriver app) => app.Window.FocusManager.ShouldNotBeNull().GetFocusedElement();

        private static List<(Key Key, PhysicalKey PhysicalKey, ICommand Command)> ShortcutsOf(IMainViewModel main) =>
        [
            (Key.O, PhysicalKey.O, main.OpenProjectFileCommand),
            (Key.S, PhysicalKey.S, main.SaveProjectFileCommand),
            (Key.D, PhysicalKey.D, main.ToggleShowDatesCommand),
            (Key.F, PhysicalKey.F, main.ToggleUseClassicDatesCommand),
            (Key.W, PhysicalKey.W, main.ToggleHideCostCommand),
            (Key.E, PhysicalKey.E, main.ToggleHideBillingCommand),
            (Key.L, PhysicalKey.L, main.SaveLayoutCommand),
        ];

        /// <summary>
        /// Clicks the control, and never at the place of the click before. Two clicks at one place within the double click time
        /// are a double click, and Dock floats a tab on it: on a fast computer, the tab left the window with the focus.
        /// </summary>
        private async Task ClickAsync(ApplicationDriver app, Control control)
        {
            control.BringIntoView();
            await app.SettleAsync();
            control.Bounds.Width.ShouldBeGreaterThan(c_ClickDistance, @"precondition: two places to click");
            m_ClickSide = -m_ClickSide;
            double x = (control.Bounds.Width + (m_ClickSide * c_ClickDistance)) / 2;
            Point place = control.TranslatePoint(new Point(x, control.Bounds.Height / 2), app.Window).ShouldNotBeNull();
            app.Window.MouseMove(place);
            app.Window.MouseDown(place, MouseButton.Left);
            app.Window.MouseUp(place, MouseButton.Left);
            await app.SettleAsync();
        }

        private async Task MoveFocusAsync(ApplicationDriver app, FocusPlace place)
        {
            switch (place)
            {
                case FocusPlace.Nowhere:
                    app.Window.FocusManager.ShouldNotBeNull().Focus(null);
                    await app.SettleAsync();
                    FocusedElementOf(app).ShouldBeNull();
                    break;

                case FocusPlace.Cell:
                    await app.ShowTabAsync(app.Activities);
                    await ClickAsync(app, app.GridOnShow(c_ActivitiesGrid).GetVisualDescendants().OfType<DataGridCell>().First(x => x.IsVisible && x.Bounds.Width > 0));
                    ShouldHaveTheFocusIn<DataGrid>(app);
                    break;

                case FocusPlace.Tab:
                    await ClickAsync(app, app.Window.GetVisualDescendants().OfType<ToolTabStripItem>().First(x => x.IsEffectivelyVisible));
                    ShouldHaveTheFocusIn<ToolTabStrip>(app);
                    break;
            }
        }

        private static void ShouldHaveTheFocusIn<T>(ApplicationDriver app)
            where T : Visual
        {
            Visual focused = FocusedElementOf(app).ShouldBeAssignableTo<Visual>().ShouldNotBeNull();
            focused.FindAncestorOfType<T>(includeSelf: true).ShouldNotBeNull($@"the focus is on {focused.GetType().Name}");
        }

        /// <summary>
        /// Presses Ctrl and the key, lets them go, and gives the number of the runs of the command. The state after two runs of a
        /// toggle looks like the state after no run, and thus the state cannot give the number.
        /// </summary>
        private static async Task<int> CountRunsAsync(ApplicationDriver app, Key key, PhysicalKey physicalKey, ICommand command)
        {
            var ends = new RunEnds();
            using IDisposable subscription = ((IReactiveCommand)command).IsExecuting.Subscribe(ends);
            app.Window.KeyPress(key, RawInputModifiers.Control, physicalKey, null);
            app.Window.KeyRelease(key, RawInputModifiers.Control, physicalKey, null);
            await app.UntilAsync(() => !ends.IsExecuting, $@"the end of the run of Ctrl+{key}");
            return ends.Count;
        }

        [Theory]
        [InlineData(FocusPlace.Nowhere)]
        [InlineData(FocusPlace.Cell)]
        [InlineData(FocusPlace.Tab)]
        public Task Shortcut_Given_AnyPlaceOfTheFocus_Then_ItsCommandRunsOneTime(FocusPlace place) =>
            RunAsync(async (app, _) =>
            {
                var main = (MainViewModel)app.Main;
                List<(Key Key, PhysicalKey PhysicalKey, ICommand Command)> shortcuts = ShortcutsOf(main);
                ViewOf(app).KeyBindings.Select(x => x.Gesture).ShouldBe(shortcuts.Select(x => new KeyGesture(x.Key, KeyModifiers.Control)), @"precondition: the shortcuts of the view");

                string dockLayout = app.Settings.DockLayout;
                bool[] Toggles() => [main.ShowDates, main.UseClassicDates, main.HideCost, main.HideBilling];
                bool[] before = Toggles();

                try
                {
                    var runs = new Dictionary<Key, int>();

                    foreach ((Key key, PhysicalKey physicalKey, ICommand command) in shortcuts)
                    {
                        // A command can move the focus, and thus each key starts from the same place.
                        await MoveFocusAsync(app, place);
                        runs[key] = await CountRunsAsync(app, key, physicalKey, command);
                    }

                    string.Join(@", ", runs.Select(x => $@"{x.Key}: {x.Value}")).ShouldBe(string.Join(@", ", shortcuts.Select(x => $@"{x.Key}: 1")));
                    Toggles().ShouldBe(before.Select(x => !x));
                }
                finally
                {
                    // The settings are those of the plan and of the application, and the application stays for the next test.
                    (main.ShowDates, main.UseClassicDates, main.HideCost, main.HideBilling) = (before[0], before[1], before[2], before[3]);
                    app.Settings.DockLayout = dockLayout;
                    await app.SettleAsync();
                }
            });

        [Fact]
        public Task CtrlS_Given_AClickOnAButtonThatTurnsItselfOff_Then_ThePlanIsSaved() =>
            RunAsync(async (app, path) =>
            {
                ISimulationChartManagerViewModel simulation = app.Simulation.Simulation;
                await app.ShowTabAsync(app.Simulation);
                simulation.Iterations = 200;
                simulation.RunSimulationCommand.Execute(null);
                await app.UntilAsync(() => simulation.HasResult && !simulation.IsRunning, @"a result");

                Button clear = app.Window.GetVisualDescendants().OfType<SimulationManagerView>().Single()
                    .GetVisualDescendants().OfType<Button>().Single(x => x.Content as string == Resource.ProjectPlan.Menus.Menu_ClearSimulationResult);
                await ClickAsync(app, clear);
                await app.UntilAsync(() => !simulation.HasResult, @"the result cleared");

                clear.IsEffectivelyEnabled.ShouldBeFalse(@"precondition: the button turned itself off");
                FocusedElementOf(app).ShouldBeNull(@"precondition: nothing has the focus");
                app.Main.ProjectHasChanges.ShouldBeTrue(@"precondition: there is something to save");
                byte[] before = await File.ReadAllBytesAsync(path);

                (await CountRunsAsync(app, Key.S, PhysicalKey.S, app.Main.SaveProjectFileCommand)).ShouldBe(1);

                app.Main.ProjectHasChanges.ShouldBeFalse();
                (await File.ReadAllBytesAsync(path)).AsSpan().SequenceEqual(before).ShouldBeFalse(@"the file has the change");
            });

        [Fact]
        public Task KeyBindings_Given_LoadedTwoTimesAndUnloaded_Then_TheWindowHasEachShortcutOneTimeAndThenNone() =>
            m_Fixture.RunAsync(async app =>
            {
                MainView view = ViewOf(app);
                view.KeyBindings.Count.ShouldBe(7);

                // A shortcut that is not from the view stays as it is.
                var other = new KeyBinding { Gesture = new KeyGesture(Key.F12) };
                app.Window.KeyBindings.Insert(0, other);

                try
                {
                    view.RaiseEvent(new RoutedEventArgs(Control.LoadedEvent));
                    await app.SettleAsync();
                    app.Window.KeyBindings.ShouldBe([other, .. view.KeyBindings], @"after a second Loaded");

                    app.Window.Content = null;
                    await app.SettleAsync();
                    view.IsLoaded.ShouldBeFalse();
                    app.Window.KeyBindings.ShouldBe([other], @"after Unloaded");
                    view.KeyBindings.Count.ShouldBe(7);
                }
                finally
                {
                    app.Window.Content = view;
                    await app.SettleAsync();
                    app.Window.KeyBindings.Remove(other);
                }

                app.Window.KeyBindings.ShouldBe(view.KeyBindings, @"after the next Loaded");
            });
    }
}

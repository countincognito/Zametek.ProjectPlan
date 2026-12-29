using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;
using Zametek.Contract.ProjectPlan;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// The buttons of the dock "Simulation" in the real application. The dock is narrow, and its edge cuts a button that is on
    /// one line with the others and does not fit.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class SimulationManagerViewTests
    {
        private readonly ApplicationFixture m_Fixture;

        public SimulationManagerViewTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        private static Button ButtonOf(SimulationManagerView view, string text) =>
            view.GetVisualDescendants().OfType<Button>().Single(x => x.Content as string == text);

        [Fact]
        public Task Buttons_Given_TheDefaultWidthAndAStaleResult_Then_TheDockShowsAllOfThemAndTheLastOneClearsTheResult() =>
            m_Fixture.RunAsync(async app =>
            {
                ISimulationChartManagerViewModel simulation = app.Simulation.Simulation;
                await app.ShowTabAsync(app.Simulation);
                simulation.Iterations = 200;
                simulation.RunSimulationCommand.Execute(null);
                await app.UntilAsync(() => simulation.HasResult && !simulation.IsRunning, @"a result");
                app.Activities.AddManagedActivityCommand.Execute(null);
                await Task.Run(app.Core.RunCompile);
                await app.UntilAsync(() => simulation.IsResultStale, @"the result stale");

                SimulationManagerView view = app.Window.GetVisualDescendants().OfType<SimulationManagerView>().Single();
                Button clear = ButtonOf(view, Resource.ProjectPlan.Menus.Menu_ClearSimulationResult);
                Button[] buttons =
                [
                    ButtonOf(view, Resource.ProjectPlan.Menus.Menu_RunSimulation),
                    ButtonOf(view, Resource.ProjectPlan.Menus.Menu_CancelSimulation),
                    clear,
                ];

                // The settings scroll up and down when the dock is not high, and never to the side.
                foreach (Button button in buttons)
                {
                    double left = button.TranslatePoint(default, view).ShouldNotBeNull().X;
                    left.ShouldBeGreaterThanOrEqualTo(0);
                    (left + button.Bounds.Width).ShouldBeLessThanOrEqualTo(view.Bounds.Width, $@"the right edge of {button.Content}");
                }

                clear.IsEffectivelyEnabled.ShouldBeTrue();
                clear.Command.ShouldNotBeNull().Execute(null);
                await app.UntilAsync(() => app.Core.SimulationSummary is null && !simulation.HasResult, @"the result cleared");

                clear.IsEffectivelyEnabled.ShouldBeFalse();
                simulation.Statistics.ShouldBeEmpty();
                simulation.IsResultStale.ShouldBeFalse();
                simulation.Iterations.ShouldBe(200);
            });
    }
}

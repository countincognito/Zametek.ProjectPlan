using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using ScottPlot;
using ScottPlot.Avalonia;
using ScottPlot.Plottables;
using Shouldly;
using Xunit;
using Zametek.ViewModel.ProjectPlan;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// A drag of the end of a bar with Shift down changes the duration of the activity at the release. The view of the Gantt
    /// chart takes the capture of the pointer for this drag, and the chart does not pan. If the window loses the capture
    /// during the drag, the bar goes back to where the drag began, and the plan does not change. The end of a drag of
    /// ScottPlot at a lost capture (T084) must not change this.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class GanttChartManagerViewTests
    {
        private readonly ApplicationFixture m_Fixture;

        public GanttChartManagerViewTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        [Fact]
        public Task ShiftDrag_Given_TheCaptureGoesDuringTheDrag_Then_TheBarGoesBackAndThePlanAndTheChartDoNotChange() =>
            m_Fixture.RunAsync(async app =>
            {
                await app.ShowTabAsync(app.Gantt);

                GanttChartManagerView view = app.GanttViewOnShow();
                ContentControl container = view.FindControl<ContentControl>(@"scottplot").ShouldNotBeNull();
                AvaPlot avaPlot = container.Content.ShouldBeOfType<AvaPlot>();

                // The hit test of the end of a bar needs the pixels of the last render.
                app.Window.CaptureRenderedFrame()?.Dispose();

                (AnnotatedBar bar, Point end) = BarWithItsEndOnShow(app.Window, avaPlot);
                double startValue = bar.Value;
                int duration = app.Core.RawActivities.Single(x => x.Id == bar.ActivityId).Duration;
                AxisLimits before = avaPlot.Plot.Axes.GetLimits();

                IPointer? pointer = null;
                void KeepThePointer(object? sender, PointerPressedEventArgs e) => pointer = e.Pointer;
                app.Window.AddHandler(InputElement.PointerPressedEvent, KeepThePointer, RoutingStrategies.Tunnel, handledEventsToo: true);

                try
                {
                    app.Window.MouseDown(end, MouseButton.Left, RawInputModifiers.Shift);
                    app.Window.MouseMove(end + new Point(40, 0), RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
                    bar.Value.ShouldNotBe(startValue, "precondition: the drag moved the end of the bar");
                    pointer.ShouldNotBeNull().Captured.ShouldBeSameAs(container, "precondition: the view has the capture");

                    // The window loses the capture, as with Alt+Tab: no release arrives.
                    pointer.Capture(null);
                    bar.Value.ShouldBe(startValue);

                    app.Window.MouseMove(end + new Point(80, 0));
                    await app.SettleAsync();
                }
                finally
                {
                    app.Window.RemoveHandler(InputElement.PointerPressedEvent, KeepThePointer);
                    pointer?.Capture(null);
                }

                bar.Value.ShouldBe(startValue);
                app.Core.RawActivities.Single(x => x.Id == bar.ActivityId).Duration.ShouldBe(duration);
                avaPlot.Plot.Axes.GetLimits().ShouldBe(before);
            });

        // A bar of an activity, and the point of the window at the middle of its end, if the end is inside the chart.
        private static (AnnotatedBar Bar, Point End) BarWithItsEndOnShow(Window window, AvaPlot avaPlot)
        {
            ScottPlot.PixelRect dataRect = avaPlot.Plot.RenderManager.LastRender.DataRect;
            BarPlot barPlot = avaPlot.Plot.GetPlottables<BarPlot>().First();

            foreach (AnnotatedBar bar in barPlot.Bars.OfType<AnnotatedBar>().Where(x => x.ActivityId != 0))
            {
                Pixel end = avaPlot.Plot.GetPixel(new Coordinates(bar.Value, bar.Position));

                // Room on the right for the drag.
                if (end.X > dataRect.Left + 10 && end.X < dataRect.Right - 100 && end.Y > dataRect.Top && end.Y < dataRect.Bottom)
                {
                    return (bar, avaPlot.TranslatePoint(new Point(end.X, end.Y), window).ShouldNotBeNull());
                }
            }

            throw new InvalidOperationException(@"No bar of the Gantt chart has its end inside the chart.");
        }
    }
}

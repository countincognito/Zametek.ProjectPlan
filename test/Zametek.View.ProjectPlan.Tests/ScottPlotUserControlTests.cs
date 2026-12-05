using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ScottPlot;
using ScottPlot.Avalonia;
using ScottPlot.Interactivity.UserActionResponses;
using Shouldly;
using Xunit;
using IUserActionResponse = ScottPlot.Interactivity.IUserActionResponse;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// A drag on a chart ends when the user releases the button: a pan with the left button, a zoom with the right button,
    /// and a zoom rectangle with the middle button. If the window loses the pointer capture during the drag, for example with
    /// Alt+Tab, no release arrives. With ScottPlot 5.1.59, the drag then stayed open, and each move with no button down
    /// panned or zoomed the chart (T084). A lost capture now ends the drag, and the chart stays where the drag put it. These
    /// tests use the control of each chart, with a real AvaPlot, a real pointer and a real loss of the capture.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class ScottPlotUserControlTests
    {
        private static readonly Point s_Press = new(200, 150);

        private readonly ApplicationFixture m_Fixture;

        public ScottPlotUserControlTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        [Fact]
        public async Task Pan_Given_TheCaptureGoesDuringTheDrag_Then_AMoveWithNoButtonDoesNotPan()
        {
            (AxisLimits before, AxisLimits afterPan, AxisLimits afterLoss, AxisLimits afterMove) = await m_Fixture.Session.Dispatch(() =>
            {
                using Chart chart = Chart.Show();
                AxisLimits before = chart.Limits;

                chart.Window.MouseDown(s_Press, MouseButton.Left);
                chart.Window.MouseMove(new Point(260, 150), RawInputModifiers.LeftMouseButton);
                AxisLimits afterPan = chart.Limits;

                // The window loses the capture, as with Alt+Tab: no release arrives.
                chart.LoseCapture();
                AxisLimits afterLoss = chart.Limits;
                chart.Window.MouseMove(new Point(320, 200));

                return (before, afterPan, afterLoss, chart.Limits);
            }, CancellationToken.None);

            afterPan.ShouldNotBe(before, "precondition: the drag panned the chart");

            // No jump back: the chart stays where the pan put it.
            afterLoss.ShouldBe(afterPan);
            afterMove.ShouldBe(afterPan);
        }

        [Fact]
        public async Task Pan_Given_TheCaptureGoesDuringTheDrag_Then_TheResponsesOfTheChartStayAsTheyWere()
        {
            // The control removes the context menu of ScottPlot, because each chart has its own. The end of the drag must not
            // put it back (UserInputProcessor.Reset would put back all the default responses).
            (IUserActionResponse[] before, IUserActionResponse[] after) = await m_Fixture.Session.Dispatch(() =>
            {
                using Chart chart = Chart.Show();
                IUserActionResponse[] before = [.. chart.AvaPlot.UserInputProcessor.UserActionResponses];

                chart.Window.MouseDown(s_Press, MouseButton.Left);
                chart.Window.MouseMove(new Point(260, 150), RawInputModifiers.LeftMouseButton);
                chart.LoseCapture();
                chart.Window.MouseMove(new Point(320, 200));

                IUserActionResponse[] after = [.. chart.AvaPlot.UserInputProcessor.UserActionResponses];
                return (before, after);
            }, CancellationToken.None);

            before.OfType<SingleClickContextMenu>().ShouldBeEmpty("precondition: the control removed the context menu of ScottPlot");
            before.OfType<MouseDragPan>().ShouldHaveSingleItem("precondition: the chart pans");
            after.ShouldBe(before);
        }

        [Fact]
        public async Task Pan_Given_AReleaseAtTheEndOfTheDrag_Then_TheChartKeepsThePanAndAMoveWithNoButtonDoesNotPan()
        {
            (AxisLimits before, AxisLimits afterRelease, AxisLimits afterMove, bool isCaptured) = await m_Fixture.Session.Dispatch(() =>
            {
                using Chart chart = Chart.Show();
                AxisLimits before = chart.Limits;

                chart.Window.MouseDown(s_Press, MouseButton.Left);
                chart.Window.MouseMove(new Point(260, 150), RawInputModifiers.LeftMouseButton);
                chart.Window.MouseUp(new Point(260, 150), MouseButton.Left);
                AxisLimits afterRelease = chart.Limits;
                bool isCaptured = chart.Pointer?.Captured is not null;
                chart.Window.MouseMove(new Point(320, 200));

                return (before, afterRelease, chart.Limits, isCaptured);
            }, CancellationToken.None);

            afterRelease.ShouldNotBe(before);
            isCaptured.ShouldBeFalse();
            afterMove.ShouldBe(afterRelease);
        }

        [Fact]
        public async Task Pan_Given_ControlIsDownForTwoDragsWithAReleaseBetween_Then_TheSecondDragStillPansOnlyAcross()
        {
            // The release of the first drag also ends the capture. The second drag must work as the first: with Control down,
            // a drag of ScottPlot pans only across, and the vertical axis stays.
            (AxisLimits before, AxisLimits afterFirst, AxisLimits afterSecond) = await m_Fixture.Session.Dispatch(() =>
            {
                using Chart chart = Chart.Show();
                AxisLimits before = chart.Limits;

                chart.AvaPlot.Focus();
                chart.Window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);

                chart.Window.MouseDown(s_Press, MouseButton.Left, RawInputModifiers.Control);
                chart.Window.MouseMove(new Point(260, 190), RawInputModifiers.LeftMouseButton | RawInputModifiers.Control);
                chart.Window.MouseUp(new Point(260, 190), MouseButton.Left, RawInputModifiers.Control);
                AxisLimits afterFirst = chart.Limits;

                chart.Window.MouseDown(s_Press, MouseButton.Left, RawInputModifiers.Control);
                chart.Window.MouseMove(new Point(260, 190), RawInputModifiers.LeftMouseButton | RawInputModifiers.Control);
                chart.Window.MouseUp(new Point(260, 190), MouseButton.Left, RawInputModifiers.Control);

                chart.Window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);

                return (before, afterFirst, chart.Limits);
            }, CancellationToken.None);

            afterFirst.Left.ShouldNotBe(before.Left, "precondition: the first drag panned across");
            afterFirst.Bottom.ShouldBe(before.Bottom, "precondition: with Control down, the first drag did not pan up or down");
            afterFirst.Top.ShouldBe(before.Top, "precondition: with Control down, the first drag did not pan up or down");

            afterSecond.Left.ShouldNotBe(afterFirst.Left);
            afterSecond.Bottom.ShouldBe(before.Bottom);
            afterSecond.Top.ShouldBe(before.Top);
        }

        [Fact]
        public async Task Zoom_Given_TheCaptureGoesDuringTheDragOfTheRightButton_Then_AMoveWithNoButtonDoesNotZoom()
        {
            (AxisLimits before, AxisLimits afterZoom, AxisLimits afterLoss, AxisLimits afterMove) = await m_Fixture.Session.Dispatch(() =>
            {
                using Chart chart = Chart.Show();
                AxisLimits before = chart.Limits;

                chart.Window.MouseDown(s_Press, MouseButton.Right);
                chart.Window.MouseMove(new Point(260, 120), RawInputModifiers.RightMouseButton);
                AxisLimits afterZoom = chart.Limits;

                chart.LoseCapture();
                AxisLimits afterLoss = chart.Limits;
                chart.Window.MouseMove(new Point(320, 200));

                return (before, afterZoom, afterLoss, chart.Limits);
            }, CancellationToken.None);

            afterZoom.ShouldNotBe(before, "precondition: the drag zoomed the chart");
            afterLoss.ShouldBe(afterZoom);
            afterMove.ShouldBe(afterZoom);
        }

        [Fact]
        public async Task ZoomRectangle_Given_TheCaptureGoesDuringTheDragOfTheMiddleButton_Then_TheRectangleGoesAndTheChartDoesNotZoom()
        {
            (bool shownInTheDrag, bool shownAfterLoss, bool shownAfterMove, AxisLimits before, AxisLimits after) = await m_Fixture.Session.Dispatch(() =>
            {
                using Chart chart = Chart.Show();
                AxisLimits before = chart.Limits;

                chart.Window.MouseDown(new Point(150, 100), MouseButton.Middle);
                chart.Window.MouseMove(new Point(250, 200), RawInputModifiers.MiddleMouseButton);
                bool shownInTheDrag = chart.Plot.ZoomRectangle.IsVisible;

                chart.LoseCapture();
                bool shownAfterLoss = chart.Plot.ZoomRectangle.IsVisible;
                chart.Window.MouseMove(new Point(300, 220));

                return (shownInTheDrag, shownAfterLoss, chart.Plot.ZoomRectangle.IsVisible, before, chart.Limits);
            }, CancellationToken.None);

            shownInTheDrag.ShouldBeTrue("precondition: the drag showed the zoom rectangle");
            shownAfterLoss.ShouldBeFalse();
            shownAfterMove.ShouldBeFalse();
            after.ShouldBe(before);
        }

        [Fact]
        public async Task ZoomRectangle_Given_TheCaptureGoesDuringTheDragOfTheMiddleButton_Then_TheChartDrawsAgainWithNoRectangle()
        {
            // A frame with no change does not draw the plot again. After the end of the drag, the next frame must draw it again,
            // or the rectangle stays on the screen.
            (int afterTheDrag, int withNoChange, int afterLoss, bool shownAtTheLastRender) = await m_Fixture.Session.Dispatch(() =>
            {
                using Chart chart = Chart.Show();

                chart.Window.MouseDown(new Point(150, 100), MouseButton.Middle);
                chart.Window.MouseMove(new Point(250, 200), RawInputModifiers.MiddleMouseButton);
                int afterTheDrag = chart.DrawAFrame();
                int withNoChange = chart.DrawAFrame();

                chart.LoseCapture();
                int afterLoss = chart.DrawAFrame();

                return (afterTheDrag, withNoChange, afterLoss, chart.Plot.ZoomRectangle.IsVisible);
            }, CancellationToken.None);

            withNoChange.ShouldBe(afterTheDrag, "precondition: a frame with no change does not draw the plot again");
            afterLoss.ShouldBeGreaterThan(withNoChange);
            shownAtTheLastRender.ShouldBeFalse();
        }

        /// <summary>
        /// A window with the control of a chart, as each chart view has it: a container that the control gets, and a plot
        /// from 0 to 10 on each axis. The pointer of the last press, for a test that takes the capture away.
        /// </summary>
        private sealed class Chart
            : IDisposable
        {
            private Chart(Window window, ContentControl container)
            {
                Window = window;
                Container = container;
                Window.AddHandler(InputElement.PointerPressedEvent, (_, e) => Pointer = e.Pointer, RoutingStrategies.Tunnel, handledEventsToo: true);
            }

            public Window Window { get; }

            public ContentControl Container { get; }

            public IPointer? Pointer { get; private set; }

            public AvaPlot AvaPlot => Container.Content.ShouldBeOfType<AvaPlot>();

            public Plot Plot => AvaPlot.Plot;

            public AxisLimits Limits => Plot.Axes.GetLimits();

            public static Chart Show()
            {
                var container = new ContentControl();
                var control = new ScottPlotUserControl { Content = container };
                control.InitializePlotContainer(container);

                var plot = new Plot();
                plot.Axes.SetLimits(0, 10, 0, 10);
                control.Plot = plot;

                var window = new Window { Width = 400, Height = 300, Content = control };
                window.Show();

                // A drag of ScottPlot needs the pixels of the last render.
                Dispatcher.UIThread.RunJobs();
                window.CaptureRenderedFrame()?.Dispose();
                plot.RenderManager.RenderCount.ShouldBeGreaterThan(0, "precondition: the chart has a render");

                return new Chart(window, container);
            }

            // The count of the renders of the plot after one more frame of the window.
            public int DrawAFrame()
            {
                Window.CaptureRenderedFrame()?.Dispose();
                return Plot.RenderManager.RenderCount;
            }

            // The window loses the capture of the chart, as with Alt+Tab.
            public void LoseCapture()
            {
                Pointer.ShouldNotBeNull("precondition: a press");
                Pointer.Captured.ShouldBeSameAs(AvaPlot, "precondition: the chart has the capture");
                Pointer.Capture(null);
            }

            public void Dispose()
            {
                Pointer?.Capture(null);
                Window.Close();
            }
        }
    }
}

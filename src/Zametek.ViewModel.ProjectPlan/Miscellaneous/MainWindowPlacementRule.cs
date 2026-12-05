using Zametek.Common.ProjectPlan;

namespace Zametek.ViewModel.ProjectPlan
{
    /// <summary>
    /// The working area of one screen: the screen without the task bar and the docks. The place and the size are in
    /// physical pixels of the virtual screen, as the window system gives them. The scaling is the number of physical
    /// pixels in one device-independent unit (1.5 at 144 dots per inch).
    /// </summary>
    public readonly record struct ScreenWorkingArea(
        int X,
        int Y,
        int Width,
        int Height,
        double Scaling,
        bool IsPrimary);

    /// <summary>
    /// What the start does with the main window. <see cref="AsBefore"/> sets nothing, and the start is as before the
    /// setting: the window system gives the place and the size.
    /// </summary>
    public sealed record MainWindowStart
    {
        public static MainWindowStart AsBefore { get; } = new();

        /// <summary>
        /// True when the window opens at <see cref="X"/>, <see cref="Y"/>. False when the window system gives the place.
        /// </summary>
        public bool UsesPlace { get; init; }

        /// <summary>
        /// The place of the window with its frame, in physical pixels. Only when <see cref="UsesPlace"/> is true.
        /// </summary>
        public int X { get; init; }

        /// <inheritdoc cref="X"/>
        public int Y { get; init; }

        /// <summary>
        /// The size of the client area in device-independent units, or null for the size that the window system gives.
        /// </summary>
        public double? Width { get; init; }

        /// <inheritdoc cref="Width"/>
        public double? Height { get; init; }

        public bool IsMaximized { get; init; }

        /// <summary>
        /// The normal place and size that this start gives the window: the saved place (also when the start does not use
        /// it) and the size of the start. Null for <see cref="AsBefore"/>. The save at the close keeps these values while
        /// the window has not been in the normal state, for example when it opened maximized and closed maximized.
        /// </summary>
        public WindowPlacementModel? NormalBounds { get; init; }
    }

    /// <summary>
    /// Decides how the main window opens from the value that the last close saved and the screens of today. It uses no
    /// type of Avalonia, and so the tests give it plain numbers.
    /// </summary>
    /// <remarks>
    /// The rule of the title strip. The title strip is the top <see cref="TitleStripHeight"/> units of the window, across
    /// its full width. The saved place is used only when, on one screen, the full height of the strip is in the working
    /// area, and at least <see cref="MinimumVisibleTitleStripWidth"/> units of its width are in it (or the full width of a
    /// narrower window). Thus, the user can always take the title bar with the mouse. The strip is measured with the
    /// scaling of each screen: 30 units are 30 pixels at a scaling of 1, and 45 pixels at 1.5. When no screen has enough
    /// of the strip, for example because the screen of the last close is gone, the window system gives the place, as
    /// before this setting.
    ///
    /// The size is limited to the working area of the screen that has the strip, or of the primary screen when the
    /// window system gives the place. The frame of the window is not in the size, and so a window of the full size can
    /// go past the bottom edge by the height of the frame. The title strip stays on the screen.
    ///
    /// A value that is not a place and a size (a size of zero or less, a number that is not finite, a place outside the
    /// range of a pixel) gives <see cref="MainWindowStart.AsBefore"/>, and so does a list with no usable screen.
    ///
    /// The limits. Under Wayland on Linux, a program cannot set the place of its window: the size and the maximized
    /// state apply, and the place comes from the compositor. Nobody examined the start on macOS or on a Linux desktop.
    /// The checks of 2026-12-04 in the built application had one screen at a scaling of 1, and so nobody saw two screens
    /// or two scalings. A window that Windows snapped to a half of the screen is in the normal state, and so its snapped
    /// place and size are the ones that the close saves.
    /// </remarks>
    public static class MainWindowPlacementRule
    {
        /// <summary>
        /// The height of the title strip, in device-independent units: about the height of the title bar of Windows.
        /// </summary>
        public const double TitleStripHeight = 30.0;

        /// <summary>
        /// The width of the title strip that must be on one screen, in device-independent units.
        /// </summary>
        public const double MinimumVisibleTitleStripWidth = 100.0;

        /// <summary>
        /// True when the value has a place and a size that a window can have.
        /// </summary>
        public static bool IsUsable(WindowPlacementModel? placement) =>
            placement is not null
            && IsPixel(placement.X)
            && IsPixel(placement.Y)
            && double.IsFinite(placement.Width)
            && double.IsFinite(placement.Height)
            && placement.Width > 0.0
            && placement.Height > 0.0;

        public static MainWindowStart Decide(
            WindowPlacementModel? saved,
            IReadOnlyList<ScreenWorkingArea> screens)
        {
            ArgumentNullException.ThrowIfNull(screens);

            if (!IsUsable(saved))
            {
                return MainWindowStart.AsBefore;
            }

            List<ScreenWorkingArea> usableScreens = [.. screens.Where(IsUsable)];

            if (usableScreens.Count == 0)
            {
                return MainWindowStart.AsBefore;
            }

            int x = (int)Math.Round(saved!.X);
            int y = (int)Math.Round(saved.Y);

            ScreenWorkingArea? placeScreen = null;
            double mostVisible = 0.0;

            foreach (ScreenWorkingArea screen in usableScreens)
            {
                double visible = VisibleTitleStripWidth(x, y, LimitedWidth(saved.Width, screen), screen);

                if (visible > mostVisible)
                {
                    mostVisible = visible;
                    placeScreen = screen;
                }
            }

            bool usesPlace = placeScreen is not null;
            ScreenWorkingArea sizeScreen = placeScreen
                ?? usableScreens.FirstOrDefault(screen => screen.IsPrimary, usableScreens[0]);

            double width = LimitedWidth(saved.Width, sizeScreen);
            double height = Math.Min(saved.Height, sizeScreen.Height / sizeScreen.Scaling);

            return new MainWindowStart
            {
                UsesPlace = usesPlace,
                X = usesPlace ? x : 0,
                Y = usesPlace ? y : 0,
                Width = width,
                Height = height,
                IsMaximized = saved.IsMaximized,
                NormalBounds = new WindowPlacementModel
                {
                    X = x,
                    Y = y,
                    Width = width,
                    Height = height,
                },
            };
        }

        // The width of the title strip, in physical pixels, that is in the working area of the screen. Zero when the full
        // height of the strip is not in it, or when the part in it is less than the minimum.
        private static double VisibleTitleStripWidth(
            int x,
            int y,
            double width,
            ScreenWorkingArea screen)
        {
            double top = y;
            double bottom = y + (TitleStripHeight * screen.Scaling);

            if (top < screen.Y
                || bottom > (double)screen.Y + screen.Height)
            {
                return 0.0;
            }

            double left = Math.Max(x, (double)screen.X);
            double right = Math.Min(x + (width * screen.Scaling), (double)screen.X + screen.Width);
            double visible = right - left;
            double needed = Math.Min(MinimumVisibleTitleStripWidth, width) * screen.Scaling;

            return visible >= needed ? visible : 0.0;
        }

        private static double LimitedWidth(double width, ScreenWorkingArea screen) =>
            Math.Min(width, screen.Width / screen.Scaling);

        // A place in pixels must round to an int, as Avalonia keeps it.
        private static bool IsPixel(double value) =>
            double.IsFinite(value)
            && Math.Round(value) >= int.MinValue
            && Math.Round(value) <= int.MaxValue;

        private static bool IsUsable(ScreenWorkingArea screen) =>
            screen.Width > 0
            && screen.Height > 0
            && double.IsFinite(screen.Scaling)
            && screen.Scaling > 0.0;
    }
}

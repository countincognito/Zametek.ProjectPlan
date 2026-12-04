namespace Zametek.Common.ProjectPlan
{
    // The place and the size of a window in its normal state, and whether it was maximized. The desktop keeps the value
    // of its main window at the close, and uses it at the next start.
    //
    // The units are those of Avalonia. X and Y are the place of the window with its frame (Window.Position), in physical
    // pixels of the virtual screen: the primary screen has its top left corner at 0, 0, and a screen to the left of it
    // or above it has negative values. Width and Height are the size of the client area (Window.Width and Window.Height),
    // in device-independent units: one unit is one pixel at a scaling of 1 (96 dots per inch), and 1.5 pixels at a
    // scaling of 1.5. All four are double, and so each JSON number can be read: a number that cannot be a place or a size
    // does not stop the read of the settings file, and the start ignores the value (MainWindowPlacementRule).
    [Serializable]
    public record WindowPlacementModel
    {
        public double X { get; init; }

        public double Y { get; init; }

        public double Width { get; init; }

        public double Height { get; init; }

        public bool IsMaximized { get; init; }
    }
}

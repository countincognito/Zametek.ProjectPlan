using Zametek.Common.ProjectPlan;

namespace Zametek.ViewModel.ProjectPlan
{
    /// <summary>
    /// Keeps the place and the size of the main window in its normal state, for the save at the close. A maximized or a
    /// minimized window does not change them, and so "restore" at the next start gives the normal place and size.
    /// </summary>
    /// <remarks>
    /// The window must give the values only when its state is known. On Windows, the notifications of a move and of a
    /// change of size at a maximize or a minimize come before the state changes: a maximized window gives about -8, -8
    /// and the size of the screen, and a minimized one about -32000, -32000. A value that the window gives at the
    /// notification itself, with the state of that time, is wrong. Thus, the window posts a check to the dispatcher at
    /// each notification, and the check gives the place, the size and the state of that later time.
    /// </remarks>
    public sealed class MainWindowPlacementTracker
    {
        private WindowPlacementModel? m_NormalBounds;

        /// <param name="normalBounds">The normal place and size that the start gave the window, or null.</param>
        public MainWindowPlacementTracker(WindowPlacementModel? normalBounds)
        {
            m_NormalBounds = MainWindowPlacementRule.IsUsable(normalBounds)
                ? normalBounds! with { IsMaximized = false }
                : null;
        }

        /// <summary>
        /// The normal place and size that the save at the close writes. Null when no value is known.
        /// </summary>
        public WindowPlacementModel? NormalBounds => m_NormalBounds;

        /// <summary>
        /// Gives the place (physical pixels), the size of the client area (device-independent units) and the state of
        /// the window. Only a window in the normal state with a usable place and size changes the normal bounds.
        /// </summary>
        public void Observe(
            int x,
            int y,
            double width,
            double height,
            bool isNormal)
        {
            if (!isNormal)
            {
                return;
            }

            var bounds = new WindowPlacementModel
            {
                X = x,
                Y = y,
                Width = width,
                Height = height,
            };

            if (MainWindowPlacementRule.IsUsable(bounds))
            {
                m_NormalBounds = bounds;
            }
        }

        /// <summary>
        /// The value for the settings file at the close: the normal bounds and the maximized state at the close. A window
        /// that closes minimized gives false, and so it opens in the normal state. Null when no normal bounds are known.
        /// </summary>
        public WindowPlacementModel? ToSave(bool isMaximized) =>
            m_NormalBounds is null
                ? null
                : m_NormalBounds with { IsMaximized = isMaximized };
    }
}

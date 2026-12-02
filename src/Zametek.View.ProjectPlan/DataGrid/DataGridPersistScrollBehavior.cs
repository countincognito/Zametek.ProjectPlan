using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Xaml.Interactivity;
using System;
using System.Linq;
using Zametek.Contract.ProjectPlan;

namespace Zametek.View.ProjectPlan
{
    // Keeps the item of the top row of a DataGrid in IDataGridScrollManager, by the name of the grid, and scrolls the grid
    // back to that item when the grid is loaded again. DataGridPersistLayoutBehavior keeps the layout of the columns.
    //
    // Dock keeps the view of a tab that is not on show. When the tab goes out of view, the grid leaves the visual tree and
    // Xaml.Behaviors detaches this behavior. When the tab comes back, the same grid goes into the visual tree again and
    // Xaml.Behaviors attaches the same behavior again. Thus the behavior keeps the top item one time, when it detaches: at
    // that time the rows of the grid still have the places that the user saw. When Dock makes a new view (for example, when
    // a tab floats), the detach of the old view keeps the item and the new view restores it.
    public class DataGridPersistScrollBehavior
        : Behavior<DataGrid>
    {
        private string m_GridName;
        private readonly IDataGridScrollManager m_DataGridManager;
        private DataGrid? m_DataGrid;
        private bool m_IsRestoringScroll;

        // When this part of the first row or more is above the top edge, the next row is the top row.
        private const double c_RowScrollThreshold = 0.5;

        public DataGridPersistScrollBehavior(IDataGridScrollManager dataGridManager)
        {
            m_DataGridManager = dataGridManager ?? throw new ArgumentNullException(nameof(dataGridManager));
            m_GridName = string.Empty;
            m_DataGrid = null;
        }

        protected override void OnAttached()
        {
            base.OnAttached();
            m_DataGrid = AssociatedObject;
            m_GridName = m_DataGrid?.Name ?? string.Empty;

            if (m_DataGrid is null
                || string.IsNullOrEmpty(m_GridName))
            {
                return;
            }

            // Restore the kept item when the DataGrid is loaded
            m_DataGrid.Loaded += OnLoaded;
        }

        protected override void OnDetaching()
        {
            SaveScrollPosition();
            if (m_DataGrid is not null)
            {
                m_DataGrid.Loaded -= OnLoaded;
            }
            m_GridName = string.Empty;
            base.OnDetaching();
        }

        private void OnLoaded(
            object? sender,
            RoutedEventArgs e)
        {
            RestoreScrollPosition();
        }

        // Keeps the item of the top row. A grid with no items keeps no item.
        private void SaveScrollPosition()
        {
            if (m_DataGrid is null
                || string.IsNullOrEmpty(m_GridName))
            {
                return;
            }

            // The restore did not run yet, and so the grid shows its first rows. The kept item is still correct.
            if (m_IsRestoringScroll)
            {
                return;
            }

            if (m_DataGrid.ItemsSource is null
                || !m_DataGrid.ItemsSource.Cast<object>().Any())
            {
                m_DataGridManager.SetScrollItem(m_GridName, null);
                return;
            }

            // A grid with items but with no row on show does not tell which row is at the top. Then the kept item stays.
            object? topItem = TopItem(m_DataGrid);

            if (topItem is not null)
            {
                m_DataGridManager.SetScrollItem(m_GridName, topItem);
            }
        }

        // The item of the first row on show, from the rows that the grid made. These rows have the order on the screen, which
        // is the order of the sort, and not always the order of ItemsSource. A row that is not on show does not count: the grid
        // hides a row that it keeps for a later item, and it can keep a row outside the viewport (for example, a row in edit).
        private static object? TopItem(DataGrid dataGrid)
        {
            DataGridRowsPresenter? presenter = dataGrid
                .GetVisualDescendants()
                .OfType<DataGridRowsPresenter>()
                .FirstOrDefault(x => ReferenceEquals(x.TemplatedParent, dataGrid));

            if (presenter is null)
            {
                return null;
            }

            double viewportHeight = presenter.Bounds.Height;
            DataGridRow? topRow = null;

            foreach (Control child in presenter.Children)
            {
                if (child is not DataGridRow row
                    || !row.IsVisible)
                {
                    continue;
                }

                Rect bounds = row.Bounds;

                if (bounds.Height <= 0.0
                    || bounds.Bottom <= 0.0
                    || bounds.Top >= viewportHeight
                    || -bounds.Top >= bounds.Height * c_RowScrollThreshold)
                {
                    continue;
                }

                if (topRow is null
                    || bounds.Top < topRow.Bounds.Top)
                {
                    topRow = row;
                }
            }

            return topRow?.DataContext;
        }

        // Restores the kept top item. The actual scroll is deferred to Background priority so it runs after the grid has
        // realised its rows. Until the restore has run, the flag tells a detach that the grid does not show the kept item yet.
        private void RestoreScrollPosition()
        {
            if (m_DataGrid is null
                || string.IsNullOrEmpty(m_GridName))
            {
                return;
            }

            object? topItem = m_DataGridManager.GetScrollItem(m_GridName);

            if (topItem is null)
            {
                return;
            }

            m_IsRestoringScroll = true;

            Dispatcher.UIThread.Post(() =>
            {
                if (m_DataGrid is not null
                    && m_DataGrid.ItemsSource is not null)
                {
                    object? lastItem = m_DataGrid.ItemsSource.Cast<object>().LastOrDefault();

                    // Scroll to the last item first, then to the target, so the target
                    // settles near the top of the viewport rather than just into view.
                    if (lastItem is not null)
                    {
                        m_DataGrid.ScrollIntoView(lastItem, null);
                    }

                    m_DataGrid.ScrollIntoView(topItem, null);
                }
            }, DispatcherPriority.Background);

            // Lift the guard after the restore above has run (same priority, queued later).
            Dispatcher.UIThread.Post(() => m_IsRestoringScroll = false, DispatcherPriority.Background);
        }
    }
}

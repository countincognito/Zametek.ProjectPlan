using System.Windows.Input;

namespace Zametek.Contract.ProjectPlan
{
    public interface IRecentProjectFileMenuItemViewModel
    {
        string Header { get; }

        ICommand? Command { get; }

        object? CommandParameter { get; }

        // The full path of the project file, as it is, or null for the separator and for the entry that clears the list.
        string? FullPath { get; }
    }
}

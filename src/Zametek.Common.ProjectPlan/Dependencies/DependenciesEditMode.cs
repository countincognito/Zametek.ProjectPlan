namespace Zametek.Common.ProjectPlan
{
    /// <summary>
    /// What an edit of many activities does with the IDs that it gives: it adds them to the list of each activity, it removes
    /// them from the list, or it replaces the list with them.
    /// </summary>
    [Serializable]
    public enum DependenciesEditMode
    {
        Add,
        Remove,
        Replace,
    }
}

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// Counts the ends of the runs of a command, from its IsExecuting.
    /// </summary>
    internal sealed class RunEnds
        : IObserver<bool>
    {
        public bool IsExecuting { get; private set; }

        public int Count { get; private set; }

        public void OnNext(bool value)
        {
            if (IsExecuting && !value)
            {
                Count++;
            }
            IsExecuting = value;
        }

        public void OnError(Exception error)
        {
        }

        public void OnCompleted()
        {
        }
    }
}

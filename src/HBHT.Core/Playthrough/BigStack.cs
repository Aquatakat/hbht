namespace HBHT.Core.Playthrough;

/// <summary>Work side by side on threads with big stacks, which the relaxation's and the planner's depth needs.</summary>
public static class BigStack
{
    /// <summary>Each thread's stack.</summary>
    public const int StackSize = 64 * 1024 * 1024;

    /// <summary>
    /// Does <paramref name="work"/> for each item on up to <paramref name="threads"/> threads (at least one), each taking the next item
    /// left. What any item throws is thrown once all are done, together.
    /// </summary>
    public static void ForEach<T>(IReadOnlyList<T> items, int threads, Action<T> work)
    {
        var errors = new List<Exception>();
        var next = -1;
        void Work()
        {
            int i;
            while ((i = Interlocked.Increment(ref next)) < items.Count)
            {
                try
                {
                    work(items[i]);
                }
                catch (Exception e)
                {
                    lock (errors)
                        errors.Add(e);
                }
            }
        }
        var workers = Enumerable.Range(0, Math.Max(1, Math.Min(threads, items.Count))).Select(_ => new Thread(Work, StackSize)).ToList();
        workers.ForEach(t => t.Start());
        workers.ForEach(t => t.Join());
        if (errors.Count > 0)
            throw new AggregateException(errors);
    }
}

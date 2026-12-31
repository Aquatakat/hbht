namespace HBHT.TestSupport;

/// <summary>What some code allocates, for what's to allocate nothing.</summary>
public static class Allocations
{
    private const int Goes = 10;

    /// <summary>
    /// How many bytes the least of several goes allocates on this thread. A thread is handed some 8 KB at a time to allocate from, and where another thread's collection comes in the middle of a go, what was left of that is
    /// counted as if it had been used, so one go in a crowded run may count up to 8 KB that no one allocated. What the code itself allocates is in every go.
    /// </summary>
    public static long Of(Action go)
    {
        var least = long.MaxValue;
        for (var i = 0; i < Goes && least != 0; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            go();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return least;
    }
}

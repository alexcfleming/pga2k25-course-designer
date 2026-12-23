namespace Pga2K25.GreensBook;

/// <summary>
/// Works on several pages at once and hands them back in order. At most <c>atOnce</c> pages are started and not yet
/// taken, so a book of large plates never holds more than that many in memory.
/// </summary>
public static class PagePool
{
    /// <summary>How many pages to work on together: one per processor core, up to 8, and never more than the memory has room for.</summary>
    /// <param name="megabytesPerPage">What one page needs while it is being drawn.</param>
    public static int AtOnce(int megabytesPerPage) => AtOnce(megabytesPerPage, Environment.ProcessorCount, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);

    /// <summary>Half the computer's memory is left for everything else (the game, often).</summary>
    public static int AtOnce(int megabytesPerPage, int cores, long memoryBytes) =>
        (int)Math.Clamp(Math.Min(cores, memoryBytes / 2 / (Math.Max(1, megabytesPerPage) * 1048576L)), 1, 8);

    /// <summary>
    /// Runs <paramref name="work"/> on each item, up to <paramref name="atOnce"/> together, and yields the results in the
    /// items' own order. The first failure is thrown once the pages already started have stopped; results nobody took are disposed.
    /// </summary>
    public static IEnumerable<TResult> InOrder<T, TResult>(IReadOnlyList<T> items, int atOnce, Func<T, TResult> work)
    {
        var running = new Queue<Task<TResult>>();
        int next = 0;
        try
        {
            while (next < items.Count || running.Count > 0)
            {
                while (next < items.Count && running.Count < Math.Max(1, atOnce))
                {
                    var item = items[next++];
                    running.Enqueue(Task.Run(() => work(item)));
                }
                var first = running.Peek();
                var result = first.GetAwaiter().GetResult();
                running.Dequeue();
                yield return result;
            }
        }
        finally
        {
            foreach (var left in running)
            {
                try { (left.GetAwaiter().GetResult() as IDisposable)?.Dispose(); }
                catch (Exception) { /* the first failure is the one reported */ }
            }
        }
    }
}

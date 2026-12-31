using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>Joins many shapes into one, whichever way round each was drawn.</summary>
public static class PathUnion
{
    /// <summary>
    /// One shape from hundreds or thousands of small pieces, such as the crowns round a big wood. Joined one at a time,
    /// each step works through the whole outline so far and a wood of 6,000 crowns takes many minutes; joined in pairs, then
    /// pairs of pairs, it takes seconds.
    /// </summary>
    public static SKPath OfMany(IReadOnlyList<SKPath> paths)
    {
        return paths.Count == 0 ? new SKPath() : Join(0, paths.Count);

        SKPath Join(int from, int to)
        {
            if (to - from == 1) return new SKPath(paths[from]);
            int middle = (from + to) / 2;
            var first = Join(from, middle);
            using var second = Join(middle, to);
            if (first.Op(second, SKPathOp.Union) is { } both) { first.Dispose(); return both; }
            // The two halves would not join (rare): add the second half piece by piece and leave out only what still won't.
            for (int i = middle; i < to; i++)
                if (first.Op(paths[i], SKPathOp.Union) is { } next) { first.Dispose(); first = next; }
            return first;
        }
    }
}

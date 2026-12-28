namespace Pga2K25.TerrainMap;

/// <summary>
/// Sheets are usually scanned as a stack, in hole order. Where most of a file's matched pages run that way, a page with no
/// hole, or one that took a hole out of turn on a close call, goes to the hole its place gives, if that is free and matched
/// it nearly as well as any.
/// </summary>
internal static class PageOrder
{
    /// <summary>The least a page must match the hole its place gives, and how far that may be behind its best.</summary>
    const double AtLeast = HoleSketches.PaleMatch, Within = HoleSketches.OrderWithin;
    /// <summary>The pages that must run in hole order for it to count: how many, and what share of those matched.</summary>
    const int Fewest = 3;
    const double Most = 0.8;

    /// <param name="scores">How well each page matches each hole.</param>
    /// <param name="holes">The hole each page has, by index; -1 for none.</param>
    /// <param name="places">Each page's number in the scan.</param>
    /// <param name="taken">Holes that pages of another scan have.</param>
    public static (int Hole, bool ByOrder)[] Place(double[][] scores, int[] holes, int[] places, IReadOnlySet<int>? taken = null)
    {
        var placed = holes.Select(h => (Hole: h, ByOrder: false)).ToArray();
        var known = Enumerable.Range(0, holes.Length).Where(p => holes[p] >= 0).ToList();
        var steps = known.GroupBy(p => holes[p] - places[p]).OrderByDescending(g => g.Count()).FirstOrDefault();
        if (steps is null || steps.Count() < Fewest || steps.Count() < Most * known.Count) return placed;

        var inTurn = steps.Select(p => holes[p]).ToHashSet();
        bool Fits(int page, out int hole)
        {
            hole = places[page] + steps.Key;
            return hole >= 0 && hole < scores[page].Length && !inTurn.Contains(hole) && taken?.Contains(hole) != true
                && scores[page][hole] >= AtLeast && scores[page][hole] >= scores[page].Max() - Within;
        }
        // Those out of turn first: that frees the holes they took.
        foreach (int page in known.Where(p => holes[p] - places[p] != steps.Key))
            if (Fits(page, out int hole)) { placed[page] = (hole, true); inTurn.Add(hole); }
        for (int page = 0; page < holes.Length; page++)
            if (placed[page].Hole < 0 && Fits(page, out int hole) && !placed.Any(q => q.Hole == hole)) placed[page] = (hole, true);
        return placed;
    }
}

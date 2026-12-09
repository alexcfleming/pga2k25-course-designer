using System.Globalization;

namespace Pga2K25.HoleSim;

/// <summary>
/// The Strategy tab's one-sentence verdict (5.3, 01 §6.3), written from the numbers by a template per flag and type: the
/// line letters, the cost gap and the blow-up ratio. Never free text. Shared by the tab and the CLI so both say the same.
/// The note gathers any disagreement between a line's aim-sweep price and its full play-out.
/// </summary>
public static class StrategyVerdicts
{
    /// <summary>The one-sentence verdict, from the numbers: which line, by how much, and at what risk.</summary>
    public static (string Verdict, string Note) For(StrategyCell cell, LineGrade g, IReadOnlyList<LinePlayout> played)
    {
        static string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        if (g.Lines.Count == 0) return ("No line could be graded from here.", "");
        var a = g.Lines[0];
        var safest = played.Count > 1 ? played.MinBy(x => x.BlowUp) : null;
        string note = string.Join(" ", played.Where(x => x.Note is not null).Select(x => x.Note));
        switch (StrategyCell.FlagOf(g))
        {
            case StrategyFlag.Forgiving:
                return ($"Forgiving: every play tried is within {F(LineBands.Good)} strokes of line {a.Letter}, so the shot asks no question.", note);
            case StrategyFlag.SingleLine:
                return ($"Line {a.Letter} is the only line: every other play costs {F(g.NextBestCost ?? 0)} strokes or more.", note);
            case StrategyFlag.OneLine:
                return ($"Line {a.Letter} is the one line worth taking, but the next play is only {F(g.NextBestCost ?? 0)} behind: not a single ideal line.", note);
        }
        var b = g.Lines[1];
        string gap = F(b.Cost - a.Cost);
        // Heroic: the riskiest line against the steadiest, whichever is cheaper on average.
        var risky = played.Count > 1 ? played.MaxBy(x => x.BlowUp) : null;
        if (cell.TeeType.Has(ShotType.Heroic) && risky is not null && safest is not null && risky.Letter != safest.Letter && safest.BlowUp > 0)
        {
            double d = safest.Expected - risky.Expected;
            string pays = d > 0 ? $"{F(d)} strokes cheaper on average" : $"{F(-d)} strokes dearer on average";
            return ($"Line {risky.Letter} is the heroic play: {pays} than line {safest.Letter}, with {risky.BlowUp / safest.BlowUp:0.0}× its share of doubles or worse.", note);
        }
        if (cell.TeeType.Has(ShotType.LayUp))
            return ($"Line {a.Letter} ({a.Club}) is best by {gap}; laying back with line {b.Letter} ({b.Club}) is a real alternative.", note);
        if (cell.TeeType.Has(ShotType.Detour))
            return ($"Lines {a.Letter} and {b.Letter} go different ways round the same hazard, {gap} strokes apart.", note);
        return ($"{g.Lines.Count} lines worth taking: line {a.Letter} is best, line {b.Letter} {gap} behind.", note);
    }
}

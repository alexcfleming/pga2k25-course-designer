using SkiaSharp;

namespace Pga2K25.YardageBook;

public enum PocketPageKind { Cover, Map, Green, Scorecard, Key, Notes, Back }

/// <summary>One page of the pocket book; <paramref name="Hole"/> is the hole's place in the book (from 0) on its map and green pages, else -1.</summary>
public sealed record PocketPage(PocketPageKind Kind, int Hole = -1);

/// <summary>A shot to the green: yards, the green's height against the ball in feet, and what the two play like.</summary>
public sealed record PocketShot(string From, int Yards, double Feet)
{
    public int PlaysLike => (int)Math.Round(Yards + Feet * PocketBook.YardsPerFootOfRise, MidpointRounding.AwayFromZero);

    public string Climb => (int)Math.Round(Feet) switch { 0 => "level", > 0 and var up => $"{up} ft up", var down => $"{-down} ft down" };
}

/// <summary>
/// The pocket yardage book's plan: a 4.25 × 6.87 in booklet, folded and stapled from Letter paper. The left-hand page is
/// the hole's map and the right-hand page its green, plays-like yards, profile and scoring boxes.
/// </summary>
public static class PocketBook
{
    public const float PageWidth = 425, PageHeight = 687, Margin = 26;   // 1/100 in
    public static readonly SKRect MapRect = new(Margin, 62, PageWidth - Margin, PageHeight - 46);
    public static double MapAspect => MapRect.Width / MapRect.Height;

    /// <summary>The course cards' rule (ShotVariety): 1 yd for every 3 ft of climb or fall.</summary>
    public const double YardsPerFootOfRise = 1 / 3.0;

    /// <summary>The map shows more ground past the green than the tall page does, where the page is short.</summary>
    public static YardageOptions MapOptions(YardageOptions o) => o with { MetresBeyondGreen = 48 };

    /// <summary>
    /// Cover, a spread per hole, scorecard and key, back cover, with notes pages before the back cover to reach a
    /// multiple of four: each printed sheet folds into four pages.
    /// </summary>
    public static IReadOnlyList<PocketPage> Pages(int holes)
    {
        var pages = new List<PocketPage> { new(PocketPageKind.Cover) };
        for (int i = 0; i < holes; i++) { pages.Add(new(PocketPageKind.Map, i)); pages.Add(new(PocketPageKind.Green, i)); }
        pages.Add(new(PocketPageKind.Scorecard));
        pages.Add(new(PocketPageKind.Key));
        while (pages.Count % 4 != 3) pages.Add(new(PocketPageKind.Notes));
        pages.Add(new(PocketPageKind.Back));
        return pages;
    }

    /// <summary>The page numbers side by side on each side of paper, front then back of each sheet, the outermost sheet first.</summary>
    public static IReadOnlyList<(int Left, int Right)> PrintSides(int pages)
    {
        var sides = new List<(int, int)>();
        for (int i = 0; i < pages / 4; i++)
        {
            sides.Add((pages - 2 * i, 1 + 2 * i));
            sides.Add((2 + 2 * i, pages - 1 - 2 * i));
        }
        return sides;
    }

    /// <summary>A par 3 from each tee; a longer hole from 200, 150 and 100 yds out along its line of play. Empty without heights.</summary>
    public static IReadOnlyList<PocketShot> Shots(HoleAnalysis a)
    {
        if (a.Hole.Par == 3) return a.TeeSets.Select(t => new PocketShot(t.Name, t.Yards, -t.ElevationFt)).ToList();
        var profile = HoleProfile.Of(a);
        if (profile.Count < 2) return [];
        var green = profile[^1];
        return new[] { 200, 150, 100 }.Where(y => y < green.Yards)
            .Select(y => new PocketShot("from", y, green.Feet - profile.MinBy(p => Math.Abs(p.Yards - (green.Yards - y)))!.Feet)).ToList();
    }
}

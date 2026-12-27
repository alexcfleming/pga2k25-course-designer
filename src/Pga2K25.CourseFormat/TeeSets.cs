namespace Pga2K25.CourseFormat;

/// <summary>What a course's tee sets are called, shortest to longest: one rule for the course card and the 3D view.</summary>
public static class TeeSets
{
    public static int Count(CourseModel course) => course.Holes.Count == 0 ? 0 : Math.Max(1, course.Holes.Max(h => h.Tees.Count));

    /// <summary>
    /// The first list with a name for every set wins: <paramref name="names"/> in order, then the tee colours the game
    /// saved when each set has its own, then "Tee 1" … "Back".
    /// </summary>
    public static IReadOnlyList<string> Names(CourseModel course, params IReadOnlyList<string>?[] names)
    {
        int sets = Count(course);
        if (names.FirstOrDefault(n => n is { Count: > 0 } && n.Count == sets) is { } given) return given;
        var colours = ColourNames(course);
        if (colours.Count == sets && colours.All(c => c is not null) && colours.Distinct().Count() == sets) return colours!;
        return Enumerable.Range(1, sets).Select(i => i == sets ? "Back" : $"Tee {i}").ToList();
    }

    /// <summary>
    /// Each set's own name, shortest to longest: the one typed for it, else the tee colour the game saved when every set has
    /// its own; null where neither is known, so each product can fall back to its own wording ("Tee 2", "T2", "Yards").
    /// </summary>
    public static IReadOnlyList<string?> Known(CourseModel course, IReadOnlyList<string>? typed)
    {
        int sets = Math.Max(1, Count(course));
        var colours = ColourNames(course);
        bool use = colours.Count == sets && colours.All(c => c is not null) && colours.Distinct().Count() == sets;
        return Enumerable.Range(0, sets).Select(i => typed?.ElementAtOrDefault(i) is { Length: > 0 } n ? n : use ? colours[i] : null).ToList();
    }

    /// <summary><see cref="Known"/>, with "Tee 1", "Tee 2"… where no name is known.</summary>
    public static IReadOnlyList<string> Labels(CourseModel course, IReadOnlyList<string>? typed) =>
        Known(course, typed).Select((n, i) => n ?? $"Tee {i + 1}").ToList();

    /// <summary>The colour the game saved for each set, by name; null where it isn't known.</summary>
    public static IReadOnlyList<string?> ColourNames(CourseModel course) =>
        (course.Stored?.TeeColours ?? []).Select(StoredScorecard.TeeColourName).ToList();
}

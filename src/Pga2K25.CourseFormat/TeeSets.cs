namespace Pga2K25.CourseFormat;

/// <summary>What a course's tee sets are called, shortest to longest: one rule for the course card and the 3D view.</summary>
public static class TeeSets
{
    public static int Count(CourseModel course) => course.Holes.Count == 0 ? 0 : Math.Max(1, course.Holes.Max(h => h.Tees.Count));

    /// <summary>
    /// The first list with a name for every set wins: <paramref name="names"/> in order, then the tee colours the game
    /// saved (Red, Green, White, Blue on Cassimbo) when each set has its own, then "Tee 1" … "Back".
    /// </summary>
    public static IReadOnlyList<string> Names(CourseModel course, params IReadOnlyList<string>?[] names)
    {
        int sets = Count(course);
        if (names.FirstOrDefault(n => n is { Count: > 0 } && n.Count == sets) is { } given) return given;
        var colours = ColourNames(course);
        if (colours.Count == sets && colours.All(c => c is not null) && colours.Distinct().Count() == sets) return colours!;
        return Enumerable.Range(1, sets).Select(i => i == sets ? "Back" : $"Tee {i}").ToList();
    }

    /// <summary>The colour the game saved for each set, by name; null where it isn't known.</summary>
    public static IReadOnlyList<string?> ColourNames(CourseModel course) =>
        (course.Stored?.TeeColours ?? []).Select(StoredScorecard.TeeColourName).ToList();
}

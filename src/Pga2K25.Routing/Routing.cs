using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pga2K25.Routing;

/// <summary>A hole not played in a routing: "spare" (an extra hole) or "rested" (one of the usual 18), as display labels only.</summary>
public sealed record OutOfPlay(int Id, string Kind);

/// <summary>An order of play over the pool: <see cref="Order"/> holds pool ids slot by slot; the rest are out of play.</summary>
public sealed record CourseRouting
{
    public required string Name { get; init; }
    public string Tag { get; init; } = "";
    public required List<int> Order { get; init; }
    public List<OutOfPlay> OutOfPlay { get; init; } = [];
    public string Notes { get; init; } = "";

    /// <summary>Groups start on both the 1st and the 10th: slots 10–12 are also played early and 7–9 also late (the sun checks).</summary>
    public bool TwoTeeStart { get; init; }

    /// <summary>The fixed routing every course has: holes 1–18 in file order, anything beyond spare. It can't be deleted.</summary>
    public const string CourseOrderName = "Course order";
    [JsonIgnore] public bool IsCourseOrder => Name == CourseOrderName;

    public static CourseRouting CourseOrder(HolePool pool)
    {
        var order = pool.Holes.Take(pool.Plays).Select(h => h.Id).ToList();
        return new CourseRouting
        {
            Name = CourseOrderName, Tag = "Default", Order = order,
            OutOfPlay = pool.Holes.Where(h => !order.Contains(h.Id)).Select(h => new OutOfPlay(h.Id, "spare")).ToList(),
        };
    }

    /// <summary>
    /// This routing with its out-of-play list made up from the pool: a hole beyond the course's first 18 is "spare",
    /// one of them "rested". Kinds already set are kept.
    /// </summary>
    public CourseRouting WithOutOfPlay(HolePool pool)
    {
        var usual = pool.Holes.Take(pool.Plays).Select(h => h.Id).ToHashSet();
        var known = OutOfPlay.ToDictionary(o => o.Id, o => o.Kind);
        return this with
        {
            OutOfPlay = pool.Holes.Where(h => !Order.Contains(h.Id))
                .Select(h => new OutOfPlay(h.Id, known.TryGetValue(h.Id, out var k) ? k : usual.Contains(h.Id) ? "rested" : "spare")).ToList(),
        };
    }

    /// <summary>Why this routing can't be saved, or null: it must play the pool's count of distinct holes, all in the pool.</summary>
    public string? Problem(HolePool pool)
    {
        if (string.IsNullOrWhiteSpace(Name)) return "A routing needs a name.";
        if (Order.Count != pool.Plays) return $"A routing plays {pool.Plays} holes; this one has {Order.Count}.";
        if (Order.Distinct().Count() != Order.Count) return "A hole appears twice in the order.";
        var missing = Order.Where(id => !pool.Contains(id)).ToList();
        if (missing.Count > 0) return $"Hole {string.Join(", ", missing)} isn't in the course any more.";
        var expected = pool.Holes.Select(h => h.Id).Except(Order).OrderBy(i => i);
        if (!expected.SequenceEqual(OutOfPlay.Select(o => o.Id).OrderBy(i => i))) return "The out-of-play list doesn't match the pool.";
        return null;
    }
}

/// <summary>The saved routings of one course (<c>&lt;course&gt;.routings.json</c>), and the course file they were made against.</summary>
public sealed record RoutingFile
{
    [JsonPropertyName("v")] public int Version { get; init; } = 1;
    public string Course { get; init; } = "";
    public string CourseFileHash { get; init; } = "";
    public List<CourseRouting> Routings { get; init; } = [];
}

/// <summary>
/// Saves routings in Studio's own folder (%AppData%\CourseDesignerStudio\routings by default), never beside or inside
/// the course: the course file is never written, and the per-course product folders are left alone.
/// </summary>
public static class RoutingStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "routings");

    public static string PathFor(string courseName, string? folder = null) =>
        Path.Combine(folder ?? DefaultFolder, string.Concat(courseName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim() + ".routings.json");

    /// <summary>"sha256:…" of the course file's bytes.</summary>
    public static string Hash(string coursePath) => "sha256:" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(coursePath))).ToLowerInvariant();

    /// <summary>
    /// The course's saved routings with the course-order routing first (always present). <paramref name="stale"/> says
    /// the course file has changed since they were saved; every metric is recomputed from the file anyway.
    /// </summary>
    public static RoutingFile Load(string courseName, string coursePath, HolePool pool, out bool stale, string? folder = null)
    {
        string path = PathFor(courseName, folder);
        RoutingFile file;
        try { file = File.Exists(path) ? JsonSerializer.Deserialize<RoutingFile>(File.ReadAllText(path), Json) ?? new() : new(); }
        catch (JsonException) { file = new(); }
        string hash = Hash(coursePath);
        stale = file.Routings.Count > 0 && file.CourseFileHash.Length > 0 && file.CourseFileHash != hash;
        var routings = file.Routings.Where(r => !r.IsCourseOrder).ToList();
        routings.Insert(0, CourseRouting.CourseOrder(pool));
        return file with { Course = courseName, CourseFileHash = file.CourseFileHash.Length > 0 ? file.CourseFileHash : hash, Routings = routings };
    }

    /// <summary>Saves the routings (not the fixed course order), stamped with the course file's hash. Throws on an invalid routing.</summary>
    public static void Save(RoutingFile file, string coursePath, HolePool pool, string? folder = null)
    {
        foreach (var r in file.Routings.Where(r => !r.IsCourseOrder))
            if (r.Problem(pool) is { } p) throw new InvalidOperationException($"\"{r.Name}\": {p}");
        var saved = file with { CourseFileHash = Hash(coursePath), Routings = file.Routings.Where(r => !r.IsCourseOrder).ToList() };
        string path = PathFor(file.Course, folder);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(saved, Json));
        File.Move(tmp, path, overwrite: true);
    }
}

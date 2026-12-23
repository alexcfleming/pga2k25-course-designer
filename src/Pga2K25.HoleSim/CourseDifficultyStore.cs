using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pga2K25.HoleSim;

/// <summary>
/// Course difficulty results kept in AppData, so the Club Map's handicap column and the Course Difficulty Estimate
/// play a save once between them. A result is only used again for the same course file contents, the same number of
/// play-outs and the same build of the app: any change to the simulator or the ground replay plays the course afresh.
/// </summary>
public static class CourseDifficultyStore
{
    /// <summary>Results kept, newest first; older ones are deleted when a new one is saved.</summary>
    public const int Keep = 40;
    const string Prefix = "difficulty-";

    static readonly JsonSerializerOptions Json = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    sealed record Saved(string CourseName, List<SavedHole> Holes, int Samples, string BaselineId, double Seconds, List<SkippedHole> Skipped);

    sealed record SavedHole(int Hole, int Par, int Yards, string TeeName, List<HoleSummary> Power, List<HoleSummary> Normal, double SteepGreen);

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");

    /// <summary>The result file for this save. Every library the play-out reads its hole from counts as part of the app build.</summary>
    public static string PathFor(FileStamp stamp, int samples, string? folder = null)
    {
        var parts = new[] { typeof(CourseDifficulty), typeof(Maps.CourseLayers), typeof(GreensBook.TerrainReplay), typeof(CourseFormat.CourseFile) }
            .Select(t => t.Assembly.ManifestModule.ModuleVersionId.ToString("N"));
        string key = $"{stamp.Sha256}|{samples}|{string.Join('|', parts)}";
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24].ToLowerInvariant();
        return Path.Combine(folder ?? DefaultFolder, $"{Prefix}{hash}.json");
    }

    /// <summary>The saved result for this save, or null when it hasn't been played (or its file can't be read).</summary>
    public static CourseDifficultyResult? Load(FileStamp stamp, int samples, string? folder = null)
    {
        try
        {
            string path = PathFor(stamp, samples, folder);
            if (!File.Exists(path) || JsonSerializer.Deserialize<Saved>(File.ReadAllText(path), Json) is not { Holes: not null } s) return null;
            var holes = s.Holes.Select(h => new HoleDifficulty(h.Hole, h.Par, h.Yards, h.TeeName, h.Power, h.Normal, h.SteepGreen)).ToList();
            return new CourseDifficultyResult(s.CourseName, holes, s.Samples, s.BaselineId, stamp.ModifiedUtc, s.Seconds) { Skipped = s.Skipped ?? [] };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { return null; }
    }

    /// <summary>Keeps a result. The play-outs' own scores are left out: they are large and only the simulator's experiments use them.</summary>
    public static void Save(FileStamp stamp, CourseDifficultyResult r, string? folder = null)
    {
        try
        {
            string path = PathFor(stamp, r.Samples, folder), dir = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(dir);
            static List<HoleSummary> Trim(IReadOnlyList<HoleSummary> all) => all.Select(s => s with { Scores = [] }).ToList();
            var saved = new Saved(r.CourseName, r.Holes.Select(h => new SavedHole(h.Hole, h.Par, h.Yards, h.TeeName, Trim(h.Power), Trim(h.Normal), h.SteepGreen)).ToList(),
                r.Samples, r.BaselineId, r.Seconds, r.Skipped.ToList());
            string temp = path + ".new";
            File.WriteAllText(temp, JsonSerializer.Serialize(saved, Json));
            File.Move(temp, path, overwrite: true);
            foreach (var old in new DirectoryInfo(dir).GetFiles(Prefix + "*.json").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Keep)) old.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* not kept: the next build plays the course again */ }
    }
}

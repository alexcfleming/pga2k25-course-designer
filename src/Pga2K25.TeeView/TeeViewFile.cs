using System.Text.Json;
using System.Text.Json.Serialization;
using Pga2K25.CourseFormat;

namespace Pga2K25.TeeView;

/// <summary>A pin position (1 to 4) or a key fairway position (A to D) placed by hand on one hole, in world metres.</summary>
public sealed record TeeMark(int Hole, string Name, double X, double Z)
{
    [JsonIgnore] public Vec2 At => new(X, Z);
    [JsonIgnore] public bool IsPin => Pins.Contains(Name);

    public static readonly IReadOnlyList<string> Pins = ["1", "2", "3", "4"];
    /// <summary>Key fairway positions: A is usually the best line and B the next best.</summary>
    public static readonly IReadOnlyList<string> Letters = ["A", "B", "C", "D"];
}

/// <summary>
/// A course's settings for the view from the tee, with the marks placed on its holes. Saved as TeeView.json in the
/// course's output folder, beside its notes; the course file is never touched.
/// </summary>
public sealed record TeeViewFile
{
    public const string FileName = "TeeView.json";
    /// <summary>How high the game's tee camera sits over the ground, in feet. An estimate, not measured.</summary>
    public const double DefaultCameraFeet = 6;
    /// <summary>How far the game's tee camera stands behind the marker, in feet. An estimate, not measured.</summary>
    public const double DefaultBackFeet = 10;
    /// <summary>How tall trees drawn on a sketch stand, in feet: a drawing doesn't say, so this is assumed.</summary>
    public const double DefaultTreeFeet = 25;

    public double CameraFeet { get; init; } = DefaultCameraFeet;
    public double BackFeet { get; init; } = DefaultBackFeet;
    public double TreeFeet { get; init; } = DefaultTreeFeet;
    public List<TeeMark> Marks { get; init; } = [];

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string PathIn(string outputDir) => Path.Combine(outputDir, FileName);

    /// <summary>The saved file, or the defaults with no marks when there is none or it can't be read.</summary>
    public static TeeViewFile Load(string outputDir)
    {
        string path = PathIn(outputDir);
        if (!File.Exists(path)) return new TeeViewFile();
        try
        {
            var f = JsonSerializer.Deserialize<TeeViewFile>(File.ReadAllText(path), Json) ?? new TeeViewFile();
            return f with
            {
                CameraFeet = Math.Clamp(f.CameraFeet, 1, 40), BackFeet = Math.Clamp(f.BackFeet, 0, 60), TreeFeet = Math.Clamp(f.TreeFeet, 1, 120),
                Marks = f.Marks ?? [],
            };
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return new TeeViewFile(); }
    }

    public void Save(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        File.WriteAllText(PathIn(outputDir), JsonSerializer.Serialize(this, Json));
    }

    public IReadOnlyList<TeeMark> On(int hole) => Marks.Where(m => m.Hole == hole).OrderBy(m => m.Name, StringComparer.Ordinal).ToList();

    /// <summary>This file with a mark put down, in place of the hole's earlier one of that name.</summary>
    public TeeViewFile Place(TeeMark mark) => this with { Marks = [.. Marks.Where(m => m.Hole != mark.Hole || m.Name != mark.Name), mark] };

    public TeeViewFile Remove(int hole, string name) => this with { Marks = [.. Marks.Where(m => m.Hole != hole || m.Name != name)] };
}

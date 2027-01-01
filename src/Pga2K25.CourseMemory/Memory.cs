using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pga2K25.CourseFormat;

namespace Pga2K25.CourseMemory;

public static class Verdicts { public const string OnPurpose = "on purpose", StillTrying = "still trying", Oops = "oops"; }

/// <summary>A change as the answers file keeps it: enough to know it again in another pair of saves and to ask about it again.</summary>
public sealed record Mark
{
    public int Hole { get; init; }
    public ChangeKind Kind { get; init; }
    public Zone Zone { get; init; }
    public double X { get; init; }
    public double Z { get; init; }
    public double? FromX { get; init; }
    public double? FromZ { get; init; }
    public double Was { get; init; }
    public double Now { get; init; }
    public string Line { get; init; } = "";

    public static Mark Of(Change c) => new() { Hole = c.Hole, Kind = c.Kind, Zone = c.Zone, X = c.At.X, Z = c.At.Z, FromX = c.From?.X, FromZ = c.From?.Z, Was = c.Was, Now = c.Now, Line = c.Line };
    public Change ToChange() => new(Hole, Kind, Zone, new(X, Z), Line) { From = FromX is { } x && FromZ is { } z ? new Vec2(x, z) : null, Was = Was, Now = Now };

    const double NearMetres = 4.6;   // 5 yds

    /// <summary>The same change: same kind, same place, and it ended up the same size.</summary>
    public bool Is(Change c) => Hole == c.Hole && Kind == c.Kind && Vec2.Distance(new(X, Z), c.At) <= NearMetres && Math.Abs(Now - c.Now) <= 0.1 * Math.Max(Math.Abs(Now), Math.Abs(c.Now));

    /// <summary>A later change to the same thing: it starts where this one ended.</summary>
    public bool LeadsTo(Change c) => Hole == c.Hole && Change.FeatureOf(Kind) == c.Feature && !Is(c)
        && (c.Feature is "fairway" or "ground" ? Zone == c.Zone : Vec2.Distance(new(X, Z), c.From ?? c.At) <= NearMetres);
}

/// <summary>A save, by its file name and fingerprint, so a reason can be put beside the right map later.</summary>
public sealed record Save { public string File { get; init; } = ""; public string Hash { get; init; } = ""; }

public sealed record Answer
{
    public string Id { get; init; } = "";
    public Mark Lead { get; init; } = new();
    /// <summary>Other changes shown under the same question, so answered with it.</summary>
    public List<Mark> Also { get; init; } = [];
    public string Question { get; init; } = "";
    /// <summary>One of <see cref="Verdicts"/>.</summary>
    public string Verdict { get; init; } = "";
    public List<string> Reasons { get; init; } = [];
    public string Words { get; init; } = "";
    public string AnsweredOn { get; init; } = "";
    public Save Older { get; init; } = new();
    public Save Newer { get; init; } = new();
    /// <summary>The <see cref="Id"/> of the earlier answer this one carries on from.</summary>
    public string Follows { get; init; } = "";

    public bool Covers(Change c) => Lead.Is(c) || Also.Any(m => m.Is(c));
}

/// <summary>What the designer has said so far. Kept in a JSON file of its own, never in a course file.</summary>
public sealed class Memory
{
    public string Course { get; init; } = "";
    public string CourseId { get; init; } = "";
    /// <summary>Every answer given, oldest first. A later answer about the same change stands.</summary>
    public List<Answer> Answers { get; init; } = [];

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.Default, Converters = { new JsonStringEnumConverter() },
    };

    public static Memory Read(string path) => !File.Exists(path) ? new() : JsonSerializer.Deserialize<Memory>(File.ReadAllText(path), Json) ?? new();

    public void Write(string path)
    {
        Output.Check(path);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }

    public Answer? Latest(Change c) => Answers.LastOrDefault(a => a.Covers(c));
    /// <summary>The last answer about the same thing before it changed again.</summary>
    public Answer? Earlier(Change c) => Answers.LastOrDefault(a => a.Lead.LeadsTo(c) || a.Also.Any(m => m.LeadsTo(c)));

    /// <summary>"Still trying" answers nothing later has settled.</summary>
    public IReadOnlyList<Answer> Open => Standing(Verdicts.StillTrying);
    /// <summary>"Oops" answers: things to put right in the designer.</summary>
    public IReadOnlyList<Answer> FixList => Standing(Verdicts.Oops);

    List<Answer> Standing(string verdict) => Answers.Where((a, i) => a.Verdict == verdict && !Answers.Skip(i + 1).Any(b => b.Covers(a.Lead.ToChange()) || b.Follows.Length > 0 && b.Follows == a.Id)).ToList();
}

/// <summary>Every file this tool writes goes through here: it reads course files and never writes one.</summary>
static class Output
{
    public static void Check(string path)
    {
        if (Path.GetExtension(path).Equals(".course", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("This tool never writes a .course file.");
    }

    public static string Safe(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' or '"' or '<' or '>' or '|' or '?' or '*' ? '_' : c)).Trim() is { Length: > 0 } n ? n : "Course";
}

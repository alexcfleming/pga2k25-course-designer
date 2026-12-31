using Pga2K25.CourseFormat;
using System.Text.Json;

namespace Pga2K25.Studio.Services;

/// <summary>Where courses are read from and products written to, plus per-course extras. Stored as JSON in AppData.</summary>
public sealed class StudioSettings
{
    static readonly string Documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public string CoursesFolder { get; set; } = Path.Combine(Documents, "My Games", "PGA TOUR 2K25", "Courses");
    public string OutputRoot { get; set; } = Path.Combine(Documents, "PGA 2K25 Greens Books");
    public string Credit { get; set; } = "";

    /// <summary>
    /// Lets the Place card fetch a real place's wind record from the internet, only when its button is pressed.
    /// Off by default: with it off Studio makes no network calls at all.
    /// </summary>
    public bool AllowOnlineWind { get; set; }

    /// <summary>Course files opened most recently first (at most <see cref="MaxRecent"/>).</summary>
    public List<string> Recent { get; set; } = [];
    public const int MaxRecent = 6;

    public void Touch(string coursePath)
    {
        Recent.RemoveAll(p => string.Equals(p, coursePath, StringComparison.OrdinalIgnoreCase));
        Recent.Insert(0, coursePath);
        if (Recent.Count > MaxRecent) Recent.RemoveRange(MaxRecent, Recent.Count - MaxRecent);
    }

    /// <summary>The workspace menu folded to its icon rail (the terrain map gets the width).</summary>
    public bool MenuCollapsed { get; set; }

    /// <summary>Course files added by hand from outside the courses folder (e.g. a published course's saved copy).</summary>
    public List<string> ExtraCourses { get; set; } = [];

    /// <summary>Course files set beside the open course on the Course variety page, the same ones for every course (7.9.1).</summary>
    public List<string> VarietyCourses { get; set; } = [];

    /// <summary>
    /// Courses hidden from the library by Archive. Nothing on disk changes: the course file stays in its folder and
    /// its products stay where they are. Kept by the course's id (from the file), so a course renamed or moved in the
    /// designer stays archived; a copy saved as a new file has its own id and shows as usual.
    /// </summary>
    public List<ArchivedCourse> Archived { get; set; } = [];

    /// <summary>The archive entry for a course, or null when it isn't archived: by id, or by path for a file with no id.</summary>
    public ArchivedCourse? ArchiveOf(CourseEntry entry) =>
        Archived.FirstOrDefault(a => entry.Id.Length > 0 ? a.Id == entry.Id : string.Equals(a.Path, entry.Path, StringComparison.OrdinalIgnoreCase));

    public bool IsArchived(CourseEntry entry) => ArchiveOf(entry) is not null;

    /// <summary>Hides <paramref name="entry"/> from the library (and the Recent list); returns the entry made.</summary>
    public ArchivedCourse Archive(CourseEntry entry, DateTime? when = null)
    {
        Restore(entry);
        var a = new ArchivedCourse { Id = entry.Id, Path = entry.Path, Name = entry.Name, Archived = when ?? DateTime.Now };
        Archived.Add(a);
        return a;
    }

    /// <summary>Puts <paramref name="entry"/> back in the library.</summary>
    public void Restore(CourseEntry entry) =>
        Archived.RemoveAll(a => entry.Id.Length > 0 ? a.Id == entry.Id : string.Equals(a.Path, entry.Path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Per course file: course-card settings and terrain map options.</summary>
    public Dictionary<string, CourseExtras> Courses { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The designer's own mark for a course, without making it an entry (the library asks for every course).</summary>
    public string StageOf(string coursePath, string id) =>
        Courses.TryGetValue(coursePath, out var x) && (x.Id == id || x.Id.Length == 0 || id.Length == 0) ? x.Stage : "";

    /// <summary>
    /// The course's saved choices, made on first use. With the course's <paramref name="id"/> (from the file) they follow a
    /// course file that has been moved or renamed on disk, and a different course saved at an old path starts afresh.
    /// </summary>
    public CourseExtras ExtrasFor(string coursePath, string id = "")
    {
        if (Courses.TryGetValue(coursePath, out var here))
        {
            if (id.Length == 0 || here.Id == id) return here;
            if (here.Id.Length == 0) { here.Id = id; return here; }   // saved before 7.0
            Courses.Remove(coursePath);
            Courses["id:" + here.Id] = here;   // another course's: kept for when that course turns up again
        }
        if (id.Length > 0 && Courses.FirstOrDefault(c => c.Value.Id == id && !File.Exists(c.Key)) is { Value: { } moved } was)
        {
            Courses.Remove(was.Key);
            return Courses[coursePath] = moved;
        }
        return Courses[coursePath] = new CourseExtras { Id = id };
    }

    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static StudioSettings Load() => Load(FilePath);

    /// <summary>The settings, or the backup's when the file is damaged or missing, or the defaults when neither can be read.</summary>
    public static StudioSettings Load(string path)
    {
        foreach (var file in new[] { path, KeptFile.BackupOf(path) })
        {
            try
            {
                if (File.Exists(file) && JsonSerializer.Deserialize<StudioSettings>(File.ReadAllText(file), Json) is { } s)
                {
                    // JSON brings the dictionary back case-sensitive; Windows paths aren't.
                    var courses = new Dictionary<string, CourseExtras>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (key, extras) in s.Courses) courses[key] = extras;
                    s.Courses = courses;
                    s._readable = file == path;
                    return s;
                }
            }
            catch (Exception) { /* damaged: try the backup, then the defaults */ }
        }
        return new StudioSettings { _readable = false };
    }

    /// <summary>False when the settings file couldn't be read, so the next save doesn't copy it over the good backup.</summary>
    bool _readable = true;

    public void Save() => Save(FilePath);

    public void Save(string path)
    {
        KeptFile.Swap(path, JsonSerializer.Serialize(this, Json), () => { if (_readable) File.Copy(path, KeptFile.BackupOf(path), overwrite: true); });
        _readable = true;
    }
}

public sealed class CourseExtras
{
    /// <summary>The course's id from its file, so its choices follow the file when it moves; blank until it is next opened (7.0).</summary>
    public string Id { get; set; } = "";

    /// <summary>How far along the designer says the course is (<see cref="CourseStage"/>); blank while it is in progress (7.0).</summary>
    public string Stage { get; set; } = "";

    public string? CardConfig { get; set; }
    public TerrainSettings Terrain { get; set; } = new();

    /// <summary>
    /// The scorecard maps' bunker merge distance (m). 10 suits bunkers painted as scattered dabs (Cassimbo's sand);
    /// courses built from tight pot complexes read better at 4 (Sangoma).
    /// </summary>
    public double BunkerMergeMetres { get; set; } = DefaultBunkerMerge;

    /// <summary>
    /// The hole illustration styles to build, by name (<see cref="Pga2K25.HoleIllustrations.IllustrationLook"/>), ticked
    /// like the scorecard maps' styles: null or empty builds none. Names the app no longer knows are ignored.
    /// </summary>
    public List<string>? IllustrationLooks { get; set; }

    /// <summary>The tee set the course book's notes are written out for, as an index (shortest first); null is the back tee (6.1.0).</summary>
    public int? CourseBookTee { get; set; }

    /// <summary>The greens book adds the 3D green: side-by-side study pages, the 3D sheet and the interactive viewer.</summary>
    public bool Green3D { get; set; }

    /// <summary>The yardage book adds a 3D green card to each hole page (4.5).</summary>
    public bool YardageGreen3D { get; set; }

    /// <summary>The yardage book draws distance arcs from the pin, across the hole, in place of full circles from the green centre (5.5).</summary>
    public bool YardagePinArcs { get; set; }

    /// <summary>The yardage book also makes a pocket book: a folded booklet with each hole's map facing its green.</summary>
    public bool YardagePocket { get; set; }

    /// <summary>The 3D green's vertical stretch (1, 3, 5, 8 or 12); null is 5.</summary>
    public double? GreenExaggeration { get; set; }

    /// <summary>"Elevation" or "Slope" colouring for the 3D pages; null is elevation.</summary>
    public string? GreenColour { get; set; }

    /// <summary>"CreamToPlum" for the greens' second set of slope colours; null is green to red. The greens book, its 3D pages and the pocket yardage book share it.</summary>
    public string? GreenSlopeColours { get; set; }

    public Pga2K25.GreensBook.SlopeColours SlopeColours =>
        Enum.TryParse<Pga2K25.GreensBook.SlopeColours>(GreenSlopeColours, ignoreCase: true, out var set) ? set : Pga2K25.GreensBook.SlopeColours.GreenToRed;

    /// <summary>The hole illustration styles "Build" makes for this course, in menu order; empty until one is ticked.</summary>
    public IReadOnlyList<Pga2K25.HoleIllustrations.IllustrationLook> IllustrationLookKinds() =>
        IllustrationLooks is null ? []
        : Enum.GetValues<Pga2K25.HoleIllustrations.IllustrationLook>().Where(k => IllustrationLooks.Contains(k.ToString(), StringComparer.OrdinalIgnoreCase)).ToList();

    /// <summary>Ticks or unticks one hole illustration style; unticking the last leaves none.</summary>
    public void SetIllustrationLook(Pga2K25.HoleIllustrations.IllustrationLook kind, bool on)
    {
        var picked = IllustrationLookKinds().ToList();
        if (on == picked.Contains(kind)) return;
        if (on) picked.Add(kind); else picked.Remove(kind);
        IllustrationLooks = picked.Count == 0 ? null : Enum.GetValues<Pga2K25.HoleIllustrations.IllustrationLook>().Where(picked.Contains).Select(k => k.ToString()).ToList();
    }

    public const double DefaultBunkerMerge = 10;
    public static readonly IReadOnlyList<double> BunkerMergeChoices = [10, 6, 4, 2];

    /// <summary>
    /// The scorecard map styles to build, by name (<see cref="Pga2K25.Maps.MapThemeKind"/>). Null or empty (the
    /// default since 3.6.0) builds none: a course builds only the styles ticked for it. Names the app no longer knows
    /// are ignored.
    /// </summary>
    public List<string>? ScorecardThemes { get; set; }

    /// <summary>The styles "Build" makes for this course, in menu order; empty until one is ticked.</summary>
    public IReadOnlyList<Pga2K25.Maps.MapThemeKind> ScorecardThemeKinds() =>
        ScorecardThemes is null ? []
        : Enum.GetValues<Pga2K25.Maps.MapThemeKind>().Where(k => ScorecardThemes.Contains(k.ToString(), StringComparer.OrdinalIgnoreCase)).ToList();

    /// <summary>Ticks or unticks one style. Unticking the last leaves none, and Build then skips scorecard maps.</summary>
    public void SetScorecardTheme(Pga2K25.Maps.MapThemeKind kind, bool on)
    {
        var picked = ScorecardThemeKinds().ToList();
        if (on == picked.Contains(kind)) return;
        if (on) picked.Add(kind); else picked.Remove(kind);
        ScorecardThemes = picked.Count == 0 ? null : Enum.GetValues<Pga2K25.Maps.MapThemeKind>().Where(picked.Contains).Select(k => k.ToString()).ToList();
    }
}

/// <summary>The stage a designer gives a course on its home page. Studio's own note: nothing is written to the course file.</summary>
public static class CourseStage
{
    public const string Finished = "finished", Published = "published";
    public static readonly IReadOnlyList<string> Labels = ["In progress", "Finished", "Published"];
    public static string Label(string stage) => stage switch { Finished => Labels[1], Published => Labels[2], _ => Labels[0] };
    public static string FromLabel(string label) => label == Labels[1] ? Finished : label == Labels[2] ? Published : "";
}

/// <summary>A course hidden from the library: its id and the file and name it had when archived, and when.</summary>
public sealed class ArchivedCourse
{
    public string Id { get; set; } = "";
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime Archived { get; set; }
}

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pga2K25.CourseFormat;

/// <summary>What a plant looks like where it is drawn standing up: two trees and three bushes.</summary>
public enum PlantLook { Broadleaf = 0, Conifer = 1, Spiky = 2, Rounded = 3, Twiggy = 4 }

/// <summary>
/// How one item from the game's plant list is drawn: a tree or a bush, its shape and how tall it stands at size 1. It
/// holds for every course, or for one course when <see cref="CourseId"/> or <see cref="CourseName"/> is set.
/// </summary>
/// <param name="Item">The item's own name, the last part of its asset path ("Maple_Red_904").</param>
/// <param name="HeightFt">Height at size 1, in feet.</param>
/// <param name="Measured">The height was checked in the game; otherwise it is an estimate.</param>
public sealed record PlantMark(string Item, PlantLook Look, double HeightFt, bool Measured = false)
{
    public string? CourseId { get; init; }
    /// <summary>For a course known only by name: any course whose name begins with this.</summary>
    public string? CourseName { get; init; }

    [JsonIgnore] public bool ForOneCourse => CourseId is { Length: > 0 } || CourseName is { Length: > 0 };

    public bool Covers(string item, string courseName, string courseId) =>
        string.Equals(Item, item, StringComparison.OrdinalIgnoreCase)
        && (!ForOneCourse || (CourseId is { Length: > 0 } id ? id == courseId : courseName.StartsWith(CourseName!, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>
/// The plant list: which of the game's plants are really bushes, whatever folder they are filed in, and how tall each
/// stands. The app ships a short list; the designer's own marks lie over it. The strongest mark for a plant is the
/// designer's for that course, then the shipped one for that course, then the designer's for every course, then the
/// shipped one. A plant without a mark is what its folder says. Nothing here touches a course file.
/// </summary>
public sealed class PlantBook
{
    /// <summary>A bush under this height (ft) is called small.</summary>
    public const double SmallBushFt = 4;

    /// <summary>The shipped marks. Every height is an estimate until it is checked in the game.</summary>
    static readonly IReadOnlyList<PlantMark> ShippedMarks =
    [
        // Filed with the trees; in the game a low green shrub.
        new("Maple_Red_904", PlantLook.Rounded, 6),
        // For now, at the designer's word, until it is looked at in the game. A tree everywhere else.
        new("Oak_White_904", PlantLook.Rounded, 6) { CourseName = "Pilolcura" },
    ];

    /// <summary>The list as the app ships it.</summary>
    public static PlantBook Shipped { get; } = new([]);

    /// <summary>The designer's own marks.</summary>
    public IReadOnlyList<PlantMark> Own { get; }

    readonly ConcurrentDictionary<(string Path, string Name, string Id), PlantSpecies?> _known = new();

    public PlantBook(IReadOnlyList<PlantMark> own) => Own = own;

    /// <summary>"Assets/…/Prefabs/Maple_Red_904" → "Maple_Red_904".</summary>
    public static string ItemOf(string assetPath) => assetPath[(assetPath.LastIndexOf('/') + 1)..];

    /// <summary>The mark that counts for an item on a course, or null when it is what its folder says.</summary>
    public PlantMark? MarkFor(string item, string courseName = "", string courseId = "")
    {
        PlantMark? Pick(IReadOnlyList<PlantMark> marks, bool one) => marks.LastOrDefault(m => m.ForOneCourse == one && m.Covers(item, courseName, courseId));
        return Pick(Own, true) ?? Pick(ShippedMarks, true) ?? Pick(Own, false) ?? Pick(ShippedMarks, false);
    }

    /// <summary>The plant an asset path names on a course, with its mark applied; null for anything that isn't vegetation.</summary>
    public PlantSpecies? Of(string assetPath, string courseName = "", string courseId = "") => _known.GetOrAdd((assetPath, courseName, courseId), k =>
    {
        if (PlantSpecies.Of(k.Path) is not { } s) return null;
        if (s.Kind is not (PlantKind.Tree or PlantKind.Bush) || MarkFor(ItemOf(k.Path), k.Name, k.Id) is not { } m) return s;
        return s with { Kind = KindOf(m.Look), Form = m.Look == PlantLook.Conifer ? TreeForm.Conifer : TreeForm.Broadleaf, Look = m.Look, HeightFt = m.HeightFt };
    });

    public static PlantKind KindOf(PlantLook look) => look is PlantLook.Broadleaf or PlantLook.Conifer ? PlantKind.Tree : PlantKind.Bush;

    /// <summary>The book with <paramref name="mark"/> in place of any earlier mark of the designer's for the same item and the same course or courses.</summary>
    public PlantBook With(PlantMark mark) => new([.. Own.Where(m => !Same(m, mark)), mark]);

    /// <summary>The designer's own mark that counts for an item on a course: the course's, or else the one for every course.</summary>
    public PlantMark? OwnFor(string item, string courseName, string courseId) =>
        Own.LastOrDefault(m => m.ForOneCourse && m.Covers(item, courseName, courseId)) ?? Own.LastOrDefault(m => !m.ForOneCourse && m.Covers(item, courseName, courseId));

    public PlantBook Without(PlantMark mark) => new(Own.Where(m => !Same(m, mark)).ToList());

    static bool Same(PlantMark a, PlantMark b) =>
        string.Equals(a.Item, b.Item, StringComparison.OrdinalIgnoreCase) && (a.CourseId ?? "") == (b.CourseId ?? "")
        && string.Equals(a.CourseName ?? "", b.CourseName ?? "", StringComparison.OrdinalIgnoreCase);

    // ───────────────────────────── the designer's file ─────────────────────────────

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Where the designer's marks live, so they survive app updates. Settable so tests can point it elsewhere.</summary>
    public static string UserPath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "plants.json");

    static (string Path, DateTime Written, PlantBook Book)? _read;

    /// <summary>The list as it stands: the shipped marks with the designer's over them. Read again only when the file has changed.</summary>
    public static PlantBook Current
    {
        get
        {
            string path = UserPath;
            if (!File.Exists(path)) return Shipped;
            var written = File.GetLastWriteTimeUtc(path);
            if (_read is { } r && r.Path == path && r.Written == written) return r.Book;
            if (KeptFile.ReadIfFree(path, t => JsonSerializer.Deserialize<List<PlantMark>>(t, Json)) is not { } marks) return Shipped;
            var book = new PlantBook(marks.Where(m => m.Item is { Length: > 0 } && Enum.IsDefined(m.Look) && m.HeightFt is > 0 and < 1000).ToList());
            _read = (path, written, book);
            return book;
        }
    }

    /// <summary>Keeps the designer's marks; with none left the file goes.</summary>
    public void Save()
    {
        _read = null;
        if (Own.Count == 0) { if (File.Exists(UserPath)) File.Delete(UserPath); return; }
        KeptFile.Write(UserPath, JsonSerializer.Serialize(Own, Json));
    }
}

using Pga2K25.CourseCard;
using Pga2K25.Estimate;
using Pga2K25.GreensBook;
using Pga2K25.HoleIllustrations;
using Pga2K25.Maps;
using Pga2K25.TerrainMap;
using Pga2K25.YardageBook;

namespace Pga2K25.Studio.Services;

/// <summary>
/// One printable product: the file that shows it exists, the page images and PDFs it writes (patterns with
/// "{0}" for the course's file stem; "folder/*.png" lists a folder), and how to build it with the CLI's options.
/// </summary>
public sealed record ProductDefinition(string Name, string FileSuffix, Func<BuildContext, string?> Build)
{
    public IReadOnlyList<string> Pages { get; init; } = [];
    public IReadOnlyList<string> Pdfs { get; init; } = [];

    /// <summary>A second PDF with a button of its own in the viewer, laid out to print and fold, and the button's words; null for most.</summary>
    public (string File, string Label)? PrintPdf { get; init; }

    /// <summary>Files it writes besides pages and PDFs, such as the turning 3D page.</summary>
    public IReadOnlyList<string> Others { get; init; } = [];

    /// <summary>Why the product can't be built with this course's choices (no style ticked), or null when it can.</summary>
    public Func<CourseExtras, string?>? CantBuild { get; init; }

    /// <summary>False for a product too slow for "Build all products": it is built from its own page.</summary>
    public bool InBuildAll { get; init; } = true;

    /// <summary>
    /// For a product that comes in several styles, each style's name, matching <see cref="Pages"/> and <see cref="Pdfs"/>
    /// entry for entry; empty for a product with one look. The viewer shows these as a gallery, one card per style.
    /// </summary>
    public IReadOnlyList<string> StyleNames { get; init; } = [];

    /// <summary>
    /// Styles that are one drawing in several versions (Modern: plain, with the land, at night). They share a tile in the
    /// gallery, in the place of the first; each keeps its own name in <see cref="StyleNames"/>, tick and files.
    /// </summary>
    public IReadOnlyList<MergedStyle> Merged { get; init; } = [];

    /// <summary>The gallery's tiles in menu order: each style, with the versions of a merged one together.</summary>
    public IReadOnlyList<MergedStyle> StyleTiles => StyleNames
        .Select(n => Merged.FirstOrDefault(m => m.Versions.Any(v => v.Style == n)) ?? new MergedStyle(n, [new(n, "")]))
        .DistinctBy(m => m.Name).ToList();

    /// <summary>What a style is called on screen: "Modern, night" for a version of a merged one, else its own name.</summary>
    public string TitleOf(string style) =>
        Merged.FirstOrDefault(m => m.Versions.Any(v => v.Style == style)) is { } m ? $"{m.Name}, {m.Versions.First(v => v.Style == style).Label.ToLowerInvariant()}" : style;

    /// <summary>
    /// For a product that is a text document rather than pages (the course book): what its open button calls it. Its
    /// file is the first of <see cref="Pdfs"/>, and the viewer shows its text. Null for a product with pages.
    /// </summary>
    public string? DocumentLabel { get; init; }
}

/// <summary>One tile of the style gallery: its name and its versions, one for most styles.</summary>
public sealed record MergedStyle(string Name, IReadOnlyList<StyleVersion> Versions);

/// <summary>A version of a merged style: the style it builds (<see cref="ProductDefinition.StyleNames"/>) and its button's words.</summary>
public sealed record StyleVersion(string Style, string Label);

public sealed record BuildContext(string CoursePath, string OutputDir, StudioSettings Settings, CourseExtras Extras, IProgress<string> Log)
{
    /// <summary>Set when the build is cancelled. Products stop at their next log line; the long ones watch this as well.</summary>
    public CancellationToken Cancel { get; init; }

    /// <summary>For a product with styles: build only these of the ticked ones. Null builds every ticked style.</summary>
    public IReadOnlyCollection<string>? Styles { get; init; }
    public bool Wants(string style) => Styles is null || Styles.Contains(style);
}

/// <summary>
/// Whether a product's files are there, whether the course file has been saved since they were built, and whether its
/// last build stopped part way (<see cref="Unfinished"/>: its pages may be from two builds).
/// </summary>
public enum ProductState { NotBuilt, Built, OlderThanSave, Unfinished }

/// <summary>A page image of a built product.</summary>
public sealed record ProductPage(string Title, string Path);

/// <summary>One built style of a product with several: its pages, its own PDF (null if missing) and when it was last built.</summary>
public sealed record ProductStyle(string Name, IReadOnlyList<ProductPage> Pages, string? Pdf, DateTime Built);

public static class Products
{
    /// <summary>The build log's line when a course has no scorecard map style ticked.</summary>
    public const string NoScorecardStyles = "No style is ticked. Tick the styles you want on the Artwork page, then build.";

    /// <summary>The build log's line when a course has no hole illustration style ticked.</summary>
    public const string NoIllustrationStyles = "No style is ticked. Tick the styles you want on the Artwork page, then build.";

    /// <summary>The Course Difficulty Estimate's product name.</summary>
    public const string DifficultyProduct = "Course difficulty";

    public const string CourseBookProduct = "Course book";

    /// <summary>Pairs of holes that feel alike.</summary>
    public const string VarietyProduct = "Course variety";

    /// <summary>The courses to set beside this one on its Course variety page: those picked that are still on disk, never the course itself.</summary>
    public static IReadOnlyList<string> VarietyOthers(StudioSettings settings, string coursePath) =>
        settings.VarietyCourses.Where(p => !string.Equals(p, coursePath, StringComparison.OrdinalIgnoreCase) && File.Exists(p)).Take(CourseVarietyBuilder.MostOthers).ToList();

    /// <summary>The build log's line for products "Build all" leaves out.</summary>
    public const string LeftOutOfBuildAll = "{0} takes a minute or more, so Build all leaves it out. Build it from its own page.";

    /// <summary>The hole illustration looks by name, in the order of <see cref="IllustrationLook"/>.</summary>
    public static readonly IReadOnlyList<string> IllustrationNames = ["Watercolour", "Coore & Crenshaw", "Fried Egg", "Charcoal", "Engraved", "Raynor", "Field Guide", "Oblique", "Trent Jones", "Stone Eagle", "Shackelford", "Hazards Book"];

    /// <summary>The scorecard map styles by name, in menu order.</summary>
    public static readonly IReadOnlyList<string> ScorecardNames = Enum.GetValues<MapThemeKind>().Select(k => MapTheme.For(k).Name).ToList();

    /// <summary>Every product, in menu and "Build all" order (Alex's order, 4 Nov 2026).</summary>
    public static readonly IReadOnlyList<ProductDefinition> All =
    [
        new("Terrain map", " - Terrain Map.png", c =>
            TerrainMapBuilder.Build(c.CoursePath, c.OutputDir, c.Extras.Terrain.ToOptions(c.Settings.Credit) with { Pdf = true }, c.Log).PngPath)
        {
            Pages = ["{0} - Terrain Map.png"], Pdfs = ["{0} - Terrain Map.pdf"],
        },
        new("Hole sheets", " - Hole Sheets.pdf", c =>
            // Area (for the shared 0 ft), shading, surfaces, hilltops and water carry over. Each sheet picks its own
            // finer contour interval, window and resolution. The notes column prints the hole design notes from Readiness.
            HoleSheetBuilder.Build(c.CoursePath, c.OutputDir,
                new HoleSheetOptions
                {
                    Map = c.Extras.Terrain.ToSheetOptions(c.Settings.Credit),
                    DesignNotes = Pga2K25.Readiness.SheetNotes.Load(c.OutputDir, c.CoursePath),
                }, null, c.Log).PdfPath)
        {
            Pages = ["{0} - Hole Sheets/*.png"], Pdfs = ["{0} - Hole Sheets.pdf"],
        },
        new("Course cards", " - Course Data Card.png", c =>
        {
            var config = c.Extras.CardConfig is { } cfg && File.Exists(cfg) ? CourseCardConfig.Load(cfg) : new CourseCardConfig();
            // force: an in-progress course still gets its cards, each marked DRAFT with the first validation error.
            return CourseCardBuilder.Build(c.CoursePath, c.OutputDir, config, c.Log, force: true).Files
                .FirstOrDefault(f => f.EndsWith("Course Data Card.png", StringComparison.OrdinalIgnoreCase));
        })
        {
            Pages = ["{0} - Course Data Card.png", "{0} - Course Details Card.png", "{0} - Green Size Card.png", "{0} - Wind Card.png", "{0} - Shot Variety Card.png", "{0} - Hole Data Card.png", "{0} - Compass Rose.png"],
            Pdfs = ["{0} - Course Cards.pdf", "{0} - Course Data Card.pdf", "{0} - Course Details Card.pdf", "{0} - Green Size Card.pdf", "{0} - Wind Card.pdf", "{0} - Shot Variety Card.pdf", "{0} - Hole Data Card.pdf", "{0} - Compass Rose.pdf"],
        },
        // Every hole and pin played by the hole design simulator for both players: a minute or more, so not in Build all.
        new(DifficultyProduct, " - Course Difficulty.png", c =>
        {
            var config = c.Extras.CardConfig is { } cfg && File.Exists(cfg) ? CourseCardConfig.Load(cfg) : new CourseCardConfig();
            return CourseDifficultyBuilder.Build(c.CoursePath, c.OutputDir, config, c.Log, c.Cancel).Files
                .FirstOrDefault(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
        })
        {
            Pages = ["{0} - Course Difficulty.png"], Pdfs = ["{0} - Course Difficulty.pdf"], InBuildAll = false,
        },
        new(VarietyProduct, " - Course Variety.png", c =>
            CourseVarietyBuilder.Build(c.CoursePath, c.OutputDir, VarietyOthers(c.Settings, c.CoursePath), c.Log, c.Cancel).Files.FirstOrDefault(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
        {
            Pages = ["{0} - Course Variety.png"], Pdfs = ["{0} - Course Variety.pdf"],
        },
        // With "3D green" ticked: side-by-side study pages, the 3D sheet and the interactive viewer page.
        new("Greens book", " - Greens Book.png", c =>
        {
            var options = new GreensBookOptions
            {
                Credit = c.Settings.Credit, Show3D = c.Extras.Green3D,
                Exaggeration = c.Extras.GreenExaggeration is double e && Green3DOptions.Stops.Contains(e) ? e : 5,
                ColourMode = string.Equals(c.Extras.GreenColour, "Slope", StringComparison.OrdinalIgnoreCase) ? GreenColourMode.Slope : null,
                SlopeColours = c.Extras.SlopeColours,
            };
            string? sheet = GreensBookBuilder.Build(c.CoursePath, c.OutputDir, options,
                new GreensBookOutputs { GreenStudies = true, Pdf = true, Sheet3DPng = c.Extras.Green3D }, log: c.Log).SheetPath;
            if (c.Extras.Green3D) Pga2K25.View3D.Greens3DViewerBuilder.Build(c.CoursePath, c.OutputDir, options, log: c.Log);
            return sheet;
        })
        {
            Pages = ["{0} - Greens Book.png", "{0} - Greens Book 3D.png", "{0} - Green Studies/*.png"], Pdfs = ["{0} - Greens Book.pdf"], Others = ["{0} - Greens 3D.html"],
        },
        new("Yardage book", " - Yardage Book.pdf", c =>
        {
            // Width stations follow the course's design tee shot (Publish readiness limits, 300–350 yds by default).
            var tee = Pga2K25.Readiness.ReadinessStore.Load(Pga2K25.Readiness.ReadinessStore.PathFor(c.OutputDir)).Limits;
            var options = new YardageOptions
            {
                Credit = c.Settings.Credit, WidthStationsYards = YardageOptions.StationsFor(tee.DesignDriveMinYards, tee.DesignDriveMaxYards),
                Green3D = c.Extras.YardageGreen3D, PinArcs = c.Extras.YardagePinArcs, SlopeColours = c.Extras.SlopeColours,
            };
            return YardageBookBuilder.Build(c.CoursePath, c.OutputDir, options, new YardageBookOutputs { Pdf = true, Pngs = true, Pocket = c.Extras.YardagePocket }, log: c.Log).PdfPath;
        })
        {
            Pages = ["{0} - Yardage Book/*.png", "{0} - Pocket Yardage Book/*.png"],
            Pdfs = ["{0} - Yardage Book.pdf", "{0} - Pocket Yardage Book.pdf", "{0} - Pocket Yardage Book (print).pdf"],
            PrintPdf = ("{0} - Pocket Yardage Book (print).pdf", "Open pocket book to print"),
        },
        // One watercolour plate per hole, after the hole plates of Jim Ryan (illustrated by Tyler J. Rae); tee and hole names from Holes.json.
        new("Hole illustrations", " - Hole Illustrations.pdf", c =>
        {
            // Only the styles ticked for this course on the Hole illustrations page; none are ticked to start with.
            var looks = c.Extras.IllustrationLookKinds().Where(l => c.Wants(IllustrationNames[(int)l])).ToList();
            if (looks.Count == 0)
            {
                c.Log.Report(NoIllustrationStyles);
                return null;
            }
            return looks.Select(look => HoleIllustrationBuilder.Build(c.CoursePath, c.OutputDir, new IllustrationOptions { Credit = c.Settings.Credit, Look = look },
                new IllustrationOutputs { Pdf = true, Pngs = true }, log: c.Log).PdfPath).ToList().FirstOrDefault();
        })
        {
            Pages = ["{0} - Hole Illustrations/*.png", "{0} - Hole Illustrations (Coore & Crenshaw)/*.png", "{0} - Hole Illustrations (Fried Egg)/*.png", "{0} - Hole Illustrations (Charcoal)/*.png", "{0} - Hole Illustrations (Engraved)/*.png", "{0} - Hole Illustrations (Raynor)/*.png", "{0} - Hole Illustrations (Field Guide)/*.png", "{0} - Hole Illustrations (Oblique)/*.png", "{0} - Hole Illustrations (Trent Jones)/*.png", "{0} - Hole Illustrations (Stone Eagle)/*.png", "{0} - Hole Illustrations (Shackelford)/*.png", "{0} - Hole Illustrations (Hazards Book)/*.png"],
            Pdfs = ["{0} - Hole Illustrations.pdf", "{0} - Hole Illustrations (Coore & Crenshaw).pdf", "{0} - Hole Illustrations (Fried Egg).pdf", "{0} - Hole Illustrations (Charcoal).pdf", "{0} - Hole Illustrations (Engraved).pdf", "{0} - Hole Illustrations (Raynor).pdf", "{0} - Hole Illustrations (Field Guide).pdf", "{0} - Hole Illustrations (Oblique).pdf", "{0} - Hole Illustrations (Trent Jones).pdf", "{0} - Hole Illustrations (Stone Eagle).pdf", "{0} - Hole Illustrations (Shackelford).pdf", "{0} - Hole Illustrations (Hazards Book).pdf"],
            CantBuild = x => x.IllustrationLookKinds().Count == 0 ? NoIllustrationStyles : null,
            StyleNames = IllustrationNames,
        },
        // A plain-text course book (Markdown) and the hole facts as JSON; notes from Holes.json, written out for the tee
        // picked on the Course book page (the back tee to start with).
        new(CourseBookProduct, " - Course Book.md", c =>
            Pga2K25.CourseCard.CourseBookBuilder.Build(c.CoursePath, c.OutputDir,
                new Pga2K25.CourseCard.CourseBookOptions { Credit = c.Settings.Credit, NotesTee = c.Extras.CourseBookTee }, c.Log).MarkdownPath)
        {
            Pdfs = ["{0} - Course Book.md"], DocumentLabel = "course book",
        },
        // Reads Estimate.json from the course's output folder for per-course choices (zones, overrides).
        new("Construction estimate", " - Estimate.pdf", c => EstimateBuilder.Build(c.CoursePath, c.OutputDir, log: c.Log).PdfPath)
        {
            Pages = ["{0} - Estimate/*.png"], Pdfs = ["{0} - Estimate.pdf"],
        },
        new("Scorecard map", " - Scorecard Map (Vintage).png", c =>
        {
            var options = new ScorecardMapOptions { Credit = c.Settings.Credit, BunkerMergeMetres = c.Extras.BunkerMergeMetres };
            // Only the styles ticked for this course on the Scorecard map page; none are ticked to start with.
            var styles = c.Extras.ScorecardThemeKinds().Where(k => c.Wants(MapTheme.For(k).Name)).ToList();
            if (styles.Count == 0)
            {
                c.Log.Report(NoScorecardStyles);
                return null;
            }
            // The Club Map and FairwayFrame print a hole handicap, ranked by the Course difficulty play-out.
            if (styles.Any(MapTheme.PrintsHandicaps))
                options = options with { StrokeIndex = Pga2K25.HoleSim.CourseDifficulty.TryStrokeIndex(c.CoursePath, c.OutputDir, c.Log, c.Cancel) };
            return ScorecardMapBuilder.Build(c.CoursePath, c.OutputDir, options, styles, pdf: true, log: c.Log)
                .Files.FirstOrDefault();
        })
        {
            // Every style, in menu order, from the style list itself, so a new style is never left off the page.
            Pages = ScorecardFiles(".png"),
            Pdfs = ScorecardFiles(".pdf"),
            CantBuild = x => x.ScorecardThemeKinds().Count == 0 ? NoScorecardStyles : null,
            StyleNames = ScorecardNames,
            Merged =
            [
                new(MapTheme.Vintage.Name, [new(MapTheme.Vintage.Name, "Plain"), new(MapTheme.Illustrated.Name, "With land")]),
                new(MapTheme.Modern.Name, [new(MapTheme.Modern.Name, "Plain"), new(MapTheme.ModernIllustrated.Name, "With land"), new(MapTheme.Night.Name, "Night")]),
            ],
        },
    ];

    /// <summary>"{0} - Scorecard Map (style).png" (or .pdf) for every scorecard map style, in menu order.</summary>
    static List<string> ScorecardFiles(string extension) =>
        Enum.GetValues<MapThemeKind>().Select(k => $"{{0}} - Scorecard Map ({MapTheme.For(k).Name}){extension}").ToList();

    public static string OutputDir(StudioSettings settings, string courseName) =>
        Path.Combine(settings.OutputRoot, CourseLibrary.FileStem(courseName));

    public static string FileFor(ProductDefinition p, StudioSettings settings, string courseName) => FileFor(p, ProductPlace.Named(settings, courseName));

    public static string FileFor(ProductDefinition p, ProductPlace place) => Path.Combine(place.Dir, place.Stem + p.FileSuffix);

    /// <summary>
    /// Built, not built, or built before the course file's last save (<paramref name="courseSaved"/>), going by the
    /// newest of its files on disk, so a product rebuilt in part (one scorecard style) counts from its latest build.
    /// </summary>
    public static ProductState StateOf(ProductDefinition p, StudioSettings settings, string courseName, DateTime courseSaved) =>
        StateOf(p, ProductPlace.Named(settings, courseName), courseSaved);

    public static ProductState StateOf(ProductDefinition p, ProductPlace place, DateTime courseSaved)
    {
        var files = PagesOf(p, place).Select(x => x.Path).Concat(PdfsOf(p, place)).ToList();
        if (BuiltFile(p, place) is { } main) files.Add(main);
        if (files.Count == 0) return ProductState.NotBuilt;
        var newest = files.Max(File.GetLastWriteTime);
        if (BuildRecords.Load(place.Dir).GetValueOrDefault(p.Name) is { } record)
        {
            if (record.Finished is not { } finished) return ProductState.Unfinished;
            // Saved while it was building: its files are newer than the save but were drawn from the one before.
            if (record.Started < courseSaved.ToUniversalTime() && newest.ToUniversalTime() <= finished.AddSeconds(2)) return ProductState.OlderThanSave;
        }
        return newest < courseSaved ? ProductState.OlderThanSave : ProductState.Built;
    }

    /// <summary>
    /// The file that shows the product has been built, or null: its main file, else its first page on disk (a
    /// scorecard map built without the Vintage style still counts as built).
    /// </summary>
    public static string? BuiltFile(ProductDefinition p, StudioSettings settings, string courseName) => BuiltFile(p, ProductPlace.Named(settings, courseName));

    public static string? BuiltFile(ProductDefinition p, ProductPlace place)
    {
        string main = FileFor(p, place);
        return File.Exists(main) ? main : PagesOf(p, place).FirstOrDefault()?.Path;
    }

    /// <summary>The page images the product has written, in reading order; empty when it hasn't been built.</summary>
    public static List<ProductPage> PagesOf(ProductDefinition p, StudioSettings settings, string courseName) => PagesOf(p, ProductPlace.Named(settings, courseName));

    public static List<ProductPage> PagesOf(ProductDefinition p, ProductPlace place) =>
        p.Pages.SelectMany(pattern => PagesFor(pattern, place)).ToList();

    /// <summary>The pages one pattern ("{0} - x.png", or "{0} - folder/*.png" for every page in a folder) finds on disk.</summary>
    static List<ProductPage> PagesFor(string pattern, ProductPlace place)
    {
        string dir = place.Dir, stem = place.Stem;
        var pages = new List<ProductPage>();
        string rel = string.Format(pattern, stem);
        if (rel.EndsWith("/*.png", StringComparison.Ordinal))
        {
            string folder = Path.Combine(dir, rel[..^"/*.png".Length]);
            if (Directory.Exists(folder))
                foreach (var f in Directory.GetFiles(folder, "*.png").Order(StringComparer.OrdinalIgnoreCase))
                    pages.Add(new ProductPage(PageTitle(Path.GetFileNameWithoutExtension(f)), f));
        }
        else if (File.Exists(Path.Combine(dir, rel)))
        {
            string name = Path.GetFileNameWithoutExtension(rel);
            pages.Add(new ProductPage(name.StartsWith(stem + " - ", StringComparison.Ordinal) ? name[(stem.Length + 3)..] : name, Path.Combine(dir, rel)));
        }
        return pages;
    }

    /// <summary>
    /// The built styles of a product with several (<see cref="ProductDefinition.StyleNames"/>), newest build first;
    /// styles with no pages on disk are left out. Empty for a product with one look.
    /// </summary>
    public static List<ProductStyle> StylesOf(ProductDefinition p, ProductPlace place)
    {
        var styles = new List<ProductStyle>();
        for (int i = 0; i < p.StyleNames.Count && i < p.Pages.Count; i++)
        {
            var pages = PagesFor(p.Pages[i], place);
            if (pages.Count == 0) continue;
            string? pdf = i < p.Pdfs.Count ? Path.Combine(place.Dir, string.Format(p.Pdfs[i], place.Stem)) : null;
            if (pdf is not null && !File.Exists(pdf)) pdf = null;
            var built = pages.Select(x => x.Path).Append(pdf).OfType<string>().Max(File.GetLastWriteTime);
            styles.Add(new ProductStyle(p.StyleNames[i], pages, pdf, built));
        }
        return styles.OrderByDescending(s => s.Built).ToList();   // a stable sort: styles built together keep menu order
    }

    /// <summary>
    /// The ticked styles a build has work to do on: those never built, or older than the course's last save. All of them
    /// when the last build stopped part way, since its pages may be from two builds.
    /// </summary>
    public static List<string> StylesToBuild(ProductDefinition p, ProductPlace place, DateTime courseSaved, IEnumerable<string> ticked)
    {
        if (StateOf(p, place, courseSaved) != ProductState.Built) return ticked.ToList();
        var built = StylesOf(p, place).ToDictionary(s => s.Name, s => s.Built);
        return ticked.Where(t => !built.TryGetValue(t, out var when) || when < courseSaved).ToList();
    }

    /// <summary>The PDFs the product has written.</summary>
    public static List<string> PdfsOf(ProductDefinition p, StudioSettings settings, string courseName) => PdfsOf(p, ProductPlace.Named(settings, courseName));

    public static List<string> PdfsOf(ProductDefinition p, ProductPlace place) =>
        p.Pdfs.Select(x => Path.Combine(place.Dir, string.Format(x, place.Stem))).Where(File.Exists).ToList();

    /// <summary>"Hole_07" and "Hole_07 (Charcoal)" read "Hole 7", and "Pocket_08_Hole_7" reads "Pocket hole 7"; other names keep their words.</summary>
    static string PageTitle(string fileStem)
    {
        if (fileStem.StartsWith("Hole_", StringComparison.OrdinalIgnoreCase))
        {
            string digits = new(fileStem[5..].TakeWhile(char.IsDigit).ToArray());
            if (int.TryParse(digits, out int n)) return $"Hole {n}";
        }
        if (fileStem.StartsWith("Pocket_", StringComparison.Ordinal) && fileStem.Length > 10) return "Pocket " + fileStem[10..].Replace('_', ' ').ToLowerInvariant();
        return fileStem.Replace('_', ' ');
    }
}

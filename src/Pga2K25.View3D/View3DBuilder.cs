using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.TerrainMap;

namespace Pga2K25.View3D;

public sealed record View3DResult(string HtmlPath, long Bytes, Scene3D Scene);

/// <summary>
/// Writes "&lt;course&gt; - 3D View.html": one self-contained page (three.js, the ground, its picture and the scene all
/// inside it) that opens in any browser with no network, and in a web view.
/// </summary>
public static class View3DBuilder
{
    public static View3DResult Build(string coursePath, string outputDir, View3DOptions options, IProgress<string>? log = null)
    {
        var course = CourseFile.Load(coursePath).ReadModel(outputDir);
        var scene = Scene3D.Build(course, options);
        var survey = scene.Survey;
        log?.Report($"Ground: {scene.Width:N0} × {scene.Depth:N0} points at {scene.Cell:0.##} m over " +
                    $"{(scene.Width - 1) * scene.Cell:0} × {(scene.Depth - 1) * scene.Cell:0} m; {(scene.High - scene.Low) * TerrainSurvey.FeetPerMetre:0} ft of relief.");
        log?.Report(survey.SeaLevelMetres is { } sea ? $"Sea at {sea:0.##} m; {scene.Water.Count} inland water surface(s)." : $"No sea; {scene.Water.Count} inland water surface(s).");
        log?.Report($"Planting: {scene.Plants.Count:N0} trees and bushes of {scene.Species.Count} kind(s)" +
                    (scene.Plants.Count < scene.PlantsInFile ? $" (of about {scene.PlantsInFile:N0} in the file; thinned, or outside the model or in water)." : "."));

        string name = string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(coursePath) : course.Name;
        string html = Html(scene, name, options, log, GreensJson(course, new GreensBookOptions(), name, log),
            teeNames: CourseHolesFile.Load(outputDir).Tees);

        Directory.CreateDirectory(outputDir);
        string baseName = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        string path = Path.Combine(outputDir, $"{baseName} - 3D View.html");
        File.WriteAllText(path, html, new UTF8Encoding(false));
        long bytes = new FileInfo(path).Length;
        log?.Report($"3D view ({bytes / 1024.0 / 1024:0.0} MB): {path}");
        return new View3DResult(path, bytes, scene);
    }

    /// <summary>
    /// The greens book's 3D greens for the page, each with its place in the world, so the view can show the greens
    /// book's own surface, contours, arrows and pins in place when the camera comes close. A hole whose green can't
    /// be analysed (no green yet) is left out; null when none can.
    /// </summary>
    public static string? GreensJson(CourseModel course, GreensBookOptions options, string name, IProgress<string>? log = null, Func<int, bool>? holes = null)
    {
        // Each green is analysed on its own, so they are worked out side by side; hole order is kept.
        var list = course.Holes.Where(h => holes?.Invoke(h.Number) ?? true).OrderBy(h => h.Number).ToList();
        var found = new GreenAnalysis?[list.Count];
        var missing = new string?[list.Count];
        Parallel.For(0, list.Count, i =>
        {
            try { found[i] = GreenAnalyzer.Analyze(course, list[i], options); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
            {
                missing[i] = $"Hole {list[i].Number}: no greens book green in the 3D view ({ex.Message}).";
            }
        });
        foreach (var note in missing) if (note is not null) log?.Report(note);
        var greens = found.OfType<GreenAnalysis>().ToList();
        if (greens.Count == 0) return null;
        log?.Report($"Greens book greens for close-up: {greens.Count}.");
        return Greens3DViewerBuilder.Json(greens, name, options);
    }

    /// <summary>
    /// The page for a scene already built, as text: Studio writes it where its web view can load it. With
    /// <paramref name="play"/> (a drone playthrough plan, as the hole sim writes it) the page opens as the playthrough.
    /// <paramref name="teeNames"/> are the Holes card's, for the data card; without them the tees go by the game's saved colours.
    /// </summary>
    public static string Html(Scene3D scene, string name, View3DOptions options, IProgress<string>? log = null, string? greens = null, string? play = null,
        IReadOnlyList<string>? teeNames = null)
    {
        var picture = GroundPicture.Build(scene, options);
        log?.Report($"Ground picture: {picture.Width:N0} × {picture.Height:N0} px ({picture.PixelsPerMetre:0.##} px/m), {picture.Jpeg.Length / 1024.0 / 1024:0.0} MB.");
        return Resource("view3d.html")
            .Replace("/*{{LOOK}}*/", Resource("look.js"))
            .Replace("/*{{FINISH}}*/", Resource("finish.js"))
            .Replace("/*{{AIR}}*/", Resource("air.js"))
            .Replace("{{TITLE}}", System.Net.WebUtility.HtmlEncode(name))
            .Replace("{{GREENS}}", greens ?? "null")
            .Replace("{{PLAY}}", (play ?? "null").Replace("</", "<\\/"))
            .Replace("/*{{PLAYTHROUGH}}*/", play is null ? "" : Resource("playthrough.js").Replace("/*{{SOUNDS}}*/", Sounds()))
            .Replace("{{SCENE}}", SceneJson(scene, name, teeNames))
            .Replace("{{HEIGHTS}}", HeightsBase64(scene))
            .Replace("{{PICTURE}}", Convert.ToBase64String(picture.Jpeg))
            .Replace("{{KINDS}}", Convert.ToBase64String(picture.Kinds))
            .Replace("/*{{THREE}}*/", ThreeJs());
    }

    /// <summary>Heights as 16-bit steps between the lowest and highest ground, little-endian, gzipped, base64.</summary>
    static string HeightsBase64(Scene3D scene)
    {
        double range = Math.Max(1e-6, scene.High - scene.Low);
        var raw = new byte[scene.Heights.Length * 2];
        for (int i = 0; i < scene.Heights.Length; i++)
        {
            ushort q = (ushort)Math.Clamp(Math.Round((scene.Heights[i] - scene.Low) / range * 65535), 0, 65535);
            raw[2 * i] = (byte)q; raw[2 * i + 1] = (byte)(q >> 8);
        }
        using var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionLevel.SmallestSize, leaveOpen: true)) gzip.Write(raw);
        return Convert.ToBase64String(packed.GetBuffer(), 0, (int)packed.Length);
    }

    /// <summary>Each tee set's name and marker colour, front to back; no colour where the file saved none, and the page picks one.</summary>
    static IEnumerable<object> TeeSetInfo(CourseModel course, IReadOnlyList<string>? teeNames)
    {
        var colours = TeeSets.ColourNames(course);
        return TeeSets.Names(course, teeNames).Select((name, i) => new { name, colour = i < colours.Count ? MarkerColour(colours[i]) : null });
    }

    static string? MarkerColour(string? name) => name switch
    {
        "Green" => "#3f8f52", "Black" => "#1d1d1d", "Blue" => "#2f62b5", "White" => "#f2f2f2", "Red" => "#c63d32", "Gold" => "#e2b93b", _ => null,
    };

    static string SceneJson(Scene3D scene, string name, IReadOnlyList<string>? teeNames)
    {
        var survey = scene.Survey;
        static double R(double v) => Math.Round(v, 2);
        static double[] P(Vec2 p) => [Math.Round(p.X, 1), Math.Round(p.Z, 1)];
        var data = new
        {
            name,
            grid = new { nx = scene.Width, nz = scene.Depth, cell = scene.Cell, minX = scene.Origin.X, minZ = scene.Origin.Z, lo = scene.Low, hi = scene.High },
            sea = survey.SeaLevelMetres,
            datum = survey.DatumMetres,
            datumIsSea = survey.SeaLevelMetres is not null,
            contourFeet = survey.IntervalFeet,
            indexEvery = survey.IndexEvery,
            timeOfDay = survey.Course.Atmosphere?.TimeOfDay,
            // The game's sun: compass bearing and height (degrees); the page opens lit by it.
            sun = TerrainMap.TerrainInk.SunDirection(survey.Course) is var (bearing, height) ? new[] { R(bearing), R(height) } : null,
            // Its path through the day (noon bearing, noon height), so the time slider moves the sun as the game would.
            sunPath = survey.Course.Atmosphere is { } atm ? new[] { R(atm.SunOrientation), R(atm.SunInclination) } : null,
            teeSets = TeeSetInfo(survey.Course, teeNames),
            holes = survey.Holes.Select(h => new
            {
                n = h.Hole.Number, par = h.Hole.Par, yards = h.Yards,
                route = h.Route.Select(P), tees = h.Hole.Tees.Select(P), pins = h.Hole.Pins.Select(P), green = P(h.GreenSiteCentre),
                teeFeet = R(h.TeeFeet), greenFeet = R(h.GreenFeet),
            }),
            water = scene.Water.Select(w => new { level = R(w.Level), shores = w.Shores.Select(s => s.Select(P)) }),
            species = scene.Species.Select(s => new { name = s.Name, shape = (int)s.Shape }),
            // x, z, scale, species: four numbers a plant.
            plants = scene.Plants.SelectMany(p => new[] { Math.Round(p.At.X, 1), Math.Round(p.At.Z, 1), R(p.Scale), p.Species }),
            // The buried ones: which plant, and how far (m) its foot is under the ground.
            sunk = scene.Plants.Select((p, i) => (p, i)).Where(x => x.p.SunkMetres > 0).SelectMany(x => new[] { x.i, R(x.p.SunkMetres) }),
            plantsInFile = scene.PlantsInFile,
            landmarks = survey.Landmarks.Where(l => !l.Minor).Select(l => new { name = l.Name, at = P(l.Position) }),
        };
        // The default encoder escapes < and >, so the JSON is safe inside a script element.
        return JsonSerializer.Serialize(data);
    }

    /// <summary>
    /// three.js r159 as shipped, licence comment included, less the opening console warning that this classic
    /// (non-module) build is deprecated: the page needs that build, since a module can't be inlined in one file.
    /// </summary>
    internal static string ThreeJs()
    {
        string js = Resource("three.min.js");
        int licence = js.IndexOf("/**", StringComparison.Ordinal);
        // The warning is the first operand of a comma expression; "0," keeps what follows an expression.
        if (js.StartsWith("console.warn(", StringComparison.Ordinal) && licence > 0) js = "0," + js[licence..];
        return js.Replace("</script", "<\\/script");
    }

    /// <summary>
    /// The playthrough's four recorded sounds as data addresses, so the page stays one offline file. Cut from Freesound
    /// recordings (see docs/3d-view.md): driver, iron and putt CC0; the cup CC BY 4.0, credited to AGFX on the page.
    /// </summary>
    public static string Sounds()
    {
        var list = new[] { "driver", "iron", "putt", "cup" }.Select(n =>
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"sounds.{n}.wav")
                ?? throw new InvalidOperationException($"Missing embedded sound {n}.");
            using var bytes = new MemoryStream(); stream.CopyTo(bytes);
            return $"{n}: 'data:audio/wav;base64,{Convert.ToBase64String(bytes.ToArray())}'";
        });
        return "const SOUNDS = { " + string.Join(", ", list) + " };";
    }

    internal static string Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded resource {name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

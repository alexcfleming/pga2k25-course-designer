using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// One scorecard map style laid out for a course and ready to draw: its page, how its picture and its PDF are drawn,
/// and the line the build log says about it. Every style is one entry in <see cref="For"/>; the builder writes the
/// files the same way for all of them. A style with its own renderer adds a case; one that is a <see cref="MapTheme"/>
/// for the shared <see cref="ScorecardMapRenderer"/> needs nothing here.
/// </summary>
sealed class ScorecardSheet : IDisposable
{
    /// <summary>Holds the fonts and pictures the drawing uses; disposed with the sheet.</summary>
    public required IDisposable Renderer { get; init; }

    /// <summary>The page in hundredths of an inch.</summary>
    public required SKSize Page { get; init; }

    /// <summary>PNG pixels per hundredth of an inch: 3 is 300 dpi.</summary>
    public required float Scale { get; init; }

    public required Action<SKCanvas> Draw { get; init; }

    /// <summary>How the PDF is drawn where it differs from the PNG (no paper grain, art as a JPEG); null draws it the same.</summary>
    public Action<SKCanvas>? DrawPdf { get; init; }

    /// <summary>What follows the course's name in the PDF's title.</summary>
    public required string PdfTitle { get; init; }

    /// <summary>Resolution for the parts of the PDF that can't be vectors; 0 leaves it to the PDF writer.</summary>
    public int PdfRasterDpi { get; init; }

    /// <summary>The build log's line, without the file it was written to.</summary>
    public required string Summary { get; init; }

    /// <summary>How the shared renderer turned the course and the page; null for a style that lays out its own.</summary>
    public (double RotationDegrees, bool Landscape)? Plan { get; init; }

    public void Dispose() => Renderer.Dispose();

    public static ScorecardSheet For(CourseModel course, CourseLayers layers, ScorecardMapOptions options, float scale) => options.Theme switch
    {
        MapThemeKind.CoursePortrait => Portrait(new(course, layers, options), course, scale),
        MapThemeKind.Gallery => Gallery(new(course, layers, options), scale),
        MapThemeKind.Record => Record(new(course, layers, options), scale),
        MapThemeKind.FieldGuide => FieldGuide(new(course, layers, options), scale),
        MapThemeKind.ArtisanPlan => ArtisanPlan(new(course, layers, options), scale),
        MapThemeKind.StrantzStyle => StrantzStyle(new(course, layers, options), scale),
        MapThemeKind.LayeredWood => LayeredWood(new(course, layers, options), scale),
        MapThemeKind.SitePlan => SitePlan(new(course, layers, options), scale),
        MapThemeKind.CooreCrenshaw => CooreCrenshaw(new(course, layers, options), scale),
        MapThemeKind.SanIsidro => SanIsidro(new(course, layers, options), scale),
        MapThemeKind.HomeCoursePrints => HomeCoursePrints(new(course, layers, options), scale),
        MapThemeKind.HollandPrint => HollandPrint(new(course, layers, options), scale),
        MapThemeKind.Aerial => Aerial(new(course, layers, options), scale),
        MapThemeKind.CompassPlaque => CompassPlaque(new(course, layers, options), scale),
        MapThemeKind.FairwayFrame => FairwayFrame(new(course, layers, options), scale),
        MapThemeKind.HodgeMap => HodgeMap(new(course, layers, options), scale),
        MapThemeKind.OcmStyle => OcmStyle(new(course, layers, options), scale),
        MapThemeKind.HurdzanStyle => HurdzanStyle(new(course, layers, options), scale),
        MapThemeKind.Print1974 => Print1974(new(course, layers, options), scale),
        MapThemeKind.ClubMap => ClubMap(new(course, layers, options), scale),
        _ => Shared(new(options), course, layers, options.Theme, scale),
    };

    /// <summary>Every style drawn by the shared renderer: 11 × 8.5 in, either way up.</summary>
    static ScorecardSheet Shared(ScorecardMapRenderer r, CourseModel course, CourseLayers layers, MapThemeKind theme, float scale)
    {
        var (page, landscape, rotation) = r.Plan(layers);
        return new()
        {
            Renderer = r, Page = page, Scale = scale, PdfTitle = "Scorecard Map", Plan = (rotation, landscape),
            Draw = c => r.Draw(c, course.Name, course, layers),
            Summary = $"{theme}: {(landscape ? "landscape" : "portrait")}, rotated {rotation:0}°",
        };
    }

    /// <summary>12 × 16 in, north up; the PDF is a picture of the art with vector type.</summary>
    static ScorecardSheet Portrait(CoursePortraitRenderer r, CourseModel course, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Course Portrait",
        DrawPdf = c => r.Draw(c, scale, jpegArt: true),
        Draw = c => r.Draw(c, scale),
        Summary = $"CoursePortrait: {(r.Landscape ? "landscape" : "portrait")}, north up, parcel {r.Parcel.Count} corners, " +
                  $"{(r.Land is null ? "no coast" : $"coast from {CoursePortraitRenderer.Foam(course).Count} foam objects")}",
    };

    /// <summary>16 × 20 in, or 20 × 16 when the course is much wider than tall. The PDF is vectors throughout, without the paper grain.</summary>
    static ScorecardSheet Gallery(GalleryRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Gallery Print",
        DrawPdf = c => r.Draw(c, texture: false),
        Draw = c => r.Draw(c),
        Summary = $"Gallery: {(r.Landscape ? "landscape" : "portrait")}, rotated {r.Rotation:0}°, {r.Islands.Count} island rings",
    };

    /// <summary>16 × 12 in landscape; the PDF is drawn without the paper grade.</summary>
    static ScorecardSheet Record(CourseRecordRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Course Record", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, grade: false),
        Draw = c => r.Draw(c),
        Summary = $"Record: rotated {r.Projection.RotationDegrees:0}°, parcel {r.Parcel.Count} corners",
    };

    /// <summary>18 × 24 in portrait, with a vector PDF.</summary>
    static ScorecardSheet FieldGuide(FieldGuideRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Field Guide", PdfRasterDpi = 300,
        Draw = c => r.Draw(c),
        Summary = $"Field Guide: rotated {r.Projection.RotationDegrees:0}°",
    };

    /// <summary>40 × 24 in landscape, at up to 200 dpi.</summary>
    static ScorecardSheet ArtisanPlan(ArtisanPlanRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = Math.Min(scale, 2f), PdfTitle = "Artisan Plan", PdfRasterDpi = 200,
        Draw = c => r.Draw(c),
        Summary = $"Artisan Plan: turned {r.View.RotationDegrees:0}°, viewed from {r.View.ElevationDegrees:0}° up, " +
                  $"{r.ScrubMasses.Count} scrub clumps",
    };

    /// <summary>14 × 11 in landscape; the PDF is a vector plan over a picture of the leather.</summary>
    static ScorecardSheet StrantzStyle(StrantzPlanRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Strantz Style", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, leatherAsImage: true),
        Draw = c => r.Draw(c),
        Summary = $"Strantz Style: rotated {r.Projection.RotationDegrees:0}°",
    };

    /// <summary>14 × 11 in landscape; the PDF is vector lettering over a picture of the wood.</summary>
    static ScorecardSheet LayeredWood(LayeredWoodRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Layered Wood", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, woodAsImage: true),
        Draw = c => r.Draw(c),
        Summary = $"Layered Wood: rotated {r.Projection.RotationDegrees:0}°, {r.CrownCount} tree crowns",
    };

    /// <summary>14 × 11 in landscape; the PDF is vector lines and lettering over a picture of the painting.</summary>
    static ScorecardSheet SitePlan(SitePlanRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "RGD Style 3", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, paintingAsImage: true),
        Draw = c => r.Draw(c),
        Summary = $"RGD Style 3: rotated {r.Projection.RotationDegrees:0}°, contours every {r.ContourMetres:0.#} m, {r.TreeCount} trees",
    };

    /// <summary>17 × 11 in landscape; the PDF is vectors, without the paper's fine grain.</summary>
    static ScorecardSheet CooreCrenshaw(CooreCrenshawRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Coore & Crenshaw", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, grain: false),
        Draw = c => r.Draw(c),
        Summary = $"Coore & Crenshaw: turned {r.View.RotationDegrees:0}°, viewed from {r.View.ElevationDegrees:0}° up, " +
                  $"contours every {r.Interval:0} m, {r.TreeCount} trees, {r.BushCount} bush marks and {r.StrokeCount} grass strokes",
    };

    /// <summary>14 × 11 in landscape, with a vector PDF.</summary>
    static ScorecardSheet SanIsidro(SanIsidroRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "San Isidro", PdfRasterDpi = 300,
        Draw = c => r.Draw(c),
        Summary = $"San Isidro: rotated {r.Projection.RotationDegrees:0}°, 1 inch = {r.FeetPerInch} ft, {r.TreeCount} trees and {r.BushCount} bushes",
    };

    /// <summary>12 × 16 in, upright or wide, with a vector PDF.</summary>
    static ScorecardSheet HomeCoursePrints(HomeCoursePrintsRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Home Course Prints", PdfRasterDpi = 300,
        Draw = c => r.Draw(c),
        Summary = $"Home Course Prints: {(r.Landscape ? "landscape" : "portrait")}, rotated {r.Projection.RotationDegrees:0}°, {r.TreeCount} trees and {r.BushCount} bushes",
    };

    /// <summary>16 × 12 in, wide or upright, with a vector PDF.</summary>
    static ScorecardSheet HollandPrint(HollandPrintRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Holland Print", PdfRasterDpi = 300,
        Draw = c => r.Draw(c),
        Summary = $"Holland Print: {(r.Landscape ? "landscape" : "portrait")}, rotated {r.Projection.RotationDegrees:0}°",
    };

    /// <summary>17 × 11 in landscape: a picture of the course with vector numbers and card; the PDF carries the picture as a JPEG.</summary>
    static ScorecardSheet Aerial(AerialRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Aerial", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, scale, jpegArt: true),
        Draw = c => r.Draw(c, scale),
        Summary = $"Aerial: looking {r.Bearing:0}°, {(r.HasSea ? "with the sea, " : "")}{r.TreeCount} trees and {r.BushCount} bushes",
    };

    /// <summary>12 × 12 in, north up: a picture of the plaque with vector small print; the PDF carries the picture as a JPEG.</summary>
    static ScorecardSheet CompassPlaque(CompassPlaqueRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Compass Plaque", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, scale, jpegArt: true),
        Draw = c => r.Draw(c, scale),
        Summary = $"Compass Plaque: north up, {r.LandformNote()}",
    };

    /// <summary>18 × 24 in portrait: vector golf and lettering over a picture of the ground; the PDF carries the picture as a JPEG.</summary>
    static ScorecardSheet FairwayFrame(FairwayFrameRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "FairwayFrame", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, scale, jpegArt: true),
        Draw = c => r.Draw(c, scale),
        Summary = $"FairwayFrame: rotated {r.Projection.RotationDegrees:0}°{(r.HasSea ? ", with the sea" : "")}",
    };

    static ScorecardSheet HodgeMap(HodgeMapRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Hodge Map", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, scale, jpegArt: true),
        Draw = c => r.Draw(c, scale),
        Summary = $"Hodge Map: rotated {r.Projection.RotationDegrees:0}°{(r.HasSea ? ", with the sea" : "")}",
    };

    /// <summary>17 × 11 in landscape, with a vector PDF.</summary>
    static ScorecardSheet OcmStyle(OcmPlanRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "OCM Style", PdfRasterDpi = 300,
        Draw = c => r.Draw(c),
        Summary = $"OCM Style: rotated {r.Projection.RotationDegrees:0}°, contours every {r.IntervalFeet:0} ft",
    };

    /// <summary>17 × 11 in landscape over art at up to 200 dpi; the PDF carries the art as a JPEG.</summary>
    static ScorecardSheet HurdzanStyle(HurdzanStyleRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Hurdzan Style", PdfRasterDpi = 300,
        DrawPdf = c => r.Draw(c, scale, jpegArt: true),
        Draw = c => r.Draw(c, scale),
        Summary = $"Hurdzan Style: turned {r.View.RotationDegrees:0}°, viewed from {r.View.ElevationDegrees:0}° up, " +
                  $"{r.TreeCount} trees and {r.BushCount} bushes",
    };

    /// <summary>24 × 18 in either way up (or 27 × 18), shaped to the course; art at up to 200 dpi, as a JPEG in the PDF.</summary>
    static ScorecardSheet Print1974(Print1974Renderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "1974 Print", PdfRasterDpi = 200,
        DrawPdf = c => r.Draw(c, 2f, jpegArt: true),
        Draw = c => r.Draw(c, scale),
        Summary = $"1974 Print: {r.Page.Width / 100:0} × {r.Page.Height / 100:0} in, rotated {r.Projection.RotationDegrees:0}°, " +
                  $"site \"{string.Join(" / ", r.SiteLines)}\"",
    };

    /// <summary>18 in on the short side, shaped to the course; art at up to 200 dpi, as a JPEG in the PDF.</summary>
    static ScorecardSheet ClubMap(ClubMapRenderer r, float scale) => new()
    {
        Renderer = r, Page = r.Page, Scale = scale, PdfTitle = "Club Map", PdfRasterDpi = 200,
        DrawPdf = c => r.Draw(c, 2f, jpegArt: true),
        Draw = c => r.Draw(c, scale),
        Summary = $"ClubMap: {r.Page.Width / 100:0} × {r.Page.Height / 100:0} in, rotated {r.Projection.RotationDegrees:0}°, {r.Land.Count} land rings",
    };
}

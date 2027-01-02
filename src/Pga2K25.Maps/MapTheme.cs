using SkiaSharp;

namespace Pga2K25.Maps;

public enum MapThemeKind { Vintage, Modern, Illustrated, PlanSheet, ModernIllustrated, RoutingPlan, CoursePortrait, TravisSketch, MacKenzieSketch, HanseDesign, GrassingPlan, CuttenMap, Thompson, Night, Gallery, Record, ClubMap, Print1974, FieldGuide, ArtisanPlan, OcmStyle, HurdzanStyle, StrantzStyle, LayeredWood, SitePlan, CooreCrenshaw, SanIsidro, HomeCoursePrints, HollandPrint, Aerial, CompassPlaque, FairwayFrame, HodgeMap }

/// <summary>Colours, strokes and type for a scorecard map style.</summary>
public sealed record MapTheme
{
    public required MapThemeKind Kind { get; init; }
    public required string Name { get; init; }
    public required SKColor Background { get; init; }
    public required SKColor Ink { get; init; }
    public required SKColor MutedInk { get; init; }
    public required SKColor GrassFill { get; init; }
    /// <summary>Outline drawn around the union of grass areas (vintage); null for none.</summary>
    public SKColor? GrassOutline { get; init; }
    public required SKColor GreenFill { get; init; }
    public SKColor? GreenOutline { get; init; }
    public required SKColor TeeFill { get; init; }
    public SKColor? TeeOutline { get; init; }
    public required SKColor BunkerFill { get; init; }
    public required SKColor WasteFill { get; init; }
    public required SKColor WasteStipple { get; init; }
    public required SKColor WaterFill { get; init; }
    public SKColor? WaterHatch { get; init; }
    public required SKColor PathColour { get; init; }
    public required SKColor RoadColour { get; init; }
    public required SKColor RouteColour { get; init; }
    public float[]? RouteDash { get; init; }
    public required bool NumberCircles { get; init; }
    public required bool Frame { get; init; }
    public required string[] TitleFonts { get; init; }
    public required string[] BodyFonts { get; init; }
    /// <summary>Draw the engraved landscape (<see cref="Maps.Landscape"/>) under the course, with a compass rose.</summary>
    public bool Landscape { get; init; }
    /// <summary>Tree canopy fill when <see cref="Landscape"/> is on.</summary>
    public SKColor CrownFill { get; init; } = SKColor.Parse("#efe6cb");

    /// <summary>Modern's flat-colour drawing (solid cart paths, thin muted rules, painted rocks), in its own colours or Night's.</summary>
    public bool Flat => Kind is MapThemeKind.Modern or MapThemeKind.Night;

    /// <summary>A dark ground: the course logo is drawn in its light version.</summary>
    public bool Dark => Kind is MapThemeKind.Night;

    /// <summary>Ink on parchment, after classic course-guide engravings (e.g. the Lido card).</summary>
    public static MapTheme Vintage { get; } = new()
    {
        Kind = MapThemeKind.Vintage,
        Name = "Vintage",
        Background = SKColor.Parse("#ebe0c2"),
        Ink = SKColor.Parse("#2a2520"),
        MutedInk = SKColor.Parse("#5d554a"),
        GrassFill = SKColor.Parse("#e3d6b1"),
        GrassOutline = SKColor.Parse("#2a2520"),
        GreenFill = SKColor.Parse("#d2c49a"),
        GreenOutline = SKColor.Parse("#2a2520"),
        TeeFill = SKColor.Parse("#e3d6b1"),
        TeeOutline = SKColor.Parse("#2a2520"),
        BunkerFill = SKColor.Parse("#2a2520"),
        WasteFill = SKColor.Parse("#e6dbbd"),
        WasteStipple = SKColor.Parse("#5d554a"),
        WaterFill = SKColor.Parse("#d9cfae"),
        WaterHatch = SKColor.Parse("#2a2520"),
        PathColour = SKColor.Parse("#8a8070"),
        RoadColour = SKColor.Parse("#6f665a"),
        RouteColour = SKColor.Parse("#2a2520"),
        RouteDash = [3f, 3f],
        NumberCircles = true,
        Frame = true,
        TitleFonts = ["Bodoni MT", "Didot", "Georgia", "Times New Roman"],
        BodyFonts = ["Georgia", "Times New Roman"],
    };

    /// <summary>Flat colour, after contemporary course illustrations (e.g. the ClubTFE card).</summary>
    public static MapTheme Modern { get; } = new()
    {
        Kind = MapThemeKind.Modern,
        Name = "Modern",
        Background = SKColor.Parse("#f6e7ba"),
        Ink = SKColor.Parse("#2f3a1c"),
        MutedInk = SKColor.Parse("#6d6a4c"),
        GrassFill = SKColor.Parse("#adbb69"),
        GreenFill = SKColor.Parse("#3b481c"),
        TeeFill = SKColor.Parse("#8fa04f"),
        BunkerFill = SKColor.Parse("#d98b3a"),
        WasteFill = SKColor.Parse("#eed49d"),
        WasteStipple = SKColor.Parse("#d98b3a"),
        WaterFill = SKColor.Parse("#6ca796"),
        PathColour = SKColor.Parse("#d2bb84"),
        RoadColour = SKColor.Parse("#c3aa74"),
        RouteColour = SKColor.Parse("#4f5234"),
        NumberCircles = false,
        Frame = false,
        TitleFonts = ["Segoe UI Semibold", "Segoe UI", "Arial"],
        BodyFonts = ["Segoe UI", "Arial"],
    };

    /// <summary>
    /// Modern after dark (4.5): the same flat drawing on a night-blue ground, deep fairways, pale greens that stand out,
    /// sand bunkers and cream type. Made for screens (posts, announcements, wallpapers) more than for print.
    /// </summary>
    public static MapTheme Night { get; } = Modern with
    {
        Kind = MapThemeKind.Night,
        Name = "Night",
        Background = SKColor.Parse("#16222c"),
        Ink = SKColor.Parse("#e6dfc6"),
        MutedInk = SKColor.Parse("#93a0a6"),
        GrassFill = SKColor.Parse("#3f5f48"),
        GreenFill = SKColor.Parse("#c6d999"),
        TeeFill = SKColor.Parse("#6a8a5a"),
        BunkerFill = SKColor.Parse("#cfae72"),
        WasteFill = SKColor.Parse("#2b3a42"),
        WasteStipple = SKColor.Parse("#cfae72"),
        WaterFill = SKColor.Parse("#2c5966"),
        PathColour = SKColor.Parse("#4c5a62"),
        RoadColour = SKColor.Parse("#5a6870"),
        RouteColour = SKColor.Parse("#d8d1b6"),
    };

    /// <summary>
    /// Gallery Print (4.6): each hole an olive island on bare paper, a wall print drawn by its own
    /// <see cref="GalleryRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme Gallery { get; } = Modern with { Kind = MapThemeKind.Gallery, Name = "Gallery Print" };

    /// <summary>
    /// Course Record (4.6): a sepia, hand-inked architect's record of the course, drawn by its own
    /// <see cref="CourseRecordRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme Record { get; } = Vintage with { Kind = MapThemeKind.Record, Name = "Course Record" };

    /// <summary>
    /// Club Map: a watercolour club map after Maintenance Monday, drawn by its own
    /// <see cref="ClubMapRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme ClubMap { get; } = Vintage with { Kind = MapThemeKind.ClubMap, Name = "Club Map" };

    /// <summary>
    /// 1974 Print: a felt-tip architect's print after James Paterson Izatt (via Ted's Vintage Art), drawn by its own
    /// <see cref="Print1974Renderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme Print1974 { get; } = Vintage with { Kind = MapThemeKind.Print1974, Name = "1974 Print" };

    /// <summary>
    /// Field Guide (5.5): a quiet topographic course map inspired by GroundWorthKnowing, drawn by its own <see cref="FieldGuideRenderer"/>.
    /// This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme FieldGuide { get; } = Vintage with { Kind = MapThemeKind.FieldGuide, Name = "Field Guide" };

    /// <summary>
    /// Artisan Plan (5.8): an inked master plan inspired by Artisan Golf Design, seen from high overhead at an angle, drawn
    /// by its own <see cref="ArtisanPlanRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme ArtisanPlan { get; } = Vintage with { Kind = MapThemeKind.ArtisanPlan, Name = "Artisan Plan" };

    /// <summary>
    /// OCM Style (6.5): a full-bleed construction plan with the scorecard laid on it, inspired by OCM Golf, drawn by its own
    /// <see cref="OcmPlanRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme OcmStyle { get; } = Vintage with { Kind = MapThemeKind.OcmStyle, Name = "OCM Style" };

    /// <summary>
    /// Hurdzan Style: the course as a painted landscape seen at an angle, inspired by Michael Hurdzan's routing plan for Erin
    /// Hills, drawn by its own <see cref="HurdzanStyleRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme HurdzanStyle { get; } = Vintage with { Kind = MapThemeKind.HurdzanStyle, Name = "Hurdzan Style" };

    /// <summary>
    /// Strantz Style: an ink routing plan in a tooled-leather frame, inspired by Michael Strantz Studios, drawn by its own
    /// <see cref="StrantzPlanRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme StrantzStyle { get; } = Vintage with { Kind = MapThemeKind.StrantzStyle, Name = "Strantz Style" };

    /// <summary>
    /// Layered Wood: the course as a laser-cut wooden wall map, inspired by @thegolfprojectco, drawn by its own
    /// <see cref="LayeredWoodRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme LayeredWood { get; } = Vintage with { Kind = MapThemeKind.LayeredWood, Name = "Layered Wood" };

    /// <summary>
    /// RGD Style 3: a painted overall site plan after Renaissance Golf Design's, drawn by its own <see cref="SitePlanRenderer"/>.
    /// This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme SitePlan { get; } = Vintage with { Kind = MapThemeKind.SitePlan, Name = "RGD Style 3" };

    /// <summary>
    /// Coore &amp; Crenshaw: a grey pencil routing plan seen at an angle, inspired by the routing plans of Coore &amp;
    /// Crenshaw, drawn by its own <see cref="CooreCrenshawRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme CooreCrenshaw { get; } = Vintage with { Kind = MapThemeKind.CooreCrenshaw, Name = "Coore & Crenshaw" };

    /// <summary>
    /// San Isidro: a black ink and stipple plan inspired by Dr. Alister MacKenzie's 1930 plan for San Isidro, drawn by its own
    /// <see cref="SanIsidroRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme SanIsidro { get; } = Vintage with { Kind = MapThemeKind.SanIsidro, Name = "San Isidro" };

    /// <summary>
    /// Home Course Prints: a flat wall print in quiet greens on cream paper, inspired by homecourseprints.com, drawn by its own
    /// <see cref="HomeCoursePrintsRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme HomeCoursePrints { get; } = Vintage with { Kind = MapThemeKind.HomeCoursePrints, Name = "Home Course Prints" };

    /// <summary>
    /// Holland Print: cream line work on dark green, inspired by a print of Holland Country Club, Michigan, drawn by its own
    /// <see cref="HollandPrintRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme HollandPrint { get; } = Vintage with { Kind = MapThemeKind.HollandPrint, Name = "Holland Print" };

    /// <summary>
    /// Aerial: the whole course from the air as a small, sharp model in low sun, inspired by Dusenberry GC Design, drawn by its
    /// own <see cref="AerialRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme Aerial { get; } = Vintage with { Kind = MapThemeKind.Aerial, Name = "Aerial" };

    /// <summary>
    /// Compass Plaque: a round bronze plaque with a compass rose of the holes over the course and its landform, and the scorecard
    /// round the rim, inspired by gradegolf, drawn by its own <see cref="CompassPlaqueRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme CompassPlaque { get; } = Vintage with { Kind = MapThemeKind.CompassPlaque, Name = "Compass Plaque" };

    /// <summary>
    /// FairwayFrame: softly shaded land fading into parchment, muted golf, and the scorecard below, inspired by FairwayFrame's
    /// course prints, drawn by its own <see cref="FairwayFrameRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme FairwayFrame { get; } = Vintage with { Kind = MapThemeKind.FairwayFrame, Name = "FairwayFrame" };

    /// <summary>
    /// Hodge Map: a Victorian engraved plan with a title scroll, named greens and the distances set as a paragraph, after the
    /// 1875 map of St Andrews Links, drawn by its own <see cref="HodgeMapRenderer"/>. This entry only names it for the style ticks.
    /// </summary>
    public static MapTheme HodgeMap { get; } = Vintage with { Kind = MapThemeKind.HodgeMap, Name = "Hodge Map" };

    /// <summary>Vintage with the land drawn like an old engraved map: hachured hills, trees, bushes and the sea.</summary>
    public static MapTheme Illustrated { get; } = Vintage with { Kind = MapThemeKind.Illustrated, Name = "Illustrated", Landscape = true };

    /// <summary>
    /// Illustrated drawn as a hand-lettered course plan, in the style of the RGD Artworks Course Graphics Dept.
    /// (Renaissance Golf Design): title column with the scorecard and a hole direction dial, red ball-flight arrows,
    /// a bar scale. Always landscape.
    /// </summary>
    public static MapTheme PlanSheet { get; } = Illustrated with
    {
        Kind = MapThemeKind.PlanSheet, Name = "RGD Style 1",
        Background = SKColor.Parse("#ece2c9"),
        RouteColour = SKColor.Parse("#b3261e"), RouteDash = null,
        TitleFonts = ["Federo", "Bahnschrift", "Georgia"],
    };

    /// <summary>
    /// Modern with the land painted in: a soft hillshade, the sea by depth, every placed tree, bush, grass and flower,
    /// mown fairways, and a scorecard strip of up to four tee sets under a full-width map
    /// (<see cref="Maps.Scenery"/>). Always landscape.
    /// </summary>
    public static MapTheme ModernIllustrated { get; } = Modern with
    {
        Kind = MapThemeKind.ModernIllustrated, Name = "Modern Illustrated",
        Background = SKColor.Parse("#f4e6bd"),
        GrassFill = SKColor.Parse("#9fb05b"),
        GreenFill = SKColor.Parse("#4b5e22"),
        TeeFill = SKColor.Parse("#c6d382"),
        TeeOutline = SKColor.Parse("#7f9640"),
        BunkerFill = SKColor.Parse("#e3974a"),
        WaterFill = SKColor.Parse("#5f9f93"),
        PathColour = SKColor.Parse("#efe3bf"),
        NumberCircles = true,
    };

    /// <summary>
    /// A routing plan in the manner of Beau Welling Design's (credited on the sheet): a grey aerial of the land, the
    /// golf lifted out in soft greens with white contours, tree canopy, black shot lines with target dots, a title box
    /// and a white scorecard box of up to four tee sets (<see cref="Maps.Aerial"/>). Always landscape.
    /// </summary>
    public static MapTheme RoutingPlan { get; } = new()
    {
        Kind = MapThemeKind.RoutingPlan,
        Name = "Routing Plan",
        Background = SKColor.Parse("#fdfdfb"),
        Ink = SKColor.Parse("#1c1c1a"),
        MutedInk = SKColor.Parse("#55554f"),
        GrassFill = SKColor.Parse("#bcdba0"),
        GrassOutline = SKColor.Parse("#4e8a3e"),
        GreenFill = SKColor.Parse("#69a457"),
        GreenOutline = SKColor.Parse("#3d7633"),
        TeeFill = SKColor.Parse("#efe7cc"),
        TeeOutline = SKColor.Parse("#b7aa86"),
        BunkerFill = SKColor.Parse("#f1e9d2"),
        WasteFill = SKColor.Parse("#e8e1c8"),
        WasteStipple = SKColor.Parse("#b7aa86"),
        WaterFill = SKColor.Parse("#9cc3c2"),
        PathColour = SKColor.Parse("#f3f0e6"),
        RoadColour = SKColor.Parse("#e9e8e3"),
        RouteColour = SKColor.Parse("#1c1c1a"),
        NumberCircles = true,
        Frame = false,
        TitleFonts = ["Palatino Linotype", "Book Antiqua", "Georgia", "Times New Roman"],
        BodyFonts = ["Palatino Linotype", "Book Antiqua", "Georgia", "Times New Roman"],
    };

    /// <summary>
    /// Course Portrait: a wall print, the whole course as a watercolour aerial cut-out on white paper, north up, with a
    /// spaced-caps title, in the style of Brush &amp; Birdie (credited on the print). Drawn by
    /// <see cref="CoursePortraitRenderer"/>; only its name and type colours are used from here.
    /// </summary>
    public static MapTheme CoursePortrait { get; } = Vintage with
    {
        Kind = MapThemeKind.CoursePortrait, Name = "Course Portrait",
        Background = SKColors.White, Ink = SKColor.Parse("#1f1d1a"), MutedInk = SKColor.Parse("#6b665e"),
    };

    /// <summary>Walter J. Travis's ink plans: black pen on white, drawn by the Sketches partial.</summary>
    public static MapTheme TravisSketch { get; } = Vintage with
    {
        Kind = MapThemeKind.TravisSketch, Name = "Travis Sketch",
        Background = SKColor.Parse("#fbfaf6"), Ink = SKColor.Parse("#1b1a18"), MutedInk = SKColor.Parse("#6a665e"),
        TeeFill = SKColor.Parse("#fbfaf6"), TeeOutline = SKColor.Parse("#1b1a18"), Frame = false,
    };

    /// <summary>Alister MacKenzie's pen plans: drawn by the Sketches partial.</summary>
    public static MapTheme MacKenzieSketch { get; } = TravisSketch with
    {
        Kind = MapThemeKind.MacKenzieSketch, Name = "MacKenzie Sketch",
        Background = SKColor.Parse("#f8f7f2"), Ink = SKColor.Parse("#141414"),
        TeeFill = SKColor.Parse("#f8f7f2"), TeeOutline = SKColor.Parse("#141414"),
        BodyFonts = ["Century Schoolbook", "Georgia", "Times New Roman"],
    };

    /// <summary>Hanse Golf Course Design's coloured plans: drawn by the Sketches partial.</summary>
    public static MapTheme HanseDesign { get; } = TravisSketch with
    {
        Kind = MapThemeKind.HanseDesign, Name = "Hanse Design",
        Background = SKColor.Parse("#f6f1e2"), Ink = SKColor.Parse("#2e2a22"), MutedInk = SKColor.Parse("#6f6757"),
    };

    /// <summary>RGD Style 2: a Renaissance Golf Design grassing plan, drawn by the GrassingPlan partial.</summary>
    public static MapTheme GrassingPlan { get; } = TravisSketch with
    {
        Kind = MapThemeKind.GrassingPlan, Name = "RGD Style 2",
        Background = SKColor.Parse("#fbfaf5"), Ink = SKColor.Parse("#3b2a36"), MutedInk = SKColor.Parse("#6f6470"),
    };

    /// <summary>An aged parchment map in the manner of Keith Cutten's, drawn by the Cutten partial.</summary>
    public static MapTheme CuttenMap { get; } = TravisSketch with
    {
        Kind = MapThemeKind.CuttenMap, Name = "Cutten Map",
        Background = SKColor.Parse("#e4d9b4"), Ink = SKColor.Parse("#2f2619"), MutedInk = SKColor.Parse("#6d5838"),
        TeeFill = SKColor.Parse("#ebe2bf"), TeeOutline = SKColor.Parse("#2f2619"),
    };

    /// <summary>A blueprint in the manner of Stanley Thompson's plans, drawn by the Thompson partial.</summary>
    public static MapTheme Thompson { get; } = TravisSketch with
    {
        Kind = MapThemeKind.Thompson, Name = "Thompson",
        Background = SKColor.Parse("#1d3f9e"), Ink = SKColor.Parse("#eef3ff"), MutedInk = SKColor.Parse("#c9d6f5"),
    };

    /// <summary>True for a style with a hole handicap line, which needs the Course difficulty play-out first (<see cref="ScorecardMapOptions.StrokeIndex"/>).</summary>
    public static bool PrintsHandicaps(MapThemeKind kind) => kind is MapThemeKind.ClubMap or MapThemeKind.FairwayFrame;

    public static MapTheme For(MapThemeKind kind) => kind switch
    {
        MapThemeKind.Thompson => Thompson,
        MapThemeKind.CuttenMap => CuttenMap,
        MapThemeKind.GrassingPlan => GrassingPlan,
        MapThemeKind.TravisSketch => TravisSketch,
        MapThemeKind.MacKenzieSketch => MacKenzieSketch,
        MapThemeKind.HanseDesign => HanseDesign,
        MapThemeKind.CoursePortrait => CoursePortrait,
        MapThemeKind.RoutingPlan => RoutingPlan,
        MapThemeKind.Modern => Modern,
        MapThemeKind.Night => Night,
        MapThemeKind.Gallery => Gallery,
        MapThemeKind.Record => Record,
        MapThemeKind.ClubMap => ClubMap,
        MapThemeKind.Print1974 => Print1974,
        MapThemeKind.FieldGuide => FieldGuide,
        MapThemeKind.ArtisanPlan => ArtisanPlan,
        MapThemeKind.OcmStyle => OcmStyle,
        MapThemeKind.HurdzanStyle => HurdzanStyle,
        MapThemeKind.StrantzStyle => StrantzStyle,
        MapThemeKind.LayeredWood => LayeredWood,
        MapThemeKind.SitePlan => SitePlan,
        MapThemeKind.CooreCrenshaw => CooreCrenshaw,
        MapThemeKind.SanIsidro => SanIsidro,
        MapThemeKind.HomeCoursePrints => HomeCoursePrints,
        MapThemeKind.HollandPrint => HollandPrint,
        MapThemeKind.Aerial => Aerial,
        MapThemeKind.CompassPlaque => CompassPlaque,
        MapThemeKind.FairwayFrame => FairwayFrame,
        MapThemeKind.HodgeMap => HodgeMap,
        MapThemeKind.ModernIllustrated => ModernIllustrated,
        MapThemeKind.Illustrated => Illustrated,
        MapThemeKind.PlanSheet => PlanSheet,
        _ => Vintage,
    };
}

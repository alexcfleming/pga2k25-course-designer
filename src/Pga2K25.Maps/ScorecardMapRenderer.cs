using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

public enum PageOrientation { Auto, Landscape, Portrait }

public sealed record ScorecardMapOptions
{
    public MapThemeKind Theme { get; init; } = MapThemeKind.Vintage;
    public PageOrientation Orientation { get; init; } = PageOrientation.Auto;

    /// <summary>Rotate the course to fill the page (north arrow shows true north). Off = north-up.</summary>
    public bool AutoRotate { get; init; } = true;

    public bool ShowPaths { get; init; } = true;

    /// <summary>Paths and roads are drawn only within this many metres of a hole.</summary>
    public double PathReachMetres { get; init; } = 45;

    /// <summary>Stippled waste areas. Off by default: on desert courses everything off the fairway is waste.</summary>
    public bool ShowWaste { get; init; }

    /// <summary>Fuse nearby bunker pieces into smooth outlines (off = raw shapes and brush dabs).</summary>
    public bool MergeBunkers { get; init; } = true;

    /// <summary>Gap (m) up to which neighbouring bunker pieces fuse when <see cref="MergeBunkers"/> is on.</summary>
    public double BunkerMergeMetres { get; init; } = 10;
    /// <summary>Stroke index by hole number, for styles with a handicap line (<see cref="MapTheme.PrintsHandicaps"/>); null prints dashes on the Club Map and leaves the line off FairwayFrame.</summary>
    public IReadOnlyDictionary<int, int>? StrokeIndex { get; init; }

    /// <summary>
    /// The Studio's hole entries (Holes.json): tee set names and hole names, what the course file lacks. Null reads
    /// them from the output folder. Pars and yardages always come from the course file.
    /// </summary>
    public CourseHoles? Holes { get; init; }
    public string Credit { get; init; } = "";
    public string Subtitle { get; init; } = "PGA TOUR 2K25";

    /// <summary>Plan Sheet only: where the course is, printed under its name, one line per comma-separated part (e.g. "Olkhon Island, Lake Baikal"). Overrides <see cref="PlaceLines"/>.</summary>
    public string Location { get; init; } = "";

    /// <summary>Plan Sheet only: the place lines from the course's Place.json, used when <see cref="Location"/> is blank.</summary>
    public IReadOnlyList<string> PlaceLines { get; init; } = [];
    /// <summary>The Place card's About paragraph (1974 Print only); blank prints nothing.</summary>
    public string About { get; init; } = "";

    /// <summary>Plan Sheet only: a generated region drawn faint behind the map, the course on its mark.</summary>
    public Region? Watermark { get; init; }

    /// <summary>The course's wind rose (Place.json): drawn in a map corner, or in the Plan Sheet's title column; null for none.</summary>
    public WindRose? Wind { get; init; }

    /// <summary>Course Portrait only: the title under the art (blank = the course name, in capitals).</summary>
    public string Title { get; init; } = "";

    /// <summary>Course Portrait and Compass Plaque only: the year after the designer credit (null = this year).</summary>
    public int? Year { get; init; }

    /// <summary>Artisan Plan only: the date printed under the plan type (null = today).</summary>
    public DateOnly? PlanDate { get; init; }

    /// <summary>Course Portrait only: wash the sea in where the course has ocean foam (off = no coast).</summary>
    public bool ShowCoast { get; init; } = true;

    /// <summary>The course's logo set (Logos.json); null reads it from the output folder. The builder owns and disposes it.</summary>
    public GreensBook.CourseLogoArt? Logos { get; init; }
}

/// <summary>Draws a one-page scorecard map: traced course features, hole routes and numbers, scorecard table.</summary>
public sealed partial class ScorecardMapRenderer : IDisposable
{
    public const float LongSide = 1100, ShortSide = 850;   // 11 × 8.5 in at 100 units/in
    const double Yard = 0.9144;

    readonly MapTheme _t;
    readonly ScorecardMapOptions _o;
    readonly SKTypeface _title, _body, _bodyBold, _italic, _display, _label;
    // The Illustrated landscape, the Modern Illustrated and Routing Plan scenery and the Routing Plan aerial, built on
    // the first draw and reused (PNG and PDF share a renderer).
    Landscape? _landscape;
    Scenery? _scenery;

    public ScorecardMapRenderer(ScorecardMapOptions options)
    {
        _o = options;
        _t = MapTheme.For(options.Theme);
        string titleFamily = Resolve(_t.TitleFonts), bodyFamily = Resolve(_t.BodyFonts);
        _title = SKTypeface.FromFamilyName(titleFamily, SKFontStyle.Bold);
        _body = SKTypeface.FromFamilyName(bodyFamily, SKFontStyle.Normal);
        _bodyBold = SKTypeface.FromFamilyName(bodyFamily, SKFontStyle.Bold);
        _italic = SKTypeface.FromFamilyName(bodyFamily, SKFontStyle.Italic);
        (_display, _label) = PlanSheetFaces();
        // The seal before the course name: in colour on Modern's flat colour and the Routing Plan, in ink on the engraved styles.
        _logo = options.Logos?.Get(LogoKind.Seal, _t.Dark ? LogoTone.Light : _t.Kind is MapThemeKind.Modern or MapThemeKind.ModernIllustrated or MapThemeKind.RoutingPlan or MapThemeKind.HanseDesign ? LogoTone.Colour : LogoTone.Ink)?.Image;
    }

    /// <summary>The course seal, or null without a logo set (the set owns the image).</summary>
    readonly SKImage? _logo;

    static string Resolve(string[] families) =>
        families.FirstOrDefault(f => string.Equals(SKTypeface.FromFamilyName(f)?.FamilyName, f, StringComparison.OrdinalIgnoreCase))
        ?? SKTypeface.Default.FamilyName;

    public void Dispose() { _title.Dispose(); _body.Dispose(); _bodyBold.Dispose(); _italic.Dispose(); _display.Dispose(); _label.Dispose(); _landscape?.Dispose(); _scenery?.Dispose(); _hand?.Dispose(); _script?.Dispose(); _serifBold?.Dispose(); _serif?.Dispose(); _serifItalic?.Dispose(); _ornament?.Dispose(); _aerial?.Dispose(); _property?.Dispose(); if (_contours is not null) foreach (var (minor, major) in _contours) { minor.Dispose(); major.Dispose(); } }

    /// <summary>Chooses page orientation and rotation, returning the page size in logical units.</summary>
    public (SKSize Page, bool Landscape, double Rotation) Plan(CourseLayers layers)
    {
        _teeSets = layers.Holes.Count == 0 ? 1 : layers.Holes.Max(h => Math.Max(1, h.Hole.Tees.Count));
        var pts = FitPoints(layers);
        if (IsGrassing || IsCutten || IsThompson)
        {
            // Landscape or portrait, whichever draws the course larger.
            (SKSize Page, double Rot, double Scale) Fit(SKSize page)
            {
                var rect = IsThompson ? ThompsonMapRect(page) : IsCutten ? CuttenMapRect(page) : GrassingMapRect(page);
                double rot = _o.AutoRotate ? MapProjection.BestRotation(pts, rect) : MapProjection.NorthUpRotation;
                return (page, rot, MapProjection.FitScale(pts, rect, rot));
            }
            var wide = Fit(new SKSize(LongSide, ShortSide));
            var tall = Fit(new SKSize(ShortSide, LongSide));
            var pick = _o.Orientation switch
            {
                PageOrientation.Landscape => wide,
                PageOrientation.Portrait => tall,
                _ => wide.Scale >= tall.Scale ? wide : tall,
            };
            return (pick.Page, pick.Page.Width > pick.Page.Height, pick.Rot);
        }
        if (IsSketchStyle)
        {
            var page = new SKSize(LongSide, ShortSide);
            var rect = SketchMapRect(page);
            return (page, true, _o.AutoRotate ? MapProjection.BestRotation(pts, rect) : MapProjection.NorthUpRotation);
        }
        if (IsRoutingPlan)
        {
            var (rect, rotation) = RoutingFit(layers, pts, new SKSize(LongSide, ShortSide));
            _routingRect = rect;
            return (new SKSize(LongSide, ShortSide), true, rotation);
        }
        (double scale, double rot) Try(bool landscape)
        {
            var rect = MapRectFor(landscape ? new SKSize(LongSide, ShortSide) : new SKSize(ShortSide, LongSide), landscape);
            double rot = _o.AutoRotate ? MapProjection.BestRotation(pts, rect) : MapProjection.NorthUpRotation;
            return (MapProjection.FitScale(pts, rect, rot), rot);
        }
        var land = Try(true);
        var port = Try(false);
        bool useLandscape = IsPlanSheet || IsModernIllustrated || IsRoutingPlan || _o.Orientation switch
        {
            PageOrientation.Landscape => true,
            PageOrientation.Portrait => false,
            // Landscape gives the strip its full width, so portrait has to draw the course clearly larger to win.
            _ => land.scale * PortraitAdvantage >= port.scale,
        };
        return useLandscape ? (new SKSize(LongSide, ShortSide), true, land.rot) : (new SKSize(ShortSide, LongSide), false, port.rot);
    }

    /// <summary>How much larger (map scale) a portrait page must draw the course before it is chosen over landscape.</summary>
    const double PortraitAdvantage = 1.15;

    int _teeSets = 1;

    SKRect MapRectFor(SKSize page, bool landscape) =>
        IsThompson ? ThompsonMapRect(page) : IsCutten ? CuttenMapRect(page) : IsGrassing ? GrassingMapRect(page) : IsSketchStyle ? SketchMapRect(page) : IsPlanSheet ? PlanSheetMapRect(page) : IsRoutingPlan ? _routingRect : landscape ? StripMapRect(page)
        : new SKRect(40, 118, page.Width - 40, page.Height - 40 - PortraitBand(_teeSets));

    /// <summary>
    /// The sheet's layout before anything is drawn: page, map rect, projection, and the boxes (title, card, legend…) the
    /// architect-plan styles lay over the map, fitted so no hole lies under them (empty for the other styles).
    /// </summary>
    public (SKSize Page, bool Landscape, SKRect Map, MapProjection Proj, IReadOnlyList<SKRect> Boxes) Layout(string courseName, CourseLayers layers)
    {
        var (page, landscape, rotation) = Plan(layers);
        var mapRect = MapRectFor(page, landscape);
        MapProjection proj;
        _boxes = [];
        if (FitsAroundBoxes)
        {
            var (extent, play, asks) = (FitPoints(layers), PlayPoints(layers), StyleBoxes(courseName, page, mapRect));
            // Where the property is a filled cut-out (Cutten's torn chart, Hanse's painted plan), its edge keeps clear too.
            if (IsCutten || IsHanse) play.AddRange(Densify(ParcelOf(layers), 4));
            (proj, _boxes) = FitAroundBoxes(extent, play, mapRect, rotation, asks);
            // Auto-rotated sheets may turn further when that draws the course clearly larger round the boxes.
            // Only worth trying when the boxes cost the map real size at the planned turn.
            if (_o.AutoRotate && asks.Count > 0 && proj.PointsPerMetre < MapProjection.Fit(extent, mapRect, rotation).PointsPerMetre * 0.9)
                foreach (var turn in AutoTurns(rotation))
                {
                    var tried = FitAroundBoxes(extent, play, mapRect, turn, asks);
                    if (tried.Proj.PointsPerMetre > proj.PointsPerMetre * 1.05) (proj, _boxes) = tried;
                }
        }
        else proj = MapProjection.Fit(layers.ExtentPoints().ToList(), mapRect, rotation);
        return (page, landscape, mapRect, proj, _boxes);
    }

    /// <summary>What the architect-plan styles fit inside the map rect: the play, the property parcel, bunkers and ponds whole.</summary>
    public IReadOnlyList<Vec2> FitExtent(CourseLayers layers) => FitPoints(layers);

    /// <summary>The course being drawn, for what the layers don't carry (its rocks).</summary>
    CourseModel? _course;

    /// <summary>The course's rocks as they show, in <paramref name="style"/> (nothing before <see cref="Draw"/> sets the course).</summary>
    void DrawRocks(SKCanvas canvas, MapProjection p, RockStyle style)
    {
        if (_course is not null) RockArt.Draw(canvas, _course, p, style);
    }

    public void Draw(SKCanvas canvas, string courseName, CourseModel course, CourseLayers layers)
    {
        _course = course;
        var (page, landscape, mapRect, proj, _) = Layout(courseName, layers);
        canvas.Clear(_t.Background);
        if (IsModernIllustrated)
        {
            DrawModernIllustrated(canvas, courseName, course, layers, proj, page, mapRect);
            return;
        }
        if (IsThompson)
        {
            DrawThompson(canvas, courseName, course, layers, proj, page, mapRect);
            return;
        }
        if (IsCutten)
        {
            DrawCuttenMap(canvas, courseName, course, layers, proj, page, mapRect);
            return;
        }
        if (IsGrassing)
        {
            DrawGrassingPlan(canvas, courseName, course, layers, proj, page, mapRect);
            return;
        }
        if (IsSketchStyle)
        {
            DrawSketchStyle(canvas, courseName, course, layers, proj, page, mapRect);
            return;
        }
        if (IsRoutingPlan)
        {
            DrawRoutingPlan(canvas, courseName, course, layers, proj, page);
            return;
        }
        if (_t.Landscape) _landscape ??= Landscape.Build(course, proj, mapRect);

        canvas.Save();
        canvas.ClipRect(mapRect);
        if (IsPlanSheet && _o.Watermark is { } region)
            RegionLocator.DrawWatermark(canvas, mapRect, new SKPoint(mapRect.MidX, mapRect.MidY), Math.Min(mapRect.Width, mapRect.Height) * 1.1f,
                region, PlaceName, _display, _t.Ink, _t.Background, 1);
        _landscape?.Draw(canvas, _t.Ink, _t.CrownFill);
        DrawCourse(canvas, layers, proj);
        canvas.Restore();
        DrawHoleNumbers(canvas, layers, proj, mapRect);
        if (IsPlanSheet)
        {
            DrawPlanSheet(canvas, courseName, course, layers, proj, page, mapRect);
            return;
        }
        DrawRoses(canvas, layers, proj, mapRect);
        DrawScaleBar(canvas, proj, new SKPoint(mapRect.Left + 56, mapRect.Bottom - 12));
        if (landscape) DrawStrip(canvas, courseName, course, page);
        else
        {
            float seal = _logo is null ? 0 : 64;
            if (_logo is { } logo) GreensBook.CourseLogoArt.Draw(canvas, logo, new SKRect(40, 34, 40 + seal, 34 + seal));
            DrawTitle(canvas, courseName, 40 + (seal > 0 ? seal + 12 : 0), 76, page.Width - 80 - (seal > 0 ? seal + 12 : 0));
            DrawPortraitStrip(canvas, course, new SKRect(40, page.Height - 40 - PortraitBand(_teeSets) + 14, page.Width - 40, page.Height - 40));
        }
        if (_t.Frame) DrawFrame(canvas, page);
    }

    // ───────────────────────────── course ─────────────────────────────

    void DrawCourse(SKCanvas canvas, CourseLayers l, MapProjection p)
    {
        float k = p.PointsPerMetre;

        if (_o.ShowWaste) DrawWaste(canvas, l, p);

        // Water.
        using (var fill = Fill(_t.WaterFill))
        {
            canvas.SaveLayer();
            foreach (var a in l.WaterAreas) { using var path = p.Path(a, true); canvas.DrawPath(path, fill); }
            foreach (var body in l.WaterBodies)
            {
                // One even-odd path per pond so its islands stay dry.
                using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
                foreach (var shore in body) p.AddPolyline(b, shore, true);
                using var path = b.Detach();
                canvas.DrawPath(path, fill);
            }
            using var stroke = Stroke(_t.WaterFill, 1);
            foreach (var r in l.WaterRibbons) { stroke.StrokeWidth = (float)(r.Width * k); using var path = p.Path(r.Points, false); canvas.DrawPath(path, stroke); }
            if (_t.WaterHatch is { } hatch) Hatch(canvas, canvas.DeviceClipBounds, hatch);
            canvas.Restore();
        }

        // Grass corridor: outline the union by stroking every shape, then filling every shape on top.
        FillUnion(canvas, l.Grass, p, _t.GrassFill, _t.GrassOutline, 1.1f);
        // Walled water over the grass drawn before it (surfaces drawn after the wall stay on top).
        WaterWall.Draw(canvas, l, p, _t.WaterFill, _t.Ink.WithAlpha(220), _t.Background, 1.1f);
        DrawRocks(canvas, p, _t.Flat ? RockStyle.Painted() : RockStyle.Ink(_t.Background, _t.Ink, 0.6f));

        // Tee boxes: small pads at each tee marker, aligned with the hole.
        foreach (var h in l.Holes)
            foreach (var tee in h.Hole.Tees)
                DrawTeePad(canvas, p, tee, h.Direction);

        FillUnion(canvas, l.Greens, p, _t.GreenFill, _t.GreenOutline, 1.2f);

        // Bunkers: merged smooth outlines, or the raw areas, ribbons and painted brushes.
        if (_o.MergeBunkers)
        {
            using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var loop in l.MergedBunkers(_o.BunkerMergeMetres))
            {
                b.MoveTo(p.Map(loop[0]));
                for (int i = 1; i < loop.Count; i++) b.LineTo(p.Map(loop[i]));
                b.Close();
            }
            using var merged = b.Detach();
            using var bunkerFill = Fill(_t.BunkerFill);
            canvas.DrawPath(merged, bunkerFill);
        }
        else
        using (var fill = Fill(_t.BunkerFill))
        {
            foreach (var a in l.BunkerAreas) { using var path = p.Path(a, true); canvas.DrawPath(path, fill); }
            // Brushes are painted as overlapping dabs; a slight inflate merges them into solid shapes.
            foreach (var d in l.BunkerBrushes) canvas.DrawCircle(p.Map(d.Centre), Math.Max(0.6f, (float)(d.Radius * k * 1.25)), fill);
            using var stroke = Stroke(_t.BunkerFill, 1);
            foreach (var r in l.BunkerRibbons) { stroke.StrokeWidth = Math.Max(0.8f, (float)(r.Width * k)); using var path = p.Path(r.Points, false); canvas.DrawPath(path, stroke); }
        }

        if (_o.ShowPaths)
        {
            using var road = Stroke(_t.RoadColour, 1);
            foreach (var r in l.TrimToPlay(l.Roads, _o.PathReachMetres)) { road.StrokeWidth = Math.Max(1f, (float)(r.Width * k)); using var path = p.Path(r.Points, false); canvas.DrawPath(path, road); }
            using var cart = Stroke(_t.PathColour, 1);
            if (!_t.Flat) cart.PathEffect = SKPathEffect.CreateDash([1.5f, 1.5f], 0);
            foreach (var r in l.TrimToPlay(l.Paths, _o.PathReachMetres)) { cart.StrokeWidth = Math.Max(0.6f, (float)(r.Width * k)); using var path = p.Path(r.Points, false); canvas.DrawPath(path, cart); }
        }

        // Ball-flight routes: back tee → aim points → green.
        using var route = Stroke(_t.RouteColour, !_t.Flat ? 0.8f : 0.7f);
        if (_t.RouteDash is { } dash) route.PathEffect = SKPathEffect.CreateDash(dash, 0);
        if (IsPlanSheet) { foreach (var h in l.Holes) DrawFlightArrows(canvas, h.Route.Select(p.Map).ToList()); return; }
        foreach (var h in l.Holes) { using var path = p.Path(h.Route, false); canvas.DrawPath(path, route); }
    }

    /// <summary>Waste: filled, then stippled only where the fill landed.</summary>
    void DrawWaste(SKCanvas canvas, CourseLayers l, MapProjection p)
    {
        float k = p.PointsPerMetre;
        canvas.SaveLayer();
        using (var fill = Fill(_t.WasteFill))
        {
            foreach (var a in l.WasteAreas) { using var path = p.Path(a, true); canvas.DrawPath(path, fill); }
            foreach (var d in l.WasteBrushes) canvas.DrawCircle(p.Map(d.Centre), (float)(d.Radius * k), fill);
            using var stroke = Stroke(_t.WasteFill, 1);
            foreach (var r in l.WasteRibbons) { stroke.StrokeWidth = (float)(r.Width * k); using var path = p.Path(r.Points, false); canvas.DrawPath(path, stroke); }
        }
        Stipple(canvas, canvas.DeviceClipBounds, _t.WasteStipple, spacing: 3.2f, radius: 0.45f);
        canvas.Restore();
    }

    void FillUnion(SKCanvas canvas, List<List<Vec2>> shapes, MapProjection p, SKColor fill, SKColor? outline, float width)
    {
        var paths = shapes.Select(s => p.Path(s, true)).ToList();
        if (outline is { } o)
        {
            using var stroke = Stroke(o, width * 2);
            foreach (var path in paths) canvas.DrawPath(path, stroke);
        }
        using var paint = Fill(fill);
        foreach (var path in paths) canvas.DrawPath(path, paint);
        foreach (var path in paths) path.Dispose();
    }

    void DrawTeePad(SKCanvas canvas, MapProjection p, Vec2 tee, Vec2 dir)
    {
        float k = p.PointsPerMetre;
        var c = p.Map(tee);
        var d = p.MapDirection(dir);
        float angle = (float)(Math.Atan2(d.Y, d.X) * 180 / Math.PI) + 90;
        float len = Math.Max(3f, 9 * k), wid = Math.Max(2f, 5 * k);
        canvas.Save();
        canvas.Translate(c.X, c.Y);
        canvas.RotateDegrees(angle);
        var rect = new SKRect(-wid / 2, -len / 2, wid / 2, len / 2);
        using (var f = Fill(_t.TeeFill)) canvas.DrawRoundRect(rect, wid * 0.25f, wid * 0.25f, f);
        if (_t.TeeOutline is { } o) { using var s = Stroke(o, 0.7f); canvas.DrawRoundRect(rect, wid * 0.25f, wid * 0.25f, s); }
        canvas.Restore();
    }

    /// <summary>
    /// Hole numbers sit on the middle of each hole (halfway along the back-tee → green route).
    /// If a spot collides with another number, the label slides along its own hole until clear.
    /// </summary>
    void DrawHoleNumbers(SKCanvas canvas, CourseLayers l, MapProjection p, SKRect bounds)
    {
        float r = _t.NumberCircles ? 9.5f : 8.5f;
        var placed = new List<SKPoint>();
        foreach (var h in l.Holes)
        {
            var page = h.Route.Select(p.Map).ToList();
            SKPoint best = At(page, 0.5f);
            foreach (var f in new[] { 0.5f, 0.42f, 0.58f, 0.34f, 0.66f, 0.26f, 0.74f })
            {
                var c = At(page, f);
                c = new SKPoint(Math.Clamp(c.X, bounds.Left + r, bounds.Right - r), Math.Clamp(c.Y, bounds.Top + r, bounds.Bottom - r));
                best = c;
                if (placed.All(q => SKPoint.Distance(q, c) > 2.3f * r)) break;
            }
            placed.Add(best);

            string label = h.Hole.Number.ToString();
            if (_t.NumberCircles)
            {
                using (var fl = Fill(_t.Background)) canvas.DrawCircle(best, r, fl);
                using (var s = Stroke(_t.Ink, 1.1f)) canvas.DrawCircle(best, r, s);
                Text(canvas, label, best.X, best.Y + 4.2f, 11.5f, _bodyBold, _t.Ink, SKTextAlign.Center);
            }
            else
            {
                using (var fl = Fill(_t.Background.WithAlpha(235))) canvas.DrawCircle(best, r, fl);
                Text(canvas, label, best.X, best.Y + 4.6f, 13f, _bodyBold, _t.Ink, SKTextAlign.Center);
            }
        }
    }

    /// <summary>Point at fraction <paramref name="f"/> of a polyline's length.</summary>
    static SKPoint At(IReadOnlyList<SKPoint> line, float f)
    {
        float total = 0;
        for (int i = 1; i < line.Count; i++) total += SKPoint.Distance(line[i - 1], line[i]);
        float target = total * f, run = 0;
        for (int i = 1; i < line.Count; i++)
        {
            float seg = SKPoint.Distance(line[i - 1], line[i]);
            if (run + seg >= target && seg > 0)
            {
                float t = (target - run) / seg;
                return new SKPoint(line[i - 1].X + (line[i].X - line[i - 1].X) * t, line[i - 1].Y + (line[i].Y - line[i - 1].Y) * t);
            }
            run += seg;
        }
        return line[^1];
    }

    // ───────────────────────────── furniture ─────────────────────────────

    float DrawTitle(SKCanvas canvas, string name, float x, float y, float width)
    {
        bool vintage = !_t.Flat;
        string title = vintage ? name.ToUpperInvariant() : name;
        float size = vintage ? 26 : 28;
        // Long names break onto a second line at the space nearest the middle, then shrink if still too wide.
        var lines = new List<string> { title };
        if (Measure(title, size, _title) > width && title.Contains(' '))
        {
            int mid = title.Length / 2;
            int cut = Enumerable.Range(0, title.Length).Where(i => title[i] == ' ').MinBy(i => Math.Abs(i - mid));
            lines = [title[..cut], title[(cut + 1)..]];
        }
        size = Math.Max(14, Math.Min(size, lines.Min(l => size * width / Math.Max(1, Measure(l, size, _title)))));
        for (int i = 0; i < lines.Count; i++) Text(canvas, lines[i], x, y + i * size * 1.12f, size, _title, _t.Ink);
        y += (lines.Count - 1) * size * 1.12f;

        if (vintage)
        {
            using var rule = Stroke(_t.Ink, 1.2f);
            canvas.DrawLine(x, y + 8, x + Math.Min(width, lines.Max(l => Measure(l, size, _title)) + 6), y + 8, rule);
            Text(canvas, _o.Subtitle.ToUpperInvariant(), x, y + 28, 12, _body, _t.MutedInk, tracking: 1.6f);
            return y + 34;
        }
        Text(canvas, _o.Subtitle, x, y + 22, 12, _body, _t.MutedInk);
        return y + 30;
    }

    /// <summary>
    /// Tee set columns (shortest → longest). Sets and yardages always come from the course file
    /// (the game's rule: tee → waypoints[1] → green); the Holes card, or the game's tee colours, only name the columns.
    /// </summary>
    (List<string> Names, Func<Hole, int, int> Yards) TeeColumns(CourseModel course)
    {
        int sets = course.Holes.Count == 0 ? 1 : course.Holes.Max(h => Math.Max(1, h.Tees.Count));
        var names = TeeSets.Known(course, _o.Holes?.Tees).Select((n, i) => n ?? (sets == 1 ? "Yards" : $"Tee {i + 1}")).ToList();
        int Yards(Hole h, int set) => (int)Math.Round(h.TeeSetLength(set) / Yard);
        return (names, Yards);
    }

    static SKColor? TeeColour(string name) => name.Trim().ToLowerInvariant() switch
    {
        "red" => new SKColor(0xB8, 0x3A, 0x2E), "green" => new SKColor(0x3E, 0x7A, 0x3A), "white" => SKColors.White,
        "blue" => new SKColor(0x2F, 0x5C, 0x9C), "black" => new SKColor(0x22, 0x22, 0x22), "gold" => new SKColor(0xC9, 0xA2, 0x27),
        "yellow" => new SKColor(0xE3, 0xC5, 0x2C), "silver" => new SKColor(0xB0, 0xB4, 0xB8), _ => null,
    };

    float DrawTable(SKCanvas canvas, CourseModel course, SKRect area, bool splitNines, float rowH = 15.5f, float size = 9.5f)
    {
        // The map's table shows the championship (longest) tees only, headed by their name when the Holes card or
        // the game gives one; the yardage book and hole data card carry every set.
        var (allNames, allYards) = TeeColumns(course);
        int back = allNames.Count - 1;
        bool backNamed = TeeSets.Known(course, _o.Holes?.Tees)[^1] is not null;
        var names = new List<string> { backNamed ? allNames[back] : "Yards" };
        int yards(Hole h, int _) => allYards(h, back);
        var holes = course.Holes;
        // A Name column only when the Holes card names at least one hole; it takes up to 60% of the table.
        string? NameOf(Hole h) => _o.Holes?.NameOf(h.Number);
        bool named = holes.Any(h => NameOf(h) is not null);

        float baseSize = size;

        float DrawBlock(IReadOnlyList<Hole> block, string totalLabel, SKRect r, bool grandTotal)
        {
            float y = r.Top, w = r.Width;
            // The tee columns are measured first, so headers and totals never touch; the name takes what is left
            // (up to 60%). When even a narrow name won't fit, the whole table shrinks: type, padding and the fixed
            // Hole and Par columns together.
            string widest = holes.Count == 0 ? "0" : Enumerable.Range(0, names.Count)
                .Select(i => holes.Sum(h => yards(h, i)).ToString("N0")).MaxBy(t => t.Length)!;
            float TeeNeed(float s, float k) => Math.Max(names.Max(n => Measure(n, s, _bodyBold) + (TeeColour(n) is null ? 0 : 11 * k)),
                Measure(widest, s, _bodyBold)) + 10 * k;
            float NameWant(float s) => !named ? 0 : Math.Max(Measure("Name", s, _bodyBold),
                holes.Select(NameOf).Where(n => n is not null).Max(n => Measure(n!, s, _italic))) + 12;
            float k = size / baseSize;
            while (size > 5f && (34 + 30 + (named ? 60 : 0)) * k + TeeNeed(size, k) * names.Count > w)
            {
                size -= 0.25f;
                k = size / baseSize;
                rowH = Math.Max(rowH - 0.4f, size * 1.35f);
            }
            float holeW = 34 * k, parW = 30 * k, pad = 6 * k, minName = named ? 60 * k : 0;
            float nameW = !named ? 0 : Math.Max(Math.Min(Math.Min(w * 0.6f, NameWant(size)), w - holeW - parW - TeeNeed(size, k) * names.Count), minName);
            float teeW = (w - holeW - nameW - parW) / names.Count;
            float ColRight(int i) => r.Left + holeW + nameW + teeW * (i + 1) - pad;
            float parRight = r.Right - 8 * k;
            int rows = block.Count + (grandTotal ? 3 : 2);
            using var line = Stroke(!_t.Flat ? _t.Ink : _t.MutedInk.WithAlpha(160), 0.7f);
            if (_t.Flat)
            {
                using var box = Fill(_t.Background);
                canvas.DrawRect(new SKRect(r.Left, y - 2, r.Right, y + rowH * rows + 7), box);
            }
            Text(canvas, "Hole", r.Left + 5 * k, y + rowH * 0.71f, size, _bodyBold, _t.Ink);
            if (named) Text(canvas, "Name", r.Left + holeW + 5 * k, y + rowH * 0.71f, size, _bodyBold, _t.Ink);
            for (int i = 0; i < names.Count; i++)
            {
                Text(canvas, names[i], ColRight(i), y + rowH * 0.71f, size, _bodyBold, _t.Ink, SKTextAlign.Right);
                if (TeeColour(names[i]) is { } tc)
                {
                    float tw = Measure(names[i], size, _bodyBold);
                    var dot = new SKPoint(ColRight(i) - tw - 6 * k, y + rowH * 0.48f);
                    using (var f = Fill(tc)) canvas.DrawCircle(dot, 3.2f * k, f);
                    using (var ring = Stroke(_t.Ink, 0.6f)) canvas.DrawCircle(dot, 3.2f * k, ring);
                }
            }
            Text(canvas, "Par", parRight, y + rowH * 0.71f, size, _bodyBold, _t.Ink, SKTextAlign.Right);
            y += rowH;
            canvas.DrawLine(r.Left, y - 2, r.Right, y - 2, line);

            void Row(string label, Func<int, int> yardsFor, int par, bool bold, string? name = null)
            {
                var face = bold ? _bodyBold : _body;
                Text(canvas, label, bold ? r.Left + 5 * k : r.Left + holeW / 2, y + rowH * 0.68f, size, face, _t.Ink, bold ? SKTextAlign.Left : SKTextAlign.Center);
                if (name is not null)
                {
                    // Shrink a long name to fit, then cut it.
                    float room = nameW - 10 * k, s = size;
                    while (s > size * 0.75f && Measure(name, s, _italic) > room) s -= 0.25f;
                    string fit = name;
                    while (fit.Length > 1 && Measure(fit, s, _italic) > room) fit = fit[..^2] + "…";
                    Text(canvas, fit, r.Left + holeW + 5 * k, y + rowH * 0.68f, s, _italic, _t.Ink);
                }
                for (int i = 0; i < names.Count; i++)
                    Text(canvas, yardsFor(i).ToString("N0"), ColRight(i), y + rowH * 0.68f, size, face, _t.Ink, SKTextAlign.Right);
                Text(canvas, par.ToString(), parRight, y + rowH * 0.68f, size, face, _t.Ink, SKTextAlign.Right);
                y += rowH;
            }
            foreach (var h in block) Row(h.Number.ToString(), i => yards(h, i), h.Par, false, NameOf(h));
            // Old-style figures and italics descend below the row, so the totals rule sits a little lower.
            canvas.DrawLine(r.Left, y + 1, r.Right, y + 1, line);
            y += 3;
            Row(totalLabel, i => block.Sum(h => yards(h, i)), block.Sum(h => h.Par), true);
            if (grandTotal) Row("Total", i => holes.Sum(h => yards(h, i)), holes.Sum(h => h.Par), true);

            using var frame = Stroke(!_t.Flat ? _t.Ink : _t.MutedInk, 0.9f);
            canvas.DrawRect(new SKRect(r.Left, r.Top - 2, r.Right, y + 2), frame);
            canvas.DrawLine(r.Left + holeW, r.Top - 2, r.Left + holeW, y + 2, line);
            if (named) canvas.DrawLine(r.Left + holeW + nameW, r.Top - 2, r.Left + holeW + nameW, y + 2, line);
            canvas.DrawLine(r.Right - parW, r.Top - 2, r.Right - parW, y + 2, line);
            return y;
        }

        var front = holes.Take(9).ToList();
        var backNine = holes.Skip(9).ToList();
        if (splitNines && backNine.Count > 0)
        {
            float half = (area.Width - 16) / 2;
            DrawBlock(front, "Out", new SKRect(area.Left, area.Top, area.Left + half, area.Top), false);
            return DrawBlock(backNine, "In", new SKRect(area.Right - half, area.Top, area.Right, area.Top), true);
        }
        float yEnd = DrawBlock(front, "Out", area, false);
        if (backNine.Count > 0)
            yEnd = DrawBlock(backNine, "In", new SKRect(area.Left, yEnd + 10, area.Right, yEnd + 10), true);
        return yEnd;
    }

    /// <summary>A 32-point engraved compass rose turned to game north, on a parchment disc.</summary>
    void DrawCompassRose(SKCanvas canvas, MapProjection p, SKPoint at, float r)
    {
        var d = p.MapDirection(MapProjection.North);
        float north = (float)(Math.Atan2(d.Y, d.X) * 180 / Math.PI + 90);
        canvas.Save();
        canvas.Translate(at);
        using var ring = Stroke(_t.Ink, 0.6f);
        ring.StrokeCap = SKStrokeCap.Butt;
        using (var disc = Fill(_t.Background)) canvas.DrawCircle(0, 0, r * 0.98f, disc);
        canvas.DrawCircle(0, 0, r * 0.98f, ring);
        canvas.DrawCircle(0, 0, r * 0.9f, ring);
        for (int i = 0; i < 32; i++)
        {
            float a = (float)(i * Math.PI / 16);
            float inner = i % 8 == 0 ? 0.8f : i % 4 == 0 ? 0.84f : 0.87f;
            canvas.DrawLine(r * inner * MathF.Sin(a), -r * inner * MathF.Cos(a), r * 0.9f * MathF.Sin(a), -r * 0.9f * MathF.Cos(a), ring);
        }
        canvas.RotateDegrees(north);
        using var dark = Fill(_t.Ink);
        using var light = Fill(_t.Background);
        using var edge = Stroke(_t.Ink, 0.4f);
        // Long cardinal points over short ordinal ones; each point half light, half dark.
        foreach (var (len, wid, deg) in new[] { (0.62f, 0.12f, 45f), (0.62f, 0.12f, 135f), (0.62f, 0.12f, 225f), (0.62f, 0.12f, 315f),
                                                (0.82f, 0.17f, 0f), (0.82f, 0.17f, 90f), (0.82f, 0.17f, 180f), (0.82f, 0.17f, 270f) })
        {
            canvas.Save();
            canvas.RotateDegrees(deg);
            using var left = new SKPath(); left.MoveTo(0, -r * len); left.LineTo(-r * wid, 0); left.LineTo(0, 0); left.Close();
            using var right = new SKPath(); right.MoveTo(0, -r * len); right.LineTo(r * wid, 0); right.LineTo(0, 0); right.Close();
            canvas.DrawPath(left, light);
            canvas.DrawPath(left, edge);
            canvas.DrawPath(right, dark);
            canvas.Restore();
        }
        Text(canvas, "N", 0, -r * 1.06f, r * 0.28f, _bodyBold, _t.Ink, SKTextAlign.Center);
        canvas.Restore();
    }

    void DrawScaleBar(SKCanvas canvas, MapProjection p, SKPoint at)
    {
        float hundred = (float)(100 * Yard * p.PointsPerMetre);
        // On the Illustrated landscape the bar sits on a parchment panel so trees and hachures don't swallow it.
        if (_t.Landscape)
        {
            var panel = new SKRect(at.X - 8, at.Y - 16, at.X + 2 * hundred + 40, at.Y + 8);
            using var bg = Fill(_t.Background);
            canvas.DrawRoundRect(panel, 3, 3, bg);
            using var edge = Stroke(_t.Ink, 0.5f);
            canvas.DrawRoundRect(panel, 3, 3, edge);
        }
        using var s = Stroke(_t.Ink, 0.9f);
        canvas.DrawLine(at.X, at.Y, at.X + 2 * hundred, at.Y, s);
        for (int i = 0; i <= 2; i++) canvas.DrawLine(at.X + i * hundred, at.Y - 3, at.X + i * hundred, at.Y + 3, s);
        Text(canvas, "0", at.X, at.Y - 6, 8, _body, _t.MutedInk, SKTextAlign.Center);
        Text(canvas, "100", at.X + hundred, at.Y - 6, 8, _body, _t.MutedInk, SKTextAlign.Center);
        Text(canvas, "200 yds", at.X + 2 * hundred + 4, at.Y + 3, 8, _body, _t.MutedInk);
    }

    void DrawFrame(SKCanvas canvas, SKSize page)
    {
        using var outer = Stroke(_t.Ink, 1.6f);
        using var inner = Stroke(_t.Ink, 0.6f);
        canvas.DrawRect(new SKRect(16, 16, page.Width - 16, page.Height - 16), outer);
        canvas.DrawRect(new SKRect(21, 21, page.Width - 21, page.Height - 21), inner);
    }

    // ───────────────────────────── primitives ─────────────────────────────

    static void Stipple(SKCanvas canvas, SKRectI bounds, SKColor colour, float spacing, float radius) =>
        Stipple(canvas, new SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom), colour, spacing, radius);

    /// <summary>Deterministic jittered dot field, composited only onto existing layer content.</summary>
    static void Stipple(SKCanvas canvas, SKRect bounds, SKColor colour, float spacing, float radius)
    {
        using var dot = new SKPaint { Color = colour, IsAntialias = true, BlendMode = SKBlendMode.SrcATop };
        var inv = canvas.TotalMatrix.TryInvert(out var m) ? m : SKMatrix.Identity;
        var r = inv.MapRect(bounds);
        uint seed = 2166136261;
        for (float y = r.Top; y < r.Bottom; y += spacing)
            for (float x = r.Left; x < r.Right; x += spacing)
            {
                seed = (seed ^ (uint)(x * 73856093) ^ (uint)(y * 19349663)) * 16777619;
                float jx = ((seed & 0xFF) / 255f - 0.5f) * spacing * 0.8f;
                float jy = (((seed >> 8) & 0xFF) / 255f - 0.5f) * spacing * 0.8f;
                canvas.DrawCircle(x + jx, y + jy, radius, dot);
            }
    }

    static void Hatch(SKCanvas canvas, SKRectI bounds, SKColor colour)
    {
        using var line = new SKPaint { Color = colour, IsAntialias = true, StrokeWidth = 0.5f, Style = SKPaintStyle.Stroke, BlendMode = SKBlendMode.SrcATop };
        var inv = canvas.TotalMatrix.TryInvert(out var m) ? m : SKMatrix.Identity;
        var r = inv.MapRect(new SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
        for (float x = r.Left - r.Height; x < r.Right; x += 4)
        {
            canvas.DrawLine(x, r.Bottom, x + r.Height, r.Top, line);
            canvas.DrawLine(x, r.Top, x + r.Height, r.Bottom, line);
        }
    }

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };

    static SKPaint Stroke(SKColor c, float w) => new()
    {
        Color = c, StrokeWidth = w, IsAntialias = true, Style = SKPaintStyle.Stroke,
        StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
    };

    static float Measure(string text, float size, SKTypeface face)
    {
        using var font = new SKFont(face, size);
        return font.MeasureText(text);
    }

    static void Text(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour,
        SKTextAlign align = SKTextAlign.Left, SKColor? halo = null, float tracking = 0)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        if (tracking > 0)
        {
            var widths = text.Select(ch => font.MeasureText(ch.ToString())).ToArray();
            float total = widths.Sum() + tracking * (text.Length - 1);
            float cx = align switch { SKTextAlign.Right => x - total, SKTextAlign.Center => x - total / 2, _ => x };
            using var p = new SKPaint { Color = colour, IsAntialias = true };
            for (int i = 0; i < text.Length; i++) { canvas.DrawText(text[i].ToString(), cx, y, SKTextAlign.Left, font, p); cx += widths[i] + tracking; }
            return;
        }
        if (halo is { } h)
        {
            using var hp = new SKPaint { Color = h, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = size * 0.3f, StrokeJoin = SKStrokeJoin.Round };
            canvas.DrawText(text, x, y, align, font, hp);
        }
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, paint);
    }
}

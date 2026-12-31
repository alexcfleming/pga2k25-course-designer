using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.YardageBook;

/// <summary>
/// One tall yardage-book page per hole in the Clubhouse style: the hole plays up the page over soft,
/// edgeless fills with illustrated relief (a hillshade wash and downhill hachures, fainter on the fairways),
/// planting in canopy masses, distance circles from the green (right-hand labels) and from the back tee
/// (left-hand labels), hazard carries as tee-yards over gold green-yards, fairway widths in gold-edged tags,
/// spot elevations relative to the green centre, and a footer with a deep green par disc, the tee sets and a
/// gold hole ring.
/// </summary>
public sealed class YardagePageRenderer : IDisposable
{
    public const float PageWidth = 425, PageHeight = 1100;   // 4.25 × 11 in at 100 units/in
    /// <summary>6.1.0: the profile band's height, between the map and the footer.</summary>
    public const float ProfileBandHeight = 78;
    public static readonly SKRect MapRect = new(14, 56, PageWidth - 14, PageHeight - 104 - ProfileBandHeight);
    /// <summary>The profile graph's own box (its labels sit around it, inside the band).</summary>
    public static readonly SKRect ProfileRect = new(46, MapRect.Bottom + 24, PageWidth - 18, MapRect.Bottom + ProfileBandHeight - 14);
    const double Yard = HoleAnalysis.Yard;

    // Clubhouse palette: soft fills, green only for turf, gold for yards to the green and the page's accents.
    static readonly SKColor Paper = SKColor.Parse("#ffffff");
    static readonly SKColor Ground = SKColor.Parse("#faf9f5");
    static readonly SKColor RoughFill = SKColor.Parse("#eef1e4");
    static readonly SKColor FairwayFill = SKColor.Parse("#e1ead0");
    static readonly SKColor FairwayEdge = SKColor.Parse("#cbd9b2");
    static readonly SKColor TeeFill = SKColor.Parse("#cfddb8");
    static readonly SKColor GreenFill = SKColor.Parse("#86b46e");
    static readonly SKColor GreenEdge = SKColor.Parse("#5d8a49");
    static readonly SKColor BunkerFill = SKColor.Parse("#f3ead3");
    static readonly SKColor BunkerEdge = SKColor.Parse("#d9c79b");
    static readonly SKColor WaterFill = SKColor.Parse("#d5e6ee");
    static readonly SKColor Canopy = SKColor.Parse("#a7c08c");
    static readonly SKColor ConiferCanopy = SKColor.Parse("#57785c");
    static readonly SKColor HazardFill = SKColor.Parse("#8e9a6a");
    static readonly SKColor HazardEdge = SKColor.Parse("#5e6a44");
    static readonly SKColor RockFill = SKColor.Parse("#c9c3b6");
    static readonly SKColor RockEdge = SKColor.Parse("#a9a293");
    static readonly SKColor PathColour = SKColor.Parse("#e4ddcb");
    static readonly SKColor ArcGreen = SKColor.Parse("#bdb7ac");
    static readonly SKColor PinArc = SKColor.Parse("#8f8676");
    static readonly SKColor ArcTee = SKColor.Parse("#d3cec4");
    static readonly SKColor Ink = SKColor.Parse("#23302a");
    static readonly SKColor Muted = SKColor.Parse("#6b6f68");
    static readonly SKColor TeeArcText = SKColor.Parse("#8a8e86");
    static readonly SKColor Gold = SKColor.Parse("#b07d2b");
    static readonly SKColor DeepGreen = SKColor.Parse("#23402f");
    static readonly SKColor Uphill = SKColor.Parse("#3f6b4a");
    static readonly SKColor Downhill = SKColor.Parse("#a65a2e");

    readonly YardageOptions _o;
    readonly SKTypeface _regular, _bold, _heavy;

    public YardagePageRenderer(YardageOptions options)
    {
        _o = options;
        (_regular, _bold, _heavy) = Faces();
    }

    /// <summary>The yardage book's three weights. Each caller owns, and disposes, its own.</summary>
    internal static (SKTypeface Regular, SKTypeface Bold, SKTypeface Heavy) Faces()
    {
        // Archivo, bundled next to the app (fonts/archivo) when present, else installed; Segoe UI or Arial otherwise.
        string fonts = Path.Combine(AppContext.BaseDirectory, "fonts", "archivo");
        SKTypeface? Bundled(string file) => File.Exists(Path.Combine(fonts, file)) ? SKTypeface.FromFile(Path.Combine(fonts, file)) : null;
        string family = new[] { "Archivo", "Segoe UI", "Arial" }
            .FirstOrDefault(f => string.Equals(SKTypeface.FromFamilyName(f)?.FamilyName, f, StringComparison.OrdinalIgnoreCase)) ?? SKTypeface.Default.FamilyName;
        return (Bundled("Archivo-Regular.ttf") ?? SKTypeface.FromFamilyName(family, SKFontStyle.Normal),
            Bundled("Archivo-Bold.ttf") ?? SKTypeface.FromFamilyName(family, SKFontStyle.Bold),
            Bundled("Archivo-ExtraBold.ttf") ?? SKTypeface.FromFamilyName(family, new SKFontStyle(SKFontStyleWeight.ExtraBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)));
    }

    public void Dispose() { _regular.Dispose(); _bold.Dispose(); _heavy.Dispose(); }

    public void Draw(SKCanvas canvas, string courseName, HoleAnalysis a)
    {
        canvas.Clear(Paper);
        var proj = DrawMap(canvas, a, MapRect, MapOrientation.PlayUp, new MapLayerOptions());

        using (var frame = Stroke(SKColor.Parse("#e6e2d8"), 0.6f)) canvas.DrawRect(MapRect, frame);
        if (a.Green3D is { } green) DrawGreenCard(canvas, green, GreenCardRect(proj, a));
        DrawHeader(canvas, courseName, a, proj);
        DrawProfile(canvas, a);
        DrawFooter(canvas, a);
    }

    // The map being drawn: the page's map box and play up the page, or another box and orientation (YardageMapLayer).
    SKRect _rect = MapRect;
    MapOrientation _orientation = MapOrientation.PlayUp;
    MapLayerOptions _layer = new();

    /// <summary>
    /// The map part of the page (surfaces, relief, planting, water, arcs, widths, spot heights, hazard
    /// numbers, green depth, tee labels, aim points) in <paramref name="rect"/>, play up the page or turned 90° clockwise
    /// so play runs left to right. Returns the projection used, for overlays.
    /// </summary>
    public MapProjection DrawMap(SKCanvas canvas, HoleAnalysis a, SKRect rect, MapOrientation orientation, MapLayerOptions options)
    {
        _rect = rect; _orientation = orientation; _layer = options;
        var proj = MapProjection.Fit(a.Window, rect, a.RotationDegrees + (orientation == MapOrientation.PlayRight ? -90 : 0), padding: options.Padding);
        float k = proj.PointsPerMetre;

        canvas.Save();
        canvas.ClipRect(rect);
        using (var g = Fill(Ground)) canvas.DrawRect(rect, g);

        FillAll(canvas, proj, a.Rough, RoughFill, null, a.Foreign);
        using var relief = Relief.Build(a, proj, rect);
        relief?.DrawShade(canvas, 1f);
        foreach (var r in a.Paths) { using var s = Stroke(PathColour, Math.Max(0.8f, (float)(r.Width * k))); using var path = proj.Path(r.Points, false); canvas.DrawPath(path, s); }
        FillAll(canvas, proj, a.Water, WaterFill, null);
        foreach (var body in a.WaterBodies)
        {
            // One path per body, even-odd, so islands stay dry.
            using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var shore in body) proj.AddPolyline(b, shore, true);
            using var path = b.Detach();
            using var f = Fill(WaterFill);
            canvas.DrawPath(path, f);
        }
        FillAll(canvas, proj, a.Fairways, FairwayFill, FairwayEdge, a.Foreign);
        FillAll(canvas, proj, a.Bunkers, BunkerFill, BunkerEdge, a.Foreign);

        // Relief over the fairways is the same ground, fainter, so the surfaces still read first. Greens get
        // none: their slopes are the greens book's job.
        using (var fairwayPath = Union(proj, a.Fairways.Where(f => !a.Foreign.Contains(f))))
        {
            canvas.Save();
            canvas.ClipPath(fairwayPath, antialias: true);
            relief?.DrawShade(canvas, 0.45f);
            relief?.DrawHachures(canvas, 0.35f);
            canvas.Restore();
        }

        // Background vegetation and rock: kept off this hole's fairways, tees and greens (a tee complex set
        // inside a rocky surround stays visible). In-play hazards are drawn on top, unclipped.
        using (var play = new SKPathBuilder())
        {
            foreach (var shape in a.Fairways.Concat(a.Greens).Where(f => !a.Foreign.Contains(f) && f.Count >= 3))
                proj.AddPolyline(play, shape, true);
            foreach (var t in a.TeeSets.Select(t => t.Tee).Distinct())
                play.AddCircle(proj.Map(t).X, proj.Map(t).Y, (float)(7 * k), SKPathDirection.Clockwise);
            using var playPath = play.Detach();
            canvas.Save();
            canvas.ClipPath(playPath, SKClipOperation.Difference, antialias: true);
            // Hachures run through the rough, under the planting.
            using (var wet = Union(proj, a.Water.Concat(a.WaterBodies.SelectMany(b => b)).Concat(a.Bunkers)))
            {
                canvas.Save();
                canvas.ClipPath(wet, SKClipOperation.Difference, antialias: true);
                relief?.DrawHachures(canvas, 1f);
                canvas.Restore();
            }
            DrawPlanting(canvas, proj, a);
            DrawMasses(canvas, proj, a.Outcrops.Where(m => !a.InPlay.Contains(m)), RockFill.WithAlpha(150), RockEdge.WithAlpha(150), 0.5f);
            canvas.Restore();
        }
        // In-play hazards (inside this hole's fairway) mix rock and scrub: a strong olive.
        DrawMasses(canvas, proj, a.Outcrops.Where(a.InPlay.Contains), HazardFill.WithAlpha(220), HazardEdge, 0.9f);
        // Walled water over everything drawn before it (surfaces drawn after the wall stay on top).
        Maps.WaterWall.Draw(canvas, a.WaterWalls, a.WaterWallOver, w => proj.Path(w, true), WaterFill, SKColor.Parse("#3d3f40"), SKColors.White, 1.0f);

        foreach (var t in a.TeeSets.Select(t => t.Tee).Distinct()) DrawTeePad(canvas, proj, t, a.Forward);
        FillAll(canvas, proj, a.Greens, GreenFill, GreenEdge, a.Foreign);

        DrawLineOfPlay(canvas, proj, a);

        DrawArcs(canvas, proj, a);
        if (options.Compact) DrawCompactLabels(canvas, proj, a, LayCompactLabels(proj, a, rect));
        else
        {
            DrawWidths(canvas, proj, a);
            if (options.SpotHeights) DrawSpots(canvas, proj, a);
            DrawBunkerLabels(canvas, proj, a);
        }
        DrawGreenDepth(canvas, proj, a);
        if (_layer.TeeNames) DrawTeeLabels(canvas, proj, a);
        if (!options.Compact) DrawAimPoints(canvas, proj, a);
        if (options.NorthArrow) DrawNorth(canvas, proj, new SKPoint(rect.Left + 18, rect.Top + 18));
        canvas.Restore();
        _rect = MapRect; _orientation = MapOrientation.PlayUp; _layer = new();
        return proj;
    }

    // ───────────────────────────── features ─────────────────────────────

    /// <summary>
    /// Fills shapes (edge first, so the union gets one outline). Shapes owned by another hole are
    /// drawn in a faded pass underneath, so the neighbour is visible but clearly not this hole.
    /// </summary>
    static void FillAll(SKCanvas canvas, MapProjection p, IEnumerable<List<Vec2>> shapes, SKColor fill, SKColor? edge,
        IReadOnlySet<List<Vec2>>? foreign = null)
    {
        var all = shapes.Where(s => s.Count >= 3).ToList();
        void Pass(IEnumerable<List<Vec2>> set, byte alpha)
        {
            var paths = set.Select(s => p.Path(s, true)).ToList();
            if (edge is { } e) { using var s = Stroke(e.WithAlpha((byte)(e.Alpha * alpha / 255)), 1.4f); foreach (var path in paths) canvas.DrawPath(path, s); }
            using var f = Fill(Blend(fill, alpha));
            foreach (var path in paths) canvas.DrawPath(path, f);
            foreach (var path in paths) path.Dispose();
        }
        Pass(all.Where(s => foreign?.Contains(s) == true), 95);
        Pass(all.Where(s => foreign?.Contains(s) != true), 255);
    }

    /// <summary>Fades a colour toward the ground tone (opaque, so overlaps don't darken).</summary>
    static SKColor Blend(SKColor c, byte alpha)
    {
        if (alpha == 255) return c;
        float t = alpha / 255f;
        byte Mix(byte a, byte g) => (byte)Math.Round(g + (a - g) * t);
        return new SKColor(Mix(c.Red, Ground.Red), Mix(c.Green, Ground.Green), Mix(c.Blue, Ground.Blue));
    }

    /// <summary>One path holding every shape (non-zero, so overlaps don't punch holes).</summary>
    static SKPath Union(MapProjection p, IEnumerable<List<Vec2>> shapes)
    {
        using var b = new SKPathBuilder();
        foreach (var s in shapes.Where(s => s.Count >= 3)) p.AddPolyline(b, s, true);
        return b.Detach();
    }

    /// <summary>
    /// Planting in canopy masses: the fused trees, bushes, scatter groups and planted areas in soft sage, with
    /// the placed conifers' crowns darker inside them.
    /// </summary>
    static void DrawPlanting(SKCanvas canvas, MapProjection p, HoleAnalysis a)
    {
        using var masses = Union(p, a.Vegetation.Where(l => !a.InPlay.Contains(l)));
        using (var f = Fill(Canopy)) canvas.DrawPath(masses, f);
        if (a.Conifers.Count == 0) return;
        canvas.Save();
        canvas.ClipPath(masses, antialias: true);
        using var dark = Fill(ConiferCanopy.WithAlpha(230));
        foreach (var d in a.Conifers) canvas.DrawCircle(p.Map(d.Centre), (float)(d.Radius * p.PointsPerMetre), dark);
        canvas.Restore();
    }

    static void DrawMasses(SKCanvas canvas, MapProjection p, IEnumerable<List<Vec2>> loops, SKColor fill, SKColor edge, float edgeWidth)
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (var loop in loops.Where(l => l.Count >= 3)) p.AddPolyline(b, loop, true);
        using var path = b.Detach();
        using (var f = Fill(fill)) canvas.DrawPath(path, f);
        using (var s = Stroke(edge, edgeWidth)) canvas.DrawPath(path, s);
    }

    /// <summary>Faint dashed line of play: back tee → aim points → green.</summary>
    static void DrawLineOfPlay(SKCanvas canvas, MapProjection p, HoleAnalysis a)
    {
        using var s = Stroke(Gold.WithAlpha(200), 1f);
        s.PathEffect = SKPathEffect.CreateDash([3f, 2.5f], 0);
        using var path = p.Path(a.Route, false);
        canvas.DrawPath(path, s);
    }

    void DrawAimPoints(SKCanvas canvas, MapProjection p, HoleAnalysis a)
    {
        foreach (var aim in a.AimPoints) DrawAimPoint(canvas, p, aim);
    }

    void DrawAimPoint(SKCanvas canvas, MapProjection p, AimPoint aim, bool? onRight = null)
    {
        var c = p.Map(aim.Point);
        using (var f = Fill(SKColors.White)) canvas.DrawCircle(c, 4.2f, f);
        using (var s = Stroke(Ink, 1.1f)) canvas.DrawCircle(c, 4.2f, s);
        using (var d = Fill(Ink)) canvas.DrawCircle(c, 1.4f, d);
        var (x, align, _) = AimLabel(aim, c, onRight);
        Label(canvas, aim.FromTeeYards.ToString(), x, c.Y - 1, 10.5f, _bold, Ink, align, halo: true);
        Label(canvas, aim.ToGreenYards.ToString(), x, c.Y + 10, 9.5f, _bold, Gold, align, halo: true);
    }

    /// <summary>
    /// Where an aim point's two numbers go: on the side with more room. Returns the text anchor, its alignment,
    /// and the box the marker and both numbers cover, which width tags keep clear of.
    /// </summary>
    (float X, SKTextAlign Align, SKRect Box) AimLabel(AimPoint aim, SKPoint c, bool? onRight = null)
    {
        bool right = onRight ?? c.X < _rect.MidX;
        float x = c.X + (right ? 8 : -8);
        float w = Math.Max(Measure(aim.FromTeeYards.ToString(), 10.5f, _bold), Measure(aim.ToGreenYards.ToString(), 9.5f, _bold));
        var box = right ? new SKRect(c.X - 6, c.Y - 10, x + w + 2, c.Y + 13) : new SKRect(x - w - 2, c.Y - 10, c.X + 6, c.Y + 13);
        return (x, right ? SKTextAlign.Left : SKTextAlign.Right, box);
    }

    static void DrawTeePad(SKCanvas canvas, MapProjection p, Vec2 tee, Vec2 fwd)
    {
        float k = p.PointsPerMetre;
        var c = p.Map(tee);
        var d = p.MapDirection(fwd);
        float angle = (float)(Math.Atan2(d.Y, d.X) * 180 / Math.PI) + 90;
        float len = Math.Max(4f, 10 * k), wid = Math.Max(3f, 6 * k);
        canvas.Save();
        canvas.Translate(c.X, c.Y);
        canvas.RotateDegrees(angle);
        var rect = new SKRect(-wid / 2, -len / 2, wid / 2, len / 2);
        using (var f = Fill(TeeFill)) canvas.DrawRoundRect(rect, 3f, 3f, f);
        using (var s = Stroke(FairwayEdge, 0.8f)) canvas.DrawRoundRect(rect, 3f, 3f, s);
        canvas.Restore();
    }

    /// <summary>Distance arcs: from the green centre (labels on the right) and from the back tee (labels on the left).</summary>
    void DrawArcs(SKCanvas canvas, MapProjection p, HoleAnalysis a)
    {
        float k = p.PointsPerMetre;
        int hole = a.LengthYards;
        var green = p.Map(a.Green);
        var tee = p.Map(a.BackTee);
        using var gs = Stroke(ArcGreen, 0.8f);
        using var ts = Stroke(ArcTee, 0.7f);
        ts.PathEffect = SKPathEffect.CreateDash([5f, 4f], 0);

        var box = _rect;
        bool right = _orientation == MapOrientation.PlayRight;
        if (_o.PinArcs)
        {
            // Across the hole only, from the pin, labelled at the end on the player's right.
            var pin = p.Map(a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green);
            float upy = (float)(Yard * k);
            using var arc = Stroke(PinArc, 1.0f);
            arc.PathEffect = SKPathEffect.CreateDash([6f, 4f], 0);
            // The page's other numbers (bunker carries, widths, aim points): a label slides out along its arc past them, or is left off.
            var busy = a.BunkerLabels.Select(l => p.Map(l.Point)).Concat(a.Widths.Select(w => p.Map(w.Centre))).Concat(a.AimPoints.Select(x => p.Map(x.Point))).ToList();
            foreach (int y in PinArcs.Radii(Vec2.Distance(a.BackTee, a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green) / Yard))
            {
                PinArcs.Draw(canvas, pin, tee, upy, y, arc);
                var (end, outward) = PinArcs.LabelEnd(pin, tee, upy, y);
                foreach (float d in new[] { 9f, 22f, 35f })
                {
                    var at = new SKPoint(end.X + outward.X * d, end.Y + outward.Y * d);
                    if (!box.Contains(at.X, at.Y) || busy.Any(q => Math.Abs(q.X - at.X) < 26 && Math.Abs(q.Y - at.Y) < 16)) continue;
                    Label(canvas, y.ToString(), at.X, at.Y + 3.5f, 8.5f, _bold, Gold, SKTextAlign.Center, halo: true);
                    break;
                }
            }
        }
        else for (int y = 50; y <= hole - 25; y += 25)
        {
            float r = (float)(y * Yard * k);
            DrawVisibleArc(canvas, green, r, gs);
            if (right)
            {
                // Play left to right: label where the arc meets the top edge, on the tee side of the green.
                float ly = box.Top + 10, dy = ly - green.Y;
                if (Math.Abs(dy) < r && green.X - MathF.Sqrt(r * r - dy * dy) is var xx && xx > box.Left + 10 && xx < box.Right - 10)
                    Label(canvas, y.ToString(), xx, ly + 3.5f, 8.5f, _bold, Gold, SKTextAlign.Center, halo: true);
                continue;
            }
            // Label where the arc meets the right edge, below the green.
            float x = box.Right - 13, dx = x - green.X;
            if (Math.Abs(dx) < r && green.Y + MathF.Sqrt(r * r - dx * dx) is var yy && yy < box.Bottom - 8 && yy > box.Top + 8)
                Label(canvas, y.ToString(), x, yy + 3.5f, 8.5f, _bold, Gold, SKTextAlign.Center, halo: true);
        }
        if (!_layer.TeeArcs) return;
        for (int y = 150; y <= hole - 40; y += 25)
        {
            float r = (float)(y * Yard * k);
            DrawVisibleArc(canvas, tee, r, ts);
            if (right)
            {
                // Play left to right: label where the arc meets the bottom edge, on the green side of the tee.
                float ly = box.Bottom - 10, dy = ly - tee.Y;
                if (Math.Abs(dy) < r && tee.X + MathF.Sqrt(r * r - dy * dy) is var xx && xx > box.Left + 10 && xx < box.Right - 10)
                    Label(canvas, y.ToString(), xx, ly + 3.5f, 8.5f, _bold, TeeArcText, SKTextAlign.Center, halo: true);
                continue;
            }
            float x = box.Left + 13, dx = x - tee.X;
            if (Math.Abs(dx) < r && tee.Y - MathF.Sqrt(r * r - dx * dx) is var yy && yy > box.Top + 8 && yy < box.Bottom - 8)
                Label(canvas, y.ToString(), x, yy + 3.5f, 8.5f, _bold, TeeArcText, SKTextAlign.Center, halo: true);
        }
    }

    /// <summary>
    /// Strokes only the parts of a circle that fall inside the map. A distance arc can be many times the
    /// page's size; drawn whole (and dashed) it would put hundreds of invisible segments into the PDF.
    /// </summary>
    void DrawVisibleArc(SKCanvas canvas, SKPoint c, float r, SKPaint paint)
    {
        var box = _rect;
        box.Inflate(4, 4);
        const int Steps = 720;
        bool Inside(int i)
        {
            double t = i * 2 * Math.PI / Steps;
            return box.Contains(c.X + r * (float)Math.Cos(t), c.Y + r * (float)Math.Sin(t));
        }
        var inside = Enumerable.Range(0, Steps).Select(Inside).ToArray();
        if (inside.All(x => x)) { canvas.DrawCircle(c, r, paint); return; }
        if (!inside.Any(x => x)) return;
        int start = Array.FindIndex(inside, x => !x);   // begin scanning just after an outside sample
        using var b = new SKPathBuilder();
        var oval = new SKRect(c.X - r, c.Y - r, c.X + r, c.Y + r);
        for (int n = 0; n < Steps; n++)
        {
            int i = (start + n) % Steps;
            if (!inside[i]) continue;
            int run = 0;
            while (n + run < Steps && inside[(start + n + run) % Steps]) run++;
            // Pad one step each side so the arc reaches the clip edge.
            b.AddArc(oval, (i - 1) * 360f / Steps, (run + 1) * 360f / Steps);
            n += run;
        }
        using var path = b.Detach();
        canvas.DrawPath(path, paint);
    }

    void DrawWidths(SKCanvas canvas, MapProjection p, HoleAnalysis a)
    {
        foreach (var w in a.Widths)
        {
            SKPoint l = p.Map(w.Left), r = p.Map(w.Right);
            DrawWidthLine(canvas, l, r);
            var u = new SKPoint(r.X - l.X, r.Y - l.Y);
            float len = MathF.Max(u.Length, 1e-3f);
            // The tag sits mid-fairway unless an aim point's marker or numbers are there: then it slides along its
            // line to the nearest clear spot (Sagan-Khushun hole 12's dogleg aim sits on the 300 yd width).
            var c = p.Map(w.Centre);
            var busy = a.AimPoints.Select(x => AimLabel(x, p.Map(x.Point)).Box).ToList();
            float half = TagWidth(w.Yards.ToString()) / 2 + 2;
            bool Clear(SKPoint at) => !busy.Any(b => b.IntersectsWith(new SKRect(at.X - half, at.Y - 9, at.X + half, at.Y + 9)));
            var dir = new SKPoint(u.X / len, u.Y / len);
            if (!Clear(c))
                for (float step = 4; step < len / 2; step += 4)
                {
                    var ahead = new SKPoint(c.X + dir.X * step, c.Y + dir.Y * step);
                    var back = new SKPoint(c.X - dir.X * step, c.Y - dir.Y * step);
                    if (Clear(ahead)) { c = ahead; break; }
                    if (Clear(back)) { c = back; break; }
                }
            Tag(canvas, w.Yards.ToString(), c);
        }
    }

    /// <summary>A width's line across the fairway, with a tick across each end.</summary>
    static void DrawWidthLine(SKCanvas canvas, SKPoint l, SKPoint r)
    {
        using var line = Stroke(Ink.WithAlpha(200), 0.7f);
        canvas.DrawLine(l, r, line);
        var u = new SKPoint(r.X - l.X, r.Y - l.Y);
        float len = MathF.Max(u.Length, 1e-3f);
        var n = new SKPoint(-u.Y / len * 3, u.X / len * 3);
        canvas.DrawLine(l.X - n.X, l.Y - n.Y, l.X + n.X, l.Y + n.Y, line);
        canvas.DrawLine(r.X - n.X, r.Y - n.Y, r.X + n.X, r.Y + n.Y, line);
    }

    void DrawSpots(SKCanvas canvas, MapProjection p, HoleAnalysis a)
    {
        // Labels that take priority over a spot height sitting in the same place.
        var busy = a.AimPoints.Select(x => p.Map(x.Point)).Concat(a.BunkerLabels.Select(x => p.Map(x.Point)))
            .Concat(a.Widths.Select(x => p.Map(x.Centre))).ToList();
        var tees = a.TeeSets.Select(t => p.Map(t.Tee)).ToList();   // tee labels already carry the elevation
        foreach (var s in a.Spots)
        {
            int ft = (int)Math.Round(s.Feet);
            var c = p.Map(s.Point);
            if (busy.Any(q => Math.Abs(q.X - (c.X - 16)) < 30 && Math.Abs(q.Y - c.Y) < 20)) continue;
            if (tees.Any(q => SKPoint.Distance(q, c) < 28)) continue;
            string text = SpotText(s);
            var colour = ft == 0 ? Muted : ft > 0 ? Uphill : Downhill;
            Label(canvas, text, c.X - 16, c.Y + 3, 9, _bold, colour, SKTextAlign.Center, halo: true);
        }
    }

    void DrawBunkerLabels(SKCanvas canvas, MapProjection p, HoleAnalysis a)
    {
        var placed = new List<SKPoint>();
        var axisX = (p.Map(a.BackTee).X + p.Map(a.Green).X) / 2;
        foreach (var b in a.BunkerLabels.OrderBy(b => b.FromTeeYards))
        {
            var c = p.Map(b.Point);
            // Text sits on the outside of the bunker, away from the line of play.
            bool right = c.X >= axisX;
            // Flip to the other side if the text would run off the map.
            float textW = Measure(Math.Max(b.FromTeeYards, b.ToGreenYards).ToString(), 10.5f, _bold) + 8;
            if (right && c.X + textW > _rect.Right - 4) right = false;
            else if (!right && c.X - textW < _rect.Left + 4) right = true;
            var anchor = new SKPoint(c.X + (right ? 5 : -5), Math.Clamp(c.Y, _rect.Top + 12, _rect.Bottom - 12));
            if (placed.Any(q => SKPoint.Distance(q, anchor) < 24)) continue;
            placed.Add(anchor);
            using (var dot = Fill(Ink)) canvas.DrawCircle(c, 1.8f, dot);
            var align = right ? SKTextAlign.Left : SKTextAlign.Right;
            Label(canvas, b.FromTeeYards.ToString(), anchor.X, anchor.Y - 1, 10.5f, _bold, Ink, align, halo: true);
            Label(canvas, b.ToGreenYards.ToString(), anchor.X, anchor.Y + 10, 9.5f, _bold, Gold, align, halo: true);
        }
    }

    // ───────────────────────────── labels on a small map ─────────────────────────────

    /// <summary>An aim point this close to the green is the green, as far as a small map goes.</summary>
    const int CompactAimYards = 20;

    /// <summary>
    /// The small map's numbers, each given a place clear of those before it: aim points where they stand, then hazard
    /// numbers (beside their hazard, then pushed out, up or down from it with a thread back), then width tags sliding along their
    /// line, then spot heights. A width or spot height with nowhere clear is left off; so is a hazard only when another
    /// hazard's numbers are in its way.
    /// </summary>
    public IReadOnlyList<CompactLabel> LayCompactLabels(MapProjection p, HoleAnalysis a, SKRect rect)
    {
        _rect = rect;
        var laid = new List<CompactLabel>();
        // The green's depth and the tee labels keep their places, and nothing is laid over them.
        var green = p.Map(a.Green);
        var taken = new List<SKRect> { new(green.X - 11, green.Y - 10, green.X + 11, green.Y + 10) };
        foreach (var (tee, at) in TeeLabelPlaces(p, a.TeeSets, rect.Bottom - 4)) taken.Add(new SKRect(at.X - 2, at.Y - 8, at.X + Measure(tee.Name, 8.5f, _bold) + 24, at.Y + 3));
        bool Clear(SKRect r) => !taken.Any(b => b.IntersectsWith(r)) && !laid.Any(l => l.Box.IntersectsWith(r));

        var hazards = a.BunkerLabels.Select(b => p.Map(b.Point)).ToList();
        for (int i = 0; i < a.AimPoints.Count; i++)
        {
            if (a.AimPoints[i].ToGreenYards < CompactAimYards) continue;
            var c = p.Map(a.AimPoints[i].Point);
            // The side with more room, unless a hazard's own dot is under the numbers there.
            bool roomy = c.X < rect.MidX;
            var sides = new[] { roomy, !roomy }.Select(right => new CompactLabel(CompactLabelKind.Aim, i, c, AimLabel(a.AimPoints[i], c, right).Box, right)).Where(l => Clear(l.Box)).ToList();
            if ((sides.FirstOrDefault(l => !hazards.Any(l.Box.Contains)) ?? sides.FirstOrDefault()) is { } side) laid.Add(side);
        }

        float axis = (p.Map(a.BackTee).X + green.X) / 2;
        foreach (var (b, i) in a.BunkerLabels.Select((b, i) => (b, i)).OrderBy(x => x.b.FromTeeYards))
        {
            var c = p.Map(b.Point);
            float w = Math.Max(Measure(b.FromTeeYards.ToString(), 10.5f, _bold), Measure(b.ToGreenYards.ToString(), 9.5f, _bold));
            CompactLabel At(bool right, float push, float down)
            {
                float x = c.X + (right ? 5 + push : -5 - push), y = Math.Clamp(c.Y + down, rect.Top + 12, rect.Bottom - 12);
                return new(CompactLabelKind.Hazard, i, new SKPoint(x, y), new SKRect(right ? x - 1 : x - w - 4, y - 10, right ? x + w + 4 : x + 1, y + 11), right);
            }
            bool outer = c.X >= axis;
            // Nearest its hazard first, the outer side before the inner.
            var places = (from push in new[] { 0f, 8, 16, 24, 32 } from down in new[] { 0f, -10, 10, -20, 20 } from right in new[] { outer, !outer }
                          orderby push + Math.Abs(down) * 1.2 select At(right, push, down))
                .Where(l => l.Box.Left > rect.Left + 3 && l.Box.Right < rect.Right - 3).ToList();
            if (places.FirstOrDefault(l => Clear(l.Box)) is { } place) laid.Add(place);
            else if (places.FirstOrDefault(l => !laid.Any(q => q.Kind == CompactLabelKind.Hazard && q.Box.IntersectsWith(l.Box))) is { } crowded) laid.Add(crowded);
        }

        for (int i = 0; i < a.Widths.Count; i++)
        {
            SKPoint l = p.Map(a.Widths[i].Left), r = p.Map(a.Widths[i].Right), c = p.Map(a.Widths[i].Centre);
            float len = Math.Max(SKPoint.Distance(l, r), 1e-3f), half = TagWidth(a.Widths[i].Yards.ToString()) / 2 + 1;
            var dir = new SKPoint((r.X - l.X) / len, (r.Y - l.Y) / len);
            for (float step = 0; step < len / 2 + 2 * half; step += 3)
            {
                var at = new[] { step, -step }.Select(s => new SKPoint(c.X + dir.X * s, c.Y + dir.Y * s))
                    .Select(q => new CompactLabel(CompactLabelKind.Width, i, q, new SKRect(q.X - half, q.Y - 8, q.X + half, q.Y + 8))).FirstOrDefault(q => Clear(q.Box));
                if (at is null) continue;
                laid.Add(at);
                break;
            }
        }

        for (int i = 0; i < a.Spots.Count; i++)
        {
            var c = p.Map(a.Spots[i].Point);
            float half = Measure(SpotText(a.Spots[i]), 9, _bold) / 2 + 1;
            var box = new SKRect(c.X - 16 - half, c.Y - 5, c.X - 16 + half, c.Y + 5);
            if (Clear(box)) laid.Add(new(CompactLabelKind.Spot, i, new SKPoint(c.X - 16, c.Y), box));
        }
        return laid;
    }

    static string SpotText(SpotElevation s) => (int)Math.Round(s.Feet) switch { 0 => "-0-", > 0 and var up => $"+{up}", var down => down.ToString() };

    void DrawCompactLabels(SKCanvas canvas, MapProjection p, HoleAnalysis a, IReadOnlyList<CompactLabel> labels)
    {
        foreach (var l in labels.Where(l => l.Kind == CompactLabelKind.Width))
        {
            var w = a.Widths[l.Index];
            DrawWidthLine(canvas, p.Map(w.Left), p.Map(w.Right));
            Tag(canvas, w.Yards.ToString(), l.At);
        }
        foreach (var l in labels)
        {
            switch (l.Kind)
            {
                case CompactLabelKind.Aim: DrawAimPoint(canvas, p, a.AimPoints[l.Index], l.Right); break;
                case CompactLabelKind.Hazard:
                    var (b, dot) = (a.BunkerLabels[l.Index], p.Map(a.BunkerLabels[l.Index].Point));
                    // Numbers pushed well away from their hazard keep a thread back to it.
                    if (Math.Abs(l.At.X - dot.X) > 9 || Math.Abs(l.At.Y - dot.Y) > 12) { using var thread = Stroke(Ink.WithAlpha(150), 0.6f); canvas.DrawLine(dot, l.At, thread); }
                    using (var f = Fill(Ink)) canvas.DrawCircle(dot, 1.8f, f);
                    var align = l.Right ? SKTextAlign.Left : SKTextAlign.Right;
                    Label(canvas, b.FromTeeYards.ToString(), l.At.X, l.At.Y - 1, 10.5f, _bold, Ink, align, halo: true);
                    Label(canvas, b.ToGreenYards.ToString(), l.At.X, l.At.Y + 10, 9.5f, _bold, Gold, align, halo: true);
                    break;
                case CompactLabelKind.Spot:
                    int ft = (int)Math.Round(a.Spots[l.Index].Feet);
                    Label(canvas, SpotText(a.Spots[l.Index]), l.At.X, l.At.Y + 3, 9, _bold, ft == 0 ? Muted : ft > 0 ? Uphill : Downhill, SKTextAlign.Center, halo: true);
                    break;
            }
        }
    }

    void DrawGreenDepth(SKCanvas canvas, MapProjection p, HoleAnalysis a)
    {
        if (a.GreenDepthYards <= 0) return;
        var c = p.Map(a.Green);
        using var b = new SKPathBuilder();
        b.MoveTo(c.X, c.Y - 10); b.LineTo(c.X + 11, c.Y); b.LineTo(c.X, c.Y + 10); b.LineTo(c.X - 11, c.Y); b.Close();
        using var diamond = b.Detach();
        using (var f = Fill(SKColors.White)) canvas.DrawPath(diamond, f);
        using (var s = Stroke(Gold, 1.2f)) canvas.DrawPath(diamond, s);
        Label(canvas, a.GreenDepthYards.ToString(), c.X, c.Y + 3.2f, 8.5f, _bold, Ink, SKTextAlign.Center);
    }

    /// <summary>Each tee's label beside it, stacked downward where tees stand close; the stack moves up to end by <paramref name="floor"/>.</summary>
    public static IReadOnlyList<(TeeSet Tee, SKPoint At)> TeeLabelPlaces(MapProjection p, IReadOnlyList<TeeSet> tees, float floor)
    {
        var placed = new List<(TeeSet Tee, SKPoint At)>();
        foreach (var t in tees.GroupBy(t => t.Tee).Select(g => g.Last()))
        {
            var c = p.Map(t.Tee);
            var at = new SKPoint(c.X + 10, c.Y + 3);
            while (placed.Any(q => Math.Abs(q.At.Y - at.Y) < 11 && Math.Abs(q.At.X - at.X) < 60)) at.Y += 11;
            placed.Add((t, at));
        }
        float over = Math.Max(0, placed.Max(q => q.At.Y) - floor);
        return placed.Select(q => (q.Tee, new SKPoint(q.At.X, q.At.Y - over))).ToList();
    }

    void DrawTeeLabels(SKCanvas canvas, MapProjection p, HoleAnalysis a)
    {
        foreach (var (t, at) in TeeLabelPlaces(p, a.TeeSets, _layer.Compact ? _rect.Bottom - 4 : float.MaxValue))
        {
            int ft = (int)Math.Round(t.ElevationFt);
            Label(canvas, t.Name, at.X, at.Y, 8.5f, _bold, Ink, SKTextAlign.Left, halo: true);
            float w = Measure(t.Name + " ", 8.5f, _bold);
            Label(canvas, ft == 0 ? "0" : ft > 0 ? $"+{ft}" : ft.ToString(), at.X + w, at.Y, 8.5f, _bold,
                ft < 0 ? Downhill : ft > 0 ? Uphill : Muted, SKTextAlign.Left, halo: true);
        }
    }

    // ───────────────────────────── page furniture ─────────────────────────────

    void DrawHeader(SKCanvas canvas, string courseName, HoleAnalysis a, MapProjection p)
    {
        using (var rule = Fill(Gold)) canvas.DrawRect(MapRect.Left, 8, MapRect.Width, 2.6f, rule);
        string name = _o.Holes?.NameOf(a.Hole.Number) is { } holeName ? $"  ·  {holeName}" : "";
        string holeLine = $"Hole {a.Hole.Number}{name}  ·  Par {a.Hole.Par}  ·  {a.LengthYards} yds";
        if (_o.Logos?.Get(LogoKind.Mark, LogoTone.Colour) is { } mark)
            DrawLogoHeader(canvas, courseName, holeLine, mark.Image);
        else
        {
            Label(canvas, courseName, MapRect.Left, 31, 15.5f, _heavy, DeepGreen);
            Label(canvas, holeLine, MapRect.Left, 46, 9.5f, _regular, Muted);
        }

        // North arrow, top right.
        DrawNorth(canvas, p, new SKPoint(PageWidth - 30, 33));
    }

    void DrawNorth(SKCanvas canvas, MapProjection p, SKPoint at)
    {
        var d = p.MapDirection(MapProjection.North);
        var tip = new SKPoint(at.X + d.X * 9, at.Y + d.Y * 9);
        var tail = new SKPoint(at.X - d.X * 9, at.Y - d.Y * 9);
        using (var s = Stroke(DeepGreen, 1.1f)) canvas.DrawLine(tail, tip, s);
        var n = new SKPoint(-d.Y, d.X);
        using var b = new SKPathBuilder();
        b.MoveTo(tip);
        b.LineTo(tip.X - d.X * 5 + n.X * 3, tip.Y - d.Y * 5 + n.Y * 3);
        b.LineTo(tip.X - d.X * 5 - n.X * 3, tip.Y - d.Y * 5 - n.Y * 3);
        b.Close();
        using var head = b.Detach();
        using (var f = Fill(DeepGreen)) canvas.DrawPath(head, f);
        Label(canvas, "N", tip.X + d.X * 7, tip.Y + d.Y * 7 + 3, 7.5f, _bold, DeepGreen, SKTextAlign.Center);
    }

    /// <summary>
    /// With a course logo, the header is one line: the colour mark, the course name in spaced capitals, a gold divider,
    /// then the hole line. The name and hole line shrink together if the course name is long.
    /// </summary>
    void DrawLogoHeader(SKCanvas canvas, string courseName, string holeLine, SKImage mark)
    {
        const float markSize = 32, baseline = 37, right = PageWidth - 52;   // clear of the north arrow
        var at = GreensBook.CourseLogoArt.Draw(canvas, mark, new SKRect(MapRect.Left, 15, MapRect.Left + markSize, 15 + markSize));
        string caps = courseName.ToUpperInvariant();
        float nameSize = 12, lineSize = 10.5f, tracking = 1.8f;
        float Width(float k) => Spaced(caps, nameSize * k, tracking * k) + 18 * k + Measure(holeLine, lineSize * k, _regular);
        float k = Math.Min(1, (right - at.Right - 10) / Width(1));
        float x = at.Right + 10;
        x += DrawSpaced(canvas, caps, x, baseline, nameSize * k, tracking * k, Ink) + 9 * k;
        using (var divider = Stroke(Gold, 0.8f)) canvas.DrawLine(x, baseline - 13, x, baseline + 4, divider);
        Label(canvas, holeLine, x + 9 * k, baseline, lineSize * k, _regular, Muted);
    }

    float Spaced(string text, float size, float tracking)
    {
        using var font = new SKFont(_regular, size);
        return text.Sum(ch => font.MeasureText(ch.ToString())) + tracking * Math.Max(0, text.Length - 1);
    }

    /// <summary>Text in letter-spaced capitals; returns its width.</summary>
    float DrawSpaced(SKCanvas canvas, string text, float x, float y, float size, float tracking, SKColor colour)
    {
        using var font = new SKFont(_regular, size) { Subpixel = true };
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        float start = x;
        foreach (char ch in text)
        {
            canvas.DrawText(ch.ToString(), x, y, SKTextAlign.Left, font, paint);
            x += font.MeasureText(ch.ToString()) + tracking;
        }
        return x - tracking - start;
    }

    void DrawFooter(SKCanvas canvas, HoleAnalysis a)
    {
        float top = MapRect.Bottom + ProfileBandHeight + 12;
        // Par / length badge.
        var badge = new SKPoint(40, top + 32);
        using (var f = Fill(DeepGreen)) canvas.DrawCircle(badge, 24, f);
        Label(canvas, $"Par {a.Hole.Par}", badge.X, badge.Y - 3, 9.5f, _bold, SKColors.White, SKTextAlign.Center);
        Label(canvas, a.LengthYards.ToString(), badge.X, badge.Y + 10, 11, _bold, SKColors.White, SKTextAlign.Center);

        // Tee sets: name / yards / elevation change to the green (+ = plays uphill).
        float x0 = 78, colW = Math.Min(62, (PageWidth - 78 - 70) / Math.Max(1, a.TeeSets.Count));
        Label(canvas, "Tee", x0, top + 14, 8, _regular, Muted);
        Label(canvas, "Yards", x0, top + 30, 8, _regular, Muted);
        Label(canvas, "Elev.", x0, top + 46, 8, _regular, Muted);
        for (int i = 0; i < a.TeeSets.Count; i++)
        {
            var t = a.TeeSets[i];
            float cx = x0 + 42 + i * colW;
            int rise = -(int)Math.Round(t.ElevationFt);   // green minus tee
            Label(canvas, t.Name, cx, top + 14, 9, _bold, Ink, SKTextAlign.Center);
            Label(canvas, t.Yards.ToString(), cx, top + 30, 9.5f, _bold, Ink, SKTextAlign.Center);
            Label(canvas, rise == 0 ? "0" : rise > 0 ? $"+{rise}'" : $"{rise}'", cx, top + 46, 9, _bold, Gold, SKTextAlign.Center);
        }
        Label(canvas, $"Green {a.GreenDepthYards} deep  ·  front {a.GreenFrontYards}  ·  back {a.GreenBackYards}", x0, top + 64, 8, _regular, Muted);
        Label(canvas, "Dark = yds from back tee · gold = yds to green centre · spot heights ft vs green", x0, top + 76, 7, _regular, Muted);
        // Designer credit bottom right (blank by default), with the Studio note under it.
        if (!string.IsNullOrWhiteSpace(_o.Credit))
            Label(canvas, _o.Credit, PageWidth - 16, top + 64, 7.5f, _bold, DeepGreen, SKTextAlign.Right);
        Label(canvas, Attribution.Text, PageWidth - 16, top + 87, 6, _regular, Muted, SKTextAlign.Right);

        // Hole number in a gold ring.
        var hn = new SKPoint(PageWidth - 34, top + 32);
        using (var f = Fill(SKColors.White)) canvas.DrawCircle(hn, 20, f);
        using (var s = Stroke(Gold, 1.6f)) canvas.DrawCircle(hn, 20, s);
        Label(canvas, a.Hole.Number.ToString(), hn.X, hn.Y + 7, 20, _bold, Gold, SKTextAlign.Center);
    }

    // ───────────────────────────── profile (6.1.0) ─────────────────────────────

    /// <summary>Yards along the profile where it is labelled: the landing distances a yardage book reads off.</summary>
    static readonly int[] ProfileMarks = [250, 300, 400, 500];

    /// <summary>
    /// The hole's height along the line of play under the map, in feet against the green like the page's spot heights,
    /// yards from the back tee across. Gold dots label the height at the tee and at 250, 300, 400 and 500 yds where the
    /// hole reaches them, short of the green.
    /// </summary>
    void DrawProfile(SKCanvas canvas, HoleAnalysis a)
    {
        var box = ProfileRect;
        var fromTee = HoleProfile.Of(a);
        Label(canvas, "Profile  ·  ft vs green along the line of play  ·  yds from back tee", box.Left - 32, box.Top - 10, 7.5f, _bold, DeepGreen);
        if (fromTee.Count < 2) { Label(canvas, "No heights: the course has no terrain model.", box.Left, box.MidY, 7.5f, _regular, Muted); return; }
        // Against the green: the page's spot heights read from the same 0 ft.
        double shift = (a.Field!.Sample(a.BackTee) - a.GreenHeightMetres) / HoleAnalysis.Foot;
        var profile = fromTee.Select(p => p with { Feet = Math.Round(p.Feet + shift, 1) }).ToList();
        var span = HoleProfile.Span(profile);
        var pts = HoleProfile.Points(profile, box, span);
        double last = profile[^1].Yards;
        float X(double y) => (float)(box.Left + box.Width * y / last);
        float Y(double f) => (float)(box.Bottom - box.Height * (f - span.Low) / (span.High - span.Low));

        using (var grid = Stroke(SKColors.Black.WithAlpha(22), 0.4f))
            for (int y = 50; y < last; y += 50) canvas.DrawLine(X(y), box.Top, X(y), box.Bottom, grid);
        var (line, area) = HoleProfile.Paths(pts, box.Bottom);
        using (line) using (area)
        {
            using (var f = Fill(FairwayFill.WithAlpha(200))) canvas.DrawPath(area, f);
            using (var s = Stroke(DeepGreen, 1.3f)) { s.StrokeJoin = SKStrokeJoin.Round; canvas.DrawPath(line, s); }
        }
        using (var axis = Stroke(SKColors.Black.WithAlpha(110), 0.6f)) canvas.DrawLine(box.Left, box.Bottom, box.Right, box.Bottom, axis);
        for (int y = 0; y <= last; y += 100) Label(canvas, y.ToString(), X(y), box.Bottom + 9, 6.5f, _regular, Muted, SKTextAlign.Center);
        // Two heights up the left: the bottom and top of the span, rounded in.
        int lo = (int)Math.Ceiling(span.Low / 5) * 5, hi = (int)Math.Floor(span.High / 5) * 5;
        foreach (int f in lo == hi ? [lo] : new[] { lo, hi })
            Label(canvas, f > 0 ? $"+{f}" : f.ToString(), box.Left - 4, Y(f) + 2.5f, 6.5f, _regular, Muted, SKTextAlign.Right);

        using var dot = Fill(Gold);
        foreach (int y in ProfileMarks.Prepend(0).Where(y => y < last - 30))
        {
            var p = profile.MinBy(q => Math.Abs(q.Yards - y))!;
            float px = X(p.Yards), py = Y(p.Feet);
            canvas.DrawCircle(px, py, 2.2f, dot);
            int ft = (int)Math.Round(p.Feet);
            // Above the dot, or beside it where the line runs along the top of the box (clear of the heading).
            if (py - 4.5f - 7 < box.Top - 3) Label(canvas, ft > 0 ? $"+{ft}" : ft.ToString(), px + 4.5f, py + 7.5f, 7.5f, _bold, DeepGreen);
            else Label(canvas, ft > 0 ? $"+{ft}" : ft.ToString(), px, py - 4.5f, 7.5f, _bold, DeepGreen, SKTextAlign.Center);
        }
    }

    // ───────────────────────────── 3D green card (4.5) ─────────────────────────────

    public const float GreenCardWidth = 124, GreenCardHeight = 156;

    /// <summary>
    /// Where the 3D green card goes: the map corner that covers least of this hole. The card stays inside the arc
    /// label columns at the map's edges. Each corner is scored on what it would hide: this hole's fairways, greens,
    /// bunkers and line of play, and (weighted far more) its numbers: carries, widths, aim points, spot heights,
    /// tees and the green itself. Ties go to the top right, then top left.
    /// </summary>
    public static SKRect GreenCardRect(MapProjection p, HoleAnalysis a)
    {
        const float inset = 34, gap = 8;   // clear of the arc labels at the sides, a little below the frame
        var m = MapRect;
        var corners = new[]
        {
            new SKRect(m.Right - inset - GreenCardWidth, m.Top + gap, m.Right - inset, m.Top + gap + GreenCardHeight),
            new SKRect(m.Left + inset, m.Top + gap, m.Left + inset + GreenCardWidth, m.Top + gap + GreenCardHeight),
            new SKRect(m.Right - inset - GreenCardWidth, m.Bottom - gap - GreenCardHeight, m.Right - inset, m.Bottom - gap),
            new SKRect(m.Left + inset, m.Bottom - gap - GreenCardHeight, m.Left + inset + GreenCardWidth, m.Bottom - gap),
        };
        using var own = new SKPathBuilder();
        foreach (var s in a.Fairways.Concat(a.Greens).Concat(a.Bunkers).Where(s => !a.Foreign.Contains(s) && s.Count >= 3)) p.AddPolyline(own, s, true);
        using var ownPath = own.Detach();
        var marks = a.BunkerLabels.Select(l => l.Point).Concat(a.Widths.Select(w => w.Centre)).Concat(a.AimPoints.Select(x => x.Point))
            .Concat(a.Spots.Select(s => s.Point)).Append(a.Green).Select(p.Map).ToList();
        // Tee labels run about 55 units to the right of each tee and stack downward.
        foreach (var t in a.TeeSets.Select(t => p.Map(t.Tee)))
            for (int dx = 0; dx <= 60; dx += 15) marks.Add(new SKPoint(t.X + dx, t.Y));
        var route = new List<SKPoint>();
        for (int i = 0; i + 1 < a.Route.Count; i++)
            for (int k = 0; k < 40; k++) route.Add(p.Map(a.Route[i] + (a.Route[i + 1] - a.Route[i]) * (k / 40.0)));

        double Busy(SKRect r)
        {
            double score = 0;
            for (int i = 0; i < 12; i++)
                for (int j = 0; j < 12; j++)
                    if (ownPath.Contains(r.Left + (i + 0.5f) * r.Width / 12, r.Top + (j + 0.5f) * r.Height / 12)) score += 1;
            var near = SKRect.Inflate(r, 12, 12);
            score += 25 * marks.Count(near.Contains) + 3 * route.Count(r.Contains);
            return score;
        }
        return corners.Select((r, i) => (r, i, s: Busy(r))).OrderBy(c => c.s).ThenBy(c => c.i).First().r;
    }

    /// <summary>The card: GREEN, the slab seen from the approach (×5, Clubhouse colours), a low-to-high bar and the fall.</summary>
    void DrawGreenCard(SKCanvas canvas, GreensBook.GreenAnalysis g, SKRect card)
    {
        using (var shadow = Fill(SKColor.Parse("#23302a").WithAlpha(28))) canvas.DrawRoundRect(SKRect.Create(card.Left + 1.2f, card.Top + 1.6f, card.Width, card.Height), 8, 8, shadow);
        using (var f = Fill(SKColors.White)) canvas.DrawRoundRect(card, 8, 8, f);
        using (var s = Stroke(Gold, 1.2f)) canvas.DrawRoundRect(card, 8, 8, s);
        float x = card.Left + 8;
        Label(canvas, "GREEN", x, card.Top + 14, 8.5f, _heavy, DeepGreen);
        Label(canvas, "from the approach · ×5", x + Measure("GREEN ", 8.5f, _heavy), card.Top + 14, 6.2f, _regular, Muted);

        var slab = new SKRect(card.Left + 4, card.Top + 20, card.Right - 4, card.Bottom - 36);
        GreensBook.Green3DRenderer.Draw(canvas, g, slab,
            // About 18 arrows (the greens book draws about 40), at half the line weight: the card is a fifth of the sheet's size.
            new GreensBook.Green3DOptions
            {
                Exaggeration = 5, Palette = GreensBook.ElevationPalette.Clubhouse, MinFlag = 9, LineScale = 0.5f,
                ArrowSpacingMetres = Math.Max(3.5, Math.Sqrt(g.AreaSquareMetres / 18)),
            }, _regular, labels: false);

        var bar = new SKRect(x, card.Bottom - 30, card.Right - 8, card.Bottom - 26);
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(bar.Left, 0), new SKPoint(bar.Right, 0), GreensBook.ElevationPalette.Clubhouse, SKShaderTileMode.Clamp))
        using (var fill = new SKPaint { Shader = shader, IsAntialias = true })
            canvas.DrawRoundRect(bar, 2, 2, fill);
        Label(canvas, "low", bar.Left, bar.Bottom + 8, 6.2f, _regular, Muted);
        Label(canvas, "high", bar.Right, bar.Bottom + 8, 6.2f, _regular, Muted, SKTextAlign.Right);
        Label(canvas, $"falls {g.FallInches:0} in.", bar.MidX, bar.Bottom + 8, 6.4f, _bold, Gold, SKTextAlign.Center);
        // The greens book's own cautions, small, under the bar.
        var notes = new List<string>();
        if (g.OutlineEstimated) notes.Add("est. outline");
        if (g.Warnings.Any(w => w.StartsWith("Implausibly"))) notes.Add("implausibly steep");
        if (notes.Count > 0) Label(canvas, string.Join(" · ", notes), bar.MidX, bar.Bottom + 17, 5.8f, _regular, Downhill, SKTextAlign.Center);
    }

    // ───────────────────────────── primitives ─────────────────────────────

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };

    static SKPaint Stroke(SKColor c, float w) => new()
    {
        Color = c, StrokeWidth = w, IsAntialias = true, Style = SKPaintStyle.Stroke,
        StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
    };

    /// <summary>A number in a white, gold-edged rounded tag (fairway widths).</summary>
    float TagWidth(string text) => Measure(text, 8.5f, _bold) + 10;

    void Tag(SKCanvas canvas, string text, SKPoint c)
    {
        float w = TagWidth(text);
        var box = new SKRect(c.X - w / 2, c.Y - 7, c.X + w / 2, c.Y + 7);
        using (var f = Fill(SKColors.White)) canvas.DrawRoundRect(box, 7, 7, f);
        using (var s = Stroke(Gold, 1.2f)) canvas.DrawRoundRect(box, 7, 7, s);
        Label(canvas, text, c.X, c.Y + 3.1f, 8.5f, _bold, Ink, SKTextAlign.Center);
    }

    static float Measure(string text, float size, SKTypeface face)
    {
        using var font = new SKFont(face, size);
        return font.MeasureText(text);
    }

    static void Label(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour,
        SKTextAlign align = SKTextAlign.Left, bool halo = false)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        if (halo)
        {
            using var h = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = size * 0.32f, StrokeJoin = SKStrokeJoin.Round };
            canvas.DrawText(text, x, y, align, font, h);
        }
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, paint);
    }
}

/// <summary>Which way the hole plays on a yardage map: up the page (the yardage book) or left to right (strategy sheets and the Strategy tab).</summary>
public enum MapOrientation { PlayUp, PlayRight }

public enum CompactLabelKind { Aim, Hazard, Width, Spot }

/// <summary>A number's place on a small map: which of the hole's aim points, hazards, widths or spots it is, where it is drawn from and the box it fills.</summary>
public sealed record CompactLabel(CompactLabelKind Kind, int Index, SKPoint At, SKRect Box, bool Right = false);

/// <summary>What the yardage map layer draws beyond the surfaces; the yardage page uses the defaults.</summary>
public sealed record MapLayerOptions
{
    public bool SpotHeights { get; init; } = true;
    public bool TeeArcs { get; init; } = true;
    /// <summary>Each tee's name and height beside its pad; off where a sheet writes its own.</summary>
    public bool TeeNames { get; init; } = true;
    /// <summary>A north arrow in the map's top-left corner (the yardage page has its own in the header).</summary>
    public bool NorthArrow { get; init; }
    public double Padding { get; init; } = 1.0;
    /// <summary>For a small map (the pocket book): every number is given a place clear of the others. The yardage page keeps its own rules.</summary>
    public bool Compact { get; init; }
}

/// <summary>
/// The yardage book's map as a layer (5.3): the same surfaces, relief, planting, water, hazard numbers, arcs, widths and
/// aim points, in any box and either way up. The yardage page is this layer with play up the page; the Strategy tab and
/// the strategy sheet turn it so play runs left to right.
/// </summary>
public static class YardageMapLayer
{
    public static MapProjection Draw(SKCanvas canvas, HoleAnalysis analysis, SKRect rect, MapOrientation orientation, YardageOptions options, MapLayerOptions? layer = null)
    {
        using var r = new YardagePageRenderer(options);
        return r.DrawMap(canvas, analysis, rect, orientation, layer ?? new MapLayerOptions());
    }
}

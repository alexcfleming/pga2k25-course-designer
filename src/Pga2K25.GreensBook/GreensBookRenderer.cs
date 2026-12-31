using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.GreensBook;

/// <summary>
/// Draws greens-book pages. Plate style from the green surface study (ink #1f1d1a,
/// grey #6b665e, Lora with serif fallback, solid arrows weighted by class, line-only
/// contours) with an optional slope heat map under the linework.
/// Every drawing path goes through <see cref="GreenView"/> so there is exactly one
/// world→page convention (approach from the bottom of the page).
/// </summary>
public sealed class GreensBookRenderer : IDisposable
{
    /// <summary>Single-green study page (US Letter landscape, points).</summary>
    public const float PageWidth = 792, PageHeight = 612;

    /// <summary>Default logical size of the one-page 18-green sheet.</summary>
    public const float SheetWidth = 1600, SheetHeight = 1000;

    static readonly SKColor Ink = SKColor.Parse("#1f1d1a");
    static readonly SKColor Grey = SKColor.Parse("#6b665e");
    static readonly SKColor Faint = SKColor.Parse("#b9b4ab");

    readonly GreensBookOptions _options;
    readonly SKTypeface _regular, _bold, _italic;
    readonly Dictionary<GreenAnalysis, SKImage> _heatMaps = new();
    public string FontFamily { get; }

    public GreensBookRenderer(GreensBookOptions options)
    {
        _options = options;
        FontFamily = new[] { "Lora", "Georgia", "Cambria", "Times New Roman" }
            .FirstOrDefault(f => string.Equals(SKTypeface.FromFamilyName(f)?.FamilyName, f, StringComparison.OrdinalIgnoreCase))
            ?? SKTypeface.Default.FamilyName;
        _regular = SKTypeface.FromFamilyName(FontFamily, SKFontStyle.Normal);
        _bold = SKTypeface.FromFamilyName(FontFamily, SKFontStyle.Bold);
        _italic = SKTypeface.FromFamilyName(FontFamily, SKFontStyle.Italic);
    }

    public void Dispose()
    {
        foreach (var image in _heatMaps.Values) image.Dispose();
        _regular.Dispose(); _bold.Dispose(); _italic.Dispose();
    }

    // ───────────────────────────── pages ─────────────────────────────

    /// <summary>One green, full detail: 2"/6" contours with labels, pins, stats panel, legend.</summary>
    /// <param name="sizes">Green sizes across the whole course, for the size and perimeter blocks; null leaves them off.</param>
    public void DrawHolePage(SKCanvas canvas, string courseName, GreenAnalysis a, GreenSizes? sizes = null)
    {
        canvas.Clear(SKColors.White);
        const float margin = 36;
        var greenRect = new SKRect(margin, 92, PageWidth - 236, PageHeight - 78);
        var panel = new SKRect(PageWidth - 216, 92, PageWidth - margin, PageHeight - 78);

        // The course mark, when there is one, before the hole title.
        float titleX = margin;
        if (_options.Logos?.Get(CourseFormat.LogoKind.Mark, CourseFormat.LogoTone.Colour) is { } mark)
            titleX = CourseLogoArt.Draw(canvas, mark.Image, new SKRect(margin, 24, margin + 54, 78)).Right + 12;
        Text(canvas, $"HOLE {a.Hole.Number}", titleX, 52, 30, _bold, Ink);
        Text(canvas, $"{courseName}  ·  Par {a.Hole.Par}", titleX, 72, 12, _italic, Grey);
        // The credit and terrain note sit right of the title, the note on two short lines so it clears "HOLE 18".
        Text(canvas, _options.Credit, PageWidth - margin, 40, 11.5f, _regular, Grey, SKTextAlign.Right, tracking: 1.5f);
        Text(canvas, "Terrain modelled from the course design. Check critical grades in the game.", PageWidth - margin, 56, 8, _italic, Grey, SKTextAlign.Right);
        Text(canvas, "Checked on 4 in-game greens (spot RMS ≤ 12 %)", PageWidth - margin, 67, 8, _italic, Grey, SKTextAlign.Right);
        Text(canvas, CourseFormat.Attribution.Text, PageWidth - margin, 78, 7, _regular, Grey, SKTextAlign.Right);

        if (_options.Show3D)
        {
            // Side by side: the top-down map on the left, the 3D slab seen from the approach on the right.
            var flat = new SKRect(greenRect.Left, greenRect.Top + 14, greenRect.MidX - 6, greenRect.Bottom - 22);
            var solid = new SKRect(greenRect.MidX + 6, greenRect.Top + 14, greenRect.Right, greenRect.Bottom - 22);
            Text(canvas, "FROM ABOVE", flat.MidX, greenRect.Top + 6, 7.5f, _bold, Grey, SKTextAlign.Center, tracking: 1.2f);
            Text(canvas, $"3D  ·  VERTICAL ×{_options.Exaggeration:0}", solid.MidX, greenRect.Top + 6, 7.5f, _bold, Grey, SKTextAlign.Center, tracking: 1.2f);
            var flatView = new GreenView(a, flat);
            DrawGreen(canvas, a, flatView, detail: true, scale: 1);
            Green3DRenderer.Draw(canvas, a, solid, new Green3DOptions
            {
                Exaggeration = _options.Exaggeration, Colour = _options.EffectiveColour, SlopeColours = _options.SlopeColours, InColour = _options.ColourSlopes,
                SteepThresholdDegrees = _options.SteepThresholdDegrees, ArrowSpacingMetres = _options.ArrowSpacingMetres,
            }, _bold);
            // The 3D view stretches whatever the replay made, so a doubtful green says so on the view itself.
            var doubts = new List<string>();
            if (a.OutlineEstimated) doubts.Add("Estimated outline: game-generated green, no spline");
            if (a.Warnings.Any(w => w.StartsWith("Implausibly"))) doubts.Add($"Implausibly steep (p95 {a.P95SlopePct:0.#}%): terrain model likely off");
            for (int i = 0; i < doubts.Count; i++)
                Text(canvas, doubts[i], solid.MidX, greenRect.Top + 19 + i * 10, 7.5f, _italic, Over, SKTextAlign.Center);
            DrawScaleBar(canvas, flatView, new SKPoint(flat.Left, greenRect.Bottom + 4));
            DrawApproachMark(canvas, new SKPoint(flat.Right - 70, greenRect.Bottom + 4), 1);
            Text(canvas, $"falls {a.FallInches:0} in.  ·  median {a.MedianSlopePct:0.0}%  ·  heights stretched ×{_options.Exaggeration:0} to show the shape",
                solid.MidX, greenRect.Bottom + 7, 7.5f, _italic, Grey, SKTextAlign.Center);
        }
        else
        {
            var view = new GreenView(a, greenRect);
            DrawGreen(canvas, a, view, detail: true, scale: 1);
            DrawScaleBar(canvas, view, new SKPoint(greenRect.Left, greenRect.Bottom + 18));
            DrawApproachMark(canvas, new SKPoint(greenRect.MidX, greenRect.Bottom + 18), 1);
        }

        DrawStatsPanel(canvas, a, panel, sizes);
        DrawLegend(canvas, new SKRect(margin, PageHeight - 40, PageWidth - margin, PageHeight - 20), overview: false, u: 1, green: a);
    }

    /// <summary>
    /// All greens on one page (6 × 3 for 18 holes): slope colour, half-foot contours,
    /// arrows, pin dots, per-hole caption. <paramref name="width"/>/<paramref name="height"/>
    /// are logical units; type scales with width so the same layout works as a PDF page.
    /// </summary>
    /// <remarks>
    /// Every green is drawn at one scale (the largest that lets each green fit its cell), so the greens compare by
    /// their real size. Arrows are re-laid on a lattice at least <see cref="SheetArrowSpacingPoints"/> apart on the
    /// page, so a green carries arrows in proportion to its area and small greens are not crowded.
    /// </remarks>
    public void DrawSheet(SKCanvas canvas, string courseName, IReadOnlyList<GreenAnalysis> greens,
        float width = SheetWidth, float height = SheetHeight)
    {
        canvas.Clear(SKColors.White);
        float u = width / SheetWidth;          // typographic unit
        float margin = 44 * u;
        // The course seal, when there is one, before the title.
        float titleX = margin;
        if (_options.Logos?.Get(CourseFormat.LogoKind.Seal, CourseFormat.LogoTone.Colour) is { } seal)
            titleX = CourseLogoArt.Draw(canvas, seal.Image, new SKRect(margin, 20 * u, margin + 80 * u, 100 * u)).Right + 16 * u;
        Text(canvas, courseName.ToUpperInvariant(), titleX, 62 * u, 38 * u, _bold, Ink);
        Text(canvas, "Greens book  ·  all greens to one scale  ·  slope colour, half-foot contours  ·  approach from bottom of each green",
            titleX, 90 * u, 15 * u, _italic, Grey);
        Header(canvas, width - margin, 52 * u, u);

        int cols = greens.Count <= 9 ? 3 : 6;
        int rows = (int)Math.Ceiling(greens.Count / (double)cols);
        float top = 112 * u, bottom = height - 74 * u;
        float cw = (width - 2 * margin) / cols, ch = (bottom - top) / rows;
        SKRect Cell(int i)
        {
            float x = margin + (i % cols) * cw, y = top + (i / cols) * ch;
            return new SKRect(x + 10 * u, y + 30 * u, x + cw - 10 * u, y + ch - 26 * u);
        }
        float k = greens.Select((g, i) => new GreenView(g, Cell(i)).PointsPerMetre).DefaultIfEmpty(1).Min();
        double spacing = Math.Max(_options.ArrowSpacingMetres, SheetArrowSpacingPoints * u / k);

        for (int i = 0; i < greens.Count; i++)
        {
            var g = greens[i];
            float x = margin + (i % cols) * cw, y = top + (i / cols) * ch;
            Text(canvas, g.Hole.Number.ToString(), x + 8 * u, y + 24 * u, 22 * u, _bold, Ink);
            Text(canvas, $"PAR {g.Hole.Par}", x + 8 * u, y + 40 * u, 10 * u, _regular, Grey, tracking: 1.2f * u);
            DrawGreen(canvas, g, new GreenView(g, Cell(i), k), detail: false, scale: u,
                arrows: GreenAnalyzer.ArrowsAt(g, spacing, _options), arrowSpacing: spacing);
            double sqFt = g.AreaSquareMetres * GreenSizes.SquareFeetPerSquareMetre;
            string size = g.OutlineEstimated ? "est. outline" : $"{sqFt:N0} sq ft";
            Text(canvas, $"{size}  ·  falls {g.FallInches:0} in.  ·  median {g.MedianSlopePct:0.0}%",
                x + cw / 2, y + ch - 8 * u, 11 * u, _italic, Grey, SKTextAlign.Center);
        }
        var legend = new SKRect(margin, height - 44 * u, width - margin, height - 20 * u);
        DrawLegend(canvas, legend, overview: true, u: u);
        DrawSheetScaleBar(canvas, k, new SKPoint(legend.Right, legend.MidY + 3 * u), u);
    }

    /// <summary>
    /// All greens as 3D slabs on one page (6 × 3 for 18 holes), each seen from its approach and fitted to its own cell,
    /// with the vertical stretch printed. Colours are relative within each green, so the legend reads low → high.
    /// </summary>
    public void Draw3DSheet(SKCanvas canvas, string courseName, IReadOnlyList<GreenAnalysis> greens,
        float width = SheetWidth, float height = SheetHeight)
    {
        canvas.Clear(SKColors.White);
        float u = width / SheetWidth;
        float margin = 44 * u;
        float titleX = margin;
        if (_options.Logos?.Get(CourseFormat.LogoKind.Seal, CourseFormat.LogoTone.Colour) is { } seal)
            titleX = CourseLogoArt.Draw(canvas, seal.Image, new SKRect(margin, 20 * u, margin + 80 * u, 100 * u)).Right + 16 * u;
        Text(canvas, courseName.ToUpperInvariant(), titleX, 62 * u, 38 * u, _bold, Ink);
        Text(canvas, $"Greens book in 3D  ·  each green seen from its approach  ·  heights stretched ×{_options.Exaggeration:0}  ·  colour from low to high on each green",
            titleX, 90 * u, 15 * u, _italic, Grey);
        Header(canvas, width - margin, 52 * u, u);

        int cols = greens.Count <= 9 ? 3 : 6;
        int rows = (int)Math.Ceiling(greens.Count / (double)cols);
        float top = 112 * u, bottom = height - 74 * u;
        float cw = (width - 2 * margin) / cols, ch = (bottom - top) / rows;
        var options = new Green3DOptions
        {
            Exaggeration = _options.Exaggeration, Colour = _options.ColourMode ?? GreenColourMode.Elevation, SlopeColours = _options.SlopeColours, InColour = _options.ColourSlopes,
            SteepThresholdDegrees = _options.SteepThresholdDegrees, ArrowSpacingMetres = _options.ArrowSpacingMetres,
        };
        for (int i = 0; i < greens.Count; i++)
        {
            var g = greens[i];
            float x = margin + (i % cols) * cw, y = top + (i / cols) * ch;
            Text(canvas, g.Hole.Number.ToString(), x + 8 * u, y + 24 * u, 22 * u, _bold, Ink);
            Text(canvas, $"PAR {g.Hole.Par}", x + 8 * u, y + 40 * u, 10 * u, _regular, Grey, tracking: 1.2f * u);
            Green3DRenderer.Draw(canvas, g, new SKRect(x + 10 * u, y + 30 * u, x + cw - 10 * u, y + ch - 26 * u), options, _bold, labels: false);
            string size = g.OutlineEstimated ? "est. outline" : $"{g.AreaSquareMetres * GreenSizes.SquareFeetPerSquareMetre:N0} sq ft";
            // An implausibly steep green says so in place of its median, so the caption stays inside its cell.
            string tail = g.Warnings.Any(w => w.StartsWith("Implausibly")) ? "implausibly steep" : $"median {g.MedianSlopePct:0.0}%";
            Text(canvas, $"{size}  ·  falls {g.FallInches:0} in.  ·  {tail}",
                x + cw / 2, y + ch - 8 * u, 11 * u, _italic, Grey, SKTextAlign.Center);
        }
        // Legend: the low-to-high bar and the stretch.
        var legend = new SKRect(margin, height - 44 * u, width - margin, height - 20 * u);
        using (var rule = Stroke(Faint, 0.5f * u)) canvas.DrawLine(legend.Left, legend.Top - 8 * u, legend.Right, legend.Top - 8 * u, rule);
        if (_options.ColourSlopes)
        {
            var bar = new SKRect(legend.Left, legend.MidY - 6 * u, legend.Left + 260 * u, legend.MidY + 4 * u);
            using (var shader = SKShader.CreateLinearGradient(new SKPoint(bar.Left, 0), new SKPoint(bar.Right, 0), ElevationPalette.Stops, SKShaderTileMode.Clamp))
            using (var fill = new SKPaint { Shader = shader, IsAntialias = true })
                canvas.DrawRect(bar, fill);
            Text(canvas, "low", bar.Left, bar.Top - 3 * u, 10 * u, _regular, Grey);
            Text(canvas, "high", bar.Right, bar.Top - 3 * u, 10 * u, _regular, Grey, SKTextAlign.Right);
            Text(canvas, "height within each green", bar.Right + 10 * u, bar.Bottom, 12 * u, _regular, Ink);
        }
        Text(canvas, $"Vertical ×{_options.Exaggeration:0}  ·  arrows point downhill, heavier above {_options.SteepThresholdDegrees:0.0}°  ·  flags at the pins",
            legend.Right, legend.MidY + 4 * u, 12 * u, _regular, Ink, SKTextAlign.Right);
    }

    /// <summary>Least page distance (logical sheet units) between slope arrows on the one-scale sheet.</summary>
    public const float SheetArrowSpacingPoints = 24;

    /// <summary>A 20 yd bar at the sheet's common scale, right-aligned on the legend line.</summary>
    void DrawSheetScaleBar(SKCanvas canvas, float pointsPerMetre, SKPoint rightBaseline, float u)
    {
        const double yards = 20, yard = 0.9144;
        string label = $"{yards:0} yd  ·  every green at this scale";
        float size = 12 * u, bar = (float)(yards * yard * pointsPerMetre);
        float right = rightBaseline.X - Measure(label, size) - 8 * u, left = right - bar, y = rightBaseline.Y - 4 * u;
        using var p = Stroke(Ink, 1.1f * u);
        canvas.DrawLine(left, y, right, y, p);
        for (int i = 0; i <= 2; i++) canvas.DrawLine(left + bar * i / 2, y - 4 * u, left + bar * i / 2, y + 4 * u, p);
        Text(canvas, label, rightBaseline.X, rightBaseline.Y, size, _regular, Ink, SKTextAlign.Right);
    }

    void Header(SKCanvas canvas, float right, float y, float u)
    {
        Text(canvas, _options.Credit, right, y, 9 * u * (u < 1 ? 1 : 1.3f), _regular, Grey, SKTextAlign.Right, tracking: 1.5f * u);
        Text(canvas, "Terrain modelled from the course design. Check critical grades in the game.  ·  Checked on 4 in-game greens (spot RMS ≤ 12 %)",
            right, y + 16 * u * (u < 1 ? 1 : 1.2f), 8 * u * (u < 1 ? 1 : 1.4f), _italic, Grey, SKTextAlign.Right);
        Text(canvas, CourseFormat.Attribution.Text, right, y + 28 * u * (u < 1 ? 1 : 1.2f), 7 * u * (u < 1 ? 1 : 1.4f), _regular, Grey, SKTextAlign.Right);
    }

    // ───────────────────────────── green ─────────────────────────────

    /// <summary>
    /// One green fitted to a small box, for the pocket yardage book: the study page's green with fewer, wider spaced
    /// arrows, and its pin and contour labels moved clear of the arrows and each other.
    /// </summary>
    public void DrawSmallGreen(SKCanvas canvas, GreenAnalysis a, SKRect box)
    {
        var view = new GreenView(a, box);
        double spacing = Math.Max(_options.ArrowSpacingMetres, 30 / view.PointsPerMetre);
        DrawGreen(canvas, a, view, detail: true, scale: 0.85f, GreenAnalyzer.ArrowsAt(a, spacing, _options), spacing, tidyIn: box);
    }

    static string PinText(PinSpot pin) => $"P{pin.Number} {GreenAnalyzer.FormatFeetInches(pin.Inches)}";

    /// <summary>
    /// A place for each pin's label beside its dot: up and to the right as on the study pages, else the corner that
    /// covers the least of the arrows and keeps off other pins and their labels. Labels stay in <paramref name="box"/>.
    /// </summary>
    public static IReadOnlyList<SKRect> PlacePinLabels(IReadOnlyList<(SKPoint At, float Width)> pins, IReadOnlyList<(SKPoint Tail, SKPoint Tip)> arrows, SKRect box)
    {
        const float up = 7, gap = 5;
        var placed = new List<SKRect>();
        foreach (var (at, w) in pins)
        {
            SKRect Place(bool right, float baseline) => SKRect.Create(right ? at.X + gap : at.X - gap - w, at.Y + baseline - up, w, up + 1);
            double Cost(SKRect r)
            {
                var near = SKRect.Inflate(r, 1.5f, 1.5f);
                double cost = arrows.Sum(q => Enumerable.Range(0, 9).Count(i => near.Contains(q.Tail.X + (q.Tip.X - q.Tail.X) * i / 8, q.Tail.Y + (q.Tip.Y - q.Tail.Y) * i / 8)));
                cost += 30 * placed.Count(near.IntersectsWith) + 30 * pins.Count(q => q.At != at && near.Contains(q.At));
                return box.Contains(r) ? cost : cost + 100;
            }
            placed.Add(new[] { Place(true, -4), Place(false, -4), Place(true, 10), Place(false, 10), Place(true, 3), Place(false, 3) }.MinBy(Cost));
        }
        return placed;
    }

    /// <param name="tidyIn">The box the labels are tidied in; null keeps every label in its usual place.</param>
    void DrawGreen(SKCanvas canvas, GreenAnalysis a, GreenView view, bool detail, float scale,
        IReadOnlyList<SlopeArrow>? arrows = null, double? arrowSpacing = null, SKRect? tidyIn = null)
    {
        using var outlinePath = view.Path(a.Outline, close: true);
        float k = view.PointsPerMetre;
        bool colour = _options.ColourSlopes;

        canvas.Save();
        canvas.ClipPath(outlinePath, antialias: true);
        if (colour) DrawHeatMap(canvas, a, view);
        using (var hair = Stroke(Ink.WithAlpha((byte)(colour ? 110 : 150)), Math.Max(0.3f, 0.012f * k)))
        using (var heavy = Stroke(Ink.WithAlpha((byte)(colour ? 215 : 255)), Math.Max(0.55f, 0.05f * k)))
        {
            foreach (var c in a.Contours)
            {
                if (!detail && !c.Heavy) continue;   // sheet: half-foot interval only
                using var path = view.Path(c.Points, close: false);
                canvas.DrawPath(path, c.Heavy ? heavy : hair);
            }
        }
        canvas.Restore();

        using (var edge = Stroke(Ink, Math.Max(0.8f, 0.07f * k)))
        {
            if (a.OutlineEstimated) edge.PathEffect = SKPathEffect.CreateDash([4f * scale, 3f * scale], 0);
            canvas.DrawPath(outlinePath, edge);
        }

        foreach (var arrow in arrows ?? a.Arrows)
            DrawArrow(canvas, view, arrow, (detail ? 1f : 0.62f) * scale, halo: colour, arrowSpacing ?? _options.ArrowSpacingMetres);

        using var dot = new SKPaint { Color = Ink, IsAntialias = true };
        using var ring = new SKPaint { Color = SKColors.White, IsAntialias = true };
        if (detail)
        {
            var tidy = tidyIn is { } box
                ? PlacePinLabels(a.Pins.Select(q => (view.Map(q.Position), Measure(PinText(q), 8, _bold))).ToList(),
                    (arrows ?? a.Arrows).Select(q => ArrowLine(view, q, arrowSpacing ?? _options.ArrowSpacingMetres)).ToList(), box) : null;
            LabelHeavyContours(canvas, a, view, tidy);
            for (int i = 0; i < a.Pins.Count; i++)
            {
                var pin = a.Pins[i];
                var p = view.Map(pin.Position);
                canvas.DrawCircle(p, 3.6f, ring);
                canvas.DrawCircle(p, 2.4f, dot);
                var at = tidy is null ? new SKPoint(p.X + 5, p.Y - 4) : new SKPoint(tidy[i].Left, tidy[i].Bottom - 1);
                Text(canvas, PinText(pin), at.X, at.Y, 8, _bold, Ink, halo: true);
            }
        }
        else
        {
            foreach (var pin in a.Pins)
            {
                var p = view.Map(pin.Position);
                canvas.DrawCircle(p, 3.2f * scale, ring);
                canvas.DrawCircle(p, 2.1f * scale, dot);
            }
        }
    }

    /// <summary>Slope heat map: one pixel per terrain cell, affine-mapped through the green view.</summary>
    void DrawHeatMap(SKCanvas canvas, GreenAnalysis a, GreenView view)
    {
        if (!_heatMaps.TryGetValue(a, out var image))
            _heatMaps[a] = image = _options.EffectiveColour == GreenColourMode.Elevation ? BuildElevationMap(a) : BuildHeatMap(a.Field, _options.SlopeColours);

        var f = a.Field;
        var p00 = view.Map(f.Origin);
        var p10 = view.Map(f.Origin + new Vec2(f.Cell, 0));
        var p01 = view.Map(f.Origin + new Vec2(0, f.Cell));
        var matrix = new SKMatrix(
            p10.X - p00.X, p01.X - p00.X, p00.X,
            p10.Y - p00.Y, p01.Y - p00.Y, p00.Y,
            0, 0, 1);

        canvas.Save();
        canvas.Concat(in matrix);
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
        canvas.Restore();
    }

    /// <summary>Elevation heat map: each cell's height within the green, blue lowest to red highest (the 3D view's colours).</summary>
    static SKImage BuildElevationMap(GreenAnalysis a)
    {
        var f = a.Field;
        double lo = a.LowInches, hi = a.HighInches;
        var info = new SKImageInfo(f.Width, f.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        for (int iz = 0; iz < f.Height; iz++)
            for (int ix = 0; ix < f.Width; ix++)
            {
                double inches = (f[ix, iz] - a.ReferenceMetres) * 39.3700787;
                bitmap.SetPixel(ix, iz, ElevationPalette.Colour((inches - lo) / Math.Max(1e-6, hi - lo)));
            }
        return SKImage.FromBitmap(bitmap);
    }

    static SKImage BuildHeatMap(Heightfield f, SlopeColours colours)
    {
        var info = new SKImageInfo(f.Width, f.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        for (int iz = 0; iz < f.Height; iz++)
            for (int ix = 0; ix < f.Width; ix++)
            {
                int x0 = Math.Max(ix - 1, 0), x1 = Math.Min(ix + 1, f.Width - 1);
                int z0 = Math.Max(iz - 1, 0), z1 = Math.Min(iz + 1, f.Height - 1);
                double gx = (f[x1, iz] - f[x0, iz]) / ((x1 - x0) * f.Cell);
                double gz = (f[ix, z1] - f[ix, z0]) / ((z1 - z0) * f.Cell);
                bitmap.SetPixel(ix, iz, SlopePalette.Colour(Math.Sqrt(gx * gx + gz * gz) * 100, colours));
            }
        return SKImage.FromBitmap(bitmap);
    }

    /// <summary>Length grows with slope (capped) so direction reads at a glance; weight encodes class.</summary>
    static (SKPoint Tail, SKPoint Tip) ArrowLine(GreenView view, SlopeArrow arrow, double spacing)
    {
        double lengthM = spacing * Math.Clamp(0.4 + arrow.SlopePct / 12.0, 0.4, 0.85);
        return (view.Map(arrow.Position - arrow.Downhill * (lengthM / 2)), view.Map(arrow.Position + arrow.Downhill * (lengthM / 2)));
    }

    void DrawArrow(SKCanvas canvas, GreenView view, SlopeArrow arrow, float scale, bool halo, double spacing)
    {
        var (tail, tip) = ArrowLine(view, arrow, spacing);
        float shaft = (arrow.Steep ? 2.3f : 1.3f) * scale;
        float head = (arrow.Steep ? 6.5f : 5f) * scale;

        var dir = new SKPoint(tip.X - tail.X, tip.Y - tail.Y);
        float len = dir.Length;
        if (len < 1e-3f) return;
        dir = new SKPoint(dir.X / len, dir.Y / len);
        var normal = new SKPoint(-dir.Y, dir.X);
        var baseOfHead = new SKPoint(tip.X - dir.X * head, tip.Y - dir.Y * head);

        using var builder = new SKPathBuilder();
        builder.MoveTo(tip);
        builder.LineTo(baseOfHead.X + normal.X * head * 0.5f, baseOfHead.Y + normal.Y * head * 0.5f);
        builder.LineTo(baseOfHead.X - normal.X * head * 0.5f, baseOfHead.Y - normal.Y * head * 0.5f);
        builder.Close();
        using var headPath = builder.Detach();

        if (halo)
        {
            float h = Math.Max(1f, 1.1f * scale);
            using var white = new SKPaint { Color = SKColors.White.WithAlpha(230), IsAntialias = true, StrokeWidth = shaft + 2 * h, StrokeCap = SKStrokeCap.Round, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round };
            canvas.DrawLine(tail, baseOfHead, white);
            white.StrokeWidth = 2 * h;
            canvas.DrawPath(headPath, white);
        }
        using var paint = new SKPaint { Color = Ink, IsAntialias = true, StrokeWidth = shaft, StrokeCap = SKStrokeCap.Butt, Style = SKPaintStyle.Stroke };
        canvas.DrawLine(tail, baseOfHead, paint);
        paint.Style = SKPaintStyle.Fill;
        canvas.DrawPath(headPath, paint);
    }

    /// <param name="pinLabels">Where the pins' labels are, when a contour's label should keep clear of them (and is left off where it can't).</param>
    void LabelHeavyContours(SKCanvas canvas, GreenAnalysis a, GreenView view, IReadOnlyList<SKRect>? pinLabels = null)
    {
        // The pins, their labels, and each contour's label once it is placed.
        var keepOff = pinLabels?.Concat(a.Pins.Select(q => view.Map(q.Position)).Select(q => new SKRect(q.X - 4, q.Y - 4, q.X + 4, q.Y + 4))).ToList();
        foreach (var group in a.Contours.Where(c => c.Heavy).GroupBy(c => c.LevelInches))
        {
            var line = group.OrderByDescending(c => c.Points.Count).First();
            var inside = line.Points.Where(p => Geometry.Contains(a.Outline, p) && Geometry.DistanceToEdge(a.Outline, p) > 1.2).ToList();
            float half = Measure(GreenAnalyzer.FormatFeetInches(group.Key), 7) / 2 + 2;
            SKRect Box(Vec2 q) => view.Map(q) is var m ? new SKRect(m.X - half, m.Y - 6, m.X + half, m.Y + 5) : default;
            if (keepOff is not null) inside = inside.Where(q => !keepOff.Any(Box(q).IntersectsWith)).ToList();
            if (inside.Count == 0) continue;
            keepOff?.Add(Box(inside[inside.Count / 2]));
            var at = view.Map(inside[inside.Count / 2]);
            Text(canvas, GreenAnalyzer.FormatFeetInches(group.Key), at.X, at.Y + 2.5f, 7, _regular, Ink, SKTextAlign.Center, halo: true);
        }
    }

    // ───────────────────────────── furniture ─────────────────────────────

    void DrawStatsPanel(SKCanvas canvas, GreenAnalysis a, SKRect r, GreenSizes? sizes)
    {
        float y = r.Top + 6;
        void Row(string label, string value, SKColor? colour = null)
        {
            Text(canvas, label, r.Left, y, 9, _regular, Grey);
            Text(canvas, value, r.Right, y, 9, _bold, colour ?? Ink, SKTextAlign.Right);
            y += 15;
        }
        void Heading(string title) { Text(canvas, title, r.Left, y, 8, _bold, Grey, tracking: 1.2f); y += 14; }
        void Note(string text) { Text(canvas, text, r.Left, y, 7.5f, _italic, Grey); y += 11; }

        double sqFt = a.AreaSquareMetres * GreenSizes.SquareFeetPerSquareMetre;
        Row("Green area", a.OutlineEstimated ? $"~{sqFt:N0} sq ft (est.)" : $"{sqFt:N0} sq ft");
        Row("Total fall", $"{a.FallInches:0.#} in.");
        Row("High / low vs centre", $"{GreenAnalyzer.FormatFeetInches(a.HighInches)} / {GreenAnalyzer.FormatFeetInches(a.LowInches)}");
        Row("Median slope", $"{a.MedianSlopePct:0.0}%");
        Row("95th pct slope", $"{a.P95SlopePct:0.0}%");
        Row("Arrows steep / gentle", $"{a.Arrows.Count(x => x.Steep)} / {a.Arrows.Count(x => !x.Steep)}");
        y += 7;

        if (sizes is not null)
        {
            Heading("GREEN SIZE");
            if (a.OutlineEstimated || sizes.Built.Count == 0)
            {
                Note(a.OutlineEstimated ? "Outline estimated (no green spline in the file)," : "No drawn greens on the course to compare with.");
                if (a.OutlineEstimated) Note("so it is not ranked or compared.");
                y += 7;
            }
            else
            {
                double mean = sizes.MeanSquareFeet, median = sizes.MedianSquareFeet;
                string Diff(double d, double of) => $"{Signed(d)}  ({(d < 0 ? "−" : "+")}{Math.Abs(Math.Round(d / of * 100)):0}%)";
                Row($"vs mean ({mean:N0})", Diff(sqFt - mean, mean));
                Row($"vs median ({median:N0})", Diff(sqFt - median, median));
                Row("Size rank", $"{Ordinal(sizes.Rank(a.Hole.Number) ?? 0)} of {sizes.Built.Count}  (1 = largest)");
                y += 2;
                DrawSizeStrip(canvas, sizes, a.Hole.Number, new SKRect(r.Left, y, r.Right, y + 10));
                y += 33;
                Note("sq ft  ·  dashed = mean  ·  dotted = median");
                y += 7;

                Heading("PERIMETER");
                double yd = Math.Round(a.PerimeterMetres * GreenSizes.YardsPerMetre, 1), off = GreenSizes.PerimeterOffTarget(yd);
                Row("Outline length", $"{yd:0.0} yd");
                Row("Target", $"{GreenSizes.TargetMinYards:0}–{GreenSizes.TargetMaxYards:0} yd");
                if (off < 0) Row("Below target", $"{-off:0.0} yd short of {GreenSizes.TargetMinYards:0}", Short);
                else if (off > 0) Row("Above target", $"{off:0.0} yd over {GreenSizes.TargetMaxYards:0}", Over);
                else Row("On target", "inside the band", OnTarget);
                y += 2;
                DrawPerimeterGauge(canvas, yd, new SKRect(r.Left, y, r.Right, y + 8));
                y += 40;
            }
        }

        if (a.Pins.Count > 0)
        {
            Heading("PIN POSITIONS");
            foreach (var pin in a.Pins) Row($"Pin {pin.Number}", GreenAnalyzer.FormatFeetInches(pin.Inches));
            y += 7;
        }
        Note("Elevations relative to green centre (0).");
        Note($"Stats exclude the outer {_options.EdgeExclusionMetres:0.#} m of the green.");
        y += 3;
        foreach (var w in a.Warnings)
        {
            foreach (var line in Wrap(w, 44)) { Text(canvas, line, r.Left, y, 7.5f, _italic, Grey); y += 10; }
            y += 4;
        }
    }

    static readonly SKColor Short = SKColor.Parse("#5f7d8c"), Over = SKColor.Parse("#9e3b28"), OnTarget = SKColor.Parse("#2f6b3a");

    /// <summary>Every drawn green's area on one line: this green as a large dot, the rest small; mean dashed, median dotted.</summary>
    void DrawSizeStrip(SKCanvas canvas, GreenSizes sizes, int hole, SKRect r)
    {
        double lo = Math.Floor(sizes.Built.Min(g => g.SquareFeet) / 1000) * 1000;
        double hi = Math.Ceiling(sizes.Built.Max(g => g.SquareFeet) / 1000) * 1000;
        if (hi - lo < 2000) { lo -= 1000; hi += 1000; }
        float inset = 6;
        float X(double v) => r.Left + inset + (float)((v - lo) / (hi - lo)) * (r.Width - 2 * inset);
        float cy = r.MidY;
        using (var axis = Stroke(Faint, 0.6f)) canvas.DrawLine(r.Left, cy, r.Right, cy, axis);
        using (var mean = Stroke(Ink, 0.7f))
        {
            mean.PathEffect = SKPathEffect.CreateDash([2.5f, 2f], 0);
            canvas.DrawLine(X(sizes.MeanSquareFeet), cy - 7, X(sizes.MeanSquareFeet), cy + 7, mean);
            mean.PathEffect = SKPathEffect.CreateDash([0.8f, 1.5f], 0);
            canvas.DrawLine(X(sizes.MedianSquareFeet), cy - 7, X(sizes.MedianSquareFeet), cy + 7, mean);
        }
        using var other = new SKPaint { Color = Faint, IsAntialias = true };
        foreach (var g in sizes.Built.Where(g => g.Hole != hole)) canvas.DrawCircle(X(g.SquareFeet), cy, 2.3f, other);
        if (sizes.For(hole) is { } me)
        {
            using var fill = new SKPaint { Color = SlopePalette.Stops[1].Colour, IsAntialias = true };
            canvas.DrawCircle(X(me.SquareFeet), cy, 4.2f, fill);
            using var edge = Stroke(Ink, 0.8f);
            canvas.DrawCircle(X(me.SquareFeet), cy, 4.2f, edge);
        }
        Text(canvas, $"{lo:N0}", X(lo), cy + 15, 6.5f, _regular, Grey, SKTextAlign.Center);
        Text(canvas, $"{hi:N0}", X(hi), cy + 15, 6.5f, _regular, Grey, SKTextAlign.Center);
    }

    /// <summary>Outline length on a yard scale with the target band shaded; the marker clamps to the ends of the scale.</summary>
    void DrawPerimeterGauge(SKCanvas canvas, double yards, SKRect r)
    {
        double lo = Math.Min(60, Math.Floor((yards - 5) / 10) * 10), hi = Math.Max(160, Math.Ceiling((yards + 5) / 10) * 10);
        float X(double v) => r.Left + (float)((Math.Clamp(v, lo, hi) - lo) / (hi - lo)) * r.Width;
        using (var track = new SKPaint { Color = SKColor.Parse("#ece9e2"), IsAntialias = true }) canvas.DrawRect(r, track);
        using (var band = new SKPaint { Color = OnTarget.WithAlpha(80), IsAntialias = true })
            canvas.DrawRect(new SKRect(X(GreenSizes.TargetMinYards), r.Top, X(GreenSizes.TargetMaxYards), r.Bottom), band);
        using (var edge = Stroke(OnTarget, 0.8f))
            foreach (var v in new[] { GreenSizes.TargetMinYards, GreenSizes.TargetMaxYards })
                canvas.DrawLine(X(v), r.Top - 2, X(v), r.Bottom + 2, edge);
        double off = GreenSizes.PerimeterOffTarget(yards);
        var colour = off < 0 ? Short : off > 0 ? Over : OnTarget;
        float mx = X(yards);
        using (var mark = Stroke(colour, 1.8f)) canvas.DrawLine(mx, r.Top - 3, mx, r.Bottom, mark);
        using (var builder = new SKPathBuilder())
        {
            builder.MoveTo(mx, r.Bottom);
            builder.LineTo(mx - 3.5f, r.Bottom + 6);
            builder.LineTo(mx + 3.5f, r.Bottom + 6);
            builder.Close();
            using var tri = builder.Detach();
            using var fill = new SKPaint { Color = colour, IsAntialias = true };
            canvas.DrawPath(tri, fill);
        }
        foreach (var v in new[] { lo, GreenSizes.TargetMinYards, GreenSizes.TargetMaxYards, hi })
            Text(canvas, $"{v:0}", X(v), r.Bottom + 15, 6.5f, _regular, Grey,
                v == lo ? SKTextAlign.Left : v == hi ? SKTextAlign.Right : SKTextAlign.Center);
    }

    static string Signed(double v) => (v < 0 ? "−" : "+") + Math.Abs(Math.Round(v)).ToString("N0");

    static string Ordinal(int n) => n + ((n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    void DrawLegend(SKCanvas canvas, SKRect r, bool overview, float u, GreenAnalysis? green = null)
    {
        using var rule = Stroke(Faint, 0.5f * u);
        canvas.DrawLine(r.Left, r.Top - 8 * u, r.Right, r.Top - 8 * u, rule);
        float size = overview ? 12 * u : 8;
        float y = r.MidY + 3 * u;
        float steepDeg = (float)_options.SteepThresholdDegrees;

        // Measured first: when the samples don't fit between the margins, the gaps between them close up.
        float gap = 22 * (overview ? u * 1.4f : 1);
        using (var nowhere = new SKNoDrawCanvas((int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom)))
        {
            var (end, gaps) = Samples(nowhere, gap);
            if (end > r.Right) gap = Math.Max(4 * u, gap - (end - r.Right) / gaps);
        }
        Samples(canvas, gap);

        // Draws every sample from the left margin; where the last one ended, and how many gaps were between them.
        (float End, int Gaps) Samples(SKCanvas canvas, float gap)
        {
            float x = r.Left;
            int gaps = 0;
            if (_options.ColourSlopes && _options.EffectiveColour == GreenColourMode.Elevation)
            {
                float barW = (overview ? 260 : 150) * (overview ? u : 1), barH = (overview ? 10 : 6) * (overview ? u : 1);
                var bar = new SKRect(x, y - barH - 2 * u, x + barW, y - 2 * u);
                if (green is not null) Green3DRenderer.DrawElevationLegend(canvas, green, bar, _options.Exaggeration, _regular);
                x += barW + gap; gaps++;
            }
            else if (_options.ColourSlopes)
            {
                float barW = (overview ? 260 : 150) * (overview ? u : 1), barH = (overview ? 10 : 6) * (overview ? u : 1);
                var bar = new SKRect(x, y - barH - 2 * u, x + barW, y - 2 * u);
                using (var shader = SKShader.CreateLinearGradient(new SKPoint(bar.Left, 0), new SKPoint(bar.Right, 0),
                           SlopePalette.StopsOf(_options.SlopeColours).Select(s => s.Colour).ToArray(),
                           SlopePalette.StopsOf(_options.SlopeColours).Select(s => (float)(s.Pct / SlopePalette.MaxPct)).ToArray(), SKShaderTileMode.Clamp))
                using (var fill = new SKPaint { Shader = shader, IsAntialias = true })
                    canvas.DrawRect(bar, fill);
                float tick = overview ? 9.5f * u : 6.5f;
                for (int pct = 0; pct <= SlopePalette.MaxPct; pct += 2)
                    Text(canvas, pct == (int)SlopePalette.MaxPct ? $"{pct}%+" : $"{pct}", bar.Left + barW * pct / (float)SlopePalette.MaxPct,
                        bar.Top - 3 * u, tick, _regular, Grey, SKTextAlign.Center);
                Text(canvas, "slope %", bar.Right + 8 * u, y - 2 * u, size, _regular, Ink);
                x += barW + 8 * u + Measure("slope %", size) + gap; gaps++;
            }

            void ArrowSample(bool steep, string label)
            {
                var a = new SlopeArrow(new Vec2(0, 0), new Vec2(1, 0), steep ? 8 : 2, steep);
                float s = overview ? 0.62f * u * 1.5f : 1f;
                canvas.Save();
                canvas.Translate(x + 14 * s, y - 4 * (overview ? u : 1));
                DrawArrow(canvas, new GreenView.Fixed(28f * s / (float)(_options.ArrowSpacingMetres * 0.85)), a, s, halo: false, _options.ArrowSpacingMetres);
                canvas.Restore();
                Text(canvas, label, x + 32 * s, y, size, _regular, Ink);
                x += 32 * s + Measure(label, size) + gap; gaps++;
            }
            void LineSample(float width, SKColor color, string label, bool dashed = false)
            {
                float len = overview ? 30 * u : 24;
                using var p = Stroke(color, width);
                if (dashed) p.PathEffect = SKPathEffect.CreateDash([4f, 3f], 0);
                canvas.DrawLine(x, y - 4 * (overview ? u : 1), x + len, y - 4 * (overview ? u : 1), p);
                Text(canvas, label, x + len + 6, y, size, _regular, Ink);
                x += len + 6 + Measure(label, size) + gap; gaps++;
            }

            ArrowSample(true, $"steep > {steepDeg:0.0}°");
            ArrowSample(false, $"gentle < {steepDeg:0.0}°");
            if (!overview) LineSample(0.4f, Ink.WithAlpha(150), "2 in. contour");
            LineSample(overview ? 1.1f * u * 1.4f : 1.1f, Ink, overview ? "6 in. contour" : "6 in. contour (labelled)");
            if (overview)
            {
                using var dot = new SKPaint { Color = Ink, IsAntialias = true };
                canvas.DrawCircle(x + 5 * u, y - 4 * u, 3 * u, dot);
                Text(canvas, "pin", x + 14 * u, y, size, _regular, Ink);
                x += 14 * u + Measure("pin", size) + gap; gaps++;
            }
            LineSample(overview ? 1.2f * u * 1.4f : 1.2f, Ink, "estimated outline", dashed: true);
            return (x - gap, gaps - 1);
        }
    }

    void DrawApproachMark(SKCanvas canvas, SKPoint at, float u)
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(at.X - 30 * u, at.Y + 1 * u);
        builder.LineTo(at.X - 25 * u, at.Y - 7 * u);
        builder.LineTo(at.X - 20 * u, at.Y + 1 * u);
        builder.Close();
        using var triangle = builder.Detach();
        using var fill = new SKPaint { Color = Grey, IsAntialias = true };
        canvas.DrawPath(triangle, fill);
        Text(canvas, "approach from bottom", at.X - 14 * u, at.Y + 1 * u, 8 * u, _italic, Grey);
    }

    void DrawScaleBar(SKCanvas canvas, GreenView view, SKPoint at)
    {
        const double yard = 0.9144;
        float tenYards = (float)(10 * yard * view.PointsPerMetre);
        using var p = Stroke(Ink, 0.8f);
        canvas.DrawLine(at.X, at.Y, at.X + tenYards, at.Y, p);
        for (int i = 0; i <= 2; i++) canvas.DrawLine(at.X + tenYards * i / 2, at.Y - 3, at.X + tenYards * i / 2, at.Y + 3, p);
        Text(canvas, "10 yd", at.X + tenYards + 5, at.Y + 3, 7.5f, _regular, Grey);
    }

    // ───────────────────────────── primitives ─────────────────────────────

    static SKPaint Stroke(SKColor color, float width) => new()
    {
        Color = color, StrokeWidth = width, IsAntialias = true, Style = SKPaintStyle.Stroke,
        StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round,
    };

    float Measure(string text, float size) => Measure(text, size, _regular);

    static float Measure(string text, float size, SKTypeface face)
    {
        using var font = new SKFont(face, size);
        return font.MeasureText(text);
    }

    static void Text(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor color,
        SKTextAlign align = SKTextAlign.Left, bool halo = false, float tracking = 0)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        if (tracking > 0)
        {
            // Letter-spacing: lay glyphs out one by one (no reliance on special space glyphs).
            var widths = text.Select(ch => font.MeasureText(ch.ToString())).ToArray();
            float total = widths.Sum() + tracking * (text.Length - 1);
            float cx = align switch { SKTextAlign.Right => x - total, SKTextAlign.Center => x - total / 2, _ => x };
            using var p = new SKPaint { Color = color, IsAntialias = true };
            for (int i = 0; i < text.Length; i++)
            {
                canvas.DrawText(text[i].ToString(), cx, y, SKTextAlign.Left, font, p);
                cx += widths[i] + tracking;
            }
            return;
        }
        if (halo)
        {
            using var h = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = size * 0.33f, StrokeJoin = SKStrokeJoin.Round };
            canvas.DrawText(text, x, y, align, font, h);
        }
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, paint);
    }

    static IEnumerable<string> Wrap(string text, int width)
    {
        var line = "";
        foreach (var word in text.Split(' '))
        {
            if (line.Length + word.Length + 1 > width && line.Length > 0) { yield return line; line = word; }
            else line = line.Length == 0 ? word : line + " " + word;
        }
        if (line.Length > 0) yield return line;
    }
}

/// <summary>The greens' slope colours. Green to red is the default; cream to plum only ever gets darker, so it reads for a
/// golfer who can't tell red from green, and on a grey printer.</summary>
public enum SlopeColours { GreenToRed, CreamToPlum }

/// <summary>
/// Slope colour ramps (0–8 %). Values above the top stop clamp to it.
/// </summary>
public static class SlopePalette
{
    public const double MaxPct = 8;

    public static readonly (double Pct, SKColor Colour)[] Stops =
    [
        (0.0, new SKColor(35, 112, 64)), (1.25, new SKColor(48, 139, 67)), (2.25, new SKColor(77, 160, 68)),
        (3.0, new SKColor(116, 177, 66)), (3.3, new SKColor(160, 187, 63)), (3.5, new SKColor(207, 194, 58)),
        (4.25, new SKColor(235, 171, 50)), (5.25, new SKColor(238, 127, 45)), (6.25, new SKColor(224, 81, 42)),
        (7.25, new SKColor(199, 51, 43)), (8.0, new SKColor(161, 35, 43)),
    ];

    static readonly (double Pct, SKColor Colour)[] CreamToPlum =
    [
        (0.0, new SKColor(253, 247, 226)), (2.0, new SKColor(246, 220, 150)), (3.3, new SKColor(240, 186, 92)),
        (4.5, new SKColor(222, 132, 72)), (6.0, new SKColor(170, 68, 92)), (8.0, new SKColor(74, 22, 84)),
    ];

    public static (double Pct, SKColor Colour)[] StopsOf(SlopeColours colours) => colours == SlopeColours.CreamToPlum ? CreamToPlum : Stops;

    public static SKColor Colour(double slopePct, SlopeColours colours = SlopeColours.GreenToRed)
    {
        var stops = StopsOf(colours);
        if (!double.IsFinite(slopePct) || slopePct <= stops[0].Pct) return stops[0].Colour;
        for (int i = 1; i < stops.Length; i++)
        {
            if (slopePct > stops[i].Pct) continue;
            var (p0, c0) = stops[i - 1];
            var (p1, c1) = stops[i];
            double t = (slopePct - p0) / (p1 - p0);
            return new SKColor(Lerp(c0.Red, c1.Red, t), Lerp(c0.Green, c1.Green, t), Lerp(c0.Blue, c1.Blue, t));
        }
        return stops[^1].Colour;
    }

    static byte Lerp(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);
}

/// <summary>
/// The single world→page transform: rotates so the approach points up the page,
/// fits the green outline into a rectangle, and flips Z (world north-up) to
/// canvas Y (down) exactly once.
/// </summary>
public class GreenView
{
    readonly Vec2 _centre, _forward, _right;
    readonly SKPoint _pageCentre;
    public float PointsPerMetre { get; protected init; }

    protected GreenView() { _forward = new Vec2(0, 1); _right = new Vec2(1, 0); }

    /// <param name="pointsPerMetre">A fixed scale (the one-scale sheet); null fits the green to <paramref name="rect"/>.</param>
    public GreenView(GreenAnalysis a, SKRect rect, float? pointsPerMetre = null)
    {
        _forward = a.Forward;
        _right = new Vec2(a.Forward.Z, -a.Forward.X);
        double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
        foreach (var p in a.Outline)
        {
            double u = Dot(p, _right), v = Dot(p, _forward);
            minU = Math.Min(minU, u); maxU = Math.Max(maxU, u);
            minV = Math.Min(minV, v); maxV = Math.Max(maxV, v);
        }
        double midU = (minU + maxU) / 2, midV = (minV + maxV) / 2;
        _centre = _right * midU + _forward * midV;
        const double pad = 1.08;
        PointsPerMetre = pointsPerMetre ?? (float)Math.Min(rect.Width / ((maxU - minU) * pad), rect.Height / ((maxV - minV) * pad));
        _pageCentre = new SKPoint(rect.MidX, rect.MidY);
    }

    static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Z * b.Z;

    public virtual SKPoint Map(Vec2 world)
    {
        var d = world - _centre;
        return new SKPoint(
            _pageCentre.X + (float)(Dot(d, _right) * PointsPerMetre),
            _pageCentre.Y - (float)(Dot(d, _forward) * PointsPerMetre));
    }

    public SKPath Path(IReadOnlyList<Vec2> points, bool close)
    {
        using var builder = new SKPathBuilder();
        if (points.Count > 0)
        {
            builder.MoveTo(Map(points[0]));
            for (int i = 1; i < points.Count; i++) builder.LineTo(Map(points[i]));
            if (close) builder.Close();
        }
        return builder.Detach();
    }

    /// <summary>Unrotated view centred on the canvas origin (legend samples).</summary>
    public sealed class Fixed : GreenView
    {
        public Fixed(float pointsPerMetre) { PointsPerMetre = pointsPerMetre; }
        public override SKPoint Map(Vec2 world) => new((float)(world.X * PointsPerMetre), (float)(-world.Z * PointsPerMetre));
    }
}

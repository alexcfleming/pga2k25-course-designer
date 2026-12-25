using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Strantz Style scorecard map: a thin, colourless ink routing plan inside a dark tooled-leather frame, inspired by the
/// routing plans of Michael Strantz Studios. Fairways are two separate wandering lines, never parallel; water is bare paper
/// behind the heaviest line; marsh and woods are the only tone. 14 × 11 in landscape; page units are 1/100 in. The frame is
/// drawn in StrantzPlanRenderer.Frame.cs. No artwork, lettering or marks of the studio or its clubs are used.
/// </summary>
public sealed partial class StrantzPlanRenderer : IDisposable
{
    public const float PageW = 1400, PageH = 1100;
    public const string StyleCredit = "Inspired by Michael Strantz Studios";
    const double YardsPerMetre = 1 / 0.9144;

    public static readonly SKColor Paper = SKColor.Parse("#F4F2EC"), Margin = SKColor.Parse("#FBFAF6"), White = SKColor.Parse("#FEFDF9"),
        Ink = SKColor.Parse("#17161A"), PlanInk = SKColor.Parse("#2C2B31"), Pencil = SKColor.Parse("#85848A"), Gap = SKColor.Parse("#E3E2DE"),
        Leather = SKColor.Parse("#1B1A1C"), Cord = SKColor.Parse("#EFECE2");

    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>Islands in the sand under this many square metres are filled.</summary>
    const double SandIslandSquareMetres = 220;
    /// <summary>Sand over this size (1,500 sq yd) is stippled; left bare it reads as a pond.</summary>
    const double LargeSandSquareMetres = 1254;
    /// <summary>Trees and bushes farther than this (m) from a line of play are left out.</summary>
    const double WoodsReachMetres = 120;
    const double SmallestWoodSquareMetres = 170;

    // The opening in the frame. Its top edge is the yoke's curve.
    const float Left = 74, Right = PageW - 74, Top = 96, Bottom = PageH - 138;
    static readonly SKPoint PlateAt = new(PageW / 2, 152), SealAt = new(Left + 90, Bottom - 90);
    const float PlateRadius = 112, SealRadius = 73;
    static readonly SKRect LassoBox = new(0, 0, 200, 262);

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<Hole> _holes;
    readonly SKTypeface _title, _western, _serif, _script;
    readonly float[] _noise = new float[4096];
    Random _random = new(1);
    float _start;

    public SKSize Page { get; } = new(PageW, PageH);
    public MapProjection Projection { get; }
    /// <summary>The sea's outlines (fill even-odd); empty inland.</summary>
    public IReadOnlyList<List<Vec2>> Sea { get; }
    /// <summary>Where each hole's number was printed; filled by <see cref="Draw"/>.</summary>
    public IReadOnlyDictionary<int, SKPoint> NumberSpots => _numberSpots;
    readonly Dictionary<int, SKPoint> _numberSpots = [];

    public StrantzPlanRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        Projection = Place();
        var field = OcmPlanRenderer.Ground(course, Projection, Page, out var heights);
        Sea = OcmPlanRenderer.SeaRings(field, heights, TerrainReplay.DetectSeaLevel(course) + 0.05);

        _title = Bundled("clubmap", "Sancreek-Regular.ttf") ?? SKTypeface.FromFamilyName("Georgia", SKFontStyle.Bold);
        _western = Bundled("record", "Rye-Regular.ttf") ?? SKTypeface.FromFamilyName("Georgia", SKFontStyle.Bold);
        _serif = Bundled("sketches", "OldStandard-Bold.ttf") ?? SKTypeface.FromFamilyName("Georgia", SKFontStyle.Bold);
        _script = Bundled("sketches", "Caveat[wght].ttf") ?? SKTypeface.FromFamilyName("Segoe Script", SKFontStyle.Normal);
    }

    public void Dispose() { _title.Dispose(); _western.Dispose(); _serif.Dispose(); _script.Dispose(); }

    static SKTypeface? Bundled(string family, string file)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", family, file);
        return File.Exists(path) ? SKTypeface.FromFile(path) : null;
    }

    // ---- fitting the course inside the frame ----------------------------------------------------------------------

    /// <summary>The yoke's lower edge: a shallow curve either side of the title plate.</summary>
    static float Yoke(float x)
    {
        float u = Math.Abs(x - PageW / 2) / (Right - PageW / 2);
        return Top + 92 + 38 * MathF.Cos((u - 0.46f) * MathF.PI * 2.1f);
    }

    /// <summary>True where golf may go: on the paper, clear of the yoke, the title plate, the seal and the lasso.</summary>
    public static bool IsOpen(SKPoint p) =>
        p.X >= Left + 20 && p.X <= Right - 20 && p.Y <= Bottom - 18 && p.Y > Yoke(p.X) + 18 && !LassoBox.Contains(p)
        && SKPoint.Distance(p, PlateAt) > PlateRadius + 26 && SKPoint.Distance(p, SealAt) > SealRadius + 14;

    /// <summary>The largest scale, over every turn within 90° of north-up, at which all the golf lies in the open.</summary>
    MapProjection Place()
    {
        var golf = OcmPlanRenderer.GolfPoints(_layers);
        var room = new SKRect(Left + 22, Top + 60, Right - 22, Bottom - 20);
        var mid = new SKPoint(room.MidX, room.MidY);
        IEnumerable<double> turns = _o.AutoRotate ? Enumerable.Range(-18, 37).Select(i => i * 5.0).OrderBy(Math.Abs) : [0.0];
        MapProjection? best = null;
        foreach (double turn in turns)
        {
            var full = MapProjection.Fit(golf, room, MapProjection.NorthUpRotation + turn, 1.0);
            var centre = full.Unmap(mid);
            var page = golf.Select(full.Map).ToArray();
            for (float s = 1; s > 0.45f && (best is null || full.PointsPerMetre * s > best.PointsPerMetre * 1.001f); s -= 0.01f)
            {
                var at = page.Select(p => new SKPoint(mid.X + (p.X - mid.X) * s, mid.Y + (p.Y - mid.Y) * s)).ToArray();
                float left = room.Left - at.Min(p => p.X), right = room.Right - at.Max(p => p.X), top = room.Top - at.Min(p => p.Y), bottom = room.Bottom - at.Max(p => p.Y);
                float nearest = float.MaxValue; SKPoint shift = default;
                for (float dx = left; dx <= right + 0.5f; dx += 12)
                    for (float dy = top; dy <= bottom + 0.5f; dy += 10)
                    {
                        float off = dx * dx + (dy - 16) * (dy - 16);   // a little low, so the property line shows under the yoke
                        if (off >= nearest || !at.All(p => IsOpen(new SKPoint(p.X + dx, p.Y + dy)))) continue;
                        nearest = off; shift = new SKPoint(dx, dy);
                    }
                if (nearest == float.MaxValue) continue;
                best = MapProjection.Place(MapProjection.NorthUpRotation + turn, centre, full.PointsPerMetre * s, new SKPoint(mid.X + shift.X, mid.Y + shift.Y));
                break;
            }
        }
        if (best is not null) return best;
        // Nothing clears at any size (a very odd shape): keep it below the yoke and accept the corners.
        var low = new SKRect(Left + 22, 290, Right - 22, Bottom - 20);
        return MapProjection.Fit(golf, low, _o.AutoRotate ? MapProjection.BestRotation(golf, low) : MapProjection.NorthUpRotation, 1.0);
    }

    // ---- the pen --------------------------------------------------------------------------------------------------

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    static SKColor Tone(byte grey, double strength) => new(grey, grey, grey, (byte)Math.Clamp(strength * 255, 0, 255));

    float Rnd() => (float)_random.NextDouble();

    /// <summary>Smooth noise in −1..1, one bend per unit of <paramref name="t"/>.</summary>
    float Noise(float t)
    {
        int i = (int)MathF.Floor(t);
        float f = t - i, u = f * f * (3 - 2 * f);
        return _noise[i & 4095] * (1 - u) + _noise[(i + 1) & 4095] * u;
    }

    /// <summary>The line redrawn by hand: a point every <paramref name="step"/>, each wandering up to <paramref name="amount"/> off the true line.</summary>
    List<SKPoint> Wander(IReadOnlyList<SKPoint> pts, bool closed, float amount, float step = 2.4f)
    {
        var o = new List<SKPoint>();
        float along = 0, done = 0;
        _start += 97.3f;
        int n = closed ? pts.Count + 1 : pts.Count;
        for (int i = 1; i < n; i++)
        {
            SKPoint a = pts[i - 1], b = pts[i % pts.Count];
            float leg = SKPoint.Distance(a, b);
            if (leg <= 0) continue;
            for (; along < leg; along += step, done += step)
            {
                float m = done * 0.11f + _start, t = along / leg;
                o.Add(new SKPoint(a.X + (b.X - a.X) * t + Noise(m) * amount, a.Y + (b.Y - a.Y) * t + Noise(m + 500) * amount));
            }
            along -= leg;
        }
        if (!closed && pts.Count > 0) o.Add(pts[^1]);
        return o;
    }

    List<List<SKPoint>> Rings(IEnumerable<IReadOnlyList<Vec2>> rings, float amount, float step = 2.4f) =>
        rings.Where(r => r.Count >= 3).Select(r => Wander(r.Select(Projection.Map).ToList(), true, amount, step)).Where(r => r.Count > 4).ToList();

    static SKPath PathOf(IEnumerable<IReadOnlyList<SKPoint>> lines, bool close = true)
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (var l in lines.Where(l => l.Count >= 2)) b.AddPoly(l.ToArray(), close);
        return b.Detach();
    }

    /// <summary>Ink lines whose weight swells and thins along their length.</summary>
    void Pen(SKCanvas canvas, IEnumerable<IReadOnlyList<SKPoint>> lines, float width, SKColor colour, bool closed = true)
    {
        const int weights = 7, run = 3;
        var paths = Enumerable.Range(0, weights).Select(_ => new SKPathBuilder()).ToArray();
        foreach (var l in lines)
        {
            _start += 31;
            int n = closed ? l.Count : l.Count - 1;
            for (int i = 0; i < n; i += run)
            {
                var b = paths[Math.Clamp((int)((Noise(i * 0.05f + _start) + 1) / 2 * weights), 0, weights - 1)];
                b.MoveTo(l[i]);
                for (int k = 1; k <= run && i + k <= n; k++) b.LineTo(l[(i + k) % l.Count]);
            }
        }
        for (int w = 0; w < weights; w++)
        {
            using var path = paths[w].Detach();
            using var pen = Stroke(colour, width * (1 + 0.42f * ((w + 0.5f) / weights * 2 - 1)));
            canvas.DrawPath(path, pen);
            paths[w].Dispose();
        }
    }

    /// <summary>The outline of a band round some lines whose half-width changes point by point.</summary>
    static List<List<SKPoint>> Band(IEnumerable<(SKPoint At, float Reach)> spots)
    {
        var discs = spots.Where(s => s.At.X > -20 && s.At.X < PageW + 20 && s.At.Y > -20 && s.At.Y < PageH + 20)
            .Select(s => new Disc(new Vec2(s.At.X, s.At.Y), s.Reach)).ToList();
        if (discs.Count == 0) return [];
        // The merger leaves room for its own rounding but not for a disc's size: two empty discs keep the edge off its grid.
        double most = discs.Max(d => d.Radius) + 2;
        discs.Add(new Disc(new Vec2(discs.Min(d => d.Centre.X) - most, discs.Min(d => d.Centre.Z) - most), 0));
        discs.Add(new Disc(new Vec2(discs.Max(d => d.Centre.X) + most, discs.Max(d => d.Centre.Z) + most), 0));
        return ShapeMerger.Merge([], [], discs, closeRadius: 0.4, smooth: 0.4, cell: 0.4).Select(r =>
        {
            var kept = new List<SKPoint>();
            foreach (var v in r)
            {
                var p = new SKPoint((float)v.X, (float)v.Z);
                if (kept.Count == 0 || SKPoint.Distance(kept[^1], p) >= 0.9f) kept.Add(p);
            }
            return kept;
        }).Where(r => r.Count > 3).ToList();
    }

    /// <summary>A shape as a half-unit bitmap, for asking whether thousands of dots fall in it.</summary>
    sealed class Mask : IDisposable
    {
        const float Scale = 2;
        readonly SKBitmap _map = new(new SKImageInfo((int)(PageW * Scale), (int)(PageH * Scale), SKColorType.Gray8, SKAlphaType.Opaque));

        public Mask(SKPath path)
        {
            using var canvas = new SKCanvas(_map);
            canvas.Clear(SKColors.Black); canvas.Scale(Scale);
            using var fill = Fill(SKColors.White);
            canvas.DrawPath(path, fill);
        }

        public bool Has(float x, float y)
        {
            int px = (int)(x * Scale), py = (int)(y * Scale);
            return px >= 0 && py >= 0 && px < _map.Width && py < _map.Height && _map.GetPixelSpan()[py * _map.RowBytes + px] >= 128;
        }

        public void Dispose() => _map.Dispose();
    }

    // ---- drawing --------------------------------------------------------------------------------------------------

    /// <summary>Draws the sheet. A PDF takes the leather as a picture, or its thousands of grain marks would swamp the file.</summary>
    public void Draw(SKCanvas canvas, bool leatherAsImage = false)
    {
        // The same course always draws the same way.
        _random = new Random(1938); _start = 0;
        for (int i = 0; i < _noise.Length; i++) _noise[i] = Rnd() * 2 - 1;

        if (leatherAsImage)
        {
            using var surface = SKSurface.Create(new SKImageInfo((int)PageW * 2, (int)PageH * 2));
            surface.Canvas.Scale(2);
            DrawLeather(surface.Canvas);
            using var shot = surface.Snapshot();
            using var jpeg = shot.Encode(SKEncodedImageFormat.Jpeg, 88);
            using var picture = SKImage.FromEncodedData(jpeg);
            canvas.DrawImage(picture, new SKRect(0, 0, PageW, PageH), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        else DrawLeather(canvas);

        using var opening = Opening();
        using (var f = Fill(Paper)) canvas.DrawPath(opening, f);
        canvas.Save();
        canvas.ClipPath(opening, antialias: true);
        DrawPlan(canvas);
        // The frame stands a little above the paper.
        using (var shade = Stroke(SKColors.Black.WithAlpha(110), 9)) { shade.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4.5f); canvas.Translate(0, 2); canvas.DrawPath(opening, shade); }
        canvas.Restore();

        DrawCords(canvas);
        DrawPlate(canvas);
        DrawSeal(canvas);
        DrawCard(canvas);
    }

    static SKPath Opening()
    {
        using var b = new SKPathBuilder();
        b.MoveTo(Left, Bottom);
        for (float x = Left; x <= Right; x += 4) b.LineTo(x, Yoke(x));
        b.LineTo(Right, Bottom); b.Close();
        return b.Detach();
    }

    void DrawPlan(SKCanvas canvas)
    {
        using var woods = DrawWoods(canvas);
        DrawSea(canvas);
        if (_o.ShowPaths) DrawPaths(canvas);
        using var fairways = DrawFairways(canvas);
        DrawWater(canvas);
        using var sand = DrawSand(canvas);
        var lines = _layers.Holes.Where(h => h.Route.Count >= 2).Select(h =>
        {
            var pts = h.Route.Select(Projection.Map).ToList();
            if (h.Hole.Pins.Count > 0) pts[^1] = Projection.Map(h.Hole.Pins[0]);
            return (h.Hole.Number, Points: pts);
        }).ToList();
        Pen(canvas, lines.Select(l => Wander(l.Points, false, 0.25f)), 0.95f, Pencil, closed: false);
        DrawTees(canvas);
        using var greens = DrawGreens(canvas);
        if (_holes.Count > 0)
        {
            using var parcel = Projection.Path(PortraitParcel.Build(_layers), true);
            using var line = Stroke(Ink, 1.45f);
            line.StrokeCap = SKStrokeCap.Butt;
            line.PathEffect = SKPathEffect.CreateDash([17, 4.5f, 2.6f, 3.2f, 2.6f, 4.5f], 0);
            canvas.DrawPath(parcel, line);
        }
        DrawNumbers(canvas, lines, greens, sand, fairways, woods);
    }

    /// <summary>Marsh and woods: a soft grey with short flat dashes and a scalloped edge, the plan's only tone.</summary>
    Mask DrawWoods(SKCanvas canvas)
    {
        bool Near(PlacedObject o) => _holes.Count == 0 || _layers.DistanceToPlay(o.Position) < WoodsReachMetres;
        var plants = _course.PlacedObjects.Where(Landscape.IsTree).Where(Near).ToList();
        var trees = plants.Select(o => (At: Projection.Map(o.Position), o.Scale)).OrderBy(t => t.At.Y).ThenBy(t => t.At.X).ToList();
        if (plants.Count < OcmPlanRenderer.FewTrees) plants.AddRange(_course.PlacedObjects.Where(Landscape.IsBush).Where(Near));
        var masses = plants.Count == 0 ? [] : ShapeMerger.Merge([], [], plants.Select(o => new Disc(o.Position, 4)).ToList(), closeRadius: 6, smooth: 2, cell: 2)
            .Where(r => Geometry.Area(r) > SmallestWoodSquareMetres).ToList();
        var rings = Rings(masses, 1.1f);
        using var path = PathOf(rings);
        var mask = new Mask(path);
        if (rings.Count == 0) { DrawCrowns(canvas, trees, mask); return mask; }

        using (var wash = Fill(Tone(120, 0.24))) canvas.DrawPath(path, wash);
        canvas.Save();
        canvas.ClipPath(path, antialias: true);
        for (int i = 0; i < 2600; i++)
        {
            float x = Left + Rnd() * (Right - Left), y = Top + Rnd() * (Bottom - Top), a = 6 + Rnd() * 16, b = 2 + Rnd() * 5;
            using var cloud = Fill(Tone((byte)(Rnd() < 0.5f ? 72 : 254), 0.05 + 0.07 * Rnd()));
            if (mask.Has(x, y)) canvas.DrawOval(x, y, a, b, cloud);
        }
        canvas.Restore();
        foreach (var (grey, strength, width) in new[] { (52, 0.45, 0.6f), (52, 0.6, 0.75f), (52, 0.75, 0.9f) })
        {
            using var b = new SKPathBuilder();
            for (float y = Top; y < Bottom; y += 4.6f * 3)
                for (float x = Left; x < Right; x += 8.5f)
                {
                    if (Rnd() < 0.15f) continue;
                    float px = x + Rnd() * 6, py = y + Rnd() * 3 + (width - 0.6f) / 0.15f * 4.6f, l = 2 + Rnd() * 2.4f;
                    if (mask.Has(px, py) && mask.Has(px + l, py) && !trees.Exists(t => Math.Abs(t.At.X - px) < 9 && Math.Abs(t.At.Y - py) < 9)) { b.MoveTo(px, py); b.LineTo(px + l, py + Rnd() * 0.6f - 0.3f); }
                }
            using var dashes = b.Detach(); using var pen = Stroke(Tone((byte)grey, strength), width);
            canvas.DrawPath(dashes, pen);
        }
        Scallop(canvas, rings, mask);
        DrawCrowns(canvas, trees, mask);
        return mask;
    }

    /// <summary>Each tree as a small inked crown at its own place, open at the upper left and shaded at the lower right. A lone one stands on bare paper.</summary>
    void DrawCrowns(SKCanvas canvas, List<(SKPoint At, double Scale)> trees, Mask woods)
    {
        float scale = Projection.PointsPerMetre; var pen = new Random(77); var kept = new List<(SKPoint At, float R)>();
        foreach (var (at, size) in trees)
        {
            float r = Math.Clamp((float)(3.6 * Math.Clamp(size, 0.75, 1.5)) * scale, 2.6f, 5.2f);
            if (!kept.Exists(q => SKPoint.Distance(q.At, at) < (q.R + r) * 0.72f)) kept.Add((at, r));
        }
        using var paper = Fill(Tone(246, 0.95)); using var shade = Fill(Tone(72, 0.62)); using var line = Stroke(SKColor.Parse("#3E3E45"), 0.75f);
        foreach (var (at, r) in kept)
        {
            float turn = pen.NextSingle() * MathF.Tau; int lobes = 5 + pen.Next(3);
            using var b = new SKPathBuilder();
            b.AddPoly(Enumerable.Range(0, 30).Select(i =>
            {
                float t = i * MathF.Tau / 30, q = r * (0.84f + 0.24f * MathF.Abs(MathF.Sin(t * lobes / 2 + turn)));
                return new SKPoint(at.X + q * MathF.Cos(t), at.Y + q * MathF.Sin(t));
            }).ToArray(), close: true);
            using var crown = b.Detach();
            canvas.DrawPath(crown, paper);
            canvas.Save(); canvas.ClipPath(crown, antialias: true); canvas.DrawCircle(at.X + r * 0.62f, at.Y + r * 0.62f, r * 0.95f, shade); canvas.Restore();
            canvas.DrawPath(crown, line);
        }
    }

    void Scallop(SKCanvas canvas, List<List<SKPoint>> rings, Mask inside)
    {
        using var b = new SKPathBuilder();
        foreach (var q in rings)
        {
            for (int i = 0; i < q.Count;)
            {
                int s = Math.Max(2, (int)MathF.Round(6.5f * (0.6f + 0.9f * Rnd()) / 2.4f));
                SKPoint a = q[i], z = q[(i + s) % q.Count];
                float dx = z.X - a.X, dy = z.Y - a.Y, l = MathF.Max(0.01f, MathF.Sqrt(dx * dx + dy * dy)), h = 2.2f * (0.5f + Rnd());
                var mid = new SKPoint((a.X + z.X) / 2, (a.Y + z.Y) / 2);
                // Each scallop bulges away from the mass, whichever way round its outline runs.
                if (inside.Has(mid.X - dy / l * 2, mid.Y + dx / l * 2)) h = -h;
                b.MoveTo(a); b.QuadTo(new SKPoint(mid.X - dy / l * h, mid.Y + dx / l * h), z);
                i += s;
            }
        }
        using var edge = b.Detach(); using var pen = Stroke(SKColor.Parse("#5C5C62"), 0.95f);
        canvas.DrawPath(edge, pen);
    }

    /// <summary>The sea is bare paper behind the heaviest line on the plan, with two faint lines drifting offshore.</summary>
    void DrawSea(SKCanvas canvas)
    {
        if (Sea.Count == 0) return;
        canvas.Save();
        canvas.ClipRect(LassoBox, SKClipOperation.Difference);   // a scrap of coast inside the lasso's loops reads as a mistake
        var bank = Rings(Sea, 1.5f);
        using var sea = PathOf(bank);
        using (var f = Fill(Paper)) canvas.DrawPath(sea, f);
        canvas.Save();
        canvas.ClipPath(sea, antialias: true);
        foreach (var (reach, drift, colour, seed) in new[] { (11f, 5.5f, "#A9A8AB", 300f), (5.6f, 3.6f, "#7F7E83", 1300f) })
        {
            using var echo = PathOf(Band(bank.SelectMany(q => q.Select((p, i) => (p, Math.Max(1.5f, reach + drift * Noise(i * 0.04f + seed) + 1.6f * Noise(i * 0.14f + seed + 99)))))));
            using var pen = Stroke(SKColor.Parse(colour), 0.75f);
            canvas.DrawPath(echo, pen);
        }
        canvas.Restore();
        Pen(canvas, bank, 2.7f, Ink);
        canvas.Restore();
    }

    void DrawPaths(SKCanvas canvas)
    {
        using var lines = PathOf(_layers.TrimToPlay(_layers.Paths, _o.PathReachMetres).Where(r => r.Points.Count >= 2)
            .Select(r => Wander(r.Points.Select(Projection.Map).ToList(), false, 0.7f)), close: false);
        using (var s = Stroke(SKColor.Parse("#8A898D"), 2.7f)) canvas.DrawPath(lines, s);
        using (var s = Stroke(Paper, 1.5f)) canvas.DrawPath(lines, s);
        using var roads = PathOf(_layers.TrimToPlay(_layers.Roads, 200).Where(r => r.Points.Count >= 2)
            .Select(r => Wander(r.Points.Select(Projection.Map).ToList(), false, 0.7f)), close: false);
        using (var s = Stroke(SKColor.Parse("#77767B"), 5.4f)) canvas.DrawPath(roads, s);
        using (var s = Stroke(Paper, 3.8f)) canvas.DrawPath(roads, s);
    }

    /// <summary>
    /// Two ink lines round each fairway. The outer one is its own line: its distance from the fairway's edge drifts from
    /// touching to a tenth of an inch, so the pair never runs parallel.
    /// </summary>
    Mask DrawFairways(SKCanvas canvas)
    {
        // Fairways the holes don't play are left off, unless the course has no holes yet.
        var played = _layers.Fairways.Where(f => f.Count >= 3 && (_holes.Count == 0 || f.Any(p => _layers.DistanceToPlay(p) <= 40))).Select(f => (IReadOnlyList<Vec2>)f).ToList();
        var rings = Rings(ShapeMerger.Merge(played, [], [], closeRadius: 0.3, smooth: 0.6, cell: 1), 1).Select(r => Wander(r, true, 1.5f, 1.2f)).ToList();
        using var path = PathOf(rings);
        var spots = new List<(SKPoint, float)>();
        foreach (var q in rings)
        {
            _start += 211;
            for (int i = 0; i < q.Count; i++)
            {
                float reach = Math.Clamp(4 + 4.4f * Noise(i * 0.027f + _start) + 2.9f * Noise(i * 0.052f + _start + 900) + 0.9f * Noise(i * 0.16f + _start + 1700), 0.3f, 10);
                float ends = Math.Min(1, Math.Min(i, q.Count - i) / 25f);   // so the line meets itself where the outline closes
                spots.Add((q[i], 2.6f + (reach - 2.6f) * ends));
            }
        }
        var outer = Band(spots);
        using (var band = PathOf(outer)) using (var f = Fill(Gap)) canvas.DrawPath(band, f);
        Pen(canvas, outer, 0.95f, SKColor.Parse("#3A393F"));
        using (var f = Fill(Paper)) canvas.DrawPath(path, f);
        Pen(canvas, rings, 1.15f, PlanInk);
        return new Mask(path);
    }

    /// <summary>Ponds and creeks are bare paper inside a heavy, uneven bank line; a pond's islands keep theirs.</summary>
    void DrawWater(SKCanvas canvas)
    {
        foreach (var r in _layers.TrimToPlay(_layers.WaterRibbons, 60).Where(r => r.Points.Count >= 2))
        {
            using var path = PathOf([Wander(r.Points.Select(Projection.Map).ToList(), false, 0.8f)], close: false);
            float w = Math.Max(1.6f, (float)r.Width * Projection.PointsPerMetre);
            using (var bank = Stroke(Ink, w + 3.2f)) canvas.DrawPath(path, bank);
            using (var fill = Stroke(Paper, w)) canvas.DrawPath(path, fill);
        }
        bool Near(IReadOnlyList<Vec2> r) => r.Count >= 3 && (_holes.Count == 0 || r.Any(p => _layers.DistanceToPlay(p) <= WoodsReachMetres));
        void Pond(IEnumerable<IReadOnlyList<Vec2>> outlines)
        {
            var shores = Rings(outlines.Where(Near), 0.9f);
            using (var water = PathOf(shores)) using (var f = Fill(Paper)) canvas.DrawPath(water, f);
            Pen(canvas, shores, 2.5f, Ink);
        }
        foreach (var area in _layers.WaterAreas) Pond([area]);
        foreach (var body in _layers.WaterBodies) Pond(body);
        for (int i = 0; i < _layers.WaterWalls.Count; i++)
        {
            // Turf drawn after a walled pond lies on top of it.
            canvas.Save();
            foreach (var over in _layers.WaterWallOver[i]) { using var turf = Projection.Path(over, true); canvas.ClipPath(turf, SKClipOperation.Difference, antialias: true); }
            Pond([_layers.WaterWalls[i]]);
            canvas.Restore();
        }
    }

    /// <summary>Bunkers are small plain rings on the fairway's edge. Large sand is stippled.</summary>
    Mask DrawSand(SKCanvas canvas)
    {
        var merged = OcmPlanRenderer.WithoutIslands(_layers.MergedBunkers(_o.MergeBunkers ? Math.Min(BunkerMergeMetres, _o.BunkerMergeMetres) : 1), SandIslandSquareMetres);
        var shapes = OcmPlanRenderer.Nested(merged.Where(r => r.Count > 3 && (_holes.Count == 0 || r.Any(p => _layers.DistanceToPlay(p) <= 60))).ToList());
        var rings = shapes.Select(s => Wander(s.Ring.Select(Projection.Map).ToList(), true, 0.8f, 1.6f)).ToList();
        using var path = PathOf(rings);
        using (var rim = Stroke(SKColor.Parse("#A5A4A8"), 3.2f)) canvas.DrawPath(path, rim);
        using (var f = Fill(White)) canvas.DrawPath(path, f);

        var large = shapes.Where(s => !s.IsHole && s.Area > LargeSandSquareMetres).ToList();
        using (var fields = PathOf(shapes.Select((s, i) => (s, i)).Where(x => large.Contains(x.s) || x.s.IsHole && large.Any(l => Geometry.Contains(l.Ring, x.s.Ring[0]))).Select(x => rings[x.i])))
        using (var mask = new Mask(fields))
        {
            var dots = new[] { new List<SKPoint>(), new List<SKPoint>(), new List<SKPoint>() };
            if (large.Count > 0)
                for (float y = Top; y < Bottom; y += 3.7f)
                    for (float x = Left; x < Right; x += 3.7f)
                    {
                        var p = new SKPoint(x + Rnd() * 3.4f, y + Rnd() * 3.4f);
                        if (mask.Has(p.X, p.Y)) dots[_random.Next(3)].Add(p);
                    }
            for (int i = 0; i < 3; i++)
            {
                using var dot = Stroke(new SKColor(40, 39, 46, (byte)(125 + 40 * i)), 0.95f + 0.2f * i);
                if (dots[i].Count > 0) canvas.DrawPoints(SKPointMode.Points, dots[i].ToArray(), dot);
            }
        }
        Pen(canvas, rings, 1.15f, SKColor.Parse("#26252B"));
        return new Mask(path);
    }

    void DrawTees(SKCanvas canvas)
    {
        using var fill = Fill(SKColor.Parse("#C4C3BF")); using var edge = Stroke(Ink, 1);
        var pad = new SKRect(-4.6f, -2.9f, 4.6f, 2.9f);
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
            foreach (var tee in h.Hole.Tees)
            {
                SKPoint at = Projection.Map(tee), aim = Projection.Map(h.Route[1]);
                canvas.Save();
                canvas.Translate(at.X, at.Y);
                canvas.RotateRadians(MathF.Atan2(aim.Y - at.Y, aim.X - at.X));
                canvas.DrawRoundRect(pad, 2.2f, 2.2f, fill); canvas.DrawRoundRect(pad, 2.2f, 2.2f, edge);
                canvas.Restore();
            }
    }

    Mask DrawGreens(SKCanvas canvas)
    {
        var rings = Rings(_layers.Greens.Where(g => _holes.Count == 0 || g.Any(p => _layers.DistanceToPlay(p) <= 40)), 0.5f);
        using var path = PathOf(rings);
        using (var s = Stroke(Ink, 6.4f)) canvas.DrawPath(path, s);
        using (var s = Stroke(Paper, 3.4f)) canvas.DrawPath(path, s);
        using (var f = Fill(White)) canvas.DrawPath(path, f);
        Pen(canvas, rings, 1.9f, Ink);
        return new Mask(path);
    }

    /// <summary>
    /// Bold numbers sitting on their lines of play. Each slides along its own line, from the middle outwards, to the spot
    /// that best clears greens, sand, tees, fairway edges, other numbers and other lines.
    /// </summary>
    void DrawNumbers(SKCanvas canvas, List<(int Number, List<SKPoint> Points)> lines, Mask greens, Mask sand, Mask fairways, Mask woods)
    {
        _numberSpots.Clear();
        using var font = new SKFont(_serif, 19) { Subpixel = true };
        using var halo = Stroke(Paper, 5.5f); using var ink = Fill(Ink);
        var round = Enumerable.Range(0, 12).Select(i => new SKPoint(13 * MathF.Cos(i * MathF.PI / 6), 11 * MathF.Sin(i * MathF.PI / 6))).Append(default).ToList();
        var tees = _holes.SelectMany(h => h.Tees).Select(Projection.Map).ToList();
        foreach (var (number, pts) in lines)
        {
            double least = double.MaxValue; SKPoint best = default;
            for (int j = 0; j <= 40; j++)
            {
                float share = 0.5f + (j % 2 == 1 ? 1 : -1) * ((j + 1) / 2) * 0.0175f;
                var p = OcmPlanRenderer.Along(pts, share);
                double cost = Math.Abs(share - 0.5) * 10;
                int onGrass = 0;
                foreach (var o in round)
                {
                    float x = p.X + o.X, y = p.Y + o.Y;
                    if (greens.Has(x, y)) cost += 8;
                    if (sand.Has(x, y)) cost += 4;
                    if (woods.Has(x, y)) cost += 0.6;
                    if (fairways.Has(x, y)) onGrass++;
                    if (!IsOpen(new SKPoint(x, y))) cost += 8;
                }
                if (onGrass > 0 && onGrass < round.Count) cost += 1.6;
                cost += 30 * _numberSpots.Values.Count(o => SKPoint.Distance(o, p) < 32) + 10 * tees.Count(t => SKPoint.Distance(t, p) < 17);
                cost += 3 * lines.Where(l => l.Number != number).Sum(l => l.Points.Zip(l.Points.Skip(1)).Count(s => ToSegment(p, s.First, s.Second) < 13));
                if (cost < least) (least, best) = (cost, p);
            }
            _numberSpots[number] = best;
            string text = number.ToString(CultureInfo.InvariantCulture);
            canvas.DrawText(text, best.X, best.Y + 6.6f, SKTextAlign.Center, font, halo);
            canvas.DrawText(text, best.X, best.Y + 6.6f, SKTextAlign.Center, font, ink);
        }
    }

    internal static float ToSegment(SKPoint p, SKPoint a, SKPoint b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
        float t = len2 <= 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        return SKPoint.Distance(p, new SKPoint(a.X + dx * t, a.Y + dy * t));
    }

    /// <summary>The scorecard's columns from the back tees; a full course has OUT, IN and TOTAL, up to nine holes only TOTAL.</summary>
    public IReadOnlyList<(string Hole, int Yards, int Par, bool Total)> CardColumns() => CardColumns(_holes);

    /// <summary>The same columns for any style that prints them; <paramref name="holes"/> in playing order.</summary>
    internal static IReadOnlyList<(string Hole, int Yards, int Par, bool Total)> CardColumns(IReadOnlyList<Hole> holes)
    {
        static int Yards(Hole h) => (int)Math.Round(h.TeeSetLength(h.Tees.Count - 1) * YardsPerMetre);
        var columns = new List<(string, int, int, bool)>();
        void Add(IEnumerable<Hole> hs) => columns.AddRange(hs.Select(h => (h.Number.ToString(CultureInfo.InvariantCulture), Yards(h), h.Par, false)));
        void Sum(string label, IReadOnlyList<Hole> hs) => columns.Add((label, hs.Sum(Yards), hs.Sum(h => h.Par), true));
        if (holes.Count == 0) return columns;
        if (holes.Count <= 9) Add(holes);
        else
        {
            List<Hole> front = holes.Take(9).ToList(), back = holes.Skip(9).ToList();
            Add(front); Sum("OUT", front); Add(back); Sum("IN", back);
        }
        Sum("TOTAL", holes);
        return columns;
    }
}

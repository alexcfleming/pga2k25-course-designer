using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Layered Wood scorecard map: the course as a laser-cut wooden wall map, inspired by @thegolfprojectco. The land is bare
/// birch; rough, fairway, water and bunkers are dyed boards seen down through burnt-edged openings; trees are a sheet laid on
/// top; everything else is engraved. 14 × 11 in landscape; page units are 1/100 in. The lettering, scorecard and frame are in
/// LayeredWoodRenderer.Sheet.cs. No artwork, lettering or marks of The Golf Project Co. or its clubs are used.
/// </summary>
public sealed partial class LayeredWoodRenderer : IDisposable
{
    public const float PageW = 1400, PageH = 1100;
    public const string StyleCredit = "Inspired by @thegolfprojectco";

    static readonly SKColor Burn = SKColor.Parse("#2B1A10"), Engraved = SKColor.Parse("#6B4A38"), OnTurf = SKColor.Parse("#333C17");

    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>The rough shows as a collar between these widths (m) round the fairway, so the dark edge is always there to see.</summary>
    const double CollarLeast = 10.5, CollarMost = 26;
    /// <summary>A mown patch at a tee up to this many square metres is a teeing ground: engraved, not inlaid.</summary>
    const double TeeingGroundSquareMetres = 2600;
    /// <summary>Gaps in the turf or sand under this many square metres are too fiddly to cut: they are filled.</summary>
    const double SmallIslandSquareMetres = 1500;
    /// <summary>Trees farther than this (m) from a line of play are left out.</summary>
    const double WoodsReachMetres = 120;
    const float Frame = 32, LargestCrown = 9.5f, SmallestCrown = 3.2f, NumberRadius = 10.4f;

    /// <summary>The most page units to a metre, so a course of a few holes keeps its lettering and edges in proportion.</summary>
    const float LargestScale = 1.5f;

    /// <summary>Where golf may lie, and the larger board every opening is cut in: a straight edge stops short of the frame and the lettering.</summary>
    static readonly SKRect Room = new(Frame + 37, 184, PageW - Frame - 37, 930), Board = new(Frame + 23, 180, PageW - Frame - 23, 953);

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<Hole> _holes;
    readonly SKTypeface _light, _medium, _bold;
    readonly List<SKPath> _paths = [];
    readonly List<(SKPoint At, float Radius)> _crowns = [];
    readonly Dictionary<int, SKPoint> _numberSpots = [];
    readonly SKRect _titleBox, _factsBox;
    SKImage[]? _boards;
    SKPath _sea = null!, _seaDeep = null!, _ponds = null!, _pondsDeep = null!, _rough = null!, _fairway = null!, _greens = null!, _sand = null!, _canopy = null!, _lines = null!;
    PageMask _turfMask = null!;

    public SKSize Page { get; } = new(PageW, PageH);
    public MapProjection Projection { get; }
    /// <summary>Where each hole's number is engraved.</summary>
    public IReadOnlyDictionary<int, SKPoint> NumberSpots => _numberSpots;
    /// <summary>Crowns engraved on the tree sheet: each stands for the placed trees under it.</summary>
    public int CrownCount => _crowns.Count;
    public bool HasSea => !_sea.IsEmpty;

    public LayeredWoodRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options;
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        _light = OcmPlanRenderer.Variable("wood", "Quicksand[wght].ttf", 400, "Segoe UI", SKFontStyle.Normal);
        _medium = OcmPlanRenderer.Variable("wood", "Quicksand[wght].ttf", 500, "Segoe UI", SKFontStyle.Normal);
        _bold = OcmPlanRenderer.Variable("wood", "Quicksand[wght].ttf", 600, "Segoe UI", SKFontStyle.Bold);
        (_titleBox, _factsBox) = Furniture();
        Projection = Place();
        CutShapes();
    }

    public void Dispose()
    {
        foreach (var p in _paths) p.Dispose();
        foreach (var b in _boards ?? []) b.Dispose();
        _light.Dispose(); _medium.Dispose(); _bold.Dispose();
    }

    T Keep<T>(T path) where T : SKPath { _paths.Add(path); return path; }

    // ---- fitting the course on the board --------------------------------------------------------------------------

    /// <summary>True where golf may go: on the board, clear of the title, the north arrow and the facts.</summary>
    public bool IsOpen(SKPoint p) => Room.Contains(p) && !_titleBox.Contains(p) && !_factsBox.Contains(p);

    /// <summary>The largest scale, over every turn within 90° of north-up, at which all the golf lies in the open.</summary>
    MapProjection Place()
    {
        var golf = OcmPlanRenderer.GolfPoints(_layers);
        // The rough collar reaches past the fairways, so the golf is fitted a little inside the room.
        var room = SKRect.Inflate(Room, -14, -14);
        var mid = new SKPoint(room.MidX, room.MidY);
        IEnumerable<double> turns = _o.AutoRotate ? Enumerable.Range(-18, 37).Select(i => i * 5.0).OrderBy(Math.Abs) : [0.0];
        MapProjection? best = null;
        foreach (double turn in turns)
        {
            var full = Capped(MapProjection.Fit(golf, room, MapProjection.NorthUpRotation + turn, 1.0), mid);
            var centre = full.Unmap(mid);
            var page = golf.Select(full.Map).ToArray();
            for (float s = 1; s > 0.45f && (best is null || full.PointsPerMetre * s > best.PointsPerMetre * 1.004f); s -= 0.01f)
            {
                var at = page.Select(p => new SKPoint(mid.X + (p.X - mid.X) * s, mid.Y + (p.Y - mid.Y) * s)).ToArray();
                float left = room.Left - at.Min(p => p.X), right = room.Right - at.Max(p => p.X), top = room.Top - at.Min(p => p.Y), bottom = room.Bottom - at.Max(p => p.Y);
                float nearest = float.MaxValue; SKPoint shift = default;
                for (float dx = left; dx <= right + 0.5f; dx += 12)
                    for (float dy = top; dy <= bottom + 0.5f; dy += 10)
                    {
                        float off = dx * dx + dy * dy;
                        if (off >= nearest || !at.All(p => IsOpen(new SKPoint(p.X + dx, p.Y + dy)))) continue;
                        nearest = off; shift = new SKPoint(dx, dy);
                    }
                if (nearest == float.MaxValue) continue;
                best = MapProjection.Place(MapProjection.NorthUpRotation + turn, centre, full.PointsPerMetre * s, new SKPoint(mid.X + shift.X, mid.Y + shift.Y));
                break;
            }
        }
        if (best is not null) return best;
        // Nothing clears at any size (a very odd shape): keep it below the facts.
        var low = new SKRect(room.Left, Math.Max(room.Top, _factsBox.Bottom), room.Right, room.Bottom);
        return Capped(MapProjection.Fit(golf, low, _o.AutoRotate ? MapProjection.BestRotation(golf, low) : MapProjection.NorthUpRotation, 1.0), new SKPoint(low.MidX, low.MidY));
    }

    static MapProjection Capped(MapProjection p, SKPoint about) => p.PointsPerMetre <= LargestScale ? p
        : MapProjection.Place(p.RotationDegrees, p.Unmap(about), LargestScale, about);

    // ---- cutting the boards ---------------------------------------------------------------------------------------

    double U(double metres) => metres * Projection.PointsPerMetre;
    double Area(double squareMetres) => squareMetres * Projection.PointsPerMetre * Projection.PointsPerMetre;

    bool Near(IReadOnlyList<Vec2> ring, double reach) => ring.Count >= 3 && (_holes.Count == 0 || ring.Any(p => _layers.DistanceToPlay(p) <= reach));

    /// <summary>Closed outlines as one path. Each is painted whole, whichever way round it was drawn, unless holes are asked for.</summary>
    SKPath Rings(IEnumerable<IReadOnlyList<Vec2>> rings, bool holes = false)
    {
        using var b = new SKPathBuilder { FillType = holes ? SKPathFillType.EvenOdd : SKPathFillType.Winding };
        foreach (var r in rings.Where(r => r.Count >= 3))
        {
            var pts = r.Select(Projection.Map).ToArray();
            double twice = 0;
            for (int i = 0; i < pts.Length; i++) { SKPoint a = pts[i], z = pts[(i + 1) % pts.Length]; twice += (double)a.X * z.Y - (double)z.X * a.Y; }
            if (!holes && twice < 0) Array.Reverse(pts);
            b.AddPoly(pts, close: true);
        }
        return b.Detach();
    }

    PageMask MaskOf(IEnumerable<IReadOnlyList<Vec2>> rings, bool holes = false) { using var p = Rings(rings, holes); return PageMask.Of(Page, p); }

    static PageMask Discs(SKSize page, IEnumerable<(SKPoint At, float Radius)> discs)
    {
        using var b = new SKPathBuilder();
        foreach (var (at, r) in discs) b.AddCircle(at.X, at.Y, r);
        using var p = b.Detach();
        return PageMask.Of(page, p);
    }

    static PageMask Boxes(SKSize page, params SKRect[] boxes)
    {
        using var b = new SKPathBuilder();
        foreach (var r in boxes) b.AddRect(r);
        using var p = b.Detach();
        return PageMask.Of(page, p);
    }

    void CutShapes()
    {
        var teeSpots = _holes.SelectMany(h => h.Tees).ToList();
        var pads = Discs(Page, teeSpots.Select(t => (Projection.Map(t), (float)U(11))));
        var furniture = Boxes(Page, _titleBox, _factsBox);
        var board = Boxes(Page, Board).Without(furniture);

        // Turf. Greens sit in the fairway board as an engraved line, putting greens beside the holes too.
        var greenRings = _layers.Greens.Where(g => Near(g, 60)).ToList();
        _greens = Keep(Rings(greenRings));
        var greens = PageMask.Of(Page, _greens);
        bool TeeingGround(IReadOnlyList<Vec2> f) => Geometry.Area(f) <= TeeingGroundSquareMetres
            && teeSpots.Any(t => Geometry.Contains(f, t) || f.Any(p => Vec2.Distance(p, t) < 6))
            && !greenRings.Any(g => g.Any(p => Geometry.Contains(f, p)) || f.Any(p => Geometry.Contains(g, p)));
        // The merge gives outer rings and holes together; only an outer ring can be a teeing ground.
        var mown = ShapeMerger.Merge(_layers.Fairways.Where(f => Near(f, 40)).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.6, cell: 1);
        var teeing = MaskOf(mown.Where(TeeingGround)).Grow(U(1));
        var fairway = MaskOf(mown, holes: true).Without(teeing).Or(greens.Grow(U(3)));
        fairway = fairway.Without(pads.Without(greens.Grow(U(10)))).Smooth(U(2));

        var collar = MaskOf(_layers.Grass.Where(g => Near(g, 40))).And(fairway.Grow(U(CollarMost)));
        var rough = collar.Smooth(U(3)).Or(fairway.Grow(U(CollarLeast)));
        rough = rough.Without(pads.Without(greens.Grow(U(12))));
        rough = rough.Shrink(U(3)).Grow(U(3)).Or(greens.Grow(U(5))).And(board);
        _rough = Keep(rough.Outline(Area(500), Area(SmallIslandSquareMetres)));
        rough = PageMask.Of(Page, _rough);
        fairway = fairway.And(rough.Shrink(3));
        _fairway = Keep(fairway.Outline(Area(40), Area(60)));
        _turfMask = rough;

        // Sand. Rounded for the cutter, but no bunker is ever lost to the rounding.
        var sandRings = _layers.MergedBunkers(_o.MergeBunkers ? Math.Min(BunkerMergeMetres, _o.BunkerMergeMetres) : 1).Where(r => Near(r, 60)).ToList();
        var drawn = MaskOf(sandRings, holes: true);
        drawn = drawn.Or(MaskOf(OcmPlanRenderer.WithoutIslands(sandRings, SmallIslandSquareMetres), holes: true).Without(fairway).Without(greens));
        var sand = drawn.Smooth(U(1.2)).Or(drawn).And(board);
        _sand = Keep(sand.Outline());

        // Water: ponds are cut through the turf round them; the sea stops at the turf.
        var ponds = Ponds().And(board);
        _ponds = Keep(ponds.Outline(Area(12), Area(12)));
        _pondsDeep = Keep(ponds.Shrink(14).Grow(3).Outline(160, 60));
        var sea = Sea(board).Without(rough.Grow(5)).Without(sand.Grow(4)).Without(pads);
        _sea = Keep(sea.Outline(9000, 60));
        sea = PageMask.Of(Page, _sea);
        // The deep step follows the shore only, and runs on to the board's straight edge.
        var land = board.Shrink(2).Without(sea);
        _seaDeep = Keep(sea.Without(land.Grow(32)).Shrink(0.7).Outline(400, 60));

        using (var b = new SKPathBuilder())
        {
            foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2)) b.AddPoly(LineOf(h).ToArray(), close: false);
            _lines = Keep(b.Detach());
        }
        PlaceNumbers(fairway, rough, sand, greens, ponds.Or(sea));
        var closed = fairway.Or(greens).Or(sand).Or(ponds).Or(sea).Or(pads).Or(furniture)
            .Or(Discs(Page, _numberSpots.Values.Select(p => (p, NumberRadius + 2)).Concat(Clubhouse() is { } c ? [(c, 36f)] : [])));
        PlantCrowns(closed);
    }

    List<SKPoint> LineOf(HoleLayout h)
    {
        var pts = h.Route.Select(Projection.Map).ToList();
        if (h.Hole.Pins.Count > 0) pts[^1] = Projection.Map(h.Hole.Pins[0]);
        return pts;
    }

    PageMask Sea(PageMask board)
    {
        var field = OcmPlanRenderer.Ground(_course, Projection, Page, out var heights);
        var rings = OcmPlanRenderer.SeaRings(field, heights, TerrainReplay.DetectSeaLevel(_course) + 0.05);
        return MaskOf(rings, holes: true).And(board).Smooth(2);
    }

    /// <summary>Ponds, creeks and walled water, with their islands. Turf drawn after a walled pond lies on top of it.</summary>
    PageMask Ponds()
    {
        var all = MaskOf(_layers.WaterAreas.Where(w => Near(w, WoodsReachMetres)));
        foreach (var body in _layers.WaterBodies.Where(b => b.Count > 0 && Near(b[0], WoodsReachMetres))) all = all.Or(MaskOf(body, holes: true));
        for (int i = 0; i < _layers.WaterWalls.Count; i++)
            if (Near(_layers.WaterWalls[i], WoodsReachMetres)) all = all.Or(MaskOf([_layers.WaterWalls[i]]).Without(MaskOf(_layers.WaterWallOver[i])));
        var creeks = _layers.TrimToPlay(_layers.WaterRibbons, 60).Where(r => r.Points.Count >= 2).ToList();
        if (creeks.Count > 0)
        {
            using var b = new SKPathBuilder();
            foreach (var r in creeks)
            {
                using var line = Projection.Path(r.Points, false);
                using var pen = Pen(SKColors.White, Math.Max(3.4f, (float)U(r.Width)));   // no opening narrower than the cutter's burn
                using var band = pen.GetFillPath(line);
                if (band is not null) b.AddPath(band);
            }
            using var path = b.Detach();
            all = all.Or(PageMask.Of(Page, path));
        }
        return all;
    }

    /// <summary>
    /// A crown for every placed tree that isn't already under one, as large as fits between the turf, sand, water and tees.
    /// Bushes are never drawn as trees.
    /// </summary>
    void PlantCrowns(PageMask closed)
    {
        const float apart = 8.5f;
        var taken = new Dictionary<(int, int), List<SKPoint>>();
        var room = SKRect.Inflate(Board, -LargestCrown, -LargestCrown);
        foreach (var tree in _course.PlacedObjects.Where(Landscape.IsTree).Where(o => _holes.Count == 0 || _layers.DistanceToPlay(o.Position) < WoodsReachMetres))
        {
            var p = Projection.Map(tree.Position);
            if (!room.Contains(p) || closed.Has(p)) continue;
            int gx = (int)(p.X / apart), gy = (int)(p.Y / apart);
            bool under = false;
            for (int y = gy - 1; y <= gy + 1 && !under; y++)
                for (int x = gx - 1; x <= gx + 1 && !under; x++)
                    under = taken.TryGetValue((x, y), out var there) && there.Exists(q => SKPoint.Distance(p, q) < apart);
            if (under) continue;
            float size = LargestCrown * (0.78f + 0.22f * Unit(_crowns.Count * 3 + 1)), radius = Math.Min(size, closed.DistanceTo(p) - 1.5f);
            if (radius < SmallestCrown) continue;
            _crowns.Add((p, radius));
            if (!taken.TryGetValue((gx, gy), out var here)) taken[(gx, gy)] = here = [];
            here.Add(p);
        }
        var canopy = Discs(Page, _crowns.Select(c => (c.At, c.Radius)));
        _canopy = Keep(canopy.Outline(0, 40));
    }

    /// <summary>A fixed scatter in 0..1, so the same course always draws the same way.</summary>
    static float Unit(int n) { uint h = (uint)n * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xFFFFFF) / (float)0x1000000; }

    // ---- hole numbers ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Numbers sit on their own fairway where there is room, else on the bare birch beside the line of play. Never on sand,
    /// a green, a tee, another number, or another hole's turf.
    /// </summary>
    void PlaceNumbers(PageMask fairway, PageMask rough, PageMask sand, PageMask greens, PageMask water)
    {
        var lines = _layers.Holes.Where(h => h.Route.Count >= 2).Select(h => (h.Hole.Number, Points: LineOf(h))).ToList();
        var tees = _holes.SelectMany(h => h.Tees).Select(Projection.Map).ToList();
        var inFairway = fairway.Shrink(NumberRadius + 0.8);
        foreach (var (number, pts) in lines.OrderBy(l => l.Number))
        {
            double least = double.MaxValue; SKPoint best = default;
            for (float share = 0.12f; share <= 0.921f; share += 0.0133f)
            {
                SKPoint on = OcmPlanRenderer.Along(pts, share), next = OcmPlanRenderer.Along(pts, Math.Min(1, share + 0.02f));
                float len = Math.Max(0.01f, SKPoint.Distance(on, next));
                foreach (float aside in new[] { 0f, -19, 19, -28, 28, -40, 40 })
                {
                    var p = new SKPoint(on.X - (next.Y - on.Y) / len * aside, on.Y + (next.X - on.X) / len * aside);
                    double cost = Math.Abs(share - 0.5) * 60 + (aside == 0 ? 0 : Math.Abs(aside) * 1.2 + 30);
                    float own = Nearest(p, pts), other = lines.Where(l => l.Number != number).Select(l => Nearest(p, l.Points)).DefaultIfEmpty(1e6f).Min();
                    if (aside == 0 && own < other && inFairway.Has(p)) cost -= 100;
                    else if (rough.DistanceTo(p) < NumberRadius + 2) cost += own < other ? 130 : 260;
                    if (sand.DistanceTo(p) < NumberRadius + 1.5f) cost += 400;
                    if (greens.DistanceTo(p) < NumberRadius + 1) cost += 150;
                    if (water.DistanceTo(p) < NumberRadius + 2) cost += 300;
                    if (tees.Exists(t => SKPoint.Distance(t, p) < NumberRadius + 9)) cost += 150;
                    if (_numberSpots.Values.Any(q => SKPoint.Distance(q, p) < 2 * NumberRadius + 8)) cost += 600;
                    if (other < NumberRadius + 3) cost += 60;
                    if (!IsOpen(p)) cost += 300;
                    if (cost < least) (least, best) = (cost, p);
                }
            }
            _numberSpots[number] = best;
        }
    }

    static float Nearest(SKPoint p, List<SKPoint> pts) => pts.Zip(pts.Skip(1)).Min(s => StrantzPlanRenderer.ToSegment(p, s.First, s.Second));

    // ---- drawing --------------------------------------------------------------------------------------------------

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Pen(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    static SKColor Alpha(SKColor c, double strength) => c.WithAlpha((byte)Math.Clamp(strength * 255, 0, 255));

    /// <summary>Draws the sheet. A PDF takes the wood as a picture, since grain and shadows can't be vectors, under vector lettering.</summary>
    public void Draw(SKCanvas canvas, bool woodAsImage = false)
    {
        if (woodAsImage)
        {
            const float scale = 3;
            using var surface = SKSurface.Create(new SKImageInfo((int)(PageW * scale), (int)(PageH * scale)));
            surface.Canvas.Scale(scale);
            DrawWood(surface.Canvas);
            using var shot = surface.Snapshot();
            using var jpeg = shot.Encode(SKEncodedImageFormat.Jpeg, 90);
            using var picture = SKImage.FromEncodedData(jpeg);
            canvas.DrawImage(picture, new SKRect(0, 0, PageW, PageH), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        else DrawWood(canvas);
        DrawSheet(canvas);
    }

    enum Timber { Birch, Shallow, Deep, Rough, Fairway, Sand, Canopy, Frame }

    static readonly WoodGrain.Board[] Boards =
    [
        new(11, "#E9E3D9", "#CDBBA4", 11, 0.50f, 0.013f, 0.02f),
        new(21, "#4D86B6", "#34699A", 7, 0.45f, 0.021f, 0.035f),
        new(24, "#3C74A4", "#2B5C8A", 7, 0.45f, 0.021f, 0.035f),
        new(31, "#5B6836", "#3F4A21", 9, 0.50f, 0.024f, 0.05f),
        new(41, "#ABB56E", "#88934D", 8, 0.42f, 0.018f, 0.03f),
        new(51, "#3A2B21", "#21160F", 10, 0.60f, 0.042f, 0.05f),
        new(61, "#E2D5C4", "#C3AB90", 9, 0.50f, 0.013f, 0.02f),
        new(71, "#58545A", "#38353B", 40, 0.50f, 0.054f, 0.02f),
    ];

    void Lay(SKCanvas canvas, Timber timber, bool upright = false)
    {
        using var grain = WoodGrain.Lay(_boards![(int)timber], upright);
        using var paint = new SKPaint { Shader = grain };
        canvas.DrawRect(0, 0, PageW, PageH, paint);
    }

    void DrawWood(SKCanvas canvas)
    {
        _boards ??= WoodGrain.Saw(Page, Boards);
        Lay(canvas, Timber.Birch);
        using (var pen = Pen(Alpha(Engraved, 0.7), 0.9f)) canvas.DrawPath(_lines, pen);

        Cut(canvas, _sea, Timber.Shallow, 4.3f);
        Cut(canvas, _seaDeep, Timber.Deep, 3);
        Cut(canvas, _rough, Timber.Rough, 4);
        Cut(canvas, _fairway, Timber.Fairway, 3, shade: 0.5);
        canvas.Save();
        canvas.ClipPath(_rough, antialias: true);
        using (var pen = Pen(Alpha(OnTurf, 0.75), 0.9f)) canvas.DrawPath(_lines, pen);
        using (var pen = Pen(Alpha(OnTurf, 0.8), 1)) canvas.DrawPath(_greens, pen);
        canvas.Restore();
        Cut(canvas, _ponds, Timber.Shallow, 4.3f);
        Cut(canvas, _pondsDeep, Timber.Deep, 3);
        Cut(canvas, _sand, Timber.Sand, 3, shade: 0.7);
        DrawTees(canvas);
        DrawClubhouse(canvas);
        DrawCanopy(canvas);
        DrawNumberDiscs(canvas);
        DrawFrame(canvas);
    }

    /// <summary>A board seen down through a laser-cut opening: a burnt wall, and a shadow thrown from the upper left.</summary>
    void Cut(SKCanvas canvas, SKPath opening, Timber timber, float depth, double shade = 0.62)
    {
        if (opening.IsEmpty) return;
        canvas.Save();
        canvas.ClipPath(opening, antialias: true);
        Lay(canvas, timber);
        using (var around = new SKPathBuilder(opening))
        {
            around.AddRect(new SKRect(-60, -60, PageW + 60, PageH + 60));
            using var above = around.Detach();
            above.FillType = opening.FillType == SKPathFillType.EvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.InverseWinding;
            using var soft = Fill(Alpha(SKColors.Black, shade)); soft.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, depth * 0.42f);
            canvas.Save(); canvas.Translate(depth * 0.75f, depth); canvas.DrawPath(above, soft); canvas.Restore();
        }
        using (var rim = Pen(Alpha(SKColors.Black, 0.3), depth)) { rim.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, depth * 0.6f); canvas.DrawPath(opening, rim); }
        using (var burnt = Pen(Alpha(Burn, 0.86), timber is Timber.Shallow or Timber.Rough ? 3.4f : 2.5f)) canvas.DrawPath(opening, burnt);
        canvas.Restore();
    }

    /// <summary>Tees are hatched boxes engraved along the line of play.</summary>
    void DrawTees(SKCanvas canvas)
    {
        const float halfLong = 5.6f, halfWide = 3.7f;
        using var tint = Fill(Alpha(Engraved, 0.24)); using var edge = Pen(Alpha(Engraved, 0.8), 0.75f); using var hatch = Pen(Alpha(Engraved, 0.5), 0.35f);
        foreach (var h in _layers.Holes.Where(h => h.Route.Count >= 2))
            foreach (var tee in h.Hole.Tees)
            {
                SKPoint at = Projection.Map(tee), aim = Projection.Map(h.Route[1]);
                canvas.Save();
                canvas.Translate(at.X, at.Y);
                canvas.RotateRadians(MathF.Atan2(aim.Y - at.Y, aim.X - at.X));
                var box = new SKRect(-halfLong, -halfWide, halfLong, halfWide);
                canvas.DrawRect(box, tint);
                for (float y = -halfWide + 1.65f; y < halfWide - 0.5f; y += 1.65f) canvas.DrawLine(-halfLong, y, halfLong, y, hatch);
                canvas.DrawRect(box, edge);
                canvas.Restore();
            }
    }

    /// <summary>The first clubhouse near play, if it stands on bare board clear of the lettering.</summary>
    SKPoint? Clubhouse()
    {
        foreach (var o in _course.PlacedObjects.Where(o => o.AssetPath.Contains("/Clubhouses/", StringComparison.OrdinalIgnoreCase) && _layers.DistanceToPlay(o.Position) < 200))
        {
            var p = Projection.Map(o.Position);
            if (IsOpen(new SKPoint(p.X - 32, p.Y - 28)) && IsOpen(new SKPoint(p.X + 32, p.Y + 28)) && _turfMask.DistanceTo(p) > 20) return p;
        }
        return null;
    }

    /// <summary>The tree sheet lies on top of the birch, so it throws its shadow outwards. Rings are engraved in each crown.</summary>
    void DrawCanopy(SKCanvas canvas)
    {
        if (_crowns.Count == 0) return;
        using (var shadow = Fill(Alpha(SKColors.Black, 0.5)))
        {
            shadow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2);
            canvas.Save(); canvas.Translate(3.2f, 4.3f); canvas.DrawPath(_canopy, shadow); canvas.Restore();
        }
        canvas.Save();
        canvas.ClipPath(_canopy, antialias: true);
        Lay(canvas, Timber.Canopy);
        using (var b = new SKPathBuilder())
        {
            for (int i = 0; i < _crowns.Count; i++)
            {
                var (at, r) = _crowns[i];
                int ring = 0;
                foreach (float share in new[] { 0.85f, 0.59f, 0.34f, 0.13f })
                {
                    if (r * share < 1) break;
                    float a1 = Unit(i * 8 + ring * 2 + 7) * MathF.Tau, a2 = Unit(i * 8 + ring * 2 + 8) * MathF.Tau; ring++;
                    b.AddPoly(Enumerable.Range(0, 30).Select(k =>
                    {
                        float t = k * MathF.Tau / 30, d = r * share * (1 + 0.09f * MathF.Sin(6 * t + a1) + 0.05f * MathF.Sin(11 * t + a2));
                        return new SKPoint(at.X + d * MathF.Cos(t), at.Y + d * MathF.Sin(t));
                    }).ToArray(), close: true);
                }
            }
            using var rings = b.Detach(); using var pen = Pen(Alpha(SKColor.Parse("#7A6250"), 0.7), 0.55f);
            canvas.DrawPath(rings, pen);
        }
        using (var burnt = Pen(Alpha(Burn, 0.8), 2.4f)) canvas.DrawPath(_canopy, burnt);
        canvas.Restore();
    }

    /// <summary>The line of play stops at each number: its disc shows the board it sits on.</summary>
    void DrawNumberDiscs(SKCanvas canvas)
    {
        foreach (var at in _numberSpots.Values)
        {
            canvas.Save();
            using var b = new SKPathBuilder(); b.AddCircle(at.X, at.Y, NumberRadius); using var disc = b.Detach();
            canvas.ClipPath(disc, antialias: true);
            Lay(canvas, _turfMask.Has(at) ? Timber.Fairway : Timber.Birch);
            canvas.Restore();
        }
    }
}

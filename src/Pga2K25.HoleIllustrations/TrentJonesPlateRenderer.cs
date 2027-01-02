using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// The Trent Jones look, inspired by a sketch in a 1938 brochure by Robert Trent Jones Sr.: a tall strip of paper, one
/// hole per page, play straight up it. The tone does the drawing: the rough is charcoal, blackest against the turf and
/// dying away into the paper; the fairway is a flat grey wash with no outline; the green, tees and bunkers are bare paper
/// with a thin ink edge. Short pen strokes run down the real slopes, straight lines show up to three ways to play the
/// hole ("A", "B" and "C"), and a yard scale runs up the right side. The strip, with its hand lettering, is a raster at
/// 300 dpi; the caption under it is vector.
/// </summary>
public sealed class TrentJonesPlateRenderer : IPlateRenderer
{
    public const string StyleCredit = "Style inspired by a 1938 brochure sketch by Robert Trent Jones Sr.";

    /// <summary>Added to the style credit on a plate that shows mounds.</summary>
    public const string MoundCredit = "  Mounds after William Watson's symbol.";

    /// <summary>The page: 5.5 × 11 in, in units of 1/100 in.</summary>
    public const float PageW = 550, PageH = 1100;

    /// <summary>The strip of paper the hole is drawn on (page units).</summary>
    public static readonly SKRect Strip = new(40, 40, 510, 1022);

    /// <summary>The longest tee shot the lines of play use, in yards.</summary>
    public const double DriveYards = 290;

    const float R = PlateLayout.RasterScale;
    const double Yd = HoleAnalysis.Yard;

    /// <summary>Yards of ground kept below the back tee, past the green, left of the hole, and right of it for the scale.</summary>
    const double BelowTeeYards = 38, BeyondGreenYards = 52, LeftYards = 34, RightYards = 48;

    /// <summary>Raster pixels from the strip's right edge to the ruled border and to the yard scale.</summary>
    const float BorderInset = 86, ScaleInset = 212;

    static readonly SKColor Page = SKColor.Parse("#f7f3ea"), Ink = SKColor.Parse("#1a1517"), Pale = SKColor.Parse("#cdbfae"),
        Flag = SKColor.Parse("#f1e8da"), Chalk = SKColor.Parse("#e6dac8"), Caption = SKColor.Parse("#3a3230");

    readonly IllustrationOptions _o;
    readonly SKTypeface _hand, _serif, _italic;

    public TrentJonesPlateRenderer(IllustrationOptions options, IProgress<string>? log = null)
    {
        _o = options;
        _hand = Face("ArchitectsDaughter-Regular.ttf", "Segoe Print", log);
        _serif = Face("OldStandard-Regular.ttf", "Georgia", log);
        _italic = Face("OldStandard-Italic.ttf", "Georgia", log);
    }

    public SKSize PageSize => new(PageW, PageH);

    public void Dispose() { _hand.Dispose(); _serif.Dispose(); _italic.Dispose(); }

    static SKTypeface Face(string file, string fallback, IProgress<string>? log)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "sketches", file);
        if (File.Exists(path) && SKTypeface.FromFile(path) is { } t) return t;
        log?.Report($"Hole illustrations: {file} isn't bundled; lettering the Trent Jones plates in {fallback}.");
        return SKTypeface.FromFamilyName(fallback);
    }

    // ───────────────────────── projection ─────────────────────────

    /// <summary>
    /// World → strip: yards right of (u) and along (v) the line from the back tee to the green, straight up the strip,
    /// fitted to the strip's height or its width, whichever is tighter.
    /// </summary>
    public sealed class StripProjection : IPlateProjection
    {
        readonly Vec2 _tee, _up, _right;
        readonly double _u0, _v0;

        /// <summary>Raster pixels per yard.</summary>
        public float PixelsPerYard { get; }
        public float UnitsPerMetre => (float)(PixelsPerYard / Yd / R);
        public float PixelsPerMetre => (float)(PixelsPerYard / Yd);
        public int Width { get; } = (int)(Strip.Width * R);
        public int Height { get; } = (int)(Strip.Height * R);

        /// <summary>The mounds drawn, in yards right of and along the line.</summary>
        public IReadOnlyList<GroundForm> Mounds { get; internal set; } = [];

        public StripProjection(Vec2 tee, Vec2 green, IEnumerable<Vec2> ground)
        {
            _tee = tee;
            _up = (green - tee).Normalized();
            _right = new Vec2(_up.Z, -_up.X);
            var pts = ground.Append(tee).Append(green).Select(Yards).ToList();
            double left = pts.Min(p => p.U) - LeftYards, right = pts.Max(p => p.U) + RightYards;
            double tall = Yards(green).V + BelowTeeYards + BeyondGreenYards;
            PixelsPerYard = (float)Math.Min(Height / tall, Width / (right - left));
            _u0 = left - (Width / PixelsPerYard - (right - left)) / 2;
            _v0 = -BelowTeeYards - (Height / PixelsPerYard - tall) / 2;
        }

        /// <summary>Yards right of the line and along it, from the back tee.</summary>
        public (double U, double V) Yards(Vec2 w)
        {
            var d = w - _tee;
            return ((d.X * _right.X + d.Z * _right.Z) / Yd, (d.X * _up.X + d.Z * _up.Z) / Yd);
        }

        public Vec2 World(double u, double v) => _tee + _right * (u * Yd) + _up * (v * Yd);
        public SKPoint At(double u, double v) => new((float)((u - _u0) * PixelsPerYard), (float)(Height - (v - _v0) * PixelsPerYard));
        public (double U, double V) YardsAt(double x, double y) => (_u0 + x / PixelsPerYard, _v0 + (Height - y) / PixelsPerYard);

        /// <summary>Position on the strip's raster.</summary>
        public SKPoint Pixel(Vec2 w) { var (u, v) = Yards(w); return At(u, v); }
        public SKPoint Page(Vec2 w) { var p = Pixel(w); return new SKPoint(Strip.Left + p.X / R, Strip.Top + p.Y / R); }
        public SKPath Path(IReadOnlyList<Vec2> ring) => PlateProjection.PixelPath(ring.Select(Pixel).ToList());
    }

    static Vec2 PinOf(HoleAnalysis a) => a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green;

    /// <summary>The scale's top number: straight yards up the strip from the back tee to the pin, so it agrees with the marks below it.</summary>
    public static int ScaleYards(HoleAnalysis a)
    {
        var up = (a.Green - a.BackTee).Normalized(); var d = PinOf(a) - a.BackTee;
        return (int)Math.Round((d.X * up.X + d.Z * up.Z) / Yd);
    }

    // ───────────────────────── plate and page ─────────────────────────

    public Plate Render(HoleAnalysis a, string? holeName = null, WasteShapes? waste = null)
    {
        using var sketch = new Sketch(a, waste ?? WasteShapes.None, _hand);
        var art = sketch.Draw();
        return new Plate
        {
            Analysis = a, Projection = sketch.Projection, RulerTop = ScaleYards(a), UnitsPerYard = sketch.Projection.PixelsPerYard / R, HoleName = holeName,
            Art = SKImage.FromBitmap(art),
            Darkness = (x, y) => { var c = art.GetPixel(x, y); return 1 - (c.Red + c.Green + c.Blue) / (3f * 255); },
        };
    }

    public void DrawPage(SKCanvas canvas, string courseName, Plate plate)
    {
        var a = plate.Analysis;
        canvas.Clear(Page);
        canvas.DrawImage(plate.Art, Strip, new SKSamplingOptions(SKFilterMode.Linear));
        using var ink = new SKPaint { IsAntialias = true, Color = Caption };
        string title = string.IsNullOrWhiteSpace(plate.HoleName) ? $"{courseName}, hole {a.Hole.Number}" : $"{courseName}, hole {a.Hole.Number}: {plate.HoleName.Trim()}";
        Fitted(canvas, $"{title}   ·   par {a.Hole.Par}, {a.LengthYards} yards", Strip.Bottom + 24, 16, _serif, ink);
        string credit = string.IsNullOrWhiteSpace(_o.Credit) ? "" : $"Designed by {_o.Credit.Trim()}, {_o.Year}.  ";
        Fitted(canvas, credit + StyleCredit + (plate.Projection is StripProjection { Mounds.Count: > 0 } ? MoundCredit : ""), Strip.Bottom + 41, 12, _italic, ink);
        Fitted(canvas, Attribution.Text, Strip.Bottom + 57, 12, _italic, ink);
    }

    /// <summary>A caption line from the strip's left edge, set smaller when it would run past the right one.</summary>
    static void Fitted(SKCanvas canvas, string text, float baseline, float size, SKTypeface face, SKPaint ink)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        float width = font.MeasureText(text);
        if (width > Strip.Width) font.Size *= Strip.Width / width;
        canvas.DrawText(text, Strip.Left, baseline, SKTextAlign.Left, font, ink);
    }

    // ───────────────────────── lines of play ─────────────────────────

    /// <summary>One way to play the hole: its letter and where each shot starts and ends, in yards right of and along the line.</summary>
    public sealed record Line(string Letter, IReadOnlyList<(double U, double V)> Stops);

    static double Dist((double U, double V) p, (double U, double V) q) => Math.Sqrt((p.U - q.U) * (p.U - q.U) + (p.V - q.V) * (p.V - q.V));

    static double DistToSegment((double U, double V) p, (double U, double V) a, (double U, double V) b)
    {
        double dx = b.U - a.U, dy = b.V - a.V, l = dx * dx + dy * dy;
        double t = l == 0 ? 0 : Math.Clamp(((p.U - a.U) * dx + (p.V - a.V) * dy) / l, 0, 1);
        return Dist(p, (a.U + dx * t, a.V + dy * t));
    }

    /// <summary>
    /// The ways to play a par 4 or 5, worked out from the shapes: "A" the drive that leaves least to the pin; "C" a drive
    /// about as long to roomier turf at least 17 yds across from A's line; "B" a drive 48–80 yds shorter to the roomiest turf, then
    /// a lay-up. A second shot over 255 yds is laid up too. A par 3 is one line to the pin.
    /// </summary>
    /// <param name="clearance">Yards from a point to the nearest edge of the fairway (0 off it).</param>
    public static List<Line> LinesOfPlay(int par, (double U, double V) pin, double left, double right, Func<double, double, double> clearance)
    {
        var tee = (U: 0.0, V: 0.0);
        if (par <= 3) return [new Line("", [tee, pin])];
        double drive = Math.Min(DriveYards, Dist(tee, pin) - 55);

        (double U, double V)? Best(double from, double to, (double U, double V) origin, double room, Func<(double U, double V), double, double> score, Func<(double U, double V), bool> allowed)
        {
            (double, double)? best = null; double top = double.MinValue;
            for (double v = Math.Min(origin.V, 0); v < Math.Max(origin.V, pin.V) + 40; v += 2)
                for (double u = left; u < right; u += 2)
                {
                    double d = Dist(origin, (u, v));
                    if (d < from || d > to || v <= 0) continue;
                    double c = clearance(u, v);
                    if (c < room || !allowed((u, v))) continue;
                    double s = score((u, v), c);
                    if (s > top) { top = s; best = (u, v); }
                }
            return best;
        }
        // Yards across from the line through the tee and q, at p's distance up the hole.
        static double Across((double U, double V) p, (double U, double V) q) => Math.Abs(p.U - q.U * (p.V / q.V));

        var a = Best(drive - 12, drive, tee, 7, (p, c) => -Dist(p, pin) + Math.Min(c, 11) * 0.8, _ => true);
        var cc = a is { } a1 ? Best(drive - 34, drive, tee, 7, (p, c) => Math.Min(c, 26) * 1.5 - Math.Abs(Dist(tee, p) - (drive - 14)) * 0.3, p => Across(p, a1) > 17) : null;
        var b = Best(drive - 80, drive - 48, tee, 7, (p, c) => Math.Min(c, 26) * 1.5 - (cc is { } c1 ? Math.Abs(p.U - c1.U) * 0.12 : 0),
            p => (a is not { } a2 || Across(p, a2) > 10) && (cc is not { } c2 || Dist(p, c2) > 36));

        var lines = new List<Line>();
        void Add(string letter, (double U, double V)? landing, bool layUp)
        {
            if (landing is not { } p) return;
            var stops = new List<(double U, double V)> { tee, p };
            double leaves = Dist(p, pin);
            if (leaves > 255 || layUp && leaves > 120)
            {
                double near = leaves > 255 ? Math.Max(60, leaves - 240) : 45;
                if (Best(near, near + 30, pin, 8, (q, c) => Math.Min(c, 18) - Dist(q, pin) * 0.05, q => q.V >= p.V + 40 && q.V < pin.V) is { } second) stops.Add(second);
            }
            stops.Add(pin);
            lines.Add(new Line(letter, stops));
        }
        Add("A", a, false); Add("C", cc, false); Add("B", b, true);
        return lines.Count > 0 ? lines : [new Line("", [tee, pin])];
    }

    // ───────────────────────── noise ─────────────────────────

    static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    static float Lattice(int x, int y)
    {
        uint h = unchecked((uint)(x * 374761393 + y * 668265263));
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        return ((h ^ (h >> 16)) & 0xffff) / 65535f;
    }

    static float Noise(float x, float y)
    {
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y);
        float fx = x - i, fy = y - j; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        return (Lattice(i, j) * (1 - fx) + Lattice(i + 1, j) * fx) * (1 - fy) + (Lattice(i, j + 1) * (1 - fx) + Lattice(i + 1, j + 1) * fx) * fy;
    }

    static float Mottle(float x, float y) => Noise(x, y) * 0.5f + Noise(x * 2.1f + 17, y * 2.1f + 5) * 0.3f + Noise(x * 4.3f + 3, y * 4.3f + 41) * 0.2f;

    // ───────────────────────── the drawing ─────────────────────────

    /// <summary>One hole's strip while it is being drawn: shapes and masks first, then the tone, then the pen.</summary>
    sealed class Sketch : IDisposable
    {
        sealed record Bunker(IReadOnlyList<SKPoint> Ring, SKPath Path, double SqYards);

        /// <summary>Distances and clearances are kept on every fourth pixel.</summary>
        const int Q = 4;

        /// <summary>A bunker over this many square yards is open sand: it fades into the charcoal away from play.</summary>
        const double WasteSqYards = 1500;

        readonly HoleAnalysis _a;
        readonly SKTypeface _face;
        readonly Random _rng;
        readonly int _w, _h, _qw, _qh;
        readonly float _s, _border, _axis;
        readonly List<(double U, double V)> _route;
        readonly (double U, double V) _pin, _green;
        readonly double _left, _right;

        readonly SKPath _fairway, _tees;
        readonly List<SKPath> _greens, _rocks, _groves = [], _water = [];
        readonly List<Bunker> _bunkers, _wastes;
        readonly float[] _turf, _light, _sand, _rock, _grove, _pond, _scrub, _smudge, _fromTurf, _clear;

        readonly SKBitmap _art;
        readonly SKCanvas _c;
        readonly SKPaint _pen = InkLines.Stroke(Ink, 4), _fill = InkLines.Fill(Ink);
        readonly List<SKRect> _taken = [];
        readonly List<(double U, double V, double Radius)> _busy = [];
        List<Line> _lines = [];

        public StripProjection Projection { get; }

        public Sketch(HoleAnalysis a, WasteShapes waste, SKTypeface face)
        {
            _a = a; _face = face; _rng = new Random(a.Hole.Number * 97 + 1938);
            bool Own(List<Vec2> s) => !a.Foreign.Contains(s) && s.Count >= 3;
            var up = (a.Green - a.BackTee).Normalized();
            var fairways = a.Fairways.Where(Own).ToList();
            var greens = a.Greens.Where(Own).ToList();
            double Off(Vec2 p) => Enumerable.Range(1, a.Route.Count - 1).Min(i => DistToSegment((p.X, p.Z), (a.Route[i - 1].X, a.Route[i - 1].Z), (a.Route[i].X, a.Route[i].Z))) / Yd;
            var ground = fairways.Concat(greens).SelectMany(f => f).Where(p => Off(p) < 70).Concat(a.Route).Concat(a.TeeSets.Select(t => t.Tee)).ToList();
            var proj = Projection = new StripProjection(a.BackTee, a.Green, ground);
            (_w, _h, _s) = (proj.Width, proj.Height, proj.PixelsPerYard);
            (_qw, _qh) = (_w / Q, _h / Q);
            (_border, _axis) = (_w - BorderInset, _w - ScaleInset);
            _route = a.Route.Select(proj.Yards).ToList();
            _pin = proj.Yards(PinOf(a)); _green = proj.Yards(a.Green);
            var across = ground.Select(p => proj.Yards(p).U).ToList();
            (_left, _right) = (across.Min(), across.Max());

            // Shapes, each edge with the shake of a pen.
            SKPath Hand(SKPath p, float amount) { using (p) return InkLines.Wobble(p, amount, _rng); }
            bool Near(List<Vec2> ring, double yards) => ring.Count >= 3 && ring.Any(p => Off(p) < yards);
            var pieces = fairways.Select(proj.Path).ToList();
            _fairway = InkLines.Union(pieces);
            foreach (var p in pieces) p.Dispose();
            var sand = a.Bunkers.Where(b => Near(b, 55)).Select(b => new Bunker(b.Select(proj.Pixel).ToList(), Hand(proj.Path(b), 2.2f), Geometry.Area(b) / (Yd * Yd))).ToList();
            _bunkers = sand.Where(b => b.SqYards <= WasteSqYards).ToList();
            _wastes = sand.Where(b => b.SqYards > WasteSqYards).ToList();
            _greens = greens.Select(g => Hand(proj.Path(g), 2f)).ToList();
            _rocks = a.Outcrops.Where(o => Near(o, 60)).Select(o => Hand(proj.Path(o), 2f)).ToList();
            _tees = Hand(TeeGround(a, up, proj), 2.4f);
            foreach (var body in a.WaterBodies)
            {
                using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
                foreach (var shore in body.Where(r => r.Count >= 3)) PlateProjection.AddPixels(b, shore.Select(proj.Pixel).ToList());
                using var raw = b.Detach();
                var shores = InkLines.Wobble(raw, 1.6f, _rng); shores.FillType = SKPathFillType.EvenOdd;
                _water.Add(shores);
            }
            foreach (var wall in a.Water.Where(w => w.Count >= 3)) _water.Add(Hand(proj.Path(wall), 1.6f));
            // Woods are drawn as crowns; low scrub only darkens the charcoal.
            foreach (var mass in a.Woods.Where(v => Near(v, 75))) _groves.Add(Crowns(mass));

            // Masks.
            _turf = Mask((c, p) => c.DrawPath(_fairway, p));
            for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                    if (_turf[y * _w + x] > 0) { var (u, v) = proj.YardsAt(x, y); _turf[y * _w + x] *= 1 - Smooth(66, 78, (float)OffLine(u, v) + 6 * Noise(x * 0.01f, y * 0.01f)); }
            _light = Mask((c, p) => { foreach (var g in _greens) c.DrawPath(g, p); foreach (var b in _bunkers) c.DrawPath(b.Path, p); c.DrawPath(_tees, p); });
            _sand = Mask((c, p) => { foreach (var b in _wastes) c.DrawPath(b.Path, p); });
            _rock = Mask((c, p) => { foreach (var r in _rocks) c.DrawPath(r, p); });
            _grove = Mask((c, p) => { foreach (var g in _groves) c.DrawPath(g, p); });
            _pond = Mask((c, p) =>
            {
                foreach (var w in _water) c.DrawPath(w, p);
                p.BlendMode = SKBlendMode.Clear;   // turf laid over walled water stays dry
                foreach (var over in a.WaterWallOver.SelectMany(o => o).Where(o => o.Count >= 3)) { using var path = proj.Path(over); c.DrawPath(path, p); }
            });
            _scrub = Mask((c, p) => { foreach (var v in a.Vegetation) { using var path = proj.Path(v); c.DrawPath(path, p); } }, 2 * _s);
            _smudge = Mask((c, p) =>
            {
                foreach (var w in waste.Areas.Where(w => w.Count >= 3)) { using var path = proj.Path(w); c.DrawPath(path, p); }
                foreach (var d in waste.Brushes) c.DrawCircle(proj.Pixel(d.Centre), (float)(d.Radius * proj.PixelsPerMetre), p);
                p.Style = SKPaintStyle.Stroke; p.StrokeCap = SKStrokeCap.Round; p.StrokeJoin = SKStrokeJoin.Round;
                foreach (var r in waste.Ribbons.Where(r => r.Points.Count >= 2))
                {
                    p.StrokeWidth = (float)(r.Width * proj.PixelsPerMetre);
                    using var path = PlateProjection.PixelPath(r.Points.Select(proj.Pixel).ToList(), close: false);
                    c.DrawPath(path, p);
                }
            }, 3 * _s);
            for (int i = 0; i < _turf.Length; i++) { _turf[i] *= (1 - _sand[i]) * (1 - _pond[i]); _grove[i] *= 1 - _turf[i]; }

            _fromTurf = Quarter((i, x, y) => { var (u, v) = proj.YardsAt(x, y); return _turf[i] > 0.5f || _light[i] > 0.5f || v > 0 && OffLine(u, v) < 9; });
            _clear = Quarter((i, _, _) => !(_turf[i] > 0.6f && _light[i] < 0.3f && _rock[i] < 0.3f));

            _art = new SKBitmap(new SKImageInfo(_w, _h, SKColorType.Bgra8888, SKAlphaType.Opaque));
            _c = new SKCanvas(_art);
        }

        /// <summary>The caller owns the bitmap <see cref="Draw"/> returns; everything else goes here.</summary>
        public void Dispose()
        {
            _c.Dispose(); _pen.Dispose(); _fill.Dispose(); _fairway.Dispose(); _tees.Dispose();
            foreach (var p in _greens.Concat(_rocks).Concat(_groves).Concat(_water).Concat(_bunkers.Concat(_wastes).Select(b => b.Path))) p.Dispose();
        }

        public SKBitmap Draw()
        {
            Tone();
            _lines = LinesOfPlay(_a.Hole.Par, _pin, _left, _right, Clearance);
            // No fairway to aim at yet: the hole's own line of play, bends and all.
            if (_a.Hole.Par > 3 && _lines is [{ Letter: "" }]) _lines = [new Line("", [.. _route.SkipLast(1), _pin])];
            var words = PlaceWords();
            SlopeStrokes();
            GreenBank();
            Mounds();
            Edges();
            YardScale();
            DrawLines();
            foreach (var word in words) word();
            BunkerLetters();
            FlagAndNumber();
            _c.Flush();
            return _art;
        }

        // ── shapes ──

        /// <summary>One soft pad round the tee sets, tees close together joined, the back tee's large enough for its lettering.</summary>
        static SKPath TeeGround(HoleAnalysis a, Vec2 up, StripProjection proj)
        {
            // Laid out along the line of play, so the pads stand up the strip.
            List<Vec2> Oval(Vec2 centre, double halfWidth, double halfLength) => Enumerable.Range(0, 32).Select(i =>
            {
                double t = i * Math.PI / 16;
                return centre + new Vec2(up.Z, -up.X) * (Math.Cos(t) * halfWidth * Yd) + up * (Math.Sin(t) * halfLength * Yd);
            }).ToList();
            var pads = a.TeeSets.Select(t => (IReadOnlyList<Vec2>)Oval(t.Tee, 7, 8.5)).Append(Oval(a.BackTee - up * (5.5 * Yd), 11, 15)).ToList();
            var joins = from s in a.TeeSets from t in a.TeeSets
                        where s != t && Vec2.Distance(s.Tee, t.Tee) is > 0.5 and < 17 * Yd
                        select new Ribbon([s.Tee, t.Tee], 11 * Yd);
            using var b = new SKPathBuilder();
            foreach (var ring in ShapeMerger.Merge(pads, joins.ToList(), [], closeRadius: 1, smooth: 1.4)) PlateProjection.AddPixels(b, ring.Select(proj.Pixel).ToList());
            return b.Detach();
        }

        /// <summary>
        /// A wood's outline as a run of small crowns. A wood can run right round the course, so only the crowns on or beside
        /// the strip are drawn; each still takes its size from the pen's own run of numbers, wherever it stands.
        /// </summary>
        SKPath Crowns(IReadOnlyList<Vec2> mass)
        {
            using var solid = Projection.Path(mass);
            var parts = new List<SKPath>();
            var seen = SKRect.Create(_w, _h); seen.Inflate(20 * _s, 20 * _s);
            using (var m = new SKPathMeasure(solid, true))
                for (float t = 0; t < m.Length; t += 4.6f * _s)
                {
                    m.GetPositionAndTangent(t, out var p, out _);
                    float r = (2.4f + 1.4f * (float)_rng.NextDouble()) * _s;
                    if (seen.Contains(p)) parts.Add(Circle(p, r));
                }
            // The crowns hide the wood's own edge, so a plainer one does; a traced edge can have tens of thousands of points.
            using var plain = Projection.Path(PortraitParcel.SimplifyClosed(mass, 0.3));
            using var union = InkLines.UnionOfMany([plain, .. parts]);
            foreach (var p in parts) p.Dispose();
            return InkLines.Wobble(union, 1.4f, _rng);
        }

        // ── masks ──

        float[] Mask(Action<SKCanvas, SKPaint> draw, float blur = 0)
        {
            using var bmp = new SKBitmap(new SKImageInfo(_w, _h, SKColorType.Alpha8, SKAlphaType.Premul));
            bmp.Erase(SKColors.Transparent);
            using (var c = new SKCanvas(bmp))
            using (var p = new SKPaint { IsAntialias = true, Color = SKColors.White }) draw(c, p);
            var bytes = bmp.GetPixelSpan();
            var m = new float[_w * _h];
            for (int y = 0; y < _h; y++) for (int x = 0; x < _w; x++) m[y * _w + x] = bytes[y * bmp.RowBytes + x] / 255f;
            return blur > 0 ? WatercolourCanvas.Blur(m, _w, _h, blur) : m;
        }

        /// <summary>Pixels (÷ <see cref="Q"/>) from each quarter-grid cell to the nearest cell where <paramref name="on"/> holds.</summary>
        float[] Quarter(Func<int, int, int, bool> on)
        {
            var m = new float[_qw * _qh];
            Parallel.For(0, _qh, y => { for (int x = 0; x < _qw; x++) m[y * _qw + x] = on(y * Q * _w + x * Q, x * Q, y * Q) ? 1 : 0; });
            return WatercolourCanvas.DistanceTransform(m, _qw, _qh, v => v > 0.5f);
        }

        /// <summary>Yards from the turf (or the walk from the tee), smooth between cells.</summary>
        float FromTurf(float x, float y)
        {
            float fx = Math.Clamp(x / Q, 0, _qw - 1.01f), fy = Math.Clamp(y / Q, 0, _qh - 1.01f);
            int i = (int)fx, j = (int)fy, o = j * _qw + i; fx -= i; fy -= j;
            return ((_fromTurf[o] * (1 - fx) + _fromTurf[o + 1] * fx) * (1 - fy) + (_fromTurf[o + _qw] * (1 - fx) + _fromTurf[o + _qw + 1] * fx) * fy) * Q / _s;
        }

        double Clearance(double u, double v)
        {
            var p = Projection.At(u, v); int x = (int)MathF.Floor(p.X / Q), y = (int)MathF.Floor(p.Y / Q);
            return x < 0 || y < 0 || x >= _qw || y >= _qh ? 0 : _clear[y * _qw + x] * Q / _s;
        }

        double OffLine(double u, double v)
        {
            double best = double.MaxValue;
            for (int i = 1; i < _route.Count; i++) best = Math.Min(best, DistToSegment((u, v), _route[i - 1], _route[i]));
            return best;
        }

        bool OnTurf(double u, double v)
        {
            var p = Projection.At(u, v); int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y);
            return x >= 0 && y >= 0 && x < _w && y < _h && _turf[y * _w + x] > 0.6f && _light[y * _w + x] < 0.2f && _rock[y * _w + x] < 0.2f;
        }

        // ── tone ──

        /// <summary>Paper, charcoal, wash: a darkness per pixel, coloured from warm paper through taupe to plum black.</summary>
        void Tone()
        {
            var crayon = Mask((c, p) =>
            {
                p.Style = SKPaintStyle.Stroke; p.StrokeCap = SKStrokeCap.Round;
                for (int i = 0; i < 26000; i++)
                {
                    float x = (float)_rng.NextDouble() * _w, y = (float)_rng.NextDouble() * _h, d = FromTurf(x, y);
                    if (d <= 0 || d > 62 * _rng.NextDouble() + 6) continue;
                    float angle = -0.95f + (Noise(x * 0.0035f, y * 0.0035f) - 0.5f) * 2.4f, length = 20 + 45 * (float)_rng.NextDouble();
                    p.StrokeWidth = 1.6f + 2.6f * (float)_rng.NextDouble();
                    p.Color = SKColors.White.WithAlpha((byte)(28 + _rng.Next(50)));
                    c.DrawLine(x, y, x + MathF.Cos(angle) * length, y + MathF.Sin(angle) * length, p);
                }
            }, 2f);
            var pixels = new SKColor[_w * _h];
            Parallel.For(0, _h, y =>
            {
                for (int x = 0; x < _w; x++)
                {
                    int i = y * _w + x;
                    float tooth = Noise(x * 0.42f, y * 0.42f) * 0.6f + Noise(x * 0.95f + 9, y * 0.95f) * 0.4f - 0.5f;
                    float mottle = Mottle(x * 0.028f, y * 0.028f) - 0.5f, drift = Mottle(x * 0.0042f + 3, y * 0.0042f + 8) - 0.5f;
                    float t = 0.035f + 0.10f * mottle + 0.10f * tooth + 0.05f * drift;

                    // Charcoal: blackest against the turf, dying away into the paper.
                    float d = FromTurf(x, y), reach = 44 + 34 * drift;
                    float smoke = 1 - Smooth(reach * 0.34f, reach + 24, d + 9 * mottle), against = 1 - Smooth(0, 16, d);
                    float dark = smoke * (0.78f + 0.20f * against + 0.42f * mottle + 0.24f * tooth + 0.34f * drift + 0.17f * crayon[i] - 0.20f * _smudge[i] + 0.14f * _scrub[i]);
                    dark = Math.Clamp(dark, 0, 0.99f);
                    // The number's corner stays clear, and so does the paper outside the border.
                    float cx = (_border - x) / 7, cy = y / 7f;
                    float corner = Smooth(17, 40, MathF.Sqrt(cx * cx * 0.55f + cy * cy * 1.3f));
                    dark *= 0.07f + 0.93f * corner;
                    if (x > _border) dark *= 1 - Smooth(0, 3, x - _border);
                    // Open sand: bare paper by the turf, lost in the charcoal further out.
                    float open = _sand[i] * (1 - Smooth(24, 60, d + 22 * drift));
                    dark = dark * (1 - open) + (0.09f + 0.13f * mottle + 0.10f * tooth) * open;
                    t = Math.Max(t * (1 - open), dark);

                    void Lay(float mask, float tone) => t = t * (1 - mask) + tone * mask;
                    Lay(x > _border ? 0 : _grove[i] * corner, 0.62f + 0.42f * mottle + 0.24f * tooth);
                    Lay(_turf[i], 0.40f + 0.30f * mottle + 0.25f * tooth + 0.26f * drift);
                    Lay(_pond[i], 0.24f + 0.10f * mottle + 0.08f * tooth);
                    Lay(x > _border ? 0 : _rock[i], 0.60f + 0.30f * mottle + 0.20f * tooth);
                    Lay(_light[i], 0.03f + 0.08f * mottle + 0.07f * tooth);
                    pixels[i] = Colour(Math.Clamp(t, 0, 1));
                }
            });
            _art.Pixels = pixels;
        }

        static SKColor Colour(float t)
        {
            static byte Mix(float a, float b, float f) => (byte)Math.Clamp(a + (b - a) * f, 0, 255);
            if (t < 0.42f) { float f = t / 0.42f; return new SKColor(Mix(229, 158, f), Mix(217, 141, f), Mix(201, 130, f)); }
            float g = MathF.Pow((t - 0.42f) / 0.58f, 0.85f);
            return new SKColor(Mix(158, 37, g), Mix(141, 31, g), Mix(130, 35, g));
        }

        // ── pen ──

        /// <summary>A straight pen line with a slight shake.</summary>
        void Stroke(SKPoint p, SKPoint q, float width, byte alpha = 235, float shake = 1.3f)
        {
            float length = SKPoint.Distance(p, q);
            if (length < 1) return;
            int n = Math.Max(2, (int)(length / 26));
            float nx = -(q.Y - p.Y) / length, ny = (q.X - p.X) / length, off = 0;
            using var b = new SKPathBuilder();
            b.MoveTo(p);
            for (int i = 1; i <= n; i++)
            {
                float f = i / (float)n;
                off = off * 0.75f + ((float)_rng.NextDouble() * 2 - 1) * shake;
                float o = i == n ? 0 : off;
                b.LineTo(p.X + (q.X - p.X) * f + nx * o, p.Y + (q.Y - p.Y) * f + ny * o);
            }
            using var path = b.Detach();
            Outline(path, width, alpha);
        }

        void Outline(SKPath path, float width, byte alpha = 235) { _pen.StrokeWidth = width; _pen.Color = Ink.WithAlpha(alpha); _c.DrawPath(path, _pen); }

        void Letter(string text, float x, float baseline, float size, SKTextAlign align = SKTextAlign.Center, float tilt = 0, float weight = 1.6f)
        {
            using var font = new SKFont(_face, size) { Subpixel = true };
            using var ink = new SKPaint { IsAntialias = true, Color = Ink, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = weight, StrokeJoin = SKStrokeJoin.Round };
            _c.Save(); _c.Translate(x, baseline); _c.RotateDegrees(tilt);
            _c.DrawText(text, 0, 0, align, font, ink);
            _c.Restore();
        }

        /// <summary>Rubs the charcoal back so lettering over it reads.</summary>
        void Rub(float x, float y, float halfWidth, float halfHeight)
        {
            using var soft = new SKPaint { IsAntialias = true, Color = Pale.WithAlpha(150), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 9) };
            _c.DrawOval(new SKPoint(x, y), new SKSize(halfWidth, halfHeight), soft);
        }

        static SKRect Box(SKPoint c, float width, float height) => new(c.X - width / 2, c.Y - height / 2, c.X + width / 2, c.Y + height / 2);
        bool Free(SKRect r) => r.Left > 0 && r.Right < _axis - 60 && _taken.All(t => !t.IntersectsWith(r));

        /// <summary>True when no line of play passes within <paramref name="yards"/>.</summary>
        bool OffLines((double U, double V) p, double yards) =>
            _lines.All(l => Enumerable.Range(1, l.Stops.Count - 1).All(i => DistToSegment(p, l.Stops[i - 1], l.Stops[i]) >= yards));

        // ── ground ──

        double Height(double u, double v) => _a.Field?.Sample(Projection.World(u, v)) ?? 0;

        /// <summary>The way the ground falls (unit, in yards right and up the strip) and how steeply, over about 14 yds.</summary>
        (double U, double V, double Grade) Fall(double u, double v)
        {
            const double e = 7;
            double gu = (Height(u + e, v) - Height(u - e, v)) / (2 * e * Yd), gv = (Height(u, v + e) - Height(u, v - e)) / (2 * e * Yd), g = Math.Sqrt(gu * gu + gv * gv);
            return g < 1e-6 ? (0, 0, 0) : (-gu / g, -gv / g, g);
        }

        /// <summary>
        /// Chooses where the lettering on the turf goes, clear of the lines and of each other, and returns what writes it:
        /// the lines' letters, "Hollow" in a real dip by the green and "Slope", with an arrow down it, on the steepest bank.
        /// </summary>
        List<Action> PlaceWords()
        {
            var write = new List<Action>();
            var flag = Projection.At(_pin.U, _pin.V);
            _taken.Add(new SKRect(flag.X - 20, flag.Y - 24 * _s, flag.X + 90, flag.Y + 10));
            foreach (var stop in _lines.SelectMany(l => l.Stops.Skip(1).SkipLast(1)))
            {
                _taken.Add(Box(Projection.At(stop.U, stop.V), 30, 30));
                _busy.Add((stop.U, stop.V, 13));
            }
            foreach (var line in _lines.Where(l => l.Letter != ""))
            {
                var at = Projection.At(line.Stops[1].U, line.Stops[1].V);
                var spots = from side in new[] { -1, 1 } from dy in new[] { 0, -55, 55, -80, 80 } select (Side: side, Dy: dy, P: new SKPoint(at.X + side * 84, at.Y + dy));
                var best = spots.MaxBy(s =>
                {
                    var (u, v) = Projection.YardsAt(s.P.X, s.P.Y);
                    return (OnTurf(u - 6, v) ? 1.5 : 0) + (OnTurf(u + 6, v) ? 1.5 : 0) - Math.Abs(s.Dy) * 0.008 + (Free(Box(s.P, 118, 74)) ? 4 : 0)
                        + (OffLines((u, v), 62 / _s) ? 3 : 0) + ((line.Letter == "A") == (s.Side > 0) ? 0.3 : 0);
                }).P;
                _taken.Add(Box(best, 118, 74));
                var (bu, bv) = Projection.YardsAt(best.X, best.Y);
                _busy.Add((bu, bv, 13));
                bool dark = !OnTurf(bu - 5, bv) || !OnTurf(bu + 5, bv);
                write.Add(() => { if (dark) Rub(best.X, best.Y, 72, 44); Letter($"“{line.Letter}”", best.X, best.Y + 20, 74); });
            }

            // Spots by the green where a whole word sits on turf: its half width to each side, at the height of its top and foot.
            IEnumerable<(double U, double V)> Turf(double from, double half)
            {
                double tall = 32 / _s;
                for (double v = Math.Max(0, _green.V - from); v < _green.V + 10; v += 3)
                    for (double u = _left; u < _right; u += 3)
                        if (OnTurf(u, v) && OnTurf(u - half, v - tall) && OnTurf(u - half, v + tall) && OnTurf(u + half, v - tall) && OnTurf(u + half, v + tall)) yield return (u, v);
            }
            double hollowRoom = 128 / _s, slopeRoom = 118 / _s;
            (double U, double V)? hollow = null; double deepest = 0.45;   // metres below the ground round it
            foreach (var p in Turf(110, hollowRoom))
            {
                if (!OffLines(p, 15) || !Free(Box(Projection.At(p.U, p.V), 250, 90))) continue;
                double round = 0;
                for (int i = 0; i < 12; i++) foreach (double r in new[] { 18.0, 24 }) round += Height(p.U + Math.Cos(i * Math.PI / 6) * r, p.V + Math.Sin(i * Math.PI / 6) * r) / 24;
                double dip = round - Height(p.U, p.V);
                if (dip > deepest) (deepest, hollow) = (dip, p);
            }
            if (hollow is { } h)
            {
                var at = Projection.At(h.U, h.V);
                _taken.Add(Box(at, 250, 90)); _busy.Add((h.U, h.V, 20));
                write.Add(() => Letter("Hollow", at.X, at.Y + 16, 62, tilt: -8));
            }
            (double U, double V)? bank = null; double steepest = 0.09;
            foreach (var p in Turf(120, slopeRoom))
            {
                double grade = Fall(p.U, p.V).Grade;
                if (grade <= steepest || !OffLines(p, 14) || !Free(Box(Projection.At(p.U, p.V), 230, 90))) continue;
                (steepest, bank) = (grade, p);
            }
            if (bank is { } b)
            {
                var at = Projection.At(b.U, b.V); var fall = Fall(b.U, b.V);
                _taken.Add(Box(at, 230, 90)); _busy.Add((b.U, b.V, 19)); _busy.Add((b.U + fall.U * 12, b.V + fall.V * 12, 12));
                write.Add(() =>
                {
                    Letter("Slope", at.X, at.Y + 8, 62, tilt: -6);
                    var from = Projection.At(b.U + fall.U * 6, b.V + fall.V * 6); var to = Projection.At(b.U + fall.U * 17, b.V + fall.V * 17);
                    Stroke(from, to, 5);
                    double heading = Math.Atan2(to.Y - from.Y, to.X - from.X);
                    foreach (double barb in new[] { 2.6, -2.6 }) Stroke(to, new SKPoint((float)(to.X + Math.Cos(heading + barb) * 20), (float)(to.Y + Math.Sin(heading + barb) * 20)), 5);
                });
            }
            return write;
        }

        /// <summary>Bunches of short strokes down the fairway's steeper ground, steepest first, kept off the lettering.</summary>
        void SlopeStrokes()
        {
            var turf = new List<(double U, double V, double Grade)>();
            for (double v = 0; v < _green.V + 30; v += 4)
                for (double u = _left - 5; u < _right + 5; u += 4)
                    if (OnTurf(u, v)) turf.Add((u, v, Fall(u, v).Grade));
            if (turf.Count == 0) return;
            // At least a 5.5% fall, and only the steeper two fifths of the hole's own turf.
            double least = Math.Max(0.055, turf.Select(t => t.Grade).Order().ElementAt((int)(turf.Count * 0.62)));
            int bunches = 0;
            foreach (var t in turf.Where(t => t.Grade > least).OrderByDescending(t => t.Grade * (0.75 + 0.5 * _rng.NextDouble())).ToList())
            {
                if (bunches > 46) break;
                if (_busy.Any(b => Dist((b.U, b.V), (t.U, t.V)) < b.Radius)) continue;
                double length = 6.5 + 4.5 * Math.Min(1, t.Grade / 0.25);
                var strokes = new List<(SKPoint From, SKPoint To, float Width)>();
                foreach (int side in new[] { 1, -1 })
                {
                    double u = t.U, v = t.V;
                    for (int i = 0, n = 3 + _rng.Next(4); i < n; i++)
                    {
                        if (side < 0 || i > 0)   // step along the level to the next stroke
                        {
                            var along = Fall(u, v); double gap = 2.5 + _rng.NextDouble() * 0.5;
                            u -= along.V * gap * side; v += along.U * gap * side;
                        }
                        var fall = Fall(u, v);
                        if (!OnTurf(u, v) || fall.Grade < least * 0.7) break;
                        double l = length * (0.7 + 0.6 * _rng.NextDouble()) / 2, slip = (_rng.NextDouble() - 0.5) * 2.4;
                        var from = (U: u - fall.U * (l + slip), V: v - fall.V * (l + slip)); var to = (U: u + fall.U * (l - slip), V: v + fall.V * (l - slip));
                        if (!OnTurf(from.U, from.V) || !OnTurf(to.U, to.V)) continue;
                        var p = Projection.At(from.U, from.V); var q = Projection.At(to.U, to.V);
                        var box = new SKRect(Math.Min(p.X, q.X), Math.Min(p.Y, q.Y), Math.Max(p.X, q.X) + 1, Math.Max(p.Y, q.Y) + 1);
                        if (_taken.Any(k => k.IntersectsWith(box))) continue;
                        strokes.Add((p, q, 4.4f + 1.4f * (float)_rng.NextDouble()));
                    }
                }
                if (strokes.Count < 3) continue;
                foreach (var s in strokes) Stroke(s.From, s.To, s.Width, 215, 0.8f);
                _busy.Add((t.U, t.V, 21)); bunches++;
            }
        }

        /// <summary>
        /// William Watson's rounded mounds: ticks fanning down from a bare top, in chalk on the charcoal and ink on the turf.
        /// They have their own random numbers, so the rest of the sketch is the same with and without them.
        /// </summary>
        void Mounds()
        {
            var rng = new Random(_a.Hole.Number * 7 + 10);
            var drawn = new List<GroundForm>();
            foreach (var mound in GroundForms.Find(_a).Where(f => f.Mound))
            {
                var top = Geometry.ResampleClosed(mound.Ring, Math.Max(11, (int)(Geometry.Perimeter(mound.Ring) / 2.9)));
                if (top.Count(k => OnStrip(Projection.At(k.X, k.Z))) < top.Count * 0.75) continue;
                var middle = new Vec2(top.Average(k => k.X), top.Average(k => k.Z));
                var ticks = top.Select(k => Tick(mound, k, (k - middle).Normalized())).OfType<(SKPoint From, SKPoint To)>()
                    .Where(t => Open(t.From) && Open(t.To)).ToList();
                // A mound mostly under a bunker, a green or some lettering would be a few stray ticks.
                if (ticks.Count < 6 || ticks.Count < top.Count * 0.6) continue;
                foreach (var (from, to) in ticks) Draw(from, to);
                drawn.Add(mound);
            }
            Projection.Mounds = drawn;

            // Downhill and outward from the edge of the top, until most of the mound's height is lost.
            (SKPoint, SKPoint)? Tick(GroundForm mound, Vec2 start, Vec2 outward)
            {
                double Feet(Vec2 p) => Height(p.X, p.Z) / HoleAnalysis.Foot;
                double most = Math.Clamp(mound.Across * 0.27, 4.5, 9) * (0.85 + 0.3 * rng.NextDouble()), gone = 0; var at = start;
                for (; gone < most && Feet(start) - Feet(at) < mound.Feet * 0.6; gone += 0.5)
                {
                    var fall = Fall(at.X, at.Z);
                    at += (new Vec2(fall.U, fall.V) * 0.45 + outward * 0.55).Normalized() * 0.5;
                }
                var way = (at - start).Normalized();
                bool across = way.X * outward.X + way.Z * outward.Z < 0.72;   // it would cross its neighbours
                return gone < 2.5 || across ? null : (Projection.At(start.X, start.Z), Projection.At(at.X, at.Z));
            }

            bool OnStrip(SKPoint p) => p.X > 8 && p.X < _axis - 22 && p.Y > 8 && p.Y < _h - 8 && !(p.X > _border - 300 && p.Y < 190);

            // Clear of the bare-paper shapes, rocks, lettering, the hole's number and the scale's.
            bool Open(SKPoint p)
            {
                if (!OnStrip(p) || _taken.Any(t => t.Contains(p)) || _rock[(int)p.Y * _w + (int)p.X] > 0.3f) return false;
                double mark = Projection.YardsAt(p.X, p.Y).V / 50;
                if (p.X >= _axis - 95 && Math.Abs(mark - Math.Round(mark)) * 50 * Projection.PixelsPerYard < 45) return false;
                return new[] { (0, 0), (16, 0), (-16, 0), (0, 16), (0, -16) }.All(k =>
                    _light[Math.Clamp((int)p.Y + k.Item2, 0, _h - 1) * _w + Math.Clamp((int)p.X + k.Item1, 0, _w - 1)] <= 0.2f);
            }

            void Draw(SKPoint p, SKPoint q)
            {
                var mid = new SKPoint((p.X + q.X) / 2, (p.Y + q.Y) / 2);
                bool dark = new[] { p, mid, q }.Average(s => { var c = _art.GetPixel((int)s.X, (int)s.Y); return 1 - (c.Red + c.Green + c.Blue) / 765f; }) > 0.46f;
                using var pen = InkLines.Stroke(dark ? Chalk : Ink, dark ? 5.6f : 5);
                float bow = (float)(rng.NextDouble() - 0.5) * 6 / SKPoint.Distance(p, q);
                using var b = new SKPathBuilder();
                b.MoveTo(p); b.QuadTo(mid.X - (q.Y - p.Y) * bow, mid.Y + (q.X - p.X) * bow, q.X, q.Y);
                using var line = b.Detach();
                _c.DrawPath(line, pen);
            }
        }

        /// <summary>A run of ticks where the turf falls away from the green by 7% or more.</summary>
        void GreenBank()
        {
            if (_a.GreenOutline is not { Count: >= 3 } outline) return;
            var ring = outline.Select(Projection.Pixel).ToList();
            using var path = PlateProjection.PixelPath(ring);
            using var measure = new SKPathMeasure(path, true);
            for (float t = 0; t < measure.Length; t += 2.7f * _s)
            {
                measure.GetPositionAndTangent(t, out var p, out var tangent);
                var (u, v) = Projection.YardsAt(p.X, p.Y);
                double nu = -tangent.Y, nv = -tangent.X;   // across the edge; flipped to point off the green
                if (InkLines.Contains(ring, Projection.At(u + nu, v + nv))) (nu, nv) = (-nu, -nv);
                double fall = (Height(u + nu * 2, v + nv * 2) - Height(u + nu * 10, v + nv * 10)) / (8 * Yd);
                if (fall < 0.07 || !OnTurf(u + nu * 4, v + nv * 4) || !OnTurf(u + nu * 8, v + nv * 8)) continue;
                double end = 6.2 + Math.Min(2.6, fall * 9);
                Stroke(Projection.At(u + nu * 4, v + nv * 4), Projection.At(u + nu * end, v + nv * end), 5.2f, 225, 0.5f);
            }
        }

        // ── edges, scale and lettering ──

        void Edges()
        {
            _c.Save(); _c.ClipRect(new SKRect(0, 0, _border, _h));
            foreach (var w in _water) Water(w);
            foreach (var b in _wastes) SandEdge(b);
            // Trees and rocks stop at the bare paper, and trees at the fairway and the number's corner.
            _c.Save();
            foreach (var over in _greens.Concat(_bunkers.Select(b => b.Path)).Append(_tees)) _c.ClipPath(over, SKClipOperation.Difference, true);
            foreach (var r in _rocks) Outline(r, 4);
            _c.ClipPath(_fairway, SKClipOperation.Difference, true);
            _c.ClipRect(new SKRect(_border - 300, 0, _border, 190), SKClipOperation.Difference);
            foreach (var g in _groves) Outline(g, 3, 215);
            _c.Restore();
            foreach (var b in _bunkers) Outline(b.Path, 5);
            foreach (var g in _greens) Outline(g, 4.4f);
            Outline(_tees, 5.6f);
            _c.Restore();
        }

        /// <summary>Water: an ink shore and fine level ripples, broken as a pen would leave them.</summary>
        void Water(SKPath shore)
        {
            _c.Save(); _c.ClipPath(shore, SKClipOperation.Intersect, true);
            // Turf laid over walled water covers it here as it does in the wash.
            foreach (var over in _a.WaterWallOver.SelectMany(o => o).Where(o => o.Count >= 3)) { using var path = Projection.Path(over); _c.ClipPath(path, SKClipOperation.Difference, true); }
            var box = shore.Bounds;
            for (float y = Math.Max(0, box.Top) + 12; y < Math.Min(_h, box.Bottom); y += 20 + 7 * (float)_rng.NextDouble())
                for (float x = Math.Max(0, box.Left) - 60 * (float)_rng.NextDouble(); x < Math.Min(_w, box.Right);)
                {
                    float run = 70 + 150 * (float)_rng.NextDouble();
                    Stroke(new SKPoint(x, y), new SKPoint(x + run, y), 2.4f, 150, 1.1f);
                    x += run + 24 + 50 * (float)_rng.NextDouble();
                }
            _c.Restore();
            Outline(shore, 4.4f);
        }

        /// <summary>Open sand is inked near play only.</summary>
        void SandEdge(Bunker sand)
        {
            using var measure = new SKPathMeasure(sand.Path, true);
            do
            {
                var run = new List<SKPoint>();
                void End() { if (run.Count > 1) { using var p = PlateProjection.PixelPath(run, close: false); Outline(p, 4.4f, 225); } run.Clear(); }
                for (float t = 0; t <= measure.Length; t += 5)
                {
                    measure.GetPositionAndTangent(t, out var p, out _);
                    bool inked = p.X > 0 && p.Y > 0 && p.X < _border && p.Y < _h && FromTurf(p.X, p.Y) < 30 + 16 * Noise(t * 0.006f, (float)sand.SqYards);
                    if (inked) run.Add(p); else End();
                }
                End();
            }
            while (measure.NextContour());
        }

        /// <summary>The ruled border, the lines through the tee and the pin, and the yards from the back tee, straight up the strip.</summary>
        void YardScale()
        {
            var tee = Projection.At(0, 0); var pin = Projection.At(_pin.U, _pin.V);
            Stroke(new(tee.X - 24 * _s, tee.Y), new(_w - 6, tee.Y + 5), 4.6f);
            Stroke(new(Math.Max(20, pin.X - 46 * _s), pin.Y + 3), new(_border, pin.Y - 4), 4.6f);
            Stroke(new(_border, 30), new(_border + 3, _h - 60), 6.5f, 230, 1.2f);
            Stroke(new(_border + 7, _h * 0.02f), new(_border + 10, _h * 0.93f), 2.2f, 110, 1);

            void Number(string text, float y) { Rub(_axis, y, 68, 35); Letter(text, _axis, y + 19, 56); }
            float last = tee.Y + 4; float below = 0;
            for (int yards = 100; yards < _pin.V; yards += 50)
            {
                float y = Projection.At(0, yards).Y;
                if (yards == 100 && _pin.V > 250 || y < pin.Y + 105) continue;   // room for the top number
                Stroke(new(_axis, last - below), new(_axis, y + 34), 4.6f);
                Number(yards.ToString(), y);
                last = y; below = 30;
            }
            Stroke(new(_axis, last - below), new(_axis, pin.Y + 62), 4.6f);
            Number(ScaleYards(_a).ToString(), pin.Y + 39);
            Outline(Circle(new(_axis, tee.Y + 4), 9), 5, 255);
            Rub(_axis, tee.Y + 52, 58, 28);
            Letter("Yds.", _axis, tee.Y + 70, 50);
        }

        static SKPath Circle(SKPoint c, float r) { using var b = new SKPathBuilder(); b.AddCircle(c.X, c.Y, r); return b.Detach(); }

        void DrawLines()
        {
            float gap = 15 + 1.4f * _s;
            foreach (var line in _lines)
            {
                for (int i = 1; i < line.Stops.Count; i++)
                {
                    var p = Projection.At(line.Stops[i - 1].U, line.Stops[i - 1].V); var q = Projection.At(line.Stops[i].U, line.Stops[i].V);
                    float length = SKPoint.Distance(p, q), start = i == 1 ? 0 : gap, end = i == line.Stops.Count - 1 ? 6 : gap;
                    if (length <= start + end) continue;
                    float dx = (q.X - p.X) / length, dy = (q.Y - p.Y) / length;
                    Stroke(new(p.X + dx * start, p.Y + dy * start), new(q.X - dx * end, q.Y - dy * end), 5.2f);
                }
                foreach (var stop in line.Stops.Skip(1).SkipLast(1)) _c.DrawCircle(Projection.At(stop.U, stop.V), 12, _fill);
            }
        }

        /// <summary>(X), (Y) and (Z), from the tee up, in the roomiest spot of up to three bunkers near the line of play.</summary>
        void BunkerLetters()
        {
            const float LetterRoom = 26;   // px from the spot to the bunker's edge
            var picked = new List<SKPoint>();
            foreach (var b in _bunkers.Concat(_wastes).OrderByDescending(b => Math.Min(b.SqYards, 900)))
            {
                if (picked.Count == 3) break;
                SKPoint spot = default; float most = LetterRoom;
                var bounds = b.Path.Bounds;
                for (float y = Math.Max(230, bounds.Top); y < bounds.Bottom; y += 2 * _s)
                    for (float x = Math.Max(0, bounds.Left); x < bounds.Right; x += 2 * _s)
                    {
                        var p = new SKPoint(x, y); var at = Projection.YardsAt(x, y); double off = OffLine(at.U, at.V);
                        if (off > 45 || at.V < 60 || !b.Path.Contains(x, y) || !Free(Box(p, 100, 66)) || !OffLines(at, 58 / _s)) continue;
                        if (picked.Any(o => SKPoint.Distance(o, p) < 45 * _s) || _bunkers.Any(o => o != b && o.Path.Bounds.IntersectsWith(Box(p, 120, 86)))) continue;
                        float room = Math.Min(InkLines.DistanceToEdge(b.Ring, p), 60) - (float)off * 0.5f;
                        if (room > most) (most, spot) = (room, p);
                    }
                if (most <= LetterRoom) continue;
                picked.Add(spot); _taken.Add(Box(spot, 100, 66));
            }
            string[] letters = ["(X)", "(Y)", "(Z)"];
            foreach (var (p, i) in picked.OrderByDescending(p => p.Y).Select((p, i) => (p, i))) Letter(letters[i], p.X, p.Y + 19, 54);
        }

        void FlagAndNumber()
        {
            var p = Projection.At(_pin.U, _pin.V); float top = Math.Max(24, p.Y - 24 * _s);
            Stroke(p, new(p.X + 2, top), 5.6f, 245, 0.6f);
            using var b = new SKPathBuilder();
            b.MoveTo(p.X + 3, top);
            b.CubicTo(p.X + 20, top + 12, p.X + 44, top + 22, p.X + 66, top + 8);
            b.CubicTo(p.X + 56, top + 36, p.X + 28, top + 46, p.X + 3, top + 38);
            b.Close();
            using var pennant = b.Detach();
            using (var pale = InkLines.Fill(Flag)) _c.DrawPath(pennant, pale);
            Outline(pennant, 3);
            var tee = Projection.At(0, 0);
            Letter("TEE", tee.X, tee.Y + 9.5f * _s, Math.Min(60, 8.6f * _s), weight: 2.6f);
            Letter($"{_a.Hole.Number}.", _border - 24, 150, 168, SKTextAlign.Right, weight: 7);
        }
    }
}

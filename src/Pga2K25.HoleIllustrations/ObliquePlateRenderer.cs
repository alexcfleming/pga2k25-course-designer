using Pga2K25.CourseFormat;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// The Oblique look: the hole from above and to one side of the tee, painted like a printed yardage guide on a landscape
/// 15 × 10 in page of stone-coloured paper. The camera stands left or right of the line, whichever shows more turf and
/// sand; the ground is the terrain model with heights drawn ×1.5, fading into the paper round the hole. A framed box
/// holds the hole number and par over the tee yardages; small squares mark yards off the back tee and dots yards to the
/// green on the fairway; up to three hazards get a box with the carry from every tee; the green has its own closer view
/// with its depth, front and back. The painting is a raster; the lettering, boxes and marks are vector.
/// </summary>
public sealed class ObliquePlateRenderer : IPlateRenderer
{
    public const float PageWidth = 1500, PageHeight = 1000;

    /// <summary>Art pixels per page unit (200 dpi).</summary>
    public const float ArtScale = 2;

    /// <summary>Hazards given a box of carries, at most.</summary>
    public const int MostHazards = 3;

    /// <summary>Where the hole is framed; the boxes and notes keep to the corners it leaves.</summary>
    static readonly SKRect HoleBox = new(50, 54, PageWidth - 50, PageHeight - 54);

    const double Yard = HoleAnalysis.Yard;
    const float Margin = 60, InsetRadius = 132, InsetY = 190;

    static readonly SKColor Ink = SKColor.Parse("#231f1c"), Rule = SKColor.Parse("#8a7350"), White = SKColor.Parse("#fdfcf8"), Flag = SKColor.Parse("#a8262b");

    /// <summary>The tee sets' squares, back tee first; chosen for the page, since the file has no tee colours.</summary>
    static readonly SKColor[] TeeColours = new[] { "#1f1c1b", "#94703f", "#7f8289", "#134a75", "#7d1f28", "#3f6b3a" }.Select(SKColor.Parse).ToArray();

    readonly IllustrationOptions _o;
    readonly SKTypeface _bold, _regular, _italic;

    public ObliquePlateRenderer(IllustrationOptions options, IProgress<string>? log = null)
    {
        _o = options;
        _bold = Face("LibreBodoni-SemiBold.ttf", SKFontStyle.Bold);
        _regular = Face("LibreBodoni-Regular.ttf", SKFontStyle.Normal);
        _italic = Face("LibreBodoni-SemiBoldItalic.ttf", SKFontStyle.Italic);
    }

    public void Dispose() { _bold.Dispose(); _regular.Dispose(); _italic.Dispose(); }

    static SKTypeface Face(string file, SKFontStyle style)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "bodoni", file);
        return File.Exists(path) && SKTypeface.FromFile(path) is { } t ? t : SKTypeface.FromFamilyName("Georgia", style);
    }

    public SKSize PageSize => new(PageWidth, PageHeight);

    /// <summary>World → page through the plate's camera, on the drawn ground; it carries the scene and view to the lettering.</summary>
    public sealed class ObliqueProjection(ObliqueScene scene, ObliqueScene.View view) : IPlateProjection
    {
        public ObliqueScene Scene => scene;
        internal ObliqueScene.View View => view;

        public SKPoint Page(Vec2 w) { var (u, v) = scene.Local(w); return Page(u, v); }
        public SKPoint Page(double u, double v) => scene.Camera.Page(u, v, scene.HeightAt(u, v));
        public SKPoint Pixel(Vec2 w) { var p = Page(w); return new SKPoint(p.X * ArtScale, p.Y * ArtScale); }
    }

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeJoin = SKStrokeJoin.Round };

    /// <summary>The hole box and green view go in the top corner the far end of the hole leaves empty: right when it is seen from the left.</summary>
    static bool HeadingOnLeft(ObliqueScene scene) => !scene.FromLeft;
    static float InsetX(ObliqueScene scene) => HeadingOnLeft(scene) ? 330 : PageWidth - 330;

    // ───────────────────────── art ─────────────────────────

    public Plate Render(HoleAnalysis a, string? holeName = null, WasteShapes? waste = null)
    {
        var scene = new ObliqueScene(a, waste, HoleBox, _o.SeedOffset);
        var view = scene.PaintView(scene.Camera, new SKRect(0, 0, PageWidth, PageHeight), ArtScale);
        var pixels = view.Picture;
        using (var c = new SKCanvas(pixels))
        {
            c.Scale(ArtScale);
            float x = InsetX(scene);
            var box = new SKRect(x - InsetRadius, InsetY - InsetRadius, x + InsetRadius, InsetY + InsetRadius);
            var framed = box; framed.Inflate(-10, -10);
            if (scene.GreenCamera(framed) is { } close)
            {
                using var inset = scene.PaintView(close, box, ArtScale).Picture;
                using var image = SKImage.FromBitmap(inset);
                c.SaveLayer();
                c.DrawImage(image, box, new SKSamplingOptions(SKFilterMode.Linear));
                DrawFlag(c, close.Page(scene.Pin.U, scene.Pin.V, scene.HeightAt(scene.Pin.U, scene.Pin.V)));
                using (var fade = new SKPaint { BlendMode = SKBlendMode.DstIn })
                {
                    fade.Shader = SKShader.CreateRadialGradient(new SKPoint(x, InsetY), InsetRadius, [SKColors.Black, SKColors.Black, SKColors.Transparent], [0, .8f, 1], SKShaderTileMode.Clamp);
                    c.DrawRect(box, fade);
                }
                c.Restore();
            }
            DrawFlag(c, scene.Camera.Page(scene.Pin.U, scene.Pin.V, scene.HeightAt(scene.Pin.U, scene.Pin.V)));
        }
        pixels.SetImmutable();
        return new Plate
        {
            Analysis = a, Projection = new ObliqueProjection(scene, view), RulerTop = a.LengthYards,
            UnitsPerYard = (float)(scene.Camera.UnitsPerMetre(scene.Green.U, scene.Green.V, 0) * Yard), HoleName = holeName,
            Art = SKImage.FromBitmap(pixels),
            Darkness = (x, y) => { var p = pixels.GetPixel(x, y); return 1 - (p.Red + p.Green + p.Blue) / (3f * 255); },
        };
    }

    static void DrawFlag(SKCanvas c, SKPoint p)
    {
        const float tall = 36;
        using (var shadow = Fill(Ink.WithAlpha(150))) c.DrawOval(p, new SKSize(3.4f, 2), shadow);
        using (var staff = Stroke(Ink, 1.9f)) c.DrawLine(p.X, p.Y, p.X, p.Y - tall, staff);
        using var b = new SKPathBuilder();
        float y = p.Y - tall;
        b.MoveTo(p.X, y);
        b.CubicTo(p.X + 9, y - 4, p.X + 14, y + 5, p.X + 24, y + 3);
        b.LineTo(p.X + 23, y + 14);
        b.CubicTo(p.X + 14, y + 17, p.X + 9, y + 8, p.X, y + 13);
        b.Close();
        using var cloth = b.Detach();
        using var red = Fill(Flag);
        c.DrawPath(cloth, red);
    }

    // ───────────────────────── page ─────────────────────────

    public void DrawPage(SKCanvas canvas, string courseName, Plate plate)
    {
        canvas.DrawImage(plate.Art, new SKRect(0, 0, PageWidth, PageHeight), new SKSamplingOptions(SKCubicResampler.Mitchell));
        new Lettering(this, canvas, plate).Draw(courseName);
    }

    /// <summary>
    /// The hazards that get a box, nearest the line of play and farthest from the tee first, at least 30 m apart: the
    /// yardage book's carries, and on a par 3 its own bunkers too, which the book leaves off as greenside, and any water the line of play crosses.
    /// </summary>
    static List<(double U, double V)> Hazards(HoleAnalysis a, ObliqueScene scene)
    {
        double Back((double U, double V) p) => ObliqueScene.Distance(p.U, p.V, 0, 0);
        double Off((double U, double V) p) => scene.FromLine(p.U, p.V);
        double ToGreen((double U, double V) p) => ObliqueScene.Distance(p.U, p.V, scene.Green.U, scene.Green.V) / Yard;
        var picked = new List<(double U, double V)>();
        var all = a.BunkerLabels.Where(b => !b.IsFront).Select(b => scene.Local(b.Point)).ToList();
        if (a.Hole.Par == 3)
        {
            all.AddRange(a.Bunkers.Where(b => !a.Foreign.Contains(b) && Geometry.Area(b) is > 25 and < 1254).Select(b => b.Select(scene.Local).MaxBy(Back)));
            // The far bank on the line to the green, which may be hard against the green itself.
            double length = Back(scene.Green);
            for (double d = length; d > 1; d -= .5)
                if (scene.SurfaceAt(scene.Green.U * d / length, scene.Green.V * d / length) == Ground.Water) { picked.Add((scene.Green.U * d / length, scene.Green.V * d / length)); break; }
        }
        foreach (var p in all.Where(p => scene.FadeAt(p.U, p.V) >= .4f && Off(p) < 45 && ToGreen(p) > 8).OrderByDescending(p => Off(p) < 15).ThenByDescending(Back))
        {
            if (picked.Any(q => ObliqueScene.Distance(p.U, p.V, q.U, q.V) < 30)) continue;
            picked.Add(p);
            if (picked.Count == MostHazards) break;
        }
        return picked;
    }

    /// <summary>True when any of a label's box lies under a rounded crown.</summary>
    public static bool Hides(SKRect crown, SKRect label)
    {
        float x = Math.Clamp(crown.MidX, label.Left, label.Right) - crown.MidX, y = Math.Clamp(crown.MidY, label.Top, label.Bottom) - crown.MidY;
        return x * x / (crown.Width * crown.Width / 4) + y * y / (crown.Height * crown.Height / 4) < 1.2f;
    }

    /// <summary>One plate's lettering; <see cref="_taken"/> is what's already on the page, so nothing prints over anything.</summary>
    sealed class Lettering
    {
        readonly ObliquePlateRenderer _r;
        readonly SKCanvas _c;
        readonly Plate _plate;
        readonly HoleAnalysis _a;
        readonly ObliqueScene _scene;
        readonly ObliqueProjection _proj;
        readonly List<TeeSet> _tees;   // back tee first
        readonly List<SKRect> _taken = [];
        readonly double _length;
        readonly bool _headLeft;

        public Lettering(ObliquePlateRenderer r, SKCanvas canvas, Plate plate)
        {
            (_r, _c, _plate, _a, _proj) = (r, canvas, plate, plate.Analysis, (ObliqueProjection)plate.Projection);
            _scene = _proj.Scene;
            _tees = _a.TeeSets.Reverse().ToList();
            _headLeft = HeadingOnLeft(_scene);
            for (int i = 1; i < _scene.Route.Count; i++) _length += ObliqueScene.Distance(_scene.Route[i].U, _scene.Route[i].V, _scene.Route[i - 1].U, _scene.Route[i - 1].V);
        }

        public void Draw(string courseName)
        {
            var pin = _proj.Page(_scene.Pin.U, _scene.Pin.V);
            _taken.Add(new SKRect(pin.X - 8, pin.Y - 42, pin.X + 28, pin.Y + 6));
            TeeMarks();
            if (_a.Hole.Par > 3) { YardsOffTheTee(); YardsToTheGreen(); }
            HoleBoxAndTees();
            GreenFigures();
            Notes();
            foreach (var h in Hazards(_a, _scene)) HazardBox(h);
            Foot(courseName);
        }

        static SKColor TeeColour(int i) => TeeColours[i % TeeColours.Length];

        void Text(string s, float x, float y, float size, SKTypeface face, SKColor colour, SKTextAlign align = SKTextAlign.Left, float halo = 0, SKColor haloColour = default)
        {
            using var font = new SKFont(face, size) { Subpixel = true };
            if (halo > 0) { using var edge = Stroke(haloColour, halo); _c.DrawText(s, x, y, align, font, edge); }
            using var paint = Fill(colour);
            _c.DrawText(s, x, y, align, font, paint);
        }

        static float Width(string s, float size, SKTypeface face) { using var font = new SKFont(face, size) { Subpixel = true }; return font.MeasureText(s); }

        void Square(float x, float y, float w, float h, SKColor colour) { using var f = Fill(colour); _c.DrawRect(x, y, w, h, f); }
        void Dot(SKPoint p, float rx, float ry, SKColor colour) { using var f = Fill(colour); _c.DrawOval(p, new SKSize(rx, ry), f); }
        bool Free(SKRect r) => !_taken.Any(t => t.IntersectsWith(r));

        double ToGreen(double u, double v) => ObliqueScene.Distance(u, v, _scene.Green.U, _scene.Green.V) / Yard;

        /// <summary>The point <paramref name="metres"/> along the line of play.</summary>
        (double U, double V) Along(double metres)
        {
            var r = _scene.Route;
            for (int i = 1; i < r.Count; i++)
            {
                double l = ObliqueScene.Distance(r[i].U, r[i].V, r[i - 1].U, r[i - 1].V);
                if (metres <= l || i == r.Count - 1)
                {
                    double t = l < 1e-9 ? 0 : Math.Min(1, metres / l);
                    return (r[i - 1].U + (r[i].U - r[i - 1].U) * t, r[i - 1].V + (r[i].V - r[i - 1].V) * t);
                }
                metres -= l;
            }
            return r[^1];
        }

        void TeeMarks()
        {
            using var edge = Stroke(White.WithAlpha(200), 1);
            for (int i = 0; i < _tees.Count; i++)
            {
                var p = _proj.Page(_tees[i].Tee);
                Square(p.X - 5, p.Y - 5, 10, 10, TeeColour(i));
                _c.DrawRect(p.X - 5, p.Y - 5, 10, 10, edge);
                _taken.Add(new SKRect(p.X - 12, p.Y - 12, p.X + 12, p.Y + 12));
            }
        }

        /// <summary>200, 250, 300 and 350 yds off the back tee: a pale line across the fairway, its number outside the left end.</summary>
        void YardsOffTheTee()
        {
            foreach (int yards in new[] { 200, 250, 300, 350 })
            {
                if (yards >= _length / Yard - 70) continue;
                double r = yards * Yard;
                var runs = new List<List<SKPoint>>(); List<SKPoint>? run = null;
                for (double turn = -Math.PI / 2; turn < Math.PI / 2; turn += .4 / r)
                {
                    double u = Math.Sin(turn) * r, v = Math.Cos(turn) * r, h = _scene.HeightAt(u, v);
                    if (_scene.SurfaceAt(u, v) == Ground.Fairway && _scene.FromLine(u, v) < 42 && _scene.FadeAt(u, v) > .5f && _proj.View.Sees(u, v, h))
                    {
                        if (run is null) runs.Add(run = []);
                        run.Add(_scene.Camera.Page(u, v, h));
                    }
                    else run = null;
                }
                runs.RemoveAll(q => SKPoint.Distance(q[0], q[^1]) <= 12);
                if (runs.Count == 0) continue;
                using (var pen = Stroke(White.WithAlpha(215), 1.8f))
                    foreach (var q in runs) { using var path = PlateProjection.PixelPath(q, close: false); _c.DrawPath(path, pen); }
                var end = runs.SelectMany(q => q).MinBy(q => q.X);
                string label = yards.ToString();
                float w = Width(label, 19, _r._bold);
                var box = new SKRect(end.X - w - 25, end.Y - 11, end.X - 3, end.Y + 11);
                if (!Free(box)) continue;
                _taken.Add(box);
                Square(box.Left, box.MidY - 4.5f, 9, 9, TeeColour(0));
                Text(label, box.Left + 13, box.MidY + 6.5f, 19, _r._bold, White, halo: 3.4f, haloColour: SKColor.Parse("#1b3a22").WithAlpha(190));
            }
        }

        /// <summary>Straight-line yards to the green: a dot in the middle of the fairway where each round number falls, printed as measured there.</summary>
        void YardsToTheGreen()
        {
            var crowns = _scene.Crowns();
            foreach (int yards in new[] { 75, 100, 125, 150, 175, 200, 225, 250, 300 })
            {
                double d = _length;
                while (d > 60 && Along(d) is var z && ToGreen(z.U, z.V) < yards) d -= 1;
                if (d <= 60 || d / Yard < 130) continue;
                var at = Along(d); var next = Along(d + 2);
                double l = ObliqueScene.Distance(at.U, at.V, next.U, next.V);
                if (l < .1) continue;
                double su = (next.V - at.V) / l, sv = -(next.U - at.U) / l;
                // The longest run of fairway within 40 m either side.
                int from = 0, to = -1, start = int.MinValue;
                for (int k = -40; k <= 41; k++)
                {
                    bool on = k < 41 && _scene.SurfaceAt(at.U + su * k, at.V + sv * k) == Ground.Fairway;
                    if (on && start == int.MinValue) start = k;
                    if (on || start == int.MinValue) continue;
                    if (k - start > to - from) (from, to) = (start, k);
                    start = int.MinValue;
                }
                if (to - from < 9) continue;
                // The middle of the fairway, or the nearest spot across it that no tree stands in front of. The yards are measured from there.
                double middle = (from + to) / 2.0, u = 0, v = 0; SKRect box = default; SKPoint p = default; bool found = false;
                foreach (double aside in Enumerable.Range(0, 41).Select(i => (i + 1) / 2 * (i % 2 == 0 ? 1.0 : -1.0)))
                {
                    if (aside != 0 && (middle + aside < from + 2.5 || middle + aside > to - 2.5)) continue;
                    u = at.U + su * (middle + aside); v = at.V + sv * (middle + aside);
                    p = _proj.Page(u, v); box = new SKRect(p.X - 16, p.Y - 5, p.X + 16, p.Y + 23);
                    if (aside == 0 && !Free(box)) break;   // only a tree moves a number: one that would crowd its neighbours is still left out
                    var spot = SKRect.Inflate(box, 2, 0);
                    if (_proj.View.Sees(u, v, _scene.HeightAt(u, v)) && Free(box) && !crowns.Exists(c => Hides(c, spot))) { found = true; break; }
                }
                if (!found) continue;
                _taken.Add(box);
                Dot(p, 4.2f, 3.3f, Ink);
                Text($"{Math.Round(ToGreen(u, v)):0}", p.X, p.Y + 21, 19.5f, _r._bold, Ink, SKTextAlign.Center, 3, SKColor.Parse("#cfe39a").WithAlpha(150));
            }
        }

        void HoleBoxAndTees()
        {
            float x = _headLeft ? Margin : PageWidth - Margin - 104;
            var box = new SKRect(x, 56, x + 104, 174);
            Square(box.Left, box.Top, box.Width, box.Height, White.WithAlpha(150));
            using (var rule = Stroke(Rule, 2)) _c.DrawRect(box, rule);
            Text(_a.Hole.Number.ToString(), box.MidX, box.Top + 70, 70, _r._regular, Ink, SKTextAlign.Center);
            Text($"Par {_a.Hole.Par}", box.MidX, box.Bottom - 14, 27, _r._italic, Ink, SKTextAlign.Center);
            for (int i = 0; i < _tees.Count; i++)
            {
                float y = 214 + i * 34;
                Square(_headLeft ? box.Left : box.Right - 22, y - 17, 22, 18, TeeColour(i));
                Text(_tees[i].Yards.ToString(), _headLeft ? box.Left + 34 : box.Right - 34, y, 27, _r._bold, Ink, _headLeft ? SKTextAlign.Left : SKTextAlign.Right);
            }
            _taken.Add(box);
            _taken.Add(new SKRect(box.Left - 4, 180, box.Right + 4, 214 + _tees.Count * 34));
        }

        void GreenFigures()
        {
            if (_a.GreenOutline is null) return;
            float x = InsetX(_scene), side = x + InsetRadius - 4, top = InsetY - InsetRadius;
            Text(_a.GreenDepthYards.ToString(), side, top + 34, 30, _r._bold, Ink, SKTextAlign.Center);
            Text("deep", side, top + 54, 17, _r._italic, Ink, SKTextAlign.Center);
            Text($"front {_a.GreenFrontYards}  ·  back {_a.GreenBackYards}", x, InsetY + InsetRadius + 20, 20, _r._italic, Ink, SKTextAlign.Center);
            _taken.Add(new SKRect(x - InsetRadius, top, x + InsetRadius + 30, InsetY + InsetRadius + 28));
        }

        /// <summary>Opposite the hole box: the hole's name, a sentence or two of what the ground does, and the key to the marks.</summary>
        void Notes()
        {
            const float size = 21, leading = 27, wide = 300;
            double rise = -_a.TeeSets[^1].ElevationFt;
            string note = Math.Abs(rise) < 3 ? "The green sits level with the back tee." : $"The green sits {Math.Abs(rise):0} feet {(rise > 0 ? "above" : "below")} the back tee.";
            // A narrower reading is a sliver where the fairway starts or ends, not a landing area.
            if (_a.Hole.Par > 3 && _a.Widths.Where(w => w.Yards >= 15).MinBy(w => w.Yards) is { } width)
                note += $" At {width.StationYards} yards off the back tee the fairway is {width.Yards} yards wide.";
            // As narrow as it goes without another line, so the lines come out even.
            var lines = Wrap(note, size, wide);
            for (float narrower = wide - 10; narrower > 120 && Wrap(note, size, narrower) is var tighter && tighter.Count == lines.Count; narrower -= 10) lines = tighter;

            float x = _headLeft ? PageWidth - 215 : 215, y = PageHeight - 92 - lines.Count * leading, top = y - 24;
            for (int i = 0; i < lines.Count; i++) Text(lines[i], x, y + i * leading, size, _r._italic, Ink, SKTextAlign.Center);
            if (_plate.HoleName?.Trim() is { Length: > 0 } name)
            {
                float big = Math.Min(36, 36 * (wide + 10) / Width(name, 36, _r._regular));
                Text(name, x, y - 34, big, _r._regular, Ink, SKTextAlign.Center);
                top = y - 66;
            }
            float key = PageHeight - 66;
            Square(x - 150, key - 10, 10, 10, TeeColour(0));
            Text("off the tee", x - 134, key, 17, _r._italic, Ink);
            Dot(new SKPoint(x + 5, key - 5), 4.4f, 4.4f, Ink);
            Text("to the green", x + 16, key, 17, _r._italic, Ink);
            Text($"heights ×{ObliqueScene.HeightScale:0.#}", x, key + 24, 15, _r._italic, Ink.WithAlpha(170), SKTextAlign.Center);
            _taken.Add(new SKRect(x - 155, top, x + 155, key + 28));
        }

        List<string> Wrap(string text, float size, float wide)
        {
            var lines = new List<string>(); string line = "";
            foreach (string word in text.Split(' '))
                if (line != "" && Width($"{line} {word}", size, _r._italic) > wide) { lines.Add(line); line = word; }
                else line = line == "" ? word : $"{line} {word}";
            lines.Add(line);
            return lines;
        }

        /// <summary>The carry (straight line to the hazard's far side) from every tee, boxed on the nearest clear paper with a line to the hazard.</summary>
        void HazardBox((double U, double V) hazard)
        {
            var p = _proj.Page(hazard.U, hazard.V);
            float w = 78, h = _tees.Count * 21 + 12, bestScore = float.MaxValue;
            SKRect best = default;
            for (float y = p.Y - 230; y <= p.Y + 230; y += 14)
                for (float x = p.X - 520; x <= p.X + 520; x += 14)
                {
                    var box = new SKRect(x - w / 2, y - h / 2, x + w / 2, y + h / 2);
                    if (box.Left < 40 || box.Right > PageWidth - 40 || box.Top < 40 || box.Bottom > PageHeight - 50) continue;
                    var clear = box; clear.Inflate(12, 12);
                    if (!Free(clear)) continue;
                    float score = SKPoint.Distance(new SKPoint(x, y), p) + LandUnder(box) * 900 + Math.Abs(y - p.Y) * .5f;
                    for (int k = 1; k < 20 && score < bestScore; k++)
                    {
                        var on = new SKPoint(p.X + (x - p.X) * k / 20, p.Y + (y - p.Y) * k / 20);
                        if (!box.Contains(on) && _taken.Any(t => t.Contains(on))) score += 60;
                    }
                    if (score < bestScore) (bestScore, best) = (score, box);
                }
            if (bestScore == float.MaxValue) return;
            _taken.Add(best);
            var end = new SKPoint(p.X < best.Left ? best.Left : p.X > best.Right ? best.Right : best.MidX, Math.Clamp(p.Y, best.Top + 10, best.Bottom - 10));
            using (var pen = Stroke(Ink, 1.5f)) _c.DrawLine(p, end, pen);
            Dot(p, 2.8f, 2.8f, Ink);
            Square(best.Left, best.Top, best.Width, best.Height, White);
            using (var rule = Stroke(Rule, 1.8f)) _c.DrawRect(best, rule);
            for (int i = 0; i < _tees.Count; i++)
            {
                var (u, v) = _scene.Local(_tees[i].Tee);
                float y = best.Top + 22 + i * 21;
                Square(best.Left + 10, y - 10, 10, 10, TeeColour(i));
                Text($"{Math.Round(ObliqueScene.Distance(u, v, hazard.U, hazard.V) / Yard):0}", best.Right - 10, y, 19, _r._bold, Ink, SKTextAlign.Right);
            }
        }

        /// <summary>The share of a box that would cover the painting.</summary>
        float LandUnder(SKRect r)
        {
            int all = 0, on = 0;
            for (float y = r.Top; y <= r.Bottom; y += 9)
                for (float x = r.Left; x <= r.Right; x += 9) { all++; if (_proj.View.Land(new SKPoint(x, y))) on++; }
            return on / (float)all;
        }

        void Foot(string courseName)
        {
            string credit = string.IsNullOrWhiteSpace(_r._o.Credit) ? "" : $"Designed by {_r._o.Credit.Trim()} · {_r._o.Year}  ·  ";
            string foot = $"{courseName.Trim()}  ·  PGA TOUR 2K25  ·  {credit}{Attribution.Text}";
            Text(foot, _headLeft ? Margin : PageWidth - Margin, PageHeight - 28, 14, _r._italic, Ink.WithAlpha(170), _headLeft ? SKTextAlign.Left : SKTextAlign.Right);
        }
    }
}

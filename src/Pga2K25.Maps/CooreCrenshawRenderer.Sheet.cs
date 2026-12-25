using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The Coore &amp; Crenshaw map's pencil work, and the hand-lettered strip under it.</summary>
public sealed partial class CooreCrenshawRenderer
{
    /// <summary>Tee sets the card has room for, longest first.</summary>
    const int MostTeeRows = 4;
    const float StripTop = 985, StripLeft = 111, CardLeft = 620, CardRight = 1594;

    static SKPaint Fill(int grey, int alpha = 255) => new() { IsAntialias = true, Color = new SKColor((byte)grey, (byte)grey, (byte)grey, (byte)alpha) };
    static SKPaint Pen(int grey, float width, int alpha = 255) => new()
    {
        IsAntialias = true, Color = new SKColor((byte)grey, (byte)grey, (byte)grey, (byte)alpha), Style = SKPaintStyle.Stroke,
        StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
    };

    /// <summary>Draws the page in page units. A PDF leaves out the paper's fine <paramref name="grain"/> and the breaks in the contours, which would swell it.</summary>
    public void Draw(SKCanvas canvas, bool grain = true)
    {
        canvas.Clear(Paper);
        using var tooth = Tooth(grain, _seed + 31, land: true); using var turfTooth = Tooth(grain, _seed + 32, land: false);
        Lay(canvas, tooth);
        foreach (var ((tone, heavy), path) in _contours)
        {
            using var pen = Pen(70, heavy ? 0.45f : 0.32f, (heavy ? 25 : 16) * tone + 8);
            using var broken = SKPathEffect.CreateDash([2.2f, 0.9f, 1.1f, 0.7f], 0);
            if (grain) pen.PathEffect = broken;
            canvas.DrawPath(path, pen);
        }
        DrawShore(canvas);
        foreach (var ((tone, near), path) in _strokes)
        {
            using var pen = Pen(near ? 45 : 75, near ? 0.6f : 0.45f, (near ? 185 : 130) * tone / 4);
            canvas.DrawPath(path, pen);
        }
        foreach (var (from, to, width, alpha) in _bushes) { using var pen = Pen(60, width, alpha); canvas.DrawLine(from, to, pen); }
        foreach (var water in _waters) DrawWater(canvas, water);

        using (var white = new SKPaint { IsAntialias = true, Color = Paper }) canvas.DrawPath(_turfPath, white);
        using (var grey = Fill(193)) canvas.DrawPath(_turfPath, grey);
        canvas.Save(); canvas.ClipPath(_turfPath, antialias: true);
        Lay(canvas, turfTooth);
        using (var roll = Pen(110, 0.45f, 120)) canvas.DrawPath(_rollPath, roll);
        canvas.Restore();
        if (_o.ShowPaths) DrawTracks(canvas);
        Ink(canvas, _turfPath, 1.1f, 42);
        DrawWalledWater(canvas);

        using (var grey = Fill(190)) canvas.DrawPath(_teePath, grey);
        Ink(canvas, _teePath, 0.95f, 45);
        DrawSand(canvas);
        using (var grey = Fill(134)) canvas.DrawPath(_greenPath, grey);
        Ink(canvas, _greenPath, 1, 35);
        DrawClubhouses(canvas);
        DrawWoodFloor(canvas);
        foreach (var (at, height, form, seed) in _trees)
            if (form == TreeForm.Conifer) DrawTree(canvas, at, height, new Random(seed)); else DrawRoundTree(canvas, at, height * 0.74f, new Random(seed));
        DrawLinesOfPlay(canvas);
        DrawNumbers(canvas);
        foreach (var at in _practice) Text(canvas, "PRACTICE", at.X, at.Y, 8, 35, SKTextAlign.Center, 0.6f, 0.25f);
        DrawStrip(canvas);
    }

    static void Lay(SKCanvas canvas, SKImage image) => canvas.DrawImage(image, new SKRect(0, 0, PageW, PageH), new SKSamplingOptions(SKFilterMode.Linear));

    /// <summary>Pencil rubbed over the paper's tooth, as a clear black picture: over the land, fading with it, or evenly for the turf.</summary>
    SKImage Tooth(bool grain, int seed, bool land)
    {
        // Without the grain only soft clouds are left, which need few pixels.
        int per = grain ? 1 : 4, w = (int)PageW / per, h = (int)PageH / per;
        var cloud = HurdzanStyleRenderer.Noise(w, h, 26f / per, 26f / per, 2, seed); var cover = new float[w * h];
        if (land)
        {
            for (int j = 0; j < _field.Height; j++)
                for (int i = 0; i < _field.Width; i++)
                {
                    if (_fade[j * _field.Width + i] <= 0.01f) continue;
                    var p = _field.CellCentre(i, j); var at = View.Map(p); int x = (int)(at.X / per), y = (int)(at.Y / per);
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    float t = Tone(p, at);
                    for (int b = Math.Max(0, y - 1); b <= Math.Min(h - 1, y + 1); b++) for (int a = Math.Max(0, x - 1); a <= Math.Min(w - 1, x + 1); a++) cover[b * w + a] = Math.Max(cover[b * w + a], t);
                }
            cover = HurdzanStyleRenderer.Blur(cover, w, h, 9f / per);
        }
        else Array.Fill(cover, 1);
        var rnd = new Random(seed); var px = new byte[w * h * 4];
        for (int i = 0; i < cover.Length; i++)
        {
            float speck = grain ? (rnd.NextSingle() + rnd.NextSingle() + rnd.NextSingle() - 1.5f) * 2 : 0, soft = (cloud[i] - 0.5f) * 6;
            float ink = land ? (9 + 2.5f * soft + 3.5f * speck) * cover[i] + 1.3f * Math.Abs(speck) : 9 + 6 * soft + 7 * speck;
            px[i * 4 + 3] = (byte)Math.Clamp(ink, 0, 45);
        }
        using var map = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        System.Runtime.InteropServices.Marshal.Copy(px, 0, map.GetPixels(), px.Length);
        return SKImage.FromBitmap(map);
    }

    /// <summary>An ink outline gone over a second time here and there.</summary>
    static void Ink(SKCanvas canvas, SKPath path, float width, int grey)
    {
        using (var pen = Pen(grey, width)) canvas.DrawPath(path, pen);
        using var again = Pen(grey, width * 0.6f, 128);
        using var dash = SKPathEffect.CreateDash([26, 41, 9, 30], 7); using var shake = SKPathEffect.CreateDiscrete(5, 0.7f, 3); using var both = SKPathEffect.CreateCompose(dash, shake);
        again.PathEffect = both; canvas.DrawPath(path, again);
    }

    /// <summary>The shore is one thin line, and the sea beyond it bare paper.</summary>
    void DrawShore(SKCanvas canvas)
    {
        foreach (var ring in Sea)
        {
            // Sea that runs off the ground was closed along its rim, which is no shore.
            var run = new List<SKPoint>();
            void Stop() { if (run.Count > 2) Line(canvas, run, 90, 0.7f, 200); run.Clear(); }
            foreach (var p in ring.Append(ring[0]))
            {
                var at = View.Map(p, _seaLevel - _base);
                bool rim = p.X < _field.Origin.X + 3 * _field.Cell || p.Z < _field.Origin.Z + 3 * _field.Cell ||
                           p.X > _field.Origin.X + (_field.Width - 3) * _field.Cell || p.Z > _field.Origin.Z + (_field.Height - 3) * _field.Cell;
                if (rim || at.Y > Foot - 14 || at.X is < 14 or > PageW - 14 || at.Y < 14) Stop(); else run.Add(at);
            }
            Stop();
        }
    }

    static void Line(SKCanvas canvas, IReadOnlyList<SKPoint> pts, int grey, float width, int alpha = 255)
    {
        using var b = new SKPathBuilder(); b.AddPoly(pts.ToArray(), close: false);
        using var path = b.Detach(); using var pen = Pen(grey, width, alpha); canvas.DrawPath(path, pen);
    }

    /// <summary>Bare paper with an ink bank and a few level ripples.</summary>
    static void DrawWater(SKCanvas canvas, SKPath water)
    {
        using (var white = new SKPaint { IsAntialias = true, Color = Paper }) canvas.DrawPath(water, white);
        canvas.Save(); canvas.ClipPath(water, antialias: true);
        var box = water.Bounds; int row = 0;
        using (var pen = Pen(110, 0.45f, 150))
            for (float y = box.Top + 4; y < box.Bottom; y += 5, row++)
                for (float x = box.Left + (row * 7) % 19; x < box.Right; x += 21) canvas.DrawLine(x, y, x + 8 + (row * 3) % 5, y, pen);
        canvas.Restore();
        Ink(canvas, water, 0.9f, 60);
    }

    /// <summary>Walled water lies over the turf; turf drawn later in the course file lies over it again.</summary>
    void DrawWalledWater(SKCanvas canvas)
    {
        for (int i = 0; i < _layers.WaterWalls.Count; i++)
        {
            if (!OnTheCourse(_layers.WaterWalls[i])) continue;
            using var water = Shape([_layers.WaterWalls[i]]);
            DrawWater(canvas, water);
            using var over = Shape(_layers.WaterWallOver[i], SKPathFillType.Winding);
            canvas.Save(); canvas.ClipPath(water, antialias: true);
            using (var grey = Fill(188)) canvas.DrawPath(over, grey);
            using (var pen = Pen(42, 0.9f)) canvas.DrawPath(over, pen);
            canvas.Restore();
        }
    }

    /// <summary>Paths and roads as a white strip between two ink lines. A road that carries on past the drawing ends in an open arrowhead.</summary>
    void DrawTracks(SKCanvas canvas)
    {
        void Strip(Ribbon r, float width)
        {
            var pts = r.Points.Select(Map).ToList();
            Line(canvas, pts, 50, width + 1.7f); Line(canvas, pts, 253, width);
        }
        foreach (var path in _layers.TrimToPlay(_layers.Paths, _o.PathReachMetres)) Strip(path, 2.1f);
        foreach (var road in _layers.Roads)
            foreach (var part in _layers.TrimToPlay([road], FadeFrom + FadeOver / 3))
            {
                Strip(part, 3.4f);
                if (Vec2.Distance(part.Points[0], road.Points[0]) > 1) Arrow(View.Map(part.Points[1]), View.Map(part.Points[0]));
                if (Vec2.Distance(part.Points[^1], road.Points[^1]) > 1) Arrow(View.Map(part.Points[^2]), View.Map(part.Points[^1]));
            }
        void Arrow(SKPoint from, SKPoint to)
        {
            float d = SKPoint.Distance(from, to); if (d < 0.01f) return;
            var t = new SKPoint((to.X - from.X) / d, (to.Y - from.Y) / d);
            SKPoint At(float on, float off) => new(to.X + t.X * on - t.Y * off, to.Y + t.Y * on + t.X * off);
            using var b = new SKPathBuilder(); b.AddPoly([At(-1, 1.9f), At(-2.5f, 5.5f), At(10, 0), At(-2.5f, -5.5f), At(-1, -1.9f)], close: false);
            using var head = b.Detach(); using var white = new SKPaint { IsAntialias = true, Color = Paper }; using var pen = Pen(50, 0.9f);
            canvas.DrawPath(head, white); canvas.DrawPath(head, pen);
        }
    }

    /// <summary>Bare paper with a thin lip, and the lip again just inside.</summary>
    void DrawSand(SKCanvas canvas)
    {
        using (var white = new SKPaint { IsAntialias = true, Color = Paper }) canvas.DrawPath(_sandPath, white);
        using (var pen = Pen(75, 0.7f)) canvas.DrawPath(_sandPath, pen);
        canvas.Save(); canvas.ClipPath(_sandPath, antialias: true); canvas.Translate(0, 1.5f);
        using (var pen = Pen(110, 0.45f, 170)) canvas.DrawPath(_sandPath, pen);
        canvas.Restore();
    }

    /// <summary>A plain block with a line inside it, where a clubhouse stands. Its size is a stand-in, not the real building's.</summary>
    void DrawClubhouses(SKCanvas canvas)
    {
        foreach (var o in _course.PlacedObjects.Where(o => o.AssetPath.Contains("/Clubhouses/") && _layers.DistanceToPlay(o.Position) < PracticeReach))
        {
            double yaw = o.Yaw * Math.PI / 180; var along = new Vec2(Math.Cos(yaw), -Math.Sin(yaw)); var across = new Vec2(Math.Sin(yaw), Math.Cos(yaw));
            foreach (double inset in new[] { 0, 3.5 })
            {
                double l = 19 - inset, d = 8 - inset;
                using var block = Shape([[o.Position + along * l + across * d, o.Position - along * l + across * d, o.Position - along * l - across * d, o.Position + along * l - across * d]]);
                using var white = new SKPaint { IsAntialias = true, Color = Paper }; using var pen = Pen(40, inset == 0 ? 1 : 0.6f);
                canvas.DrawPath(block, white); canvas.DrawPath(block, pen);
            }
        }
    }

    /// <summary>The soft pencil shade under trees, which runs together where they stand close.</summary>
    void DrawWoodFloor(SKCanvas canvas)
    {
        if (_trees.Count == 0) return;
        using var b = new SKPathBuilder();
        foreach (var t in _trees) b.AddOval(new SKRect(t.At.X - 5.5f, t.At.Y - 3.4f, t.At.X + 7.5f, t.At.Y + 2.8f));
        using var floor = b.Detach();
        using var shade = Fill(70, 62); shade.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.6f);
        canvas.DrawPath(floor, shade);
    }

    /// <summary>A round-headed tree: a short trunk under a loose, lobed crown, shaded on its right.</summary>
    static void DrawRoundTree(SKCanvas canvas, SKPoint at, float height, Random rnd)
    {
        float wide = height * (0.36f + 0.07f * rnd.NextSingle()), tall = height * 0.36f, x = at.X, y = at.Y, cy = y - height * 0.62f;
        using (var trunk = Pen(55, 0.75f, 235)) canvas.DrawLine(x, y, x, cy, trunk);
        // Uneven lobes, so no two crowns are the same.
        int lobes = 4 + rnd.Next(4); float turn = rnd.NextSingle() * MathF.Tau; var reach = Enumerable.Range(0, lobes).Select(_ => 0.78f + 0.3f * rnd.NextSingle()).ToArray();
        tall *= 0.8f + 0.4f * rnd.NextSingle();
        var ring = Enumerable.Range(0, lobes * 7).Select(i =>
        {
            float t = i * MathF.Tau / (lobes * 7) + turn, q = reach[i / 7] * (0.86f + 0.22f * MathF.Sin(MathF.PI * (i % 7 + 0.5f) / 7));
            return new SKPoint(x + wide * q * MathF.Cos(t), cy + tall * q * MathF.Sin(t));
        }).ToArray();
        using var b = new SKPathBuilder(); b.AddPoly(ring, close: true);
        using var crown = b.Detach();
        using (var pale = Fill(172 + rnd.Next(26))) canvas.DrawPath(crown, pale);
        canvas.Save(); canvas.ClipPath(crown, antialias: true);
        using (var dark = Fill(98, 200)) canvas.DrawOval(x + wide * 0.55f, cy + tall * 0.5f, wide * 0.95f, tall * 0.95f, dark);
        using (var hatch = Pen(60, 0.4f, 170))
            for (int i = 0; i < 3; i++) { float hx = x + wide * (0.05f + 0.35f * i); canvas.DrawLine(hx, cy + tall * 0.75f, hx + wide * 0.4f, cy - tall * 0.15f, hatch); }
        canvas.Restore();
        using var edge = Pen(55, 0.55f, 230); canvas.DrawPath(crown, edge);
    }

    /// <summary>A narrow upright tree, a few pencil strokes tall.</summary>
    static void DrawTree(SKCanvas canvas, SKPoint at, float height, Random rnd)
    {
        float lean = (rnd.NextSingle() - 0.5f) * 2, w = height * 0.105f, x = at.X, y = at.Y;
        using (var b = new SKPathBuilder())
        {
            b.AddPoly([new(x + lean, y - height), new(x + w, y - height * 0.42f), new(x + w * 0.55f, y - height * 0.2f), new(x - w * 0.55f, y - height * 0.22f), new(x - w, y - height * 0.5f)], close: true);
            using var crown = b.Detach(); using var grey = Fill(85, 200); canvas.DrawPath(crown, grey);
        }
        using (var trunk = Pen(60, 0.6f, 230)) canvas.DrawLine(x, y, x + lean, y - height - 1, trunk);
        using var twig = Pen(70, 0.4f, 170);
        for (int i = 0; i < 3; i++) { float up = y - height * (0.25f + 0.5f * rnd.NextSingle()); canvas.DrawLine(x - w * 1.3f, up + 1, x + w * 1.2f, up - 0.6f, twig); }
    }

    void DrawLinesOfPlay(SKCanvas canvas)
    {
        using var tick = Pen(40, 0.8f); using var pole = Pen(25, 0.9f); using var dark = Fill(25);
        foreach (var h in _holes)
        {
            foreach (var line in LinesOfPlay(h)) Line(canvas, line.Select(Map).ToList(), 45, 0.7f, 235);
            foreach (var t in h.Hole.Tees.Append(h.BackTee)) canvas.DrawCircle(View.Map(t), 0.9f, dark);
            var pin = View.Map(h.Route[^1]);
            for (int i = 1; i < h.Route.Count - 1; i++)
            {
                if (Vec2.Distance(h.Route[i], h.Route[^1]) < 35) continue;
                SKPoint at = View.Map(h.Route[i]), a = View.Map(h.Route[i - 1]), b = View.Map(h.Route[i + 1]); float d = Math.Max(0.01f, SKPoint.Distance(a, b));
                float dx = -(b.Y - a.Y) / d * 3.4f, dy = (b.X - a.X) / d * 3.4f;
                canvas.DrawLine(at.X - dx, at.Y - dy, at.X + dx, at.Y + dy, tick);
            }
            canvas.DrawLine(pin.X, pin.Y + 1, pin.X, pin.Y - 8.5f, pole);
            using var f = new SKPathBuilder(); f.AddPoly([new(pin.X, pin.Y - 8.5f), new(pin.X + 4.4f, pin.Y - 7), new(pin.X, pin.Y - 5.3f)], close: true);
            using var flag = f.Detach(); canvas.DrawPath(flag, dark);
        }
    }

    void DrawNumbers(SKCanvas canvas)
    {
        using var ring = Pen(35, 1);
        foreach (var (number, at) in _numbers)
        {
            using (var disc = Fill(_turfPath.Contains(at.X, at.Y) ? 222 : 253)) canvas.DrawCircle(at, NumberRadius, disc);
            canvas.DrawCircle(at, NumberRadius, ring);
            Text(canvas, number.ToString(CultureInfo.InvariantCulture), at.X, at.Y + (number < 10 ? 4.1f : 3.5f), number < 10 ? 11.5f : 9.6f, 25, SKTextAlign.Center, 0, 0.35f);
        }
    }

    // ---- the strip -----------------------------------------------------------------------------------------------

    /// <summary>The card's columns: every hole, with OUT and IN on a course of more than nine, then TOTAL. Empty without holes.</summary>
    public IReadOnlyList<string> CardHeads()
    {
        var heads = _course.Holes.OrderBy(h => h.Number).Select(h => h.Number.ToString(CultureInfo.InvariantCulture)).ToList();
        if (heads.Count == 0) return heads;
        if (heads.Count > 9) { heads.Insert(9, "OUT"); heads.Add("IN"); }
        heads.Add("TOTAL");
        return heads;
    }

    /// <summary>The card's rows under <see cref="CardHeads"/>: yards for up to four tee sets, longest first, then par.</summary>
    public IReadOnlyList<(string Label, IReadOnlyList<int> Values)> CardRows()
    {
        var holes = _course.Holes.OrderBy(h => h.Number).ToList(); var rows = new List<(string, IReadOnlyList<int>)>();
        if (holes.Count == 0) return rows;
        IReadOnlyList<int> Row(Func<Hole, int> of)
        {
            var v = holes.Select(of).ToList(); int all = v.Sum(), front = v.Take(9).Sum();
            if (v.Count > 9) { v.Insert(9, front); v.Add(all - front); }
            v.Add(all);
            return v;
        }
        var names = TeeSets.Names(_course, _o.Holes?.Tees);
        for (int set = names.Count - 1; set >= Math.Max(0, names.Count - MostTeeRows); set--)
        {
            int s = set; rows.Add((names[s].ToUpperInvariant(), Row(h => (int)Math.Round(h.TeeSetLength(s) / 0.9144))));
        }
        rows.Add(("PAR", Row(h => h.Par)));
        return rows;
    }

    void DrawStrip(SKCanvas canvas)
    {
        Text(canvas, (_course.Name ?? "").ToUpperInvariant(), StripLeft - 1, StripTop + 10, 27, 30, SKTextAlign.Left, 1.6f, 0.5f, 465);
        string place = string.Join(", ", _o.PlaceLines.Where(l => !string.IsNullOrWhiteSpace(l)));
        Text(canvas, place.Length > 0 ? place.ToUpperInvariant() : "COURSE ROUTING", StripLeft, StripTop + 31, 12, 70, SKTextAlign.Left, 3, 0, 465);
        float y = StripTop + 52;
        if (!string.IsNullOrWhiteSpace(_o.Credit)) { Text(canvas, $"Designed by {_o.Credit.Trim()}", StripLeft, y, 10.5f, 45, SKTextAlign.Left, 0.2f, 0, 465); y += 16; }
        Text(canvas, StyleCredit, StripLeft, y, 10.5f, 75, SKTextAlign.Left, 0.2f);
        Text(canvas, Attribution.Text, StripLeft, y + 16, 9, 105, SKTextAlign.Left, 0.2f);

        var heads = CardHeads(); var rows = CardRows();
        if (heads.Count == 0) return;
        // A short course's card keeps a full one's columns and sits against the right-hand edge.
        const float label = 92; float column = Math.Min(42.5f, (CardRight - CardLeft - label) / heads.Count), left = CardRight - label - column * heads.Count, step = Math.Min(21, 84f / rows.Count);
        var rnd = new Random(_seed + 77);
        for (int r = -1; r < rows.Count; r++)
        {
            float at = StripTop + 3 + (r + 1) * step;
            Text(canvas, r < 0 ? "HOLE" : rows[r].Label, left, at, 11, 45, SKTextAlign.Left, 0.6f, 0, label - 8);
            for (int c = 0; c < heads.Count; c++)
            {
                bool strong = r < 0 || !char.IsAsciiDigit(heads[c][0]);
                Text(canvas, r < 0 ? heads[c] : rows[r].Values[c].ToString(CultureInfo.InvariantCulture), left + label + (c + 0.5f) * column, at, r < 0 ? 11 : 11.5f,
                    strong ? 30 : 60, SKTextAlign.Center, 0, strong ? 0.3f : 0, column);
            }
            if (r == rows.Count - 1) continue;
            float width = CardRight - left + 4, sway = rnd.NextSingle() * 6;
            Line(canvas, Enumerable.Range(0, 61).Select(i => new SKPoint(left - 4 + width * i / 60, at + step * 0.31f + 0.25f * MathF.Sin(sway + i * 0.31f) + 0.12f * MathF.Sin(sway * 2 + i * 0.83f))).ToList(),
                80, r < 0 ? 0.8f : 0.45f, r < 0 ? 220 : 120);
        }
    }

    /// <summary>Hand lettering set letter by letter: the face's 1 and I are so narrow that pairs run together. Shrinks to fit <paramref name="most"/>.</summary>
    void Text(SKCanvas canvas, string text, float x, float y, float size, int grey, SKTextAlign align, float track = 0, float bold = 0, float most = float.MaxValue)
    {
        if (text.Length == 0) return;
        var face = LayeredWoodRenderer.FaceFor(_hand, text);
        using var font = new SKFont(face, size) { Subpixel = true };
        bool figures = text.All(char.IsAsciiDigit), narrow = figures || text == "IN";
        var letters = text.EnumerateRunes().Select(r => r.ToString()).ToList();
        float Wide(string s) => (narrow && s is "1" or "I" ? Math.Max(font.MeasureText(s), font.Size * 0.44f) : font.MeasureText(s) + (figures || text == "OUT" ? font.Size * 0.05f : 0)) + track;
        float all = letters.Sum(Wide) - track;
        if (all > most) { font.Size = size * most / all; track *= most / all; all = letters.Sum(Wide) - track; }
        x -= align == SKTextAlign.Center ? all / 2 : align == SKTextAlign.Right ? all : 0;
        using var ink = Fill(grey);
        if (bold > 0) { ink.Style = SKPaintStyle.StrokeAndFill; ink.StrokeWidth = bold; }
        foreach (var s in letters) { canvas.DrawText(s, x + (Wide(s) - track - font.MeasureText(s)) / 2, y, SKTextAlign.Left, font, ink); x += Wide(s); }
    }
}

using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The Strantz Style's frame: stitched leather rails with a basket weave, a yoke tooled with leaf scrolls, rope, studs, a lasso, the title plate, the credit seal and the scorecard stamped into the bottom rail. All of it is drawn here; nothing is copied.</summary>
public sealed partial class StrantzPlanRenderer
{
    /// <summary>The leather's outer edge, in from the page's edge, so the lasso can spill past it.</summary>
    const float Edge = 26;
    static readonly SKPoint[] Studs = [new(62, 62), new(PageW - 62, 62), new(62, PageH - 62), new(PageW - 62, PageH - 62)];

    static SKPaint Shadow(double strength, float blur) => new() { Color = SKColors.Black.WithAlpha((byte)(strength * 255)), IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, blur) };
    static SKColor Cream(double strength) => new(236, 231, 220, (byte)(strength * 255));

    void DrawLeather(SKCanvas canvas)
    {
        canvas.Clear(Margin);
        var hide = new SKRect(Edge, Edge, PageW - Edge, PageH - Edge);
        using (var s = Shadow(0.35, 2.4f)) canvas.DrawRoundRect(new SKRect(hide.Left, hide.Top + 2, hide.Right, hide.Bottom + 2), 5, 5, s);
        using (var f = Fill(Leather)) canvas.DrawRoundRect(hide, 5, 5, f);

        canvas.Save();
        canvas.ClipRoundRect(new SKRoundRect(hide, 5), antialias: true);
        for (int i = 0; i < 5200; i++)
        {
            float x = Rnd() * PageW, y = Rnd() * PageH, r = 3 + Rnd() * 13;
            using var f = Fill(Rnd() < 0.5f ? Tone(145, 0.035 * Rnd()) : Tone(0, 0.13 * Rnd()));
            canvas.DrawOval(x, y, r, r * 0.6f, f);
        }
        using (var grain = new SKPaint { IsAntialias = true })
            for (int i = 0; i < 26000; i++)
            {
                grain.Color = Rnd() < 0.45f ? Tone(218, 0.13 * Rnd()) : Tone(0, 0.4 * Rnd());
                canvas.DrawRect(Rnd() * PageW, Rnd() * PageH, 0.5f + Rnd(), 0.5f + Rnd(), grain);
            }
        foreach (var (w, c) in new[] { (16f, Tone(0, 0.28)), (9f, Tone(0, 0.4)), (2.2f, Tone(194, 0.3)) }) { using var s = Stroke(c, w); canvas.DrawRect(hide, s); }
        canvas.Restore();

        using (var stitch = Stroke(Cream(0.5), 1.25f))
        {
            stitch.StrokeCap = SKStrokeCap.Butt;
            stitch.PathEffect = SKPathEffect.CreateDash([5.5f, 3.6f], 0);
            canvas.DrawRoundRect(SKRect.Inflate(hide, -7, -7), 4, 4, stitch);
        }
        Weave(canvas, new SKRect(100, 42, PageW - 100, Top - 14));
        Weave(canvas, new SKRect(Edge + 13, 150, Left - 9, Bottom - 6));
        Weave(canvas, new SKRect(Right + 9, 150, PageW - Edge - 12, Bottom - 6));
        if (_holes.Count == 0) Weave(canvas, new SKRect(100, Bottom + 30, PageW - 100, PageH - 58));   // no scorecard to stamp there

        canvas.Save();
        using (var b = new SKPathBuilder())
        {
            b.MoveTo(Left, Top);
            for (float x = Left; x <= Right; x += 4) b.LineTo(x, Yoke(x) - 5);
            b.LineTo(Right, Top); b.Close();
            using var yoke = b.Detach();
            canvas.ClipPath(yoke, antialias: true);
        }
        using (var f = Fill(SKColor.Parse("#0F0E10"))) canvas.DrawRect(new SKRect(Left, Top, Right, Top + 150), f);
        using (var dot = new SKPaint { IsAntialias = true })
            for (float y = Top; y < Top + 150; y += 3.1f)
                for (float x = Left; x < Right; x += 3.1f) { dot.Color = Tone(184, 0.07 + 0.13 * Rnd()); canvas.DrawCircle(x + Rnd(), y + Rnd(), 0.62f, dot); }
        Tooling(canvas, -1);
        Tooling(canvas, 1);
        using (var b = new SKPathBuilder())
        {
            b.MoveTo(Left, Yoke(Left) - 2);
            for (float x = Left; x <= Right; x += 4) b.LineTo(x, Yoke(x) - 2);
            using var lip = b.Detach(); using var s = Stroke(Tone(0, 0.42), 16);
            canvas.DrawPath(lip, s);
        }
        canvas.Restore();
    }

    /// <summary>A stamped basket weave that fades out at the ends of its rail.</summary>
    void Weave(SKCanvas canvas, SKRect area)
    {
        const float s = 9;
        bool upright = area.Height > area.Width;
        using var bed = new SKPaint { IsAntialias = true }; using var strand = Stroke(SKColors.White, 0.75f); using var cut = Stroke(SKColors.Black, 1.3f);
        int row = 0;
        for (float y = area.Top; y + s <= area.Bottom + 1; y += s, row++)
        {
            int column = 0;
            for (float x = area.Left; x + s <= area.Right + 1; x += s, column++)
            {
                float t = upright ? (y - area.Top) / area.Height : (x - area.Left) / area.Width, fade = Math.Clamp(Math.Min(t, 1 - t) * 7, 0, 1);
                canvas.Save();
                canvas.Translate(x + s / 2, y + s / 2);
                if ((row + column) % 2 == 1) canvas.RotateDegrees(90);
                bed.Color = Tone(116, 0.2 * fade);
                canvas.DrawOval(0, 0, s * 0.62f, s * 0.4f, bed);
                foreach (float k in new[] { -2f, 0, 2 })
                {
                    using var b = new SKPathBuilder();
                    b.MoveTo(-s * 0.46f, k * 0.9f); b.QuadTo(new SKPoint(0, k * 1.5f), new SKPoint(s * 0.46f, k * 0.9f));
                    using var line = b.Detach();
                    strand.Color = Cream((0.26 + 0.16 * Rnd()) * fade);
                    canvas.DrawPath(line, strand);
                }
                cut.Color = Tone(0, 0.75 * fade);
                canvas.DrawLine(-s * 0.5f, -s * 0.42f, -s * 0.5f, s * 0.42f, cut);
                canvas.Restore();
            }
        }
    }

    /// <summary>One side of the yoke's tooling: a stem that rises and falls, leaves along it, and four scrolls with a rose in each.</summary>
    void Tooling(SKCanvas canvas, int side)
    {
        canvas.Save();
        canvas.Translate(PageW / 2, Top);
        canvas.Scale(side, 1);
        SKPoint[] guide = [new(118, 40), new(150, 62), new(185, 86), new(230, 88), new(268, 60), new(300, 28), new(345, 26), new(372, 62), new(392, 104), new(440, 108), new(478, 84), new(500, 40), new(535, 14), new(570, 14)];
        var stem = Spline(guide);
        for (int i = 2, j = 0; i < stem.Count - 3; i += 3, j++)
        {
            float along = MathF.Atan2(stem[i + 1].Y - stem[i - 1].Y, stem[i + 1].X - stem[i - 1].X);
            int turn = j % 2 == 1 ? 1 : -1;
            Leaf(canvas, stem[i], 34 + Rnd() * 12, along + turn * 0.55f, turn);
        }
        Stem(canvas, stem, 3.2f);
        foreach (var (x, y, r, d) in new[] { (205f, 52f, 30f, 1), (322, 72, 40, -1), (446, 66, 36, 1), (552, 40, 24, -1) })
        {
            for (int i = 0; i < 9; i++)
            {
                float a = d * (i * 0.56f - 0.8f) + (d > 0 ? 0 : MathF.PI * 0.1f);
                Leaf(canvas, new SKPoint(x + MathF.Cos(a) * r * 0.86f, y + MathF.Sin(a) * r * 0.86f), r * (1.12f - 0.05f * i), a + d * 0.95f, -d);
            }
            var scroll = new List<SKPoint>();
            for (float t = 0; t <= 1.0001f; t += 0.015f)
            {
                float q = r * 0.92f * MathF.Pow(Math.Max(0, 1 - t), 0.85f) + 2, a = -d + d * t * MathF.PI * 3.2f;
                scroll.Add(new SKPoint(x + MathF.Cos(a) * q, y + MathF.Sin(a) * q));
            }
            Stem(canvas, scroll, 2.8f);
            Rose(canvas, new SKPoint(x, y), r * 0.34f);
        }
        canvas.Restore();
    }

    /// <summary>A smooth curve through the guide points, ten steps to each span.</summary>
    static List<SKPoint> Spline(SKPoint[] p)
    {
        var o = new List<SKPoint>();
        for (int i = 0; i < p.Length - 1; i++)
        {
            SKPoint a = p[i], b = p[i + 1], z = i > 0 ? p[i - 1] : a, c = i + 2 < p.Length ? p[i + 2] : b;
            for (int k = 0; k < 10; k++)
            {
                float t = k / 10f;
                float At(float z0, float a0, float b0, float c0) => 0.5f * (2 * a0 + (b0 - z0) * t + (2 * z0 - 5 * a0 + 4 * b0 - c0) * t * t + (3 * a0 - z0 - 3 * b0 + c0) * t * t * t);
                o.Add(new SKPoint(At(z.X, a.X, b.X, c.X), At(z.Y, a.Y, b.Y, c.Y)));
            }
        }
        o.Add(p[^1]);
        return o;
    }

    static void Stem(SKCanvas canvas, List<SKPoint> pts, float w)
    {
        using var path = PathOf([pts], close: false);
        foreach (var (width, colour) in new[] { (w + 2.6f, Tone(0, 0.85)), (w, SKColor.Parse("#57534F")), (w * 0.35f, Cream(0.5)) }) { using var s = Stroke(colour, width); canvas.DrawPath(path, s); }
    }

    /// <summary>A curved, lobed leaf standing up from the leather, lit along its outer edge.</summary>
    static void Leaf(SKCanvas canvas, SKPoint at, float length, float angle, int curl)
    {
        const int lobes = 4;
        SKPoint Rib(float t) => new(length * (t - 0.1f * t * t), -length * 0.42f * t * t);
        float Breadth(float t) => length * 0.215f * MathF.Pow(MathF.Max(0, MathF.Sin(MathF.PI * Math.Min(1, t * 0.93f + 0.07f))), 0.7f);
        List<SKPoint> top = [], bottom = [];
        for (int i = 0; i <= 40; i++)
        {
            float t = i / 40f, a = MathF.Atan2(-length * 0.84f * t, length * (1 - 0.2f * t)), w = Breadth(t), lobe = 0.62f + 0.62f * MathF.Abs(MathF.Sin(t * MathF.PI * lobes));
            var m = Rib(t);
            top.Add(new SKPoint(m.X + MathF.Sin(a) * w * 0.55f, m.Y - MathF.Cos(a) * w * 0.55f));
            bottom.Add(new SKPoint(m.X - MathF.Sin(a) * w * lobe, m.Y + MathF.Cos(a) * w * lobe));
        }
        canvas.Save();
        canvas.Translate(at.X, at.Y); canvas.RotateRadians(angle); canvas.Scale(1, curl);
        using var blade = PathOf([[default, .. top, .. Enumerable.Reverse(bottom)]]);
        using (var s = Shadow(0.9, 1.6f)) { canvas.Save(); canvas.Translate(0, 1.7f); canvas.DrawPath(blade, s); canvas.Restore(); }
        using (var f = Fill(SKColors.White))
        {
            f.Shader = SKShader.CreateLinearGradient(new SKPoint(0, -length * 0.5f), new SKPoint(0, length * 0.22f), [SKColor.Parse("#AAA49B"), SKColor.Parse("#6D6965"), SKColor.Parse("#343234")], [0, 0.45f, 1], SKShaderTileMode.Clamp);
            canvas.DrawPath(blade, f);
        }
        using (var s = Stroke(Tone(8, 0.9), 1.3f)) canvas.DrawPath(blade, s);
        canvas.Save();
        canvas.ClipPath(blade, antialias: true);
        using (var b = new SKPathBuilder())
        {
            for (int i = 1; i < lobes * 2; i++)
            {
                float t = i / (lobes * 2f), w = Breadth(t);
                var m = Rib(t);
                b.MoveTo(Rib(Math.Max(0, t - 0.13f))); b.QuadTo(new SKPoint(m.X, m.Y + w * 0.35f), new SKPoint(m.X + w * 0.15f, m.Y + w * 1.05f));
            }
            using var veins = b.Detach();
            using (var s = Stroke(Tone(8, 0.65), 0.9f)) canvas.DrawPath(veins, s);
            canvas.Translate(0.9f, -0.5f);
            using (var s = Stroke(Cream(0.26), 0.6f)) canvas.DrawPath(veins, s);
        }
        canvas.Restore();
        using (var rib = PathOf([Enumerable.Range(0, 21).Select(i => Rib(i / 20f)).ToList()], close: false)) using (var s = Stroke(Tone(10, 0.8), 1.1f)) canvas.DrawPath(rib, s);
        using (var lit = PathOf([top], close: false)) using (var s = Stroke(Cream(0.55), 0.9f)) canvas.DrawPath(lit, s);
        canvas.Restore();
    }

    static void Rose(SKCanvas canvas, SKPoint at, float r)
    {
        canvas.Save();
        canvas.Translate(at.X, at.Y);
        using var edge = Stroke(Tone(6, 0.9), 1.1f);
        foreach (var (petals, reach, turn) in new[] { (7, r, 0f), (5, r * 0.62f, 0.4f) })
            for (int i = 0; i < petals; i++)
            {
                canvas.Save();
                canvas.RotateRadians(turn + i * 2 * MathF.PI / petals);
                using var f = Fill(SKColors.White);
                f.Shader = SKShader.CreateRadialGradient(new SKPoint(reach * 0.65f, 0), reach * 0.55f, [SKColor.Parse("#827D76"), SKColor.Parse("#2A282A")], [0, 1], SKShaderTileMode.Clamp);
                canvas.DrawOval(reach * 0.58f, 0, reach * 0.44f, reach * 0.36f, f);
                canvas.DrawOval(reach * 0.58f, 0, reach * 0.44f, reach * 0.36f, edge);
                canvas.Restore();
            }
        using (var f = Fill(SKColor.Parse("#8D8880"))) canvas.DrawCircle(0, 0, r * 0.2f, f);
        canvas.DrawCircle(0, 0, r * 0.2f, edge);
        canvas.Restore();
    }

    /// <summary>A twisted cord along a line: a dark core with slanted cream strands across it.</summary>
    static void Rope(SKCanvas canvas, IReadOnlyList<SKPoint> pts, float width)
    {
        using (var core = PathOf([pts], close: false)) using (var s = Stroke(SKColor.Parse("#0B0B0C"), width + 2.4f)) canvas.DrawPath(core, s);
        using var b = new SKPathBuilder();
        float along = 0;
        for (int i = 1; i < pts.Count; i++)
        {
            SKPoint a = pts[i - 1], z = pts[i];
            float leg = SKPoint.Distance(a, z), slant = MathF.Atan2(z.Y - a.Y, z.X - a.X) + 0.95f, c = MathF.Cos(slant) * width / 2, d = MathF.Sin(slant) * width / 2;
            for (; along < leg; along += width * 0.62f)
            {
                float x = a.X + (z.X - a.X) * along / leg, y = a.Y + (z.Y - a.Y) * along / leg;
                b.MoveTo(x - c, y - d); b.LineTo(x + c, y + d);
            }
            along -= leg;
        }
        using var strands = b.Detach(); using var cord = Stroke(Cord, width * 0.42f);
        canvas.DrawPath(strands, cord);
    }

    static void DrawCords(SKCanvas canvas)
    {
        Rope(canvas, [new(Left, Top), new(Right, Top)], 5);
        Rope(canvas, [new(Left, Bottom), new(Left, Top)], 5);
        Rope(canvas, [new(Right, Top), new(Right, Bottom)], 5);
        Rope(canvas, [new(Right, Bottom), new(Left, Bottom)], 5);
        var yoke = new List<SKPoint>();
        for (float x = Left; x <= Right; x += 3) yoke.Add(new SKPoint(x, Yoke(x)));
        Rope(canvas, yoke, 6.5f);
        foreach (var at in Studs) Stud(canvas, at);

        // The lasso, hung on the top left stud and spilling past the frame.
        Rope(canvas, Curve(new(70, 60), new(10, 120), new(-2, 250), new(40, 318)), 7.5f);
        foreach (var (at, rx, ry, turn) in new[] { (new SKPoint(76, 150), 58f, 98f, 0.16f), (new(90, 144), 60, 92, -0.10f), (new(82, 154), 64, 104, 0.03f), (new(98, 150), 56, 98, -0.24f) })
        {
            var loop = Enumerable.Range(0, 127).Select(i => i * 0.05f).Select(t =>
            {
                float x = MathF.Cos(t) * rx * (1 + 0.05f * MathF.Sin(3 * t + at.X)), y = MathF.Sin(t) * ry;
                return new SKPoint(at.X + x * MathF.Cos(turn) - y * MathF.Sin(turn), at.Y + x * MathF.Sin(turn) + y * MathF.Cos(turn));
            }).ToList();
            using (var path = PathOf([loop], close: false))
            using (var s = Shadow(0.6, 2))
            {
                s.Style = SKPaintStyle.Stroke; s.StrokeWidth = 8;
                canvas.Save(); canvas.Translate(2, 3); canvas.DrawPath(path, s); canvas.Restore();
            }
            Rope(canvas, loop, 8);
        }
        Rope(canvas, Curve(new(62, 62), new(120, 60), new(150, 200), new(124, 250)), 8);
        using (var f = Fill(SKColor.Parse("#0B0B0C"))) canvas.DrawRoundRect(new SKRect(105, 226, 145, 266), 7, 7, f);
        canvas.Save();
        canvas.ClipRoundRect(new SKRoundRect(new SKRect(107, 228, 143, 264), 6), antialias: true);
        for (int i = 0; i < 6; i++) Rope(canvas, [new(100, 229 + i * 6.6f), new(150, 233 + i * 6.6f)], 6);
        canvas.Restore();
        using (var b = new SKPathBuilder())
        {
            for (int i = -3; i <= 3; i++) { b.MoveTo(40, 318); b.QuadTo(new SKPoint(42 + i * 2, 328), new SKPoint(42 + i * 4.2f, 340)); }
            using var tassel = b.Detach(); using var s = Stroke(SKColor.Parse("#D9D5CA"), 1.3f);
            canvas.DrawPath(tassel, s);
        }
        Stud(canvas, Studs[0]);
    }

    static List<SKPoint> Curve(SKPoint a, SKPoint b, SKPoint c, SKPoint d) => Enumerable.Range(0, 35).Select(i =>
    {
        float t = i / 34f, u = 1 - t, p = u * u * u, q = 3 * u * u * t, r = 3 * u * t * t, s = t * t * t;
        return new SKPoint(p * a.X + q * b.X + r * c.X + s * d.X, p * a.Y + q * b.Y + r * c.Y + s * d.Y);
    }).ToList();

    static void Stud(SKCanvas canvas, SKPoint at)
    {
        const float r = 20;
        using (var s = Shadow(1, 2.4f)) canvas.DrawCircle(at.X, at.Y + 2, r + 1, s);
        using (var f = Fill(SKColor.Parse("#050506"))) canvas.DrawCircle(at, r + 2.5f, f);
        using (var f = Fill(SKColors.White))
        {
            f.Shader = SKShader.CreateTwoPointConicalGradient(new SKPoint(at.X - r * 0.35f, at.Y - r * 0.4f), 1, at, r, [SKColor.Parse("#F1EEE6"), SKColor.Parse("#8D8A84"), SKColor.Parse("#26252A")], [0, 0.5f, 1], SKShaderTileMode.Clamp);
            canvas.DrawCircle(at, r, f);
        }
        using var line = Stroke(Tone(20, 0.6), 0.9f);
        for (int i = 0; i < 12; i++)
        {
            canvas.Save(); canvas.Translate(at.X, at.Y); canvas.RotateDegrees(i * 30);
            canvas.DrawOval(r * 0.58f, 0, r * 0.3f, r * 0.12f, line);
            canvas.Restore();
        }
        canvas.DrawCircle(at, r * 0.22f, line);
    }

    // ---- lettering ------------------------------------------------------------------------------------------------

    /// <summary>The first typeface that has every letter of the text, so an accented name never prints boxes.</summary>
    SKTypeface FaceFor(string text, params SKTypeface[] faces) =>
        faces.FirstOrDefault(f => { using var font = new SKFont(f); return font.ContainsGlyphs(text); }) ?? faces[^1];

    /// <summary>Letters round a circle, reading left to right along the top, or along the bottom.</summary>
    static void Round(SKCanvas canvas, string text, SKPoint c, float radius, bool bottom, SKTypeface face, float size, float spacing, SKColor colour)
    {
        using var font = new SKFont(face, size) { Subpixel = true }; using var ink = Fill(colour);
        var widths = text.Select(ch => font.MeasureText(ch.ToString()) + spacing).ToList();
        int way = bottom ? -1 : 1;
        float at = (bottom ? MathF.PI / 2 : -MathF.PI / 2) - way * widths.Sum() / radius / 2;
        for (int i = 0; i < text.Length; i++)
        {
            float step = way * widths[i] / radius;
            at += step / 2;
            canvas.Save();
            canvas.Translate(c.X + MathF.Cos(at) * radius, c.Y + MathF.Sin(at) * radius);
            canvas.RotateRadians(at + way * MathF.PI / 2);
            canvas.DrawText(text[i].ToString(), 0, size * 0.35f, SKTextAlign.Center, font, ink);
            canvas.Restore();
            at += step / 2;
        }
    }

    public string CourseName => string.IsNullOrWhiteSpace(_o.Title) ? (_course.Name ?? "").Trim() : _o.Title.Trim();

    /// <summary>The course name on one line, or two when one line would shrink it too far.</summary>
    public static IReadOnlyList<string> TitleLines(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (name.Length <= 12 || words.Length < 2) return [string.Join(' ', words)];
        return Enumerable.Range(1, words.Length - 1).Select(i => new[] { string.Join(' ', words.Take(i)), string.Join(' ', words.Skip(i)) })
            .MinBy(l => l.Max(s => s.Length))!;
    }

    void DrawPlate(SKCanvas canvas)
    {
        var (x, y) = (PlateAt.X, PlateAt.Y);
        using (var s = Shadow(0.7, 3.4f)) canvas.DrawCircle(x, y + 3, 110, s);
        using (var f = Fill(SKColor.Parse("#0C0C0E"))) canvas.DrawCircle(PlateAt, 110, f);
        Rope(canvas, Enumerable.Range(0, 211).Select(i => i * MathF.Tau / 210).Select(a => new SKPoint(x + MathF.Cos(a) * 109, y + MathF.Sin(a) * 109)).ToList(), 5.5f);
        using (var s = Stroke(Cord, 2)) canvas.DrawCircle(PlateAt, 99, s);
        using (var s = Stroke(Cord, 1)) canvas.DrawCircle(PlateAt, 70, s);

        string name = CourseName;
        if (name.Length > 0 && !new[] { "golf", "links", "club" }.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            Round(canvas, "GOLF COURSE", PlateAt, 85, bottom: true, _serif, 17, 2.5f, Paper);

        var lines = TitleLines(name.ToUpperInvariant());
        float drop = lines.Count == 1 ? 0 : 10;
        if (_o.Logos?.Get(LogoKind.Mark, LogoTone.Light)?.Image is { } logo)
        {
            const float size = 54;
            float s = size / Math.Max(logo.Width, logo.Height);
            canvas.DrawImage(logo, SKRect.Create(x - logo.Width * s / 2, y + 33 + drop - logo.Height * s / 2, logo.Width * s, logo.Height * s), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        else
        {
            using var pole = Stroke(Cord, 2.2f); using var fill = Fill(Cord);
            float foot = y + 50 + drop * 0.6f, tip = y + 8 + drop;
            canvas.DrawLine(x, foot, x, tip, pole);
            using (var flag = PathOf([[new(x, tip), new(x + 24, tip + 8), new(x, tip + 16)]])) canvas.DrawPath(flag, fill);
            using var b = new SKPathBuilder();
            b.MoveTo(x - 30, foot + 3); b.QuadTo(new SKPoint(x, foot - 9), new SKPoint(x + 30, foot + 3)); b.Close();
            using var hill = b.Detach();
            canvas.DrawPath(hill, fill);
        }
        if (lines.Count == 1) Arch(canvas, lines[0], y - 42, 84);
        else { Arch(canvas, lines[0], y - 74, 56); Arch(canvas, lines[1], y - 21, 56); }
    }

    /// <summary>Western capitals over a gentle arch, outlined in black, cream and black so they stand clear of the plate.</summary>
    void Arch(SKCanvas canvas, string text, float y, float size)
    {
        if (text.Length == 0) return;
        const float widest = 390;
        var face = FaceFor(text, _title, _western, _serif);
        using var font = new SKFont(face, size) { Subpixel = true };
        font.Size = Math.Min(size, size * widest / font.MeasureText(text));
        float width = font.MeasureText(text), k = font.Size / 84;
        font.GetFontMetrics(out var metrics);
        float capital = metrics.CapHeight > 0 ? metrics.CapHeight : font.Size * 0.7f;
        // Every letter's outline goes down before any face, so no letter cuts into its neighbour.
        foreach (var (outline, colour) in new[] { (13f, SKColor.Parse("#0C0C0E")), (8f, Paper), (4f, SKColor.Parse("#0C0C0E")), (0f, Paper) })
        {
            using var paint = outline > 0 ? Stroke(colour, outline * Math.Max(0.55f, k)) : Fill(colour);
            float x = PlateAt.X - width / 2;
            foreach (char ch in text)
            {
                float w = font.MeasureText(ch.ToString()), u = (x + w / 2 - PlateAt.X) / (widest / 2);
                canvas.Save();
                canvas.Translate(x + w / 2, y + 22 * u * u);
                canvas.RotateRadians(u * 0.16f);
                canvas.DrawText(ch.ToString(), 0, capital / 2, SKTextAlign.Center, font, paint);
                canvas.Restore();
                x += w;
            }
        }
    }

    /// <summary>Lower left: the style credit round a plain seal, with the designer inside, or the plan's date when none is set.</summary>
    void DrawSeal(SKCanvas canvas)
    {
        using (var f = Fill(Paper)) canvas.DrawCircle(SealAt, SealRadius, f);
        using (var s = Stroke(Ink, 1.8f)) canvas.DrawCircle(SealAt, SealRadius, s);
        using (var s = Stroke(Ink, 1.2f)) canvas.DrawCircle(SealAt, SealRadius - 23, s);
        Round(canvas, StyleCredit.ToUpperInvariant(), SealAt, SealRadius - 12, bottom: false, _western, 9.6f, 0.7f, Ink);

        string credit = (_o.Credit ?? "").Trim();
        var date = _o.PlanDate ?? DateOnly.FromDateTime(DateTime.Today);
        List<string> lines = credit.Length == 0
            ? [date.ToString("MMMM", CultureInfo.InvariantCulture), date.ToString("yyyy", CultureInfo.InvariantCulture)]
            : ["Designed by", .. TitleLines(credit)];
        float step = lines.Count > 2 ? 20 : 23, y = SealAt.Y - (lines.Count - 1) * step / 2 + 6;
        foreach (string line in lines) { Text(canvas, line, SealAt.X, y, FaceFor(line, _script, _serif), lines.Count > 2 ? 20 : 23, 78, Ink); y += step; }
    }

    static void Text(SKCanvas canvas, string text, float x, float y, SKTypeface face, float size, float width, SKColor colour)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        float wide = font.MeasureText(text);
        if (wide > width) font.Size = size * width / wide;
        using var ink = Fill(colour);
        canvas.DrawText(text, x, y, SKTextAlign.Center, font, ink);
    }

    /// <summary>The scorecard, stamped into the bottom rail.</summary>
    void DrawCard(SKCanvas canvas)
    {
        var columns = CardColumns();
        if (columns.Count > 0)
        {
            const float most = 72;
            float units = columns.Count + 2.2f, unit = Math.Min((PageW - 244) / units, most), width = unit * units, left = (PageW - width) / 2, y = Bottom + 28;
            var box = new SKRect(left - 12, y - 9, left + width + 12, y + 59);
            using (var f = Fill(SKColor.Parse("#121113"))) canvas.DrawRoundRect(box, 6, 6, f);
            using (var s = Stroke(Cream(0.55), 1)) canvas.DrawRoundRect(box, 6, 6, s);
            using (var s = Stroke(Cream(0.4), 0.7f)) canvas.DrawLine(left, y + 17, left + width, y + 17, s);
            float label = unit * 1.6f, x = left + label / 2;
            foreach (var (text, down) in new[] { ("HOLE", 10.5f), ("YARDS", 32.5f), ("PAR", 53.5f) }) Text(canvas, text, x, y + down, _western, 12.5f, label, Cord);
            x = left + label;
            for (int i = 0; i < columns.Count; i++)
            {
                var c = columns[i];
                float w = i == columns.Count - 1 ? label : unit;
                Text(canvas, c.Hole, x + w / 2, y + (c.Total ? 10.5f : 11.5f), c.Total ? _western : _serif, c.Total ? 12.5f : 17, w, c.Total ? Cord : White);
                Text(canvas, c.Yards.ToString(CultureInfo.InvariantCulture), x + w / 2, y + 33.5f, _serif, 15.5f, w, c.Total ? Cord : Cream(0.86));
                Text(canvas, c.Par.ToString(CultureInfo.InvariantCulture), x + w / 2, y + 54.5f, _serif, 15.5f, w, c.Total ? Cord : Cream(0.86));
                x += w;
            }
        }
        Text(canvas, Attribution.Text, PageW / 2, PageH - 38, _serif, 9, 700, Cream(0.8));
    }
}

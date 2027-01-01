using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>FairwayFrame's picture of the ground: the parchment, the shaded land fading into it, and the sea.</summary>
public sealed partial class FairwayFrameRenderer
{
    const int W = (int)PageW, H = (int)PageH;
    /// <summary>Just inside half the game's plot, in metres; ground past it is held at its edge.</summary>
    const double PlotEdge = 990;
    /// <summary>The land is at full strength this near the golf (m), and gone this far from it.</summary>
    const float FullLand = 38, NoLand = 135;
    /// <summary>The sea reaches further out than the land does.</summary>
    const float FullSea = 230, NoSea = 420;
    /// <summary>Sea patches under this many square units are left as land.</summary>
    const double SmallestSea = 9000;
    /// <summary>How much steeper than life the ground is lit, fine, middling and broad, and how much each counts.</summary>
    static readonly (float Blur, float Steeper, float Share)[] Lights = [(0, 3.2f, 0.52f), (5, 4.8f, 0.33f), (14, 7, 0.25f)];

    static readonly SKColor Parchment = SKColor.Parse("#D3C29C"), Shade = SKColor.Parse("#5E5138"), Lit = SKColor.Parse("#EFE2BF"),
        Shallows = SKColor.Parse("#93A19B"), Deep = SKColor.Parse("#6A838B"), Line = SKColor.Parse("#51452F"), Shadow = SKColor.Parse("#3A2F1C"), Scrub = SKColor.Parse("#6B6142");

    Heightfield _field = null!;
    double[] _heights = null!;

    void SurveyGround() => _field = OcmPlanRenderer.Ground(_course, Projection, Page, out _heights);

    PageMask SeaOnPage(PageShapes on)
    {
        var sea = on.MaskOf(OcmPlanRenderer.SeaRings(_field, _heights, TerrainReplay.DetectSeaLevel(_course) + 0.05), holes: true);
        if (sea.IsEmpty) return sea;
        // Only sea that shows counts: on the plot, in the map, and not too far from the golf.
        using var b = new SKPathBuilder(); b.AddRect(LandBox); using var map = b.Detach();
        var near = sea.And(PageMask.Of(Page, map)).And(_golf.Grow(U((FullSea + NoSea) / 2))).And(on.MaskOf([[new(-PlotEdge, -PlotEdge), new(PlotEdge, -PlotEdge), new(PlotEdge, PlotEdge), new(-PlotEdge, PlotEdge)]]));
        using var pieces = near.Outline(SmallestSea);
        if (pieces.IsEmpty) return PageMask.Of(Page, pieces);
        // Small low patches away from the shore stay land, so nothing is washed blue without a shoreline.
        using var open = sea.Smooth(1.5).Outline(SmallestSea, SmallestSea / 4, 3);
        return PageMask.Of(Page, open);
    }

    static float Step(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>The ground's height at every page unit, lightly smoothed.</summary>
    float[] Heights()
    {
        var z = new float[W * H];
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                var w = Projection.Unmap(new SKPoint(x + 0.5f, y + 0.5f));
                z[y * W + x] = (float)_field.Sample(new Vec2(Math.Clamp(w.X, -PlotEdge, PlotEdge), Math.Clamp(w.Z, -PlotEdge, PlotEdge)));
            }
        });
        return HurdzanStyleRenderer.Blur(z, W, H, (float)U(1.45));
    }

    /// <summary>Light from the page's upper left: 0 on the flat, up to 1 facing it, below 0 facing away.</summary>
    void AddLight(float[] total, float[] z, float steeper, float share)
    {
        float tilt = 42 * MathF.PI / 180, side = MathF.Cos(tilt) * MathF.Sqrt(0.5f), up = MathF.Sin(tilt), k = steeper * Projection.PointsPerMetre / 2;
        Parallel.For(0, H, y =>
        {
            int above = Math.Max(0, y - 1) * W, below = Math.Min(H - 1, y + 1) * W;
            for (int x = 0; x < W; x++)
            {
                float gx = (z[y * W + Math.Min(W - 1, x + 1)] - z[y * W + Math.Max(0, x - 1)]) * k, gy = (z[below + x] - z[above + x]) * k;
                total[y * W + x] += share * (((gx + gy) * side + up) / MathF.Sqrt(1 + gx * gx + gy * gy) - up);
            }
        });
    }

    /// <summary>Slow unevenness, about ±1, so the land's edge wanders.</summary>
    static float[] Wander(int seed)
    {
        const int cell = 4, w = W / cell, h = H / cell;
        var rnd = new Random(seed); var n = new float[w * h];
        for (int i = 0; i < n.Length; i++) n[i] = (float)(rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble() - 1.5);
        n = HurdzanStyleRenderer.Blur(n, w, h, 16);
        float spread = MathF.Sqrt(n.Average(v => v * v));
        var o = new float[W * H];
        Parallel.For(0, H, y => { for (int x = 0; x < W; x++) o[y * W + x] = At(n, w, h, (x + 0.5f) / cell - 0.5f, (y + 0.5f) / cell - 0.5f) / spread; });
        return o;
    }

    static float At(float[] f, int w, int h, float x, float y)
    {
        x = Math.Clamp(x, 0, w - 1.001f); y = Math.Clamp(y, 0, h - 1.001f);
        int x0 = (int)x, y0 = (int)y, i = y0 * w + x0; float tx = x - x0, ty = y - y0;
        return (f[i] * (1 - tx) + f[i + 1] * tx) * (1 - ty) + (f[i + w] * (1 - tx) + f[i + w + 1] * tx) * ty;
    }

    /// <summary>The whole ground as a picture, <paramref name="scale"/> pixels to a page unit: paper, land, sea, scrub and the fairways' shadow.</summary>
    SKImage Ground(int scale)
    {
        var z = Heights(); var light = new float[W * H];
        foreach (var (blur, steeper, share) in Lights) AddLight(light, blur > 0 ? HurdzanStyleRenderer.Blur(z, W, H, (float)U(blur)) : z, steeper, share);

        int seed = HurdzanStyleRenderer.StableSeed(_course.Name ?? "");
        var wander = Wander(seed); var dry = HasSea ? Everywhere().Without(_seaMask) : null;
        float[] red = new float[W * H], green = new float[W * H], blue = new float[W * H], shore = new float[W * H];
        _golf.DistanceTo(default); dry?.DistanceTo(default); _seaMask.DistanceTo(default);   // worked out once, before the rows share them
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x; var at = new SKPoint(x + 0.5f, y + 0.5f); var w = Projection.Unmap(at);
                float edge = Math.Min(Math.Min(Step(0, 60, at.X - LandBox.Left), Step(0, 60, LandBox.Right - at.X)), Math.Min(Step(0, 40, at.Y - LandBox.Top), Step(0, 50, LandBox.Bottom - at.Y)));
                float plot = (float)(U(PlotEdge - Math.Max(Math.Abs(w.X), Math.Abs(w.Z))));
                float far = _golf.DistanceTo(at) / Projection.PointsPerMetre;
                float land = (1 - Step(FullLand, NoLand, far + wander[i] * 11)) * edge * Step(0, 25, plot);
                float r = Parchment.Red, g = Parchment.Green, b = Parchment.Blue;
                void Mix(SKColor c, float t) { r += (c.Red - r) * t; g += (c.Green - g) * t; b += (c.Blue - b) * t; }
                Mix(Shade, 0.86f * land * (1 - MathF.Exp(-2.9f * Math.Clamp(-light[i], 0, 1))));
                Mix(Lit, 0.62f * land * (1 - MathF.Exp(-1.7f * Math.Clamp(light[i], 0, 1))));
                float ground = 1 - 0.055f * land; r *= ground; g *= ground; b *= ground;
                if (dry is not null)
                {
                    shore[i] = edge * Step(0, 60, plot) * (1 - Step(FullSea, NoSea, far));
                    float cover = Math.Clamp(0.5f + dry.DistanceTo(at) - _seaMask.DistanceTo(at), 0, 1);
                    if (cover > 0)
                    {
                        float deep = Step(0, 150, dry.DistanceTo(at) / Projection.PointsPerMetre), t = shore[i] * cover * 0.97f;
                        r += (Shallows.Red + (Deep.Red - Shallows.Red) * deep - r) * t; g += (Shallows.Green + (Deep.Green - Shallows.Green) * deep - g) * t; b += (Shallows.Blue + (Deep.Blue - Shallows.Blue) * deep - b) * t;
                    }
                }
                red[i] = r; green[i] = g; blue[i] = b;
            }
        });

        int pw = W * scale, ph = H * scale;
        using var coast = new SKBitmap(new SKImageInfo(pw, ph, SKColorType.Alpha8, SKAlphaType.Premul));
        using (var c = new SKCanvas(coast)) { c.Clear(); c.Scale(scale); using var pen = Pen(SKColors.White, 1.9f); c.DrawPath(_sea, pen); }
        var inked = coast.GetPixelSpan().ToArray(); int inkedRow = coast.RowBytes;
        var px = new byte[pw * ph * 4];
        Parallel.For(0, ph, y =>
        {
            var rnd = new Random(seed * 31 + y);
            for (int x = 0; x < pw; x++)
            {
                float ux = (x + 0.5f) / scale - 0.5f, uy = (y + 0.5f) / scale - 0.5f, dx = (ux / W - 0.5f) * 2, dy = (uy / H - 0.5f) * 2;
                // The paper darkens toward its corners and has a fine grain.
                float paper = 1.015f - 0.15f * Step(0.45f, 1.05f, MathF.Sqrt((dx * dx + dy * dy) * 0.55f)), grain = (float)(rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble() - 1.5) * 3;
                float ink = inked[y * inkedRow + x] / 255f; if (ink > 0) ink *= Math.Min(1, At(shore, W, H, ux, uy) * 1.3f) * 0.92f;
                byte Tone(float[] f, byte line) { float v = At(f, W, H, ux, uy); return (byte)Math.Clamp((v + (line - v) * ink) * paper + grain, 0, 255); }
                int o = (y * pw + x) * 4; px[o] = Tone(red, Line.Red); px[o + 1] = Tone(green, Line.Green); px[o + 2] = Tone(blue, Line.Blue); px[o + 3] = 255;
            }
        });

        using var surface = SKSurface.Create(new SKImageInfo(pw, ph, SKColorType.Rgba8888, SKAlphaType.Opaque));
        var canvas = surface.Canvas;
        using (var data = SKData.CreateCopy(px)) using (var paper = SKImage.FromPixels(new SKImageInfo(pw, ph, SKColorType.Rgba8888, SKAlphaType.Opaque), data, pw * 4)) canvas.DrawImage(paper, 0, 0, SKSamplingOptions.Default);
        canvas.Scale(scale);
        using (var faint = new SKPaint { IsAntialias = true, Color = Scrub.WithAlpha(62), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.3f) }) canvas.DrawPath(_scrub, faint);
        using (var soft = new SKPaint { IsAntialias = true, Color = Shadow.WithAlpha(90), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 3.2f) })
        {
            canvas.Translate(1.2f, 2);
            canvas.DrawPath(_fairways, soft); canvas.DrawPath(_tees, soft); canvas.DrawPath(_water, soft);
        }
        return surface.Snapshot();
    }

    PageMask Everywhere() { using var b = new SKPathBuilder(); b.AddRect(SKRect.Create(PageW, PageH)); using var all = b.Detach(); return PageMask.Of(Page, all); }
}

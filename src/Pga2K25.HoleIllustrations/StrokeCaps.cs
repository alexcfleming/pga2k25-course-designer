using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// Studio's own thin, angular single-stroke capitals for hand-lettered titles: each glyph is a few pen strokes on a
/// cap-height grid (y 0 at the cap line, 1 at the baseline), drawn with a per-stroke wobble so no two letters are the
/// same, and sitting on a guide rule. Not traced from any lettering: a plain geometric alphabet with a few long
/// strokes and sharp corners.
/// </summary>
public static class StrokeCaps
{
    /// <summary>Glyph → (advance width, strokes). Coordinates in cap heights.</summary>
    static readonly Dictionary<char, (float Width, float[][] Strokes)> Glyphs = Build();

    static Dictionary<char, (float, float[][])> Build()
    {
        var g = new Dictionary<char, (float, float[][])>();
        void G(char c, float w, params string[] strokes) =>
            g[c] = (w, strokes.Select(s => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(p => p.Split(',')).Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToArray());
        G('A', 0.62f, "0,1 0.3,0 0.62,1", "0.12,0.62 0.5,0.6");
        G('B', 0.52f, "0,1 0,0 0.42,0.04 0.46,0.24 0.04,0.48 0.5,0.56 0.52,0.88 0,1");
        G('C', 0.52f, "0.52,0.08 0.38,0 0.06,0.1 0,0.5 0.08,0.9 0.36,1 0.52,0.92");
        G('D', 0.56f, "0,0 0,1 0.4,0.94 0.56,0.5 0.42,0.06 0,0");
        G('E', 0.46f, "0.46,0 0,0 0,1 0.46,1", "0,0.5 0.34,0.48");
        G('F', 0.44f, "0.44,0 0,0 0,1", "0,0.48 0.32,0.46");
        G('G', 0.56f, "0.52,0.08 0.36,0 0.06,0.1 0,0.5 0.08,0.9 0.36,1 0.56,0.9 0.56,0.56 0.3,0.56");
        G('H', 0.54f, "0,0 0,1", "0.54,0 0.54,1", "0,0.52 0.54,0.48");
        G('I', 0.08f, "0.04,0 0.04,1");
        G('J', 0.4f, "0.4,0 0.4,0.82 0.28,1 0.06,0.96 0,0.8");
        G('K', 0.5f, "0,0 0,1", "0.5,0 0.02,0.56 0.5,1");
        G('L', 0.42f, "0,0 0,1 0.42,1");
        G('M', 0.7f, "0,1 0.04,0 0.35,0.62 0.66,0 0.7,1");
        G('N', 0.56f, "0,1 0,0 0.56,1 0.56,0");
        G('O', 0.6f, "0.3,0 0.04,0.14 0,0.5 0.06,0.88 0.3,1 0.54,0.88 0.6,0.5 0.54,0.12 0.3,0");
        G('P', 0.48f, "0,1 0,0 0.42,0.04 0.48,0.26 0.42,0.46 0,0.52");
        G('Q', 0.6f, "0.3,0 0.04,0.14 0,0.5 0.06,0.88 0.3,1 0.54,0.88 0.6,0.5 0.54,0.12 0.3,0", "0.36,0.72 0.62,1.06");
        G('R', 0.5f, "0,1 0,0 0.42,0.04 0.48,0.26 0.42,0.46 0,0.52 0.5,1");
        G('S', 0.48f, "0.46,0.08 0.24,0 0.02,0.1 0.04,0.38 0.44,0.56 0.48,0.86 0.24,1 0,0.92");
        G('T', 0.54f, "0,0 0.54,0", "0.27,0 0.27,1");
        G('U', 0.54f, "0,0 0,0.78 0.14,1 0.4,1 0.54,0.78 0.54,0");
        G('V', 0.58f, "0,0 0.29,1 0.58,0");
        G('W', 0.8f, "0,0 0.18,1 0.4,0.3 0.62,1 0.8,0");
        G('X', 0.54f, "0,0 0.54,1", "0.54,0 0,1");
        G('Y', 0.54f, "0,0 0.27,0.52 0.54,0", "0.27,0.52 0.27,1");
        G('Z', 0.5f, "0,0 0.5,0 0,1 0.5,1");
        G('0', 0.48f, "0.24,0 0.02,0.16 0,0.5 0.04,0.86 0.24,1 0.44,0.86 0.48,0.5 0.44,0.14 0.24,0");
        G('1', 0.22f, "0,0.18 0.2,0 0.2,1");
        G('2', 0.46f, "0.02,0.16 0.22,0 0.42,0.08 0.44,0.32 0,1 0.46,1");
        G('3', 0.44f, "0.02,0.08 0.4,0.02 0.18,0.44 0.44,0.6 0.42,0.9 0.2,1 0,0.92");
        G('4', 0.48f, "0.36,1 0.36,0 0,0.68 0.48,0.66");
        G('5', 0.44f, "0.42,0 0.04,0 0,0.44 0.3,0.42 0.44,0.62 0.4,0.92 0.18,1 0,0.92");
        G('6', 0.46f, "0.4,0.04 0.14,0.16 0,0.6 0.06,0.92 0.26,1 0.44,0.88 0.42,0.6 0.22,0.5 0.02,0.6");
        G('7', 0.44f, "0,0 0.44,0 0.14,1");
        G('8', 0.46f, "0.23,0.48 0.04,0.32 0.06,0.08 0.23,0 0.4,0.08 0.42,0.32 0.23,0.48 0.02,0.66 0.04,0.92 0.23,1 0.42,0.92 0.46,0.66 0.23,0.48");
        G('9', 0.46f, "0.44,0.4 0.24,0.5 0.04,0.4 0.04,0.12 0.24,0 0.44,0.1 0.46,0.4 0.34,0.84 0.06,0.98");
        G('.', 0.08f, "0.02,0.96 0.06,1");
        G(',', 0.1f, "0.06,0.92 0.02,1.1");
        G('·', 0.12f, "0.04,0.5 0.08,0.52");
        G('-', 0.3f, "0,0.54 0.3,0.52");
        G('&', 0.56f, "0.56,1 0.06,0.4 0.12,0.08 0.3,0.02 0.38,0.2 0.04,0.66 0.14,0.98 0.36,0.96 0.56,0.64");
        G('\'', 0.06f, "0.03,0 0.03,0.22");
        G('(', 0.2f, "0.2,-0.06 0.02,0.3 0.02,0.72 0.2,1.08");
        G(')', 0.2f, "0,-0.06 0.18,0.3 0.18,0.72 0,1.08");
        G('@', 0.78f, "0.52,0.36 0.36,0.3 0.26,0.46 0.32,0.66 0.5,0.64 0.54,0.36 0.56,0.68 0.7,0.66 0.76,0.42 0.66,0.12 0.4,0.02 0.12,0.12 0,0.46 0.1,0.84 0.4,0.98 0.66,0.9");
        G('#', 0.5f, "0.16,0 0.1,1", "0.4,0 0.34,1", "0,0.34 0.5,0.32", "0,0.68 0.48,0.66");
        G('/', 0.36f, "0.36,0 0,1");
        G(' ', 0.34f);
        return g;
    }

    /// <summary>How wide <paramref name="text"/> is at a cap height, with the letter spacing <paramref name="tracking"/> (in cap heights).</summary>
    public static float Measure(string text, float capHeight, float tracking = 0.16f) =>
        text.ToUpperInvariant().Sum(c => (Glyphs.TryGetValue(c, out var g) ? g.Width : 0.4f) + tracking) * capHeight - tracking * capHeight;

    /// <summary>
    /// Draws <paramref name="text"/> in capitals with its baseline at <paramref name="baseline"/>, starting at x. Each
    /// stroke wobbles a little (seeded), so the lettering reads as drawn by hand. Returns the right end.
    /// </summary>
    public static float Draw(SKCanvas canvas, string text, float x, float baseline, float capHeight, SKPaint pen, int seed, float tracking = 0.16f, float wobble = 0.035f)
    {
        var rnd = new Random(seed);
        float cx = x;
        foreach (char raw in text.ToUpperInvariant())
        {
            if (!Glyphs.TryGetValue(raw, out var g)) { cx += (0.4f + tracking) * capHeight; continue; }
            float lean = (float)(rnd.NextDouble() - 0.5) * 0.04f;   // each letter stands a touch off upright
            float lift = (float)(rnd.NextDouble() - 0.5) * 0.04f * capHeight;
            foreach (var s in g.Strokes)
            {
                using var b = new SKPathBuilder();
                for (int i = 0; i + 1 < s.Length; i += 2)
                {
                    float jx = (float)(rnd.NextDouble() - 0.5) * 2 * wobble, jy = (float)(rnd.NextDouble() - 0.5) * 2 * wobble;
                    float gx = s[i] + jx + lean * (1 - s[i + 1]), gy = s[i + 1] + jy;
                    var p = new SKPoint(cx + gx * capHeight, baseline - capHeight + gy * capHeight + lift);
                    if (i == 0) b.MoveTo(p); else b.LineTo(p);
                }
                using var path = b.Detach();
                canvas.DrawPath(path, pen);
            }
            cx += (g.Width + tracking) * capHeight;
        }
        return cx - tracking * capHeight;
    }
}

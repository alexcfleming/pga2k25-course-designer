using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The quick test for "is this point inside" must give the path's own answer everywhere, edges and holes included.</summary>
public class PathCellsTests
{
    [Fact]
    public void Gives_the_paths_own_answer_everywhere()
    {
        var rng = new Random(7);
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        for (int blob = 0; blob < 12; blob++)
        {
            float cx = 40 + (float)rng.NextDouble() * 320, cy = 40 + (float)rng.NextDouble() * 220, r = 12 + (float)rng.NextDouble() * 40;
            var ring = Enumerable.Range(0, 90).Select(i =>
            {
                double a = i * Math.PI / 45, d = r * (0.75 + 0.25 * rng.NextDouble());
                return new SKPoint(cx + (float)(Math.Cos(a) * d), cy + (float)(Math.Sin(a) * d));
            }).ToArray();
            b.AddPoly(ring, true);
        }
        using var path = b.Detach();
        var holds = PathCells.Test(path);
        int inside = 0;
        for (int i = 0; i < 40000; i++)
        {
            float x = -10 + (float)rng.NextDouble() * 440, y = -10 + (float)rng.NextDouble() * 340;
            bool truth = path.Contains(x, y);
            if (truth) inside++;
            Assert.True(truth == holds(x, y), $"({x}, {y}): the path says {truth}");
        }
        Assert.InRange(inside, 2000, 38000);
    }
}

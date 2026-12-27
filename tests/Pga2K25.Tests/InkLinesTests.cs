using System.Diagnostics;
using Pga2K25.HoleIllustrations;
using SkiaSharp;
using Xunit;

namespace Pga2K25.Tests;

/// <summary>Joining the crowns round a wood into one outline (the Trent Jones hole look).</summary>
[Trait("Area", "Products")]
public class InkLinesTests
{
    /// <summary>A wandering ring of overlapping crowns, as round a wood.</summary>
    static List<SKPath> Crowns(int count)
    {
        var rng = new Random(5);
        float radius = count * 13.8f / MathF.Tau;
        return Enumerable.Range(0, count).Select(i =>
        {
            float turn = i * MathF.Tau / count, r = radius * (1 + 0.01f * MathF.Sin(turn * 41));
            using var b = new SKPathBuilder();
            b.AddCircle(radius * 1.1f + r * MathF.Cos(turn), radius * 1.1f + r * MathF.Sin(turn), 9 + 3 * (float)rng.NextDouble());
            return b.Detach();
        }).ToList();
    }

    [Fact]
    public void Joining_in_pairs_draws_the_same_outline_as_one_at_a_time()
    {
        var crowns = Crowns(200);
        using var slow = InkLines.Union(crowns);
        using var quick = InkLines.UnionOfMany(crowns);
        Assert.Equal(slow.PointCount, quick.PointCount);
        Assert.Equal(slow.TightBounds, quick.TightBounds);
        for (float x = slow.Bounds.Left; x < slow.Bounds.Right; x += 7)
            for (float y = slow.Bounds.Top; y < slow.Bounds.Bottom; y += 7)
                Assert.Equal(slow.Contains(x, y), quick.Contains(x, y));
    }

    /// <summary>One wood on a real course has thousands of crowns: its plate had not finished after a quarter of an hour.</summary>
    [Fact]
    public void A_big_wood_does_not_hold_the_plate_up()
    {
        var crowns = Crowns(4000);
        var clock = Stopwatch.StartNew();
        using var outline = InkLines.UnionOfMany(crowns);
        Assert.True(outline.PointCount > 4000);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"{clock.Elapsed.TotalSeconds:0} s");
    }

    [Fact]
    public void Nothing_to_join_is_an_empty_outline() => Assert.True(InkLines.UnionOfMany([]).IsEmpty);
}

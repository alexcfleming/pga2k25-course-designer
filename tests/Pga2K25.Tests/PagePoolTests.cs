using Pga2K25.GreensBook;
using SkiaSharp;
using Xunit;

namespace Pga2K25.Tests;

/// <summary>Pages drawn side by side (7.0) come out as if drawn one by one, and the faster PNG saving keeps every pixel.</summary>
[Trait("Area", "Core")]
public class PagePoolTests
{
    sealed class Page(int number, Action<int> gone) : IDisposable
    {
        public int Number => number;
        public void Dispose() => gone(number);
    }

    [Fact]
    public void ResultsKeepTheItemsOrder_AndNeverMoreAtOnceThanAsked()
    {
        int running = 0, most = 0;
        var results = PagePool.InOrder(Enumerable.Range(1, 18).ToList(), 3, n =>
        {
            int now = Interlocked.Increment(ref running);
            InterlockedMax(ref most, now);
            Thread.Sleep(n % 3 == 0 ? 1 : 8);
            Interlocked.Decrement(ref running);
            return n;
        }).ToList();
        Assert.Equal(Enumerable.Range(1, 18), results);
        Assert.InRange(most, 1, 3);
    }

    [Fact]
    public void AFailedPageStopsTheRun_AndPagesNobodyTookAreDisposed()
    {
        var made = new HashSet<int>(); var gone = new HashSet<int>(); var taken = new List<int>();
        var ex = Assert.Throws<InvalidDataException>(() =>
        {
            foreach (var p in PagePool.InOrder(Enumerable.Range(1, 10).ToList(), 4, n =>
            {
                if (n == 3) throw new InvalidDataException("hole 3");
                lock (made) made.Add(n);
                return new Page(n, x => { lock (gone) gone.Add(x); });
            }))
            {
                taken.Add(p.Number);
                p.Dispose();
            }
        });
        Assert.Equal("hole 3", ex.Message);
        Assert.Equal([1, 2], taken);
        Assert.Equal(made.Order(), gone.Order());
        Assert.DoesNotContain(10, made);
    }

    [Theory]
    [InlineData(400, 16, 32, 8)]    // plenty of both: the ceiling
    [InlineData(400, 4, 16, 4)]     // one per core
    [InlineData(1600, 16, 16, 5)]   // large plates: half of 16 GB holds five
    [InlineData(1600, 8, 2, 1)]     // a small computer still builds, one at a time
    public void AtOnce_FitsTheCoresAndHalfTheMemory(int megabytes, int cores, int gigabytes, int expected) =>
        Assert.Equal(expected, PagePool.AtOnce(megabytes, cores, gigabytes * 1024L * 1024 * 1024));

    [Fact]
    public void PngFile_KeepsEveryPixel()
    {
        using var surface = SKSurface.Create(new SKImageInfo(240, 160));
        using (var paint = new SKPaint { Shader = SKShader.CreatePerlinNoiseTurbulence(0.05f, 0.05f, 3, 7) }) surface.Canvas.DrawPaint(paint);
        using var image = surface.Snapshot();
        using var before = SKBitmap.FromImage(image);
        using var png = PngFile.Encode(image);
        using var after = SKBitmap.Decode(png.ToArray(), before.Info);
        Assert.Equal(before.GetPixelSpan().ToArray(), after.GetPixelSpan().ToArray());
    }

    static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while (value > (seen = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, seen) != seen) { }
    }
}

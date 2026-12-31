using System.Text.Json;
using System.Text.Json.Nodes;
using Pga2K25.TerrainMap;
using Pga2K25.View3D;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The browser the strategy pictures and the MP4s are made in, and pages that draw at the size asked for in any window.</summary>
[Trait("Area", "Core")]
public class PageBrowserTests
{
    /// <summary>A page that answers after two looks, the way an embedded browser hands text back: bare, or as a JSON string.</summary>
    static ScriptCalls Answering(string answer, bool quoted)
    {
        int asked = 0;
        return new ScriptCalls(_ =>
        {
            string text = asked++ switch { 0 => "started", 1 or 2 => "waiting", _ => answer };
            return Task.FromResult<string?>(quoted ? JsonSerializer.Serialize(text) : text);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_answer_is_waited_for_and_read_however_the_browser_hands_it_back(bool quoted)
    {
        var got = await Answering("""{"value":{"data":"data:image/jpeg;base64,AA+/=","n":3}}""", quoted).EvaluateAsync("draw()", CancellationToken.None);
        Assert.Equal("data:image/jpeg;base64,AA+/=", (string?)got!["data"]); Assert.Equal(3, (int)got["n"]!);
        Assert.Null(await Answering("""{"value":null}""", quoted).EvaluateAsync("nothing()", CancellationToken.None));
    }

    [Fact]
    public async Task A_page_that_fails_or_goes_away_says_so()
    {
        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() => Answering("""{"error":"no encoder"}""", false).EvaluateAsync("x", CancellationToken.None));
        Assert.Contains("no encoder", failed.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Answering("gone", false).EvaluateAsync("x", CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ScriptCalls(_ => Task.FromResult<string?>(null)).EvaluateAsync("x", CancellationToken.None));
    }

    [Fact]
    public async Task A_page_that_never_answers_can_be_cancelled()
    {
        using var stop = new CancellationTokenSource(200); bool first = true;
        var calls = new ScriptCalls(_ => { string t = first ? "started" : "waiting"; first = false; return Task.FromResult<string?>(t); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => calls.EvaluateAsync("x", stop.Token));
    }

    /// <summary>In a real browser, spoken to only as an embedded one can be, and in a window of another size than the picture's.</summary>
    [Trait("Speed", "Slow")]
    [StrategySheetTests.BrowserFact]
    public async Task A_still_has_the_size_asked_for_whatever_the_windows()
    {
        var options = new View3DOptions { Map = new View3DOptions().Map with { Terrain = new TerrainMapOptions().Terrain with { CellMetres = 8 } }, MaxGrid = 120, MaxTexture = 256, MaxPlants = 200 };
        string page = Path.Combine(Path.GetTempPath(), $"still-{Guid.NewGuid():N}.html");
        await File.WriteAllTextAsync(page, View3DBuilder.Html(Scene3D.Build(Samples.Course("cassimbo.course"), options), "Cassimbo", options));
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var cancel = limit.Token;
            await using var browser = await HiddenBrowser.OpenAsync(500, 300, 1.25, "Tests", "this is a test", cancel);
            var calls = new ScriptCalls(async script => (string?)await browser.EvaluateAsync(script, cancel));
            await browser.NavigateAsync(new Uri(page).AbsoluteUri, cancel);
            while (!(bool)(await calls.EvaluateAsync("!!window.view3d && !document.getElementById('wait')", cancel).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result! : JsonValue.Create(false)))) await Task.Delay(200, cancel);
            string data = (string)(await calls.EvaluateAsync("view3d.still({ eye: [0, 200, 0], look: [100, 0, 100], fov: 50, size: [540, 675] })", cancel))!;
            using var still = SKBitmap.Decode(Convert.FromBase64String(data[(data.IndexOf(',') + 1)..]));
            Assert.Equal((540, 675), (still.Width, still.Height));
        }
        finally { File.Delete(page); }
    }
}

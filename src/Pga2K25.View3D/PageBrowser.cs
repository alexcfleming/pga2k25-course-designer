using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pga2K25.View3D;

/// <summary>A browser out of sight holding one page of Studio's own: it opens the page and runs script in it.</summary>
public interface IPageBrowser : IAsyncDisposable
{
    Task NavigateAsync(string url, CancellationToken cancel);

    /// <summary>Runs an expression in the page (awaiting a promise) and returns its JSON value.</summary>
    Task<JsonNode?> EvaluateAsync(string expression, CancellationToken cancel);
}

/// <summary>What a job wants of its browser.</summary>
/// <param name="Width">The page's width in page pixels.</param>
/// <param name="Scale">Picture pixels per page pixel. Only a wish: a page that must draw at an exact size is told it (see still and exporter.start).</param>
/// <param name="Folder">The scratch folder's name under the temporary files.</param>
/// <param name="Why">Finishes "Microsoft Edge wasn't found on this computer; …".</param>
public sealed record PageBrowserRequest(int Width, int Height, double Scale, string Folder, string Why);

/// <summary>
/// Where the stills and the MP4s get their browser. The command line uses a hidden Microsoft Edge; Studio puts its own
/// built-in one first, because many companies don't let Edge be controlled by another program.
/// </summary>
public static class PageBrowser
{
    public static Func<PageBrowserRequest, CancellationToken, Task<IPageBrowser>> Opener { get; set; } = Hidden;

    public static async Task<IPageBrowser> Hidden(PageBrowserRequest r, CancellationToken cancel) =>
        await HiddenBrowser.OpenAsync(r.Width, r.Height, r.Scale, r.Folder, r.Why, cancel);
}

/// <summary>
/// Awaits script in a page through a call that can only run it and hand back text at once, as an embedded browser's can:
/// the answer is left in the page and fetched when it is ready.
/// </summary>
/// <param name="run">Runs script in the page and returns its text, bare or as a JSON string (browsers differ).</param>
public sealed class ScriptCalls(Func<string, Task<string?>> run)
{
    int _last;

    public async Task<JsonNode?> EvaluateAsync(string expression, CancellationToken cancel)
    {
        int id = Interlocked.Increment(ref _last);
        string started = Text(await run($"(() => {{ const s = window.__studioCalls ||= {{}}; s[{id}] = ''; (async () => ({expression}))().then(v => {{ s[{id}] = JSON.stringify({{ value: v === undefined ? null : v }}); }}, e => {{ s[{id}] = JSON.stringify({{ error: String(e && e.stack || e) }}); }}); return 'started'; }})()").WaitAsync(cancel));
        if (started != "started") throw new InvalidOperationException("The page didn't run Studio's script.");
        for (int wait = 10; ; wait = Math.Min(wait * 2, 100))
        {
            string got = Text(await run($"(() => {{ const s = window.__studioCalls; if (!s || !({id} in s)) return 'gone'; const v = s[{id}]; if (v === '') return 'waiting'; delete s[{id}]; return v; }})()").WaitAsync(cancel));
            if (got == "waiting") { await Task.Delay(wait, cancel); continue; }
            if (got is "gone" or "") throw new InvalidOperationException("The page closed before it answered.");
            var answer = JsonNode.Parse(got)!.AsObject();
            if (answer["error"] is { } error) throw new InvalidOperationException("The page failed: " + error.GetValue<string>());
            return answer["value"]?.DeepClone();
        }
    }

    /// <summary>The text itself, whether it came bare or as a JSON string.</summary>
    public static string Text(string? got) => got is null or "null" ? "" : got.StartsWith('"') ? JsonSerializer.Deserialize<string>(got) ?? "" : got;
}

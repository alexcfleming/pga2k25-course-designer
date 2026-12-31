using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pga2K25.View3D;

/// <summary>
/// A hidden Microsoft Edge (already on every Windows 10 and 11 computer) holding one page of Studio's own, for work only
/// a browser can do: encoding a playthrough's MP4 and drawing stills of the 3D view. It uses a scratch profile, and
/// disposing it closes the browser and deletes the profile, so nothing stays behind.
/// </summary>
public sealed class HiddenBrowser : IPageBrowser
{
    readonly string _profile; Process? _edge; DevTools? _page;

    HiddenBrowser(string profile) => _profile = profile;

    /// <param name="scale">Picture pixels per page pixel.</param>
    /// <param name="folder">The scratch folder's name under the temporary files.</param>
    /// <param name="why">Finishes "Microsoft Edge wasn't found on this computer; …".</param>
    public static async Task<HiddenBrowser> OpenAsync(int width, int height, double scale, string folder, string why, CancellationToken cancel)
    {
        string exe = Find() ?? throw new InvalidOperationException($"Microsoft Edge wasn't found on this computer; {why}.");
        string profile = Path.Combine(Path.GetTempPath(), "CourseDesignerStudio", folder, $"edge-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(profile);
        var browser = new HiddenBrowser(profile);
        try
        {
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true,
                ArgumentList =
                {
                    "--headless=new", "--remote-debugging-port=0", $"--user-data-dir={profile}", $"--window-size={width},{height}",
                    "--hide-scrollbars", "--no-first-run", "--no-default-browser-check", "--disable-sync", "--disable-extensions",
                    "--mute-audio", "--autoplay-policy=no-user-gesture-required", "--ignore-gpu-blocklist",
                },
            };
            foreach (var extra in (Environment.GetEnvironmentVariable("PGA2K25_BROWSER_ARGS") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)) start.ArgumentList.Add(extra);
            start.ArgumentList.Add("about:blank");
            browser._edge = Process.Start(start) ?? throw new InvalidOperationException("Microsoft Edge didn't start.");
            browser._page = await DevTools.ConnectAsync(profile, cancel);
            await browser.SendAsync("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = width, ["height"] = height, ["deviceScaleFactor"] = scale, ["mobile"] = false }, cancel);
            return browser;
        }
        catch { await browser.DisposeAsync(); throw; }
    }

    public Task<JsonObject> SendAsync(string method, JsonObject? args, CancellationToken cancel) => _page!.SendAsync(method, args, cancel);

    public Task NavigateAsync(string url, CancellationToken cancel) => SendAsync("Page.navigate", new JsonObject { ["url"] = url }, cancel);

    /// <summary>Runs an expression in the page (awaiting a promise) and returns its JSON value.</summary>
    public Task<JsonNode?> EvaluateAsync(string expression, CancellationToken cancel) => _page!.EvaluateAsync(expression, cancel);

    public async ValueTask DisposeAsync()
    {
        // The program started is only Edge's launcher, which hands over to the browser and exits, so the browser is
        // asked to close itself (all its processes go with it); killing the launcher's tree is the fallback.
        if (_page is not null)
        {
            try { using var quick = new CancellationTokenSource(TimeSpan.FromSeconds(3)); await _page.SendAsync("Browser.close", null, quick.Token); } catch { }
            await _page.DisposeAsync();
        }
        try { if (_edge is { HasExited: false }) _edge.Kill(entireProcessTree: true); } catch { }
        try { _edge?.WaitForExit(5000); } catch { }
        _edge?.Dispose();
        for (int i = 0; i < 10 && Directory.Exists(_profile); i++)
        {
            try { Directory.Delete(_profile, recursive: true); } catch { await Task.Delay(300, CancellationToken.None); }
        }
    }

    /// <summary>Microsoft Edge's program, from the usual places or the App Paths registration.</summary>
    public static string? Find()
    {
        // For running Studio's tools where there is no Edge (a build machine): another Chromium browser by name.
        if (Environment.GetEnvironmentVariable("PGA2K25_BROWSER") is { Length: > 0 } named && File.Exists(named)) return named;
        foreach (var root in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData })
        {
            string p = Path.Combine(Environment.GetFolderPath(root), "Microsoft", "Edge", "Application", "msedge.exe");
            if (File.Exists(p)) return p;
        }
        if (OperatingSystem.IsWindows())
            foreach (var hive in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
                if (hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe")?.GetValue(null) is string reg && File.Exists(reg)) return reg;
        return null;
    }

    /// <summary>A minimal DevTools protocol client: one page, commands by id, results returned by value.</summary>
    sealed class DevTools : IAsyncDisposable
    {
        readonly ClientWebSocket _ws = new();
        readonly Dictionary<int, TaskCompletionSource<JsonObject>> _waiting = [];
        readonly CancellationTokenSource _stop = new();
        Task? _reader;
        int _id;

        public static async Task<DevTools> ConnectAsync(string profile, CancellationToken cancel)
        {
            string portFile = Path.Combine(profile, "DevToolsActivePort");
            var wait = Stopwatch.StartNew();
            int port = 0;
            while (port == 0)
            {
                cancel.ThrowIfCancellationRequested();
                try { if (File.Exists(portFile) && int.TryParse(File.ReadLines(portFile).FirstOrDefault(), out var p)) port = p; } catch (IOException) { }
                if (port == 0) { if (wait.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException("Microsoft Edge wouldn't let Studio control it. A company computer may not allow it (the Edge setting RemoteDebuggingAllowed)."); await Task.Delay(100, cancel); }
            }
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            string? url = null;
            while (url is null)
            {
                try
                {
                    var list = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{port}/json/list", cancel))!.AsArray();
                    url = list.Select(x => x!.AsObject()).FirstOrDefault(x => (string?)x["type"] == "page")?["webSocketDebuggerUrl"]?.GetValue<string>();
                }
                catch (HttpRequestException) { }
                if (url is null) { if (wait.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException("Microsoft Edge opened no page."); await Task.Delay(150, cancel); }
            }
            var d = new DevTools();
            d._ws.Options.KeepAliveInterval = TimeSpan.Zero;
            await d._ws.ConnectAsync(new Uri(url), cancel);
            d._reader = Task.Run(d.ReadLoop, CancellationToken.None);   // it ends with the socket, not the token
            return d;
        }

        async Task ReadLoop()
        {
            var buf = new byte[1 << 20]; var msg = new MemoryStream();
            try
            {
                while (_ws.State == WebSocketState.Open)
                {
                    var r = await _ws.ReceiveAsync(buf, _stop.Token);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    msg.Write(buf, 0, r.Count);
                    if (!r.EndOfMessage) continue;
                    var node = JsonNode.Parse(msg.GetBuffer().AsSpan(0, (int)msg.Length))!.AsObject();
                    msg.SetLength(0);
                    if (node["id"] is { } idNode)
                    {
                        TaskCompletionSource<JsonObject>? tcs;
                        lock (_waiting) { _waiting.Remove(idNode.GetValue<int>(), out tcs); }
                        tcs?.TrySetResult(node);
                    }
                }
            }
            catch (Exception ex)
            {
                lock (_waiting) { foreach (var t in _waiting.Values) t.TrySetException(ex); _waiting.Clear(); }
                return;
            }
            lock (_waiting) { foreach (var t in _waiting.Values) t.TrySetException(new IOException("Microsoft Edge closed.")); _waiting.Clear(); }
        }

        public async Task<JsonObject> SendAsync(string method, JsonObject? args, CancellationToken cancel)
        {
            var tcs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
            int id;
            lock (_waiting) { id = ++_id; _waiting[id] = tcs; }
            var body = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = args ?? new JsonObject() };
            await _ws.SendAsync(Encoding.UTF8.GetBytes(body.ToJsonString()), WebSocketMessageType.Text, true, cancel);
            using (cancel.Register(() => tcs.TrySetCanceled(cancel)))
            {
                var res = await tcs.Task;
                if (res["error"] is { } err) throw new InvalidOperationException($"{method}: {err["message"]}");
                return res["result"]!.AsObject();
            }
        }

        /// <summary>Runs an expression in the page (awaiting a promise) and returns its JSON value.</summary>
        public async Task<JsonNode?> EvaluateAsync(string expression, CancellationToken cancel)
        {
            var r = await SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = expression, ["awaitPromise"] = true, ["returnByValue"] = true }, cancel);
            if (r["exceptionDetails"] is { } ex)
                throw new InvalidOperationException("The page in the hidden browser failed: " + (ex["exception"]?["description"]?.GetValue<string>() ?? ex["text"]?.GetValue<string>()));
            return r["result"]?["value"]?.DeepClone();
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            try { if (_ws.State == WebSocketState.Open) await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); } catch { }
            if (_reader is not null) try { await _reader; } catch { }
            _ws.Dispose();
        }
    }
}

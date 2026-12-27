using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pga2K25.View3D;

/// <summary>Where an MP4 export has got to: frames encoded of the total.</summary>
public readonly record struct VideoProgress(int Frames, int Total, string Stage);

/// <summary>What an MP4 export made.</summary>
public sealed record VideoResult(string Path, int Width, int Height, int Fps, int Frames, bool HasSound, long Bytes, TimeSpan Took);

/// <summary>
/// Turns a playthrough page (the drone's, one hole per run, 6.0, or the overhead one) into an MP4. A hidden Microsoft Edge (already on every
/// Windows 10 and 11 computer) opens the page at 1920 × 1080; the page draws every frame at its own moment of the clip
/// and encodes it with the browser's H.264 and AAC encoders (see playthrough.js, exporter); this side collects the
/// encoded pieces a batch at a time and writes them straight into the file with <see cref="Mp4Writer"/>. The browser
/// is closed and its scratch profile deleted when the hole is done, cancelled or fails, so nothing stays in memory.
/// The file is written beside the target and moved into place only when complete.
/// </summary>
public static class PlaythroughVideo
{
    /// <param name="width">The video's width in pixels.</param>
    /// <param name="clip">The page's script object that holds the clip and its exporter (the overhead playthrough's page has its own).</param>
    /// <param name="scale">Video pixels per page pixel: 2 lays a 1080 × 1920 video out as a 540 × 960 phone page, drawn at twice the size.</param>
    /// <param name="query">More of the page's address, such as "way=1".</param>
    public static async Task<VideoResult> ExportAsync(string pagePath, string mp4Path, int width = 1920, int height = 1080, int fps = 30,
        IProgress<VideoProgress>? progress = null, CancellationToken cancel = default, string clip = "dronePlaythrough", double scale = 1, string query = "")
    {
        int pageWidth = (int)Math.Round(width / scale), pageHeight = (int)Math.Round(height / scale);
        var clock = Stopwatch.StartNew();
        string edgeExe = FindEdge() ?? throw new InvalidOperationException("Microsoft Edge wasn't found on this computer; the MP4 is made with it.");
        string profile = Path.Combine(Path.GetTempPath(), "CourseDesignerStudio", "Video export", $"edge-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(profile);
        string partial = mp4Path + ".partial";
        Process? edge = null;
        DevTools? cdp = null;
        try
        {
            progress?.Report(new(0, 0, "Starting the video browser…"));
            edge = Process.Start(new ProcessStartInfo(edgeExe)
            {
                UseShellExecute = false, CreateNoWindow = true,
                ArgumentList =
                {
                    "--headless=new", "--remote-debugging-port=0", $"--user-data-dir={profile}", $"--window-size={pageWidth},{pageHeight}",
                    "--hide-scrollbars", "--no-first-run", "--no-default-browser-check", "--disable-sync", "--disable-extensions",
                    "--mute-audio", "--autoplay-policy=no-user-gesture-required", "--ignore-gpu-blocklist", "about:blank",
                },
            }) ?? throw new InvalidOperationException("Microsoft Edge didn't start.");
            cdp = await DevTools.ConnectAsync(profile, cancel);
            await cdp.SendAsync("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = pageWidth, ["height"] = pageHeight, ["deviceScaleFactor"] = scale, ["mobile"] = false }, cancel);
            await cdp.SendAsync("Page.navigate", new JsonObject { ["url"] = new Uri(Path.GetFullPath(pagePath)).AbsoluteUri + "?t=0" + (query.Length > 0 ? "&" + query : "") }, cancel);
            progress?.Report(new(0, 0, "Loading the hole…"));
            var ready = Stopwatch.StartNew();
            while (!(await cdp.EvaluateAsync($"document.body && document.body.dataset.ready === '1' && !!window.{clip}", cancel))?.GetValue<bool>() ?? true)
            {
                if (ready.Elapsed > TimeSpan.FromMinutes(2)) throw new TimeoutException("The hole's page didn't finish loading in the video browser.");
                await Task.Delay(250, cancel);
            }
            progress?.Report(new(0, 0, "Mixing the sound…"));
            var start = (await cdp.EvaluateAsync($"{clip}.exporter.start({{ fps: {fps} }})", cancel))!.AsObject();
            int w = (int)start["width"]!, h = (int)start["height"]!, total = (int)start["frames"]!;
            bool sound = (bool)start["audio"]!;

            Mp4Writer? mp4 = null;
            await using (var file = new FileStream(partial, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20))
            {
                var pendingAudio = new List<byte[]>(); byte[]? audioConfig = null;
                long lastTs = -1;
                while (true)
                {
                    cancel.ThrowIfCancellationRequested();
                    var step = (await cdp.EvaluateAsync($"{clip}.exporter.step(30)", cancel))!.AsObject();
                    if (step["audioConfig"]?.GetValue<string>() is { } ac) audioConfig = Convert.FromBase64String(ac);
                    foreach (var a in step["audio"]!.AsArray()) pendingAudio.Add(Convert.FromBase64String(a!.GetValue<string>()));
                    var video = step["video"]!.AsArray();
                    if (mp4 is null && video.Count > 0)
                    {
                        var cfg = step["videoConfig"]?.GetValue<string>() ?? throw new InvalidOperationException("The video encoder gave no H.264 configuration.");
                        mp4 = new Mp4Writer(file, w, h, fps, Convert.FromBase64String(cfg));
                    }
                    foreach (var v in video)
                    {
                        var piece = v!.AsArray();
                        long ts = piece[1]!.GetValue<long>();
                        if (ts <= lastTs) throw new InvalidOperationException("The video encoder returned frames out of order.");
                        lastTs = ts;
                        mp4!.AddVideo(Convert.FromBase64String(piece[2]!.GetValue<string>()), piece[0]!.GetValue<bool>());
                    }
                    // Sound is interleaved with the picture, about one video frame's worth at a time.
                    if (mp4 is not null && pendingAudio.Count > 0)
                    {
                        int due = Math.Min(pendingAudio.Count, (int)Math.Ceiling(mp4.VideoFrames / (double)fps * 48000 / 1024) - mp4.AudioFrames);
                        if (step["done"]!.GetValue<bool>()) due = pendingAudio.Count;
                        for (int i = 0; i < due; i++) mp4.AddAudio(pendingAudio[i]);
                        pendingAudio.RemoveRange(0, Math.Max(0, due));
                    }
                    int at = (int)step["at"]!;
                    progress?.Report(new(at, total, $"Frame {at:N0} of {total:N0}"));
                    if (step["done"]!.GetValue<bool>()) break;
                }
                if (mp4 is null) throw new InvalidOperationException("No video was encoded.");
                if (audioConfig is not null) mp4.SetAudioConfig(audioConfig);
                mp4.Finish();
            }
            try { await cdp.EvaluateAsync($"{clip}.exporter.close()", CancellationToken.None); } catch { }
            File.Move(partial, mp4Path, overwrite: true);
            return new VideoResult(mp4Path, w, h, fps, mp4.VideoFrames, sound && mp4.AudioFrames > 0, new FileInfo(mp4Path).Length, clock.Elapsed);
        }
        finally
        {
            // The program started is only Edge's launcher, which hands over to the browser and exits, so the browser is
            // asked to close itself (all its processes go with it); killing the launcher's tree is the fallback.
            if (cdp is not null)
            {
                try { using var quick = new CancellationTokenSource(TimeSpan.FromSeconds(3)); await cdp.SendAsync("Browser.close", null, quick.Token); } catch { }
                await cdp.DisposeAsync();
            }
            try { if (edge is { HasExited: false }) edge.Kill(entireProcessTree: true); } catch { }
            try { edge?.WaitForExit(5000); } catch { }
            edge?.Dispose();
            try { if (File.Exists(partial)) File.Delete(partial); } catch { }
            for (int i = 0; i < 10 && Directory.Exists(profile); i++)
            {
                try { Directory.Delete(profile, recursive: true); } catch { await Task.Delay(300, CancellationToken.None); }
            }
        }
    }

    /// <summary>Microsoft Edge's program, from the usual places or the App Paths registration.</summary>
    public static string? FindEdge()
    {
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
                if (port == 0) { if (wait.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException("Microsoft Edge didn't open its control port."); await Task.Delay(100, cancel); }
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
                throw new InvalidOperationException("The video page failed: " + (ex["exception"]?["description"]?.GetValue<string>() ?? ex["text"]?.GetValue<string>()));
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

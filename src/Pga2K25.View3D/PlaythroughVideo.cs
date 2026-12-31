using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Pga2K25.View3D;

/// <summary>Where an MP4 export has got to: frames encoded of the total.</summary>
public readonly record struct VideoProgress(int Frames, int Total, string Stage);

/// <summary>What an MP4 export made.</summary>
public sealed record VideoResult(string Path, int Width, int Height, int Fps, int Frames, bool HasSound, long Bytes, TimeSpan Took);

/// <summary>
/// Turns a playthrough page (the drone's, one hole per run, 6.0, or the overhead one) into an MP4. A browser out of sight (see <see cref="PageBrowser"/>)
/// opens the page at 1920 × 1080; the page draws every frame at its own moment of the clip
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
        string partial = mp4Path + ".partial";
        IPageBrowser? browser = null;
        try
        {
            progress?.Report(new(0, 0, "Starting the video browser…"));
            browser = await PageBrowser.Opener(new(pageWidth, pageHeight, scale, "Video export", "the MP4 is made with it"), cancel);
            await browser.NavigateAsync(new Uri(Path.GetFullPath(pagePath)).AbsoluteUri + "?t=0" + (query.Length > 0 ? "&" + query : ""), cancel);
            progress?.Report(new(0, 0, "Loading the hole…"));
            var ready = Stopwatch.StartNew();
            while (!(await browser.EvaluateAsync($"document.body && document.body.dataset.ready === '1' && !!window.{clip}", cancel))?.GetValue<bool>() ?? true)
            {
                if (ready.Elapsed > TimeSpan.FromMinutes(2)) throw new TimeoutException("The hole's page didn't finish loading in the video browser.");
                await Task.Delay(250, cancel);
            }
            progress?.Report(new(0, 0, "Mixing the sound…"));
            var start = (await browser.EvaluateAsync($"{clip}.exporter.start({{ fps: {fps}, width: {width}, height: {height} }})", cancel))!.AsObject();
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
                    var step = (await browser.EvaluateAsync($"{clip}.exporter.step(30)", cancel))!.AsObject();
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
            try { await browser.EvaluateAsync($"{clip}.exporter.close()", CancellationToken.None); } catch { }
            File.Move(partial, mp4Path, overwrite: true);
            return new VideoResult(mp4Path, w, h, fps, mp4.VideoFrames, sound && mp4.AudioFrames > 0, new FileInfo(mp4Path).Length, clock.Elapsed);
        }
        finally
        {
            if (browser is not null) await browser.DisposeAsync();
            try { if (File.Exists(partial)) File.Delete(partial); } catch { }
        }
    }

    /// <summary>Microsoft Edge's program, from the usual places or the App Paths registration.</summary>
    public static string? FindEdge() => HiddenBrowser.Find();
}

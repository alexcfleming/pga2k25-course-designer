using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Pga2K25.Studio.Views;
using Pga2K25.View3D;
using SkiaSharp;

// Runs a command of the command line tool with Studio's built-in browser instead of a hidden Microsoft Edge, in a real
// window, so GitHub's Windows computers can make the strategy pictures and the MP4s the way Studio does.
//   BrowserCheck <the command line tool's own arguments>
//   BrowserCheck --page                 opens a small page and asks it for a few things
//   BrowserCheck --video <page.html> <out.mp4> <width> <height>   makes a drone playthrough's MP4 at that size
//   BrowserCheck --plays <file.mp4>...   opens finished videos and goes to their middle
//   BrowserCheck --alike <folder> <folder>   passes when two picture sets show the same thing
//   BrowserCheck --edge-is-blocked      passes only when a hidden Edge can't be controlled, as on some company computers
static class BrowserCheck
{
    static int _exit = 1;

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--edge-is-blocked"]) return EdgeIsBlocked().GetAwaiter().GetResult();
        if (args is ["--alike", var one, var other]) return Alike(one, other);
        // No falling back to Edge here: the built-in browser has to do it.
        PageBrowser.Opener = StudioBrowser.OpenBuiltInAsync;
        AppBuilder.Configure<CheckApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
        return _exit;
    }

    static async Task<int> EdgeIsBlocked()
    {
        try { await using var edge = await PageBrowser.Hidden(new(400, 300, 1, "Check", "this is a check"), CancellationToken.None); }
        catch (TimeoutException ex) { Console.WriteLine("Edge is blocked, as wanted: " + ex.Message); return 0; }
        Console.Error.WriteLine("Edge could be controlled, so this computer doesn't check the block."); return 1;
    }

    static int Alike(string one, string other)
    {
        var names = Directory.GetFiles(one, "*.jpg").Select(Path.GetFileName).Order().ToList();
        if (names.Count < 2 || !names.SequenceEqual(Directory.GetFiles(other, "*.jpg").Select(Path.GetFileName).Order())) { Console.Error.WriteLine("The sets hold different pictures."); return 1; }
        bool alike = true;
        foreach (var name in names)
        {
            using var a = SKBitmap.Decode(Path.Combine(one, name!)); using var b = SKBitmap.Decode(Path.Combine(other, name!));
            if (a.Width != b.Width || a.Height != b.Height) { Console.WriteLine($"{name}: {a.Width} x {a.Height} and {b.Width} x {b.Height}"); alike = false; continue; }
            double sum = 0; int n = 0; var colours = new HashSet<SKColor>();
            for (int y = 0; y < a.Height; y += 5)
                for (int x = 0; x < a.Width; x += 5)
                {
                    var p = a.GetPixel(x, y); var q = b.GetPixel(x, y); colours.Add(q);
                    sum += (Math.Abs(p.Red - q.Red) + Math.Abs(p.Green - q.Green) + Math.Abs(p.Blue - q.Blue)) / 3.0; n++;
                }
            Console.WriteLine($"{name}: {b.Width} x {b.Height}, {colours.Count} colours, {sum / n:0.00} of 255 apart on average");
            alike &= sum / n < 3 && colours.Count > 1000;
        }
        return alike ? 0 : 1;
    }

    static async Task<int> Plays(string[] videos)
    {
        string page = Path.Combine(Path.GetTempPath(), $"video {Guid.NewGuid():N}.html"); await File.WriteAllTextAsync(page, "<!doctype html><video id=v muted></video>");
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2)); bool all = videos.Length > 0;
            await using var browser = await PageBrowser.Opener(new(1280, 720, 1, "Check", "this is a check"), limit.Token);
            await browser.NavigateAsync(new Uri(page).AbsoluteUri, limit.Token);
            foreach (var video in videos)
            {
                var said = await browser.EvaluateAsync($"(async () => {{ const v = document.getElementById('v'), when = n => new Promise((ok, no) => {{ v.addEventListener(n, ok, {{ once: true }}); v.addEventListener('error', () => no(v.error.message), {{ once: true }}); }}); let w = when('loadeddata'); v.src = {JsonSerializer.Serialize(new Uri(Path.GetFullPath(video)).AbsoluteUri)}; await w; w = when('seeked'); v.currentTime = v.duration / 2; await w; return {{ width: v.videoWidth, height: v.videoHeight, seconds: v.duration, at: v.currentTime, sound: !!v.webkitAudioDecodedByteCount || (await (async () => {{ await v.play(); await new Promise(r => setTimeout(r, 1500)); return v.webkitAudioDecodedByteCount > 0; }})()) }}; }})()", limit.Token);
                Console.WriteLine($"{Path.GetFileName(video)}: {said!.ToJsonString()}");
                all &= (double)said["at"]! > 1 && (bool)said["sound"]!;
            }
            return all ? 0 : 1;
        }
        finally { File.Delete(page); }
    }

    static async Task<int> Video(string page, string mp4, int width, int height)
    {
        var v = await PlaythroughVideo.ExportAsync(page, mp4, width, height);
        Console.WriteLine($"Wrote {v.Path}: {v.Width} x {v.Height}, {v.Frames} frames, {(v.HasSound ? "with sound" : "no sound")}, in {v.Took.TotalSeconds:0} s");
        return v.Width == width && v.Height == height ? 0 : 1;
    }

    static async Task<int> SmallPage()
    {
        string path = Path.Combine(Path.GetTempPath(), $"small page {Guid.NewGuid():N}.html");
        await File.WriteAllTextAsync(path, "<!doctype html><title>Small page</title><canvas id=c></canvas><script>window.ready = true</script>");
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            await using var browser = await PageBrowser.Opener(new(1280, 720, 1.5, "Check", "this is a check"), limit.Token);
            await browser.NavigateAsync(new Uri(path).AbsoluteUri + "?t=0", limit.Token);
            var said = await browser.EvaluateAsync("(async () => { await new Promise(r => setTimeout(r, 300)); return { ready: window.ready, title: document.title, query: location.search, width: innerWidth, height: innerHeight, scale: devicePixelRatio, long: 'x'.repeat(3e6).length, agent: navigator.userAgent, video: (await VideoEncoder.isConfigSupported({ codec: 'avc1.640028', width: 1920, height: 1080 })).supported, webgl: !!document.getElementById('c').getContext('webgl2') }; })()", limit.Token);
            Console.WriteLine(said);
            return (bool)said!["ready"]! && Math.Abs((int)said["width"]! - 1280) <= 1 && Math.Abs((int)said["height"]! - 720) <= 1 ? 0 : 1;
        }
        finally { File.Delete(path); }
    }

    sealed class CheckApp : Application
    {
        public override void OnFrameworkInitializationCompleted()
        {
            var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
            desktop.MainWindow = new Window { Width = 300, Height = 200, Title = "Browser check" };
            desktop.MainWindow.Opened += (_, _) => Task.Run(() =>
            {
                try { _exit = desktop.Args is ["--page"] ? SmallPage().GetAwaiter().GetResult()
                    : desktop.Args is ["--plays", .. var videos] ? Plays(videos).GetAwaiter().GetResult()
                    : desktop.Args is ["--video", var page, var mp4, var w, var h] ? Video(page, mp4, int.Parse(w), int.Parse(h)).GetAwaiter().GetResult() : Assembly.Load("Pga2K25.Cli").EntryPoint!.Invoke(null, [desktop.Args]) is int code ? code : 0; }
                catch (Exception ex) { Console.Error.WriteLine(ex); }
                Avalonia.Threading.Dispatcher.UIThread.Post(() => desktop.Shutdown());
            });
            base.OnFrameworkInitializationCompleted();
        }
    }
}

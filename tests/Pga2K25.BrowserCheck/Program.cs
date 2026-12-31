using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Pga2K25.Studio.Views;
using Pga2K25.View3D;

// Runs a command of the command line tool with Studio's built-in browser instead of a hidden Microsoft Edge, in a real
// window, so GitHub's Windows computers can make the strategy pictures and the MP4s the way Studio does.
//   BrowserCheck <the command line tool's own arguments>
//   BrowserCheck --page                 opens a small page and asks it for a few things
//   BrowserCheck --video <page.html> <out.mp4> <width> <height>   makes a drone playthrough's MP4 at that size
//   BrowserCheck --edge-is-blocked      passes only when a hidden Edge can't be controlled, as on some company computers
static class BrowserCheck
{
    static int _exit = 1;

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--edge-is-blocked"]) return EdgeIsBlocked().GetAwaiter().GetResult();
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
                    : desktop.Args is ["--video", var page, var mp4, var w, var h] ? Video(page, mp4, int.Parse(w), int.Parse(h)).GetAwaiter().GetResult() : Assembly.Load("Pga2K25.Cli").EntryPoint!.Invoke(null, [desktop.Args]) is int code ? code : 0; }
                catch (Exception ex) { Console.Error.WriteLine(ex); }
                Avalonia.Threading.Dispatcher.UIThread.Post(() => desktop.Shutdown());
            });
            base.OnFrameworkInitializationCompleted();
        }
    }
}

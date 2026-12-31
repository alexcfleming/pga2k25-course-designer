using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Pga2K25.Studio.Views;
using Pga2K25.View3D;

// Runs a command of the command line tool with Studio's built-in browser instead of a hidden Microsoft Edge, in a real
// window, so GitHub's Windows computers can make the strategy pictures and the MP4s the way Studio does.
//   BrowserCheck <the command line tool's own arguments>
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

    sealed class CheckApp : Application
    {
        public override void OnFrameworkInitializationCompleted()
        {
            var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
            desktop.MainWindow = new Window { Width = 300, Height = 200, Title = "Browser check" };
            desktop.MainWindow.Opened += (_, _) => Task.Run(() =>
            {
                try { _exit = Assembly.Load("Pga2K25.Cli").EntryPoint!.Invoke(null, [desktop.Args]) is int code ? code : 0; }
                catch (Exception ex) { Console.Error.WriteLine(ex); }
                Avalonia.Threading.Dispatcher.UIThread.Post(() => desktop.Shutdown());
            });
            base.OnFrameworkInitializationCompleted();
        }
    }
}

using System.Diagnostics;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using Pga2K25.View3D;

namespace Pga2K25.Studio.Views;

/// <summary>
/// Studio's built-in browser (the one that shows the 3D view), out of sight, for the strategy pictures and the MP4s. It
/// needs no other program and is not remote controlled, so it works on company computers where Microsoft Edge may not be.
/// It sits in a small window beyond the edge of the screens, larger than the window, so the page has the size it asked for.
/// </summary>
public sealed class StudioBrowser : IPageBrowser
{
    readonly Window _window; readonly NativeWebView _web; readonly ScriptCalls _calls; readonly Window? _main;

    /// <summary>Studio's opener: the built-in browser, or a hidden Microsoft Edge where that can't start.</summary>
    public static async Task<IPageBrowser> OpenAsync(PageBrowserRequest request, CancellationToken cancel)
    {
        try { return await OpenBuiltInAsync(request, cancel); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Program.LogCrash(ex);
            try { return await PageBrowser.Hidden(request, cancel); }
            catch (Exception edge) when (edge is not OperationCanceledException)
            {
                throw new InvalidOperationException($"Studio's built-in browser couldn't be used ({ex.Message.TrimEnd('.')}), and neither could Microsoft Edge: {edge.Message}", edge);
            }
        }
    }

    public static async Task<IPageBrowser> OpenBuiltInAsync(PageBrowserRequest request, CancellationToken cancel)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var browser = await Dispatcher.UIThread.InvokeAsync(() => new StudioBrowser(request, started));
        try
        {
            try { await started.Task.WaitAsync(TimeSpan.FromSeconds(30), cancel); }
            catch (TimeoutException) { throw new TimeoutException("Microsoft Edge WebView2 did not start"); }
            await browser.LoadedAsync("document.readyState", TimeSpan.FromSeconds(30), cancel);   // the empty page it starts with
            await browser.FitAsync(request, cancel);
            return browser;
        }
        catch { await browser.DisposeAsync(); throw; }
    }

    StudioBrowser(PageBrowserRequest request, TaskCompletionSource started)
    {
        _web = new NativeWebView { Width = request.Width, Height = request.Height };
        _web.EnvironmentRequested += (_, e) => { if (e is WindowsWebView2EnvironmentRequestedEventArgs windows) WebViewProfile.ApplyOutOfSight(windows); };
        _web.AdapterCreated += (_, _) => started.TrySetResult();
        _calls = new ScriptCalls(RunAsync);
        _window = new Window
        {
            Title = "Course Designer Studio pictures", ShowInTaskbar = false, ShowActivated = false, CanResize = false, Focusable = false,
            WindowDecorations = WindowDecorations.None, WindowStartupLocation = WindowStartupLocation.Manual, Width = 160, Height = 160,
            Content = new Canvas { ClipToBounds = true, Children = { _web } },
        };
        var screens = _window.Screens.All;
        _window.Position = screens.Count == 0 ? new PixelPoint(20000, 0) : new PixelPoint(screens.Max(s => s.Bounds.Right) + 200, screens.Min(s => s.Bounds.Y));
        // It must not keep Studio running after its main window closes.
        _main = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (_main is not null) _main.Closed += MainClosed;
        try { _window.Show(); }
        catch { if (_main is not null) _main.Closed -= MainClosed; _window.Close(); throw; }
    }

    void MainClosed(object? sender, EventArgs e) => _window.Close();

    async Task<string?> RunAsync(string script) => await Dispatcher.UIThread.InvokeAsync(() => _web.InvokeScript(script));

    public async Task NavigateAsync(string url, CancellationToken cancel)
    {
        // A mark left on the page being left tells it from the one that is wanted.
        try { await RunAsync("window.__studioLeaving = 'yes'").WaitAsync(cancel); } catch (Exception ex) when (ex is not OperationCanceledException) { }
        await Dispatcher.UIThread.InvokeAsync(() => _web.Source = new Uri(url));
        await LoadedAsync("window.__studioLeaving ? 'leaving' : document.readyState", TimeSpan.FromMinutes(2), cancel);
    }

    async Task LoadedAsync(string state, TimeSpan limit, CancellationToken cancel)
    {
        var wait = Stopwatch.StartNew(); string last = "no answer";
        while (true)
        {
            try
            {
                last = ScriptCalls.Text(await RunAsync(state).WaitAsync(limit, cancel));
                if (last == "complete") return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { last = ex.Message; }   // between two pages
            if (wait.Elapsed > limit) throw new TimeoutException($"Studio's built-in browser didn't open its page ({last})");
            await Task.Delay(100, cancel);
        }
    }

    public Task<JsonNode?> EvaluateAsync(string expression, CancellationToken cancel) => _calls.EvaluateAsync(expression, cancel);

    /// <summary>Makes the page the size asked for in its own pixels, whatever the screen's scaling does to the control.</summary>
    async Task FitAsync(PageBrowserRequest request, CancellationToken cancel)
    {
        int w = 0, h = 0;
        for (int i = 0; i < 30; i++)
        {
            var size = (await EvaluateAsync("[innerWidth, innerHeight]", cancel))!.AsArray(); w = (int)size[0]!.GetValue<double>(); h = (int)size[1]!.GetValue<double>();
            if (Math.Abs(w - request.Width) <= 1 && Math.Abs(h - request.Height) <= 1) return;
            // The first looks may come before the page has its size; after that the scaling is what is wrong.
            if (i % 10 == 9 && w > 0 && h > 0)
                await Dispatcher.UIThread.InvokeAsync(() => { _web.Width *= request.Width / (double)w; _web.Height *= request.Height / (double)h; });
            await Task.Delay(100, cancel);
        }
        throw new InvalidOperationException($"its page is {w} × {h}, not {request.Width} × {request.Height}");
    }

    public async ValueTask DisposeAsync() => await Dispatcher.UIThread.InvokeAsync(() =>
    {
        if (_main is not null) _main.Closed -= MainClosed;
        try { _window.Close(); } catch (Exception ex) { Program.LogCrash(ex); }
    });
}

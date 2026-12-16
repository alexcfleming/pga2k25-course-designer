using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

public partial class HoleSimView : UserControl
{
    // The .NET 8 SDK's Roslyn is too old for Avalonia 12's XAML source generator, so load by hand (as the other views do).
    public HoleSimView()
    {
        AvaloniaXamlLoader.Load(this);
        // The bar's chips: picking a choice closes the chip's list.
        foreach (var chip in this.GetLogicalDescendants().OfType<Button>())
            if (chip.Flyout is Flyout { Content: Control list } fly)
                list.AddHandler(Button.ClickEvent, (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(fly.Hide), RoutingStrategies.Bubble);   // after the pick runs
        // The approach heat map: hover reads out a spot, a click picks it (4.7). Positions go to the view model in image pixels.
        if (this.FindControl<Image>("HeatPicture") is { } heat)
        {
            heat.PointerMoved += (_, e) => { if (ToPixels(heat, e.GetPosition(heat)) is { } px) Vm?.HoverHeat(px.X, px.Y); };
            heat.PointerExited += (_, _) => Vm?.LeaveHeat();
            heat.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(heat).Properties.IsLeftButtonPressed || ToPixels(heat, e.GetPosition(heat)) is not { } px) return;
                Vm?.PickHeat(px.X, px.Y);
                e.Handled = true;
            };
        }
        _droneHost = this.FindControl<Panel>("DroneHost")!;
        DataContextChanged += (_, _) => Hook();
        DetachedFromVisualTree += (_, _) => { if (_web is not null) _web.IsVisible = false; };
        AttachedToVisualTree += (_, _) => UpdateDrone();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Vm is { IsApproachMap: true, HasPick: true } vm) { vm.ClearPickCommand.Execute(null); e.Handled = true; }
        };
    }

    HoleSimViewModel? Vm => DataContext as HoleSimViewModel;

    // ───────── the drone playthrough's web view ─────────
    readonly Panel _droneHost;
    HoleSimViewModel? _hooked;
    NativeWebView? _web;
    Uri? _webPage;
    bool _webStarted;

    void Hook()
    {
        if (_hooked is not null) { _hooked.PropertyChanged -= OnVmChanged; _hooked.DroneReplayRequested -= Replay; }
        _hooked = Vm;
        if (_hooked is not null) { _hooked.PropertyChanged += OnVmChanged; _hooked.DroneReplayRequested += Replay; }
        UpdateDrone();
    }

    void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HoleSimViewModel.DronePage) or nameof(HoleSimViewModel.IsDrone)) UpdateDrone();
    }

    /// <summary>
    /// Shows the playthrough page in a web view in the tab, made the first time it's wanted (a session that never
    /// opens the tab never starts one), and only while the tab is open and has a page: it is a native window, so it
    /// hides with the tab. A new page loads and plays at once.
    /// </summary>
    void UpdateDrone()
    {
        bool show = Vm is { IsDrone: true, DronePage: not null };
        if (show && _web is null)
        {
            try
            {
                _web = new NativeWebView();
                _web.EnvironmentRequested += (_, e) =>
                {
                    // The same browser profile as the terrain map's 3D view.
                    if (e is WindowsWebView2EnvironmentRequestedEventArgs windows)
                        windows.UserDataFolder = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CourseDesignerStudio", "WebView2");
                };
                _web.AdapterCreated += (_, _) => _webStarted = true;
                _droneHost.Children.Add(_web);
                Avalonia.Threading.DispatcherTimer.RunOnce(() =>
                {
                    if (_webStarted || _web is null) return;
                    _droneHost.Children.Remove(_web);
                    _web = null; _webPage = null;
                    if (Vm is { } vm) vm.DroneStatus = "The clip can't be shown here (its built-in browser, Microsoft Edge WebView2, did not start). Use Open in browser.";
                }, TimeSpan.FromSeconds(12));
            }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                _web = null;
                if (Vm is { } vm) vm.DroneStatus = $"The clip can't be shown here ({ex.Message}). Use Open in browser.";
                return;
            }
        }
        if (_web is null) return;
        _web.IsVisible = show;
        if (show && Vm!.DronePage is { } page)
        {
            var uri = new UriBuilder(new Uri(page)) { Query = "host=studio" }.Uri;
            if (uri != _webPage) _web.Source = _webPage = uri;
        }
    }

    async void Replay()
    {
        if (_web is not { IsVisible: true } web) return;
        try { await web.InvokeScript("window.dronePlaythrough && dronePlaythrough.restart()"); }
        catch (Exception ex) { Program.LogCrash(ex); }
    }

    /// <summary>A point on the image control, in the bitmap's own pixels (the image is drawn Uniform, so one scale).</summary>
    static Point? ToPixels(Image image, Point p)
    {
        if (image.Source is not Avalonia.Media.Imaging.Bitmap bmp || image.Bounds.Width <= 0) return null;
        double k = bmp.PixelSize.Width / image.Bounds.Width;
        return new Point(p.X * k, p.Y * k);
    }
}
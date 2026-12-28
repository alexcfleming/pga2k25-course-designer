using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Pga2K25.Studio.ViewModels;
using Pga2K25.TerrainMap;

namespace Pga2K25.Studio.Views;

/// <summary>
/// Ties the terrain map to the workspace: the map image, sketch layers, note pins and routing-test arrows; hover,
/// clicks, pin and arrow drags; the hole-sheet view and zoom / turn controls; and the 3D view over it.
/// </summary>
public partial class TerrainView : UserControl
{
    readonly MapSurface _map;
    readonly TextBlock _zoomText;
    readonly Panel _northArrow;
    readonly Panel _view3DHost;
    NativeWebView? _web;
    Uri? _webPage;
    bool _webStarted;
    WorkspaceViewModel? _vm;

    public TerrainView()
    {
        AvaloniaXamlLoader.Load(this);
        _map = this.FindControl<MapSurface>("MapView")!;
        _zoomText = this.FindControl<TextBlock>("ZoomText")!;
        _northArrow = this.FindControl<Panel>("NorthArrow")!;
        _northArrow.RenderTransform = new RotateTransform();
        _view3DHost = this.FindControl<Panel>("View3DHost")!;
        _map.MapPointerMoved += p => _vm?.Hover(p);
        _map.MapClicked += p => _vm?.MapClicked(p, _map.Zoom);
        _map.PinClicked += id => _vm?.PinClicked(id);
        _map.PinMoved += (id, p) => _vm?.PinMoved(id, p);
        _map.ArrowPlaced += (p, d) => _vm?.ArrowPlaced(p, d);
        _map.ArrowClicked += id => _vm?.ArrowClicked(id);
        _map.ArrowMoved += (id, p) => _vm?.ArrowMoved(id, p);
        _map.ArrowAimed += (id, leg, d) => _vm?.ArrowAimed(id, leg, d);
        _map.ViewChanged += UpdateViewReadout;
        UpdateViewReadout();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.CentreOn -= CentreOn;
            _vm.ZoomTo -= ZoomTo;
            _vm.LayersChanged -= PullLayers;
            _vm.ShowFrameRequested -= ShowFrame;
            _vm.FitRequested -= Fit;
            _vm.NoteEditorFocusRequested -= FocusNoteEditor;
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.View3DHoleRequested -= ShowHoleIn3D;
            _vm.View3DShotsRequested -= ShowShotsIn3D;
        }
        _vm = DataContext as WorkspaceViewModel;
        UpdateView3D();
        if (_vm is null) return;
        _vm.View3DHoleRequested += ShowHoleIn3D;
        _vm.View3DShotsRequested += ShowShotsIn3D;
        _vm.CentreOn += CentreOn;
        _vm.ZoomTo += ZoomTo;
        _vm.LayersChanged += PullLayers;
        _vm.ShowFrameRequested += ShowFrame;
        _vm.FitRequested += Fit;
        _vm.NoteEditorFocusRequested += FocusNoteEditor;
        _vm.PropertyChanged += OnVmPropertyChanged;
        _map.Source = _vm.MapImage;
        _map.Overlay = _vm.MapLines;
        _map.Placing = _vm.PlacingOnMap;
        PullLayers();
    }

    void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null) return;
        if (e.PropertyName == nameof(WorkspaceViewModel.MapImage)) _map.Source = _vm.MapImage;
        else if (e.PropertyName == nameof(WorkspaceViewModel.MapLines)) _map.Overlay = _vm.MapLines;
        else if (e.PropertyName == nameof(WorkspaceViewModel.PlacingOnMap)) _map.Placing = _vm.PlacingOnMap;
        else if (e.PropertyName is nameof(WorkspaceViewModel.View3D) or nameof(WorkspaceViewModel.View3DPage)) UpdateView3D();
    }

    void PullLayers()
    {
        if (_vm is null) return;
        _map.Sketches = _vm.CurrentSketchLayers();
        _map.Shapes = _vm.CurrentShapeLayers();
        _map.Lines = _vm.CurrentLineLayers();
        _map.Pins = _vm.CurrentPins();
        _map.SelectedPin = _vm.SelectedPinId;
        _map.Arrows = _vm.CurrentArrows();
        _map.Walks = _vm.CurrentWalks();
        _map.SelectedArrow = _vm.SelectedArrowId;
        _map.ShowRanges = _vm.ShowRanges;
        _map.ShowZones = _vm.ShowZones;
        _map.ShowCorridors = _vm.ShowCorridors;
        _map.Conflicts = _vm.CurrentConflicts();
        _map.ArrowTemplate = _vm.CurrentArrowTemplate();
    }

    /// <summary>
    /// Shows the built 3D page in a web view over the map, or hides it. The web view is a native window made the
    /// first time it is wanted (so a session that never opens the 3D view never starts one), and it is shown only
    /// while there is a page: nothing of Studio's can draw on top of it, so the "building" note sits beneath.
    /// </summary>
    void UpdateView3D()
    {
        bool show = _vm is { View3D: true, View3DPage: not null };
        if (show && _web is null)
        {
            try
            {
                _web = new NativeWebView();
                _web.EnvironmentRequested += (_, e) =>
                {
                    // The browser profile and options all of Studio's web views share.
                    if (e is WindowsWebView2EnvironmentRequestedEventArgs windows) WebViewProfile.Apply(windows);
                };
                _web.AdapterCreated += (_, _) => _webStarted = true;
                _view3DHost.Children.Add(_web);
                // A web view that can't start (no WebView2 runtime, say) fails later and off this call, so it is
                // checked after a wait: if its browser never came up, say so in its place.
                DispatcherTimer.RunOnce(() =>
                {
                    if (_webStarted || _web is null) return;
                    _view3DHost.Children.Remove(_web);
                    _web = null;
                    _webPage = null;
                    _vm?.View3DFailed("its built-in browser (Microsoft Edge WebView2) did not start.");
                }, TimeSpan.FromSeconds(12));
            }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                _web = null;
                _vm!.View3DFailed(ex.Message);
                return;
            }
        }
        if (_web is null) return;
        if (!show) PauseTourIn3D();
        _web.IsVisible = show;
        if (show && _vm!.View3DPage != _webPage) _web.Source = _webPage = _vm.View3DPage!;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && !IsVisible) PauseTourIn3D();
    }

    /// <summary>A walk or flight waits, with its wind and sea sound, while the 3D view is out of sight (another page, or back to the map).</summary>
    async void PauseTourIn3D()
    {
        if (_web is not { IsVisible: true } web || !_webStarted) return;
        try { await web.InvokeScript("window.view3d && view3d.pauseWalk(true)"); }
        catch (Exception ex) { Program.LogCrash(ex); }
    }

    async void ShowHoleIn3D(int number)
    {
        if (_web is not { IsVisible: true } web) return;
        try { await web.InvokeScript($"window.view3d && view3d.showHole({number})"); }
        catch (Exception ex) { Program.LogCrash(ex); }
    }

    int _shotsAsk;

    /// <summary>
    /// Hands the simulator's drives to the 3D page. The page may still be building or loading, so this asks every
    /// half second for up to a minute until the page says it has them; a newer request replaces an older one.
    /// </summary>
    async void ShowShotsIn3D(string shotsJson)
    {
        int ask = ++_shotsAsk;
        for (int i = 0; i < 120 && ask == _shotsAsk; i++)
        {
            if (_web is { IsVisible: true } web)
            {
                try
                {
                    var said = await web.InvokeScript($"window.view3d ? (view3d.showShots({shotsJson}), 'shown') : 'waiting'");
                    if (said?.Contains("shown") == true) return;
                }
                catch (Exception ex) { Program.LogCrash(ex); return; }
            }
            await Task.Delay(500);
        }
    }

    void CentreOn(Point px) => _map.CentreOn(px);
    void ZoomTo(Point px) => _map.CentreOn(px, 1.6);
    void ShowFrame(IReadOnlyList<Point> corners, Vector up) => _map.ShowFrame(corners, up);
    void Fit() => _map.Fit(baseDegrees: _vm?.GameView == true ? 180 : 0);

    void FocusNoteEditor() =>
        Dispatcher.UIThread.Post(() => this.FindControl<TextBox>("NoteText")?.Focus(), DispatcherPriority.Background);

    void UpdateViewReadout()
    {
        _zoomText.Text = $"{_map.Zoom * 100:0} %";
        ((RotateTransform)_northArrow.RenderTransform!).Angle = _map.RotationDegrees;
    }

    /// <summary>A tool picked from the menu closes the menu, once the button has run its command (closing first would take the command away).</summary>
    void Tool_Click(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => this.FindControl<Button>("ToolsButton")?.Flyout?.Hide());

    void ZoomIn_Click(object? sender, RoutedEventArgs e) => _map.ZoomBy(1.25);
    void ZoomOut_Click(object? sender, RoutedEventArgs e) => _map.ZoomBy(1 / 1.25);
    void RotateLeft_Click(object? sender, RoutedEventArgs e) => _map.RotateBy(-15);
    void RotateRight_Click(object? sender, RoutedEventArgs e) => _map.RotateBy(15);
    void NorthUp_Pressed(object? sender, PointerPressedEventArgs e) => _map.NorthUp();

    /// <summary>Puts the picture on the clipboard as a file and as an image, so it pastes into a chat, an email or a document.</summary>
    async void CopySharePicture_Click(object? sender, RoutedEventArgs e)
    {
        if (_vm is not { SharePicturePath: { } path } vm || TopLevel.GetTopLevel(this) is not { Clipboard: { } clipboard } top) return;
        try
        {
            var item = new DataTransferItem();
            if (await top.StorageProvider.TryGetFileFromPathAsync(path) is { } file) item.SetFile(file);
            item.SetBitmap(new Bitmap(new MemoryStream(await File.ReadAllBytesAsync(path))));
            var data = new DataTransfer();
            data.Add(item);
            await clipboard.SetDataAsync(data);
            vm.SharePictureCopied();
        }
        catch (Exception ex)
        {
            Program.LogCrash(ex);
            vm.SharePictureError = $"The picture could not be copied: {ex.Message}";
        }
    }

    async void ImportScans_Click(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || TopLevel.GetTopLevel(this) is not { } top) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose scanned hole sheets",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Scans (PDF or images)") { Patterns = ScanPages.Patterns }],
        });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await _vm.ImportScansAsync(paths);
    }
}

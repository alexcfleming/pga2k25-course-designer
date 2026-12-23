using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Pga2K25.Overhead;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

public partial class OverheadView : UserControl
{
    readonly Panel _host;
    NativeWebView? _web;
    Uri? _shown;
    bool _started;
    OverheadViewModel? _hooked;

    // Loaded by hand, as the other views are (see HoleSimView).
    public OverheadView()
    {
        AvaloniaXamlLoader.Load(this);
        _host = this.FindControl<Panel>("PageHost")!;
        DataContextChanged += (_, _) => Hook();
        DetachedFromVisualTree += (_, _) => { if (_web is not null) _web.IsVisible = false; };
        AttachedToVisualTree += (_, _) => ShowPage();
    }

    void Hook()
    {
        if (_hooked is not null) { _hooked.PropertyChanged -= OnChanged; _hooked.PageAsked -= Ask; }
        _hooked = DataContext as OverheadViewModel;
        if (_hooked is not null) { _hooked.PropertyChanged += OnChanged; _hooked.PageAsked += Ask; }
        ShowPage();
    }

    void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OverheadViewModel.Page)) ShowPage();
    }

    /// <summary>The web view starts with the first page (so a visit that builds nothing never starts one) and hides while there is none.</summary>
    void ShowPage()
    {
        string? page = _hooked?.Page;
        if (page is not null && _web is null)
        {
            try
            {
                _web = new NativeWebView();
                _web.EnvironmentRequested += (_, e) => { if (e is WindowsWebView2EnvironmentRequestedEventArgs windows) WebViewProfile.Apply(windows); };
                _web.AdapterCreated += (_, _) => _started = true;
                _host.Children.Add(_web);
                Avalonia.Threading.DispatcherTimer.RunOnce(() =>
                {
                    if (_started || _web is null) return;
                    _host.Children.Remove(_web); _web = null; _shown = null;
                    if (_hooked is { } vm) vm.Status = "The playthrough can't be shown here (its built-in browser, Microsoft Edge WebView2, did not start). Use Open in browser.";
                }, TimeSpan.FromSeconds(12));
            }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                _web = null;
                if (_hooked is { } vm) vm.Status = $"The playthrough can't be shown here ({ex.Message}). Use Open in browser.";
                return;
            }
        }
        if (_web is null) return;
        _web.IsVisible = page is not null;
        if (page is not null && new Uri(page) is var uri && uri != _shown) _web.Source = _shown = uri;
    }

    async void Ask(string what)
    {
        if (_web is not { IsVisible: true } web || !_started) return;
        try { await web.InvokeScript($"window.{OverheadBuilder.ClipObject} && {OverheadBuilder.ClipObject}.{what}()"); }
        catch (Exception ex) { Program.LogCrash(ex); }
    }
}

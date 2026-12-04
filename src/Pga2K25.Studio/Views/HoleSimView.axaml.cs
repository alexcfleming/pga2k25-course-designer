using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

public partial class HoleSimView : UserControl
{
    // The .NET 8 SDK's Roslyn is too old for Avalonia 12's XAML source generator, so load by hand (as the other views do).
    public HoleSimView()
    {
        AvaloniaXamlLoader.Load(this);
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
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Vm is { IsApproachMap: true, HasPick: true } vm) { vm.ClearPickCommand.Execute(null); e.Handled = true; }
        };
    }

    HoleSimViewModel? Vm => DataContext as HoleSimViewModel;

    /// <summary>A point on the image control, in the bitmap's own pixels (the image is drawn Uniform, so one scale).</summary>
    static Point? ToPixels(Image image, Point p)
    {
        if (image.Source is not Avalonia.Media.Imaging.Bitmap bmp || image.Bounds.Width <= 0) return null;
        double k = bmp.PixelSize.Width / image.Bounds.Width;
        return new Point(p.X * k, p.Y * k);
    }
}
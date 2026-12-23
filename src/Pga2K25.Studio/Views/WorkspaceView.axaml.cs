using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

/// <summary>One course's window: title bar, menu, notices and the page picked in the menu.</summary>
public partial class WorkspaceView : UserControl
{
    /// <summary>Below this the menu becomes a rail of icons and the map's side panel is put away, so the map keeps its room.</summary>
    public const double NarrowBelow = 1120;

    public WorkspaceView()
    {
        AvaloniaXamlLoader.Load(this);
        SizeChanged += (_, _) => Fit();
        DataContextChanged += (_, _) => Fit();
    }

    void Fit()
    {
        if (DataContext is WorkspaceViewModel vm && Bounds.Width > 0) vm.IsNarrow = Bounds.Width < NarrowBelow;
    }
}

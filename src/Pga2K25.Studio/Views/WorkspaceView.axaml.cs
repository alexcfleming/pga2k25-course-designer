using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Pga2K25.Studio.Views;

/// <summary>One course's window: title bar, menu, notices and the page picked in the menu.</summary>
public partial class WorkspaceView : UserControl
{
    public WorkspaceView() => AvaloniaXamlLoader.Load(this);
}

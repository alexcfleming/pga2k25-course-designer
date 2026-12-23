using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Pga2K25.Studio.Views;

/// <summary>Course home: the course, what is waiting to be done, and every product with its state.</summary>
public partial class HomeView : UserControl
{
    public HomeView() => AvaloniaXamlLoader.Load(this);
}

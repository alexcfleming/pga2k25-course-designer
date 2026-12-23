using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Pga2K25.Studio.Views;

/// <summary>A product's pages: choices, style gallery, thumbnails and the page itself.</summary>
public partial class ProductView : UserControl
{
    public ProductView() => AvaloniaXamlLoader.Load(this);
}

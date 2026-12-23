using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Pga2K25.Studio.Views;

/// <summary>In-game measurements against the model, typed in or read from the course file.</summary>
public partial class MeasurementsView : UserControl
{
    public MeasurementsView() => AvaloniaXamlLoader.Load(this);
}

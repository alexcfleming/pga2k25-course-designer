using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Pga2K25.Studio.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        Closing += (_, _) => (DataContext as ViewModels.MainViewModel)?.Close();
    }
}

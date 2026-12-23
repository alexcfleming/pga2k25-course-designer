using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

/// <summary>Course setup: the place, hole names, logos, course card settings and the course file's own notes.</summary>
public partial class CourseSettingsView : UserControl
{
    WorkspaceViewModel? Vm => DataContext as WorkspaceViewModel;

    public CourseSettingsView() => AvaloniaXamlLoader.Load(this);

    async void BrowseCardConfig_Click(object? sender, RoutedEventArgs e)
    {
        if (await FilePick.OneAsync(this, "Choose course card settings", "Card settings", ["*.json"]) is { } path) Vm?.SetCardConfig(path);
    }

    async void ChooseLogo_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not LogoSlotViewModel slot) return;
        if (await FilePick.OneAsync(this, $"Choose the {slot.Tip.ToLowerInvariant()} logo", "Images", ["*.png", "*.jpg", "*.jpeg", "*.webp"]) is { } path)
            Vm?.ImportLogo(slot, path);
    }
}

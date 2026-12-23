using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

/// <summary>Publish readiness: the checks on the course file, the checklists and the sign-off.</summary>
public partial class ReadinessView : UserControl
{
    WorkspaceViewModel? Vm => DataContext as WorkspaceViewModel;

    public ReadinessView() => AvaloniaXamlLoader.Load(this);

    async void ImportReadiness_Click(object? sender, RoutedEventArgs e)
    {
        if (await FilePick.OneAsync(this, "Choose the course QA checklist backup", "Checklist backup", ["*.json"]) is { } path) Vm?.Readiness?.ImportBackup(path);
    }
}

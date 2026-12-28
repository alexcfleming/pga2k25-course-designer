using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Pga2K25.Studio.Services;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

/// <summary>Two saves of the course and what moved between them.</summary>
public partial class CompareSavesView : UserControl
{
    public CompareSavesView() => AvaloniaXamlLoader.Load(this);

    async void AddSave_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not CompareSavesViewModel vm || await FilePick.OneAsync(this, "Choose another save of this course", "Course files", ["*.course"]) is not { } path) return;
        vm.AddSave(await Task.Run(() => CourseLibrary.Read(path)));
    }
}

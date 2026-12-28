using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

/// <summary>A product's pages: choices, style gallery, thumbnails and the page itself.</summary>
public partial class ProductView : UserControl
{
    public ProductView() => AvaloniaXamlLoader.Load(this);

    /// <summary>A course picked from the list closes the list, once the button has run its command.</summary>
    void AddCourse_Click(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() => this.FindControl<Button>("AddCourseButton")?.Flyout?.Hide());

    async void ChooseCourse_Click(object? sender, RoutedEventArgs e)
    {
        if ((DataContext as WorkspaceViewModel)?.ProductViewer?.Beside is not { } beside) return;
        if (await FilePick.OneAsync(this, "Choose a course to set beside this one", "Course files", ["*.course"]) is { } path) beside.Add(path);
    }
}

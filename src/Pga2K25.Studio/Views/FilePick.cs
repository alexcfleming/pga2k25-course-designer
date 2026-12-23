using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Pga2K25.Studio.Views;

/// <summary>The "choose a file" window, for the pages that take one file.</summary>
static class FilePick
{
    /// <summary>The path picked, or null when nothing was.</summary>
    public static async Task<string?> OneAsync(Control over, string title, string kind, IReadOnlyList<string> patterns)
    {
        if (TopLevel.GetTopLevel(over) is not { } top) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(kind) { Patterns = patterns }],
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
}

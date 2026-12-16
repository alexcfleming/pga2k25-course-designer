using Avalonia.Controls;
using Avalonia.Platform;

namespace Pga2K25.Studio.Views;

/// <summary>
/// The one browser profile Studio's web views share (the terrain map's 3D view and the hole simulator's drone
/// playthrough). Web views in one profile must be made with the same options, so both set them here.
/// </summary>
static class WebViewProfile
{
    public static void Apply(WindowsWebView2EnvironmentRequestedEventArgs e)
    {
        // With Studio's other files, not beside the program.
        e.UserDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CourseDesignerStudio", "WebView2");
        // Studio's own pages may play sound without a click first (the drone playthrough starts with its sound on).
        e.AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required";
    }
}

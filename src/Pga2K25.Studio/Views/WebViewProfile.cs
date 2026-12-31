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

    /// <summary>
    /// For the browser that makes pictures and MP4s out of sight. It has a profile of its own because its options differ:
    /// a page nobody can see must not be slowed down, and a graphics card the browser is wary of is still tried.
    /// </summary>
    public static void ApplyOutOfSight(WindowsWebView2EnvironmentRequestedEventArgs e)
    {
        e.UserDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CourseDesignerStudio", "WebView2 pictures");
        e.AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required --mute-audio --ignore-gpu-blocklist --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows --disable-features=CalculateNativeWinOcclusion";
    }
}

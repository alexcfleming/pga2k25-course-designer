namespace Pga2K25.Studio.Services;

/// <summary>
/// The web pages Studio builds to show in its own window (the 3D view and the playthroughs). They are scratch files in the
/// computer's temporary folder, remade whenever they are wanted, so old ones are cleared when Studio starts.
/// </summary>
public static class ScratchPages
{
    static readonly string Root = Path.Combine(Path.GetTempPath(), "CourseDesignerStudio");
    public static readonly string View3D = Path.Combine(Root, "3D view"), Overhead = Path.Combine(Root, "Overhead");

    public static void Clear() => Clear(Root);
    public static void Clear(string root)
    {
        // Days, not hours: a second Studio window left open may still go back to a page it built.
        var before = DateTime.UtcNow.AddDays(-3);
        foreach (var folder in new[] { "3D view", "Overhead" }.Select(f => Path.Combine(root, f)).Where(Directory.Exists))
            foreach (var page in Directory.EnumerateFiles(folder, "*.html"))
                try { if (File.GetLastWriteTimeUtc(page) < before) File.Delete(page); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // open somewhere: next time
    }
}

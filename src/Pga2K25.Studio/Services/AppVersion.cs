using System.Reflection;

namespace Pga2K25.Studio.Services;

/// <summary>
/// The version of the Studio build that is running, read from the built program itself
/// (the &lt;Version&gt; in Pga2K25.Studio.csproj), so the label on screen can't fall out of date.
/// </summary>
public static class AppVersion
{
    /// <summary>The running version, e.g. "6.3.1".</summary>
    public static string Number { get; } = Read(typeof(AppVersion).Assembly);

    /// <summary>The chip text on the Library page, e.g. "v6.3.1".</summary>
    public static string Chip => "v" + Number;

    /// <summary>The window title, e.g. "Course Designer Studio 6.3.1".</summary>
    public static string WindowTitle => "Course Designer Studio " + Number;

    /// <summary>
    /// The informational version without any "+commit" build suffix; falls back to the
    /// three-part assembly version when that attribute is missing.
    /// </summary>
    public static string Read(Assembly assembly)
    {
        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var plus = info.IndexOf('+');
            return (plus >= 0 ? info[..plus] : info).Trim();
        }
        var v = assembly.GetName().Version;
        return v is null ? "unknown" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
    }
}

using System.Xml.Linq;
using Pga2K25.Studio.Services;

namespace Pga2K25.Tests;

public class AppVersionTests
{
    static string CsprojVersion()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "Pga2K25.Studio", "Pga2K25.Studio.csproj")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var doc = XDocument.Load(Path.Combine(dir!.FullName, "src", "Pga2K25.Studio", "Pga2K25.Studio.csproj"));
        return doc.Descendants("Version").First().Value.Trim();
    }

    [Fact]
    public void Running_version_matches_the_project_version()
    {
        Assert.Equal(CsprojVersion(), AppVersion.Number);
    }

    [Fact]
    public void Labels_carry_the_version_without_build_suffix()
    {
        Assert.DoesNotContain("+", AppVersion.Number);
        Assert.Equal("v" + AppVersion.Number, AppVersion.Chip);
        Assert.Equal("Course Designer Studio " + AppVersion.Number, AppVersion.WindowTitle);
    }
}

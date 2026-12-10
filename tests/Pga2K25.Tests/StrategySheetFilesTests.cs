using Pga2K25.HoleSim;
using Pga2K25.StrategySheet;
using Xunit;

namespace Pga2K25.Tests;

[Trait("Area", "HoleSim")]
public class StrategySheetFilesTests
{
    [Fact]
    public void Built_sheets_are_listed_by_hole_calm_first_with_their_wind_and_other_files_ignored()
    {
        string root = Path.Combine(Path.GetTempPath(), "sheetfiles-" + Guid.NewGuid().ToString("N"));
        try
        {
            var gust = WindSetting.Toward(45, 12, "M");   // its label has its own brackets: "toward NE, M (12 mph)"
            Assert.Contains("(", gust.Label);
            // Written through PathFor, so building and listing agree on the names.
            var paths = new[]
            {
                StrategySheetFiles.PathFor(root, 12, WindSetting.Calm),
                StrategySheetFiles.PathFor(root, 3, gust),
                StrategySheetFiles.PathFor(root, 3, WindSetting.Calm),
            };
            Directory.CreateDirectory(StrategySheetFiles.Folder(root));
            foreach (var p in paths) File.WriteAllText(p, "pdf");
            foreach (var other in new[] { "H03 strategy.png", "notes.pdf", "strategy types.json", "H3 strategy sheet.pdf" })
                File.WriteAllText(Path.Combine(StrategySheetFiles.Folder(root), other), "x");

            var list = StrategySheetFiles.List(root);

            Assert.Equal([(3, (string?)null), (3, gust.Label), (12, null)], list.Select(s => (s.Hole, s.Wind)).ToList());
            Assert.True(list[0].IsCalm);
            Assert.False(list[1].IsCalm);
            Assert.Equal(paths[1], list[1].Path);
            Assert.EndsWith("H03 strategy sheet.pdf", list[0].Path);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void A_course_with_no_hole_sim_folder_has_no_sheets()
        => Assert.Empty(StrategySheetFiles.List(Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N"))));
}

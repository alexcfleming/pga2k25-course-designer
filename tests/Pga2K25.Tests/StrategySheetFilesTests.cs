using Pga2K25.HoleSim;
using Pga2K25.StrategySheet;
using Pga2K25.Studio.ViewModels;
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

    [Fact]
    public void Fried_Egg_sheets_are_listed_after_the_strategy_sheet_they_were_built_with()
    {
        string root = Path.Combine(Path.GetTempPath(), "sheetfiles-" + Guid.NewGuid().ToString("N"));
        try
        {
            var gust = WindSetting.Toward(45, 12, "M");
            string fe = StrategySheetFiles.FriedEggPathFor(root, 4, WindSetting.Calm), feWind = StrategySheetFiles.FriedEggPathFor(root, 4, gust);
            Assert.EndsWith("H04 strategy sheet - Fried Egg.pdf", fe);
            Directory.CreateDirectory(StrategySheetFiles.Folder(root));
            foreach (var p in new[] { feWind, fe, StrategySheetFiles.PathFor(root, 4, gust), StrategySheetFiles.PathFor(root, 4, WindSetting.Calm) })
                File.WriteAllText(p, "pdf");

            var list = StrategySheetFiles.List(root);

            Assert.Equal([(null, false), (null, true), (gust.Label, false), (gust.Label, true)], list.Select(s => (s.Wind, s.IsFriedEgg)).ToList());
            Assert.Equal(fe, list[1].Path);
            Assert.Equal(feWind, list[3].Path);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void A_Fried_Egg_row_says_so_and_opens_its_own_pdf()
    {
        string? opened = null;
        var row = new BuiltSheetRow(new BuiltSheet(12, null, "H12 strategy sheet - Fried Egg.pdf", DateTime.UtcNow, IsFriedEgg: true), true, false, r => opened = r.Path);
        Assert.Equal("Hole 12 · Fried Egg sheet (this hole)", row.Title);
        row.OpenCommand.Execute(null);
        Assert.Equal("H12 strategy sheet - Fried Egg.pdf", opened);
        Assert.Equal("Hole 12 (this hole)", new BuiltSheetRow(new BuiltSheet(12, null, "x.pdf", DateTime.UtcNow), true, false, _ => { }).Title);
    }

    [Fact]
    public void A_3D_picture_set_is_listed_after_the_sheets_it_was_built_with_and_opens_its_folder()
    {
        string root = Path.Combine(Path.GetTempPath(), "sheetfiles-" + Guid.NewGuid().ToString("N"));
        try
        {
            var gust = WindSetting.Toward(45, 12, "M");
            string set = StrategySheetFiles.PicturesPathFor(root, 4, WindSetting.Calm), windSet = StrategySheetFiles.PicturesPathFor(root, 4, gust), empty = StrategySheetFiles.PicturesPathFor(root, 5, WindSetting.Calm);
            foreach (var d in new[] { set, windSet, empty }) Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(set, "1 Laying back.jpg"), "x"); File.WriteAllText(Path.Combine(windSet, "1 Going for it.jpg"), "x");
            File.WriteAllText(Path.Combine(empty, "my own.jpg"), "x");   // not one of the set's: no row
            File.WriteAllText(StrategySheetFiles.PathFor(root, 4, WindSetting.Calm), "pdf"); File.WriteAllText(StrategySheetFiles.FriedEggPathFor(root, 4, WindSetting.Calm), "pdf");

            var list = StrategySheetFiles.List(root);

            Assert.Equal([(null, false, false), (null, true, false), (null, false, true), (gust.Label, false, true)], list.Select(s => (s.Wind, s.IsFriedEgg, s.IsPictures)).ToList());
            Assert.Equal(set, list[2].Path);
            Assert.Equal("1 of 18 holes has a sheet (2 PDFs, counting Fried Egg sheets), and 2 3D picture sets", StrategySheetFiles.CountText(list, 18));
            string? opened = null;
            var row = new BuiltSheetRow(list[2], false, false, r => opened = r.Path);
            Assert.Equal("Hole 4 · 3D pictures", row.Title); Assert.Equal("Open pictures", row.OpenText);
            row.OpenCommand.Execute(null); Assert.Equal(set, opened);
            Assert.Equal("Open PDF", new BuiltSheetRow(list[0], false, false, _ => { }).OpenText);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void The_built_sheets_count_names_only_the_extra_kinds_that_are_there()
    {
        static BuiltSheet S(int hole, string? wind = null, bool fe = false) => new(hole, wind, "x.pdf", DateTime.UtcNow, fe);
        Assert.Equal("1 of 18 holes has a sheet", StrategySheetFiles.CountText([S(4)], 18));
        Assert.Equal("2 of 18 holes have a sheet", StrategySheetFiles.CountText([S(4), S(7, "SSE")], 18));
        Assert.Equal("1 of 18 holes has a sheet (2 PDFs, counting wind versions)", StrategySheetFiles.CountText([S(4), S(4, "SSE")], 18));
        Assert.Equal("2 of 18 holes have a sheet (3 PDFs, counting Fried Egg sheets)", StrategySheetFiles.CountText([S(4), S(7), S(7, fe: true)], 18));
        Assert.Equal("1 of 18 holes has a sheet (4 PDFs, counting wind versions and Fried Egg sheets)",
            StrategySheetFiles.CountText([S(4), S(4, fe: true), S(4, "SSE"), S(4, "SSE", true)], 18));
    }

    [Fact]
    public void Fried_Egg_sheet_notes_wrap_inside_their_column_and_keep_every_word()
    {
        using var face = SkiaSharp.SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "fonts", "lora", "Lora[wght].ttf"));
        using var font = new SkiaSharp.SKFont(face, 14.5f);
        const string text = "3 · The left side of the fairway, 61–159 yds out, is the place to be for pins 1·2·3·4. It plays 0.21 easier than the rest of the fairway at the same distance. Worth 0.21 strokes.";
        var lines = FriedEggSheetRenderer.Wrap(text, font, 300);
        Assert.True(lines.Count > 1);
        Assert.All(lines, l => Assert.True(font.MeasureText(l) <= 300 || !l.Contains(' '), l));
        Assert.Equal(text, string.Join(" ", lines));
    }
}

using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using SkiaSharp;

namespace Pga2K25.CourseCard;

public sealed record CourseVarietyBuild(VarietyCourse Course, IReadOnlyList<VarietyCourse> Others, IReadOnlyList<string> Files);

/// <summary>The course variety check as a product: "&lt;course&gt; - Course Variety" as a picture and a PDF.</summary>
public static class CourseVarietyBuilder
{
    public const string FileName = "Course Variety";
    /// <summary>The most courses set beside this one.</summary>
    public const int MostOthers = 6;

    static string Safe(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();

    /// <param name="others">Course files to measure the same way and set beside this one. One that can't be read is left out, and the log says so.</param>
    public static CourseVarietyBuild Build(string coursePath, string outputDir, IReadOnlyList<string>? others = null, IProgress<string>? log = null, CancellationToken cancel = default)
    {
        var file = CourseFile.Load(coursePath); var course = file.ReadModel(outputDir);
        var mine = CourseVariety.Measure(course, CourseHolesFile.Load(outputDir));
        log?.Report($"{mine.Pairs.Count} of {mine.SamePar} pairs of holes with the same par feel alike.");
        var beside = new List<VarietyCourse>();
        foreach (string path in others ?? [])
        {
            cancel.ThrowIfCancellationRequested();
            if (beside.Count == MostOthers) { log?.Report($"Only {MostOthers} other courses fit, so {Path.GetFileName(path)} is left out."); continue; }
            try
            {
                // Its own marks are in its own folder, beside this course's.
                var other = CourseFile.Load(path);
                beside.Add(CourseVariety.Measure(other.ReadModel(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputDir)) ?? outputDir, Safe(CourseModel.From(other.Description).Name))), new CourseHoles()));
            }
            catch (Exception e) when (e is not OperationCanceledException) { log?.Report($"{Path.GetFileName(path)} could not be read, so it is left out: {e.Message}"); }
        }

        var water = HoleModelBuilder.TraceWater(course);
        var plans = new Dictionary<int, HoleModel?>();
        HoleModel? Plan(int hole)
        {
            cancel.ThrowIfCancellationRequested();
            if (!plans.TryGetValue(hole, out var m)) plans[hole] = m = HoleModelBuilder.Build(course, file.Description, hole, new HoleModelOptions { Water = water });
            return m;
        }
        var sheet = new CourseVarietySheet(mine, beside, Plan);

        Directory.CreateDirectory(outputDir);
        string stem = Path.Combine(outputDir, $"{Safe(mine.Name)} - {FileName}");
        using (var page = sheet.Render(2)) using (var image = SKImage.FromBitmap(page)) using (var png = GreensBook.PngFile.Encode(image)) using (var f = File.Create(stem + ".png")) png.SaveTo(f);
        using (var stream = File.Create(stem + ".pdf"))
        using (var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata { Title = $"{mine.Name}, course variety", Creator = "PGA 2K25 Course Designer", RasterDpi = 200, EncodingQuality = 100 }))
        {
            // The sheet's 1,600 points across, brought down to a page 17 in wide.
            const float k = 17 * 72f / CourseVarietySheet.Wide;
            var c = doc.BeginPage(CourseVarietySheet.Wide * k, sheet.Height * k);
            c.Scale(k); sheet.Draw(c);
            doc.EndPage(); doc.Close();
        }
        return new CourseVarietyBuild(mine, beside, [stem + ".png", stem + ".pdf"]);
    }
}

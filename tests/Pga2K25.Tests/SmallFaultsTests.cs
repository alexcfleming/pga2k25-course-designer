using System.Xml.Linq;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.Readiness;
using Pga2K25.Studio.Services;
using Pga2K25.Studio.ViewModels;
using Xunit;

namespace Pga2K25.Tests;

/// <summary>The small faults the audit of 7.7.0 found, each pinned so it stays fixed.</summary>
[Trait("Area", "Core")]
public class SmallFaultsTests
{
    /// <summary>A screen reader says a box's own name, not the words printed beside it: every box needs one.</summary>
    [Fact]
    public void Every_box_you_type_in_or_choose_from_has_a_name_for_a_screen_reader()
    {
        string[] inputs = ["TextBox", "ComboBox", "Slider", "NumericUpDown", "AutoCompleteBox", "DatePicker", "ToggleSwitch"];
        var missing = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(TestPaths.RepoRoot, "src", "Pga2K25.Studio", "Views"), "*.axaml"))
            foreach (var e in XDocument.Load(file, LoadOptions.SetLineInfo).Descendants())
            {
                bool Named() => e.Attributes().Any(a => a.Name.LocalName is "AutomationProperties.Name" or "AutomationProperties.LabeledBy");
                string content = (string?)e.Attribute("Content") ?? "";
                bool symbolButton = e.Name.LocalName == "Button" && content.Length > 0 && !content.StartsWith('{') && !content.Any(char.IsLetterOrDigit);
                if ((inputs.Contains(e.Name.LocalName) || symbolButton) && !Named())
                    missing.Add($"{Path.GetFileName(file)}:{((System.Xml.IXmlLineInfo)e).LineNumber} {e.Name.LocalName}");
            }
        Assert.True(missing.Count == 0, string.Join("\n", missing));
    }

    /// <summary>Limits are read against the figure on screen: "+30 ft" is within a 30 ft limit, whatever the decimals.</summary>
    [Theory]
    [InlineData(30.4, false), InlineData(30.6, true), InlineData(-50.4, false), InlineData(-50.6, true), InlineData(0, false)]
    public void A_climb_or_drop_is_judged_as_the_whole_feet_it_is_shown_in(double feet, bool outside)
    {
        var limits = new ReadinessLimits { MaxClimbFeet = 30, MaxDropFeet = 50 };
        Assert.Equal(outside, limits.ClimbsTooFar(feet) || limits.DropsTooFar(feet));
    }

    [Fact]
    public void Measurements_are_listed_hole_by_hole_whatever_their_source()
    {
        MeasurementRowViewModel Leg(int hole, bool tee) => new(new MeasuredLeg(hole, tee, 200, 3), null, () => { });
        MeasurementRowViewModel Line(int hole) => new(new MeasuredLine(hole, new Vec2(0, 0), new Vec2(10, 0), 11, 1), null);
        var rows = MeasurementRowViewModel.InOrder([Leg(2, false), Leg(2, true), Leg(10, true), Line(0), Line(1), Line(2)]);
        Assert.Equal(["1 Measure line", "2 Tee → aim", "2 Aim → green", "2 Measure line", "10 Tee → aim", "— Measure line"], rows.Select(r => $"{r.Hole} {r.Leg}"));
    }

    [Fact]
    public void Terrain_readings_are_compared_in_feet()
    {
        var reading = new ReadingCheck(new HeightReading("A", new FramePoint(0, 0), new FramePoint(0, 0), 5.25, ""), 6.5, 15);
        var row = new GateCheckRowViewModel(reading);
        Assert.Equal(("+6.5 ft", "+5.3 ft", "+1.3 ft"), (row.Model, row.Reading, row.Error));
    }

    /// <summary>The 1974 Print names the land for its trees; bushes on the dunes don't make it woodland.</summary>
    [Fact, Trait("Speed", "Slow")]
    public void Bushes_do_not_make_a_course_woodland()
    {
        const string tree = "Assets/Foliage/SpeedTree/Trees/Birch_River/Prefabs/Birch", bush = "Assets/Foliage/SpeedTree/Bushes/AfghanBushes/Prefabs/AfghanBush03";
        string Site(string asset)
        {
            var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course")).ReadModel();
            var tee = course.Holes[0].Tees[0];
            var grove = Enumerable.Range(0, 400).Select(i => new PlacedObject(asset, new Vec2(tee.X + i % 20 * 10, tee.Z + i / 20 * 10), 1)).ToList();
            typeof(CourseModel).GetProperty(nameof(CourseModel.PlacedObjects))!.SetValue(course, grove);
            List<Vec2> land = [tee, new(tee.X + 190, tee.Z), new(tee.X + 190, tee.Z + 190), new(tee.X, tee.Z + 190)];
            return Print1974Renderer.DescribeSite(course, CourseLayers.From(course), [land])[1];
        }
        Assert.StartsWith("WOODLAND", Site(tree));
        Assert.DoesNotContain("LAND", Site(bush).Replace("LINKSLAND", "").Replace("HEATHLAND", ""));
    }

    /// <summary>Going back to the library reads only the courses saved since: the rest are as they were.</summary>
    [Fact]
    public void The_library_reads_a_course_again_only_when_its_file_has_changed()
    {
        string dir = Path.Combine(Path.GetTempPath(), "library-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "a.course"), broken = Path.Combine(dir, "b.course");
            File.Copy(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course"), file); File.WriteAllText(broken, "not a course");
            var settings = new StudioSettings { CoursesFolder = dir };
            CourseEntry Entry(string f) => CourseLibrary.Scan(settings).Single(c => c.Path == f);
            var first = Entry(file);
            Assert.Same(first, Entry(file));
            Assert.NotSame(Entry(broken), Entry(broken));   // may have been caught half written: always tried again
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(5));
            Assert.NotSame(first, Entry(file));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Scratch_pages_are_cleared_once_they_are_days_old()
    {
        string root = Path.Combine(Path.GetTempPath(), "scratch-" + Guid.NewGuid().ToString("N")), pages = Path.Combine(root, "3D view");
        Directory.CreateDirectory(pages);
        try
        {
            string old = Path.Combine(pages, "old.html"), fresh = Path.Combine(pages, "fresh.html"), other = Path.Combine(root, "kept.txt");
            foreach (var f in new[] { old, fresh, other }) File.WriteAllText(f, "x");
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-4)); File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddDays(-4));
            ScratchPages.Clear(root);
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(fresh));
            Assert.True(File.Exists(other));   // only the page folders are Studio's to empty
            ScratchPages.Clear(Path.Combine(root, "none"));   // nothing there yet: nothing to do
        }
        finally { Directory.Delete(root, true); }
    }
}

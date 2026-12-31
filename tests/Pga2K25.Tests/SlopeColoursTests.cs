using System.Text.Json;
using Pga2K25.GreensBook;
using Pga2K25.Studio.Services;
using Pga2K25.Studio.ViewModels;
using Pga2K25.View3D;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The greens' second set of slope colours, cream to plum, which reads without telling red from green.</summary>
[Trait("Area", "Products")]
public class SlopeColoursTests
{
    [Fact]
    public void Greens_keep_green_to_red_unless_the_second_set_is_asked_for()
    {
        Assert.Equal(SlopeColours.GreenToRed, new GreensBookOptions().SlopeColours);
        Assert.Equal(SlopeColours.GreenToRed, new Green3DOptions().SlopeColours);
        Assert.Equal(SlopePalette.Colour(5), SlopePalette.Colour(5, SlopeColours.GreenToRed));
    }

    [Fact]
    public void The_second_set_runs_cream_to_plum_and_only_ever_gets_darker()
    {
        Assert.Equal(new SKColor(253, 247, 226), SlopePalette.Colour(0, SlopeColours.CreamToPlum));
        Assert.Equal(new SKColor(74, 22, 84), SlopePalette.Colour(20, SlopeColours.CreamToPlum));
        // Lightness alone tells steep from flat, so the order survives colour blindness and a grey printer.
        double last = double.MaxValue;
        for (double pct = 0; pct <= 8; pct += 0.25)
        {
            var c = SlopePalette.Colour(pct, SlopeColours.CreamToPlum);
            double light = 0.2126 * c.Red + 0.7152 * c.Green + 0.0722 * c.Blue;
            Assert.True(light < last, $"{pct}% is no darker than the slope before it");
            last = light;
        }
    }

    [Fact]
    public void The_3D_pages_get_the_chosen_colours_with_their_data()
    {
        var course = Samples.Course("shinnecockhills.course");
        var a = GreenAnalyzer.Analyze(course, course.Holes[0], new GreensBookOptions());
        string First(GreensBookOptions o)
        {
            using var doc = JsonDocument.Parse(Greens3DViewerBuilder.Json([a], "S", o));
            return doc.RootElement.GetProperty("slopes")[0][1].GetString()!;
        }
        Assert.Equal("#237040", First(new GreensBookOptions()));
        Assert.Equal("#fdf7e2", First(new GreensBookOptions { SlopeColours = SlopeColours.CreamToPlum }));
    }

    [Fact]
    public void The_drawn_green_changes_colour_and_nothing_else_about_it_does()
    {
        var course = Samples.Course("shinnecockhills.course");
        var a = GreenAnalyzer.Analyze(course, course.Holes[0], new GreensBookOptions());
        SKBitmap Page(SlopeColours set)
        {
            using var r = new GreensBookRenderer(new GreensBookOptions { SlopeColours = set });
            var bmp = new SKBitmap((int)GreensBookRenderer.PageWidth, (int)GreensBookRenderer.PageHeight);
            using var c = new SKCanvas(bmp);
            r.DrawHolePage(c, "S", a);
            return bmp;
        }
        using var today = Page(SlopeColours.GreenToRed);
        using var second = Page(SlopeColours.CreamToPlum);
        // Greener than red: the flat ground's colour today, and never in the second set.
        static int Greens(SKBitmap b)
        {
            int n = 0;
            for (int y = 100; y < b.Height - 90; y += 2)
                for (int x = 40; x < b.Width - 240; x += 2) { var p = b.GetPixel(x, y); if (p.Green > p.Red + 25) n++; }
            return n;
        }
        Assert.True(Greens(today) > 1000, "today's green isn't green");
        Assert.Equal(0, Greens(second));
        // The figures beside the green are the same.
        for (int y = 100; y < today.Height - 90; y += 3)
            for (int x = today.Width - 210; x < today.Width - 40; x += 3) Assert.Equal(today.GetPixel(x, y), second.GetPixel(x, y));
    }

    [Fact]
    public void Studio_saves_the_choice_for_the_course_and_starts_on_todays_colours()
    {
        var extras = new CourseExtras();
        int saves = 0;
        var vm = new Green3DChoicesViewModel(extras, new ProductPlace(Path.GetTempPath(), "x"), () => saves++);
        Assert.Equal("Green to red", vm.SlopeColour);
        Assert.Equal(SlopeColours.GreenToRed, extras.SlopeColours);
        vm.SlopeColour = "Cream to plum";
        Assert.Equal(SlopeColours.CreamToPlum, extras.SlopeColours);
        Assert.Equal(1, saves);
        Assert.Equal("Cream to plum", new Green3DChoicesViewModel(extras, new ProductPlace(Path.GetTempPath(), "x"), () => { }).SlopeColour);
        vm.SlopeColour = "Green to red";
        Assert.Null(extras.GreenSlopeColours);
    }
}

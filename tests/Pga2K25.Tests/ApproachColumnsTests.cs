using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.StrategySheet;
using Pga2K25.YardageBook;
using SkiaSharp;
using Xunit;

namespace Pga2K25.Tests;

/// <summary>The Approach map columns (5.4): each pin's card as the strategy sheet draws it, above its heat map on one shared frame.</summary>
[Trait("Area", "HoleSim")]
public class ApproachColumnsTests
{
    static readonly PinInfo Pin = new(1, new Vec2(0, 400), new FramePoint(0, 400), 0, 0);

    static AngleOption Angle(double degrees, double expected)
    {
        double r = degrees * Math.PI / 180;
        return new AngleOption(degrees, new FramePoint(150 * Math.Sin(r), 400 - 150 * Math.Cos(r)), Pin.Frame, expected, 0.6);
    }

    [Fact]
    public void A_pins_angles_give_the_cards_spokes_and_sentences()
    {
        // Best from 30° left; the right side costs up to 0.40.
        var shape = PinAngles.FromApproach(Pin, [Angle(-60, 3.20), Angle(-30, 3.10), Angle(0, 3.15), Angle(30, 3.30), Angle(60, 3.50)]);
        Assert.Equal("Best from 30° left of the line of play.", shape.Direction);
        Assert.Equal("From the right: up to +0.40.", shape.WrongSide);
        Assert.True(shape.Matters);
        Assert.Equal(0.40, shape.WrongSideCost!.Value, 6);
        var ideal = Assert.Single(shape.Spokes, s => s.Ideal);
        Assert.Equal(-30, ideal.Degrees);
        Assert.Equal("best", ideal.Label);
        Assert.Equal("+0.10", shape.Spokes.Single(s => s.Degrees == -60).Label);
        // Spokes point from the pin back toward where each direction is played from.
        Assert.All(shape.Spokes, s => Assert.True(s.Toward.Along < 0));

        // Within 0.06 the angle "hardly matters", and there's no wrong side.
        var flat = PinAngles.FromApproach(Pin, [Angle(-30, 3.10), Angle(0, 3.12), Angle(30, 3.14)]);
        Assert.False(flat.Matters);
        Assert.Equal("Angle hardly matters (≤ 0.06).", flat.Direction);
        Assert.Equal("", flat.WrongSide);

        // The card a column draws: no players' line, the pin's name from where it sits.
        var card = shape.Card(Pin);
        Assert.Equal("Centre", card.Name);
        Assert.Equal("", card.Players);
        Assert.Same(shape.Spokes, card.Spokes);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void A_pin_card_draws_on_its_own()
    {
        var course = Samples.Cassimbo;
        var a = HoleAnalysis.Analyze(course, CourseLayers.From(course), course.Holes.First(x => x.Number == 3), new YardageOptions(), StrategySheetRenderer.MapAspect);
        var m = HoleModelBuilder.Build(course, CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "cassimbo.course")).Description, 3);
        var info = m.Pins[0];
        AngleOption At(double degrees, double expected)
        {
            var o = m.Frame.ToFrame(m.Pins[0].World); double r = degrees * Math.PI / 180;
            return new AngleOption(degrees, new FramePoint(o.Lat + 150 * Math.Sin(r), o.Along - 150 * Math.Cos(r)), o, expected, 0.6);
        }
        var pin = PinAngles.FromApproach(info, [At(-30, 3.2), At(0, 3.1), At(30, 3.4)]).Card(info);
        using var bmp = SKBitmap.Decode(StrategySheetRenderer.RenderPinCardPng(pin, a, m.Frame));
        Assert.Equal((492, 544), (bmp.Width, bmp.Height));
        // Something is drawn: the card's paper and the green's fill.
        int inked = 0;
        for (int y = 0; y < bmp.Height; y += 4) for (int x = 0; x < bmp.Width; x += 4) if (bmp.GetPixel(x, y).Alpha > 0) inked++;
        Assert.True(inked > 1000, $"only {inked} pixels drawn");
    }

    [Fact]
    public void Every_pin_shares_one_frame_round_all_their_spots()
    {
        var c = StrategyFixtures.Hole((lat, along) => lat * lat + (along - 400) * (along - 400) <= 256 ? Ground.Green : Math.Abs(lat) < 30 ? Ground.Fairway : null,
            new FramePoint(0, 400), pins: [new(-8, 392), new(8, 408)]);
        var m = c.Hole;
        var spots = m.Pins.Select(p => ApproachMaps.Spots(m, p.Number, c.Golfer.MaxCarry)).ToList();
        var frame = HoleMapRenderer.CommonHeatFrame(spots.SelectMany(s => s), c.Green, 300);
        // Every pin's spots and the green sit inside it, with the single map's margins.
        foreach (var p in spots.SelectMany(s => s).Concat(c.Green.Cells))
        {
            Assert.InRange(p.Lat, frame.LatFrom + 12 - 1e-9, frame.LatTo - 12 + 1e-9);
            Assert.InRange(p.Along, frame.AlongFrom + 12 - 1e-9, frame.AlongTo - 15 + 1e-9);
        }
        Assert.True(frame.Width <= 301 && frame.Height <= 901);
        Assert.True(frame.Width >= 299 || frame.Height >= 899, "the frame fills its width (or the height cap)");
        // A taller hole is capped at the height, not stretched past it.
        var capped = HoleMapRenderer.CommonHeatFrame(spots.SelectMany(s => s), c.Green, 300, maxHeight: 200);
        Assert.InRange(capped.Height, 199, 201);   // whole pixels, rounded up
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Heat_maps_on_the_shared_frame_come_out_the_same_size()
    {
        var c = StrategyFixtures.Hole((lat, along) => lat * lat + (along - 400) * (along - 400) <= 256 ? Ground.Green : Math.Abs(lat) < 30 ? Ground.Fairway : null,
            new FramePoint(0, 400), pins: [new(-8, 392), new(8, 408)]);
        var m = c.Hole;
        var frame = HoleMapRenderer.CommonHeatFrame(m.Pins.SelectMany(p => ApproachMaps.Spots(m, p.Number, c.Golfer.MaxCarry)), c.Green, 300);
        var sizes = m.Pins.Select(p =>
        {
            var heat = c.HeatMap(p.Number);
            using var bmp = SKBitmap.Decode(HoleMapRenderer.RenderHeatPng(m, heat, c.Green, frame: frame));
            return (bmp.Width, bmp.Height);
        }).ToList();
        Assert.All(sizes, s => Assert.Equal((frame.Width, frame.Height), s));
    }
}

/// <summary>The steps rail (5.4): headings, steps and indented views.</summary>
[Trait("Area", "HoleSim")]
public class StepsRailTests
{
    [Fact]
    public void Rail_lines_know_what_they_are()
    {
        var head = Pga2K25.Studio.ViewModels.RailItemViewModel.Head("SHOTS");
        Assert.True(head.IsHead); Assert.False(head.IsStep);
        int picked = 0;
        var map = new Pga2K25.Studio.ViewModels.RailItemViewModel("Map", 1, true, false, "", () => picked++);
        Assert.True(map.IsStep); Assert.Equal(18, map.Indent.Left); Assert.True(map.IsSelected);
        map.SelectCommand.Execute(null);
        Assert.Equal(1, picked);
        var record = new Pga2K25.Studio.ViewModels.RailItemViewModel("Record", 0, false, false, "4", null);
        Assert.True(record.HasBadge); Assert.Equal(0, record.Indent.Left);
        record.SelectCommand.Execute(null);   // a line with nothing to do is harmless
        head.SelectCommand.Execute(null);
    }
}

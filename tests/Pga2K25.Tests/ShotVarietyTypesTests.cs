using Pga2K25.CourseCard;
using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>D6: the hole simulator's tee-shot types on the Shot variety card.</summary>
[Trait("Area", "Products")]
public class ShotVarietyTypesTests
{
    const string File1 = """
    { "holes": {
      "3": { "par": 4, "save": "h1", "date": "2026-12-09T12:00:00", "cells": [
        { "pin": 2, "condition": "sheet-power", "player": "power", "tee": 3, "wind": "calm", "teeShot": { "text": "Detour", "judged": true, "types": ["Detour"] } },
        { "pin": 1, "condition": "sheet-power", "player": "power", "tee": 3, "wind": "calm", "teeShot": { "text": "Heroic + Detour", "judged": true, "types": ["Heroic", "Detour"] } },
        { "pin": 3, "condition": "sheet-power", "player": "power", "tee": 3, "wind": "calm", "teeShot": { "text": "Unclassified", "judged": true, "types": [] } },
        { "pin": 4, "condition": "sheet-power", "player": "power", "tee": 3, "wind": "calm", "teeShot": { "text": "Not judged", "judged": false, "types": [] } },
        { "pin": 1, "condition": "prevailing", "player": "power", "tee": 3, "wind": "225-11", "teeShot": { "text": "Penal", "judged": true, "types": ["Penal"] } },
        { "pin": 1, "condition": "bar", "player": "power", "tee": 2, "wind": "calm", "teeShot": { "text": "Open", "judged": true, "types": ["Open"] } },
        { "pin": 1, "condition": "sheet-normal", "player": "normal", "tee": 2, "wind": "calm", "teeShot": { "text": "Penal", "judged": true, "types": ["Penal"], "exception": "penal (exception)" } }
      ] },
      "4": { "par": 3, "save": "h0", "date": "2026-12-08T12:00:00", "cells": [
        { "pin": 1, "condition": "bar", "player": "power", "tee": 3, "wind": "calm", "teeShot": { "text": "Open", "judged": true, "types": ["Open"] } }
      ] } } }
    """;

    static StrategyTypes Read(string json, string hash)
    {
        string dir = Path.Combine(Path.GetTempPath(), "variety-types-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = StrategyTypesFile.PathIn(dir);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json);
            return StrategyTypes.Load(path, hash);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void The_reader_takes_calm_cells_from_the_golfers_tee_on_this_save_only()
    {
        var t = Read(File1, "h1");
        Assert.Equal(1, t.Count);   // hole 4 is from an older save
        var power = t.For(3, "power", 3)!;
        Assert.Equal([1, 2, 3], power.Pins.Select(p => p.Pin));   // in pin order; the unjudged pin 4 is left out
        Assert.Equal([ShotType.Heroic, ShotType.Detour], power.Pins[0].Types);   // calm, not the prevailing wind's Penal
        Assert.Empty(power.Pins[2].Types);
        Assert.Empty(power.Shared);   // pin 3 has no type
        Assert.Equal("HD·", CourseCardRenderer.TypeLetters(power));
        Assert.Equal("—", CourseCardRenderer.TypeLetters(t.For(4, "power", 3)));
        Assert.Null(t.For(3, "power", 1));   // no cell from that tee
        var normal = t.For(3, "normal", 2)!;
        Assert.Equal(1, normal.Exceptions);
        Assert.Equal([ShotType.Penal], normal.Shared);
        Assert.Equal(0, Read(File1, "h2").Count);
        Assert.Equal(0, Read("not json", "h1").Count);
        Assert.Equal(0, StrategyTypes.Load(Path.Combine(Path.GetTempPath(), "no-such-folder-" + Guid.NewGuid().ToString("N"), "x.json"), "h1").Count);
    }

    static HoleShot Shot(int hole, params ShotType[][] pins) => new(hole, 4, 400, "Dr", null, 150, "8i",
        Types: pins.Length == 0 ? null : new HoleShotTypes(hole, pins.Select((p, i) => new PinShotTypes(i + 1, p, null)).ToList()));

    static readonly ShotType[] H = [ShotType.Heroic], HD = [ShotType.Heroic, ShotType.Detour], D = [ShotType.Detour], None = [];

    [Fact]
    public void Same_tee_shot_counts_runs_through_the_type_every_pin_shares()
    {
        // Holes 1-3 share Heroic on every pin (hole 2's pins are Heroic + Detour and Heroic): a run of three, flagged.
        var run3 = new[] { Shot(1, H, H), Shot(2, HD, H), Shot(3, H, HD), Shot(4, D, D) };
        var c = ShotVariety.SameTeeShot(run3);
        Assert.Equal(("3 holes heroic", false), (c.Figure, c.Passes));

        // A hole whose pins differ breaks the run, and so does a hole that isn't analysed.
        Assert.Equal(true, ShotVariety.SameTeeShot([Shot(1, H, H), Shot(2, H, D), Shot(3, H), Shot(4, H)]).Passes);
        Assert.Equal("2 holes heroic", ShotVariety.SameTeeShot([Shot(1, H), Shot(2, H), Shot(3), Shot(4, H), Shot(5, H)]).Figure);
        Assert.Equal("never repeats", ShotVariety.SameTeeShot([Shot(1, H), Shot(2, D), Shot(3, None), Shot(4, H)]).Figure);

        // Under half the holes analysed: reported, not judged.
        var few = ShotVariety.SameTeeShot([Shot(1, H), Shot(2), Shot(3), Shot(4), Shot(5, H)]);
        Assert.Equal(("2 of 5 holes analysed", (bool?)null), (few.Figure, few.Passes));
        Assert.Equal(("0 of 3 holes analysed", (bool?)null), (ShotVariety.SameTeeShot([Shot(1), Shot(2), Shot(3)]).Figure, ShotVariety.SameTeeShot([Shot(1), Shot(2), Shot(3)]).Passes));

        // D1 exceptions are counted on the check.
        var ex = new HoleShot(1, 3, 180, "6i", null, 180, "6i", Types: new HoleShotTypes(1, [new PinShotTypes(1, [ShotType.Penal], "penal (exception)")]));
        Assert.EndsWith(", 1 exception", ShotVariety.SameTeeShot([ex, Shot(2, D)]).Figure);
    }
}

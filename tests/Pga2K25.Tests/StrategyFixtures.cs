using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>
/// Synthetic holes for the shot-type classifier (5.3, §10), built like the calibration hole (flat, one pin, the fitted
/// golfer) but painted cell by cell, so water can cross a fairway. Par 4s of about 400 yds, so drives finish inside the
/// approach heat map's reach.
/// </summary>
public static class StrategyFixtures
{
    static readonly Lazy<TableBaseline> Anchors = new(() => TableBaseline.LoadShipped("pga-tour-anchors"));
    static readonly Lazy<AssumptionSheet> Sheet = new(() => AssumptionSheet.Load());
    static readonly Lazy<PuttingModel> Putter = new(() => PuttingModel.Create(10.3, Anchors.Value, Sheet.Value.Putting()));
    static GroundTable GroundRules => Sheet.Value.GroundRules(Putter.Value.Friction);
    static readonly Lazy<GolferFit> Fit = new(() =>
        GolferCalibration.Fit(Anchors.Value, Putter.Value, GroundRules, Sheet.Value.ShotRules(), Sheet.Value.Lies(), Sheet.Value.GolferStart()));

    public static readonly (string Club, PlayerProfile Profile) Driver = ("Driver", new PlayerProfile("power", "Power Drive", 300, 10, 15));
    public static readonly (string Club, PlayerProfile Profile) Iron5 = ("5-iron", new PlayerProfile("power", "Power Drive", 220, 8, 10));

    public static StrategySettings Thresholds => Sheet.Value.Strategy();

    /// <summary>A hole painted by <paramref name="paint"/>(lat, along), rough where it returns null; the pin at <paramref name="pin"/>, which must be on green.</summary>
    public static ShotContext Hole(Func<double, double, Ground?> paint, FramePoint pin, IReadOnlyList<FramePoint>? route = null, double skill = 1, IReadOnlyList<FramePoint>? pins = null)
    {
        var frame = new HoleFrame(new Vec2(0, 0), new Vec2(0, 1));
        Vec2 W(double lat, double along) => frame.ToWorld(new FramePoint(lat, along));
        var blank = SurfaceGrid.Build(frame, -150, 150, -30, 460, [new PaintPolygon(Ground.Rough, [W(-150, -30), W(150, -30), W(150, 460), W(-150, 460)])]);
        var grid = blank.With((x, y, g) => { var c = blank.CellCentre(x, y); return paint(c.Lat, c.Along) ?? g; });
        int length = (int)Math.Round(pin.Length);
        var hole = new HoleModel
        {
            CourseName = "Strategy fixture", Stamp = null, Number = 0, Par = 4,
            Tees = [new TeeInfo(0, "Fixture", length, W(0, 0), 0)], TeeIndex = 0,
            Frame = frame, Green = W(pin.Lat, pin.Along), GreenFrame = pin,
            Pins = (pins ?? [pin]).Select((p, i) => new PinInfo(i + 1, W(p.Lat, p.Along), p, p.Along - pin.Along, p.Lat - pin.Lat)).ToList(),
            AimMarker = W(0, 300), AimFrame = new FramePoint(0, 300), HasAimMarker = false,
            Route = route ?? [new FramePoint(0, 0), pin], Widths = [],
            GreenDepthYards = 26, GreenFrontYards = length - 13, GreenBackYards = length + 13,
            Hazards = [], UnknownSurfaces = [], Treatments = new Dictionary<int, Ground?>(), Grid = grid, Settings = [], GreenSpeed = null,
            HeightStamps = [], SurfaceSignatures = [],
        };
        var green = GreenSurface.Build(hole, FlatTerrain.Instance);
        return new ShotContext
        {
            Hole = hole, Grid = grid, Ground = GroundRules, Terrain = new CompositeTerrain(green, null), Golfer = Fit.Value.Golfer with { Skill = skill },
            Rules = Sheet.Value.ShotRules(), Baseline = Anchors.Value, Lies = Sheet.Value.Lies(), Putting = Putter.Value, Green = green,
        };
    }

    static bool Disc(double lat, double along, double cLat, double cAlong, double r) => (lat - cLat) * (lat - cLat) + (along - cAlong) * (along - cAlong) <= r * r;
    static readonly FramePoint Pin400 = new(0, 400);

    /// <summary>Open: a 120-yd wide fairway, nothing else.</summary>
    public static ShotContext Open() => Hole((lat, along) =>
        Disc(lat, along, 0, 400, 13) ? Ground.Green : Math.Abs(lat) <= 60 && along is >= 0 and <= 387 ? Ground.Fairway : null, Pin400);

    /// <summary>Penal: water from 20 to 250 yds right across the hole and round an island fairway beyond; no way round.</summary>
    public static ShotContext Penal() => Hole((lat, along) =>
        Disc(lat, along, 0, 400, 13) ? Ground.Green
        : along < 20 ? null
        : Math.Abs(lat) <= 25 && along is >= 250 and <= 387 ? Ground.Fairway
        : along <= 420 ? Ground.Water : null, Pin400);

    /// <summary>Detour: a 100-yd wide landing area split by a central bunker 44 yds wide, 240–345 yds out.</summary>
    public static ShotContext Detour() => Hole((lat, along) =>
        Disc(lat, along, 0, 400, 13) ? Ground.Green
        : Math.Abs(lat) <= 22 && along is >= 240 and <= 345 ? Ground.Bunker
        : Math.Abs(lat) <= 50 && along is >= 200 and <= 387 ? Ground.Fairway : null, Pin400);

    /// <summary>
    /// Heroic: a dogleg left, the green 150 yds left at 410 yds, water on the inside of the corner from 140 to 288 yds.
    /// Driving further left carries more water and leaves a shorter, open approach.
    /// </summary>
    public static ShotContext Heroic()
    {
        var pin = new FramePoint(-150, 410);
        var a = new FramePoint(-20, 300); var ab = pin - a; double len = ab.Length;
        return Hole((lat, along) =>
        {
            if (Disc(lat, along, pin.Lat, pin.Along, 13)) return Ground.Green;
            var p = new FramePoint(lat, along) - a;
            double t = (p.Lat * ab.Lat + p.Along * ab.Along) / (len * len);
            double off = Math.Abs(p.Lat * ab.Along - p.Along * ab.Lat) / len;
            if (t is >= 0 and <= 1 && off <= 20) return Ground.Fairway;
            if (Math.Abs(lat) <= 45 && along is >= 230 and <= 330) return Ground.Fairway;
            if (lat < -15 && along is >= 140 and <= 288) return Ground.Water;
            return null;
        }, pin, [new FramePoint(0, 0), new FramePoint(-10, 300), pin]);
    }

    /// <summary>
    /// The strategy sheet's diagonal bunker: 37 yds deep across a fairway 80 yds wide, its far edge from 262 yds on the left to 294
    /// on the right, so Power Drive carries it and Normal can't. A bunker guards the green's right front, where pins 3
    /// and 4 sit; pins 1 and 2 are on the open left. The green's centre is at 420 yds.
    /// </summary>
    public static ShotContext DiagonalBunker() => Hole((lat, along) =>
        Disc(lat, along, 0, 420, 16) ? Ground.Green
        : Disc(lat, along, 15, 399, 9) ? Ground.Bunker
        : Math.Abs(lat) <= 40 && along >= 225 + 0.4 * (lat + 40) && along <= 262 + 0.4 * (lat + 40) ? Ground.Bunker
        : Math.Abs(lat) <= 40 && along is >= 0 and <= 404 ? Ground.Fairway : null,
        new FramePoint(0, 420), pins: [new(-8, 414), new(-8, 427), new(8, 413), new(9, 425)]);

    /// <summary>A flat open hole with four pins on a round green: no side zones, no decisions.</summary>
    public static ShotContext OpenFourPins() => Hole((lat, along) =>
        Disc(lat, along, 0, 400, 16) ? Ground.Green : Math.Abs(lat) <= 60 && along is >= 0 and <= 384 ? Ground.Fairway : null,
        Pin400, pins: [new(-6, 394), new(-6, 406), new(6, 394), new(6, 406)]);

    /// <summary>
    /// Scrub left (6.3, after Cassimbo 3): a 50-yd wide fairway with deep scrub left of it from 150 yds to past the
    /// green, so a drive into it has to chop out through more of the same.
    /// </summary>
    public static ShotContext ScrubLeft() => Hole((lat, along) =>
        Disc(lat, along, 0, 400, 13) ? Ground.Green
        : lat < -25 && along is >= 150 and <= 440 ? Ground.Scrub
        : Math.Abs(lat) <= 25 && along is >= 0 and <= 387 ? Ground.Fairway : null, Pin400);

    /// <summary>Lay-up: water right across at driver distance, 270–320 yds out.</summary>
    public static ShotContext LayUp() => Hole((lat, along) =>
        Disc(lat, along, 0, 400, 13) ? Ground.Green
        : along is >= 270 and <= 320 ? Ground.Water
        : Math.Abs(lat) <= 25 && along is >= 0 and <= 387 ? Ground.Fairway : null, Pin400);

    /// <summary>
    /// Angle coupling: a wide fairway, and a long narrow green set diagonally in water, its long axis pointing back to
    /// the left of the landing area. By distance every drive is alike; through the hole only the left side plays.
    /// </summary>
    public static ShotContext Coupling() => Coupling(-150, 3.5);

    public static ShotContext Coupling(double axisLat, double minor)
    {
        var axis = new FramePoint(0, 400) - new FramePoint(axisLat, 300); var u = axis * (1 / axis.Length);
        return Hole((lat, along) =>
        {
            double dl = lat, da = along - 400;
            double x = dl * u.Lat + da * u.Along, y = -dl * u.Along + da * u.Lat;
            if (x * x / (24.0 * 24) + y * y / (minor * minor) <= 1) return Ground.Green;
            if (Math.Sqrt(dl * dl + da * da) <= 30) return Ground.Water;
            return Math.Abs(lat) <= 60 && along is >= 200 and <= 365 ? Ground.Fairway : null;
        }, Pin400);
    }
}

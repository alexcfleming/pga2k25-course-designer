using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>5.3: the Strategy tab's engine (shared finish valuation, through-the-hole pricing, per-line play-outs, shot types).</summary>
[Trait("Area", "HoleSim")]
public class HoleSimStrategyTests
{
    static readonly Lazy<TableBaseline> Anchors = new(() => TableBaseline.LoadShipped("pga-tour-anchors"));
    static readonly Lazy<AssumptionSheet> Sheet = new(() => AssumptionSheet.Load());
    static readonly Lazy<PuttingModel> Putter = new(() => PuttingModel.Create(10.3, Anchors.Value, Sheet.Value.Putting()));
    static GroundTable Ground => Sheet.Value.GroundRules(Putter.Value.Friction);
    static readonly Lazy<GolferFit> Fit = new(() =>
        GolferCalibration.Fit(Anchors.Value, Putter.Value, Ground, Sheet.Value.ShotRules(), Sheet.Value.Lies(), Sheet.Value.GolferStart()));

    /// <summary>The calibration hole (pin at 600) with water round the sides and back of the green, at skill 1.5.</summary>
    static ShotContext WaterHole() =>
        GolferCalibration.Synthetic(Anchors.Value, Putter.Value, Ground, Sheet.Value.ShotRules(), Sheet.Value.Lies(), Fit.Value.Golfer with { Skill = 1.5 },
            extra: W => [new PaintPolygon(HoleSim.Ground.Water, [W(-40, 595), W(40, 595), W(40, 650), W(-40, 650)])]);

    /// <summary>
    /// E1: moving the second shot's valuation into <see cref="ShotValue.After"/> changed nothing. These are the go and
    /// first three lay-up values the plan gave before the move (same hole, seed and samples), to the last bit.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void Shared_valuation_leaves_the_second_shot_unchanged()
    {
        var c = WaterHole();
        var heat = ApproachMaps.Heat(c, 1, ApproachMaps.Spots(c.Hole, 1, c.Golfer.MaxCarry, spacing: 10), spacing: 10, samples: 100);
        var plan = SecondShot.Plan(c, heat, new FramePoint(0, 370), 1, 265, samples: 150);
        Assert.Equal(4.282036279964454, plan.Go.Expected, 12);
        Assert.Equal(4.9822300399302994, plan.Layups[0].Expected, 12);
        Assert.Equal(5.217435499906883, plan.Layups[1].Expected, 12);
        Assert.Equal(5.2248108347852655, plan.Layups[2].Expected, 12);

        // Every map is used somewhere on this hole, and the old entry point gives the same strokes as the new one.
        var seen = new HashSet<ValuedBy>();
        for (int lat = -60; lat <= 60; lat += 6)
            for (int along = 380; along <= 660; along += 7)
            {
                var at = new FramePoint(lat, along); var lie = c.Grid.At(at);
                var v = ShotValue.After(c, heat, at, lie, 1);
                Assert.Equal(SecondShot.Value(c, heat, at, lie, 1), v.Strokes);
                seen.Add(v.By);
            }
        Assert.Contains(ValuedBy.Putting, seen);
        Assert.Contains(ValuedBy.Hazard, seen);
        Assert.Contains(ValuedBy.HeatMap, seen);
    }

    static readonly List<(string, PlayerProfile)> TeeClubs =
        [("Driver", new PlayerProfile("power", "Power Drive", 300, 10, 15)), ("5-iron", new PlayerProfile("power", "Power Drive", 220, 8, 10))];

    /// <summary>The calibration hole with a pond left of the fairway at driver distance.</summary>
    static ShotContext PondLeft() =>
        GolferCalibration.Synthetic(Anchors.Value, Putter.Value, Ground, Sheet.Value.ShotRules(), Sheet.Value.Lies(), Fit.Value.Golfer,
            extra: W => [new PaintPolygon(HoleSim.Ground.Water, [W(-60, 280), W(-20, 280), W(-20, 330), W(-60, 330)])]);

    /// <summary>
    /// D2: drive-only pricing is the Lines tab as it was. These are four of the 34 tee candidates' E from before 5.3
    /// (same hole, clubs and seed), to the last bit.
    /// </summary>
    [Fact]
    public void Drive_only_pricing_reproduces_the_lines_tab_exactly()
    {
        var c = PondLeft();
        var g = LineGrading.TeeShots(c.Hole, TeeClubs, 1, c.Ground, c.Lies, c.Baseline, new RunSettings { SamplesPerAim = 400, AimMin = -40, AimMax = 40 }, null, null, "calm");
        Assert.Equal(34, g.Candidates.Count);
        Assert.Equal(5.713438346499786, g.Candidates[0].Expected, 12);
        Assert.Equal(4.766467650922267, g.Candidates[8].Expected, 12);
        Assert.Equal(4.879804812362794, g.Candidates[16].Expected, 12);
        Assert.Equal(4.9871265764535115, g.Candidates[24].Expected, 12);
        Assert.All(g.Candidates, x => { Assert.Equal(LinePricing.DriveOnly, x.Pricing); Assert.Equal(0, x.AngleCredit); });
    }

    /// <summary>Q4: a finish in the water costs its penalty once. The shared value already includes it, so nothing is added on top.</summary>
    [Fact]
    public void A_water_finish_counts_its_penalty_once()
    {
        var c = PondLeft();
        var heat = new ApproachHeatMap(1, 5, [], 0);
        var wet = new FramePoint(-40, 300);
        Assert.Equal(HoleSim.Ground.Water, c.Grid.At(wet));
        var (after, penalty) = ShotEngine.After(c, wet, HoleSim.Ground.Water, 1);
        Assert.True(penalty > 0);
        Assert.Equal(1 + after + penalty, LineGrading.ThroughHoleValue(c, heat, wet, 1), 12);
    }

    /// <summary>
    /// E2: on the symmetric calibration hole (straight fairway, centre pin), aims the same distance either side of the
    /// middle earn the same angle credit, within their noise; and through-the-hole pricing reports how it valued them.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void Symmetric_aims_earn_the_same_angle_credit()
    {
        var c = GolferCalibration.Synthetic(Anchors.Value, Putter.Value, Ground, Sheet.Value.ShotRules(), Sheet.Value.Lies(), Fit.Value.Golfer);
        var settings = new RunSettings { SamplesPerAim = 400, AimMin = -20, AimMax = 20 };
        var g = LineGrading.TeeShots(c.Hole, TeeClubs.Take(1).ToList(), 1, c.Ground, c.Lies, c.Baseline, settings, null, null, "calm", LinePricing.ThroughHole, c);
        Assert.All(g.Candidates, x =>
        {
            Assert.Equal(LinePricing.ThroughHole, x.Pricing);
            Assert.NotNull(x.DriveOnlyExpected);
            Assert.Equal(1, x.ValuedShare!.Sum(), 9);
        });
        foreach (var x in g.Candidates.Where(x => x.Offset.Lat > 0))
        {
            var mirror = g.Candidates.Single(m => Math.Abs(m.Offset.Lat + x.Offset.Lat) < 1e-9);
            double noise = 2 * (x.Ci95 + mirror.Ci95);
            Assert.True(Math.Abs(x.AngleCredit - mirror.AngleCredit) <= noise,
                $"aim ±{x.Offset.Lat:0}: credit {x.AngleCredit:0.000} vs {mirror.AngleCredit:0.000} (noise {noise:0.000})");
        }
    }

    /// <summary>
    /// E3: each line plays the whole hole with its own aim and club. The phases still telescope to E(tee) less the
    /// score, the same seed gives the same ledger, every line has a paired difference from the best with a range, and
    /// blow-up (double bogey or worse) is never more than bogey or worse.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void Line_playouts_telescope_pair_and_repeat()
    {
        var c = PondLeft();
        var settings = new RunSettings { SamplesPerAim = 300, AimMin = -40, AimMax = 40 };
        var grade = LineGrading.TeeShots(c.Hole, TeeClubs, 1, c.Ground, c.Lies, c.Baseline, settings, null, null, "calm", LinePricing.ThroughHole, c);
        Assert.NotEmpty(grade.Lines);
        var plan = new HolePlan { Context = c, Player = TeeClubs[0].Item2, Reach = Sheet.Value.Reach("power"), DriveAim = 0 };
        var clubs = TeeClubs.ToDictionary(x => x.Item1, x => x.Item2);
        var a = StrategyPlayouts.Run(plan, grade, clubs, blowupOver: 2, samples: 150);
        var b = StrategyPlayouts.Run(plan, grade, clubs, blowupOver: 2, samples: 150);
        Assert.Equal(grade.Lines.Count, a.Count);
        for (int i = 0; i < a.Count; i++)
        {
            var s = a[i].Summary;
            Assert.Equal(s.BaselineTee - s.Expected, s.Sg.Total, 9);
            Assert.Equal(s.Expected, b[i].Summary.Expected);
            Assert.Equal(a[i].VsBest, b[i].VsBest);
            Assert.InRange(a[i].BlowUp, 0, a[i].BogeyOrWorse);
            Assert.Equal(grade.Lines[i].Best.Offset.Lat, s.DriveAim);
            Assert.True(a[i].VsBest >= -1e-12, "differences are measured from the best line");
            Assert.True(a[i].VsBestCi95 >= 0);
        }
        Assert.Contains(a, x => x.VsBest == 0 && x.VsBestCi95 == 0);
    }

    /// <summary>The seven Strategy rows ship as PLACEHOLDERs dated 2026-12-09 and read through to the engine; a run that only plays tee shots doesn't list them.</summary>
    [Fact]
    public void Strategy_rows_are_placeholders_read_by_the_engine()
    {
        var sheet = AssumptionSheet.Load();
        var rows = sheet.Rows.Where(r => r.Group == "Strategy").ToList();
        Assert.Equal(7, rows.Count);
        Assert.All(rows, r => { Assert.True(r.IsPlaceholder); Assert.Equal("2026-12-09", r.Date); });
        var s = sheet.Strategy();
        Assert.Equal(new StrategySettings(), s);
        Assert.DoesNotContain(sheet.PlaceholdersFor("power", terrain: true, wind: true), r => r.Group == "Strategy");
    }

    // E4: the shot-type classifier on the §10 fixtures. Geometry is set so each type clears its rule; the thresholds are the shipped rows.

    static (LineGrade DriveOnly, LineGrade Through, ShotContext Hole) Grade(ShotContext c, bool irons = false, double step = 5)
    {
        var clubs = irons ? new List<(string, PlayerProfile)> { StrategyFixtures.Driver, StrategyFixtures.Iron5 } : [StrategyFixtures.Driver];
        var rs = new RunSettings { SamplesPerAim = 400, AimMin = -40, AimMax = 40, AimStep = step };
        return (LineGrading.TeeShots(c.Hole, clubs, 1, c.Ground, c.Lies, c.Baseline, rs, null, null, "calm"),
                LineGrading.TeeShots(c.Hole, clubs, 1, c.Ground, c.Lies, c.Baseline, rs, null, null, "calm", LinePricing.ThroughHole, c), c);
    }

    static ShotTypeResult Classify((LineGrade, LineGrade Through, ShotContext Hole) g) =>
        ShotTypes.Classify(g.Through, g.Hole.Grid, new FramePoint(0, 0), StrategyFixtures.Thresholds);

    [Trait("Speed", "Slow")]
    [Fact]
    public void An_open_wide_fairway_is_open_and_drive_only_is_not_judged()
    {
        var g = Grade(StrategyFixtures.Open());
        var r = Classify(g);
        Assert.True(r.Has(ShotType.Open), r.Text);
        Assert.Single(r.Labels);
        Assert.False(ShotTypes.Classify(g.DriveOnly, g.Hole.Grid, new FramePoint(0, 0), StrategyFixtures.Thresholds).Judged);
        Assert.Equal("Not judged", ShotTypeResult.NotJudged.Text);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void A_forced_carry_with_no_way_round_is_penal_and_an_allowed_exception()
    {
        var r = Classify(Grade(StrategyFixtures.Penal(), irons: true));
        Assert.True(r.Has(ShotType.Penal), r.Text);
        Assert.Contains(r.Labels.Single(l => l.Type == ShotType.Penal).Evidence, e => e.Contains("carries water"));
        Assert.Equal("penal (exception)", r.Exception);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void A_split_fairway_round_a_central_bunker_is_a_detour()
    {
        var r = Classify(Grade(StrategyFixtures.Detour()));
        Assert.True(r.Has(ShotType.Detour), r.Text);
        Assert.Contains(r.Labels.Single(l => l.Type == ShotType.Detour).Evidence, e => e.Contains("either side of the bunker"));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void A_diagonal_carry_that_shortens_the_hole_is_heroic_not_penal()
    {
        var r = Classify(Grade(StrategyFixtures.Heroic()));
        Assert.True(r.Has(ShotType.Heroic), r.Text);
        Assert.False(r.Has(ShotType.Penal), r.Text);
        Assert.Contains(r.Labels.Single(l => l.Type == ShotType.Heroic).Evidence, e => e.Contains("ρ(bite, E)"));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Water_across_at_driver_distance_is_a_lay_up()
    {
        var r = Classify(Grade(StrategyFixtures.LayUp(), irons: true));
        Assert.True(r.Has(ShotType.LayUp), r.Text);
        Assert.Contains("Best play: 5-iron.", r.Labels.Single(l => l.Type == ShotType.LayUp).Evidence);
    }

    /// <summary>§10: by distance every drive is alike (forgiving); through the hole only the side the green opens to plays (a single ideal line).</summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void Angle_makes_a_forgiving_drive_a_single_ideal_line()
    {
        var g = Grade(StrategyFixtures.Coupling(), step: 20);
        Assert.All(g.DriveOnly.Candidates, x => Assert.True(g.DriveOnly.Viable(x)));
        Assert.True(g.Through.SingleIdealLine, $"lines {g.Through.Lines.Count}, next best {g.Through.NextBestCost:0.00}");
        Assert.True(g.Through.Lines[0].Best.Offset.Lat < 0, "the line is on the side the green opens to");
        Assert.True(g.Through.Lines[0].Best.AngleCredit < g.Through.Candidates.Single(x => x.Offset.Lat == 20).AngleCredit);
    }

    [Fact]
    public void Spearman_ranks_ties_and_constants()
    {
        Assert.Equal(1, ShotTypes.Spearman([1, 2, 3, 4], [10, 20, 30, 40]), 12);
        Assert.Equal(-1, ShotTypes.Spearman([1, 2, 3, 4], [4, 3, 2, 1]), 12);
        Assert.Equal(0, ShotTypes.Spearman([1, 1, 1], [1, 2, 3]));
        Assert.InRange(ShotTypes.Spearman([0, 0, 1, 2], [3, 3, 2, 1]), -1, -0.9);
    }

    [Fact]
    public void At_most_two_labels_show_then_a_count()
    {
        ShotTypeLabel L(ShotType t, double s) => new(t, s, []);
        Assert.Equal("Heroic + Detour", new ShotTypeResult(true, [L(ShotType.Heroic, 0.5), L(ShotType.Detour, 0.2)], null, null).Text);
        Assert.Equal("Heroic + Detour +1 more", new ShotTypeResult(true, [L(ShotType.Heroic, 0.5), L(ShotType.Detour, 0.2), L(ShotType.Open, 0.1)], null, null).Text);
        Assert.Equal("Unclassified", new ShotTypeResult(true, [], "Nearest: Open", null).Text);
    }

    /// <summary>Q1: the simulator's tee convention matches the Shot variety card's (Power at the back, Normal one forward).</summary>
    [Fact]
    public void Strategy_tees_match_the_shot_variety_convention()
    {
        Assert.Equal(Pga2K25.CourseCard.VarietyGolfer.Power.TeesUp, StrategyTees.TeesForward("power"));
        Assert.Equal(Pga2K25.CourseCard.VarietyGolfer.Normal.TeesUp, StrategyTees.TeesForward("normal"));
        Assert.Equal(3, StrategyTees.TeeIndex(4, "power"));
        Assert.Equal(2, StrategyTees.TeeIndex(4, "normal"));
        Assert.Equal(0, StrategyTees.TeeIndex(1, "normal"));
    }

    /// <summary>
    /// Calibration fix 1: through the hole, a finish the heat map doesn't cover takes the baseline plus how much harder the
    /// hole plays at the nearest spots, so lay-ups short of the map aren't priced as an average hole. Within 15 yds of a
    /// spot it counts as covered; further away it's an estimate.
    /// </summary>
    [Fact]
    public void Uncovered_finishes_carry_the_holes_difficulty()
    {
        var c = PondLeft();
        HeatSpot S(double lat, double along) => new(new FramePoint(lat, along), HoleSim.Ground.Fairway, 600 - along, 3.5, 3.0, new FramePoint(0, 600), 0.5);
        var heat = new ApproachHeatMap(1, 5, Enumerable.Range(0, 6).Select(k => S(-12.5 + 5 * k, 452.5)).ToList(), 100);   // every spot plays 0.5 harder
        var far = new FramePoint(0, 300);          // 300 yds out, nothing near: an estimate
        var b = ShotValue.After(c, heat, far, HoleSim.Ground.Fairway, 1);
        var t = ShotValue.ThroughHole(c, heat, far, HoleSim.Ground.Fairway, 1);
        Assert.Equal(ValuedBy.Baseline, b.By);
        Assert.Equal(ValuedBy.Estimated, t.By);
        Assert.Equal(b.Strokes + 0.5, t.Strokes, 9);
        var rough = new FramePoint(24, 455);       // a rough finish beside the spots (no rough spot), 12 yds from one: nearby
        Assert.Equal(HoleSim.Ground.Rough, c.Grid.At(rough));
        var r = ShotValue.ThroughHole(c, heat, rough, HoleSim.Ground.Rough, 1);
        Assert.Equal(ValuedBy.Nearby, r.By);
        Assert.Equal(ShotValue.After(c, heat, rough, HoleSim.Ground.Rough, 1).Strokes + 0.5, r.Strokes, 9);
        Assert.True(ShotValue.Covered(ValuedBy.Nearby));
        Assert.False(ShotValue.Covered(ValuedBy.Estimated));
        // The second shot keeps the shared valuation as it was.
        Assert.Equal(b.Strokes, SecondShot.Value(c, heat, far, HoleSim.Ground.Fairway, 1));
    }

    /// <summary>Calibration fix 3: a hazard both lines fly over just off the tee isn't a Detour; one where they land is.</summary>
    [Fact]
    public void A_detour_hazard_must_be_where_the_lines_land()
    {
        LineCandidate L(double lat) => new("Driver", new FramePoint(lat, 0), new FramePoint(lat, 290), 4, 0.01, new double[8],
            Enumerable.Range(0, 21).Select(k => new FramePoint(lat, 280 + k)).ToList());
        HazardPatch P(double from, double to) => new(HoleSim.Ground.Scrub, [(0, 0)], new FramePoint(0, (from + to) / 2), from, to);
        Assert.False(ShotTypes.InLanding(P(45, 70), L(-30), L(30)));
        Assert.True(ShotTypes.InLanding(P(270, 320), L(-30), L(30)));
        Assert.True(ShotTypes.InLanding(P(230, 250), L(-30), L(30)));   // a carry onto the landing area
    }

    /// <summary>E5: the default columns (Power from the bar's tee; Normal one tee forward, named), and only calm ones without a wind rose.</summary>
    [Fact]
    public void Default_conditions_follow_the_tee_convention()
    {
        var c = StrategyAnalysis.DefaultConditions(["T1", "T2", "T3", "T4"], 3, rose: null);
        Assert.Equal(["Power · calm", "Normal · T3 · calm"], c.Select(x => x.Label));
        Assert.Equal(2, c[1].TeeIndex);
        Assert.Equal("Normal · Tee (only tee) · calm", StrategyAnalysis.DefaultConditions(["Tee"], 0, null)[1].Label);
        Assert.Equal(8, StrategyAnalysis.WindConditions(AssumptionSheet.Load(), 3).Count);
    }

    /// <summary>One button grades every pin and wind, so the bar's own player and wind must be among the columns, once.</summary>
    [Fact]
    public void TheBarsOwnConditionIsAColumnOnce()
    {
        string[] tees = ["T1", "T2", "T3", "T4"];
        var same = StrategyAnalysis.DefaultConditions(tees, 3, null, new("bar", "Power", "power", 3, WindSetting.Calm));
        Assert.Equal(2, same.Count);
        var normal = StrategyAnalysis.DefaultConditions(tees, 3, null, new("bar", "Normal · T4 · calm", "normal", 3, WindSetting.Calm));
        Assert.Equal(3, normal.Count);
        Assert.Equal("Normal · T4 · calm", normal[0].Label);
        Assert.All(StrategyAnalysis.WindConditions(AssumptionSheet.Load(), 3, "normal"), c => { Assert.Equal("normal", c.PlayerId); Assert.StartsWith("Normal", c.Label); });
    }

    /// <summary>E5: the sweep is cached by save, pin, condition and assumptions; a changed row or a new save makes new keys.</summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void The_sweep_caches_by_save_and_assumptions()
    {
        var ctx = StrategyFixtures.Open(); var sheet = AssumptionSheet.Load();
        var hole = new StrategyHole { Model = ctx.Hole, Context = ctx, Sheet = sheet, Ground = ctx.Ground };
        var conds = StrategyAnalysis.DefaultConditions(["Tee"], 0, null).Take(1).ToList();
        var settings = new RunSettings { SamplesPerAim = 200, AimMin = -20, AimMax = 20 };
        var cache = new StrategyCache();
        var a = StrategyAnalysis.Sweep(0, sheet, _ => hole, [1], conds, settings, cache, "save-1");
        var b = StrategyAnalysis.Sweep(0, sheet, _ => throw new InvalidOperationException("should come from the cache"), [1], conds, settings, cache, "save-1");
        Assert.Same(a[0].Tee, b[0].Tee);   // graded once: the second sweep's cell is the cached grade
        Assert.Equal(1, cache.Count);
        // The same condition under another name (the Studio bar's) is the same key, and comes back with the name asked for.
        var renamed = conds[0] with { Id = "bar", Label = "Bar" };
        var r = StrategyAnalysis.Sweep(0, sheet, _ => throw new InvalidOperationException("should come from the cache"), [1], [renamed], settings, cache, "save-1");
        Assert.Same(a[0].Tee, r[0].Tee);
        Assert.Equal("bar", r[0].Condition.Id);
        Assert.Equal(StrategyCell.FlagOf(a[0].Tee), a[0].Flag(LinePricing.ThroughHole));
        Assert.Equal(3, a[0].Tee.Candidates.Select(x => x.Club).Distinct().Count());   // the sheet's driver, 3-wood and 5-iron
        Assert.True(a[0].TeeType.Judged);
        Assert.NotNull(a[0].TeeDriveOnly);
        Assert.Equal("Approach", a[0].NextName);
        Assert.NotNull(a[0].NextType);
        string k1 = StrategyCache.Key("save-1", 0, 0, 1, conds[0], sheet, settings);
        Assert.NotEqual(k1, StrategyCache.Key("save-2", 0, 0, 1, conds[0], sheet, settings));
        sheet["strategy.blowup.over"].Value = "3";
        Assert.NotEqual(k1, StrategyCache.Key("save-1", 0, 0, 1, conds[0], sheet, settings));

        // Findings carry the pin, and every one says how to check it in playtest.
        var findings = StrategyFindings.For(a[0], sheet.Strategy());
        Assert.All(findings, f => { Assert.StartsWith("strategy.", f.Id); Assert.EndsWith(".1", f.Id); Assert.False(string.IsNullOrWhiteSpace(f.How)); });
        Assert.Equal(a[0].TeeType.Labels.Count > 0, findings.Any(f => f.Id == "strategy.tee-type.1"));

        // strategy types.json (D6): a hole's entry is read back only on the save it was written from.
        string dir = Path.Combine(Path.GetTempPath(), $"strategy-types-{Guid.NewGuid():N}");
        try
        {
            string path = StrategyTypesFile.PathIn(dir);
            StrategyTypesFile.Write(path, 7, 4, "save-1", new DateTime(2026, 12, 9, 12, 0, 0), a);
            StrategyTypesFile.Write(path, 8, 3, "save-1", new DateTime(2026, 12, 9, 12, 0, 0), a);
            var e = StrategyTypesFile.Entry(path, 7, "save-1");
            Assert.NotNull(e);
            Assert.Equal(a[0].TeeType.Text, e!["cells"]![0]!["teeShot"]!["text"]!.GetValue<string>());
            Assert.NotNull(StrategyTypesFile.Entry(path, 8, "save-1"));   // writing hole 8 kept hole 7
            Assert.Null(StrategyTypesFile.Entry(path, 7, "save-2"));
            Assert.Null(StrategyTypesFile.Entry(path, 9, "save-1"));

            // A second run on the same save adds its cells; a run on a newer save replaces the entry whole.
            var other = a.Select(c => c with { Condition = c.Condition with { Id = "other" } }).ToList();
            StrategyTypesFile.Write(path, 7, 4, "save-1", new DateTime(2026, 12, 9, 13, 0, 0), other);
            Assert.Equal(2, StrategyTypesFile.Entry(path, 7, "save-1")!["cells"]!.AsArray().Count);
            StrategyTypesFile.Write(path, 7, 4, "save-1", new DateTime(2026, 12, 9, 14, 0, 0), other);
            Assert.Equal(2, StrategyTypesFile.Entry(path, 7, "save-1")!["cells"]!.AsArray().Count);   // same pin and condition: replaced
            StrategyTypesFile.Write(path, 7, 4, "save-2", new DateTime(2026, 12, 9, 15, 0, 0), other);
            Assert.Single(StrategyTypesFile.Entry(path, 7, "save-2")!["cells"]!.AsArray());
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    /// <summary>
    /// 6.3, the Dec 9 open item: on Cassimbo hole 3 from the back tee, pin 1, Power Drive, calm, the aim sweep priced the
    /// 3-wood over the scrub (most of its drives finish in the scrub) at 5.05 and its full play-out at 6.34. The sweep
    /// took the baseline's recovery value for a scrub finish; the play-out chops out through the same scrub. With
    /// scrub and other uncovered finishes played on from, no line is mostly scrub. The rest
    /// of the gap, 0.10 to 0.21, came from the maps, which look one shot ahead; 7.7 plays every finish on, so the two
    /// prices agree to within 0.10, on a par 3 (hole 2) as on a par 5.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Theory]
    [InlineData(2, 3)]
    [InlineData(3, 1)]
    public void Cassimbo_aim_sweep_and_play_out_agree(int hole, int pin)
    {
        var file = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "cassimbo.course"));
        var course = Samples.Cassimbo; var sheet = Sheet.Value;
        var baseline = TableBaseline.LoadShipped(sheet.BaselineId);
        var m = HoleModelBuilder.Build(course, file.Description, hole, new HoleModelOptions());
        Assert.Equal("Blue", m.Tee.Name);
        var green = GreenSurface.Build(m, ReplayTerrain.Smoothed(course, m, sheet["terrain.smoothing"].Number));
        var c = ApproachSetup.Build(m, green, null, sheet, baseline, AssumptionSheet.Stimp(course.GreenSpeed) ?? 10).Context;
        var h = new StrategyHole { Model = m, Context = c, Sheet = sheet, Ground = c.Ground };
        var bar = new StrategyCondition("bar", "Power · T4 · calm", "power", m.TeeIndex, WindSetting.Calm);
        var cell = StrategyAnalysis.Grade(h, pin, bar, new RunSettings { SamplesPerAim = 1500 });
        var grade = cell.TeeGrade(LinePricing.ThroughHole);
        var plan = new HolePlan { Context = h.In(bar), Player = sheet.Profile("power"), Reach = sheet.Reach("power"), DriveAim = 0 };
        var played = StrategyPlayouts.Run(plan, grade, sheet.TeeClubs("power").ToDictionary(x => x.Club, x => x.Profile), sheet.Strategy().BlowupOver);

        Assert.NotEmpty(played);
        foreach (var p in played)
        {
            double gap = Math.Abs(p.Aim.Expected - p.Expected);
            Assert.True(gap <= 0.10, $"line {p.Letter} ({p.Club}, aim {p.Aim.Offset.Lat:0}): sweep {p.Aim.Expected:0.00}, play-out {p.Expected:0.00}");
            Assert.True(p.Aim.Share(HoleSim.Ground.Scrub) < 0.5, $"line {p.Letter} finishes {p.Aim.Share(HoleSim.Ground.Scrub):0%} in scrub");
        }
    }

    /// <summary>
    /// 6.3.3: a shot at a target out of reach (a play-out off the heat map aims at the pin) spreads like the longest
    /// shot the lie allows. Spread by the target's distance, a play-out from scrub 300 yds out went backwards, aimed
    /// further each shot and left the course, its value NaN: Strategy's "Grade every condition" crash on terrain-on
    /// holes in the game's H wind.
    /// </summary>
    [Fact]
    public void An_out_of_reach_shot_spreads_like_the_longest_it_can_hit()
    {
        var c = StrategyFixtures.ScrubLeft();
        var from = new FramePoint(-60, 200);
        Assert.Equal(HoleSim.Ground.Scrub, c.Grid.At(from));
        double reach = c.Golfer.MaxFrom(HoleSim.Ground.Scrub, false);
        var far = new FramePoint(0, 1500);
        foreach (var (dd, sd) in ShotDraws.For(5, 300))
        {
            var a = ShotEngine.Shoot(c, from, far, 1, dd, sd, value: false);
            Assert.True(a.Landing.DistanceTo(from) < reach * 2, $"landed {a.Landing.DistanceTo(from):0} yds from a {reach:0}-yd lie");
            Assert.True(a.Landing.Along > from.Along - reach, $"landed {from.Along - a.Landing.Along:0} yds behind the ball");
        }
        // Out of reach, the spread no longer depends on how far past reach the target is.
        var (dd0, sd0) = ShotDraws.For(5, 1)[0];
        var x = ShotEngine.Shoot(c, from, far, 1, dd0, sd0, value: false);
        var y = ShotEngine.Shoot(c, from, new FramePoint(0, 900), 1, dd0, sd0, value: false);
        Assert.Equal(x.Landing.DistanceTo(from), y.Landing.DistanceTo(from), 6);
    }

    /// <summary>6.3: every finish in one cell reads one value, and two maps of the same hole give the same values.</summary>
    [Fact]
    public void Played_on_values_are_fixed_per_cell()
    {
        var c = StrategyFixtures.ScrubLeft();
        var a = new PlayOnMap(c, 1, 300); var b = new PlayOnMap(c, 1, 300);
        var p = new FramePoint(-58, 251); var q = new FramePoint(-56.5, 254);   // the same 5-yd cell
        Assert.Equal(HoleSim.Ground.Scrub, c.Grid.At(p));
        Assert.Equal(a.At(p, HoleSim.Ground.Scrub), a.At(q, HoleSim.Ground.Scrub));
        Assert.Equal(a.At(p, HoleSim.Ground.Scrub), b.At(p, HoleSim.Ground.Scrub));
        Assert.Equal(1, a.CellsPlayed);
        Assert.False(PlayOnMap.MapValued(ValuedBy.Hazard));
        Assert.True(PlayOnMap.MapValued(ValuedBy.HeatMap));
        Assert.True(ShotValue.Covered(ValuedBy.PlayedOn));
    }
}

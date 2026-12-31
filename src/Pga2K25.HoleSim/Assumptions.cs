using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;

namespace Pga2K25.HoleSim;

/// <summary>Where a value came from. PLACEHOLDER values must look different everywhere they appear.</summary>
public enum SourceTag { File, Measured, Prior, Alex, Placeholder }

public enum RowKind { Number, Numbers, Choice, Text }

public sealed class AssumptionRow
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public required string Id { get; init; }
    public required string Group { get; init; }
    public required string Label { get; init; }
    public required RowKind Kind { get; init; }
    public required string Value { get; set; }
    public string Unit { get; init; } = "";
    public IReadOnlyList<string> Options { get; init; } = [];
    public required SourceTag Source { get; set; }
    public string Note { get; set; } = "";
    public string Date { get; init; } = "";
    public required string DefaultValue { get; init; }
    public required SourceTag DefaultSource { get; init; }

    /// <summary>When this value was last confirmed in an earlier session (shown beside a prefilled row).</summary>
    public DateTime? PriorConfirmed { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public bool Confirmed => ConfirmedAt is not null;

    /// <summary>True when the row's value is unvalidated, whether it came straight from the defaults or was reused.</summary>
    public bool IsPlaceholder => Source == SourceTag.Placeholder;
    public bool Editable => Kind != RowKind.Text && Source != SourceTag.File;

    public double Number => double.Parse(Value, Inv);
    public double[] Numbers => Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(v => double.Parse(v, Inv)).ToArray();

    public static string Tag(SourceTag s) => s switch
    {
        SourceTag.File => "FILE", SourceTag.Measured => "MEASURED", SourceTag.Prior => "PRIOR", SourceTag.Alex => "ALEX", _ => "PLACEHOLDER",
    };

    /// <summary>Sets an edited value (tagged ALEX and confirmed) or explains why it can't be read.</summary>
    public string? TrySet(string text, DateTime now)
    {
        text = text.Trim();
        switch (Kind)
        {
            case RowKind.Number:
                if (!double.TryParse(text, NumberStyles.Float, Inv, out var v)) return $"\"{text}\" isn't a number.";
                text = v.ToString("0.###", Inv); break;
            case RowKind.Numbers:
                var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                int want = Numbers.Length;
                if (parts.Length != want || parts.Any(p => !double.TryParse(p, NumberStyles.Float, Inv, out _)))
                    return $"Enter {want} numbers separated by commas ({Unit}).";
                text = string.Join(", ", parts.Select(p => double.Parse(p, Inv).ToString("0.###", Inv))); break;
            case RowKind.Choice:
                var match = Options.FirstOrDefault(o => o.Equals(text, StringComparison.OrdinalIgnoreCase));
                if (match is null) return $"Choose one of: {string.Join(", ", Options)}.";
                text = match; break;
            default:
                return "This row can't be edited here.";
        }
        if (text != Value)
        {
            Value = text; Source = SourceTag.Alex;
            Note = $"Your value this session; the default is {DefaultValue} ({Tag(DefaultSource)}).";
        }
        ConfirmedAt = now;
        return null;
    }
}

/// <summary>
/// The session's assumption sheet. Every row needs a confirm or an edit before a run. A value saved from an earlier
/// session may prefill a row, shown with when it was last confirmed, but never skips the confirmation.
/// </summary>
public sealed class AssumptionSheet
{
    public const string CourseGroup = "Course settings";

    public List<AssumptionRow> Rows { get; } = [];
    public string DefaultsUpdated { get; private set; } = "";

    public IEnumerable<string> Groups => Rows.Select(r => r.Group).Distinct();
    public bool AllConfirmed => Rows.All(r => r.Confirmed);
    public int ConfirmedCount => Rows.Count(r => r.Confirmed);
    public AssumptionRow this[string id] => Rows.First(r => r.Id == id);

    /// <summary>The shipped defaults, prefilled from <paramref name="priorsPath"/> when it exists.</summary>
    public static AssumptionSheet Load(string? priorsPath = null)
    {
        using var s = typeof(AssumptionSheet).Assembly.GetManifestResourceStream("holesim.assumptions.json")
            ?? throw new InvalidOperationException("assumptions.json isn't embedded.");
        var root = JsonNode.Parse(s)!.AsObject();
        var sheet = new AssumptionSheet { DefaultsUpdated = (string?)root["updated"] ?? "" };
        foreach (var n in root["rows"]!.AsArray())
        {
            var o = n!.AsObject();
            var src = ParseTag((string)o["source"]!);
            var value = (string)o["value"]!;
            sheet.Rows.Add(new AssumptionRow
            {
                Id = (string)o["id"]!, Group = (string)o["group"]!, Label = (string)o["label"]!,
                Kind = Enum.Parse<RowKind>((string)o["kind"]!, true), Value = value, DefaultValue = value,
                Unit = (string?)o["unit"] ?? "", Options = o["options"]?.AsArray().Select(x => (string)x!).ToList() ?? [],
                Source = src, DefaultSource = src, Note = (string?)o["note"] ?? "", Date = (string?)o["date"] ?? "",
            });
        }
        if (priorsPath is not null && File.Exists(priorsPath)) sheet.ApplyPriors(priorsPath);
        return sheet;
    }

    static SourceTag ParseTag(string s) => s.ToUpperInvariant() switch
    {
        "FILE" => SourceTag.File, "MEASURED" => SourceTag.Measured, "PRIOR" => SourceTag.Prior, "ALEX" => SourceTag.Alex, _ => SourceTag.Placeholder,
    };

    void ApplyPriors(string path)
    {
        var root = KeptFile.ReadIfFree(path, t => JsonNode.Parse(t) as JsonObject);
        if (root?["rows"] is not JsonObject rows) return;
        foreach (var r in Rows)
        {
            if (rows[r.Id] is not JsonObject p) continue;
            var value = (string?)p["value"];
            DateTime? at = DateTime.TryParse((string?)p["confirmedAt"], Inv, DateTimeStyles.RoundtripKind, out var d) ? d : null;
            r.PriorConfirmed = at;
            if (value is null || value == r.DefaultValue || r.Kind == RowKind.Text) continue;
            // A default confirmed as it stood was never your number: a newer default replaces it. So is a list that no longer fits its row.
            if ((string?)p["source"] == AssumptionRow.Tag(SourceTag.Placeholder)) continue;
            if (r.Kind == RowKind.Numbers && value.Count(c => c == ',') != r.DefaultValue.Count(c => c == ',')) continue;
            if (r.Kind == RowKind.Choice && !r.Options.Contains(value)) continue;
            r.Value = value;
            r.Source = SourceTag.Prior;
            r.Note = $"Your value from {at:d MMM yyyy}; the default is {r.DefaultValue} ({AssumptionRow.Tag(r.DefaultSource)}). " + r.Note;
        }
    }

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Saves the confirmed values so the next session can prefill them (course settings aren't kept: they come from the file).</summary>
    public void SavePriors(string path)
    {
        var rows = new JsonObject();
        foreach (var r in Rows.Where(r => r.Confirmed && r.Group != CourseGroup))
            rows[r.Id] = new JsonObject { ["value"] = r.Value, ["source"] = AssumptionRow.Tag(r.Source), ["confirmedAt"] = r.ConfirmedAt!.Value.ToString("o", Inv) };
        KeptFile.Write(path, new JsonObject { ["version"] = 1, ["rows"] = rows }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Replaces the course-settings rows with the file's values. Rows whose value changed need confirming again.</summary>
    public void SetCourseSettings(HoleModel model)
    {
        var old = Rows.Where(r => r.Group == CourseGroup).ToDictionary(r => r.Id);
        Rows.RemoveAll(r => r.Group == CourseGroup);
        foreach (var s in model.Settings)
        {
            string id = "course." + s.Key, value = s.Text;
            string note = CourseConditions.IsUsed(s.Key)
                ? "Used: moves the ground's bounce and roll from the middle of the slider by the Ground rows' firmness and speed shares (PLACEHOLDER until measured)."
                : "Shown as set in the file. How it maps to ball behaviour in the game is unknown, so the model doesn't use it yet.";
            var tag = SourceTag.File;
            if (s.Key == "greenSpeed" && Stimp(s.Value) is { } st)
            {
                value = $"{s.Text} → about Stimp {st:0.0}";
                note = "Stimp from your two-point line (0.97 = 10.9, 0.905 = 10.1). Not used by the model yet.";
                tag = SourceTag.Alex;
            }
            var row = new AssumptionRow
            {
                Id = id, Group = CourseGroup, Label = s.Key, Kind = RowKind.Text, Value = value, DefaultValue = value,
                Source = tag, DefaultSource = tag, Note = note,
            };
            if (old.TryGetValue(id, out var o) && o.Value == value) row.ConfirmedAt = o.ConfirmedAt;
            Rows.Add(row);
        }
    }

    /// <summary>The game's Stimp reading for a greenSpeed setting, on Alex's two-point line (as Publish readiness uses it).</summary>
    public static double? Stimp(double greenSpeed) => greenSpeed < 0 ? null : 10.9 + (greenSpeed - 0.97) * (0.8 / 0.065);

    public void Confirm(string id, DateTime now) { var r = this[id]; r.ConfirmedAt ??= now; }
    public void ConfirmGroup(string group, DateTime now) { foreach (var r in Rows.Where(r => r.Group == group)) r.ConfirmedAt ??= now; }

    /// <summary>
    /// Confirms every row not yet confirmed, as its value stands (no value changes), and returns the rows this call
    /// confirmed so <see cref="Unconfirm"/> can take back exactly those.
    /// </summary>
    public IReadOnlyList<AssumptionRow> ConfirmAll(DateTime now)
    {
        var fresh = Rows.Where(r => !r.Confirmed).ToList();
        foreach (var r in fresh) r.ConfirmedAt = now;
        return fresh;
    }

    /// <summary>Takes back a <see cref="ConfirmAll"/>: those rows are unconfirmed again, values untouched.</summary>
    public void Unconfirm(IEnumerable<AssumptionRow> rows) { foreach (var r in rows) r.ConfirmedAt = null; }

    /// <summary>Ids of placeholder rows, for the "depends on" note on each result.</summary>
    public IReadOnlyList<AssumptionRow> Placeholders => Rows.Where(r => r.IsPlaceholder).ToList();

    /// <summary>Rows only a terrain run uses: the smoothing candidate, slope roll and the carry change for height.</summary>
    static readonly HashSet<string> TerrainOnly = ["terrain.smoothing", "ground.slope", "ground.elevationCarry"];

    /// <summary>
    /// The placeholder rows a tee-shot run actually leans on: the chosen player's rows only (a Power Drive run doesn't
    /// use the Normal player's carry), the ground and scoring rows, and the terrain rows only when the run used terrain.
    /// </summary>
    public IReadOnlyList<AssumptionRow> PlaceholdersFor(string playerId, bool terrain, bool wind = false) => Rows.Where(r =>
        r.IsPlaceholder
        && (r.Group == "Player" ? r.Id.StartsWith($"player.{playerId}.") && !r.Id.EndsWith("3wood") && !r.Id.EndsWith("5iron") && !r.Id.Contains(".bag.") : r.Group is "Ground" or "Scoring" || (wind && r.Group == "Wind" && r.Id != "wind.judge" && r.Id != "wind.readings"))
        && (terrain || !TerrainOnly.Contains(r.Id))).ToList();

    // Typed views for the engine.

    /// <summary>The Strategy rows (5.3): blow-up, the shot-type thresholds, the coupling finding and heat coverage. Percentages as fractions.</summary>
    public StrategySettings Strategy() => new()
    {
        BlowupOver = this["strategy.blowup.over"].Number, OpenHazardMax = this["strategy.open.hazardMax"].Number / 100,
        HeroicRho = this["strategy.heroic.rho"].Number, HeroicMinSpan = this["strategy.heroic.minSpan"].Number,
        DetourMinLines = (int)Math.Round(this["strategy.detour.minLines"].Number), CouplingFindingMin = this["strategy.coupling.findingMin"].Number,
        HeatCoverageMin = this["strategy.heatCoverageMin"].Number / 100,
    };

    /// <summary>The Sheet rows (5.3): the strategy sheet's side zones, decisions, wind-shift note and landing-zone fallback. Percentages as fractions.</summary>
    public SheetSettings Sheet() => new()
    {
        SideZoneMin = this["sheet.sideZoneMin"].Number, SideZoneMerge = this["sheet.sideZoneMerge"].Number / 100,
        DecisionMin = this["sheet.decisionMin"].Number, WindShiftMin = this["sheet.windShiftMin"].Number,
        ZoneMinSamples = (int)Math.Round(this["sheet.zoneMinSamples"].Number),
    };

    /// <summary>The Sightlines rows: eye above the tee and flag top above the cup.</summary>
    public SightlineSettings Sightline() => new() { EyeFeet = this["sight.eye"].Number, FlagFeet = this["sight.flag"].Number };

    public PlayerProfile Profile(string id) => id switch
    {
        "power" => new PlayerProfile("power", "Power Drive", this["player.power.carry"].Number, this["player.power.carrySd"].Number, this["player.power.sideSd"].Number)
            { RollShare = RollShare("power", 0) },
        _ => new PlayerProfile("normal", "Normal", this["player.normal.carry"].Number, this["player.normal.carrySd"].Number, this["player.normal.sideSd"].Number)
            { RollShare = RollShare("normal", 0), ShortShare = this["player.normal.short"].Number },
    };

    /// <summary>
    /// A tee club's roll (the roll rows: driver, 3-wood, 5-iron, in yards on a plain flat fairway) as a share of what the
    /// shipped ground rows give a ball at the driver landing speed. Editing the ground rows still moves every club.
    /// </summary>
    double RollShare(string playerId, int club)
    {
        double[] f = this["ground.fairway"].DefaultValue.Split(',').Select(v => double.Parse(v, Inv)).ToArray();
        double v = double.Parse(this["ground.landingSpeed"].DefaultValue, Inv) * f[2];
        double plain = Math.Round((f[1] + v * v / (2 * f[0] * GreenPhysics.Gravity)) / HoleFrame.Yard);   // 31 yds
        return Math.Max(0, this[$"player.{playerId}.roll"].Numbers[club]) / plain;
    }

    /// <summary>
    /// The golfer who plays a player's shots after the tee: Power Drive is the golfer fitted to the baseline; Normal keeps
    /// its putting and recovery play but has its own misses for every club, its own rough and its own reach.
    /// </summary>
    public GolferParams GolferFor(string playerId, GolferParams fitted)
    {
        if (playerId == "power") return fitted;
        double[] Row(string id) => this["player.normal.bag." + id].Numbers;
        var edge = Row("edge"); var chips = Row("chips");
        return fitted with
        {
            MaxCarry = Reach(playerId), RoughMult = this["player.normal.bag.rough"].Number,
            Misses = new MissPattern(Row("carry"), Row("side"), Row("short"), Row("long"), edge[0], edge[1], edge[2], chips[0], chips[1]),
        };
    }

    /// <summary>The rows <see cref="GolferFor"/> reads, as text: contexts built for a player are kept by it.</summary>
    public string GolferKey(string playerId) => playerId == "power" ? "power"
        : string.Join("|", Rows.Where(r => r.Id.StartsWith("player.normal.bag.") || r.Id == "player.normal.reach").Select(r => r.Value));

    /// <summary>The clubs line grading tries from the tee: the player's driver, then the 3-wood and 5-iron lay-ups (placeholder rows).</summary>
    public IReadOnlyList<(string Club, PlayerProfile Profile)> TeeClubs(string playerId)
    {
        var p = Profile(playerId);
        PlayerProfile Club(string club, int roll)
        {
            var v = this[$"player.{p.Id}.{club}"].Numbers;
            return p with { Carry = v[0], CarrySd = v[1], SideSd = v[2], RollShare = RollShare(p.Id, roll), Driver = false };
        }
        return [("Driver", p), ("3-wood", Club("3wood", 1)), ("5-iron", Club("5iron", 2))];
    }

    /// <summary>Ground rules for a run. The green's rolling friction comes from the Stimp reading (<see cref="GreenPhysics"/>).</summary>
    public GroundTable GroundRules(double greenFriction = 0.0545)
    {
        GroundParams P(string id) { var v = this[id].Numbers; return new GroundParams(v[0], v[1], v[2]); }
        var heavy = P("ground.heavy");
        var bounce = this["ground.greenBounce"].Numbers;
        return new GroundTable(this["ground.landingSpeed"].Number, new Dictionary<Ground, GroundParams>
        {
            [HoleSim.Ground.Native] = heavy, [HoleSim.Ground.HeavyRough] = heavy, [HoleSim.Ground.Rough] = P("ground.rough"),
            [HoleSim.Ground.Fairway] = P("ground.fairway"), [HoleSim.Ground.Green] = new GroundParams(greenFriction, bounce[0], bounce[1]),
        });
    }

    /// <summary>What stops a ball in the air (the Flight rows).</summary>
    public FlightRule Flight()
    {
        var c = this["flight.crown"].Numbers;
        return new FlightRule(this["flight.trees"].Value == "Yes", this["flight.ground"].Value == "Yes", c[0] / 100, c[1] / 100);
    }

    /// <summary>
    /// Ground rules with the course's firmness and speed sliders applied, and the first bounce's sideways kick
    /// (<see cref="ConditionEffect"/>). The golfer fit uses the plain rules (<see cref="GroundRules(double)"/>), so the
    /// fitted golfer doesn't change with a course's sliders.
    /// </summary>
    public GroundTable GroundRules(double greenFriction, HoleModel? course) => GroundRules(greenFriction, course?.Settings);

    /// <summary>The same, from the course's settings as the hole model carries them (null = the plain rules).</summary>
    public GroundTable GroundRules(double greenFriction, IReadOnlyList<CourseSetting>? course)
    {
        // The golfer fit's plain rules carry no flight rule: its calibration hole has nothing to fly over.
        var plain = GroundRules(greenFriction);
        if (course is null) return plain;
        plain = plain with { Flight = Flight() };
        var effect = ConditionEffect();
        return plain with
        {
            ByGround = plain.ByGround.ToDictionary(kv => kv.Key, kv =>
            {
                var (f, sp) = CourseConditions.Keys(kv.Key);
                return effect.Apply(kv.Value, CourseConditions.Slider(course, f), CourseConditions.Slider(course, sp));
            }),
        };
    }

    /// <summary>How the firmness and speed sliders move the ground rules (the Ground rows).</summary>
    public ConditionEffect ConditionEffect()
    {
        var f = this["ground.firmness"].Numbers;
        return new ConditionEffect { HopShare = f[0], KeptShare = f[1], SpeedShare = this["ground.speed"].Number, KickDegrees = this["ground.kick"].Number };
    }

    public PuttingSettings Putting() => new()
    {
        CaptureSpeed = this["greens.capture"].Number, PastM = this["greens.past"].Number, StaticFactor = this["greens.static"].Number,
    };

    /// <summary>The player's longest shot off the fairway (carry and roll), for the par 5 second shot.</summary>
    public double Reach(string playerId) => this[playerId == "power" ? "player.power.reach" : "player.normal.reach"].Number;

    public ShotRules ShotRules()
    {
        var r = this["approach.release"].Numbers;
        var l = this["lie.slope"].Numbers;
        return new ShotRules
        {
            ReleasePct = r[0], ReleaseMin = r[1], ReleaseMax = r[2], ChipShare = this["approach.chipShare"].Number, YardsPerFootRise = this["approach.heightCarry"].Number,
            SlopeSpread = l[0], SlopeCarry = l[1], SlopePull = l[2], SlopeJudgeSd = l[3] / 100,
        };
    }

    /// <summary>Where the golfer fit starts from, with the values the anchors can't fit.</summary>
    public GolferParams GolferStart()
    {
        var d = this["approach.drive"].Numbers; var g = new GolferParams();
        return g with { SidePct = g.DistPct * this["approach.sideShare"].Number, HeavyMult = this["approach.heavyMult"].Number, TourDriveCarrySd = d[0], TourDriveSideSd = d[1] };
    }

    /// <summary>How far the wind moves a shot (the Wind rows, entered as percentages).</summary>
    public WindEffect WindEffect()
    {
        var curve = this["wind.curve"].Numbers; var low = this["wind.low"].Numbers;
        var e = new WindEffect
        {
            HeadPerMph = this["wind.head"].Number / 100, TailPerMph = this["wind.tail"].Number / 100,
            CrossPerMph = this["wind.cross"].Number / 100, ClubCrossPerMph = this["wind.crossClubs"].Number / 100, JudgeSd = this["wind.judge"].Number / 100,
            Exponent = curve[0], RefMph = curve[1], ShortYards = low[0], ShortShare = low[1],
        };
        return WindFit() is { } fit ? e with { HeadPerMph = fit.HeadPerMph, Exponent = fit.Exponent } : e;
    }

    /// <summary>
    /// The head-wind rate and curve fitted from the playtest readings (carry lost at the game's L, M, H and VH, at the
    /// "wind.game" speeds), or null until at least two readings are entered (0 = not read).
    /// </summary>
    public (double HeadPerMph, double Exponent)? WindFit()
    {
        var lost = this["wind.readings"].Numbers; var mph = this["wind.game"].Numbers;
        var pairs = Enumerable.Range(0, Math.Min(lost.Length, mph.Length)).Where(i => lost[i] > 0 && mph[i] > 0).Select(i => (mph[i], lost[i] / 100)).ToList();
        return HoleSim.WindEffect.FitHead(pairs, this["wind.curve"].Numbers[1]);
    }

    /// <summary>The game's wind strength names, lightest first.</summary>
    public static readonly string[] GameStrengths = ["L", "M", "H", "VH"];

    /// <summary>Mph for one of the game's wind strengths (the "wind.game" row).</summary>
    public double GameWindMph(string strength) => this["wind.game"].Numbers[Math.Max(0, Array.IndexOf(GameStrengths, strength.ToUpperInvariant()))];

    public LieMap Lies() => new(
        Enum.Parse<Lie>(this["lie.native"].Value, true), Enum.Parse<Lie>(this["lie.heavyRough"].Value, true),
        Enum.Parse<Lie>(this["lie.scrub"].Value, true), (int)Math.Round(this["lie.waterPenalty"].Number));

    public string BaselineId => this["scoring.baseline"].Value;
}

/// <summary>The Sheet group's values (all PLACEHOLDER rows until confirmed): see <see cref="AssumptionSheet.Sheet"/>.</summary>
public sealed record SheetSettings
{
    public double SideZoneMin { get; init; } = 0.10;
    public double SideZoneMerge { get; init; } = 0.5;
    public double DecisionMin { get; init; } = 0.10;
    public double WindShiftMin { get; init; } = 15;
    public int ZoneMinSamples { get; init; } = 150;
}

/// <summary>The Strategy group's values (all PLACEHOLDER rows until confirmed): see <see cref="AssumptionSheet.Strategy"/>.</summary>
public sealed record StrategySettings
{
    public double BlowupOver { get; init; } = 2;
    public double OpenHazardMax { get; init; } = 0.03;
    public double HeroicRho { get; init; } = 0.6;
    public double HeroicMinSpan { get; init; } = 10;
    public int DetourMinLines { get; init; } = 2;
    public double CouplingFindingMin { get; init; } = 0.10;
    public double HeatCoverageMin { get; init; } = 0.80;
}

using System.Globalization;
using Pga2K25.CourseCard;
using Pga2K25.CourseFormat;
using Pga2K25.Estimate;
using Pga2K25.GreensBook;
using Pga2K25.HoleIllustrations;
using Pga2K25.Maps;
using Pga2K25.Readiness;
using Pga2K25.TeeView;
using Pga2K25.TerrainMap;
using Pga2K25.View3D;
using Pga2K25.YardageBook;

const string Usage = """
    pga2k25 info <file.course>
    pga2k25 greensbook <file.course> [-o <dir>] [--studies] [--pdf] [--no-sheet] [--mono]
                       [--holes 1,2,3] [--hardness 0.85] [--blur 1.0] [--bunker-depths] [--credit "NAME"]
                       [--3d] [--3d-sheet] [--html3d] [--exaggeration 1|3|5|8|12] [--colour elevation|slope]
                       [--slope-colours green-red|cream-plum]
    pga2k25 yardage <file.course> [-o <dir>] [--holes 1,2] [--png] [--no-pdf]
                    [--verbose] [--credit "NAME"] [--green-3d] [--pin-arcs]
                    [--pocket] [--slope-colours green-red|cream-plum]
      default output: one PDF workbook, a portrait 4.25 x 11 in page per hole
      --png       also write a 1275 x 3300 px PNG per hole
      --green-3d  a card on each page with the green in 3D (from the approach, heights x5), in the
                  map corner that keeps clearest of the hole
      --pin-arcs  distance arcs from the pin across the hole (100-300 yds every 50) in place of the
                  circles from the green centre
    pga2k25 coursebook <file.course> [-o <dir>] [--credit "NAME"] [--tee N]
      writes "<course> - Course Book.md" (meta, scorecard, per-hole facts, notes, Strategy verdicts, data-quality
      notes) and "<course> - Hole Facts.json"; reads Holes.json, Place.json and Hole Sim/strategy types.json in <dir>
      --tee N     write the notes out for tee set N (1 = shortest); default the back tee
    pga2k25 illustrations <file.course> [-o <dir>] [--holes 1,4,11] [--png] [--no-pdf] [--waste]
                          [--credit "NAME"] [--year 2026] [--look watercolour|coore|fried-egg|charcoal|engraved|raynor|field-guide|oblique|trent-jones|stone-eagle|shackelford|hazards-book] [--raynor-font architects|caveat] [--template N=NAME] [--verbose]
      hole illustrations: one watercolour-and-ink plate per hole, 8.5 x 11 in portrait
      ("<course> - Hole Illustrations.pdf"), after the hole plates of Jim Ryan, illustrated
      by Tyler J. Rae; the ruler
      is fitted to each hole (back-tee yards + 30, up to the next 50)
      --png       also write a 2550 x 3300 px PNG per hole
      --waste     also draw surface-15 waste areas (big sand over 1,500 sq yd always reads as waste)
    pga2k25 terrain <file.course> [-o <dir>] [--full-plot|--buildable] [--margin 150] [--interval 5] [--index 5]
                    [--shading relief|slope|none] [--ppm 4] [--cell 1.0] [--grid 100] [--no-features]
                    [--hardness 0.85] [--large-hardness 0.3] [--bunker-depths] [--sun-light] [--smooth 0] [--sea-level <m>] [--no-water]
                    [--water-footprints] [--pdf [--print-dpi 250]] [--holes 7,12|all [--sheet-grid 50] [--sheet-side 75] [--green-inset 50] [--no-pdf] [--no-png]]
      --holes     instead, one 8.5 x 11 in terrain sketch sheet per hole, oriented like the
                  yardage book (PNGs at 300 dpi + one PDF): a strip 75 yd past the route's
                  widest point each side (--sheet-side 75), the hole design notes beside it,
                  under a green detail: a square round the green (--green-inset 50 yd, 0 for
                  none) contoured every foot
                    [--no-summits] [--credit "NAME"]
                    [--planting | --planting-layers trees,bushes,grass,flowers,walls] [--trees-one-colour]
      --planting  draw what was planted in the designer (trees, bushes, grass, flowers, walls);
                  hole sheets leave flowers off. Vegetation the game adds by itself isn't shown.
      one north-up PNG of the plot: contours, relief or slope shading, lettered grid and
      the routing as sticks and dots ("<course> - Terrain Map.png")
      --interval  contour interval in feet (default: smallest of 1/2/5/10… that fits)
      --ppm       output pixels per metre of ground (default 4)
      --pdf       also write "<course> - Terrain Map.pdf", the same sheet with vector contours and
                  text; the page is the PNG at --print-dpi (default 250)
    pga2k25 sketches <file.course> <scan.pdf|.jpg|.png>... [-o <dir>] [--sheets <built Hole Sheets folder>]
                    [--questions] [--against-built]
      imports scanned hole sheets with pencil sketching: finds each page's hole by matching it
      against the course's sheets and writes "<course> - Sketches/" (pencil PNG, straightened
      scan and sketches.json, tied to world coordinates) for the Studio's terrain map
      --questions      lists the shapes the import had to guess at, and what it could not find
      --against-built  lists where each sketched hole and the hole as built differ
                       (with either, the scans can be left out to use sheets imported before)
    pga2k25 teeview <file.course> --holes 7,12|all|sheet [-o <dir>] [--tee N] [--from-back N] [--trees 25] [--camera 6] [--back 10]
      what the game's tee camera sees of a hole: its flags, green, fairway, hazards and the
      positions placed in Studio (TeeView.json in <dir>), as a page and as a pencil drawing in
      "<course> - Tee Views/". Uses the hole's imported sketch when there is one, else the hole as built
      --holes sheet  every hole's view on one sheet, with the views from positions A to D where
                  they are placed; --from-back N takes the Nth tee from the back (0 = the back tee)
      --tee N     from tee set N (1 = shortest); default the back tee
      --trees     height in feet assumed for trees on a sketch; --camera and --back place the
                  camera in feet over the ground and behind the marker
    pga2k25 compare <earlier.course> <later.course> [-o <dir>] [--holes 7,12]
      what changed between two saves: ground raised and lowered in feet hole by hole, surfaces,
      tees, pins and planting. Writes the map, and for --holes the hole from above and along its line
    pga2k25 variety <file.course> [-o <dir>] [--with <other.course>]...
      pairs of holes that feel alike ("<course> - Course Variety" as PNG and PDF); --with sets
      other courses beside it, measured the same way
    pga2k25 hole-notes <file.course>
        Prints the hazards and green notes the hole data card writes from the course file.
    pga2k25 cards <file.course> [-o <dir>] [--config course-card.json]
                  [--formats png,pdf,svg] [--dpi 300] [--wind 225] [--ocean WEST|none] [--force]
      compass rose, hole data card, course data card, green size card (when the course has
      drawn greens) and Wind Card (when Place.json has a wind rose) from the course file;
      --wind is used only when there is no wind rose (the rose's prevailing wind always wins);
      ERRORs stop the build unless --force, which draws the cards marked DRAFT with the first
      error (errors are still reported); Studio always builds that way
    pga2k25 difficulty <file.course> [-o <dir>] [--config course-card.json] [--formats png,pdf] [--dpi 300] [--samples 600]
      course difficulty estimate: the hole design simulator's whole-hole play-out on every hole, every pin,
      for Power Drive and Normal from the back tees, on one sheet ("<course> - Course Difficulty"): expected
      scores, round figures, strokes lost by phase, and a difficulty scorecard with a suggested handicap.
      About 8 s a hole
    pga2k25 estimate <file.course> [-o <dir>] [--holes 3,7|all] [--cell 1.0]
      construction estimate: cut/fill against an assumed starting ground (play splines are
      manufactured, everything else natural), hole and course-wide quantities with provenance,
      the roll-up to a total budget, low/likely/high and a fidelity sweep. Writes the report
      ("<course> - Estimate.pdf" + page PNGs) and line items ("<course> - Estimate.json/.csv");
      per-course choices from <dir>/Estimate.json
    pga2k25 readiness <file.course> [--tee-shot 300-350] [--drive 360] [--limits limits.json] [--holes] [--macdonald] [--json report.json]
      publish-readiness checks the course file can answer: scorecard and same-par runs, drivable
      par 4s and the par-5 test (needs --drive, the power-profile test drive in yds), green size
      and landing width against the median, elevation and green relief, corridors, green speed,
      fringe and lighting. Yardages from the back tees. --limits overrides any ReadinessLimits
      value; --holes adds the per-hole table; --macdonald the Macdonald score line by line; --json writes the whole report
    pga2k25 calibrate <file.course> <captures.json> [--hardness 0.85] [--blur 1.0]
    pga2k25 scorecard <file.course> [-o <dir>] [--theme vintage|modern|illustrated|plansheet|modernillustrated|routingplan|portrait|travis|mackenzie|hanse|rgd2|cutten|thompson|night|gallery|record|club|1974|fieldguide|artisan|ocm|hurdzan|strantz|wood|rgd3|coore|sanisidro|homecourseprints|holland|plaque|fairwayframe|hodgemap|both|all, or a comma list] [--title TEXT] [--year N] [--no-coast] [--landscape|--portrait]
                      [--north-up] [--waste] [--raw-bunkers] [--no-paths]
                      [--pdf] [--credit "NAME"] [--subtitle "TEXT"]

      yardage, illustrations, cards and scorecard read tee names, hole names and hand-written hazards and
      green notes from Holes.json in the output folder (the Studio's Holes card)

      default output: one PNG page with every green ("<course> - Greens Book.png")
      --studies   also write a high-res study PNG per green (3300 x 2550 px)
      --pdf       also write a PDF (sheet page + one page per green)
      --mono      black-and-white linework, no slope colour

      calibrate compares modelled elevations with in-game spot labels read off green
      screenshots (see samples/calibration/cassimbo/captures.json for the format)

    pga2k25 holesim <file.course> --hole 8 [--tee T4|4] [--pin 1] [--player power|normal]
                    [--samples 2000] [--seed 7] [--treat 15=native,16=bunker] [--png map.png] [--json run.json]
                    [--wind calm|prevailing|year|NW:16|to:SE:H] [--place <products folder>] [--lines] [--lines-wind] [--lines-png prefix]
                    [--sightlines] [--sightlines-png file.png]
                    [--strategy] [--strategy-sweep] [--strategy-png prefix] [--strategy-json file.json]
                    [--strategy-sheet file.pdf] [--sheet-png] [--sheet-json file.json] [--fe-sheet file.pdf] [--credit "NAME"]
                    [--strategy-pictures <folder>]
                    [--playthrough file.html] [--playthrough-json file.json] [--playthrough-mp4 file.mp4]
      hole design simulator, one hole: the read-back (par, yards, aim marker, widths, green,
      pins, hazards near the line, unknown surfaces) and a geometry-only tee-shot sweep over
      aims right (+) / left (-) of the game's aim marker, valued with strokes gained against
      the shipped baseline. Uses the shipped assumption defaults (mostly PLACEHOLDER); the
      Studio section asks you to confirm each one. --treat says how unknown surface ids play
      (native, heavy, rough, fairway, bunker, scrub, ignore)
      --green builds the putting map for every pin (expected putts from each spot on the green, from a
      putting model fitted to the baseline's green rows); --green-png file.png also draws the chosen pin's map
      --approach fits the simulated golfer to the baseline's rows off the green (cached in AppData) and
      plays 600 shots at the green: --from 153[,side] (yds to the pin, yds right of the line) or
      --from tee (a par 3), --aim best|pin|centre|right,long or --aim-distance yds; --approach-png
      file.png draws where they finish
      --heat [--heat-png file.png] maps expected strokes from every spot within reach to --pin, each with its
      best aim, and compares spots the same distance away; --angles finds the ideal direction into the pin;
      --tee-shots plays a par 3 from every tee; --leave-png file.png draws expected strokes by where a shot
      finishes round the green, with the ideal-angle spokes
      --second-shot [--second-png file.png] plays a par 5 second shot from the best drive's typical finish
      (or --from yds[,side]): going for the green with the player's longest club against laying up to every
      fairway spot in reach, each valued by the third shot it leaves
      --whole plays every pin tee to cup for --player (strokes gained by phase); --experiments plays design
      changes (landing zone 5 yds wider or narrower, hazards near play taken out) against the hole as it is
      --wind plays every shot in a wind: prevailing (the wind rose's busiest direction at its usual speed),
      year (each shot draws its own wind from the rose, by how often it blows), NW:16 (from a direction,
      mph) or to:SE:H (the game's way: blowing toward a direction, at L, M, H, VH or mph).
      The rose comes from Place.json in --place (the course's products folder); without one only a
      direction and mph work. The push per mph is a PLACEHOLDER (the Wind assumption rows)
      --lines grades the hole's strategy: every club and aim from the tee (driver, 3-wood, 5-iron) and a
      grid of aims for the approach from --from (or the tee on a par 3), each costed in strokes against the
      best play, grouped into lines, banded Best / Good / Questionable / Costly / Big mistake, with the
      single-ideal-line flag. --lines-wind repeats it with the game's wind from its eight directions at H
      --sightlines works out what each tee can see near the line of play on the smoothed replay (unverified
      terrain): the 300-350 fairway (the green on a par 3) as All / Most / Some / None, where the line of play
      drops out of view and which flags show; --sightlines-png file.png draws the chosen tee's hidden ground
    pga2k25 routing <file.course> --list | --report [--routing NAME] [--tee N|NAME] [--pdf out.pdf] [-o <dir>]
                    | --suggest [--must-play 19] [--must-rest 10] [--par 72] [--par-out 36] [--par-in 36]
                      [--first 1] [--last 18] [--turn-within 150] [--max-walk 250] [--max-run 2] [--results 5]
      Routing Lab: the course's holes as a pool, played in other orders. --list shows the saved
      routings (Studio's AppData, never the course file); --report gives a routing's scorecard,
      walks (straight lines, green to next back tee), turn, clubhouse distances and same-par runs
      to review, and its exposure (tee shots into a low sun, wind, crossing lines of play and
      walks, crowded corridors), and --pdf writes the routing card; --suggest searches for orders
      that meet the constraints, best first. -o is the products folder, for the Holes card's tee
      names and the Place card's latitude and wind rose
    pga2k25 view3d <file.course> [-o <dir>] [--margin 200] [--full-plot] [--grid 1400] [--texture 4096]
                   [--plants 60000] [--cell 1.0] [--bunker-depths]
      3D view (first look): one self-contained page, "<course> - 3D View.html", with the replayed ground,
      the drawn surfaces draped over it, water, planted trees and bushes, and a view down every hole
    pga2k25 overhead <file.course> --holes 6-9 [--tee N|NAME] [--pin 1] [--player power|normal] [--samples 1500]
                   [-o out.html] [--mp4 out.mp4] [--phone] [--way A|B] [--place <products folder>] [--credit "NAME"]
      Overhead playthrough: a hole (6), a run (6-9) or a list (6,8,12) played from straight above on a
      topographic map in the Field Guide style, each hole along the lines the hole design simulator
      grades from the tee (calm air), with a height profile that follows the ball. Writes one
      self-contained page, "<course> - Overhead playthrough, holes 6-9.html"; --mp4 also films it with
      Microsoft Edge at 1920 x 1080, or 1080 x 1920 with --phone. --way picks the line filmed (a hole with
      one line plays that). --place reads the Holes card's names and tee names
    pga2k25 holesim-terrain <file.course> --holes 11,3,4 [--smooth 8] [--readings 10] [--fit-length 25]
      terrain study for the hole design simulator, on a course whose distance markers carry the
      game's ground height (Sangoma): the brush replay and the replay smoothed outside greens,
      each alone and with a correction fitted to the markers nearest the suggested MEASURE spots
      and tested on every other marker; gate band and fairway slope spread per candidate

    """;

if (args.Length < 2) { Console.Error.WriteLine(Usage); return 2; }

try
{
    switch (args[0])
    {
        case "info": return Info(args[1]);
        case "greensbook": return GreensBook(args[1], args[2..]);
        case "scorecard": return Scorecard(args[1], args[2..]);
        case "yardage": return Yardage(args[1], args[2..]);
        case "coursebook": return CourseBook(args[1], args[2..]);
        case "illustrations": return Illustrations(args[1], args[2..]);
        case "terrain": return Terrain(args[1], args[2..]);
        case "cards": return Cards(args[1], args[2..]);
        case "difficulty": return Difficulty(args[1], args[2..]);
        case "hole-notes": return HoleNotesCommand(args[1]);
        case "sketches": return Sketches(args[1], args[2..]);
        case "compare" when args.Length >= 3: return Compare(args[1], args[2], args[3..]);
        case "variety": return Variety(args[1], args[2..]);
        case "teeview": return TeeView(args[1], args[2..]);
        case "estimate": return Estimate(args[1], args[2..]);
        case "readiness": return Readiness(args[1], args[2..]);
        case "calibrate" when args.Length >= 3: return Calibrate(args[1], args[2], args[3..]);
        case "holesim": return HoleSimCommand(args[1], args[2..]);
        case "holesim-terrain": return HoleSimTerrainCommand(args[1], args[2..]);
        case "overhead": return OverheadCommand(args[1], args[2..]);
        case "view3d": return View3DCommand(args[1], args[2..]);
        case "routing": return RoutingCommand(args[1], args[2..]);
        default: Console.Error.WriteLine(Usage); return 2;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine(Environment.GetEnvironmentVariable("PGA2K25_DEBUG") is null ? $"error: {ex.Message}" : ex.ToString());
    return 1;
}

static int RoutingCommand(string path, string[] rest)
{
    var inv = CultureInfo.InvariantCulture;
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    string mode = "list", routingName = Pga2K25.Routing.CourseRouting.CourseOrderName; string? tee = null, pdf = null, outDir = null;
    var o = new Pga2K25.Routing.SuggestOptions();
    HashSet<int> Ids(string v) => v.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.Parse(x, inv)).ToHashSet();
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "--list": mode = "list"; break;
            case "--report": mode = "report"; break;
            case "--suggest": mode = "suggest"; break;
            case "--routing": routingName = Next(); break;
            case "--tee": tee = Next(); break;
            case "--pdf": pdf = Next(); break;
            case "-o": case "--out": outDir = Next(); break;
            case "--must-play": o = o with { MustPlay = Ids(Next()) }; break;
            case "--must-rest": o = o with { MustRest = Ids(Next()) }; break;
            case "--par": o = o with { ParTotal = int.Parse(Next(), inv) }; break;
            case "--par-out": o = o with { ParOut = int.Parse(Next(), inv) }; break;
            case "--par-in": o = o with { ParIn = int.Parse(Next(), inv) }; break;
            case "--first": o = o with { FirstHole = int.Parse(Next(), inv) }; break;
            case "--last": o = o with { LastHole = int.Parse(Next(), inv) }; break;
            case "--turn-within": o = o with { TurnWithinYards = int.Parse(Next(), inv) }; break;
            case "--max-walk": o = o with { MaxWalkYards = int.Parse(Next(), inv) }; break;
            case "--max-run": o = o with { MaxParRun = int.Parse(Next(), inv) }; break;
            case "--results": o = o with { Results = int.Parse(Next(), inv) }; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    var course = CourseFile.Load(path).ReadModel();
    var pool = Pga2K25.Routing.HolePool.From(course);
    var file = Pga2K25.Routing.RoutingStore.Load(course.Name ?? Path.GetFileNameWithoutExtension(path), path, pool, out bool stale);
    var teeNames = outDir is null ? (IReadOnlyList<string>)[] : CourseHolesFile.Load(outDir).Tees;
    teeNames = TeeSets.Labels(course, teeNames);
    Console.WriteLine($"{course.Name}: {pool.Holes.Count} holes in the pool, {pool.TeeSets} tee sets, routings play {pool.Plays}.");
    if (stale) Console.WriteLine("The course file has changed since these routings were saved; every figure below is from the file as it is now.");

    void Print(Pga2K25.Routing.RoutingReport r)
    {
        Console.WriteLine($"{r.Routing.Name}{(r.Routing.Tag.Length > 0 ? $" ({r.Routing.Tag})" : "")}: par {r.Par}, " +
            string.Join(" / ", Enumerable.Range(0, pool.TeeSets).Reverse().Select(t => $"{(t < teeNames.Count ? teeNames[t] : $"Tee {t + 1}")} {r.YardsTotal[t]:N0}")) +
            (r.Routing.OutOfPlay.Count > 0 ? "; out of play " + string.Join(", ", r.Routing.OutOfPlay.Select(x => $"{Pga2K25.Routing.RoutingMap.Ordinal(x.Id)} ({x.Kind})")) : ""));
        Console.WriteLine("  slot  club  par   yds   walk after");
        foreach (var s in r.Slots) Console.WriteLine($"  {s.Slot,4}  {s.Hole.Id,4}{(s.Moved ? "*" : " ")} {s.Hole.Par,3}  {s.Hole.YardsAt(r.TeeSet),5}   {(s.WalkAfter is { } w ? $"≈{w}" : "")}");
        foreach (var (label, value) in Pga2K25.Routing.RoutingCardExport.Checks(r)) Console.WriteLine($"  {label,-38} {value}");
        if (r.Exposure is { } e)
        {
            Console.WriteLine("  Exposure:");
            foreach (var (label, value) in Pga2K25.Routing.RoutingExposure.Rows(e)) Console.WriteLine($"  {label,-38} {value}");
            Console.WriteLine($"  {Pga2K25.Routing.RoutingExposure.SunNote(e)}");
        }
        Console.WriteLine($"  Clubhouse: {r.Clubhouse.Label}{(r.Clubhouse.Asset is { } a ? $" ({a})" : "")}");
    }

    switch (mode)
    {
        case "list":
            foreach (var r in file.Routings)
            {
                var rep = Pga2K25.Routing.RoutingMetrics.Report(course, pool, r);
                string? problem = r.IsCourseOrder ? null : r.Problem(pool);
                Console.WriteLine($"  {r.Name,-24} par {rep.Par}, {rep.YardsTotal.LastOrDefault():N0} yds, walks ≈{rep.TotalWalk:N0}{(problem is null ? "" : $"  INVALID: {problem}")}");
            }
            Console.WriteLine($"Saved in {Pga2K25.Routing.RoutingStore.PathFor(file.Course)}");
            return 0;
        case "report":
        {
            var r = file.Routings.FirstOrDefault(x => x.Name.Equals(routingName, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"no routing \"{routingName}\" (have: {string.Join(", ", file.Routings.Select(x => x.Name))})");
            int? set = tee is null ? null : int.TryParse(tee, inv, out var t) ? t - 1 : teeNames.ToList().FindIndex(x => x.Equals(tee, StringComparison.OrdinalIgnoreCase)) is var k and >= 0 ? k : throw new ArgumentException($"no tee {tee}");
            // D6: Power's back-tee tee-shot tags from the hole simulator, on the course file as it is now.
            var simTypes = Pga2K25.HoleSim.StrategyTypes.ForCourse(outDir, path);
            var tags = pool.Holes.Select(h => (h.Id, T: simTypes.For(h.Id, "power", Math.Max(0, h.Tees.Count - 1)))).Where(x => x.T is not null)
                .ToDictionary(x => x.Id, x => new Pga2K25.Routing.HoleTypeTag(Pga2K25.HoleSim.HoleShotTypes.Letters(x.T), x.T!.SharedNames));
            var rep = Pga2K25.Routing.RoutingMetrics.Report(course, pool, r, set, Pga2K25.Routing.ExposureInputs.For(course, outDir), id => tags.GetValueOrDefault(id));
            Print(rep);
            if (pdf is not null)
            {
                Pga2K25.Routing.RoutingCardExport.WritePdf(pdf, course.Name ?? "", CourseLayers.From(course), pool, rep, teeNames);
                Console.WriteLine($"Wrote {pdf}");
            }
            return 0;
        }
        default:
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (outDir is not null && CoursePlaces.Load(outDir).Latitude is { } lat) o = o with { Latitude = lat };
            var results = Pga2K25.Routing.SequenceSuggester.Suggest(course, pool, o);
            Console.WriteLine($"{results.Count} suggestion(s) in {sw.Elapsed.TotalSeconds:0.0} s");
            foreach (var s in results)
                Console.WriteLine($"  {string.Join(" ", s.Order)}  pars {s.ParString}  walks ≈{s.Report.TotalWalk:N0}, turn ≈{s.Report.TurnWalk}, longest ≈{s.Report.LongestWalk}" +
                    (s.Report.Runs.Count > 0 ? $", runs {string.Join(" ", s.Report.Runs.Select(x => $"{x.FromSlot}-{x.ToSlot}"))}" : ""));
            return 0;
        }
    }
}

static int View3DCommand(string path, string[] rest)
{
    var options = new View3DOptions();
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    var inv = CultureInfo.InvariantCulture;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--margin": options = options with { Map = options.Map with { MarginMetres = double.Parse(Next(), inv) } }; break;
            case "--full-plot": options = options with { Map = options.Map with { Extent = MapExtent.FullPlot } }; break;
            case "--cell": options = options with { Map = options.Map with { Terrain = options.Map.Terrain with { CellMetres = double.Parse(Next(), inv) } } }; break;
            case "--bunker-depths": options = options with { Map = options.Map with { Terrain = options.Map.Terrain with { BunkerDepths = true } } }; break;
            case "--grid": options = options with { MaxGrid = int.Parse(Next(), inv) }; break;
            case "--texture": options = options with { MaxTexture = int.Parse(Next(), inv) }; break;
            case "--plants": options = options with { MaxPlants = int.Parse(Next(), inv) }; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    View3DBuilder.Build(path, outDir, options, new SyncProgress(Console.WriteLine));
    return 0;
}

static int OverheadCommand(string path, string[] rest)
{
    var inv = CultureInfo.InvariantCulture;
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    string? holesText = null, tee = null, html = null, mp4 = null, placeDir = null; string player = "power", way = "A", credit = ""; int pin = 1, samples = 1500; bool phone = false;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "--hole": case "--holes": holesText = Next(); break;
            case "--tee": tee = Next(); break;
            case "--pin": pin = int.Parse(Next(), inv); break;
            case "--player": player = Next().ToLowerInvariant(); break;
            case "--samples": samples = int.Parse(Next(), inv); break;
            case "--way": way = Next().ToUpperInvariant(); break;
            case "-o": case "--out": html = Next(); break;
            case "--mp4": mp4 = Next(); break;
            case "--phone": phone = true; break;
            case "--place": placeDir = Next(); break;
            case "--credit": credit = Next(); break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    if (holesText is null) throw new ArgumentException("--holes is required: a hole (6), a run (6-9) or a list (6,8,12)");
    if (player is not ("power" or "normal")) throw new ArgumentException("--player is power or normal");
    if (way is not ("A" or "B")) throw new ArgumentException("--way is A or B");
    var stamp = Pga2K25.HoleSim.FileStamp.Read(path);
    var file = CourseFile.Load(path);
    var course = file.ReadModel();
    var names = placeDir is null ? new CourseHoles() : CourseHolesFile.Load(placeDir);
    if (placeDir is not null) course.NotWater = NotWaterMarks.Points(placeDir);
    int? teeIndex = null;
    if (tee is not null)
    {
        var sets = Pga2K25.CourseCard.CourseBookBuilder.TeeChoices(course, names);
        teeIndex = int.TryParse(tee, inv, out int number) ? number - 1 : sets.ToList().FindIndex(t => t.Equals(tee, StringComparison.OrdinalIgnoreCase));
        if (teeIndex < 0 || teeIndex >= sets.Count) throw new ArgumentException($"--tee: the course's tees are {string.Join(", ", sets)}");
    }
    var options = new Pga2K25.Overhead.OverheadOptions
    {
        Holes = Pga2K25.Overhead.OverheadOptions.ParseHoles(holesText), TeeIndex = teeIndex, Pin = pin, Player = player, Names = names, Credit = credit,
        Settings = new Pga2K25.HoleSim.RunSettings { SamplesPerAim = samples },
    };
    var log = new SyncProgress(Console.WriteLine);
    var fitCache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");
    var holes = Pga2K25.Overhead.OverheadPlans.Build(course, file.Description, stamp, Pga2K25.HoleSim.AssumptionSheet.Load(), options, out var skipped, fitFolder: fitCache, progress: log);
    foreach (var (n, why) in skipped) Console.WriteLine($"Hole {n} left out: {why}");
    foreach (var h in holes)
        foreach (var w in h.Ways)
            Console.WriteLine($"Hole {h.Number} {w.Letter}: {Pga2K25.Overhead.OverheadWords.Title(h, w)} · {w.Plan.ScoreName} {w.Plan.Strokes} · {Pga2K25.Overhead.OverheadWords.Text(h, w)}");
    string courseName = string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(path) : course.Name;
    string page = Pga2K25.Overhead.OverheadBuilder.Html(course, courseName, holes, options, log);
    if (html is null) html = mp4 is not null ? Path.ChangeExtension(Path.GetFullPath(mp4), ".html")
        : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $"{courseName} - Overhead playthrough, {Pga2K25.Overhead.OverheadBuilder.HolesText(holes.Select(h => h.Number).ToList())}.html");
    long bytes = Pga2K25.Overhead.OverheadBuilder.Write(html, page);
    Console.WriteLine($"Wrote {html} ({bytes / 1024.0 / 1024:0.0} MB)");
    if (mp4 is null) return 0;
    int last = -1;
    var video = Pga2K25.View3D.PlaythroughVideo.ExportAsync(html, Path.GetFullPath(mp4), phone ? 1080 : 1920, phone ? 1920 : 1080,
        progress: new SyncProgress<Pga2K25.View3D.VideoProgress>(p =>
        {
            int pct = p.Total > 0 ? 100 * p.Frames / p.Total : 0;
            if (pct / 10 != last / 10 || p.Total == 0) Console.Error.WriteLine($"  {p.Stage}");
            last = pct;
        }), clip: Pga2K25.Overhead.OverheadBuilder.ClipObject, scale: phone ? 2 : 1.5, query: way == "B" ? "way=1" : "").GetAwaiter().GetResult();
    Console.WriteLine($"Wrote {video.Path}: {video.Width} x {video.Height}, {video.Frames / (double)video.Fps:0} s, {(video.HasSound ? "with sound" : "no sound")}, {video.Bytes / 1024.0 / 1024:0} MB, in {video.Took.TotalSeconds:0} s");
    return 0;
}

static int HoleSimTerrainCommand(string path, string[] rest)
{
    var inv = CultureInfo.InvariantCulture;
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    List<int>? holes = null; double smooth = 8, fit = 25; int readings = 10;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "--holes": holes = Next().Split(',').Select(s => int.Parse(s, inv)).ToList(); break;
            case "--smooth": smooth = double.Parse(Next(), inv); break;
            case "--readings": readings = int.Parse(Next(), inv); break;
            case "--fit-length": fit = double.Parse(Next(), inv); break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    var file = CourseFile.Load(path);
    var course = file.ReadModel();
    if (course.DistanceMarkers.Count == 0) throw new ArgumentException("this course has no distance markers with in-game heights to compare against");
    holes ??= course.Holes.Select(h => h.Number).Take(3).ToList();
    Console.WriteLine($"{course.Name}: terrain candidates against {course.DistanceMarkers.Count:#,0} distance markers (the game's ground height)");
    Console.WriteLine($"Fitted rows: a correction fitted to {readings} markers nearest the suggested MEASURE spots, tested on the markers it didn't see.");
    Console.WriteLine();
    Console.WriteLine("hole  candidate                                                   n   RMS in  range in   pct  band          fairway slope p50/p90/p99   >10%");
    foreach (var r in Pga2K25.HoleSim.TerrainStudy.Run(course, file.Description, holes, smooth, readings, fit))
        Console.WriteLine($"{r.Hole,4}  {r.Candidate,-58} {r.Readings,4}  {r.RmsInches,7:0.0}  {r.RangeInches,8:0}  {r.Percent,4:0}%  {r.Band,-12}  {r.SlopeP50,5:0.0} / {r.SlopeP90,5:0.0} / {r.SlopeP99,5:0.0}%   {r.SteepShare,4:P0}");
    return 0;
}

/// <summary>The --wind choice: calm, prevailing or year (from the rose in the products folder's Place.json), or "NW:16" / "315:16".</summary>
static Pga2K25.HoleSim.WindSetting HoleSimWind(string arg, string? placeDir, CourseModel course)
{
    var inv = CultureInfo.InvariantCulture;
    arg = arg.Trim().ToLowerInvariant();
    if (arg == "calm") return Pga2K25.HoleSim.WindSetting.Calm;
    if (arg is "prevailing" or "year")
    {
        if (placeDir is null) throw new ArgumentException("--wind prevailing|year needs --place <products folder> (where Place.json is)");
        var place = CoursePlaces.Load(placeDir);
        var rose = place.Rose(OceanFinder.SeaBearing(place, course))
            ?? throw new ArgumentException($"{CoursePlaces.PathFor(placeDir)} has no wind (set a wind on the Place card first)");
        return arg == "year" ? Pga2K25.HoleSim.WindSetting.Year(rose) : Pga2K25.HoleSim.WindSetting.Prevailing(rose);
    }
    var parts = arg.Split(':');
    if (parts.Length == 3 && parts[0] == "to")
    {
        // The game's way: the direction the wind blows toward, and a strength name or mph.
        int ti = Array.FindIndex(WindRose.SectorNames, n => n.Equals(parts[1], StringComparison.OrdinalIgnoreCase));
        double toward = ti >= 0 ? ti * 22.5 : double.TryParse(parts[1], NumberStyles.Float, inv, out var tdeg) ? tdeg
            : throw new ArgumentException($"--wind: '{parts[1]}' isn't a compass point or a bearing");
        string strength = Pga2K25.HoleSim.AssumptionSheet.GameStrengths.FirstOrDefault(s => s.Equals(parts[2], StringComparison.OrdinalIgnoreCase)) ?? "";
        double tmph = strength.Length > 0 ? Pga2K25.HoleSim.AssumptionSheet.Load().GameWindMph(strength)
            : double.TryParse(parts[2], NumberStyles.Float, inv, out var m2) ? m2 : throw new ArgumentException($"--wind: '{parts[2]}' isn't L, M, H, VH or mph");
        return Pga2K25.HoleSim.WindSetting.Toward(toward, tmph, strength);
    }
    if (parts.Length != 2 || !double.TryParse(parts[1], NumberStyles.Float, inv, out var mph)) throw new ArgumentException($"--wind: use calm, prevailing, year or a direction and mph like NW:16 (got '{arg}')");
    int sector = Array.FindIndex(WindRose.SectorNames, n => n.Equals(parts[0], StringComparison.OrdinalIgnoreCase));
    double from = sector >= 0 ? sector * 22.5 : double.TryParse(parts[0], NumberStyles.Float, inv, out var deg) ? deg
        : throw new ArgumentException($"--wind: '{parts[0]}' isn't a compass point or a bearing");
    return Pga2K25.HoleSim.WindSetting.Fixed(from, mph);
}

static int HoleSimCommand(string path, string[] rest)
{
    var inv = CultureInfo.InvariantCulture;
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    int hole = 0, pin = 1; string? tee = null, png = null, json = null, greenPng = null; string player = "power"; bool green = false;
    bool approach = false; double fromYards = 150, fromSide = 0; string aimArg = "best"; double? aimDistance = null; string? approachPng = null; bool fromTee = false;
    bool heat = false, angles = false, teeShots = false, sightlines = false; string? heatPng = null, leavePng = null, sightPng = null;
    bool secondShot = false; string? secondPng = null; bool fromSet = false;
    bool wholeHole = false, experiments = false;
    string windArg = "calm"; string? placeDir = null; bool lines = false, linesWind = false; string? linesPng = null;
    bool strategy = false, strategySweep = false; string? strategyPng = null, strategyJson = null, playHtml = null, playJson = null, playMp4 = null;
    string? sheetPdf = null, sheetJson = null; bool sheetPng = false;
    string? feSheet = null, feCredit = null, sheetPictures = null;
    var settings = new Pga2K25.HoleSim.RunSettings();
    var treat = new Dictionary<int, Pga2K25.HoleSim.Ground?>();
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "--hole": hole = int.Parse(Next(), inv); break;
            case "--tee": tee = Next(); break;
            case "--pin": pin = int.Parse(Next(), inv); break;
            case "--player": player = Next().ToLowerInvariant(); break;
            case "--samples": settings = settings with { SamplesPerAim = int.Parse(Next(), inv) }; break;
            case "--seed": settings = settings with { Seed = int.Parse(Next(), inv) }; break;
            case "--png": png = Next(); break;
            case "--json": json = Next(); break;
            case "--green": green = true; break;
            case "--green-png": green = true; greenPng = Next(); break;
            case "--approach": approach = true; break;
            case "--from":
                {
                    var v = Next().ToLowerInvariant();
                    fromSet = true;
                    if (v == "tee") { fromTee = true; break; }
                    var parts = v.Split(',');
                    fromYards = double.Parse(parts[0], inv); if (parts.Length > 1) fromSide = double.Parse(parts[1], inv);
                    break;
                }
            case "--aim": aimArg = Next().ToLowerInvariant(); break;
            case "--aim-distance": aimDistance = double.Parse(Next(), inv); break;
            case "--approach-png": approach = true; approachPng = Next(); break;
            case "--heat": heat = true; break;
            case "--sightlines": sightlines = true; break;
            case "--sightlines-png": sightlines = true; sightPng = Next(); break;
            case "--heat-png": heat = true; heatPng = Next(); break;
            case "--angles": angles = true; break;
            case "--tee-shots": teeShots = true; break;
            case "--leave-png": leavePng = Next(); break;
            case "--second-shot": secondShot = true; break;
            case "--second-png": secondShot = true; secondPng = Next(); break;
            case "--whole": wholeHole = true; break;
            case "--experiments": experiments = true; break;
            case "--wind": windArg = Next(); break;
            case "--lines": lines = true; break;
            case "--lines-wind": lines = true; linesWind = true; break;
            case "--lines-png": lines = true; linesPng = Next(); break;
            case "--strategy": strategy = true; break;
            case "--strategy-sweep": strategy = true; strategySweep = true; break;
            case "--strategy-png": strategy = true; strategyPng = Next(); break;
            case "--strategy-sheet": sheetPdf = Next(); break;
            case "--sheet-png": sheetPng = true; break;
            case "--fe-sheet": feSheet = Next(); break;
            case "--strategy-pictures": sheetPictures = Next(); break;
            case "--credit": feCredit = Next(); break;
            case "--sheet-json": sheetJson = Next(); break;
            case "--strategy-json": strategy = true; strategyJson = Next(); break;
            case "--playthrough": strategy = true; playHtml = Next(); break;
            case "--playthrough-json": strategy = true; playJson = Next(); break;
            case "--playthrough-mp4": strategy = true; playMp4 = Next(); break;
            case "--place": placeDir = Next(); break;
            case "--treat":
                foreach (var kv in Next().Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = kv.Split('=');
                    treat[int.Parse(parts[0], inv)] = parts[1].ToLowerInvariant() switch
                    {
                        "ignore" => null, "native" => Pga2K25.HoleSim.Ground.Native, "heavy" => Pga2K25.HoleSim.Ground.HeavyRough,
                        "rough" => Pga2K25.HoleSim.Ground.Rough, "fairway" => Pga2K25.HoleSim.Ground.Fairway,
                        "bunker" => Pga2K25.HoleSim.Ground.Bunker, "scrub" => Pga2K25.HoleSim.Ground.Scrub,
                        _ => throw new ArgumentException($"--treat: unknown ground '{parts[1]}'"),
                    };
                }
                break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    if (hole <= 0) throw new ArgumentException("--hole is required (one hole at a time)");

    var stamp = Pga2K25.HoleSim.FileStamp.Read(path);
    var file = CourseFile.Load(path);
    var course = file.ReadModel();
    var first = Pga2K25.HoleSim.HoleModelBuilder.Build(course, file.Description, hole, new() { Treatments = treat }, stamp);
    int? teeIndex = tee is null ? null
        : int.TryParse(tee, inv, out var n) ? n - 1
        : first.Tees.FirstOrDefault(t => t.Name.Equals(tee, StringComparison.OrdinalIgnoreCase))?.Index
          ?? throw new ArgumentException($"no tee '{tee}' (tees: {string.Join(", ", first.Tees.Select(t => t.Name))})");
    var m = teeIndex is null ? first : Pga2K25.HoleSim.HoleModelBuilder.Build(course, file.Description, hole, new() { Treatments = treat, TeeIndex = teeIndex }, stamp);

    Console.WriteLine($"{m.CourseName} · hole {m.Number} · {m.TeeLabel} · pin {pin}");
    Console.WriteLine($"File saved {stamp.ModifiedUtc.ToLocalTime():d MMM yyyy HH:mm} · sha256 {stamp.ShortHash}");
    Console.WriteLine();
    foreach (var r in Pga2K25.HoleSim.ReadBack.Rows(m))
        Console.WriteLine($"  {r.Item,-22} {r.Value}  [{Pga2K25.HoleSim.AssumptionRow.Tag(r.Source)}]");
    foreach (var u in m.UnknownSurfaces)
        Console.WriteLine($"  {"Unknown surface",-22} {u.Text}: plays as {(m.Treatments.TryGetValue(u.SurfaceId, out var g) ? g?.ToString() ?? "ignored" : "native (default)")}");

    var sheet = Pga2K25.HoleSim.AssumptionSheet.Load();
    var baseline = Pga2K25.HoleSim.TableBaseline.LoadShipped(sheet.BaselineId);
    var windSetting = HoleSimWind(windArg, placeDir, course);
    var wind = new Pga2K25.HoleSim.ShotWind(windSetting, m.Frame, sheet.WindEffect());
    if (!wind.IsCalm) Console.WriteLine($"Wind: {windSetting.Label}");
    var run = Pga2K25.HoleSim.GeometryRun.Run(m, sheet.Profile(player), pin, sheet.GroundRules(Pga2K25.HoleSim.GreenPhysics.RollingFriction(Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10), m), sheet.Lies(), baseline, settings, wind: wind);
    Console.WriteLine();
    Console.WriteLine($"Geometry-only tee shots, {run.Player.Name} ({run.Player.Carry:0} carry, SD {run.Player.CarrySd:0} / {run.Player.SideSd:0}), {settings.SamplesPerAim:#,0} per aim, seed {settings.Seed}");
    Console.WriteLine($"E(tee, {m.Pins[Math.Clamp(pin - 1, 0, m.Pins.Count - 1)].Frame.Length:0} yds) = {run.TeeExpected:0.000} [{run.TeeCoverage}]");
    Console.WriteLine("   aim  fairway  rough  native  bunker  scrub  yds left   SG tee shot      exp. strokes");
    foreach (var a in run.Aims)
    {
        double rough = a.Share(Pga2K25.HoleSim.Ground.Rough) + a.Share(Pga2K25.HoleSim.Ground.HeavyRough);
        Console.WriteLine($"  {a.Aim,4:+0;-0;0}  {a.Share(Pga2K25.HoleSim.Ground.Fairway),7:P0}  {rough,5:P0}  {a.Share(Pga2K25.HoleSim.Ground.Native),6:P0}  {a.Share(Pga2K25.HoleSim.Ground.Bunker),6:P0}  {a.Share(Pga2K25.HoleSim.Ground.Scrub),5:P0}  {a.MeanYardsLeft,8:0}   {a.MeanSg,+7:+0.000;-0.000} ±{a.SgCi95:0.000}   {a.ExpectedStrokes:0.000}{(a == run.Best ? "  best" : "")}");
    }
    foreach (var note in run.Notes) Console.WriteLine("  " + note);
    Console.WriteLine($"  Placeholders in use: {sheet.Placeholders.Count} of {sheet.Rows.Count} assumption rows.");

    if (sightlines)
    {
        var terr = Pga2K25.HoleSim.ReplayTerrain.Smoothed(course, m, sheet["terrain.smoothing"].Number);
        var ss = sheet.Sightline();
        Console.WriteLine();
        Console.WriteLine($"Sightlines (eye {ss.EyeFeet:0.#} ft, flag {ss.FlagFeet:0.#} ft, PLACEHOLDER; smoothed replay, terrain unverified)");
        foreach (var r in Pga2K25.HoleSim.Sightlines.FromEveryTee(m, terr, ss))
            Console.WriteLine($"  {r.Tee,-4} {(m.Par == 3 ? "green" : "300-350 fairway")} {r.AnswerShare,4:P0} in view ({r.Answer ?? "no fairway there"}), " +
                $"line of play {(r.LineHiddenFrom is { } lf ? $"out of view from {lf:0} yds" : "in view to the green")}, green {r.GreenShare:P0}, " +
                $"flags {r.FlagsSeen} of {r.Pins.Count}{(r.FlagsSeen > 0 ? " (pin " + string.Join(", ", r.Pins.Where(p => p.Flag).Select(p => p.Pin)) + ")" : "")}");
        if (sightPng is not null) { File.WriteAllBytes(sightPng, Pga2K25.HoleSim.Sightlines.RenderPng(m, Pga2K25.HoleSim.Sightlines.FromTee(m, terr, ss), pin)); Console.WriteLine($"Wrote {sightPng}"); }
    }

    if (green)
    {
        double stimp = Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var terr = Pga2K25.HoleSim.ReplayTerrain.Smoothed(course, m, sheet["terrain.smoothing"].Number);
        var surface = Pga2K25.HoleSim.GreenSurface.Build(m, terr);
        var putting = Pga2K25.HoleSim.PuttingModel.Create(stimp, baseline, sheet.Putting());
        var (p50, p90, steep) = surface.SlopeStats(putting.Friction, putting.Settings.StaticFactor);
        Console.WriteLine();
        Console.WriteLine($"Green: {surface.SquareYards:0} sq yd, Stimp {stimp:0.0} (friction {putting.Friction:0.0000}), slope p50 {p50:0.0}% p90 {p90:0.0}%, {steep:P0} too steep to hold a stopped ball");
        Console.WriteLine($"Putter fitted to {baseline.Id}: aim SD {putting.Skill.AimSdDegrees:0.0} deg, pace SD {putting.Skill.PaceSd:P0}; " +
            string.Join(", ", putting.Skill.Fit.Select(f => $"{f.Feet:0} ft {f.Model:0.00} (anchor {f.Baseline:0.00})")));
        var maps = new List<Pga2K25.HoleSim.PuttingMap>();
        foreach (var pn in m.Pins)
        {
            var map = Pga2K25.HoleSim.PuttingMap.Build(surface, putting, pn.Number, pn.Frame);
            var (above, below) = map.AboveBelow(surface);
            maps.Add(map);
            Console.WriteLine($"  pin {pn.Number} ({pn.Where}): average {map.Average:0.00} putts, {map.HardShare():P0} of the green needs 2.3+, 15-30 ft above {above:0.00} / below {below:0.00}, cup slope {surface.Slope(pn.Frame).Length * 100:0.0}%");
        }
        Console.WriteLine($"  ({sw.Elapsed.TotalSeconds:0.0} s)");
        if (greenPng is not null)
        {
            var sel = maps[Math.Clamp(pin - 1, 0, maps.Count - 1)];
            File.WriteAllBytes(greenPng, Pga2K25.HoleSim.HoleMapRenderer.RenderGreenPng(m, surface, sel, sel.Pin, putting.Friction * putting.Settings.StaticFactor * 100));
            Console.WriteLine($"Wrote {greenPng}");
        }
    }
    if (lines)
    {
        static void PrintGrade(Pga2K25.HoleSim.LineGrade g, bool tee)
        {
            Console.WriteLine($"{g.Shot}, pin {g.Pin}, {g.Condition}: {g.Lines.Count} line{(g.Lines.Count == 1 ? "" : "s")} worth taking"
                + (g.SingleIdealLine ? "  ** single ideal line **" : "") + (g.NextBestCost is { } nb ? $"  (next best play costs {nb:0.00})" : "") + (g.BestAtEdge ? "  [best at the edge of the aims tried]" : ""));
            foreach (var l in g.Lines)
                Console.WriteLine($"  {l.Letter}  {Pga2K25.HoleSim.LineGrading.Describe(l, tee),-48} best {(tee ? $"{l.Best.Offset.Lat:+0;-0;0}" : $"{l.Best.Offset.Lat:+0;-0;0},{l.Best.Offset.Along:+0;-0;0}"),-7} exp {l.Best.Expected:0.000}{(tee ? $" ±{l.Best.Ci95:0.000}" : "")}  cost {l.Cost:0.00}  {Pga2K25.HoleSim.LineBands.Name(l.Band)}");
        }
        string cond = wind.IsCalm ? "calm" : windSetting.Label;
        double h = sheet.GameWindMph("H");
        if (m.Par > 3)
        {
            Console.WriteLine();
            var clubs = sheet.TeeClubs(player);
            var ls = settings with { SamplesPerAim = Math.Min(settings.SamplesPerAim, 1500) };
            var grade = Pga2K25.HoleSim.LineGrading.TeeShots(m, clubs, pin, sheet.GroundRules(Pga2K25.HoleSim.GreenPhysics.RollingFriction(Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10), m), sheet.Lies(), baseline, ls, null, wind, cond);
            PrintGrade(grade, true);
            if (linesPng is not null) { File.WriteAllBytes(linesPng + "-tee.png", Pga2K25.HoleSim.LineChartRenderer.RenderPng(grade)); Console.WriteLine($"Wrote {linesPng}-tee.png"); }
            if (linesWind)
                foreach (var w in Pga2K25.HoleSim.LineGrading.GameWindSweep(h, "H"))
                {
                    var g2 = Pga2K25.HoleSim.LineGrading.TeeShots(m, clubs, pin, sheet.GroundRules(Pga2K25.HoleSim.GreenPhysics.RollingFriction(Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10), m), sheet.Lies(), baseline, ls, null,
                        new Pga2K25.HoleSim.ShotWind(w, m.Frame, sheet.WindEffect()), w.Label);
                    PrintGrade(g2, true);
                }
        }
        {
            double stimp = Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
            var terr = Pga2K25.HoleSim.ReplayTerrain.Smoothed(course, m, sheet["terrain.smoothing"].Number);
            var surface = Pga2K25.HoleSim.GreenSurface.Build(m, terr);
            var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");
            var (fitted, _) = Pga2K25.HoleSim.ApproachSetup.Build(m, surface, null, sheet, baseline, stimp, cache, wind: wind);
            var ctx = fitted.ForPlayer(sheet, player);
            bool teeShot = m.Par == 3 || fromTee;
            var from = teeShot ? new Pga2K25.HoleSim.FramePoint(0, 0) : Pga2K25.HoleSim.ApproachSetup.SpotOnRoute(m, pin, fromYards, fromSide);
            Console.WriteLine();
            Console.WriteLine(teeShot ? "From the tee:" : $"From {fromYards:0} yds{(fromSide != 0 ? $", {fromSide:+0;-0} yds off the line" : "")}:");
            var ag = Pga2K25.HoleSim.LineGrading.Approach(ctx, from, pin, teeShot, cond);
            PrintGrade(ag, false);
            if (linesPng is not null) { File.WriteAllBytes(linesPng + "-approach.png", Pga2K25.HoleSim.LineChartRenderer.RenderPng(ag)); Console.WriteLine($"Wrote {linesPng}-approach.png"); }
            if (linesWind)
                foreach (var w in Pga2K25.HoleSim.LineGrading.GameWindSweep(h, "H"))
                    PrintGrade(Pga2K25.HoleSim.LineGrading.Approach(ctx.WithWind(new Pga2K25.HoleSim.ShotWind(w, m.Frame, sheet.WindEffect())), from, pin, teeShot, w.Label), false);
        }
    }

    if (approach)
    {
        double stimp = Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var terr = Pga2K25.HoleSim.ReplayTerrain.Smoothed(course, m, sheet["terrain.smoothing"].Number);
        var surface = Pga2K25.HoleSim.GreenSurface.Build(m, terr);
        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");
        var (fitted, fit) = Pga2K25.HoleSim.ApproachSetup.Build(m, surface, null, sheet, baseline, stimp, cache, wind: wind);
        var ctx = fitted.ForPlayer(sheet, player);
        Console.WriteLine();
        Console.WriteLine($"Golfer fitted to {fit.BaselineId}: RMS {fit.RmsError:0.00} strokes over {fit.Rows.Count} anchors (worst {fit.MaxError:0.00}), {fit.Evaluations} tries");
        foreach (var r in fit.Rows) Console.WriteLine($"  {r.Lie,-9} {r.Yards,4:0} yds  anchor {r.Anchor:0.00}  golfer {r.Model:0.00}  {r.Error,5:+0.00;-0.00;0.00}");
        var gp = ctx.Golfer;
        Console.WriteLine(gp.MissText() is { } own ? "  " + own : $"  spread {gp.DistPct:P1} long / {gp.SidePct:P1} side of the shot (+{gp.LongGrowth:0.00} per 100 yds past 150), floor {gp.FloorYds:0.0} yds; rough ×{gp.RoughMult:0.00}, sand ×{gp.SandMult:0.00}, recovery ×{gp.RecoveryMult:0.00}, tee ×{gp.TeeMult:0.00}; reach {gp.MaxCarry:0} yds, recovery {gp.RecoveryCarry:0}");
        var pinAt = m.Pins[Math.Clamp(pin - 1, 0, m.Pins.Count - 1)].Frame;
        var from = fromTee ? new Pga2K25.HoleSim.FramePoint(0, 0) : Pga2K25.HoleSim.ApproachSetup.SpotOnRoute(m, pin, fromYards, fromSide);
        Pga2K25.HoleSim.FramePoint aimAt;
        IReadOnlyList<Pga2K25.HoleSim.AimOption>? sweep = null;
        if (aimDistance is { } ad)
        {
            var dir = (pinAt - from) * (1 / (pinAt - from).Length); aimAt = from + dir * ad;
        }
        else if (aimArg == "pin") aimAt = pinAt;
        else if (aimArg is "centre" or "center") aimAt = m.GreenFrame;
        else if (aimArg == "best") { sweep = Pga2K25.HoleSim.ApproachSim.Sweep(ctx, from, pin, fromTee: fromTee); aimAt = sweep[0].Aim; }
        else { var xy = aimArg.Split(','); aimAt = pinAt + new Pga2K25.HoleSim.FramePoint(double.Parse(xy[0], inv), double.Parse(xy[1], inv)); }
        var res = Pga2K25.HoleSim.ApproachSim.Run(ctx, from, aimAt, pin, fromTee: fromTee);
        var shotDir = (pinAt - from) * (1 / (pinAt - from).Length);
        double AimLong() => (aimAt - pinAt).Lat * shotDir.Lat + (aimAt - pinAt).Along * shotDir.Along;
        double AimSide() => (aimAt - pinAt).Lat * shotDir.Along - (aimAt - pinAt).Along * shotDir.Lat;
        Console.WriteLine();
        Console.WriteLine($"Approach from {(fromTee ? "the tee" : $"{res.Yards:0} yds ({Pga2K25.HoleSim.Grounds.Name(res.Lie).ToLowerInvariant()})")} to pin {pin}, plays like {res.PlaysLike:0}, {res.Samples} shots, aim {AimSide():+0;-0;0} right / {AimLong():+0;-0;0} long of the pin");
        Console.WriteLine($"  green {res.GreenHit:P0}, proximity {res.ProximityFt:0} ft on the green; misses short {res.Short:P0}, long {res.Long:P0}, left {res.Left:P0}, right {res.Right:P0}; bunker {res.Share(Pga2K25.HoleSim.Ground.Bunker):P0}, water {res.Share(Pga2K25.HoleSim.Ground.Water):P0}");
        Console.WriteLine($"  expected strokes {res.Expected:0.000} ±{res.SgCi95:0.000}; " + (res.StrokesGained is { } sg ? $"SG for the shot {sg:+0.000;-0.000} against E(start) {res.Expected + sg:0.00}" : $"start outside the baseline's rows ({res.StartCoverage})"));
        if (sweep is not null)
        {
            Console.WriteLine("  best aims (yds right / long of the pin):");
            foreach (var o in sweep.Take(5)) Console.WriteLine($"    {o.Offset.Lat,3:+0;-0;0} / {o.Offset.Along,3:+0;-0;0}   {o.Expected:0.000}   green {o.GreenHit:P0}");
            var atPin = sweep.First(o => o.Offset.Length < 1e-6);
            Console.WriteLine($"    at the pin: {atPin.Expected:0.000} (the best aim saves {atPin.Expected - sweep[0].Expected:0.000})");
        }
        Console.WriteLine($"  ({sw.Elapsed.TotalSeconds:0.0} s)");
        if (approachPng is not null)
        {
            var pts = res.Shots.Select(s => (s.Finish, SkiaSharp.SKColor.Parse("#1F1D1A"))).ToList();
            var rings = new List<(Pga2K25.HoleSim.FramePoint, SkiaSharp.SKColor)> { (from, SkiaSharp.SKColor.Parse("#E06A3A")), (aimAt, SkiaSharp.SKColor.Parse("#3A6EA5")) };
            File.WriteAllBytes(approachPng, Pga2K25.HoleSim.HoleMapRenderer.RenderPng(m, new() { SelectedPin = pin, Overlay = new(pts, rings) }));
            Console.WriteLine($"Wrote {approachPng}");
        }
    }
    if (wholeHole || experiments)
    {
        double stimp = Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var surface = Pga2K25.HoleSim.GreenSurface.Build(m, Pga2K25.HoleSim.ReplayTerrain.Smoothed(course, m, sheet["terrain.smoothing"].Number));
        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");
        var (fitted, _) = Pga2K25.HoleSim.ApproachSetup.Build(m, surface, null, sheet, baseline, stimp, cache, wind: wind);
        var ctx = fitted.ForPlayer(sheet, player);
        var plan = new Pga2K25.HoleSim.HolePlan { Context = ctx.ForPlayer(sheet, run.Player.Id), Player = run.Player, Reach = sheet.Reach(run.Player.Id), DriveAim = m.Par == 3 ? 0 : run.Best.Aim };
        Console.WriteLine();
        Console.WriteLine($"Whole hole, {run.Player.Name}" + (m.Par == 3 ? "" : $", drive aimed {plan.DriveAim:+0;-0;0} off the aim marker") + ":");
        Console.WriteLine("  pin  score  to par   SG tee  approach  short  putting   fairway  GIR  scrambling  birdie  bogey+");
        var before = new List<Pga2K25.HoleSim.HoleSummary>();
        foreach (var p in m.Pins)
        {
            var s = Pga2K25.HoleSim.HolePlay.Play(plan, p.Number, experiments && !wholeHole ? 400 : 600);
            before.Add(s);
            Console.WriteLine($"  {s.Pin,3}  {s.Expected,5:0.00}  {s.ToPar,6:+0.00;-0.00;0.00}   {(m.Par == 3 ? "  —  " : s.Sg.Tee.ToString("+0.00;-0.00;0.00", inv)),6}  {s.Sg.Approach,8:+0.00;-0.00;0.00}  {s.Sg.Short,5:+0.00;-0.00;0.00}  {s.Sg.Putting,7:+0.00;-0.00;0.00}   {(double.IsNaN(s.FairwayHit) ? "—" : s.FairwayHit.ToString("0%", inv)),7}  {s.GreenInRegulation,3:P0}  {(double.IsNaN(s.Scrambling) ? "—" : s.Scrambling.ToString("0%", inv)),10}  {s.Birdie,6:P0}  {s.BogeyOrWorse,6:P0}  {s.Plan}");
        }
        Console.WriteLine($"  average {before.Average(s => s.Expected):0.00} ({before.Average(s => s.ToPar):+0.00;-0.00;0.00} to par); phases add up to the baseline's tee value less the score");
        if (experiments)
        {
            if (wholeHole) before = m.Pins.Select(p => Pga2K25.HoleSim.HolePlay.Play(plan, p.Number, 400)).ToList();
            Console.WriteLine("Design experiments (same draws, 400 play-outs per pin; negative = easier):");
            foreach (var e in Pga2K25.HoleSim.Experiments.Suggested(plan))
            {
                var r = Pga2K25.HoleSim.Experiments.Compare(e.Name, e.Detail, plan, Pga2K25.HoleSim.Experiments.OnGrid(plan, e.Apply(m)), before);
                Console.WriteLine($"  {r.Delta,7:+0.000;-0.000;0.000} ±{r.Ci95:0.000}  {r.Name} ({r.CellsChanged} sq yd)  " + string.Join(" ", r.Pins.Select(pc => $"p{pc.Pin} {pc.Delta:+0.00;-0.00;0.00}")));
            }
        }
        Console.WriteLine($"  ({sw.Elapsed.TotalSeconds:0.0} s)");
    }
    if (strategy)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        double stimp = Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
        var fitCache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");
        var holes = new Dictionary<int, Pga2K25.HoleSim.StrategyHole>();
        Pga2K25.HoleSim.StrategyHole HoleAt(int t)
        {
            if (holes.TryGetValue(t, out var got)) return got;
            var mt = t == m.TeeIndex ? m : Pga2K25.HoleSim.HoleModelBuilder.Build(course, file.Description, hole, new() { Treatments = treat, TeeIndex = t }, stamp);
            var surf = Pga2K25.HoleSim.GreenSurface.Build(mt, Pga2K25.HoleSim.ReplayTerrain.Smoothed(course, mt, sheet["terrain.smoothing"].Number));
            var (c, _) = Pga2K25.HoleSim.ApproachSetup.Build(mt, surf, null, sheet, baseline, stimp, fitCache,
                wind: t == m.TeeIndex ? wind : new Pga2K25.HoleSim.ShotWind(Pga2K25.HoleSim.WindSetting.Calm, mt.Frame, sheet.WindEffect()));
            return holes[t] = new Pga2K25.HoleSim.StrategyHole { Model = mt, Context = c, Sheet = sheet, Ground = c.Ground };
        }
        var ss = settings with { SamplesPerAim = Math.Min(settings.SamplesPerAim, 1500) };
        string condText = wind.IsCalm ? "calm" : windSetting.Label;
        var bar = new Pga2K25.HoleSim.StrategyCondition("bar", $"{(player == "power" ? "Power" : "Normal")} · {m.Tee.Name} · {condText}", player, m.TeeIndex, windSetting);
        int pn = Math.Clamp(pin, 1, m.Pins.Count);
        var cell = Pga2K25.HoleSim.StrategyAnalysis.Grade(HoleAt(m.TeeIndex), pn, bar, ss);
        bool teeShot = m.Par > 3;
        var t0 = sheet.Strategy();
        Console.WriteLine();
        Console.WriteLine($"Strategy, pin {pn}, {bar.Label} (flat ground outside the green, shipped defaults; shot-type thresholds PLACEHOLDER):");
        Console.WriteLine($"  tee shot: {cell.TeeType.Text}" + (cell.NextType is { } nt0 ? $"  ·  {cell.NextName!.ToLowerInvariant()}: {nt0.Text}" : ""));
        var clubs = sheet.TeeClubs(player).ToDictionary(c => c.Club, c => c.Profile);
        var plan = new Pga2K25.HoleSim.HolePlan { Context = HoleAt(m.TeeIndex).In(bar), Player = sheet.Profile(player), Reach = sheet.Reach(player), DriveAim = 0 };
        var sjson = new System.Text.Json.Nodes.JsonObject
        {
            ["hole"] = m.Number, ["par"] = m.Par, ["tee"] = m.Tee.Name, ["pin"] = pn, ["player"] = player, ["wind"] = condText,
            ["save"] = stamp.Sha256, ["seed"] = ss.Seed, ["flatGround"] = true,
            ["teeShot"] = cell.TeeType.Text, ["next"] = cell.NextType?.Text,
        };
        var pricings = teeShot ? new[] { Pga2K25.HoleSim.LinePricing.ThroughHole, Pga2K25.HoleSim.LinePricing.DriveOnly } : [Pga2K25.HoleSim.LinePricing.ThroughHole];
        Pga2K25.HoleSim.LineGrade? mapGrade = null; IReadOnlyList<Pga2K25.HoleSim.LinePlayout>? mapPlayed = null;
        foreach (var pricing in pricings)
        {
            var g = cell.TeeGrade(pricing);
            var played = Pga2K25.HoleSim.StrategyPlayouts.Run(plan, g, clubs, t0.BlowupOver);
            if (mapGrade is null) { mapGrade = g; mapPlayed = played; }
            var (verdict, note) = Pga2K25.HoleSim.StrategyVerdicts.For(cell, g, played);
            Console.WriteLine();
            Console.WriteLine($"  Priced {(pricing == Pga2K25.HoleSim.LinePricing.ThroughHole ? "through the hole" : "by the drive only")}: {Pga2K25.HoleSim.StrategyCell.FlagText(g)}. {verdict}");
            if (note.Length > 0) Console.WriteLine($"  ! {note}");
            Console.WriteLine($"    {"Line",-4} {"Club and aim",-34} {"E drive",8} {"E hole",8} {"credit",7} {"±95%",6} {"dbl+",5} {"bgy+",5} {"vs best",8}  Band");
            double? baseCredit = g.Lines.Count > 0 && g.Lines[0].Best.Pricing == Pga2K25.HoleSim.LinePricing.ThroughHole ? g.Lines[0].Best.AngleCredit : null;
            var rows = new System.Text.Json.Nodes.JsonArray();
            foreach (var l in g.Lines)
            {
                var po = played.FirstOrDefault(x => x.Letter == l.Letter);
                double? drive = !teeShot ? null : l.Best.Pricing == Pga2K25.HoleSim.LinePricing.DriveOnly ? l.Best.Expected : l.Best.DriveOnlyExpected;
                double? credit = teeShot && l.Best.Pricing == Pga2K25.HoleSim.LinePricing.ThroughHole && baseCredit is { } bc ? l.Best.AngleCredit - bc : null;
                Console.WriteLine($"    {l.Letter,-4} {Pga2K25.HoleSim.LineGrading.Describe(l, teeShot),-34} {(drive is { } d ? d.ToString("0.00", inv) : "—"),8} {(po is null ? "—" : po.Expected.ToString("0.00", inv)),8} "
                    + $"{(credit is { } cr ? cr.ToString("+0.00;-0.00;0.00", inv) : "—"),7} {(po is null ? "—" : "±" + po.Ci95.ToString("0.00", inv)),6} {(po is null ? "—" : po.BlowUp.ToString("0%", inv)),5} {(po is null ? "—" : po.BogeyOrWorse.ToString("0%", inv)),5} {l.Cost.ToString("+0.00;-0.00;0.00", inv),8}  {Pga2K25.HoleSim.LineBands.Name(l.Band)}");
                rows.Add(new System.Text.Json.Nodes.JsonObject
                {
                    ["line"] = l.Letter, ["club"] = l.Club, ["aims"] = Pga2K25.HoleSim.LineGrading.Describe(l, teeShot), ["eDriveOnly"] = drive, ["eThroughHole"] = po?.Expected,
                    ["angleCredit"] = credit, ["ci95"] = po?.Ci95, ["doubleOrWorse"] = po?.BlowUp, ["bogeyOrWorse"] = po?.BogeyOrWorse, ["vsBest"] = l.Cost, ["band"] = Pga2K25.HoleSim.LineBands.Name(l.Band),
                });
            }
            sjson[pricing == Pga2K25.HoleSim.LinePricing.ThroughHole ? "throughHole" : "driveOnly"] = new System.Text.Json.Nodes.JsonObject { ["flag"] = Pga2K25.HoleSim.StrategyCell.FlagText(g), ["verdict"] = verdict, ["note"] = note, ["lines"] = rows };
        }
        Console.WriteLine();
        foreach (var (r, name) in new[] { (cell.TeeType, "Tee shot") }.Concat(cell.NextType is { } nx ? [(nx, cell.NextName!)] : Array.Empty<(Pga2K25.HoleSim.ShotTypeResult, string)>()))
        {
            Console.WriteLine($"  {name}: {r.Text}");
            foreach (var l in r.Labels) { Console.WriteLine($"    ✓ {Pga2K25.HoleSim.ShotTypes.Name(l.Type)}"); foreach (var e in l.Evidence) Console.WriteLine($"      · {e}"); }
            if (r.NearestMiss is { } miss) Console.WriteLine($"    ✗ {miss}");
            if (r.Exception is { } ex) Console.WriteLine($"    ! {ex}");
        }
        var findings = Pga2K25.HoleSim.StrategyFindings.For(cell, t0, teeShot);
        if (findings.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("  Findings for the session record:");
            foreach (var f in findings) Console.WriteLine($"    {f.Id}: {f.Text}");
        }
        sjson["findings"] = new System.Text.Json.Nodes.JsonArray(findings.Select(f => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject { ["id"] = f.Id, ["text"] = f.Text, ["how"] = f.How }).ToArray());
        if (strategyPng is not null && mapGrade is not null)
        {
            var analysis = Pga2K25.YardageBook.HoleAnalysis.Analyze(course, Pga2K25.Maps.CourseLayers.From(course), course.Holes.First(x => x.Number == hole), new Pga2K25.YardageBook.YardageOptions(), 520.0 / 1400);
            File.WriteAllBytes(strategyPng + "-map.png", Pga2K25.HoleSim.StrategyMapRenderer.RenderPng(analysis, new Pga2K25.YardageBook.YardageOptions(), m, mapGrade, pn, 1400, 520));
            File.WriteAllBytes(strategyPng + "-chart.png", Pga2K25.HoleSim.StrategyChartRenderer.RenderPng(mapPlayed!));
            Console.WriteLine($"Wrote {strategyPng}-map.png and {strategyPng}-chart.png");
        }
        if (strategySweep)
        {
            WindRose? rose = null;
            if (placeDir is not null) { var place = CoursePlaces.Load(placeDir); rose = place.Rose(OceanFinder.SeaBearing(place, course)); }
            var conditions = Pga2K25.HoleSim.StrategyAnalysis.DefaultConditions(m.Tees.Select(t => t.Name).ToList(), m.TeeIndex, rose);
            var grid = Pga2K25.HoleSim.StrategyAnalysis.Sweep(hole, sheet, HoleAt, m.Pins.Select(p => p.Number).ToList(), conditions, ss, null, stamp.Sha256,
                new Progress<string>(s => Console.Error.Write($"\r  {s,-60}")));
            Console.Error.WriteLine();
            Console.WriteLine();
            Console.WriteLine("  Does the strategy hold? (tee shot type · flag through the hole)" + (rose is null ? "  [no wind rose: calm columns only; pass --place for the windy ones]" : ""));
            Console.WriteLine($"    {"",-6}" + string.Join("", conditions.Select(c => $"{c.Label,-34}")));
            foreach (var pinNo in grid.Select(c => c.Pin).Distinct())
                Console.WriteLine($"    {"Pin " + pinNo,-6}" + string.Join("", conditions.Select(c => grid.First(x => x.Pin == pinNo && x.Condition.Id == c.Id)).Select(c => $"{c.TeeType.Text + " · " + Pga2K25.HoleSim.StrategyCell.FlagText(c.Tee),-34}")));
            Console.WriteLine($"    {Pga2K25.HoleSim.StrategyAnalysis.Summary(grid, Pga2K25.HoleSim.LinePricing.ThroughHole)}");
            sjson["grid"] = new System.Text.Json.Nodes.JsonArray(grid.Select(c => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
            {
                ["pin"] = c.Pin, ["condition"] = c.Condition.Label, ["teeShot"] = c.TeeType.Text, ["flag"] = Pga2K25.HoleSim.StrategyCell.FlagText(c.Tee), ["next"] = c.NextType?.Text,
            }).ToArray());
        }
        if (strategyJson is not null)
        {
            File.WriteAllText(strategyJson, sjson.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Wrote {strategyJson}");
        }
        if (playHtml is not null || playJson is not null || playMp4 is not null)
        {
            var playPlan = Pga2K25.HoleSim.Playthrough.Plan(HoleAt(m.TeeIndex), cell);
            Console.WriteLine();
            Console.WriteLine($"Drone playthrough, pin {pn}, {bar.Label}: {playPlan.ScoreName} {playPlan.Strokes} (the sim expects {playPlan.Expected.ToString("0.00", inv)})");
            foreach (var s in playPlan.Shots)
                Console.WriteLine($"  {s.Kind,-12} {s.Club,-15} {s.CarryYards,4:0} carry {s.TotalYards,4:0} total, lands in {Pga2K25.HoleSim.Grounds.Name(s.LandsOn).ToLowerInvariant()}, finishes in {Pga2K25.HoleSim.Grounds.Name(s.FinishesOn).ToLowerInvariant()} · {s.Note}");
            foreach (var p in playPlan.Putts) Console.WriteLine($"  Putt         {p.Feet,5:0.0} ft, {(p.Holed ? "holed" : "stops short")} after {(p.Path.Count - 1) * p.Step:0.0} s");
            foreach (var note in playPlan.Notes) Console.WriteLine($"  {note}");
            string pj = Pga2K25.HoleSim.Playthrough.Json(playPlan, string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(path) : course.Name);
            if (playJson is not null) { File.WriteAllText(playJson, pj); Console.WriteLine($"Wrote {playJson}"); }
            if (playMp4 is not null && playHtml is null) playHtml = Path.ChangeExtension(Path.GetFullPath(playMp4), ".html");
            if (playHtml is not null)
            {
                var must = playPlan.Shots.SelectMany(s => new[] { s.From, s.Land, s.Finish });
                if (placeDir is not null) course.NotWater = NotWaterMarks.Points(placeDir);
                string html = Pga2K25.View3D.PlaythroughBuilder.Html(course, m.Number, pj, must, string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(path) : course.Name,
                    log: new SyncProgress(Console.WriteLine));
                long bytes = Pga2K25.View3D.PlaythroughBuilder.Write(playHtml, html);
                Console.WriteLine($"Wrote {playHtml} ({bytes / 1024.0 / 1024:0.0} MB)");
            }
            if (playMp4 is not null)
            {
                int lastPct = -1;
                var video = Pga2K25.View3D.PlaythroughVideo.ExportAsync(playHtml!, Path.GetFullPath(playMp4), progress: new SyncProgress<Pga2K25.View3D.VideoProgress>(pr =>
                {
                    int pct = pr.Total > 0 ? pr.Frames * 100 / pr.Total : -1;
                    if (pct / 10 != lastPct / 10 || pr.Total == 0) { Console.WriteLine($"  {pr.Stage}"); lastPct = pct; }
                })).GetAwaiter().GetResult();
                Console.WriteLine($"Wrote {video.Path} ({video.Width} × {video.Height}, {video.Frames:N0} frames at {video.Fps} fps, {(video.HasSound ? "with sound" : "no sound")}, {video.Bytes / 1024.0 / 1024:0.0} MB, {video.Took.TotalSeconds:0} s)");
            }
        }
        Console.WriteLine($"  ({sw.Elapsed.TotalSeconds:0.0} s)");
    }
    if (sheetPdf is not null || feSheet is not null || sheetPictures is not null)
    {
        // The strategy sheet (5.3, stage 2): Power from the back tee, Normal one forward, every pin, calm or --wind.
        var sw = System.Diagnostics.Stopwatch.StartNew();
        double stimp = Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
        var fitCache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");
        var holes = new Dictionary<int, Pga2K25.HoleSim.StrategyHole>();
        Pga2K25.HoleSim.StrategyHole SheetHoleAt(int t)
        {
            if (holes.TryGetValue(t, out var got)) return got;
            var mt = t == m.TeeIndex ? m : Pga2K25.HoleSim.HoleModelBuilder.Build(course, file.Description, hole, new() { Treatments = treat, TeeIndex = t }, stamp);
            var surf = Pga2K25.HoleSim.GreenSurface.Build(mt, Pga2K25.HoleSim.ReplayTerrain.Smoothed(course, mt, sheet["terrain.smoothing"].Number));
            var (c, _) = Pga2K25.HoleSim.ApproachSetup.Build(mt, surf, null, sheet, baseline, stimp, fitCache,
                wind: new Pga2K25.HoleSim.ShotWind(Pga2K25.HoleSim.WindSetting.Calm, mt.Frame, sheet.WindEffect()));
            return holes[t] = new Pga2K25.HoleSim.StrategyHole { Model = mt, Context = c, Sheet = sheet, Ground = c.Ground };
        }
        WindRose? sheetRose = null;
        if (placeDir is not null) { var place = CoursePlaces.Load(placeDir); sheetRose = place.Rose(OceanFinder.SeaBearing(place, course)); }
        var data = Pga2K25.StrategySheet.StrategySheetBuilder.Build(new Pga2K25.StrategySheet.StrategySheetInput
        {
            CourseName = course.Name, HoleNumber = hole, TeeNames = m.Tees.Select(t => t.Name).ToList(), HoleAt = SheetHoleAt, Sheet = sheet,
            Settings = settings with { SamplesPerAim = Math.Min(settings.SamplesPerAim, 1500) }, SaveHash = stamp.Sha256,
            Wind = windSetting, Rose = sheetRose,
            Warnings = [$"PLACEHOLDER: {sheet.Rows.Count(r => r.IsPlaceholder)} rows", "Shipped defaults, not confirmed", "Terrain: geometry only (flat ground)"],
        }, new Progress<string>(msg => Console.Error.WriteLine(msg)));
        string sheetDir = placeDir ?? Path.GetDirectoryName(Path.GetFullPath(sheetPdf ?? feSheet ?? sheetPictures ?? "."))!;
        var sheetOptions = new Pga2K25.YardageBook.YardageOptions { Holes = Pga2K25.CourseFormat.CourseHolesFile.Load(sheetDir) };
        var analysis = Pga2K25.YardageBook.HoleAnalysis.Analyze(course, Pga2K25.Maps.CourseLayers.From(course), course.Holes.First(x => x.Number == hole),
            sheetOptions, Pga2K25.StrategySheet.StrategySheetRenderer.MapAspect);
        var story = Pga2K25.StrategySheet.StrategyStory.Build(data, analysis);
        if (sheetPdf is not null)
        {
            Pga2K25.StrategySheet.StrategySheetRenderer.WritePdf(sheetPdf, story, analysis, sheetOptions, DateTime.Now);
            Console.WriteLine($"Wrote {sheetPdf}");
        }
        if (feSheet is not null)
        {
            // The Fried Egg strategy sheet, from the same data: plans A and B, notes beside what they speak of, a yard grid.
            string feDir = Path.GetDirectoryName(Path.GetFullPath(feSheet))!;
            var feOptions = new Pga2K25.HoleIllustrations.IllustrationOptions
            {
                Look = Pga2K25.HoleIllustrations.IllustrationLook.FriedEgg, Credit = feCredit ?? "",
                Holes = Pga2K25.CourseFormat.CourseHolesFile.Load(placeDir ?? feDir), PlaceLines = CoursePlaces.Load(placeDir ?? feDir).PlaceLines,
            };
            using var feLogos = Pga2K25.GreensBook.CourseLogoArt.Load(placeDir ?? feDir);
            if (feLogos is not null) feOptions = feOptions with { Logos = feLogos };
            var feA = Pga2K25.StrategySheet.FriedEggSheetRenderer.Analyze(course, course.Holes.First(x => x.Number == hole), feOptions);
            Pga2K25.StrategySheet.FriedEggSheetRenderer.WritePdf(feSheet, story, feA, feOptions, course.Name);
            Console.WriteLine($"Wrote {feSheet}");
            if (sheetPng)
            {
                var fePng = Path.ChangeExtension(feSheet, ".png");
                File.WriteAllBytes(fePng, Pga2K25.StrategySheet.FriedEggSheetRenderer.RenderPng(story, feA, feOptions, course.Name));
                Console.WriteLine($"Wrote {fePng}");
            }
        }
        if (sheetPdf is not null && sheetPng)
        {
            var pngPath = Path.ChangeExtension(sheetPdf!, ".png");
            File.WriteAllBytes(pngPath, Pga2K25.StrategySheet.StrategySheetRenderer.RenderPng(story, analysis, sheetOptions));
            Console.WriteLine($"Wrote {pngPath}");
        }
        if (sheetPictures is not null)
            foreach (var picture in Pga2K25.StrategySheet.StrategyPictures.BuildAsync(course, story, analysis, sheetPictures, new Progress<string>(msg => Console.Error.WriteLine(msg))).GetAwaiter().GetResult())
                Console.WriteLine($"Wrote {picture}");
        if (sheetJson is not null) { File.WriteAllText(sheetJson, data.ToJson().ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true })); Console.WriteLine($"Wrote {sheetJson}"); }
        foreach (var plan in story.Plans) Console.WriteLine($"  {plan.Letter} · {plan.Title}: {string.Join(" · ", plan.Lines)}");
        foreach (var note in story.Notes) Console.WriteLine($"  [{note.Kind}] {note.Text.Replace('\n', ' ')}");
        foreach (var (dec, i) in data.Decisions.Select((x, i) => (x, i))) Console.WriteLine($"  {i + 1}. ({dec.Stake:0.00}) {dec.Text}");
        if (data.NoDecision is { } nd) Console.WriteLine($"  {nd}");
        foreach (var pz in data.Pins) Console.WriteLine($"  Pin {pz.Number} · {pz.Name}: {pz.Types}{(pz.NormalTypes is { } ntx ? $" | Normal: {ntx}" : "")} | {pz.Direction} {pz.WrongSide} | {pz.Players}");
        if (data.WindShift is { } wsx) Console.WriteLine($"  {wsx}");
        Console.WriteLine($"  ({sw.Elapsed.TotalSeconds:0.0} s)");
    }
    if (secondShot)
    {
        double stimp = Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var surface = Pga2K25.HoleSim.GreenSurface.Build(m, Pga2K25.HoleSim.ReplayTerrain.Smoothed(course, m, sheet["terrain.smoothing"].Number));
        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");
        var (fitted, _) = Pga2K25.HoleSim.ApproachSetup.Build(m, surface, null, sheet, baseline, stimp, cache, wind: wind);
        var ctx = fitted.ForPlayer(sheet, player);
        int pn = Math.Clamp(pin, 1, m.Pins.Count);
        var pinAt2 = m.Pins[pn - 1].Frame;
        Pga2K25.HoleSim.FramePoint from2;
        string fromText;
        if (fromSet && !fromTee) { from2 = Pga2K25.HoleSim.ApproachSetup.SpotOnRoute(m, pn, fromYards, fromSide); fromText = $"{fromYards:0} yds from the pin"; }
        else
        {
            var fins = run.Best.Samples.Where(s => s.Ground == Pga2K25.HoleSim.Ground.Fairway).Select(s => s.Finish).ToList();
            if (fins.Count == 0) fins = run.Best.Samples.Select(s => s.Finish).ToList();
            fins = fins.OrderBy(f => f.DistanceTo(pinAt2)).ToList();
            from2 = fins[fins.Count / 2];
            fromText = $"the best drive's typical finish ({run.Player.Name}, aim {run.Best.Aim:+0;-0;0})";
        }
        var heatMap = ctx.HeatMap(pn);
        double reach = sheet.Reach(run.Player.Id);
        var plan = Pga2K25.HoleSim.SecondShot.Plan(ctx, heatMap, from2, pn, reach);
        Console.WriteLine();
        Console.WriteLine($"Second shot to pin {pn} from {fromText}: {plan.Yards:0} yds ({Pga2K25.HoleSim.Grounds.Name(plan.Lie).ToLowerInvariant()}), longest club {reach:0} yds [{Pga2K25.HoleSim.AssumptionRow.Tag(sheet[run.Player.Id == "power" ? "player.power.reach" : "player.normal.reach"].Source)}]");
        Console.WriteLine($"  {(plan.Go.InReach ? "Go for the green" : "Can't reach: as close as it goes")}: {plan.Go.Expected:0.00} expected, {plan.Go.GreenHit:P0} on the green, {plan.Go.HazardShare:P0} in hazards");
        if (plan.BestLayup is { } bl) Console.WriteLine($"  Best lay-up: to {bl.TargetYards:0} yds, {Math.Abs(bl.Target.Lat):0} yds {(bl.Target.Lat < 0 ? "left" : "right")} of the tee line: {bl.Expected:0.00} expected, {bl.FairwayShare:P0} find the fairway, {bl.HazardShare:P0} hazards");
        Console.WriteLine($"  => {(plan.ShouldGo ? "GO" : "LAY UP")}, by {Math.Abs(plan.GoGain):0.00} strokes ({plan.Layups.Count} lay-up targets tried)");
        Console.WriteLine("  best lay-up by distance left: " + string.Join("  ", plan.ByDistance().Select(l => $"{l.TargetYards:0} {l.Expected:0.00}")));
        if (secondPng is not null) { File.WriteAllBytes(secondPng, Pga2K25.HoleSim.HoleMapRenderer.RenderSecondShotPng(m, plan, surface)); Console.WriteLine($"Wrote {secondPng}"); }
        Console.WriteLine($"  ({sw.Elapsed.TotalSeconds:0.0} s)");
    }
    if (heat || angles || teeShots || leavePng is not null)
    {
        double stimp = Pga2K25.HoleSim.AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var terr = Pga2K25.HoleSim.ReplayTerrain.Smoothed(course, m, sheet["terrain.smoothing"].Number);
        var surface = Pga2K25.HoleSim.GreenSurface.Build(m, terr);
        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "holesim");
        var (fitted, _) = Pga2K25.HoleSim.ApproachSetup.Build(m, surface, null, sheet, baseline, stimp, cache, wind: wind);
        var ctx = fitted.ForPlayer(sheet, player);
        int pn = Math.Clamp(pin, 1, m.Pins.Count);
        Console.WriteLine();
        if (heat)
        {
            var spots = Pga2K25.HoleSim.ApproachMaps.Spots(m, pn, ctx.Golfer.MaxCarry);
            var map = Pga2K25.HoleSim.ApproachMaps.Heat(ctx, pn, spots);
            Console.WriteLine($"Approach heat map, pin {pn}: {map.Spots.Count} spots every {map.Spacing:0} yds, {map.Samples} shots per aim (9 aims), the best aim on {map.Samples * 3}");
            Console.WriteLine($"  against the baseline from the same lie and distance, this pin plays {Math.Abs(map.MedianGain):0.00} {(map.MedianGain < 0 ? "harder" : "easier")} at the typical spot");
            if (map.BestAngle is { } ba) Console.WriteLine($"  best angle: {ba.Yards:0} yds, {Math.Abs(ba.Where.Lat):0} yds {(ba.Where.Lat < 0 ? "left" : "right")} of the tee line, {map.Relative[ba]:+0.00;-0.00;0.00} against the median spot the same distance away");
            else Console.WriteLine("  no spot is clearly better than the others at its distance: the angle hardly matters for this pin");
            Console.WriteLine("  fairway, same distance (10-yd bands): best side against worst");
            foreach (var b in map.Bands()) Console.WriteLine($"    {b.From,3:0}-{b.To,3:0} yds  {b.Spots,2} spots  best {b.Best.Expected:0.00} at {b.Best.Where.Lat:+0;-0;0}, worst {b.Worst.Expected:0.00} at {b.Worst.Where.Lat:+0;-0;0}  premium {b.Premium:0.00}");
            if (heatPng is not null) { File.WriteAllBytes(heatPng, Pga2K25.HoleSim.HoleMapRenderer.RenderHeatPng(m, map, surface)); Console.WriteLine($"Wrote {heatPng}"); }
        }
        IReadOnlyList<Pga2K25.HoleSim.AngleOption>? angleList = null;
        if (angles || leavePng is not null)
        {
            angleList = Pga2K25.HoleSim.ApproachMaps.Angles(ctx, pn);
            var best = angleList.MinBy(a => a.Expected)!; var worst = angleList.MaxBy(a => a.Expected)!;
            if (angles)
            {
                Console.WriteLine($"Ideal angle into pin {pn} from 150 yds (fairway lie, best aim each), degrees right (+) / left (-) of the line of play:");
                Console.WriteLine("  " + string.Join("  ", angleList.Select(a => $"{a.Degrees:+0;-0;0}° {a.Expected:0.00}")));
                Console.WriteLine($"  best {best.Degrees:+0;-0;0}° ({best.Expected:0.00}, green {best.GreenHit:P0}), worst {worst.Degrees:+0;-0;0}° ({worst.Expected:0.00}): the angle is worth {worst.Expected - best.Expected:0.00}");
            }
        }
        if (teeShots)
        {
            Console.WriteLine($"Tee shots to pin {pn} from every tee (25 aims, 3 yds apart, 300 shots each):");
            foreach (var t in Pga2K25.HoleSim.ApproachMaps.TeeShots(ctx, pn))
                Console.WriteLine($"  {t.Tee.Name,-4} {t.Yards,4:0} yds (plays {t.PlaysLike:0})  best aim {t.Best.Offset.Lat:+0;-0;0} right / {t.Best.Offset.Along:+0;-0;0} long: {t.Best.Expected:0.00}, green {t.Best.GreenHit:P0}; at the pin {t.AtPin.Expected:0.00}; "
                    + (t.StrokesGained is { } sg ? $"SG {sg:+0.00;-0.00;0.00}" : $"start outside the baseline ({t.Coverage})"));
        }
        if (leavePng is not null)
        {
            var leave = Pga2K25.HoleSim.ApproachMaps.Leave(ctx, pn);
            File.WriteAllBytes(leavePng, Pga2K25.HoleSim.HoleMapRenderer.RenderLeavePng(m, leave, surface, angleList));
            Console.WriteLine($"Wrote {leavePng}");
        }
        Console.WriteLine($"  ({sw.Elapsed.TotalSeconds:0.0} s)");
    }
    if (png is not null)
    {
        var best = run.Best;
        var colours = new[] { SkiaSharp.SKColor.Parse("#E06A3A"), SkiaSharp.SKColor.Parse("#1F1D1A"), SkiaSharp.SKColor.Parse("#3A6EA5") };
        var picks = new[] { best.Aim - 20, best.Aim, best.Aim + 20 }.Select(x => run.Aims.FirstOrDefault(a => Math.Abs(a.Aim - x) < 1e-6)).ToList();
        var chosen = picks.Select((a, j) => (Aim: a, Colour: colours[j])).Where(t => t.Aim is not null).ToList();
        var pts = chosen.SelectMany(t => t.Aim!.Samples.Select(s => (s.Finish, t.Colour))).ToList();
        var rings = chosen.Select(t => (Ring(m, t.Aim!.Aim, run.Player.Carry), t.Colour)).ToList();
        File.WriteAllBytes(png, Pga2K25.HoleSim.HoleMapRenderer.RenderPng(m, new() { SelectedPin = pin, Overlay = new(pts, rings) }));
        Console.WriteLine($"Wrote {png}");
    }
    if (json is not null)
    {
        File.WriteAllText(json, System.Text.Json.JsonSerializer.Serialize(new
        {
            course = m.CourseName, hole = m.Number, tee = m.Tee.Name, pin, stamp = new { stamp.ModifiedUtc, stamp.Sha256 },
            readBack = Pga2K25.HoleSim.ReadBack.Rows(m), run.BaselineId, run.TeeExpected, run.Notes, settings,
            aims = run.Aims.Select(a => new { a.Aim, a.ShareByGround, a.MeanYardsLeft, a.MedianYardsLeft, a.MeanSg, a.SgCi95, a.ExpectedStrokes, a.OutsideTableShare, a.TreeShare, a.HighGroundShare }),
        }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Wrote {json}");
    }
    return 0;

    static Pga2K25.HoleSim.FramePoint Ring(Pga2K25.HoleSim.HoleModel m, double aim, double carry)
    {
        var d = m.AimFrame * (1 / m.AimFrame.Length); var r = new Pga2K25.HoleSim.FramePoint(d.Along, -d.Lat);
        return d * carry + r * aim;
    }
}

static int Readiness(string path, string[] rest)
{
    var inv = CultureInfo.InvariantCulture;
    var limits = new ReadinessLimits();
    double? drive = null;
    (double Min, double Max)? tee = null;
    string? json = null;
    bool table = false, macdonald = false;
    var jsonOptions = new System.Text.Json.JsonSerializerOptions
    {
        WriteIndented = true, PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "--drive": drive = double.Parse(Next(), inv); break;
            case "--tee-shot":
                var parts = Next().Split('-');
                tee = (double.Parse(parts[0], inv), double.Parse(parts[^1], inv));
                break;
            case "--limits": limits = System.Text.Json.JsonSerializer.Deserialize<ReadinessLimits>(File.ReadAllText(Next()), jsonOptions) ?? limits; break;
            case "--json": json = Next(); break;
            case "--holes": table = true; break;
            case "--macdonald": macdonald = true; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    if (drive is not null) limits = limits with { TestDriveYards = drive };
    if (tee is { } t) limits = limits with { DesignDriveMinYards = t.Min, DesignDriveMaxYards = t.Max };

    var course = CourseFile.Load(path).ReadModel();
    var report = ReadinessChecker.Run(course, limits);
    Console.WriteLine($"{report.CourseName}: publish readiness from the course file (back tees" +
        (limits.TestDriveYards is double d ? $", {d:0}-yd test drive)" : ", no test drive entered)"));
    foreach (var c in report.Checks.OrderByDescending(c => c.Severity))
    {
        Console.WriteLine($"  {c.Severity.ToString().ToUpperInvariant(),-8} {c.Title}");
        Console.WriteLine($"           {c.Detail}");
        Console.WriteLine($"           {c.Rule}");
    }
    int open = report.Open.Count();
    Console.WriteLine($"{report.Checks.Count - open} of {report.Checks.Count} checks pass; {open} to fix, mark deliberate or confirm in game.");

    if (table)
    {
        Console.WriteLine();
        Console.WriteLine($"Hole Par  Yds Strt  Green sq ft      3-wood {limits.ThreeWoodMinYards:0}/{limits.ThreeWoodMidYards:0}/{limits.ThreeWoodMaxYards:0}  Driver {limits.DesignDriveMinYards:0}/{limits.DesignDriveMidYards:0}/{limits.DesignDriveMaxYards:0}  Start Steady  Tee>green  Relief  Nearest other green  Landing-zone hazards");
        foreach (var h in report.Holes)
        {
            string green = h.GreenEstimated ? "not drawn" : string.Format(inv, "{0,6:N0} {1,5:0.00}x", h.GreenSquareFeet, h.GreenRatio ?? 0);
            bool unbuilt = h.Stations.Count + h.ThreeWoodStations.Count > 0 && !h.FairwayBuilt;
            string Widths(IReadOnlyList<Pga2K25.Readiness.StationWidth> at) => unbuilt && at.Count > 0 ? "not built"
                : string.Join("/", at.Select(s => s.WidthYards is double w ? w.ToString("0", inv) : "-"));
            string wood = Widths(h.ThreeWoodStations), widths = Widths(h.Stations);
            string near = h.NearGreenYards is double ny ? string.Format(inv, "{0,4:0} yds ({1})", ny, h.NearGreenOf == 0 ? "practice" : $"hole {h.NearGreenOf}") : "";
            string relief = h.GreenReliefFeet is double r ? string.Format(inv, "{0:0.0} ft", r) : "";
            string start = h.FairwayStartYards is double fs ? fs.ToString("0", inv) + (h.FairwayStartOverrideYards is not null ? "!" : "") : "";
            string steady = h.WidthSteadiness is double sd ? sd.ToString("0.0", inv) + "x" : "";
            string hz = string.Join("; ", h.LandingHazards.Select(ReadinessChecker.Describe));
            Console.WriteLine(string.Format(inv, "{0,4} {1,3} {2,4} {3,4}  {4,-16} {12,-19} {5,-19} {6,5} {7,6} {8,7:+0;-0;0} ft {9,7}  {10,-20} {11}",
                h.Number, h.Par, h.Yards, h.StraightYards, green, widths, start, steady, h.ChangeFeet, relief, near, hz, wood));
        }
        Console.WriteLine("  Strt: straight-line yards from the back tee. Widths: across the built fairway (not built = no fairway spline by the line). Start: where the main fairway starts (60 = 60 or less). Steady: wide over narrow past 200 yds.");
    }

    if (macdonald && report.Macdonald is { } mac)
    {
        Console.WriteLine();
        Console.WriteLine(string.Format(inv, "Macdonald score {0:0} of 100 ({1:0.0} of {2:0} measurable points). {3}.", mac.Score, mac.Measured, mac.MeasurableWeight, Pga2K25.Readiness.MacdonaldScore.Credit));
        foreach (var g in mac.Lines.GroupBy(l => l.Group))
        {
            Console.WriteLine($"  {g.Key}");
            foreach (var l in g)
            {
                Console.WriteLine(string.Format(inv, "    {0,-36} {1,11}  {2}", l.Name, l.Points is double p ? $"{p.ToString("0.0", inv)} / {l.Weight:0}" : $"- / {l.Weight:0}", l.Earned));
                if (l.Rule.Length > 0) Console.WriteLine($"    {"",-36} {"",11}  {l.Rule}");
            }
        }
    }

    if (json is not null)
    {
        File.WriteAllText(json, System.Text.Json.JsonSerializer.Serialize(report, jsonOptions));
        Console.WriteLine($"Report: {json}");
    }
    return report.Checks.Any(c => c.Severity == Pga2K25.Readiness.Severity.High) ? 1 : 0;
}

static int Estimate(string path, string[] rest)
{
    var options = new EstimateOptions();
    List<int>? holes = null;
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--holes":
                var h = Next();
                holes = h.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : h.Split(',').Select(int.Parse).ToList();
                break;
            case "--cell": options = options with { Terrain = options.Terrain with { CellMetres = double.Parse(Next(), CultureInfo.InvariantCulture) } }; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    var result = EstimateBuilder.Build(path, outDir, holes, options, new SyncProgress(Console.WriteLine));
    foreach (var e in result.Holes)
    {
        Console.WriteLine($"Hole {e.Hole.Number} (par {e.Hole.Par})");
        foreach (var q in e.Quantities)
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-28} {1,12:N1} {2,-6} {3,-9} {4}", q.Item, q.Qty, q.Unit, q.Provenance, q.Basis));
        foreach (var l in e.Lines)
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  ${0,-27} {1,12} {2}", l.Quantity.Item,
                l.Cost is { } c ? c.ToString("N0", CultureInfo.InvariantCulture) : "not priced", l.IsPlaceholder ? "PLACEHOLDER" : l.PriceStatus));
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  Hole-direct total ${0:N0}: {1:P0} on placeholder prices; by quantity {2}",
            e.Total, e.PlaceholderShare, string.Join(", ", e.ShareByProvenance.Select(p => $"{p.Key.ToString().ToLowerInvariant()} {p.Value:P0}"))));
    }
    var s = result.Summary;
    var inv = CultureInfo.InvariantCulture;
    Console.WriteLine();
    Console.WriteLine(result.Partial ? $"Summary for {s.Holes} hole(s) only (partial)" : "Summary");
    foreach (var l in s.CourseWideLines)
        Console.WriteLine(string.Format(inv, "  {0,-40} {1,14:N0} {2}", l.Quantity.Item, l.Cost ?? 0, l.IsPlaceholder ? "PLACEHOLDER" : l.PriceStatus));
    void Line(string label, double v) => Console.WriteLine(string.Format(inv, "  {0,-40} {1,14:N0}", label, v));
    Line("Hole-direct", s.HoleDirect);
    Line("Course-wide", s.CourseWide);
    Line("Hard cost", s.Hard);
    Line("Regional adjustment", s.RegionalAdjustment);
    Line("Escalation to construction midpoint", s.Escalation);
    Line("Contingency", s.Contingency);
    Line("Construction budget", s.Construction);
    Line("Soft costs (design, field rep, permits, owner)", s.Soft);
    Line("TOTAL PROJECT BUDGET (ex. land & buildings)", s.Total);
    Console.WriteLine(string.Format(inv, "  Construction per hole ${0:N0} ({1}, band ${2:N0}-${3:N0}); per acre ${4:N0} over {5:0.0} acres of {6}",
        s.ConstructionPerHole, s.BenchmarkCheck, s.BenchmarkLow, s.BenchmarkHigh, s.ConstructionPerAcre, s.Acres, s.AcresBasis));
    Console.WriteLine(string.Format(inv, "  Hard cost on placeholder prices {0:P0}; by quantity {1}", s.PlaceholderShare,
        string.Join(", ", s.ShareByProvenance.Select(p => $"{p.Key.ToString().ToLowerInvariant()} {p.Value:P0}"))));
    Console.WriteLine();
    Console.WriteLine("Scenarios (total project budget)");
    foreach (var (name, run) in result.Scenarios)
        Console.WriteLine(string.Format(inv, "  {0,-8} {1,14:N0}   construction {2,14:N0}   cut {3,9:N0} / fill {4,9:N0} cu yd",
            name, run.Summary.Total, run.Summary.Construction, run.CutCuYd, run.FillCuYd));
    Console.WriteLine("Fidelity sweep (likely prices; offset added to every zone's natural fidelity)");
    foreach (var p in result.Sweep)
        Console.WriteLine(string.Format(inv, "  {0,6:+0.00;-0.00;0.00}   total {1,14:N0}   earthwork {2,10:N0}   cut {3,9:N0} / fill {4,9:N0} cu yd",
            p.FidelityOffset, p.Total, p.Earthwork, p.CutCuYd, p.FillCuYd));
    return 0;
}

static int Info(string path)
{
    var file = CourseFile.Load(path);
    var c = file.ReadModel();
    Console.WriteLine($"{c.Name}  ({c.Version}, schema v{c.SchemaVersion})");
    Console.WriteLine($"holes {c.Holes.Count}, par {c.Holes.Sum(h => h.Par)}, length {c.Holes.Sum(h => h.RouteLength):0.0} m");
    Console.WriteLine($"height stamps {c.HeightStamps.Count}, surface splines {c.SurfaceSplines.Count}");
    foreach (var h in c.Holes)
        Console.WriteLine($"  hole {h.Number,2}  par {h.Par}  {h.RouteLength,6:0.0} m  tees {h.Tees.Count}  pins {h.Pins.Count}");
    return 0;
}

static int GreensBook(string path, string[] rest)
{
    var options = new GreensBookOptions();
    var terrain = options.Terrain;
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    var outputs = new GreensBookOutputs();
    List<int>? holes = null;
    bool html3d = false;

    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        double NextDouble() => double.Parse(Next(), CultureInfo.InvariantCulture);
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--studies": outputs = outputs with { GreenStudies = true }; break;
            case "--pdf": outputs = outputs with { Pdf = true }; break;
            case "--no-sheet": outputs = outputs with { SheetPng = false }; break;
            case "--mono": options = options with { ColourSlopes = false }; break;
            case "--holes": holes = Next().Split(',').Select(int.Parse).ToList(); break;
            case "--hardness": terrain = terrain with { Hardness = NextDouble() }; break;
            case "--bunker-depths": terrain = terrain with { BunkerDepths = true }; break;
            case "--blur": terrain = terrain with { BlurSigmaMetres = NextDouble() }; break;
            case "--credit": options = options with { Credit = Next() }; break;
            case "--3d": options = options with { Show3D = true }; break;
            case "--3d-sheet": outputs = outputs with { Sheet3DPng = true }; break;
            case "--html3d": html3d = true; break;
            case "--exaggeration":
                double stretch = NextDouble();
                if (!Green3DOptions.Stops.Contains(stretch))
                    throw new ArgumentException($"--exaggeration is one of {string.Join(", ", Green3DOptions.Stops)}");
                options = options with { Exaggeration = stretch };
                break;
            case "--slope-colours": case "--slope-colors": options = options with { SlopeColours = SlopeColoursNamed(Next()) }; break;
            case "--colour": case "--color":
                options = options with { ColourMode = Next().ToLowerInvariant() switch { "elevation" => GreenColourMode.Elevation, "slope" => GreenColourMode.Slope, var c => throw new ArgumentException($"unknown colour {c} (elevation or slope)") } };
                break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    options = options with { Terrain = terrain };

    GreensBookBuilder.Build(path, outDir, options, outputs, holes, new SyncProgress(Console.WriteLine));
    if (html3d) Pga2K25.View3D.Greens3DViewerBuilder.Build(path, outDir, options, holes, new SyncProgress(Console.WriteLine));
    return 0;
}

static SlopeColours SlopeColoursNamed(string name) => name.ToLowerInvariant() switch
{
    "green-red" => SlopeColours.GreenToRed,
    "cream-plum" => SlopeColours.CreamToPlum,
    _ => throw new ArgumentException($"unknown slope colours {name} (green-red or cream-plum)"),
};

static int Calibrate(string coursePath, string capturesPath, string[] rest)
{
    var terrain = new TerrainModelOptions();
    for (int i = 0; i < rest.Length; i++)
    {
        double Next() => double.Parse(i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value"), CultureInfo.InvariantCulture);
        switch (rest[i])
        {
            case "--hardness": terrain = terrain with { Hardness = Next() }; break;
            case "--blur": terrain = terrain with { BlurSigmaMetres = Next() }; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    var course = CourseFile.Load(coursePath).ReadModel();
    var options = new GreensBookOptions { Terrain = terrain };
    var results = Calibration.Evaluate(course, Calibration.LoadCaptures(capturesPath), options);

    Console.WriteLine($"{course.Name}: hardness {terrain.Hardness:0.00}, blur {terrain.BlurSigmaMetres:0.00} m");
    foreach (var r in results)
    {
        string band = r.PercentOfRange < 10 ? "trustworthy" : r.PercentOfRange <= 18 ? "indicative" : "CHECK";
        Console.WriteLine($"Hole {r.Hole,2}: pin fit {r.PinFitMetres:0.00} m, {r.MetresPerPixel * 100:0.00} cm/px, " +
                          $"spot RMS {r.RmsInches:0.0} in = {r.PercentOfRange:0}% of {r.RangeInches:0} in  [{band}]");
        foreach (var s in r.Spots)
            Console.WriteLine($"   label {GreenAnalyzer.FormatFeetInches(s.Label.Inches),6}  model {GreenAnalyzer.FormatFeetInches(s.ModelInches),6}" +
                              $"  edge {s.EdgeDistance,5:0.0} m{(s.Used ? "" : "  (not scored: edge/outside)")}");
    }
    var scored = results.Where(r => double.IsFinite(r.PercentOfRange)).ToList();
    if (scored.Count > 0)
        Console.WriteLine($"Mean {scored.Average(r => r.PercentOfRange):0.0}% of range, worst {scored.Max(r => r.PercentOfRange):0.0}%.");
    return 0;
}

static int Yardage(string path, string[] rest)
{
    var options = new YardageOptions();
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    List<int>? holes = null;
    var outputs = new YardageBookOutputs();
    bool verbose = false;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--holes": holes = Next().Split(',').Select(int.Parse).ToList(); break;
            case "--verbose": verbose = true; break;
            case "--png": outputs = outputs with { Pngs = true }; break;
            case "--no-pdf": outputs = outputs with { Pdf = false }; break;
            case "--pdf": break;   // default; accepted for compatibility
            case "--credit": options = options with { Credit = Next() }; break;
            case "--green-3d": options = options with { Green3D = true }; break;
            case "--pin-arcs": options = options with { PinArcs = true }; break;
            case "--pocket": outputs = outputs with { Pocket = true }; break;
            case "--slope-colours": case "--slope-colors": options = options with { SlopeColours = SlopeColoursNamed(Next()) }; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    if (!outputs.Pdf && !outputs.Pngs && !outputs.Pocket) throw new ArgumentException("--no-pdf needs --png or --pocket, or there is nothing to write");
    YardageBookBuilder.Build(path, outDir, options, outputs, holes, new SyncProgress(Console.WriteLine), verbose);
    return 0;
}

static int CourseBook(string path, string[] rest)
{
    var options = new Pga2K25.CourseCard.CourseBookOptions();
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--credit": options = options with { Credit = Next() }; break;
            case "--tee": options = options with { NotesTee = int.Parse(Next()) - 1 }; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    Pga2K25.CourseCard.CourseBookBuilder.Build(path, outDir, options, new SyncProgress(Console.WriteLine));
    return 0;
}

static int Illustrations(string path, string[] rest)
{
    var options = new IllustrationOptions();
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    List<int>? holes = null;
    var outputs = new IllustrationOutputs();
    bool verbose = false;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--holes": holes = Next().Split(',').Select(int.Parse).ToList(); break;
            case "--verbose": verbose = true; break;
            case "--png": outputs = outputs with { Pngs = true }; break;
            case "--layers": outputs = outputs with { Pngs = true, LayerSheets = true }; break;
            case "--no-pdf": outputs = outputs with { Pdf = false }; break;
            case "--waste": options = options with { Waste = true }; break;
            case "--credit": options = options with { Credit = Next() }; break;
            case "--year": options = options with { Year = int.Parse(Next(), CultureInfo.InvariantCulture) }; break;
            case "--seed-offset": options = options with { SeedOffset = int.Parse(Next(), CultureInfo.InvariantCulture) }; break;
            case "--raynor-font": options = options with { RaynorFont = Next().ToLowerInvariant().StartsWith("cav") ? RaynorFont.Caveat : RaynorFont.ArchitectsDaughter }; break;
            case "--template":
            {
                var kv = Next().Split('=', 2);
                var names = new Dictionary<int, string>(options.TemplateNames) { [int.Parse(kv[0])] = kv[1] };
                options = options with { TemplateNames = names };
                break;
            }
            case "--look": options = options with { Look = Next().ToLowerInvariant() switch { "coore" or "coore-crenshaw" or "cc" => IllustrationLook.CooreCrenshaw, "watercolour" or "watercolor" => IllustrationLook.Watercolour, "fried-egg" or "friedegg" or "fe" => IllustrationLook.FriedEgg, "charcoal" => IllustrationLook.Charcoal, "engraved" => IllustrationLook.Engraved, "raynor" => IllustrationLook.Raynor, "fieldguide" or "field-guide" => IllustrationLook.FieldGuide, "oblique" or "angled" => IllustrationLook.Oblique, "trent-jones" or "trentjones" or "jones" => IllustrationLook.TrentJones, "stone-eagle" or "stoneeagle" => IllustrationLook.StoneEagle, "shackelford" => IllustrationLook.Shackelford, "hazards-book" or "hazardsbook" or "hazards" => IllustrationLook.HazardsBook, var l => throw new ArgumentException($"unknown look {l}") } }; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    if (!outputs.Pdf && !outputs.Pngs) throw new ArgumentException("--no-pdf needs --png, or there is nothing to write");
    HoleIllustrationBuilder.Build(path, outDir, options, outputs, holes, new SyncProgress(Console.WriteLine), verbose);
    return 0;
}

static int Sketches(string path, string[] rest)
{
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    var scans = new List<string>();
    string? sheets = null, check = null;
    for (int i = 0; i < rest.Length; i++)
    {
        if (rest[i] is "-o" or "--out" && i + 1 < rest.Length) outDir = rest[++i];
        else if (rest[i] is "--questions" or "--against-built") check = rest[i];
        else if (rest[i] == "--sheets" && i + 1 < rest.Length) sheets = rest[++i];
        else scans.Add(rest[i]);
    }
    if (scans.Count == 0 && check is null) throw new ArgumentException("give at least one scan (PDF or image)");
    var file = CourseFile.Load(path);
    var course = file.ReadModel();
    string stem = string.Concat((string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(path) : course.Name)
        .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
    var log = new Progress<string>(Console.WriteLine);
    // The Hole sheets build's PNGs, when beside the output, are usually what was printed.
    string built = sheets ?? Path.Combine(outDir, $"{stem} - Hole Sheets");
    string folder = HoleSketches.FolderFor(outDir, stem);
    if (scans.Count > 0)
    {
        var results = HoleSketches.Import(path, scans, folder, new HoleSheetOptions(), log, Directory.Exists(built) ? built : null);
        foreach (var r in results) Console.WriteLine($"{Path.GetFileName(r.Source)} p{r.Page}: {r.Message}");
    }
    if (check == "--questions")
    {
        var review = SketchReview.Load(folder, course);
        Console.WriteLine($"{review.Shapes} shapes read, {review.Clear} clear, {review.Doubtful} guessed at, {review.NotFound} not found: {review.Questions.Count} questions" + (review.OlderImport ? " (imported before the reasons were kept)" : ""));
        foreach (var q in review.Questions) Console.WriteLine($"  {q.Title} {q.Text}");
    }
    if (check == "--against-built")
        foreach (var h in course.Holes.OrderBy(h => h.Number))
        {
            if (SketchComparison.Load(folder, course, file.Description, h.Number) is not { } c) continue;
            Console.WriteLine(c.IsBuilt ? $"Hole {h.Number}: {c.Differences.Count} difference(s). {c.Matches}" : $"Hole {h.Number}: not built yet");
            foreach (var d in c.Differences) Console.WriteLine($"  {d.Note}");
        }
    return 0;
}

static int Compare(string earlier, string later, string[] rest)
{
    string outDir = Path.GetDirectoryName(Path.GetFullPath(later))!; var holes = new List<int>();
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--holes": case "--hole": holes = Next().Split(',').Select(h => int.Parse(h, CultureInfo.InvariantCulture)).ToList(); break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    var c = Pga2K25.CompareSaves.SaveComparison.Of(CourseFile.Load(earlier).ReadModel(), CourseFile.Load(later).ReadModel());
    foreach (string line in c.Lines) Console.WriteLine(line);
    foreach (var h in c.Holes.Where(h => h.Changed))
        Console.WriteLine($"  Hole {h.Number}: raised up to {h.RaisedFeet:0.0} ft, lowered up to {h.LoweredFeet:0.0} ft, {Pga2K25.CompareSaves.SaveComparison.Round(h.SquareYards):N0} sq yds changed");
    foreach (string f in Pga2K25.CompareSaves.SavePictures.Write(c, outDir, holes)) Console.WriteLine(f);
    return 0;
}

static int Variety(string path, string[] rest)
{
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!; var others = new List<string>();
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--with": others.Add(Next()); break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    var b = CourseVarietyBuilder.Build(path, outDir, others, new Progress<string>(Console.WriteLine));
    foreach (var c in b.Others.Prepend(b.Course))
        Console.WriteLine($"{c.Name}: {c.Pairs.Count} of {c.SamePar} pairs alike ({string.Join(", ", c.Pairs.Select(p => $"{p.A.Number} and {p.B.Number}"))}); {c.Bends}");
    foreach (string f in b.Files) Console.WriteLine(f);
    return 0;
}

static int TeeView(string path, string[] rest)
{
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    string? holes = null; int? tee = null; int fromBack = 0; double? trees = null, camera = null, back = null;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        double NextDouble() => double.Parse(Next(), CultureInfo.InvariantCulture);
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--holes": case "--hole": holes = Next(); break;
            case "--tee": tee = int.Parse(Next(), CultureInfo.InvariantCulture) - 1; break;
            case "--from-back": fromBack = int.Parse(Next(), CultureInfo.InvariantCulture); break;
            case "--trees": trees = NextDouble(); break;
            case "--camera": camera = NextDouble(); break;
            case "--back": back = NextDouble(); break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    if (holes is null) throw new ArgumentException("give --holes 7,12, --holes all, or --holes sheet for every hole on one sheet");
    var file = CourseFile.Load(path);
    var course = file.ReadModel(outDir);
    string stem = string.Concat((string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(path) : course.Name)
        .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
    var settings = TeeViewFile.Load(outDir);
    settings = settings with { TreeFeet = trees ?? settings.TreeFeet, CameraFeet = camera ?? settings.CameraFeet, BackFeet = back ?? settings.BackFeet };
    if (holes == "sheet")
    {
        var card = CourseHolesFile.Load(outDir);
        using var all = AllViews.Look(course, file.Description, HoleSketches.FolderFor(outDir, stem), settings, fromBack, card.Tees, card.NameOf);
        foreach (var v in all.Holes.Concat(all.Marked.Where(v => v.From != "")))
            Console.WriteLine($"Hole {v.Number}{(v.From == "" ? "" : $" from {v.From}")}, {v.Yards} yds: {v.Shows}{(v.Hidden == "" ? "" : $". {v.Hidden}")}");
        Console.WriteLine(AllViewsSheet.Write(all, TeeViewSheet.FolderFor(outDir, stem)));
        return 0;
    }
    var numbers = holes == "all" ? course.Holes.Select(h => h.Number).ToList() : holes.Split(',').Select(h => int.Parse(h, CultureInfo.InvariantCulture)).ToList();
    foreach (int n in numbers)
    {
        var (r, sheet) = TeeViews.Build(course, file.Description, n, HoleSketches.FolderFor(outDir, stem), settings, TeeViewSheet.FolderFor(outDir, stem), tee, CourseHolesFile.Load(outDir).Tees);
        Console.WriteLine($"Hole {n} ({(r.Scene.FromSketch ? "sketch" : "as built")}): {sheet}");
        foreach (var row in r.Rows) Console.WriteLine($"  {row.Name}: {row.Value}. {row.Text}");
        foreach (string fix in r.Fixes) Console.WriteLine($"  > {fix}");
    }
    return 0;
}

static int Terrain(string path, string[] rest)
{
    var options = new TerrainMapOptions();
    var sheet = new HoleSheetOptions();
    string? holes = null;
    string? regionShape = null; int regionSeed = 1; double regionKm = 25;
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        double NextDouble() => double.Parse(Next(), CultureInfo.InvariantCulture);
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--holes": holes = Next(); break;
            case "--sheet-grid": sheet = sheet with { GridYards = NextDouble() }; break;
            case "--sheet-side": sheet = sheet with { SideYards = NextDouble() }; break;
            case "--green-inset": sheet = sheet with { GreenInsetYards = NextDouble() }; break;
            case "--no-pdf": sheet = sheet with { Pdf = false }; break;
            case "--no-png": sheet = sheet with { Png = false }; break;
            case "--full-plot": options = options with { Extent = MapExtent.FullPlot }; break;
            case "--buildable": options = options with { Extent = MapExtent.Buildable }; break;
            case "--margin": options = options with { MarginMetres = NextDouble() }; break;
            case "--interval": options = options with { ContourIntervalFeet = NextDouble() }; break;
            case "--index": options = options with { IndexEvery = int.Parse(Next(), CultureInfo.InvariantCulture) }; break;
            case "--shading":
                options = options with
                {
                    Shading = Next().ToLowerInvariant() switch
                    {
                        "relief" => ReliefShading.Relief,
                        "slope" => ReliefShading.Slope,
                        "none" => ReliefShading.None,
                        var t => throw new ArgumentException($"unknown shading {t}"),
                    },
                };
                break;
            case "--ppm": options = options with { PixelsPerMetre = NextDouble() }; break;
            case "--cell": options = options with { Terrain = options.Terrain with { CellMetres = NextDouble() } }; break;
            case "--hardness": options = options with { Terrain = options.Terrain with { Hardness = NextDouble() } }; break;
            case "--large-hardness": options = options with { Terrain = options.Terrain with { LargeBrushHardness = NextDouble() } }; break;
            case "--bunker-depths": options = options with { Terrain = options.Terrain with { BunkerDepths = true } }; break;
            case "--sun-light": options = options with { SunLight = true }; break;
            case "--smooth": options = options with { SmoothMetres = NextDouble() }; break;
            case "--grid": options = options with { GridYards = NextDouble() }; break;
            case "--no-features": options = options with { ShowFeatures = false }; break;
            case "--no-summits": options = options with { ShowSummits = false }; break;
            case "--sea-level": options = options with { SeaLevelMetres = NextDouble() }; break;
            case "--no-water": options = options with { ShowWater = false }; break;
            case "--water-footprints": options = options with { ShowWaterFootprints = true }; break;
            case "--no-drawn-green-sites": options = options with { ShowDrawnGreenSites = false }; break;
            case "--credit": options = options with { Credit = Next() }; break;
            case "--pdf": options = options with { Pdf = true }; break;
            case "--print-dpi": options = options with { PrintDpi = NextDouble() }; break;
            case "--planting": options = options with { Planting = PlantingLayers.All }; break;
            case "--site-inset": options = options with { SiteInset = true }; break;
            case "--region": regionShape = Next(); break;
            case "--seed": regionSeed = int.Parse(Next()); break;
            case "--region-km": regionKm = double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture); break;
            case "--planting-layers": options = options with { Planting = ParseLayers(Next()) }; break;
            case "--trees-one-colour": options = options with { TreesByType = false }; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    if (regionShape is not null) options = options with { Region = CliRegion(path, regionShape, regionSeed, regionKm) };
    if (holes is null)
    {
        TerrainMapBuilder.Build(path, outDir, options, new SyncProgress(Console.WriteLine));
        return 0;
    }
    // Per-hole sketch sheets; the plot map's --interval would be too coarse here, so it applies only if given.
    var numbers = holes.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : holes.Split(',').Select(int.Parse).ToList();
    // The notes column prints the hole design notes saved by the Studio's Readiness page beside the outputs.
    var notes = Pga2K25.Readiness.SheetNotes.Load(outDir, path);
    HoleSheetBuilder.Build(path, outDir, sheet with { Map = options, DesignNotes = notes }, numbers, new SyncProgress(Console.WriteLine));
    return 0;
}

/// <summary>"trees,bushes,grass,flowers,walls" (any of them) as planting layers.</summary>
static PlantingLayers ParseLayers(string list) =>
    list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Aggregate(PlantingLayers.None, (l, name) => l | name.ToLowerInvariant() switch
    {
        "trees" => PlantingLayers.Trees,
        "bushes" => PlantingLayers.Bushes,
        "grass" => PlantingLayers.Grass,
        "flowers" => PlantingLayers.Flowers,
        "walls" => PlantingLayers.Walls,
        "all" => PlantingLayers.All,
        var t => throw new ArgumentException($"unknown planting layer {t} (trees, bushes, grass, flowers, walls)"),
    });

static int Cards(string path, string[] rest)
{
    var config = new CourseCardConfig();
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    bool force = false;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--config": config = CourseCardConfig.Load(Next()) with { }; break;
            case "--formats": config = config with { Formats = Next().Split(',') }; break;
            case "--dpi": config = config with { Dpi = double.Parse(Next(), CultureInfo.InvariantCulture) }; break;
            case "--wind": config = config with { WindFromDegrees = int.Parse(Next(), CultureInfo.InvariantCulture) }; break;
            case "--no-auto-notes": config = config with { AutoHoleNotes = false }; break;
            case "--ocean": config = config with { OceanSide = Next() }; break;
            case "--force": force = true; break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    CourseCardBuilder.Build(path, outDir, config, new SyncProgress(Console.WriteLine), force);
    return 0;
}

static int Difficulty(string path, string[] rest)
{
    var config = new CourseCardConfig();
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    int samples = Pga2K25.HoleSim.CourseDifficulty.DefaultSamples;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--config": config = CourseCardConfig.Load(Next()) with { }; break;
            case "--formats": config = config with { Formats = Next().Split(',') }; break;
            case "--dpi": config = config with { Dpi = double.Parse(Next(), CultureInfo.InvariantCulture) }; break;
            case "--samples": samples = int.Parse(Next(), CultureInfo.InvariantCulture); break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    var built = CourseDifficultyBuilder.Build(path, outDir, config, new SyncProgress(Console.WriteLine), samples: samples);
    var r = built.Result;
    Console.WriteLine($"Power Drive {r.Power.Score:0.0} ({r.Power.ToPar:+0.0;-0.0}), Normal {r.Normal.Score:0.0} ({r.Normal.ToPar:+0.0;-0.0}) on par {r.Par}");
    var index = Pga2K25.HoleSim.CourseDifficulty.StrokeIndex(r.Ranked);
    foreach (var h in r.Holes)
        Console.WriteLine($"  hole {h.Hole,2}  par {h.Par}  {h.Yards,3} yds  power {h.PowerScore:0.00}  normal {h.NormalScore:0.00}  " +
                          $"pins {h.PinRange.Easiest:+0.00;-0.00} to {h.PinRange.Hardest:+0.00;-0.00}  hcp {index[h.Hole],2}{(h.Doubtful ? $"  green {h.SteepGreen:P0} too steep" : "")}");
    return 0;
}

static int Scorecard(string path, string[] rest)
{
    var options = new ScorecardMapOptions();
    string? regionShape = null; int regionSeed = 1; double regionKm = 25;
    IEnumerable<MapThemeKind> themes = Enum.GetValues<MapThemeKind>();
    string outDir = Path.GetDirectoryName(Path.GetFullPath(path))!;
    bool pdf = false;
    for (int i = 0; i < rest.Length; i++)
    {
        string Next() => i + 1 < rest.Length ? rest[++i] : throw new ArgumentException($"{rest[i]} needs a value");
        switch (rest[i])
        {
            case "-o": case "--out": outDir = Next(); break;
            case "--theme":
                // One style, "both", "all", or a comma list ("vintage,routing-plan").
                themes = Next().ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).SelectMany(name => name switch
                {
                    "vintage" => [MapThemeKind.Vintage],
                    "modern" => [MapThemeKind.Modern],
                    "night" or "dark" => [MapThemeKind.Night],
                    "gallery" or "galleryprint" or "gallery-print" => [MapThemeKind.Gallery],
                    "record" or "courserecord" or "course-record" => [MapThemeKind.Record],
                    "club" or "clubmap" or "club-map" => [MapThemeKind.ClubMap],
                    "1974" or "print1974" or "1974-print" or "izatt" => [MapThemeKind.Print1974],
                    "fieldguide" or "field-guide" => [MapThemeKind.FieldGuide],
                    "artisan" or "artisanplan" or "artisan-plan" => [MapThemeKind.ArtisanPlan],
                    "ocm" or "ocmstyle" or "ocm-style" => [MapThemeKind.OcmStyle],
                    "hurdzan" or "hurdzanstyle" or "hurdzan-style" => [MapThemeKind.HurdzanStyle],
                    "wood" or "layeredwood" or "layered-wood" => [MapThemeKind.LayeredWood],
                    "rgd3" or "rgd-style-3" or "siteplan" or "site-plan" => [MapThemeKind.SitePlan],
                    "coore" or "coorecrenshaw" or "coore-crenshaw" => [MapThemeKind.CooreCrenshaw],
                    "sanisidro" or "san-isidro" => [MapThemeKind.SanIsidro],
                    "homecourseprints" or "home-course-prints" => [MapThemeKind.HomeCoursePrints],
                    "holland" or "holland-print" => [MapThemeKind.HollandPrint],
                    "aerial" => [MapThemeKind.Aerial],
                    "compassplaque" or "compass-plaque" or "plaque" => [MapThemeKind.CompassPlaque],
                    "fairwayframe" or "fairway-frame" => [MapThemeKind.FairwayFrame],
                    "hodgemap" or "hodge-map" or "hodge" => [MapThemeKind.HodgeMap],
                    "strantz" or "strantzstyle" or "strantz-style" => [MapThemeKind.StrantzStyle],
                    "illustrated" => [MapThemeKind.Illustrated],
                    "plansheet" or "plan-sheet" or "plan" or "rgd1" or "rgd-style-1" => [MapThemeKind.PlanSheet],
                    "modernillustrated" or "modern-illustrated" => [MapThemeKind.ModernIllustrated],
                    "routingplan" or "routing-plan" or "routing" => [MapThemeKind.RoutingPlan],
                    "portrait" or "courseportrait" or "course-portrait" => [MapThemeKind.CoursePortrait],
                    "travis" or "travissketch" or "travis-sketch" => [MapThemeKind.TravisSketch],
                    "mackenzie" or "mackenziesketch" or "mackenzie-sketch" => [MapThemeKind.MacKenzieSketch],
                    "hanse" or "hansedesign" or "hanse-design" => [MapThemeKind.HanseDesign],
                    "rgd2" or "rgd-style-2" or "grassing" or "grassingplan" => [MapThemeKind.GrassingPlan],
                    "cutten" or "cuttenmap" or "cutten-map" => [MapThemeKind.CuttenMap],
                    "thompson" or "blueprint" => [MapThemeKind.Thompson],
                    "both" => [MapThemeKind.Vintage, MapThemeKind.Modern],
                    "all" => Enum.GetValues<MapThemeKind>(),
                    var t => throw new ArgumentException($"unknown theme {t}"),
                }).Distinct().ToList();
                break;
            case "--landscape": options = options with { Orientation = PageOrientation.Landscape }; break;
            case "--portrait": options = options with { Orientation = PageOrientation.Portrait }; break;
            case "--north-up": options = options with { AutoRotate = false }; break;
            case "--waste": options = options with { ShowWaste = true }; break;
            case "--raw-bunkers": options = options with { MergeBunkers = false }; break;
            case "--bunker-merge": options = options with { BunkerMergeMetres = double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture) }; break;
            case "--no-paths": options = options with { ShowPaths = false }; break;
            case "--pdf": pdf = true; break;
            case "--credit": options = options with { Credit = Next() }; break;
            case "--subtitle": options = options with { Subtitle = Next() }; break;
            case "--title": options = options with { Title = Next() }; break;
            case "--year": options = options with { Year = int.Parse(Next()) }; break;
            case "--no-coast": options = options with { ShowCoast = false }; break;
            case "--location": options = options with { Location = Next() }; break;
            case "--about": options = options with { About = Next() }; break;
            case "--region": regionShape = Next(); break;
            case "--seed": regionSeed = int.Parse(Next()); break;
            case "--region-km": regionKm = double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture); break;
            default: throw new ArgumentException($"unknown option {rest[i]}");
        }
    }
    if (regionShape is not null) options = options with { Watermark = CliRegion(path, regionShape, regionSeed, regionKm) };
    themes = themes.ToList();
    if (themes.Any(MapTheme.PrintsHandicaps) && options.StrokeIndex is null)
        options = options with { StrokeIndex = Pga2K25.HoleSim.CourseDifficulty.TryStrokeIndex(path, outDir, new SyncProgress(Console.WriteLine)) };
    ScorecardMapBuilder.Build(path, outDir, options, themes, pdf, log: new SyncProgress(Console.WriteLine));
    return 0;
}

static int HoleNotesCommand(string path)
{
    var course = CourseFile.Load(path).ReadModel();
    foreach (var n in Pga2K25.CourseCard.HoleNotes.For(course, new Progress<string>(Console.Error.WriteLine)))
    {
        Console.WriteLine($"{n.Hole,2}  {string.Join(" · ", n.Hazards)}");
        Console.WriteLine($"    {n.GreenNotes}");
    }
    return 0;
}

// A generated region from the command line, turned to the plot's surf-prop sea side.
static Region CliRegion(string path, string shape, int seed, double km) =>
    RegionGenerator.Generate(RegionGenerator.Parse(shape), seed, OceanFinder.SeaBearing(CourseFile.Load(path).ReadModel()), km);

sealed class SyncProgress(Action<string> write) : IProgress<string>
{
    public void Report(string value) => write(value);
}

sealed class SyncProgress<T>(Action<T> write) : IProgress<T>
{
    public void Report(T value) => write(value);
}

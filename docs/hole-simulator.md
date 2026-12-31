# Hole design simulator

A test session for **one hole at a time**, on demand, with the game open in playtest. It reads the hole from the `.course` file, asks you to confirm every assumption, plays thousands of tee shots across a range of quality, and values each finish in strokes gained. The aim is to help decide what to test or change on the hole. It doesn't score the design and doesn't predict a reviewer's verdict.

Proposal and mockup: https://claude.ai/artifact/KUGRHi71TAL55uNvtpPUXm. Pilot hole: Pilolcura Analysis hole 8.

## Where it lives

| Piece | What |
|---|---|
| `src/Pga2K25.HoleSim` | The engine: hole model, surface grid, change list, save watcher, baselines, assumption sheet, geometry run, map renderer |
| Studio, "Hole design simulator" | The bar, sections and tabs (`HoleSimViewModel` and its partial files, `Views/HoleSimView.axaml`) |
| CLI `holesim` | The same engine for checks and fixtures. One hole per run; there is no batch or 18-hole mode |
| `assets/holesim/assumptions.json` | Assumption defaults, each with its source tag and date (embedded in the library) |
| `assets/holesim/baselines/*.csv` | Strokes-gained baselines with provenance columns (embedded) |

The app stays analysis-only: the simulator reads course files and never writes them.

## The session

The section has a bar along the top and a steps rail down the left (since 5.4; from 6 Nov 2026 it was three rows of section, step and view buttons, and before that ten numbered steps).

- **The bar:** one line of chips for the hole, tee, pin, player and wind. Each chip shows the current choice and opens the choices when clicked; picking one closes the list. Every view uses them: change the pin there and the green read, approach, map and second shot follow. Changing the hole or tee clears the read-back confirmation and results; changing the pin or player clears results. Beside the chips are the terrain and the save time. **Details** opens the rest: the wind source, the file, save watching, the terrain status and the seed. While setup is unfinished, a chip on the right ("Set up 1 of 4, results are estimates") goes to Set up.
- **The rail** lists every step, grouped:
  - **Set up**, done once per hole: Hole, Assumptions, Live checks, Terrain. The heading counts how many are done ("2 of 4") and each finished step gets a tick. Shots and Hole stay open while setup is unfinished; the set-up chip and every result carry its warnings, and Set up itself says what's left.
  - **Shots**, by what the hole's par has: Drive, Second shot (par 5s), Approach (called Tee shot on a par 3), Green and Sightlines (since 4.7, see [Sightlines](#sightlines-47)). Approach's two views, **Play a shot** and **Map**, sit indented under it.
  - **Hole:** Strategy, Scoring, Sheets and film, and the session Record, whose badge counts the findings to check. The first three have tabs across the top of the page, and each reopens on the tab you left:

    | Page | Tabs | Before the menu was tidied |
    |---|---|---|
    | Strategy | Chosen pin, Every pin and wind, Approach (no Approach tab on a par 3: its tee shot is the approach) | Strategy, and Lines under Shots |
    | Scoring | Every pin, Design changes | Summary, Experiments |
    | Sheets and film | Strategy sheet and pictures, Drone playthrough | part of Strategy, Drone playthrough |
- **Quieter pages:** each page's method paragraph folds under **How to read**, and the extras (See in 3D, Save picture, Send findings to Record) sit in a **⋯** menu beside the page's main button, on Drive, Strategy and Sightlines.

The set-up chip returns to the Set up step last used.

### Set up

- **Hole** (the read back). Par, yards from each tee, aim marker, fairway widths (the yardage book's stations, measured from the tee being played as the measure tool reads them there, to the game's fairway edge 1 m past the drawn spline; the book prints them from the back tee), green depth, front and back, pins relative to the green centre, and bunkers, scrub and water near the line. Anything listed is within 40 yds of the line of play or 12 yds of the hole's own fairway or green, measured in yards from the chosen tee along the tee-to-green line. Surfaces the model has no rule for (waste 15, unknown ids) within 60 yds of the line are listed with a choice of how they play. Every row carries its source tag. Drive can run before you confirm the read-back, but its results are marked estimated until you do.
- **Assumptions.** Every row needs a confirm or an edit. Values confirmed in an earlier session prefill the sheet and show when they were last confirmed, but never skip confirmation. A reused placeholder stays PLACEHOLDER (orange). Values you change in the sheet are tagged PRIOR the next time. Course settings (`greenSpeed`, firmness and speeds) are shown as the file has them, with `greenSpeed` read on Alex's two-point Stimp line; the model doesn't use them yet.
  **Confirm all assumptions** (new in 4.7), beside **Confirm this group**, confirms every row in every group in one click, each value as it stands: no value or tag changes, rows you edited keep your values, and placeholders stay PLACEHOLDER (the note under it counts them). **Undo** takes back only the rows that click confirmed, until you leave the step. `AssumptionSheet.ConfirmAll` / `Unconfirm`.
- **Live checks.** Suggested MEASURE spots along the line (about eight: every 50 yds on a long hole, closer on a par 3, alternating 10 yds either side of the line) plus the green's front and back, shown on a map. The game's MEASURE readout gives the cursor's yards TO TEE (each tee) and TO GREEN (the route's green point) and its height against each tee, so each spot lists its yards to the chosen tee and to the green. Move the cursor until both match. The zero defaults to the chosen tee, which is what the readout shows; the green centre or a pin can be chosen instead. Spot **G** is the green itself: copy GREEN HEIGHT for the chosen tee from the game's tee table, no cursor needed. Type each label as the game shows it: ▲ or + is above, ▼ or − below, `+1'4"` is 16 in, `+1'` is 12 in, a missing sign reads as above, inches of 12 or more are refused, and every value is said back. The model's height for a spot, against the same zero, appears only after its reading is in, so it can't steer what you type. No spot is held back unless you tick it (new in 2.7.0; before, every fourth was): tick Hold back on two or more to test a fitted correction, which is judged only on those. The step also asks how much of the fairway at 300–350 (on a par 3, the green) you can see from the tee: All, Most, Some or None. You can enter up to five drives too: carry, total, and finish side by eye, since playtest shows only carry and total. Their mean and spread are set against the assumed carry. Everything saves as you type to `Hole Sim/HNN live checks.json` beside the products, in world coordinates, so another tee reads the same spots.
- **Live checks from the course file (new in 2.7.0).** The height readings (A and B) can be laid down in the game instead of typed: the measure tool saves each point with the game's own height, and `FileReadings.Match` puts the points to the spots. The pattern is one measure line per hole: start on the chosen tee, click each spot in A in turn (by its TO TEE and TO GREEN yards), then G, then the spots round each pin in B, and save. The order and the number of lines don't matter. Each point goes to the nearest spot within reach (6 yds along the line, 3 for G, 2 for a pin spot), nearest pairs first, one point per spot, and the reading is taken at the point itself, so a click a few yards off a spot costs nothing. A point within 5 yds of the tee is the zero, which is what the game's readout shows; without one, the point on G is the zero, and without that, the point nearest the green (the zero's own row stays empty). Other points within 40 yds of the line, from 10 behind the tee to 25 past the green, are added as extra readings D1, D2… Rows from the file are marked "course file" and can't be typed over; a point deleted in the game empties its row on the next read. The save watcher's reload reads the points again even when nothing else on the hole changed. Readings saved from the file carry `fromFile` in the live checks file, so they are always read again from the course file. Drives and the sightline are still typed.
- **Terrain** (the terrain gate, with the green contours card under it). Each candidate model is compared with your readings, with fit bands of Trustworthy under 10% of the readings' range, Indicative 10–18%, and Check over 18% or with fewer than five readings. The zero counts toward the range. A corrected model is judged only on the readings held back from its fit. Until you pick a candidate, the gate picks the best band, then the lowest error. A pass allows **Use the terrain**. A Check offers **Take more readings**, **Geometry only** or **Override: terrain unverified**, which puts a label on every result.

### Shots

- **Drive** (was Run; the button is **Run drives**). While assumptions or the read-back are unconfirmed, the page says so and offers **Run drives with estimates** and **Review n assumptions**. A run made that way is marked "Estimated" and names what wasn't confirmed; confirm and run again to clear it (`DriveGate`). Aims from 60 yds left to 60 right of the game's aim marker, every 5 yds, 2,000 drives each. Drives land with the player's carry and side spread, then roll by surface until they stop; bunkers, scrub and water stop the ball. On flat ground by default. With the terrain on, carry changes for height (PLACEHOLDER 1 yd per 3 ft the landing sits below the tee), and the ball rolls downhill under gravity. It stops when it is slow and on ground flatter than its friction, the proof of concept's rule. There is no wind yet. Every aim uses the same random draws (paired), and the run is deterministic for a seed. Each finish is valued against the baseline:

  `SG = E(tee, distance to pin) − E(finish lie, distance to pin) − 1 − penalty`

  Distance is straight-line to the pin, in yards (feet on the green). Results show the share of finishes by surface, yards left, SG with a 95% band, expected strokes for the hole (E(tee) − SG) and the share of finishes outside the baseline's rows.
  **See drives in 3D** (new in 4.6) goes to the terrain map with its 3D view on, stands raised behind the tee and replays the best line's kept drives (up to 400): each flight from the tee to its landing, its roll, and a dot where it stops, coloured by the ground it stopped on. The words beside it (the line, fairway share, yards left, strokes gained) are the run's own. **Replay**, **From behind the tee** and **Clear** sit in the 3D view's top-left box; Esc clears too. The flights are drawn at the height and on the curve the simulator checks against trees (`FlightShape`: every full shot peaks about 92 ft up, 63% of the way there), and the drives are the ones the run used, so they carry its placeholder physics. `DriveShots3D` builds the data.

  The view also plays the shots that follow from where the typical drive stops (`SpreadShot.AfterDrive`: the approach, or on a par 5 the second shot or lay-up and the shot in), 160 balls each, and draws **where each shot lands** (`LandingPattern`): a yellow outline round half of the landings and a white outer edge round 49 in 50. **From behind the shot in** stands behind the last of them. If the green is still building, the drives show on their own. The drone playthrough draws the same two outlines as each ball comes down, with a small key, in the page and in the MP4; the shot it plays is still the typical one, with no spread.
- **Second shot** (Stage 4d, par 5s only). On a par 5: go for the green or lay up. From where the best line's drives typically finish (once Drive has run) or from yards and side, for the player in the bar with its longest fairway club, and optionally with wider spreads. It gives the verdict and by how much, going for it (or the longest club at the green when it's out of reach) against the best lay-up, and the best lay-up for each distance left. The map colours every lay-up target against going for it.
- **Approach: Play a shot** (Stage 4b; on a par 3, **Tee shot**). Shots at the green, 600 of them, from a spot you pick to an aim you pick:
  - **From**: yards to the pin and yards right or left of the line of play; on a par 4 or 5, where the best line's drives typically finish (the median of its fairway finishes, once Drive has run); on a par 3, the tee.
  - **Aim**: the best aim (25 tried on a 3-yd grid round the pin, the same shots for each), the pin, the green's centre, an aim distance straight at the pin, or a point so many yards right or left and beyond or short of the pin.
  - **Spreads**: 1 is the bar's player as they are ([The two players](#the-two-players)); 1.5 tries the hole for a weaker one.

  It shows where the shots finish (on the green or not), the share that hold the green, their average distance from the hole, where the misses go, bunker, water and scrub, the expected strokes to hole out and the strokes gained for the shot against the baseline from that lie and distance, with the best aims when it searched. A card underneath shows the fitted golfer against every anchor.
- **Approach: Map** (Stage 4c). For the chosen pin, built in the background when the pin is opened (a few seconds) and kept until the green, the terrain or the assumptions change:
  - **Par 4s and 5s:** the heat map of where to approach from. Every 5 yds of fairway, rough and bunker within the golfer's reach, each spot played with its best of nine aims, coloured against the other spots the same distance from the pin. The best angle is ringed, and a table compares the best and worst fairway spot in each 10-yd band.
    **Picking the spot on the map** (new in 4.7): hovering reads out the spot under the pointer (yards to the pin and side of the line, lie, expected strokes, green hits and how it does against its 10-yd band). A click picks the nearest spot in reach (blue ring, with a line to its best aim) and a card sets it against the best angle, compared band against band so distance drops out. **Play 600 shots from here** opens Play a shot with From set to the new **Picked on the map** choice and plays it; **Grade lines from here** opens Lines and grades the approach from that spot for every pin (**Use yards instead** goes back). **Clear the pick** or Esc clears it. The pick's numbers are the heat map's own, so picking runs nothing new. A pick belongs to its hole, tee and pin. `HoleMapRenderer.HeatView` / `PixelToFrame`, `ApproachSetup.YardsAndSide`.
  - **Par 3s:** tee shots from every tee, 49 aims each, with the best aim, its expected strokes and green hits, the pin itself and strokes gained against the baseline's tee rows.
  - **Every hole:** the leave map (expected strokes still to play by where a shot finishes round the green) with the ideal-angle spokes, and the ideal angle in from 150 yds.
- **Green** (Stage 4a). Expected putts from every spot on the hole's green to the chosen pin, drawn over the green with arrows pointing downhill. Cells too steep for a stopped ball to stay put are hatched. For each pin it shows:
  - the average putts from the whole green
  - the share of the green that needs 2.3 putts or more
  - from 15–30 ft, putts from above the hole against putts from below
  - the slope at the cup, in red when a ball can't stop there

  For the green as a whole it shows its size, Stimp, typical and steepest slope, and how much of it can't hold a stopped ball. Maps build in the background when a pin is opened (a few seconds each), or all at once with **Build every pin**. They are kept until the green, its speed or the putting assumptions change.


### Hole

- **Scoring › Every pin** (Stage 4e; called Summary before). Every pin played 600 times tee to cup for the player in the bar. The drive goes on its best line: the Drive tab's, when it ran for this pin and player, otherwise a quick 400-drive sweep. The par 5 second shot follows the go-or-lay-up plan, approaches use each spot's best aim from the heat map, chips aim at the pin, and putts come from the putting map. Per pin it shows the score (with expected putts, so not a whole number), the score against par, strokes gained off the tee, on approach, around the green and putting (they add up to the hole), fairways, greens in regulation, scrambling (par or better after missing the green in regulation), and birdie and bogey-or-worse shares. Over the pins it shows the average, the hardest and easiest pin, and where most strokes go.
- **Scoring › Design changes** (Stage 4e; called Experiments before). Design changes played against the hole as it is, every pin, with the same draws: the landing zone 5 yds wider and 5 yds narrower each side (par 4s and 5s; the zone is where the player's drives land, from the 10th to the 90th percentile, plus 10 yds), and each hazard near play taken out (the six nearest the landing zone or the green). After you reload a new save while the section is open, your last save against the one before is added at the top, both on the replay's green contours and flat ground outside the green, so only your edit differs. Each shows the change in strokes averaged over the pins, with its paired 95% range and the change per pin, marked easier, harder or no clear effect.
- **Strategy** (5.3). The lines from tee to cup, both pricings, the shot types and whether they hold across pins and conditions: see [Strategy](#strategy-53).
- **Record** (Stage 4e). The session record for this hole and today. Every result is logged as it finishes. The ones worth checking in the game become findings, each with a way to check it:
  - the best drive line
  - a clearly better side of the fairway (0.05 or more against its distance band)
  - an ideal angle worth 0.1 or more
  - a par 3 aim that saves 0.05 or more on firing at the pin
  - every second-shot verdict
  - a pin 0.15 or more harder than the easiest
  - a phase losing 0.15 or more
  - every experiment with a clear effect
  - the Strategy tab's findings, when you send them (see [Strategy](#strategy-53))

  For each finding you pick Not checked, Confirmed in game, Not seen in game or Contradicted, and can add a note. The tab shows how many are still to check. Running the same result again updates the finding's text and keeps your verdict; on a newer save the verdict is marked for checking again.

### Save watcher

The rest of Studio only notices a new course save after backing out to the menu. This section watches the file while it is open: every 2 s it checks the file's time and size, and when a change has held still across two checks, it hashes the file and compares it with what's loaded. A new save is read in the background and compared with the current hole. The banner lists what changed on this hole: tees, pins, aim marker, widths, hazards, surface areas and height brushes near the line. Nothing reloads or runs until you click **Reload this hole**. Reloading keeps confirmed assumptions, asks for the read-back again when surfaces, tees or pins changed, and keeps a one-line summary of the previous results. **Not now** sets the save aside until the file changes again. A waiting save blocks Run drives.

This deliberately replaces the continuation prompt's "no file watcher" rule, at Alex's request (4 Nov 2026). It still never runs anything by itself.

## Terrain

`ITerrainModel` gives ground height in feet relative to the green centre, and slope, in the hole frame. The candidates are:

| Id | Model |
|---|---|
| `replay` | `TerrainReplay` with the books' settings (brush shapes, flatten samples, plot-edge rule), 1 m cells |
| `smoothed-8m` | The replay with an 8 m Gaussian outside the greens and tees, blended back to the replay on the greens (fading over 6 yds) and round every tee (within 8 yds, fading by 16). Tee boxes are small, sharp flats and readings are taken against a tee; smoothed tees put the Pilolcura 8 green 6'2" above T4 instead of the game's 5'7" |
| `…+fit` | Either of those plus a correction fitted to this session's readings: Gaussian-weighted residuals, 25 yd length, shrunk toward zero away from the readings |

The proof of concept's other idea, falloff fitted by brush `type`, is already covered: the replay stamps each brush type's real shape. `TerrainReplay` itself is unchanged, so the books don't move.

### Terrain study (Sangoma, 4 Nov 2026)

`pga2k25 holesim-terrain samples/private/sangoma.course --holes 11,3,4` compares the candidates with Sangoma's 2,290 distance markers, which carry the game's own ground height. The fitted rows simulate a routine session: a correction fitted to the markers nearest the suggested spots (7–10 of them), then tested on every other marker near the line.

| Hole | Candidate | RMS | Share of range | Band | Fairway slope p99 |
|---|---|---|---|---|---|
| 11 (par 3) | replay | 20.8 in | 26% | Check | 41% |
| | smoothed 8 m | 16.9 in | 21% | Check | 32% |
| | smoothed + fit (7) | 16.8 in | 21% | Check | 32% |
| 3 (par 4) | replay | 69.4 in | 64% | Check | 41% |
| | smoothed 8 m | 65.5 in | 61% | Check | 15% |
| | smoothed + fit (10) | 43.8 in | 41% | Check | 16% |
| 4 (par 5) | replay | 38.6 in | 21% | Check | 33% |
| | smoothed 8 m | 26.9 in | 15% | Indicative | 29% |
| | smoothed + fit (10) | 14.5 in | 8% | **Trustworthy** | 29% |

What it says:
- Smoothing never hurt and always calmed the fairway slopes. That suits a ball model whose roll depends on slope.
- A correction from about ten readings helped on the two longer holes. A 25 yd length did best of 25, 40, 80 and 150 yds. A 16 m smoothing was no better than 8 m.
- Sangoma's replay is far off on holes 3 and 11 (its ground was built with big soft brushes; the replay is known to be about 2.3 m RMS on its markers), and nothing passes there. The gate holds those holes to geometry only, which is the intended behaviour.
- Pilolcura hole 8, from Alex's first MEASURE screen (4 Nov 2026): the game's TEE HEIGHT for the four tees (67'4", 67'7", 67'7", 67'6") matches the replay's absolute heights to about an inch, so the game and the model share one datum. GREEN HEIGHT against each tee (▲5'9", ▲5'6", ▲5'6", ▲5'7") matches the read-back's tee elevations to about an inch. The cursor in the same screen sat 179/201/217/232 yds from the four tees, which fixes it about 230 out and 34 left of the line (to 0.1 yd). It read ▲0'7" against Blue: the smoothed model says +9 in there, the plain replay +27 in. `HoleSimTerrainTests` keeps these as a check.

The study takes about a minute: most of it is tracing Sangoma's water once per course, which the simulator and Studio do only once per course.

## Greens (Stage 4a)

- **Green roll.** The rolling friction comes from the Stimp reading (`greenSpeed` on Alex's two-point line): a ball released at the Stimpmeter's 1.83 m/s rolls the Stimp distance, so Stimp 10.3 gives 0.054. The same friction is used for drives that reach a green; the old green friction row is now bounce only (`ground.greenBounce`). How the game's greens roll isn't known, so this is a PLACEHOLDER row.
- **The green.** The green cells are the green surface connected to the green point, from the hole's grid. Heights and slopes are sampled once onto a half-yard raster (`GreenSurface`), so putts can roll thousands of times quickly.
- **Putting model** (`PuttingModel`):
  - Putts roll with that friction and gravity down the slope. The hole (4.25 in) drops a ball passing over it slower than 1.3 m/s, and a stopped ball stays put on slopes up to 1.15 × the friction.
  - The golfer reads each putt. For each pace from very soft to firm, it finds the middle of the aims that hole a perfect stroke, then picks the pace and aim that do best under the golfer's own errors, using the same random draws for each.
  - Pace error scales with the flat-green speed for the distance, because feel is for distance. So a soft downhill putt carries a larger share of error.
  - A miss costs one stroke plus the expected putts from where it stops, on a flat-green curve.
- **Fitted to the anchors.** The aim and pace errors are fitted, by a coarse then fine search on a flat green, to the baseline's own green rows, never to values interpolated between them. On the shipped anchors that is 1.04 at 3 ft and 1.62 at 10 ft, against 1.04 and 1.61, with an aim error of 1.4° and a pace error of 10%. The contours then decide every other spot.
- **The green gate.** Live checks suggest two or three readings per pin: about 4 yds above the pin and 4 below on its fall line, plus one across the slope. None is held back unless you tick it; the fitted green is judged only on held-back readings, so tick two or more to test it. The readings are compared against G, the green spot read from the tee table, so the tee's height drops out. The candidates are:
  - the replay's contours
  - the contours scaled by k, fitted to the readings by least squares and faded out over 3 yds of fringe so the green edge gets no false step (the game may smooth drawn greens)
  - a flat green

  It uses the same bands as the fairway gate, judged on at least 4 readings and at least 3 in of relief. A green rated Check still gets its putting maps, labelled "contours unverified".

Prototype figures on Pilolcura (the replay contours, before any green readings):

| Hole | Green | Slope typical / steepest tenth | Too steep to hold | Pins |
|---|---|---|---|---|
| 8 (par 4) | 577 sq yd | 2.6% / 4.7% | 1% | average putts 2.16, 2.19, 2.24, 2.75; pin 4 sits on the falling front left |
| 12 (par 3) | 271 sq yd | 4.0% / 13.1% | 30% | pin 4's cup slope is 14.1%, steeper than a ball can stop on |

Hole 12 is the one to read in the game: either the green really is that steep, or the game smooths drawn greens and the scaled candidate will show by how much.

`pga2k25 holesim <file.course> --hole 8 --green [--green-png file.png --pin 4]` prints the same figures and draws a pin's map.

## Approach shots (Stage 4b)

- **The shot.** The golfer aims at a point and works out the plays-like distance, adding 1 yd for every 3 ft the target sits above the ball. It plans a release (5% of the shot, between 1 and 14 yds; chips release more: a 20-yd chip a quarter of its length) and carries the ball short of the aim by that much.
  - The carry spreads long and short, and side to side, by a share of the shot's length that grows past 150 yds, plus a small spread every shot has. Rough, sand, scrub and the tee multiply it.
  - The ball lands at the speed that would roll the planned release on a flat green, then bounces and rolls on the ground under it: on the green's contours, with the green's Stimp friction; elsewhere on flat ground (or the gated terrain) with each surface's friction. A ball landing into a slope holds; one landing on a downslope runs on. Bunkers, scrub and water stop it where it lands.
  - The golfer can't hit further than its reach: past it, it lays up. A shot at a target out of reach spreads like the longest shot the lie allows, not like one as long as the target (6.3.3; before, a play-out stranded off the heat map, aiming at a pin 300+ yds away from scrub or native, spread wider each shot until the ball left the course, which crashed Strategy's Grade every condition on terrain-on holes in the H wind).
- **What a shot leaves.** On the green: the putting map (Stage 4a). Within 35 yds of the green: a short-game map, built once per pin, of expected strokes from every chip-and-pitch spot (the best of five aims round the pin, then the putting map or the baseline). Further away, the baseline for the lie and distance; water adds its penalty stroke.
- **The golfer, fitted to the anchors** (`GolferCalibration`). On a plain calibration hole (flat, a 34-yd fairway with rough either side, a round 26-yd green with the pin in the middle) the golfer plays out from every one of the baseline's 21 rows off the green. Tee rows beyond its reach start with a Tour drive; otherwise it goes at the pin when in reach and lays up leaving at least 40 yds when not, then putts with the fitted putter. Its spread, spread floor, long-shot growth, rough, sand, recovery and tee multipliers, reach, recovery reach and Tour drive carry are fitted (Nelder–Mead in two passes, the same random draws every try, kept inside plausible ranges) until the averages match the anchors. The residuals are reported on fresh draws. The fit takes about 2 seconds and is kept in `%AppData%\CourseDesignerStudio\holesim\golfer-fit-<key>.json`, keyed by the baseline rows, the putter, the ground rules, the shot rules and the starting values.
- **On the shipped anchors** (Stimp 10.3): RMS 0.11 strokes. Every fairway, rough and tee row from 100 to 240 yds is within 0.15. The worst rows are recovery at 100 yds (−0.32: the simple golfer either goes for the green or lays up, while a real recovery is often blocked) and sand at 540 (−0.22). Without the plausible ranges the fit reaches RMS 0.09, but only with a recovery spread ten times the fairway's, so the ranges stay. The fitted reach, about 210–230 yds, is shorter than a Tour 3-wood. That is what makes 240-yd shots from the fairway as hard as the anchors say, and the par 5 second shot (4d) will need the player's real club distances instead.
- The side spread is kept at 0.78 of the long-and-short spread (the anchors can't tell them apart), and heavy rough isn't fitted (no anchor covers it). Both are PLACEHOLDER rows in the new Approach group, with the release and plays-like rules.

Figures on Pilolcura (green contours unverified, flat outside the green):

| Hole | From | Pin | Green hit | Proximity | Expected | SG for the shot |
|---|---|---|---|---|---|---|
| 8 | 153 yds, fairway, best aim (3 right, 3 beyond) | 1 | 78% | 24 ft | 3.21 | −0.17 |
| 8 | 143 yds, the best drive's typical finish, at the pin | 1 | 74% | 22 ft | 3.17 | −0.17 |
| 12 (par 3) | the tee, 168 yds, best aim | 1 | 20% | 24 ft | 3.98 | −0.90 |
| 12 (par 3) | the tee, 179 yds, best aim | 4 | 18% | 34 ft | 4.55 | −1.44 |

Hole 12's replay green sheds most shots (30% of it is too steep to hold a ball) and its pin 4 can't be played at all, so its numbers say "read this green in the game" more than anything about the hole.

`pga2k25 holesim <file.course> --hole 8 --approach --from 153[,side] --aim best|pin|centre|right,long [--aim-distance 150] [--approach-png file.png]` prints the golfer fit and the run; `--from tee` plays a par 3 tee shot.

### The two players

Power Drive and Normal differ on every shot but the putts, not only off the tee (`ShotContext.ForPlayer`):

- **Power Drive** is the golfer fitted to the anchors above, with its own drive (320 yds carry) and reach.
- **Normal** is a good amateur who scores 70 to 83. It has its own bag (`ClubBag.Normal`: driver 260 yds carry, 7-iron 172, pitching wedge 135), its own reach (250 yds) and its own misses on every club (`MissPattern`), and putts like the fitted golfer.

Normal's misses are given as outer edges at each carry: how far left and right, short and long almost every swing stays inside. They fall short far more than long, so a shot is drawn from two half bell curves that meet at the target (`SplitMiss`). The edges are 2.5 spreads out up to 135 yds, easing to 1.8 at 260. The rough widens them by 1.2; under 88 yds they blend into the fitted golfer's chips and pitches, 2.3 times as wide.

Those numbers were set against Broadie's 2008 study of real shots. On the calibration hole:

| Golfers who score 70 to 83 | Broadie | Normal |
| --- | --- | --- |
| Greens hit, 125 yds, fairway | 63% | 64% |
| Greens hit, 125 yds, rough | 53% | 53% |
| Median miss, 125 yds, fairway / rough | 8.7% / 10.4% | 7.5% / 9.8% |
| Median miss, 40 yds, fairway / rough | 13.8% / 15.4% | 12.8% / 15.4% |

(Broadie's rows cover 100 to 150 and 20 to 60 yds.) Before this, Normal hit the fitted golfer's irons: 88% of greens from 125 yds.

- **Roll by club.** Every tee club used to run 31 yds on a plain fairway, a 5-iron as far as a driver. Now Power Drive's roll 31, 24 and 15 yds (driver, 3-wood, 5-iron) and Normal's 21, 16 and 10. The hop and the run both shrink by the same share.
- **One bag.** The Shot variety card and the playthrough's club names read the same `ClubBag`. Power Drive's 3-wood off the tee goes 290 yds in all (266 carry, 24 roll; it was 309), as in the bag. Its 5-iron off the tee still goes further in the simulator (245 yds in all) than the bag says (228).
- **Your own numbers.** A value you typed stays. A default you had only confirmed as it stood gives way to a newer default.

All of it is PLACEHOLDER until measured in the game: the `player.normal.*` and `player.*.roll` rows of the **Player** group.

## Approach maps (Stage 4c)

- **Every pin side by side.** Shots › Approach › Map opens with a column per pin. At the top of each is the pin's card (the numbers are the [strategy sheet](strategy-sheet.md)'s): the green turned so play runs left to right, a spoke for each direction in coloured against the best, and the sentence saying where to come in from and what the wrong side costs (`PinAngles`, shared with the sheet). Below it is the pin's heat map, then its best spot and what that's worth. The heat maps share one frame round every pin's spots (`HoleMapRenderer.CommonHeatFrame`), and the columns one width, so the maps are the same size with their yard lines level and a spot sits at the same height in every column. **Open details** shows that pin's heat map, tables, leave map and ideal angle below, as before. One background job builds every pin, the open pin first, and the columns fill in as each finishes; only the pins opened in detail go into the session record. On a par 3 the columns show the card, drawn from the tee shots, and the best tee aim, with no heat map. The cards use the angles this step plays (every 15° out to 75°), so a pin can read differently from its strategy sheet card, which uses the sheet's own settings.
- **The heat map** (`ApproachMaps.Heat`). Spots every 5 yds on fairway, rough and bunkers within 45 yds of the line of play, from 40 yds out to the golfer's reach. At each spot, nine aims round the pin (3 × 3, 4 yds apart) on 200 shots, then the best of them on 600 fresh shots; every spot uses the same draws. On Pilolcura hole 8 that is about 450 spots, about 1 s from the command line. A hole's shot context keeps the map for each pin (`ShotContext.HeatMap`), so the whole-hole play-outs, the second shot and the map itself share one build.
- **Colour by angle, not distance.** Each spot is compared with the median spot in its own 10-yd distance band. Against the baseline instead, the colours followed distance: the model's curve and the baseline's don't match at every distance. So green on the map means "better than other spots this far out", which is the side, the angle and the lie. The best angle is the fairway spot, 60 yds or more out, furthest ahead of its band, and only when that's at least 0.03 strokes (smaller is within the run's noise).
- **Harder than Tour overall.** Nearly every spot plays worse than the baseline from the same lie and distance (Pilolcura hole 8: −0.17 for pin 1, −0.58 for pin 4). The golfer was fitted on a flat, round green, so real greens with contours and surrounds always read harder. The map states that offset in words and colours only the differences.
- **The leave map** (`ApproachMaps.Leave`). Expected strokes still to play from every yard within 35 yds of the green: the putting map on it, the short-game map round it, water and scrub with their penalty. Coloured on the map's own range (5th to 95th percentile), so where to leave it shows even when everything off the green is costly.
- **The ideal angle** (`ApproachMaps.Angles`). Shots into the pin from 150 yds, from the line of play and every 15° either side out to 75°, all from a fairway lie with the same draws and each direction's best aim. Spots off the course are played as if they were fairway, so only the green and its surrounds count. The spokes on the leave map show them: the ideal one in ink, the others coloured against it.
- **On a par 3** the angles are played from the chosen tee's own distance and measured against the back tee's line, so the ideal direction belongs to the green and doesn't turn with the tee (`ApproachMaps.BackTeeLine`, `AngleOf`). Each tee's own line into the pin is drawn in blue (the chosen tee's heavier), the table marks where the chosen tee comes in, and the summary says how far that is from the ideal. Changing the tee rebuilds the map at the new distance. On Pilolcura hole 3, pin 1, the four tees are within 5° of each other. From T1 (178 yds) the tee shot comes in 0.15 off the ideal, which is 75° left of T4's line; from T4 (210 yds) it's 0.05 off. A tee shot more than 0.1 off the ideal becomes a finding in the record.
- **Par 3 tee shots** (`ApproachMaps.TeeShots`). From every tee, 49 aims (7 × 7, 4 yds apart, out to 12 yds from the pin) on 300 shots each.

Figures on Pilolcura (green contours unverified):

| Hole | Pin | What the maps say |
|---|---|---|
| 8 | 1 (centre) | The angle hardly matters: best and worst spots at the same distance differ by 0.04–0.10. From 150 yds, best straight down the line (3.20), worst from 75° right (3.43). |
| 8 | 4 (front left) | The left side is worth 0.10–0.14 strokes from 90–170 yds; best angle 91 yds out, 38 yds left of the tee line. From 150 yds, best from 15° left (3.60), worst from 75° right (3.81). |
| 3 (par 3) | 4 (front left) | Best aim 8 yds right and 8 long, 3.74–3.83 from the four tees; firing at the pin costs about 0.2. Best approached from 45° right (3.54, 66% on the green), worst from 45° left (3.92). |

Hole 3 is the par 3 test green for now: its cup slopes are all under 1.2%, against hole 12, whose replay green is too steep to trust until it's read in the game.

`pga2k25 holesim <file.course> --hole 8 --pin 4 --heat [--heat-png heat.png] --angles [--leave-png leave.png]` and, on a par 3, `--tee-shots`.

## Par 5 second shot (Stage 4d)

- **The choice** (`SecondShot.Plan`). From a spot after the drive, the player can do one of two things:
  - **Go:** take its longest fairway club at the green, with the best of nine aims round the pin, 4 yds apart. When the green is out of reach, the same club "as close as it goes".
  - **Lay up:** aim at any fairway spot of the approach heat map that is in reach, at least 40 yds from the pin, and on the golfer's side of the green.

  Every option is played with the same shots (150 each, the best go aim and the best five lay-ups again on fresh shots).
- **Valued by the shot it leaves.** A finish is worth the putting map on the green, the short-game map round it, the approach heat map's value for that spot (its own best third shot) on the fairway, rough and bunkers, and the baseline anywhere else, with water's penalty. So a lay-up wins only if the third shot it leaves, misses included, beats going for it.
- **The longest club** is a new Player row for each player: Power Drive 265 yds and Normal 250 (a 3-wood; 240 before), carry and roll, both PLACEHOLDER until set from the game's club distances. The golfer fitted to the anchors only reaches about 230 yds, which is right for matching the anchors but too short for a par 5 second shot, so the player's own club decides reach here. The spreads are the player's own ([The two players](#the-two-players)).
- **Checked on a test hole:** with nothing round the green it goes for it; with water round the sides and back and wider spreads (×1.5) it lays up, because the go shots find the water and the lay-up doesn't.

Figures on Pilolcura (green contours unverified, flat outside the green), from the best drive's typical finish:

| Hole | Player | Pin | From | Verdict |
|---|---|---|---|---|
| 10 | Power Drive (265) | 1 | 204 yds | go, by 0.28 (55% on the green) |
| 10 | Power Drive, spreads ×1.5 | 4 | 188 yds | go, by 0.34 |
| 10 | Normal (240) | 4 | 247 yds, out of reach | the longest club as close as it goes, by 0.15 |
| 10 | Power Drive | 4 | 300 yds (set by hand) | lay up to 41 yds, by 0.05 (lay-ups from 40 to 100 yds all within 0.05) |
| 1 | Power Drive | 1 | 280 yds, scrub round the green | go, by 0.07; by 0.02 with spreads ×1.5 |

Pilolcura has no water near its par 5 greens, so going for it nearly always wins, by less where scrub or bunkers guard the green. The best lay-up is always the shortest allowed, because nothing near these greens makes a full wedge distance worth more than a short pitch.

`pga2k25 holesim <file.course> --hole 10 --pin 4 [--player normal] --second-shot [--from 230[,side]] [--second-png file.png]`.

## Whole holes and experiments (Stage 4e)

- **Play-out** (`HolePlay.Play`). Par 4s and 5s start with the player's drive (`GeometryRun.Drive`: the Drive tab's physics and draws, in the same order); par 3s with the best of 49 tee aims. Water costs its penalty and the next shot is played from rough at the spot. A shot that starts within the short-game map counts as around the green; the rest are approaches (a par 3 tee shot is an approach, as in Broadie's split).
- **Strokes gained by phase.** Every shot is scored against the baseline from its start and finish, and the putts against the baseline's green rows, so the phases telescope: they add up to E(tee) less the score, exactly (the tests check it to 1e-9).
- **Experiments** (`Experiments`). Surface edits only: `WidenFairway` turns rough, heavy rough and native within N yds of the fairway into fairway between two distances (or fairway within N yds of its edge into rough), and `RemoveHazard` turns one hazard's connected piece (found again from a seed cell kept with each hazard) into rough. The edited hole (`HoleModel.WithGrid`) keeps its green, golfer and putting maps; its short game and heat maps rebuild on the new surfaces. Both versions play the same draw numbers, and the 95% range comes from the spread of the paired differences.

On Pilolcura hole 8 (Studio, Power Drive, green contours unverified, flat outside the green):

| Pin | Score | SG tee | Approach | Short | Putting | GIR |
|---|---|---|---|---|---|---|
| 1 (centre) | 4.22 | +0.29 | +0.10 | +0.20 | −0.39 | 71% |
| 2 | 4.29 | +0.30 | −0.03 | +0.33 | −0.41 | 69% |
| 3 | 4.35 | +0.31 | +0.05 | +0.24 | −0.47 | 70% |
| 4 (front left) | 4.69 | +0.27 | −0.10 | −0.04 | −0.48 | 40% |

Pin 4 plays nearly half a stroke harder than pin 1, and putting is where most strokes go on every pin: the putting model on these contours is harder than the baseline's green rows, which is why reading the greens in the game matters. Experiments on the same hole: the landing zone 5 yds wider each side −0.021 ± 0.008, 5 yds narrower +0.039 ± 0.015; taking out any one hazard changes nothing for Power Drive, whose best line lands past them all. In a debug build the summary took 22 s and the eight experiments 156 s.

`pga2k25 holesim <file.course> --hole 8 [--player normal] --whole [--experiments]`.

## Session record

`SessionRecord` is saved as you go to `<products>/Hole Sim/HNN session YYYY-MM-DD.json` beside the live checks (Alex's choice, 6 Nov 2026), with a Markdown copy of the same name to read or share. It holds:
- the course, hole and par, when the session started and was last updated, and the baseline
- every course save the results ran on (time and short hash)
- the placeholder values in use
- each result (time, kind, title, headline lines and its warning badge)
- the findings with their verdicts and notes

Opening the same hole again the same day carries on the same record; a new day starts a new file. A finding keeps a stable id per result (for example `summary.pins.power` or `map.ideal.4`), which is how a rerun updates it instead of adding another.

## Strokes gained

The method follows Broadie, as set out in the Strokes Gained method prompt (4 Nov 2026):

- Positive = strokes gained against the baseline, negative = lost. Every result states the baseline id.
- Baselines are CSVs with provenance columns (`baseline_id, lie, distance, unit, expected, source, source_type, retrieved`). Values are interpolated linearly between published points. A distance outside a lie's rows is flagged (`BelowTable` / `AboveTable`) and valued at the nearest row, never extrapolated. Local reversals are reported as anomalies, not smoothed.
- Lies: tee, fairway, rough, sand, recovery, green. Yards off the green, feet on it. A table that mixes baselines or units is rejected.
- The shipped baseline, `pga-tour-anchors`, holds only the 23 anchors the prompt lists, quoted from Broadie by **secondary sources**. It is sparse and labelled PLACEHOLDER in the assumption sheet. Replace it with the full table from *Every Shot Counts* or Broadie (2012) when supplied; don't fill gaps from memory or scale it into a handicap table.
- How the simulator's grounds score is an assumption: native and heavy rough as rough, scrub as recovery, water as rough plus one penalty stroke (all PLACEHOLDER).

Tests cover the prompt's acceptance tests A (four-shot birdie, +0.65), B (OB, −2.00) and C (interpolation and coverage), plus the telescoping invariant. Tests D–G concern imported round data, which the simulator doesn't use.

## Wind (4.5)

The bar has a **Wind** choice beside the player. Every view uses it: the drive sweep, the second shot, approaches, the approach maps and the whole hole. Changing it clears results like changing the player, and every result title says the wind it was run in.

- **Calm** is what the simulator did before 4.5, and the results are unchanged.
- **Prevailing** is the busiest direction on the course's wind rose, at that direction's usual speed (the share-weighted middle of its speed bands), e.g. "from NW 14 mph" on Sagan-Khushun.
- **Set…** is the game's way (since 4.6): one of its eight directions and a strength, L, M, H or VH. **The game names the direction the wind blows toward**, so "toward SE" blows from the north-west. The mph for each strength comes from the **The game's wind strengths** row (5, 10, 18, 25 mph, PLACEHOLDER until measured).

Labels say which convention they use: rose winds read "from NW 14 mph", winds set the game's way read "toward SE, M (10 mph)".
- **Across the year** gives every shot its own wind, drawn from the rose as often as each direction and speed blows (calm hours included). The results are the hole as it plays over a season. Each shot's wind comes from that shot's own random draws, so paired aims still compare fairly.

The rose is the Place card's (`Place.json`): the real hourly record for a real place, else the climate model, as on the course card and scorecard maps. A course without one offers only Calm and Set….

**How the wind moves a shot**: the Wind assumption rows, all PLACEHOLDER until measured in playtest.

| Row | Default | Meaning |
|---|---|---|
| Head wind: carry lost | 1 % per mph | a 10 mph head wind takes 10 % off the carry |
| Tail wind: carry gained | 0.5 % per mph | a tail wind helps half as much |
| Cross wind: drift, driver | 0.54 % per mph | a 10 mph cross wind drifts a 260-yd drive about 14 yds |
| Cross wind: drift, every other club | 0.85 % per mph | the same wind drifts a 172-yd 7-iron about 15 yds: more for its length |
| Golfer misjudges the wind by | 25 % of its effect (SD) | for every shot except the drive |
| Wind curve: power, rates hold at | 1.3, 10 mph | the rates above hold at 10 mph; the effect grows as the wind's speed to the power 1.3, so 20 mph does more than twice 10 mph (5.1) |
| Short shots feel less wind | under 100 yds, 60 % at 0 yds | short shots fly lower, where the wind is weaker (5.1) |
| Head wind readings | 0, 0, 0, 0 (not read) | carry lost (% of calm carry) at L, M, H, VH; two or more replace the head-wind rate and the power (5.1) |

- **Drives** take the wind in full: a driver can't be clubbed for it. The sweep across aims finds the best line in the wind, so in a cross wind the best aim moves into it.
- **Every other shot** (approaches, chips, par 5 second shots) allows for the wind. The golfer clubs up or down so the ball lands where planned, as far as the longest club reaches, and aims off for the drift. Then they misjudge the wind by the last row's share of its effect. Into a strong wind a long shot can come up short when the club runs out. Otherwise the wind adds spread, not a bias.
- Putts ignore the wind. Roll after landing is unchanged.
- In the session record a finding made in a wind gets its own entry ("In the wind (from NW 14 mph): …"). A verdict on the calm hole doesn't carry over to a windy one.

To measure the push in playtest, hit the same club in calm and into or across a known wind, and type the difference into the rows. Values you change are tagged ALEX and kept for the next session like the other rows.

On Cassimbo hole 3 from T4 (Power Drive, flat ground, Sagan-Khushun's rose as a stand-in, placeholder push), the best drive line moves from 20 yds left of the marker in calm to 40 yds left in a wind from NW at 14 mph. A NE 15 mph wind costs about 50 yds of drive.

## Lines (4.6)

Line grading asks, in strokes, how many plays are worth taking from a spot, and whether the hole has a single ideal line. It had its own Lines page under Shots; it is now part of **Hole › Strategy**. The tee shot's lines are on **Chosen pin** and **Every pin and wind**, and the approach's on **Approach**.

- **What it tries.**
  - On a par 4 or 5, the tee shot tries the driver (the bar's player), then 3-wood and 5-iron lay-ups across the aim sweep. Lay-ups play like drives, with the club's own carry, spreads and roll.
  - **Approach** tries a 9 × 9 grid of aims, 5 yds apart round the pin, from a spot on the line of play the yards you type from the pin.
  - On a par 3 the tee shot is graded as an approach from the tee.
- **Cost and bands.** Each play's cost is its expected strokes less the best play's. The bands are Best (≤ 0.03), Good (≤ 0.15, a real alternative), Questionable (≤ 0.30), Costly (≤ 0.60) and Big mistake.
- **Noise.** A play counts as **viable** when its cost, less its own noise, is no more than 0.15.
  - On approaches the noise is the 95 % range of the paired difference from the best aim, since every aim plays the same shots.
  - On tee shots it is each aim's own 95 % range, which is small.
- **Lines.**
  - On the tee, a line is neighbouring viable aims with one club.
  - On approaches, a line is a group of touching viable aims (side by side or one behind the other).
  - Lines are lettered A, B, C… from the cheapest.
- **The flag.** A **single ideal line** means one line, with every other play at least 0.30 behind. It is judged per condition, that is per pin and wind. One line with the next play closer than 0.30 isn't flagged. A spot where every aim tried is viable reads **Forgiving**.
- On the Approach tab, **Grade the approach** grades each pin in the bar's wind. The table under the chart shows each pin's lines and flag; the chart and map show the bar's pin.
- **Grade 8 winds** repeats the bar's pin with the game's wind at H blowing toward each of its eight directions.
- When the best play is at the edge of the aims tried, the note says the true best may lie further out.
- A single ideal line goes in the session record as a finding to check in playtest.
- **Assumption rows.** The 3-wood and 5-iron use the **Power Drive / Normal: 3-wood (5-iron) off the tee** Player rows: carry, carry spread and side spread, PLACEHOLDER until measured. The **roll after a tee shot** row gives the driver, 3-wood and 5-iron each their own roll. The driver keeps the player's own rows. Line grading doesn't change any other step.

On Cassimbo hole 3 from T4 (Power Drive, flat ground, placeholder physics), priced by the drive only as before 5.3:
- **In calm:** one driver line, aims 40 yds left to 5 right of the marker. The next play costs 0.16, so it isn't flagged.
- **In the game's wind at H:** the 3-wood becomes a second line in six of the eight directions (costs 0.08 to 0.14). The driver's best aim swings from 50 yds left (toward E) to 15 right (toward W).

## Sightlines (4.7)

**Shots › Sightlines** shows what a golfer standing on the tee can see of the hole. It is worked out when the tab opens, for every tee, in under a second a tee (`Sightlines.FromEveryTee`).

- **How.** The eye stands **Golfer's eye above the tee** (5.5 ft) over the tee's ground. A spot counts as in view when the straight line from the eye to the ground there clears the terrain in between, sampled every 1.5 yds. Ground is checked in 2-yd cells within 55 yds of the line of play. Each tee's line runs from that tee to the same aim marker and green.
- **What it shows.** The map shades hidden ground (orange in the 300–350 fairway) and rings each pin green when its flag top (**Flag top above the cup**, 7 ft) shows, red when it doesn't. Four figures: the share of the 300–350 fairway in view (on a par 3, of the green) with its Live checks answer, where the line of play drops out of view, the share of the green surface in view and how many flags show. A table gives the same for every tee, the chosen tee in bold.
- **The answer bands** match the Live checks question: **All** 90% or more, **Most** 60–90%, **Some** 10–60%, **None** under 10%. Once you've answered the question for this tee in Live checks, the card sets your answer against the model's and says how many steps apart they are. The model's answer never shows in Live checks, so it can't steer yours.
- **Line of play out of view** is the start of the first hidden stretch of at least 6 yds, from 60 yds out: nearer than that, a forward tee box or the tee's own edge hides a few yards that don't matter.
- **The terrain** is the one the gate chose, else the smoothed replay, and the card says how far to trust it: Trustworthy, Indicative, or unverified (the gate says Check or hasn't judged the hole). Picking another candidate or adding readings works it out again.
- **Buttons.** **Look from the tee in 3D** opens the terrain map's 3D view standing behind this tee, with the figures as its caption. **Save picture** writes `Hole Sim/HNN sightlines T4.png` beside the products.
- **Assumption rows.** A new **Sightlines** group holds the eye and flag heights, both PLACEHOLDER until measured. They're used only here, so they don't join the placeholder list on drive, approach or line results.

On Cassimbo hole 3 (par 5) from the smoothed replay, unverified: from T4 half the 300–350 fairway is in view (Some), the line of play drops out of view at 320 yds, none of the green surface shows and only pin 3's flag. From T1 only 18% of that fairway shows. On hole 2, an uphill par 3, about a quarter of the green shows from every tee, and every flag.

## Course conditions, bounce and sloped lies (5.1)

The ball now plays more like the game's own model: the ground's bounce and roll follow the course's sliders, a full bounce kicks the ball a little off line, and a sloped lie changes the next shot. All the new rows are PLACEHOLDER until measured.

- **Firmness and speed sliders.** The ground rows (fairway, rough, native and heavy rough, green bounce) are the middle of each slider: a slider at 0.5, or left at the game's default, plays as the rows say. At the firmest setting a ground hops 40 % further and keeps 15 % more of its landing speed, at the softest the same less (**Firmness slider: hop, speed kept**). At the fastest setting a fairway or rough rolls with 30 % less friction, at the slowest 30 % more (**Speed slider: friction**). Native ground follows the terrain firmness. The green's friction still comes from the Stimp reading; only its bounce follows the green firmness. Bunker speed and firmness aren't used: the ball stops in sand. The Course settings rows say which sliders are used.
- **The golfer fit** uses the plain rows, so a course's sliders don't change the fitted golfer; they change how the hole plays.
- **Bounce kick.** A full bounce (a drive landing) kicks the ball off line by 3° (SD) on middle-firm ground, more on firmer ground (**First bounce kicks off line by**). Soft landings such as chips and approaches aren't kicked. The kick is worked out from where the ball lands, so a run is repeatable and paired aims still compare fairly.
- **Sloped lies.** A shot played from a slope (not a tee shot or a putt) reads the slope under the ball, with terrain on (**Sloped lies, per 10% slope**). On a 10 % slope its spreads grow 25 %. An uphill lie flies 3 % of its carry shorter and a downhill lie longer; a ball above the feet pulls 3 % of its carry left and one below pushes right, for a right-handed golfer. The golfer allows for the carry and the pull, as for the wind, and misjudges them by 25 %, so a sloped lie mostly adds spread rather than a bias. A flat calibration hole has no slopes, so the golfer fit is unchanged.
- **Wind curve.** See the Wind rows above. With the curve's power at 1 and short shots at 100 %, the wind plays exactly as in 4.5.

To measure them in playtest: the same club onto the same fairway at two firmness settings (carry and total); the same club into each wind strength (carry lost, typed into **Head wind readings**); and shots from a hanging lie against a flat one.

## Trees and high ground (7.1)

Until 7.1 the simulator only knew where shots land and finish, so a drive went straight through a wood. Now each shot flies the drone clip's own curve (`FlightShape`) over the straight line from the ball to its landing, and `Flight.End` checks what stands under it:

- **Trees.** A crown in the way stops the ball. It keeps a tenth of the carry it had left, drops, and stays where it falls. One ball in five slips through each crown it meets. The same shot always meets a tree the same way, so runs stay repeatable and aims compare fairly.
- **High ground.** With terrain on, ground standing above the flight between 10 yds out and 90% of the carry stops the ball there, and it bounces on from that spot. With terrain off the hole is flat and only trees count.

What counts as a tree:

- Planted **trees**, not bushes, as the [plant list](plant-list.md) has them; a buried tree stands lower by as much as it is sunk, and one showing less than 10 ft counts as a bush (planting masses already play as scrub on the ground). Trees the game grows by itself aren't in the course file, so they aren't here.
- The spots are the ones the 3D view draws (`PlantSpots`): single trees where the file has them, scatter groups and planted areas at made-up spots. The run's notes say how many of a hole's trees are at made-up spots.
- Crowns have the 3D view's stand-in sizes times each plant's scale: a broadleaf reaches 4 m out from 3.8 to 10.6 m up, a conifer 3.1 m out from 2.3 to 13.4 m up.

What is left alone:

- Trees within 20 yds of the ball, except on tee shots: a golfer plays round or under those.
- Carries under 30 yds (trees) and 40 yds (high ground).
- The golfer fit: its calibration hole has nothing to fly over, so the fitted golfer hasn't changed. A hole with no trees and no high ground in the way gives exactly the numbers it gave in 7.0.

It applies to every shot the simulator plays: the tee shot sweep, approaches and their maps, second shots, whole holes, Strategy, course difficulty and both playthroughs. The tee shot run's notes give the share of drives stopped, and a playthrough says when its shot meets a tree. Three rows in the **Ground** group of the assumption sheet set the rule (`flight.trees`, `flight.crown`, `flight.ground`); all three are **PLACEHOLDER**, like the flight height itself.

On the sample courses little changes, because few trees stand in play: on Murray Estate and Shinnecock Ridge no drive aimed within 40 yds of the marker meets one. High ground stops up to 6% of drives aimed 40 yds left on Cassimbo's 8th and 12% aimed 40 yds right on its 18th, and none on the rest of that course (terrain smoothed, 400 drives an aim).

## Strategy (5.3)

**Hole › Strategy** asks what the hole's strategy is from tee to cup: which lines are worth taking, what each one risks, which of Richardson's five shot types the tee shot and the next shot are, and whether that holds across the pins and conditions.

- **Two pricings.** Every tee aim is graded two ways:
  - **Drive only** values a drive by where it finishes, as Lines did before 5.3.
  - **Through the hole** values it by what the rest of the hole costs from there, the approach heat map's spots and the green's putting map included, so a better angle into the pin counts.
  - A finish none of the maps value (scrub, native ground, heavy rough, or beyond the heat map) is played on from by the same golfer as the line play-outs, so the aim sweep and a line's full play-out price a drive into the same place alike (6.3). Each 5-yd patch is played 120 times the first time a drive finishes there. Water keeps its penalty plus the baseline's rough value at the spot.
  - Since 7.7 every finish off the green and out of the water is played on from, the ones the maps cover too. The maps look one shot ahead and take the baseline's score after it, which made every line 0.10 to 0.21 cheaper than its play-out. The maps themselves, and the grades of approaches played from the fairway, are as they were. How far a line counts as mapped still goes by the maps.
  - **Pricing** switches both tee-shot tabs between them, and starts on **Through the hole**.
- **Line play-outs.** The next shot (the approach on a par 4, the second shot on a par 5) is graded from the middle of the best line's finishes, where its stick ends on the map. Each line's best club and aim is played through the whole hole 600 times, with the same draws for every line (seed 61). The ledger shows:
  - its expected score both ways, and the angle credit (through-the-hole less drive-only, against the best line)
  - its 95% range
  - **Double+** (the share of play-outs at double bogey or worse, the headline risk) and **Bogey+**
  - its cost against the best line and its band, under the chosen pricing
  - its best aim, and the shares of that aim's shots finishing on the fairway (the green on a par 3) and in trouble (sand, water or scrub)
  - When a line's aim-sweep price and its full play-out disagree by more than their combined 95% range, the verdict card says so.
- **Shot types.** The rules test the simulator's own numbers. The evidence card shows which rule passed (✓), the nearest miss (✗) and any exception (!), and names the threshold rows. The rules:
  - **Open:** little trouble on any viable play.
  - **Lay-up:** a shorter club is a real line.
  - **Penal:** one line, and plays outside it cost a lot.
  - **Detour:** two lines go different ways round, or carry and skirt, the same hazard where they land.
  - **Heroic:** the more a viable aim bites off a hazard, the cheaper it is on average and the more often it finds the hazard.
  - The thresholds are the seven rows of the new **Strategy** group on the assumption sheet, PLACEHOLDER until checked. A badge says so while any of them is.
- **Flags.** **Choice · N lines**, **Single ideal line** (one line, every other play 0.30 or more behind), **One line, not single** (one line, but the next play is closer than 0.30), or **Forgiving** (every play tried is viable).
- **Map.** The yardage book's map turned so play runs left to right, with each line's tee-to-landing stick, landing zone, approach leg to the pin and letter chip. The best line is drawn heavier.
  - A zone is the smallest area holding 80% of the line's finishes. With fewer than 150 finishes it falls back to an ellipse, dashed.
  - Line colours: A blue, B orange, C grey dashed. The aim chart and the finish map under the ledger use the same colours; a club with no line worth taking is grey on the chart.
- **Every pin and wind.** One button, **Grade every pin and wind**, grades every pin in the default conditions and the bar's pin in eight winds. Opening the page grades only the bar's pin (8.6.0; before, every pin followed by itself). Changing the bar's pin, player or wind with the page open grades the new choice. The conditions are Power Drive calm, in the prevailing wind and across the year from the bar's tee, and Normal calm one tee forward. Without a wind rose only the calm columns show. When the bar's own player and wind aren't one of these, they get a column first.
  - Each cell shows the tee shot's type, flag, best line and expected strokes, coloured green (choice), orange (single line), sand (one line) or grey (forgiving). The bar's pin is outlined.
  - Under the pins, the game's H wind blows toward each of its eight directions for the bar's pin and player.
  - The Normal player's hole is built from its own tee, with the ground read from there too. (In 8.6.0 its green slopes were read as if from the bar's tee, so its scores were wrong wherever the two tees differ.)
- **Caching.** Results are kept by save, hole, tee, pin, player, wind and assumptions, so going back to a pin or condition is instant. A new save clears them, and a waiting save blocks a run.
- **Actions.** **Send findings to Record** (below). **See lines in 3D** shows each line's finishes in its colour. **Save picture** writes `Hole Sim/HNN strategy P{pin}.png`.
- **Strategy sheet.** On **Hole › Sheets and film**, **Build strategy sheet** writes a one-page PDF for the hole, Power Drive from the back tee and Normal one tee forward, every pin; **Build wind version** does the same in a wind. Tick boxes add the Fried Egg sheet and a set of 3D pictures. **Built sheets** lists what each hole has, with a button to open it. See [Strategy sheet](strategy-sheet.md).

The findings sent to Record:
- `strategy.tee-type.{pin}` for every classified tee shot
- `strategy.single-line.{pin}` for a single ideal line through the hole
- `strategy.coupling.{pin}` when two lines' angle credits differ by `strategy.coupling.findingMin` (0.10) or more
- `strategy.pricing-disagrees.{pin}` when the two pricings pick a different best line or flag

A finding made in a wind gets `@wind-…` added, as Lines findings do. Sending also saves `<products>/Hole Sim/strategy types.json`: per hole, the tee-shot and next-shot types for each pin and condition graded on that save, with any exception, the save's hash and the date. A run on the save an entry came from adds to it; a run on a newer save replaces it. Building a calm [strategy sheet](strategy-sheet.md) writes the hole's entry too. The [Shot variety card](course-cards.md#shot-variety-card) and the [Routing Lab](routing-lab.md) read it (5.3), showing "not analysed" for a hole with no entry or an old one.

On Cassimbo hole 3 from T4, pin 1, Power Drive, calm (CLI, flat ground outside the green, placeholder physics and thresholds):
- **Through the hole:** one line, not single. Driver, 35 left of the marker, 5.15 in its play-out (double+ 5%); the next play is 0.16 behind. The tee shot is unclassified; the nearest rule is Penal. Before 7.7 the 3-wood, 10 to 5 left, counted as a second line at 0.14 behind; played on from, it falls just outside.
- **Drive only:** two lines, the driver (40 left to the marker) and the 3-wood (10 left), with the 3-wood 0.16 behind.
- **Play-out note:** before 7.7 each line's aim-sweep price sat 0.10 to 0.19 under its full play-out, so the verdict card printed the note. The two now agree to within 0.06 on the holes tried (Cassimbo 2, 3, 4 and 6, Blackwolf Lenz Heights 1 and 5, Nodens Estate 3).
- **Before 6.3** the sweep priced a drive into the scrub at the baseline's recovery value, and the 3-wood over the scrub (60 to 55 left) came out as a third line at 5.05 against 6.34 in its play-out. That line made the tee shot read Heroic + Detour and gave a coupling finding. Played on from, the scrub finishes cost what the play-out says and the line drops out.
- **Second shot:** unclassified, played from the middle of line A's finishes. The nearest rule is Heroic, 0.22 threshold units short.
- **Time:** about 10 s for the bar's pin, both pricings and the play-outs.

On Cassimbo hole 1 in Studio, the grid (4 pins × 2 calm columns) took about 3 minutes after the bar's result. Pins 1, 3 and 4 read Detour for Power Drive, and four cells read One line, not single.

## Drone playthrough (6.0)

The same plays are also drawn from straight above, for one hole or a run of holes, by the [overhead playthrough](overhead-playthrough.md).

**Hole › Sheets and film › Drone playthrough** films the Strategy page's best plan for the bar's hole, tee, pin, player and wind in 3D, as a clip of about half a minute that starts as soon as it's built (about 10 seconds on Nodens Estate hole 3).

- **The plan, played once with no spread.**
  - The best tee line's middle drive: the club's own carry along that line, then its bounce and roll on the ground (the same drive Lines and Strategy draw around).
  - The next shot is graded again from where that drive stopped and played at its best aim. A par 5 goes for the green when the second-shot plan says going is better than the best lay-up, and lays up to the best lay-up spot when it isn't.
  - If the ball is still off the green, up to two chips follow.
  - The putting is shown as two putts rolled over the green's slopes:
    - The first putt uses the golfer's read. If it would drop, it is nudged just off line, or struck a touch short from close in, so that it stops within 1.5 m.
    - The second putt is read and holed.
    - A middle approach that stops beside the hole (under 0.6 ft) is one tap-in, and the notes say so.
  - The score is what this one play-out made. The sim's expected score for the line is shown beside it.
- **The camera.** A drone sits behind the ball at address, then chases each shot along its tracer. It peels off to watch the shot land and roll, and drops low behind the ball for the putts. The tracer fades after landing. A gold ring marks where the next shot is aimed, and putt lines are drawn in white. Each shot, putt and the cup have a recorded sound (Freesound recordings, listed with their licences in [3D view](3d-view.md#drone-playthrough-60)), and a chime ends the clip. The sound starts on in Studio; **Mute** on the clip's bar turns it off (and back on), and the bar also pauses (Space), scrubs and slows the clip. A browser that only plays sound after a click (Open in browser) gets it on the first click or key.
- **Sharp ground.** The page is the 3D view's page built for the one hole:
  - the area around its tees, pins and shots plus 110 m;
  - ground at 0.35 m, the ground picture at about 12 pixels a metre;
  - 1 ft contours on;
  - the hole's greens book green in its elevation colours.
- **PLACEHOLDERs.**
  - How high and how long a shot flies is estimated, from a drag-and-lift flight model fitted to tour launch-monitor averages: every full shot (136 yds or more) peaks about 28 m up, about 63% of the way to its landing and half way through its time in the air, and drops in steeply; it flies 5.5 s (136 yds) to 6.2 s (a full driver or long iron). Shorter shots fly lower, shorter and rounder: a 60-yd pitch peaks about 10 m up after 55% of its carry and flies 3 s, a 20-yd chip about 3 m and 1.6 s.
  - The club names for the second shot, approach and chips come from the carry (the approach model has no clubs).
- **Kept per bar state** for the session: changing the hole, tee, pin, player or wind builds a new clip, and changing back shows the old one at once. The strategy cell comes from the Strategy tab when it has graded the same bar state. Pages are written to `%TEMP%\CourseDesignerStudio\3D view`. **Open in browser** plays the clip full-window, and **Play again** restarts it.
- **Save MP4** saves the shown clip as a 1920 × 1080 video at 30 frames a second with its sound (H.264 and AAC, about 40 MB and 40 seconds for a par 5), in the products folder's `Drone playthroughs` folder, named for the hole, tee, pin, player and wind (saving the same again replaces it). One hole at a time:
  - Studio's built-in browser, out of sight, opens the hole's page and draws each frame at its own moment of the clip, so the video is smooth however busy the computer is. The panels (title, plan, readout, note, end card) are painted over each frame.
  - Studio writes the video into the file as the frames arrive, so little is held in memory, and the hidden browser is closed (and its scratch folder deleted) when the hole is done or **Cancel** is pressed. The file appears only once it's complete.
  - If the computer can't encode the sound, the video is saved without it and the status says so.

## CLI

```
pga2k25 holesim <file.course> --hole 8 [--tee T4|4] [--pin 1] [--player power|normal]
                [--samples 2000] [--seed 7] [--treat 15=native,16=bunker] [--png map.png] [--json run.json]
                [--green [--green-png green.png]]
                [--approach --from 153[,side]|tee --aim best|pin|centre|right,long [--aim-distance 150] [--approach-png a.png]]
                [--heat [--heat-png heat.png]] [--angles] [--tee-shots] [--leave-png leave.png]
                [--second-shot [--from 230[,side]] [--second-png second.png]] [--whole] [--experiments]
                [--wind calm|prevailing|year|NW:16|to:SE:H] [--place <products folder>]
                [--lines] [--lines-wind] [--lines-png prefix]
                [--sightlines] [--sightlines-png sight.png]
                [--strategy] [--strategy-sweep] [--strategy-png prefix] [--strategy-json strategy.json]
                [--strategy-sheet sheet.pdf [--sheet-png] [--sheet-json sheet.json]] [--fe-sheet fe.pdf] [--strategy-pictures <folder>]
pga2k25 holesim-terrain <file.course> --holes 11,3,4 [--smooth 8] [--readings 10] [--fit-length 25]
```

`--wind` plays every shot in a wind (see [Wind](#wind-45)); `to:SE:H` sets it the game's way (toward a direction, at L, M, H, VH or mph). `--lines` grades the tee shot and an approach from `--from` (see [Lines](#lines-46)), `--lines-wind` adds the eight-direction sweep at H, and `--lines-png` writes the charts. `--sightlines` prints what every tee can see (see [Sightlines](#sightlines-47)) on the smoothed replay, marked unverified, and `--sightlines-png` draws the chosen tee's map. `--strategy` prints the Strategy tab's ledger, verdict, shot types and findings for the bar's pin and condition (see [Strategy](#strategy-53)); `--strategy-sweep` adds the default-conditions grid, `--strategy-png` writes the map and the risk and reward chart, and `--strategy-json` the same numbers as JSON. `--strategy-sheet` writes the [strategy sheet](strategy-sheet.md), `--sheet-png` a picture beside it and `--sheet-json` its numbers. `prevailing` and `year` read the rose from `Place.json` in `--place`, the course's products folder. `holesim` always runs on flat ground (the gate needs in-game readings, which are a Studio step) and uses the shipped defaults as they are, most of them PLACEHOLDER. The Studio section is where they get confirmed. `holesim-terrain` is the terrain study, for courses whose distance markers carry the game's heights.

## Fixtures

- Cassimbo hole 3 (`samples/courses/cassimbo.course`): tees 499 / 512 / 531 / 537, 4 tees and 4 pins, aim point 267 from the back tee, as in the proof of concept.
- Pilolcura Analysis hole 8 (`samples/private/pilolcura-analysis-2026-11-02.course`, git-ignored): tees 460 / 483 / 500 / 515, aim marker 286, widths 80 / 84 / 72 / 69 at 250 / 300 / 325 / 350, green 38 deep, a bunker right at about 298–328. The waste (15) and id-16 brushes sit 60+ yds off the line, so none are listed.

## Not yet

Sightlines from the tee and picking an approach spot on the map arrived in 4.7. Measuring the eye and flag heights in the game, and comparing session records across days, are still to come. Stage 4 (proposal: https://claude.ai/artifact/7KdJjbPdzKH2tbabsoMX8Q) is complete. The original Stage 4 list: approaches, the approach map by pin, design experiments (paired edits of the hole), in-game verdicts and the session record. Stage 5: wind (built in 4.5, see [Wind](#wind-45)), comparing session records across days, sightlines from the tee, and picking an approach spot on the map. (The par 5 lay-up decision, first planned for Stage 5, arrived in 4d.)

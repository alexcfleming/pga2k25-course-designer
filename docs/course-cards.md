# Course cards

Print pages that describe a course's orientation, lengths, green sizes, wind and shot variety, built from a `.course` file:

| Page | File | Shows |
|---|---|---|
| Compass rose | `<course> - Compass Rose.png/.pdf` (13 × 14 in) | Every hole as a path from a common origin, by bearing, scaled to the longest tee set, with each hole's tee and approach bearing beside its marker |
| Hole data card | `<course> - Hole Data Card` (17 × 11.6 in; 16 in before 3.4) | Every hole × every tee set (with a Name column when the Holes card names any hole), tee and approach bearings, fairway width at 3-wood and driver distance, hazards, green contours and hole positions, OUT / IN / TOTAL |
| Course data card | `<course> - Course Data Card` (17 × 11.6 in) | Rose + bar chart in hole order + bar chart sorted by length (with each par's shortest-to-longest spread and the largest gap between neighbours), with live header totals |
| Course details card | `<course> - Course Details Card` (17 × 11.6 in) | What players see before a round, on the left: par, holes, length by tee set, difficulty, green speed (Stimp), pins, prevailing wind, time of day and weather, theme. The settings behind it on the right: firmness and speed sliders, playoff holes, tee colours, tee markers, flyover cameras, placed objects other than planting (buildings, signs, furniture and so on) and pars set by hand. All from the course file; the game's Fairways and Greens ratings, Slope and Handicap aren't stored before a course is played, so they're left out (new in 3.8). The fairway, green and bunker totals run across the foot (below) |
| Green size card | `<course> - Green Size Card` (17 × 11.6 in) | Green area by hole against the mean, median and ±1 SD; difference from the mean; spread and average by par. Only when the course has drawn greens |
| Wind card | `<course> - Wind Card` (17 × 11.6 in) | The wind rose (16 directions × mph bands, calm in the middle) and a table of how each hole plays in it: share of breezy hours (8 mph and up) into, across from the left or right, and down the line of play, back tee to green, with a summary (holes into the wind, downwind, par 3s into the wind, par 5s downwind). Hole names follow the number when the Holes card has any. Only when the Place card has a wind rose |
| Shot variety card | `<course> - Shot Variety Card` (17 × 11.6 in) | The club each hole asks for into the green, for a Power Drive golfer from the back tees and a Normal golfer one tee forward: a grid of holes against clubs, the club families those shots fall in, the yards into each green on one line, each hole's tee-shot type from the hole simulator (5.3), and nine variety checks. Drawn for every course with holes (new in 3.3) |

With PDFs on, every card also goes into one file, `<course> - Course Cards.pdf`, a page per card in the order Studio shows them (course data, course details, green size, wind, shot variety, hole data, compass rose). The separate files are still written.

**Tee names.** Names from the card settings or the Holes card win. Without them, the cards use the tee colours the game saved with the course (`teeSetInfos[].color`: Red, Green, White, Blue on Cassimbo, front to back), and only fall back to "Tee 1 … Back" when the file has none or two sets share a colour (since 3.8).

The layouts follow the reference matplotlib build from the Cassimbo card handoff, which was approved. The fonts, sizes and figure fractions carry over.

## What the cards share (3.4)

- **One page and header.** Every card but the rose is 17 × 11.6 in with the same header: the title, what the card is, a small line on how it was measured, and the card's headline figures on the right. The hole data card joined them in 3.4; its tee-column and yardage notes moved from the foot to that third header line.
- **One hole marker.** A hole is its number on a disc in the par's colour on every card: the roses, the Shot Variety grid, the Green Size spread and, since 3.4, the hole data card's Hole column and the Wind Card's table. The par itself stays printed in its own column on both tables.
- **Labels kept clear.** OUT and IN sit above the bar charts, where no bar's value can be under them. The rose's ring labels sit on whichever gap between spokes no hole's marker or path covers (345° when it is clear).
- **Cards not drawn.** A card left out is named with its reason in one line of the log and of `Card Validation.txt` ("Cards not drawn: Wind Card (no wind rose on the Place card)."), and on the build result (`NotDrawn`).

## Fairway width columns (hole data card)

Two columns between the bearings and the hazards, **Width 3W** and **Width Dr**: the fairway's width at 3-wood distance (260–290 yds from the back tee) and at driver distance (the design tee shot, 300–350). They are the figures the readiness check `landing-widths` judges (`ReadinessChecker.FairwayWidths`; see [readiness.md](readiness.md)), against the course's own limits from `Readiness.json` beside the products. Since 3.7.0 they match the yardage book's widths at the same stations (`FairwayArea`).

- **A cell** is the narrowest to the widest of the distance's three stations in yards, or one number when they agree.
- **Red** means a station is outside the range (30–50 at 3-wood, 25–35 at driver) or has no fairway by the line (`none`).
- **not built** means no fairway spline lies by the hole's line, so nothing was measured. A sketched fairway isn't in the course file.
- **A dash** means the hole is too short to have a station there. Par 3s are blank.
- Three lines under the table say what was measured and what the ranges are.

A dogleg the validation warns about (over 45° between the two bearings) has its bearings in red with a dagger, and is named under the table.

```bash
dotnet run --project src/Pga2K25.Cli -- cards "<file.course>" -o out --config samples/data/sagan-khushun-card.json
```

[Course Designer Studio](studio.md) builds them from the course's card settings file, set on its Course setup page, and the Place and Holes cards on the same page.

Options: `--formats png,pdf,svg`, `--dpi 300`, `--wind 225`, `--ocean WEST|none`, `--no-auto-notes` and `--force`. Tee names, hole names and hand-written hazards and green notes come from `Holes.json` in the output folder (`-o`), which the Studio's Holes card writes.

## Fairway, green and bunker totals (details card)

Across the foot of the Course Details Card (`TurfAreas`): the course's total fairway, total green and total bunker in square feet, square yards and acres, each one's percentage of the three together, one bar split the same way so all three sit on the same scale, and the green and the sand for every 100 sq ft of fairway. Square feet are rounded to 100 and square yards to 10.

- **Fairway** is the ground that shows as fairway: every fairway spline, filled or an open line at its saved width, 1 m past the drawn line each side as the width figures have it (`FairwayArea.GameEdgeMetres`), overlaps counted once, less the greens, bunkers, waste and walled water lying on it.
- **Not counted as fairway:** painted (brushed) fairway, which no width or map measures either. On Nodens Estate the painted dabs come to about 47,800 sq ft beside 1,170,500 of fairway. Rough drawn over a fairway, water planes and paths aren't taken off.
- **Greens** are the Green Size Card's outlines; a green two holes share counts once. Greens not drawn yet are left out, and the line under the bar says how many are drawn.
- **Bunkers** are all the sand: closed bunker outlines, open bunker lines at their saved width, painted bunker dabs and pot bunkers placed as objects, overlaps counted once. Open lines and painted bunker both play as sand (Alex, 20 Dec 2026). A bunker outline filled with water planes is a walled stream or pond, so it counts as water, not sand. Waste areas aren't counted. Pot bunker size is an estimate (`ObjectInventory.PotBunkerRadiusMetres`), so a course with any carries "PLACEHOLDER pot bunker size" under the figure.
- Sand inside a fairway is taken off the fairway, so the three don't count the same ground twice.
- With only one of the three drawn there are no percentages and no bar; with none, the strip is left off.

On Nodens Estate: 1,170,500 sq ft of fairway (78.3%), 118,400 of green (7.9%) and 206,200 of bunker (13.8%). About 115,700 sq ft of that sand is open bunker lines 1.7 to 2.5 m wide; hole 3 has 17 bunker outlines (about 7,800 sq ft) and 38 open lines. (Measured before open fairway lines counted as fairway; on another save of the course they add about 0.5% to the fairway.)

## Shot variety card

Checks that the course asks for different shots into its greens instead of the same club again and again (`ShotVariety`, `CourseCardRenderer.ShotVariety.cs`).

- **Two golfers** (`VarietyGolfer`): Power Drive (320 yd carry, 265 yd longest club off the fairway) from the back tees, and Normal (260 / 250), a good amateur, from one tee forward of the back. The carries, reach and bags are the hole simulator's (`ClubBag`). Each has a bag of total yards (carry and roll, flat ground) from driver to lob wedge. The bags are **placeholders** for a typical player of each kind: the game's golfers vary too much to model one.
- **How a hole is played,** from the course file (route, aim points, tee sets, terrain at 2 m):
  - **Par 3:** the tee shot at the hole's yards, played-like for height (1 yd per 3 ft up or down, the simulator's rule).
  - **Par 4 and 5:** driver along the route. Where the route bends 20° or more at the aim point and driver would run more than 20 yds past it, the golfer takes the longest club that stops within 20 yds of it ("off the tee" row).
  - **Into the green:** what's left along the route, played-like for height, with the shortest club that gets there (within 4 yds). Well under a full lob wedge it's a part wedge (½).
  - **Par 5:** within the golfer's reach they go for the green; otherwise they lay up to leave a full sand wedge (or as near as the longest fairway club gets), and that wedge is the shot into the green. It counts in the checks like any other.
- **The checks** (every hole's shot into the green; limits are constants in `ShotVariety`):

| Check | Passes when |
|---|---|
| Clubs into greens | 8 or more different clubs |
| Most-used club | no club on more than 3 holes |
| Tightest cluster | at most 4 shots within any 15 yds |
| Back to back | no club 3 holes running |
| Club families | woods, long irons, mid irons, short irons and wedges each used |
| Par 3s | a different club on each, 50+ yds between the shortest and longest |
| Off the tee | driver isn't the play on at least 2 holes |
| Par 5s in two | reported only |
| Same tee shot | no tee-shot type 3 holes running (5.3; below) |

- **The page:** the club grid (holes across in par colours with the back-tee yards, clubs down in family bands; Power filled, Normal hollow, squares for par 3 tee shots, diamonds for the wedge after a lay-up), the clubs off the tee ("Dr" for driver; a par 3's cell is empty because its tee shot is on the grid) and the yards into each green under it; the family bars; the yards on one line with the tightest 15-yd cluster shaded; and the checks with a tick or flag per golfer. The header gives the checks passed for each.

- **Tee-shot types (5.3, D6).** Each hole's row shows the hole simulator's tee-shot type for each golfer, a letter per pin: H heroic, D detour, P penal, L lay-up, O open, a dot when no rule passed. They're read from `<products>/Hole Sim/strategy types.json`, only from an entry made on the course file as it is now, and only from calm grades from that golfer's tee (Power on the back tee, Normal one forward). Anything else shows "—", **not analysed**, never a guessed type. A hole gets an entry when its strategy sheet is built (calm), or when the Strategy tab sends its findings to Record. See [Strategy sheet](strategy-sheet.md).
  - **Same tee shot** counts the longest run of holes sharing a type, where a hole's type is one all its pins have. A hole whose pins differ, or that isn't analysed, breaks a run. With fewer than half the holes analysed it's reported only ("n of 18 holes analysed"). Penal and open exceptions (the Strategy tab's D1) are counted on it.

On Cassimbo the Power golfer passes 4 of 7 and the Normal golfer 3: ten different clubs each, but sand wedge on five holes and no mid irons into any green.

## Course variety (7.9.1)

A page of its own (Cards and estimate > Course variety; CLI `variety`). Every two holes with the same par are compared on five things, and a pair alike on four of them is shown side by side:

| Compared | Alike when |
|---|---|
| Back tee | within 25 yds |
| Bend | the same way (under 10° is straight) |
| Direction | within 45° |
| Green | within 12% in size |
| Tee to green | climb or fall within 12 ft |

These limits are a first draft. Bunkers, trees and views are not looked at, so two holes named here can still play differently. **Add a course** sets up other courses beside this one, measured the same way; they are remembered for every course. Code: `CourseVariety`, `CourseVarietyBuilder`, `CourseVarietySheet`.

## Green size card

- **Area** is the area inside each green's outline, the same smoothed spline the greens book draws (`GreenOutline` / `GreenSizes` in the course format library), so the card, the sheet captions and the study pages always agree.
- **Only drawn greens count.** A green the game generates has no spline in the file, so the greens book uses a stand-in ellipse. Those greens are a short hatched stub marked "est." on the sequential chart (a full bar read as a measured green), shown as "–" on the difference chart, and left out of the mean, median, SD, CV, range and ranks. The header says which holes they are.
- **Statistics:** mean, median, population SD and CV of the drawn greens. The spread panel draws every drawn green as a numbered dot, over a box for the middle half and the median, and lists each par's average and range.
- A course with no drawn greens gets no green size card; the validation file says so (INFO).

On Sagan-Khushun (16 drawn greens; 16 and 17 estimated) the mean is 6,831 sq ft, the median 6,157 and the SD 2,200 (CV 32 %), from 3,939 (hole 2) to 12,007 (hole 8, a par 3).

## Where the numbers come from

The **course file is the source of truth**.

- **Pars and yardages:** the game's scorecard lengths for each tee set. For each set that is tee → second waypoint → … → green, the same figures `CourseMetadata.teeSetInfos` stores.
- **Bearings:** whole degrees from 0–359, clockwise from north, measured on the routing.
  - Game north is **−Z** and east is **−X**. The handoff note's "X east, Y north" doesn't apply to the file.
  - The tee bearing is back tee → first aim point, and the approach bearing is last aim point → green.
  - Par 3s use straight tee → green for both, so the two are equal on par 3s.
- **Rose shape:** the corner on a dogleg sits at the route's real corner, as a share of its length. Path length equals the hole's yardage, so a dogleg ends inside its own yardage ring. The paths are drawn from a common origin; this is **not a routing plan**.
- **Hazards and green notes:** read from the course file (see *Hazards and green notes* below). A hole whose hazards or green notes are written by hand on the Studio's Holes card (`Holes.json`) prints those instead.
- **Tee names:** taken from the settings file, then the Holes card, otherwise "Back" (a single set) or "Tee 1 … Back". Names for a different number of tee sets than the file has are reported (WARN) and not used.
- **Hole names:** from the Holes card. With none, the hole data card and Wind Card have no Name column.
- Earlier releases took tee names, hazards and green notes from an optional hole-data workbook (`--data holes.xlsx`). It is retired: everything now comes from the course file or the Studio.

## Validation (reports, never corrects)

| Check | Severity |
|---|---|
| Exactly 18 holes; par is 3, 4 or 5 | ERROR |
| Tee yardages ascend from forward to back on each hole | ERROR |
| Dogleg bend over 45° between tee and approach bearings | WARN |
| Tee names given for a different number of tee sets | WARN, names not used |
| Ocean side detected; no wind set; a wind set by hand that the wind rose overrides | INFO |

- **What gets written:** issues print to the log and go to `<course> - Card Validation.txt`.
- **ERRORs stop a command-line build** unless `--force`. Forced cards, and every Studio build, are drawn as drafts: each card carries a DRAFT line (bottom left, in red) naming the first error and how many more there are, and the errors are still reported. So an in-progress course (Murray Estate's hole 8 tees out of order, a 9-hole routing) still gets cards to look at, and a draft can't pass for a finished card. Nothing is ever corrected.

On Cassimbo the game's own scorecard has hole 4's Red tee longer than its Green (364 vs 362 yds), so a command-line build stops and Studio draws its cards marked DRAFT.

**Blind spot.** An error that shifts every bearing the same way, such as a course whose bearings are all reversed by 180°, triggers no dogleg warning. Bearings taken from the file can't be reversed this way. To check visually, compare the rose against the terrain map. For example, Sagan-Khushun hole 1 is 90° (due east) on both.

## Settings file (JSON)

Everything is optional. Nothing in it is hole data.

```json
{
  "title": "Cassimbo",
  "description": "Arid plateau headland, Angola coast (fictional)",
  "palette": { "par3": "#5F7D8C", "par4": "#C08A2E", "par5": "#9E3B28", "ink": "#262A2C", "salt": "#F2F0EC", "fog": "#B9C3C7" },
  "teeNames": [ "Red", "Green", "White", "Blue" ],
  "oceanSide": "WEST",
  "oceanLabel": "Ocean & cacimbo fog",
  "windFromDegrees": 225,
  "windNote": "onshore",
  "logoPath": "cassimbo-roundel.png",
  "roseMaxYards": 700,
  "ringStepYards": 100,
  "spokeStepDegrees": 30,
  "dpi": 300,
  "formats": [ "png", "pdf", "svg" ]
}
```

- **Palette:** defaults to Cassimbo's "Option A". Sagan-Khushun's ([samples/data/sagan-khushun-card.json](../samples/data/sagan-khushun-card.json)) reuses the colours of its terrain sheets: grid slate, contour brown and flag red.
- **Text on par colours:** switches from salt to ink when a swatch's relative luminance is over 0.55.
- **Ocean side:** when unset, it is detected from the surf props (`OceanChurn…` prefabs), each weighted by 1/d² of its distance to the nearest hole. That gives WEST on Sagan-Khushun and SOUTH-WEST on Cassimbo, whose designer calls it west, so set it when it matters. `"none"` hides it.
- **Hazards and green notes:** the hole data card's Hazards and Green Contours & Hole Positions columns are written from the course file wherever the Holes card leaves them blank (`HoleNotes`; `--no-auto-notes` or `"autoHoleNotes": false` turns this off). `pga2k25 hole-notes <file.course>` prints them. Sides are as the golfer faces the green; yards are from the back tee.
  - *Hazards*, from the yardage book's analysis: fairway bunkers left and right by carry (bunkers within 15 yd of each other given as one range), cross bunkers (the line of play runs through them) as front–back, water carried or alongside, and greenside bunkers (within 10 m of the green) by where they sit round it. Hazards more than 35 m off the line, other holes' bunkers and the sea are left out.
  - *Green*, from the greens book's analysis: shape (round, oval, kidney, long and narrow, wide and shallow) with depth × width in yards and "angled L to R" when the long axis runs front-left to back-right; the best-fit tilt named by how it runs to the golfer, its slope and the surface's total fall; a tier, spine, crown or bowl where the surface has one; and where the pins sit (front / mid / back, L / R).
  - Text too long for one line wraps to two smaller lines in the same row, broken at a " · ".
- **Wind:** the course file stores no wind. When the Place card has a wind rose, the course data card's arrow and "prevailing wind" note point from the rose's most frequent direction, the one the Wind Card prints, named the same way (16 points, e.g. WNW). The rose always wins, so the two cards agree: a `windFromDegrees`, `--wind` or Place "Prevailing wind from" that differs is reported (INFO) and not drawn. Without a rose, the arrow points from `--wind`, then `windFromDegrees`, then the Place card's prevailing wind; with none of them no arrow is drawn.
- **Place fallback:** `description` and `oceanSide` left unset here are taken from the course's `Place.json` in the output folder (the Studio Place card). Values set in this file always win.
- **Logo:** an optional square PNG or JPG. Without `logoPath`, the colour seal from the course's logo set (`Logos.json`, the Studio's Logo card) is used; see [Course logo](course-logo.md). Cassimbo's Voronoi roundel is course art and isn't generated here.

## Type

Lora (SIL Open Font License 1.1) is bundled in `assets/fonts/lora/` and copied next to the app. The cards fall back to an installed Lora, then Georgia.

The approved cards set titles, totals and markers in the regular weight, and so do these. The title uses real letter-spacing, not spaced-out capitals.

## Code

`src/Pga2K25.CourseCard`:

- `CourseCardData`: per-hole data from the course file and the Holes card, totals and validation
- `CourseCardConfig`: settings and `OceanFinder`
- `CourseCardRenderer`: the pages, drawn in points (`.Widths.cs`, `.Wind.cs` and `.ShotVariety.cs` hold their cards' parts)
- `CourseCardBuilder`: validation, the wind direction (`WindFrom`), PNG / PDF / SVG output, the combined PDF and the cards not drawn

Tests are in `tests/Pga2K25.Tests/CourseCardTests.cs`. They cover:
- the compass convention
- Sagan-Khushun data and live header totals
- Cassimbo's inverted tees being reported but not corrected, and tee names, hole names and hand-written notes from the Holes card
- ERRORs stopping the build unless forced, and forced cards carrying the DRAFT line
- the course data card's wind agreeing with the Wind Card (fetched record, climate model, no rose)
- the width cells (range, red outside, not built, too short) and that they are the widths readiness judges
- each par's length spread, the combined PDF's page count, the cards-not-drawn line, and every card drawing on an in-progress course

# Yardage book

This builds a yardage book from a `.course` file. It uses one page per hole and one page format.

## Look (Studio 1.8, "Clubhouse")

Since 1.8 the page has its own look. Earlier versions followed a familiar commercial yardage book too closely. The information and layout are unchanged:

- **Palette:** a white page with soft, edgeless fills on a warm ground. Green is used only for turf. Gold is used for the yards to the green, the line of play and the page's accents. Deep green is used for the course name and the par disc.
- **Type:** Archivo, regular, bold and extra bold. It is read from `fonts/archivo/` next to the app (`Archivo-Regular.ttf`, `Archivo-Bold.ttf`, `Archivo-ExtraBold.ttf`, OFL) when those files are there, then from an installed Archivo, then Segoe UI or Arial.
- **Header:** a gold rule, then the course name and "Hole · Par · yards", with the north arrow at the right.
- **Markers:** fairway widths sit in white, gold-edged rounded tags with tick marks at the ends. The green depth sits in a gold-edged diamond. Carries are plain stacked numbers.
- **Footer:** a deep green par disc, the tee table (elevation change in gold) and the hole number in a gold ring. The designer credit, when set, is at the bottom right above the Studio note.
- **Relief** (`Relief.cs`): no contour lines, so nothing fights the distance circles.
  - A hillshade wash lit from the top left of the page. It is a small smoothed raster, so a PDF page stays light.
  - Hachures down the fall line, longer and closer on steeper ground and none below an 8 % slope.
  - Both read the slope across 5 m of the hole's terrain model, so the brush replay's small bumps don't show.
  - Both are full strength in the rough, and about 40 % on this hole's fairways (fainter, so the surfaces read first). There are none on the greens, whose slopes are the greens book's job, and no hachures in water or bunkers.

## Output

| Output | Default | What it is |
|---|---|---|
| `<Course> - Yardage Book.pdf` | on | The workbook: one **portrait 4.25 × 11 in** page per hole (306 × 792 pt), in hole order. Pages are drawn as vectors, so they print sharply at any size. Metadata: title, credit, par. |
| `<Course> - Yardage Book/Hole_NN.png` | off | One PNG per hole, 1275 × 3300 px (300 dpi). |
| `<Course> - Pocket Yardage Book.pdf` and `(print).pdf` | off | The [pocket book](#pocket-book): one PDF in reading order, one laid out to print and fold. With `--png`, a picture of each spread in `<Course> - Pocket Yardage Book/`. |

```bash
dotnet run --project src/Pga2K25.Cli -- yardage samples/courses/cassimbo.course -o out
```

```bash
dotnet run --project src/Pga2K25.Cli -- yardage samples/courses/cassimbo.course -o out --holes 1,4,11 --png --verbose
```

CLI options:
- `--holes 1,2`: a subset of holes.
- `--png`: also write PNGs.
- `--no-pdf`: PNGs only, together with `--png`.
- `--verbose`: explains why each hazard was or wasn't labelled.
- `--credit "NAME"`.
- `--green-3d`: the 3D green card on each page (see below).
- `--pocket`: the pocket book as well (see below). `--slope-colours green-red|cream-plum` picks its greens' colours.

Tee set names and hole names come from `Holes.json` in the output folder (`-o`), which the Studio's Holes card writes: the tee names label the tee table (T1…Tn without them) and a hole's name goes in its page header after the number. Yardages always come from the course file. (Earlier releases took tee names from a `--data` workbook; it is retired.)

[Course Designer Studio](studio.md) builds every hole as the PDF and PNGs, with the names from the course's Holes card. Hole subsets and `--verbose` are on the command line.

## Page contents

With a course logo (`Logos.json`, see [Course logo](course-logo.md)), the header is one line: the colour mark, the course name in spaced capitals, a gold divider and the hole line. Without one, the name sits above the hole line.


- **View:** the page is cut along the line of play, from 22 m behind the back tee to 32 m past the green (further where the green itself runs on: at least 6 m past its back edge, so no green is cut off at the top of the map), and rotated so play runs up the page. A north arrow in the header shows the true bearing (north = −Z).
- **Surfaces:**
  - Drawing order: rough, paths, water, fairways, bunkers, vegetation and rock masses, in-play hazards, tee pads, greens.
  - Out of bounds (`outOfBounds2`) is not drawn since 8.1 (see [terrain-map.md](terrain-map.md)).
  - Shapes owned by another hole are faded. A hole has one green, the one holding its pin (or within 10 m of it); any other green, such as a practice green by the tee, is not the hole's. A shape this hole's line of play runs through is always the hole's. A shape within 10 m of another green and nearer it than this hole's green goes with that green (a practice green's apron and bunkers). A shape within 15 m of the line is the hole's unless two thirds of its outline is nearest another hole's line. Any other shape goes to the hole whose line most of its outline is nearest.
  - Water includes drawn water shapes and the course's `water[]` entries (painted streams and water planes) and the water tools' streams and ponds, traced once per course by `WaterTracer` (see [terrain-map.md](terrain-map.md)). Islands stay dry.
- **Vegetation and rocks:**
  - Planting is shown in masses. Bushes and trees are fused into smooth sage canopy masses, and the placed conifers' crowns are drawn darker inside them. Scatter groups of trees and bushes (`clusters`) join the masses as their whole circle, and planted areas (`splines` with a fill) join as their outline, because the game places those plants itself. Grass and flowers are left off at this scale. Vegetation the game generates by itself isn't in the file and isn't shown (see [terrain-map.md](terrain-map.md#planting)).
  - Rocks are fused into masses too: their radius is estimated from the course itself (see below). Both use the same merge as the scorecard bunkers: rasterise, close, smooth, trace.
  - Background masses are clipped away from this hole's fairways, greens and tees.
  - Masses sitting in the fairway are **in-play hazards**. They are drawn strongly and given numbers.
- **Hazard numbers:** dark is yards from the back tee and gold is yards to the green centre.
  - The carry point is the part of the hazard nearest the line of play: within 15 m, falling back to 40 m.
  - A hazard crossing the line in several places is split into stretches, with each stretch labelled separately. Water is never split: its near and far banks are one crossing.
  - Long stretches (25 yd or more) also get a front number (a dot marks the point).
  - Carries within 40 yds of the green, or past the green, are left out. Bunker and in-play carries under 120 yds (fronts under 100) are left out too, but water carries are always numbered: a forced carry off the tee is the number a golfer needs (Luke Muscat's hole 1 creek, 54 yds). On a par 3, a water carry is numbered even within 40 yds of the green, because the tee shot is the approach: Sangoma's hole 11 clears its pond 39 yds short of the green.
- **Arcs:** green-centred distance circles every 25 yds are labelled on the right, in gold. Back-tee circles (dashed) are labelled on the left.
- **Widths:** fairway width at 250 yds (the lay-up) and across the design tee shot, 300, 325 and 350 yds by default. Studio takes the tee shot from the course's Publish readiness limits. Since 3.7.0 each width is measured the way it's measured in game, with the shared `FairwayArea` that Publish readiness and the Hole Data Card also use: the station is where that yardage's arc from the back tee crosses the line of play (straight-line distance, so it sits on the dashed arc of the same number), and the width runs edge to edge across the fairway splines, square to the line of play there. A bunker inside the fairway doesn't cut it short, and only a fairway within 15 yds of the line gets a width. Before 3.7.0 the stations were measured along the bent line of play, the width ran across the page (square to the straight tee-to-green line, so too wide where a leg runs at an angle) and stopped at bunkers. Since 4.7.0 the fairway is grown 1 m past the drawn spline on each side before measuring (`FairwayArea.GameEdgeMetres`): 138 measure lines laid edge to edge across the Nodens Estate fairways end a median 1.04 m outside the spline, whatever light-rough edge the spline has (that band lies beyond the fairway's edge), so widths drawn from the spline read about 2 yds narrow. With the edge, 135 of 142 lines agree within a yard.
- **Spot heights:** feet relative to the green centre, every 50 yds from 125 yds. The calibrated greens-book terrain is used: hardness 0.85, blur 1 m. A spot height is skipped where it would collide with a number.
- **Aim points and green:**
  - Aim points (dogleg and lay-up) show the yards from the back tee and to the green.
  - Green depth, front and back.
- **Footer:** par disc, then a row for each tee set with name, yards and elevation change to the green, then the hole number. The designer credit and the Studio note are at the bottom right.

## Profile (6.1.0)

A band between the map and the footer (`ProfileBandHeight`, 78 units; the map is that much shorter): the hole's height along its line of play, yards from the back tee across, every 2 yds. Heights are feet against the green, the same 0 ft as the map's spot heights, so the tee reads as the map's back tee label does (T3 +31 on Nodens Estate's 3rd). A deep green line over a fairway wash, faint lines every 50 yds, yards every 100 under it, two heights up the left, and gold dots with their heights at the tee and at 250, 300, 400 and 500 yds where the hole reaches them short of the green. A hole with less than 20 ft of rise and fall is drawn on a 20 ft range (`HoleProfile.MinSpanFeet`), so small ripples stay small. A course with no terrain model gets a line saying so instead. The heights are the hole facts file's (`HoleProfile.Of`), shifted to the green.

## 3D green card (4.5)

With **3D green card** ticked on the Yardage book page (Studio: the **Add:** row, saved per course in `CourseExtras.YardageGreen3D`, off to start with; CLI `--green-3d`), each page gets a small card with the green as a 3D slab:

- **The slab** is the greens book's 3D view: seen from the approach, heights stretched ×5, with contours, slope arrows (about 18, at half the greens book's line weight) and a flag at each pin. In the PDF the coloured surface is a 300 dpi picture and the rest is vectors (before 6.3.2 the surface printed white in the PDF; see the greens book's **3D Green**).
- **Colours** run from deep green at the green's lowest point, through sage and straw, to the page's gold at its highest (`ElevationPalette.Clubhouse`). That keeps the card with the Clubhouse look; the greens book keeps its blue-to-red.
- **Under the slab** are a low-to-high bar and the green's fall in inches. The greens book's cautions ("est. outline", "implausibly steep") follow in small type.
- **Where it goes**: the map corner that covers least of the hole (`YardagePageRenderer.GreenCardRect`). Each corner is scored on this hole's fairways, greens, bunkers and line of play, and far more heavily on its numbers: carries, widths, aim points, spot heights, the tee labels and the green marker. Ties go to the top right, then the top left. The card stays inside the arc label columns at the sides, so no yardage on the arcs is hidden.
- The green is read with the greens book's own finer cell, on the same terrain model as the page.

```bash
dotnet run --project src/Pga2K25.Cli -- yardage samples/courses/cassimbo.course -o out --green-3d
```

## Distance arcs from the pin (5.5)

With **Distance arcs from the pin** ticked on the Yardage book page (Studio: the **Add:** row beside 3D green card, saved per course in `CourseExtras.YardagePinArcs`, off to start with; CLI `--pin-arcs`), the page swaps its full circles from the green centre for short dashed arcs from the pin, as the Field Guide hole plates draw them (`PinArcs`, shared by both):

- **Where:** every 50 yds from 100 to 300, from the first pin, none within 30 yds of the back tee. Each arc reaches 62 yds either side of the line back to the tee, so it crosses the hole and its rough, not the whole page.
- **Labels:** in the page's gold at the arc's end on the player's right. Where a carry, width or aim-point number already sits there, the label slides out along the arc; if it still has no room it is left off, since the number already on the page says the same.
- The dashed arcs from the tee (when the page draws them) are unchanged.

```bash
dotnet run --project src/Pga2K25.Cli -- yardage samples/courses/cassimbo.course -o out --pin-arcs
```

## Pocket book

With **Pocket book to print and fold** ticked on the Yardage book page (Studio: the **Add:** row, saved per course in `CourseExtras.YardagePocket`, off to start with; CLI `--pocket`), a folded 4.25 × 6.87 in booklet is made beside the tall pages, which don't change. Studio shows its spreads after the hole pages, and **Open pocket book to print** opens the print PDF.

- **Pages** (`PocketBook.Pages`): a cover (the course's seal or lockup, or its name), two facing pages per hole, a scorecard, a key, and a back cover. Notes pages are added before the back cover until the count divides by four. 18 holes make 40 pages.
- **Left page:** the hole's map, with 48 m shown past the green. Its numbers follow their own rules, because the same map at two thirds the size is crowded (`YardagePageRenderer.LayCompactLabels`): each is given a place clear of those before it, in the order aim points, hazards, width tags, spot heights. A hazard's numbers move out from it with a thread back; a width tag slides along its line; a width or height with nowhere clear is left off.
- **Right page:** the greens book's green with fewer arrows, and its pin labels moved off them; plays-like yards; the hole's profile; boxes for score, putts, fairway (not on a par 3), green hit and penalty; two lines for notes. The greens book's cautions ("estimated outline", "implausibly steep") are in the page's top corner.
- **Plays-like yards:** 1 yd for every 3 ft of climb or fall, the course cards' rule. A par 3 reads from each tee; a longer hole from 200, 150 and 100 yds out along its line of play. Wind, roll and lie aren't in it.
- **Slope colours** are the greens book's choice (see [Slope colours](greens-book.md#slope-colours)).
- **Printing:** the print PDF is Letter, two pages across the top of each side, 10 sheets for 18 holes. Print at 100%, on both sides, flipped on the long edge; cut along the dashed line, stack the sheets in order, fold and staple.

```bash
dotnet run --project src/Pga2K25.Cli -- yardage samples/courses/cassimbo.course -o out --pocket --png
```

## Rock footprints

Rocks are drawn as they show above the ground, from the measured rock shapes in [Rocks](rocks.md). Each rock's outline is
turned by its yaw, scaled and cut where the ground meets it; nearby rocks merge into one outcrop shape. Rocks sunk out of
sight are left out. (Earlier releases guessed each rock's size from the clear space between it and the nearest plant.)

## PDF size

Merged shapes are traced on a 0.35 m grid, far finer than print can show. Two steps keep the PDF small:
- Every projected outline is simplified (Douglas–Peucker, 0.1 page units = 0.001 in) as it is added to a path (`MapProjection.AddPolyline`).
- Distance arcs are drawn only where they cross the map. Whole dashed circles would otherwise add hundreds of invisible dashes per arc.

Together these bring the 18-hole Cassimbo workbook from 39 MB down to about 6 MB, with no visible change.

## Known limits

- Par 3s under about 175 yds get no spot heights or widths. The page is mostly tee, green and arcs.
- Tree footprints are estimates. Rock shapes are measured, but only across one direction, so a long slab may be drawn rounder than it is (see [Rocks](rocks.md)).

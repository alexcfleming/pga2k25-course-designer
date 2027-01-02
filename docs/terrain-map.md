# Terrain map

A single high-resolution, north-up PNG of a routed but unbuilt plot, made for planning. Sketch fairways, bunkers and green complexes over it by hand or in an image editor.

```bash
dotnet run --project src/Pga2K25.Cli -- terrain samples/courses/sagan-khushun.course -o out --credit "NAME"
```

The output is `<course> - Terrain Map.png`. At the default 4 px per metre, a 1.5 km routing gives roughly 7,000 × 6,500 px, which is about 28 × 26 in at 250 dpi. [Course Designer Studio](studio.md) draws this map live in its workspace and builds the PNG and the PDF with the default options.

`--pdf` also writes `<course> - Terrain Map.pdf`, the same sheet drawn by the same code. Contours, routing, labels, grid and panel are vectors, so they stay sharp at any zoom or print size; only the relief or slope shading is an embedded image. The page is the PNG at `--print-dpi` (default 250): Sagan-Khushun's sheet is 28.2 × 25.8 in, and the PDF is about 4 MB against the PNG's 19 MB. A sheet that would pass PDF's 200 in page limit gets a higher dpi instead.

## What's on the sheet

- **Contours.** The interval is the smallest of 1 / 2 / 5 / 10 / 20 … ft that keeps the ground within 80 m of play to at most 60 levels. Every 5th line is a heavier **index contour**, labelled in line (the line breaks around the number). On steep ground, minor contours are dropped where they would run closer than 7 px; index contours are always drawn.
- **Shading.** `relief` (default) is a pale elevation tint with a soft north-west hillshade. `slope` shows planning classes: 0–3 % green sites, 3–8 % fairway, 8–15 % steep for play, 15–25 % needs grading, over 25 % severe. `none` is plain paper.
- **Sea.** Every plot has the game's sea plane at world 0 m; it shows wherever the ground dips below it. Berwick Coast has no ocean props, yet its in-game coastline follows the modelled 0 m line. When the plot does have ocean props (`OceanChurn…` surf and wave prefabs), their placed height is used instead (also 0 m on stock plots). Ground at or below sea level (2 cm tolerance for blur) is filled blue, edged with a shoreline, and not contoured, and elevations are then measured **above sea level**. A sheet whose ground never reaches 0 m has no sea (Murray Estate). Inland hollows below 0 m fill too, as they would under a flat ocean. With ocean props, the log reports how far they sit from the modelled shoreline as a check. `--sea-level <m>` overrides the level; `--no-water` turns the sea off.
- **Ponds and streams** (`water[]` and the water tools' object paths, traced by `GreensBook.WaterTracer`; see the course-format doc for the evidence). Each `water[]` entry carries its water level, and that array holds two kinds:
  - **Painted streams.** These are brush-sized dabs, with a median longer half-size under 30 m. They are filled blue over their whole stroke, because the game cuts the channel to the water level: Berwick Coast's stream runs unbroken in game. Consecutive dabs at the same level and within two brush widths are joined into one stroke.
  - **Water planes.** These are large rectangles (Luke Muscat's course). Water shows only where the ground inside the rectangle lies below the level, so islands stay dry. Water is tinted by depth, from pale at the margins to darker below 3 m. Small pieces cut off by a rectangle's edge are dropped: in game every shoreline is rounded. Two pieces of water are joined by a 4 m shallow channel when a route between them over ground cut by lower brushes rises no more than 2 m above the level. On Luke's course that is the hole 1 creek, whose bed the replay leaves about 1.6 m high. Sangoma's five planes give four ponds, checked against in-game screenshots (holes 1–2, 4, 11 and 14). A 294 × 1,116 m strip shows nothing because the ground under it stands above its level. Water shows only where the replay is right: before edge-centred stamps were left out, hole 14's plane flooded its whole rectangle 20 m deep.
  - **The designer's water tools.** "Running water" and "create a body of water" don't write `water[]` at all. They are stored as `GeneratedRiverSetupPrefab` object paths flagged `isWater` (`CourseModel.WaterPaths`).
    - A body of water is a closed outline (`state` ≠ 0) with `heightRule` 1, and its `height` is the water level. The whole outline is filled, because the game digs the bed.
    - Running water is an open path that follows the ground (`heightRule` 0, `heightOffset` −2). It is drawn as a ribbon of the path's `width`, if its `height` is at least 0.25. A stream on its own has no single level, so its label reads the ground at the label point.
    - `height` reads as how full the channel is, though that is inferred. Devil's Perch's streams are all 1.0 and show in game. Sangoma's three (3, 6.3 and 12.7 m wide) are 0.01–0.08 and don't: no river runs beside the hole 14 pond, and a distance marker stands on dry ground 0.4 m from one's centre line.
    - drgnslyr221's Devil's Perch has 6 ponds and 8 streams made this way. Before, the maps showed none of them; the bridges and waterfalls over them were the only clue.
  - All kinds are edged, drawn over the contours and labelled with their level in feet. `--water-footprints` dashes the plane rectangles, which show where lowering the ground would flood. The log lists each body's level, area, depth and any joining channel. `--no-water` turns all of this off too.
- **Not water in game.** A plane shows water wherever the replayed ground dips below its level, and over shallow ground the replay can be a metre or two out. On Sangoma hole 11 the model floods a strip along the path west of the pond, about 0.6 m deep, that is dry in game. No marker or surface rule in the file separates it from real shallow water such as Luke's creek. So the designer marks such pieces: in the Studio, **Not water…** on the map toolbar, then a click on the piece. The marks save to `NotWater.json` in the course's output folder (`NotWaterMarks`). The tracer drops every separate piece a mark falls in before it joins pieces with channels, so the strip's channel goes too. Every product reads the file: terrain map, hole sheets, yardage book and scorecard maps. A fringe attached to a real pond can't be marked off without the whole pond.
- **Walking paths.** Open surface-10 splines narrower than 4 m are walking paths, not streams, and are drawn with the paths.
- **Spot heights** on hilltops (the highest point within 60 m that stands proud of its surroundings).
- **Lettered reference grid** of 100-yd squares, with columns A, B, C… and rows 1, 2, 3…, so notes can say "bunker at F7".
- **Routing as sticks and dots.** Each hole shows:
  - its back tee (●), route line and aim points (○), each aim point labelled with yards *from tee · to green*
  - a tick every 50 yd from the back tee, numbered every 100
  - a 15-yd green-site circle with a flag, and an arrow showing which way the site falls. When a green is already drawn at the end of the route, the circle sits on that green's centre.
  - a numbered badge with par, scorecard yards, and the rise or fall from tee to green
- **Drawn surfaces.** Any fairways, greens, bunkers, water and paths already in the file are shown faintly. Waste, rock and vegetation are left off.
- **Side panel**:
  - optional **region locator** at the top instead (`--region island|peninsula|bay|lake|inland [--seed N] [--region-km K]`, or Locator "Generated region" on the Place card): an invented landscape round the course (`Maps.RegionGenerator`), north up, with the course marked in red, a km scale, place line 1 naming the land and the site inset in the corner joined to the mark. Each shape is built with its sea to the west of the course and then turned so that shore faces the plot's sea side (the Place card's choice, else the surf props), so the region never disagrees with the course. Inland has no sea: a river, two lakes and hills. The generator uses its own random numbers (mulberry32), so a seed always draws the same coast; a test pins this.
  - optional **wind** block under the locator when the Place card has a wind rose (`Maps.WindRoseDrawing`): the rose, prevailing direction, calm and breezy shares, its source, and the holes into the wind and downwind (`Maps.WindExposure`).
  - optional **site inset** at the top (`--site-inset`, or Locator "The site" on the Studio Place card, saved in `Place.json`): a north-up square of the whole plot (sculpted ground plus routing), the sea hatched, and the course's footprint in red. The footprint is the fairways and greens plus every hole's route as a 50 m corridor, fused (`ShapeMerger`, 30 m closing). The plot is replayed at 8 m for it. The sea is drawn only when the plot has surf props, because unsculpted ground also sits at the sea plane (`Maps.SiteInset`).
  - totals, plus the sheet's relief and the elevation range in play
  - a hole table: par, yards, tee and green elevation, change, and the green site's **tilt** and **±ft** (see *Green sites* below)
  - legend, scale bar, north arrow and notes

Elevations are in **feet above sea level** when the plot has a sea, otherwise above the lowest point on the sheet. Yardages follow the game's rule: back tee → second waypoint → … → green, the same as the scorecard; the course file is the source of truth.

With a course logo (see [Course logo](course-logo.md)), the colour seal fills the empty foot of the side panel, and the ink mark leads each hole sheet's title.

## Blank plots (no holes yet)

A plot with no holes, such as one with only a clubhouse, range and practice area, is mapped whole. Use it to sketch routings.

- **Contour interval:** comes from the **buildable ground**. That is the gentle ground (20 % or less) connected to the clubhouse and practice facilities, found by flood fill, or the largest gentle area if there are no facilities. On a mesa such as Falcon's Nest this is the plateau, which gets 2 ft contours, rather than 800 ft of cliffs.
- **Steep-ground thinning:**
  - Minor contours thin on steep ground.
  - Index contours thin at twice that slope, except every fifth index line (each 50 ft at a 2 ft interval).
  - No contour labels are set on cliff faces.
  - Each sheet has at most about 120 index levels.
- **Landmarks** found among the placed props are marked and labelled:
  - the clubhouse
  - the driving range tee (from its dividers, bag stands and ball pyramids), with each yardage marker shown as a dot and its yards
  - the practice green (its flags)
  - a helipad
- **Side panel:** shows the plot's size and relief and each landmark's elevation in place of the hole table.
- **`--buildable`** maps only that buildable ground plus a 40 m margin. On Falcon's Nest that is the plateau top. This works for routed courses too, seeded from the holes.

Terrain map PNGs are written losslessly at maximum zlib compression.

## Hole sheets

`--holes 2,7,16` (or `all`), or **Build** on Hole sheets in [Course Designer Studio](studio.md) (every hole), makes one **US Letter portrait page per hole** for sketching hole features by hand. You get a 300 dpi PNG per hole in `<course> - Hole Sheets/` and one PDF, `<course> - Hole Sheets.pdf`. Both print at true scale; the footer says how many yards an inch is at 100 %.

```bash
dotnet run --project src/Pga2K25.Cli -- terrain samples/courses/sagan-khushun.course --holes 2,7,16 --credit "NAME"
```

- **Orientation is the yardage book's:** back tee at the bottom, green straight up the page, using the same rotation as `HoleAnalysis` (checked by a test). A north arrow turned to match is in the footer.
- **Window (since 2.5):** 40 m behind the back tee to 50 m past the green, and **75 yd past the route's widest point on each side** (tees, aim points and green; `--sheet-side`). A side the route never crosses to keeps 75 yd past the tee→green line. Fairways play 30–50 yd wide, so a straight hole shows about L75–R75. A dogleg shows more on its corner side; Murray Estate hole 3, with its aim point 72 yd right, runs L75–R147.
- **Strip and notes column:** the map is a strip down the left of the frame, with the hole's whole length filling the frame's height. Long holes are therefore smaller scale: about 38 yds/in for a 215-yd par 3, and 60–80 yds/in for long par 4s and 5s. A short, wide hole stops at a strip width that leaves the notes column at least 180 pt (yardages included); it then sits centred top to bottom at a larger scale.
- **Green detail (since 3.2):** the top of the column beside the strip is a close-up of the green: a square **50 yds a side centred on the green** (the drawn green's centre, or the green anchor before one is drawn), turned like the sheet so the green sits up the page as on the strip, with a dashed square on the strip showing where it is. It is surveyed on its own 0.25 m raster and **contoured every foot**, index every 5 ft, on the sheet's datum, so its heights read as the strip's. Minor contours closer than about 1.2 pt are thinned on steep banks. It shows the relief shading, drawn surfaces (green, bunkers, water, paths), a 10-yd grid, the pins numbered with their heights, and a small cross at the green's centre with its height (left off when a pin sits on it). There is no green-site circle or fall arrow here; the strip keeps those. The square is as wide as the column allows, up to 230 pt (about 15 yds to the inch), with a 0–20 yd scale under it. A green longer than 50 yds runs off the square. `--green-inset 0` (CLI) leaves it off (`HoleSheetOptions.GreenInsetYards`, `HoleSheet.Green`, `HoleSheetRenderer.DrawGreenInset`).
- **Code (since 7.2):** a 28 pt square of black and white cells at the bottom right, beside the north arrow, says which hole the sheet is and where on the ground its map sits, so a scan always lands on its own hole. `HoleSheetOptions.Code` leaves it off. See [Hole sketches](hole-sketches.md#importing-scans).
- **Hole design notes** fill the column beside the strip, under the green detail. They are the Readiness card's notes for the hole: Miss cost and Hazards on par 4s and 5s, and Second shot on par 5s. Why wide appears once written, and the hole's own note goes last. A written note prints its text. An unwritten one prints its question with three ruled lines, and the rest of the column is ruled for pencil. Par 3s get a ruled column. The notes come from `Readiness.json` in the output folder, from the Studio build and from the CLI.
- **Sheets printed before 2.5** were as wide as the page's shape allowed (about 560 yd across a 550-yd par 5). Scans of them still import; see [Hole sketches](hole-sketches.md).
- **Finer terrain:** a 0.5 m raster. The contour interval is the smallest of 1 / 2 / 5 … ft that keeps the ground **within 50 m of this hole's route** to 60 levels or fewer, so a hillside or the sea at the edge of the page doesn't coarsen it. On Sagan-Khushun every hole tried came out at 2 ft (index every 10 ft). Minor contours are thinned where they would run closer than 2 pt, and slivers left by the thinning are dropped.
- **A grid on the hole:** lines every 50 yds from the back tee (labelled in yards down both sides of the strip), and every 50 yds left and right of the tee→green line (`L50 · C · R50`, as you walk to the green) along the top and bottom. A spot height sits at each crossing.
- **Width marker (since 2.9):** three bars at the top of the strip, centred on the C line, 45, 35 and 25 yds long at the sheet's scale (widest on top, labelled at the right). Hold one against a fairway you've pencilled in to read its width. Contour labels and spot heights keep clear of it (`HoleSheetRenderer.WidthMarker`).
- **The hole:**
  - route, aim point and ticks every 25 yds, with the ground height at every 50
  - the green site as an outline only, so the ground under it stays clear for sketching, with its fall arrow
  - neighbouring holes as faint dashed lines with their numbers
  - drawn surfaces and sea as on the plot map
- **Header:** hole, par and yards, tee → green elevations, the green site's tilt and ±ft, and the elevation range near the hole. There is no badge on the map itself.
- **0 ft** is the same on every sheet and on the plot map: sea level, or the plot map's lowest point when there is no sea.

## Game budget (rough estimate)

The side panel shows meters for the course designer's budget counters: **Objects** (how many things are in the plot), **Memory** (driven mostly by how many different things there are) and **File size**. The file doesn't store either counter; the game works them out when it loads the course. `GameBudget` in `src/Pga2K25.TerrainMap/GameBudget.cs` estimates them from what the file holds:

- **Objects** = placed items + plants in scatter groups + planted-area trees (area × `fillPct` × 33.5) + 2.5 per metre of wall, fence or other object path + 8 per hole + 0.118 per terrain stamp, out of about 119,350.
- **Memory %** ≈ 9.8 + 0.32 × the number of different assets + 0.10 × √objects.
- **File size %** ≈ the course description's unpacked size ÷ 384 MB.

The designer has a fourth meter, **Terrain**, that Studio doesn't estimate yet: no reading of it has been taken. The panel lists it as "read it in the designer". Readings of all four meters can be typed on the Readiness page (Sign-off card); they win over these estimates in Publish readiness (`game-meters`, `bunker-stamping`) and are kept in Readiness.json, so the terrain meter can be fitted once four to six courses have a reading.

The object constants fit six in-game readings (object % / memory %): Sagan-Khushun 72.5 / 62.7, Wakinyan Dunes 0.7 / 14.3, Blackwolf Lenz Upper 6.3 / 46.9 and Murray Estate 11.7 / 28.1 (2026-10-26), and two of Plot Starter's generated plots with nothing placed and no holes (2026-11-08): PS2 Dunes Layered, 2,455 stamps, 0.2 / 16.8, and PS4 Chop Hills, 19,086 stamps, 1.9 / 12.6. Those two show that terrain stamps count as objects (0.118 each); all six now fit within 0.11 points. Memory is the 2026-10-26 fit and still matches the first four within a point, but the two bare plots read 16.8 % and 12.6 % where it gives about 11.5 and 14.6, the other way round from anything in the file (the second had its theme and backdrop changed), so something the file doesn't show adds to memory. The file size meter rests on those two bare plots only (7.29 MB of description read 1.9 %, 0.94 MB read 0.2 %). The panel labels all three as rough, and the designer's own counters are the real figures. The meters turn red from 90 %.

Readings from Halvoy (almost nothing placed, no holes) and Berwick Coast (few items, 833 m of walls) would test the per-hole and per-metre parts. A count of Murray's pines in game would test the planted-area scale. That scale suggests planted areas hold far more trees than the plain area × `fillPct` the planting overlay uses.

## Planting

With planting on (Studio's **Planting** toggle, or `--planting` on the CLI), the map shows what the designer planted. It is drawn over the contours and under the routing:

| Layer | Drawn as |
|---|---|
| Trees | A crown at its canopy size (4 m radius at scale 1). Broadleaf trees are light green with a dark edge and conifers are dark green, so they read apart in black and white; **Trees by type** off (`--trees-one-colour`) draws one green. |
| Bushes, flowers | Small dots (bushes green, flowers rose). Hole sheets leave flowers off. |
| Grass and fescue | Stipple. |
| Walls and fences | A line, dashed for fences. |
| Cleared ground | Where the designer cleared the game's own trees (`clearTrees`, brown, fine dots) or its grass, rocks and small plants (`clearDetail`, tan, longer dots): a faint wash and a dotted edge, under everything planted. Studio's **Cleared** toggle; on by default. |

The course file stores planting three ways, and all three are shown:

- **Placed one by one**: each item's position and size (`placedObjects4[].Value.items`).
- **Scatter groups** (`clusters`): a centre, a radius and a count. The game places the copies itself, so the map draws the circle dashed and tree groups carry their count (×14).
- **Planted areas** (`splines` with `fillPct`): a closed outline, hatched, labelled with an estimate of area × fill. Reading `fillPct` as instances per m² is inferred: Murray's four Eastern White Pine areas come to 49,371 m², or about 370 trees.

The side panel adds a **Planting** section, with tree totals (≈ where groups or areas are involved) and the six commonest tree species, plus legend rows for the layers that are on. Kind and species come from the asset's folders (`…/Trees/Birch_River/…` is a broadleaf "Birch River"; names with Pine, Larch, Cedar, Spruce, Fir and the like are conifers), and the [plant list](plant-list.md) corrects the bushes that are filed as trees.

Vegetation the game generates by itself (its tree, plant and grass density settings, which change with each theme) isn't stored in the file and isn't shown; the cleared ground shows where it won't grow. The tree density layer (`treeDensityMap`) is empty on every file seen, so it isn't drawn. The Planting card in Studio adds a **Cleared ground** row with the acres cleared of trees and of detail.

**Out of bounds** (`outOfBounds2`) is not drawn on any map, sheet or book since 8.1: an old area can stay in the file with no way to delete it. `TerrainMapOptions.ShowOutOfBounds` draws it as before (the ground beyond hatched grey, its edge a dark line with white stakes), which the sketch import uses to read sheets printed before 8.1. Publish readiness checks it against play (`out-of-bounds`).

The code is `Planting` and `PlantSpecies` in `src/Pga2K25.TerrainMap/Planting.cs`, plus `TerrainInk.DrawPlanting`. The extra records (`PlacedCluster`, `PlacedArea`, `ObjectPath`) are read in `CourseModel`.

## Green sites

Green sites are shaped and levelled in the game when the green is built. The figures describe the ground **as it lies**, so you can see how much shaping a site needs. They are not a warning that the green will play that way.

- **The site** is the drawn green, when one already sits at the end of the route (its last point can be well off the green's centre: 11 m on Murray Estate 1). Otherwise it is a 15-yd circle around that point.
- **Tilt** is the grade of the plane that best fits the ground over the site, and the fall arrow points down it. A steep, even hillside has a high tilt.
- **±ft** is the furthest the ground departs from that plane: how lumpy the site is. A site among dunes can be nearly level overall but uneven (Berwick Coast 11: 3 % tilt, ±18 ft).
- **Green ft** is the ground at the site's centre.
- **Hiding circles on drawn greens.** Once a hole's green spline is drawn, the spline shows the green, so its 15-yd circle and fall arrow only add clutter. `--no-drawn-green-sites` (Studio: **Green-site circles on drawn greens**, under the map options) hides them on those holes. Greens not yet drawn keep theirs, the flag stays, and the figures in the holes table and on the hole sheet header are unchanged. The legend drops the green-site row when no circle is left.

## Terrain model

The terrain is rebuilt by replaying the file's height stamps in order (`TerrainReplay`, shared with the greens book and yardage book). Each stamp is drawn with **its real brush shape**:

- The designer has 69 landscaping brushes (`assets/brushes`, cut from the palette). A stamp's `type` is the palette slot + 8 for slots 0–29 and + 9 for slots 30–68. Type 38 isn't in the palette. This was found on a test plot with one dab of each brush (`samples/courses/brush-test-plot.course`).
- The brush image spans **±scale** metres around the stamp. The designer's "100 yd" brush is stored as scale 17.81, and its hard circle is about 32 m across in game.
- At rotation 0 the image's top points to +Z. `rotation.y` turns it like a Unity Y rotation.
- **Stretched brushes** (4.8.0): a brush stretched in the designer's advanced settings saves `scale.z` different from `scale.x`. Its image spans ±`scale.x` along its own X and ±`scale.z` along its own Z, stretched before it is turned. Before, every brush was read as square (`scale.x` both ways). On a tester's course, long thin coastal flattens 386 × 162 m, read as 386 m both ways, reached 340 m inland and sank holes 14–16 below the sea in vertical-walled pits; read stretched, its 125 in-game measure points go from 16.6 ft to 1.8 ft RMS. Sangoma's 2,278 marker heights go from 4.27 ft to 2.86 ft RMS.
- **Raise** (tool 1) adds the value × the brush's in-game strength. Since 2.8.0 that is the **measured model** (`MeasuredBrushes`, on by default), from Plot Starter's PS0 Calibration plot: a brush peaks at (icon peak ÷ 0.9529)^0.65, so the soft round (type 54) reaches about 60 % of its dial, not the icon's 45 %. Three brushes use shapes measured from in-game points: the soft round falls from 0.60 at its centre to nothing at 1.36 × scale; the hard round (8) is a long slope from 56 % to 105 % of scale; the big square (72) is a cliff at 97.6 %. Every other brush keeps its icon at the in-game strength.
- **Flatten** (tool 0) moves the ground towards the value, scaled so every flatten reaches its value at the brush's strongest point. (Plot Starter found one soft round that didn't; reaching the value fits Cassimbo's greens and Devil's Perch far better.) Since 5.2.1, big flattens with a measured shape (soft round, hard round, big square over 300 m, `FlattenReachMaxScale`) move the ground by the brush's weight instead, as a raise does; see "Big flattens" below.
- **No final blur** in the measured model: the measured shapes already include the game's smoothing, and a cliff's edge fits best without. The icon model (`MeasuredBrushes = false`) blurs 1 m where the course sets `blurHeight`.
- **Small flattens are read as ground samples** (`FlattenSamples`). The designer's flatten picks up the height under the cursor, so a small flatten's value is the game's own ground there: 85 % of Sagan-Khushun's sub-4 m flatten dabs sit within 3 in of the replay. Where a flatten under 8 m (`FlattenSampleMaxScale`) is up to 1 m (`FlattenSampleMaxMetres`) away from the replayed ground, the ground is first shifted by that gap, fading out at twice the stamp's scale (`FlattenSampleReach`). Larger gaps are taken as a height set on purpose. Without it, Sagan-Khushun green 9 showed a 17.6 in crown at pin 1, where the game has a gentle hollow: two 7.1 m dabs landed on ground the big sculpting brushes had left 0.84 m too low. Settings were swept against Cassimbo's spot heights: flattens up to 30 m with a 1.5 m gap also cleaned up the rest of Sagan green 9, but took Cassimbo holes 1 and 7 to 22 % and 26 % of range. An in-game capture of Sagan green 9 (docs/greens-book.md) scores 10.3 in RMS without and 5.4 in with the defaults.
- Unknown types fall back to the old round disc (diameter = scale, `Hardness` 0.85, `LargeBrushHardness` for brushes 40 m or more).
- **Where first flattens agree, the whole area moves** (`AreaLifts`, 2027-01-02; part of `FlattenSamples`). The big sculpting brushes can leave the replayed ground metres too low or high. Each finishing flatten then repairs only its own patch and leaves a false trench between the strokes. So where four or more first strokes (flattens under 30 m, with no earlier flatten under 100 m over their centre) lie within 75 m of each other, all on the same side of the replay, the middle one over 1 m out and the rest within half of it, the ground is moved by the middle gap: flat to 20 m past the strokes, then fading out. The move goes in right after the last brush of 100 m or more over the area, so every height set later still holds.
  - **Evidence:** Pilolcura green 7. Six first strokes sit 8.7 to 15.2 ft above the replay (middle 11.2 ft), and the green came out with 12.7 ft of fall. Alex confirmed on 2 Jan 2027 that in the game it is fairly level with a drop-off behind. With the move it has 1.4 ft of fall and the drop-off stays; moving it 9 or 13 ft instead gives 2.9 and 3.9 ft.
  - **How sure this is:** it rests on that one green, and no height there has been measured in the game. What the area's true height is comes from the strokes alone. Nothing else changed: no other green on Pilolcura, nor any on Blackwolf, Nodens, Cassimbo, Links Lowland, Halvoy or the sample courses, meets the conditions.
  - **Tried and not used:** different brush shapes for the big sculpting brushes moved the six gaps but none cured them, and made others worse; reading bigger or further-out flattens as samples (`FlattenSampleMaxScale` 15 m, `FlattenSampleMaxMetres` 5) brought this green to 5.7 ft but took Cassimbo hole 1 from 3 % to 20 % of range.
- **Raises and lowers centred on the plot edge are left out; flattens there count** (`SkipEdgeStamps`). The designer clamps the centre of a brush dragged past the edge to ±1000 m.
  - **Raises and lowers:** the game doesn't apply them. On Sangoma, six 1000 m lower squares centred on z = ±1000 would put the ground 35–100 m below the game's own marker heights, even 6 m from the edge. Since stretched brushes are read, those six turn out to be 1000 × 1 m strips along the edge that reach nothing inland, so the rule no longer changes Sangoma either way; it stays until a course shows otherwise.
  - **Flattens:** the game does apply them. Links Lowland's ocean is 19 large flattens dragged along its two sides; without them the map showed a few inland lakes where the game has sea down both sides with bays running in.
  - **How sure this is:** no in-game marker lies under an edge flatten on any course yet, so the flatten half rests on Links Lowland as seen in the game. Keeping them moves the ground at holes by under 0.4 m on the samples (2 m on Wakinyan Tournament), but it can change scenery past the routing a lot: Berwick Coast's sea goes from 7.5% to 17% of the plot, on its far side.

**Bunker depths (optional, `BunkerDepths`, CLI `--bunker-depths`).** The game cuts each bunker below its edge when it builds the course, from the designer's bunker sliders, so the cut is not in `height[]` and the plain replay shows sand level with the grass round it. Studio reads the sliders (`CourseModel.Bunkers`, and `Bunker` on each painted dab and drawn bunker): the course's own in `bunkerSettings2` (base depth, lip start, lip depth, lip steepness, flat floor, for regular and pot bunkers), and a bunker's own in `bunkerOverrideParameters`, where −1 means "the course's value". A bunker's own flat floor is 0 (the course's setting) or 1 (on) in every file seen; 2 is read as off.

- **What is known.** The floor is lip depth + base depth below the edge; the file stores that sum as `stampDepth` (0.15 + 0.15 = 0.3 on Murray Estate, 0.85 + 0.73 = 1.58 on Shinnecock Hills).
- **The game's distance markers do not include the cut.** On Nodens Estate (16 Nov 2026), 14 markers at least 0.6 m inside bunkers set 0.5 m deep read a median 0.08 m *higher* against the replay than the nearest marker just outside (quartiles +0.01 to +0.16 m); 14 more in 0.4 m bunkers read the same as outside. A cut would show as −0.4 to −0.5 m. So the markers read the ground before bunkers are stamped, and no in-game reading of the cut's shape exists.
- **So the option is off by default.** Everything checked against the markers (the tables below, the measure lines, the hole simulator's terrain study) keeps the plain replay.
- **The shape is a judgement.** With the option on, `BunkerCut` lowers each cell of sand by its distance in from the sand's edge (touching dabs and outlines count as one bunker): down a lip face of 20° at steepness 0 to 80° at steepness 1, then a floor easing down the base depth at 1 in 6. A bunker too narrow for that never reaches its full depth. Lip start, flat floor and pot bunker objects are read but not modelled. Check a bunker that matters in the game.

**Checks:**

The measured model against the icon model on every measured set (2026-11-10, `samples/calibration/brush-markers` and the course files' measure points):

| Set | Points | Icon model | Measured model |
|---|---|---|---|
| PS0 Calibration plot (Plot Starter) | 96 | 11.6 ft | 1.4 ft |
| Sangoma markers (two saves) | 3,582 / 2,275 | 2.7 / 7.6 ft | 1.5 / 5.3 ft |
| Devil's Perch markers | 42 | 15.5 ft | 11.2 ft |
| Halvoy markers | 12 | 8.1 ft | 4.3 ft |
| Berwick Coast saved points | 46 | 1.6 ft | 0.8 ft |
| Cassimbo greens 1, 7, 10, 13 (% of range) | | 3.3, 12.6, 7.7, 6.6 | 2.5, 10.0, 7.5, 5.9 |
| Sagan-Khushun green 9 | 14 | 5.4 in | 4.3 in |
| Berwick route legs, typed | 36 | 2.21 ft | 2.32 ft |
| Murray route legs, typed | 8 | 9.3 ft | 9.5 ft |

Water traced over the new ground: Luke's seven ponds and joined creek hold; Sangoma's dry strip west of hole 11's pond now traces dry, as in game; but hole 11's pond reads about 4,650 m² (9,300 before) with its front 50 yds from the tee, where the screenshot shows nearer 20–45, and hole 14's spreads to about 11,200 m² where the game shows a small pond (3,000–8,000 before). Pond banks hinge on sub-metre heights near the water line, so Sangoma's ponds are the place to watch. On Luke's plot, soft lowers near the east edge now dip about 3 m below the sea plane over 4,500 m² out past play, so the map takes the sea plane as its datum there; whether that ground is under water in game isn't known yet.

**Big soft rounds (2.9.0).** The soft round was measured at scales 50 and 400 only (`TerrainModelOptions.SoftRoundMeasuredMaxScale`, default 450). Stretched over Sangoma's ten 720 m lowers, its wider, stronger profile sank the ground by hole 14's pond about 6 m, and the pond ran to its plane's edges (4,300 m²; the "hole 14" screenshot shows a banked pond of about 40 × 45 m with an outlet east). Soft rounds over 450 now use the icon model; the hard round and big square keep their measured shapes at any size (the big square's edge was checked at 1000). On the re-sculpted Sangoma (13 Nov 2026):

| | Measured at any size | Soft rounds over 450 on the icon |
|---|---|---|
| Hole 14 pond | 4,240 m² | 2,120 m² |
| Hole 11 pond | 4,570 m² | 4,470 m² |
| Holes 1–2 pond | 17,210 m² | 18,110 m² |
| Sangoma markers (2,290 / 3,622 / 184) | 5.27 / 1.53 / 0.76 ft | 4.26 / 1.52 / 0.76 ft |
| Devil's Perch markers (64) | 12.41 ft | 12.47 ft |
| Luke's ponds, total | 35,340 m² | 38,280 m² |

None of the saved marker sets lies by hole 14's pond, so the screenshot is the evidence there; measure-tool lines on the ponds would check the banks.

**Big flattens (5.2.1).** Links Lowland is a low links plot whose sea is set by 9 big squares (1000 m) and 49 soft-round flattens of 300–950 m, many dragged along the plot edge. Every tee and green is on dry ground in game, but replaying those flattens to their full value put the shore 6.2 ft low on average, and seven tees or greens in the sea on the hole sheets. Two changes fit its 75 measure points (laid along the shores and at the tees, 8 Dec 2026):

- Measured flattens over 300 m (`FlattenReachMaxScale`) no longer reach their value: they move the ground by the brush's weight, as a raise does. Smaller flattens (greens, tees, finishing work) still reach theirs, and brushes without a measured shape are unchanged.
- The 450 m icon limit above applies to soft-round raises and lowers only; soft-round flattens keep their measured shape at any size.

| | Before | 5.2.1 |
|---|---|---|
| Links Lowland measure points (75) | 6.71 ft RMS, 6.2 ft low | 0.79 ft RMS, 0.5 ft high |
| Links Lowland tees and greens at or under the sea | 7 | 0 |
| Sangoma hole 14 pond | 1,250 m² | 1,110 m² |
| Murray Estate typed route legs (8) | 9.5 ft | 10.5 ft |

Both changes are needed on Links Lowland: the size limit alone left it at 4.4 ft RMS. Murray's twenty 642–1000 m soft-round flattens are the cost; its evidence is 8 typed legs, against 75 saved points here.

Earlier checks, on the icon model:


- **Berwick Coast:** 36 tee → aim and aim → green height changes, measured in game on the route markers (`samples/calibration/route-heights`). RMS error 2.2 ft; the old round-disc model was 22 ft.
- **Murray Estate:** 7 legs, 7.4 ft (was 15 ft). Hole 3 aim → green is still 17 ft out.
- **Cassimbo greens:** calibration stays within 3–13 % of each green's range (holes 1, 7, 10, 13: 3.3, 12.6, 7.7, 6.6 % with flatten samples; 4.1, 11.5, 9.2, 6.1 % without).
- **Sangoma distance markers:** the file's 2,290 `distanceMarkers` carry the game's own ground height (`CourseModel.DistanceMarkers`). The replay is a median 0.4 m low, with an RMS of 2.3 m (5.7 m before edge-centred stamps were left out). The rest of the error is spread over hundreds of overlapping 400–700 m soft brushes, and capping big brush sizes didn't help.
- Overlaid on an in-game overhead of Berwick, the old model's coins and craters are gone and the modelled 0 m line follows the real coastline.

- **Test plot peaks:** raises set to +100 ft, measured in game. The rough streak (type 53) reaches at least 94.7 ft (model 91). The splatter (type 49) has peaks of 49, 68 and 71 ft (model 60). So a raise does rise by value × brightness, with dim brushes rising less. Rescaling raises to the icons' white level (243, not 255) made the route heights slightly worse, so it isn't applied.

**Pre-made plot terrain.** Some designer plots come with terrain that exists before any brushes, controlled by a plot setting: `hillsHeight`, in metres (a fresh blank plot has 10, shown in the designer as 33 ft; Plot Starter found the field). Studio reads it: when it is above 0, an amber chip beside the terrain map's title says so, and Publish readiness flags `premade-hills`. It behaves differently from brush terrain and isn't modelled here: the replay only knows the brushes in `height[]`. Set that option to zero and flatten the plot (as Alex does) before relying on these maps. If a plot still has its pre-made terrain, the maps will be wrong wherever it shows.

The images come from screenshots of the palette icons, so fine detail is approximate (texture brushes, exact edge softness). That is the likely cause of Murray Estate hole 3: its green sits partway out on a splatter and two streak raises, where the placement of the texture's lumps matters. Check critical grades in the game.

## Options

| CLI | Default | |
|---|---|---|
| `--full-plot` | routing + 150 m | Map every terrain stamp instead (the whole plot) |
| `--margin` | 150 | Metres around the routing. However small, the sheet keeps 20 m round every tee and every green site's circle, so the sites stay whole |
| `--interval` | auto | Contour interval in feet |
| `--index` | 5 | Every n-th contour is an index contour |
| `--shading` | relief | `relief`, `slope` or `none` |
| `--ppm` | 4 | Output pixels per metre; text and line weights scale with it |
| `--cell` | 1.0 | Terrain raster (m) |
| `--grid` | 100 | Grid square (yd); 0 hides the grid |
| `--hardness` / `--large-hardness` | 0.85 / 0.3 | Falloff for small / large brushes of unknown shape (round-disc fallback) |
| `--sun-light` | off | Light the relief from the course's sun, where it stands at the course's time of day (see the [3D view](3d-view.md) for how the sun's path is worked out; not below 20°) instead of the page's upper left. Studio: **Light the relief from the game's sun** in the terrain options. Off by default because a sun from the bottom of the page can make hills read as hollows |
| `--bunker-depths` | off | Cut the bunkers below their edges by the designer's bunker sliders (see "Terrain model"; a judged shape, not a measured one) |
| `--smooth` | 0 | Extra Gaussian smoothing (sigma, m) before contouring |
| `--no-features`, `--no-summits` | shown | |
| `--holes` | | Hole sheets instead of the plot map (`all` or a list) |
| `--sheet-grid` | 50 | Hole sheet grid (yd) |
| `--sheet-side` | 75 | Hole sheet ground past the route's widest point, each side (yd) |
| `--green-inset` | 50 | Hole sheet green detail, the square's side (yd); 0 for none |
| `--no-pdf`, `--no-png` | both | Hole sheet outputs |
| `--sea-level`, `--no-water` | from ocean props | Sea level (world m), or no sea |
| `--water-footprints` | off | Dash the water planes' rectangles |
| `--no-drawn-green-sites` | shown | Hide the green-site circle and fall arrow on holes whose green spline is drawn |

## Code

`src/Pga2K25.TerrainMap`:

- `TerrainSurvey`: the window, replay, datum, interval choice, contours (via `GreensBook.MarchingSquares`, run in parallel per level), summits and per-hole figures
- `TerrainInk`: SkiaSharp drawing shared by both sheets.
  - Shading is rasterised at the terrain resolution and drawn through the projection with cubic resampling, at any rotation.
  - Contour labels are placed first so the lines can be clipped around them.
  - Route labels try 16 positions to stay clear of routes and other labels.
  - It also draws the routing and green sites.
- `TerrainMapRenderer` / `TerrainMapBuilder`: the plot map
- `SheetCode`: the code printed on a hole sheet, and reading it off a scan.
- `HoleSheet` / `HoleSheetRenderer` / `HoleSheetBuilder`: hole sheets (window, strip and notes column, finer survey, Letter layout, PNG + PDF); `HoleSheetLayout.FullWidth` is the pre-2.5 sheet, kept for importing old scans. `Readiness.SheetNotes` turns the Readiness card's hole design notes into the notes column.

Tests are in `tests/Pga2K25.Tests/TerrainMapTests.cs` and run against `samples/courses/sagan-khushun.course`.

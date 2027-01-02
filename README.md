# PGA 2K25 Course Designer

A custom Windows desktop application that analyses PGA TOUR 2K25 Course Designer `.course` files and produces print-style companion material. It only reads course files; it never edits or writes them.

> Status: **Greens books** (one-page PNG of all greens with slope colour, per-green studies, PDF; terrain calibrated against in-game spot elevations) **scorecard maps** (29 styles, from plain vintage and modern sheets to pencil plans and painted prints: see [Scorecard maps](docs/scorecard-maps.md)) **yardage books** (an 18-page portrait PDF workbook, optional PNG per hole) and **terrain maps** (one large contour sheet of a routed plot, plus a Letter-size sketch sheet per hole with its design notes) and **course cards** (compass rose, hole data card with hazards and green notes, course data card, green size card, wind card and shot variety card) are working.

## Documentation

- [Course file format spec](docs/course-format/pga2k25-course-format.md): how `.course` files are structured and how to read them.
- [Greens book](docs/greens-book.md): what it produces, how the terrain is reconstructed, current limits, and calibration.
- [Scorecard maps](docs/scorecard-maps.md): themes, layout, how features are traced, and known limits.
- [Yardage book](docs/yardage-book.md): page contents, hazard numbering, rocks, and PDF output.
- [Course book](docs/course-book.md): a plain-text course book and hole facts (climb, profile, widths, hazard chains, carries, green), with hole notes that read right from every tee.
- [Rocks](docs/rocks.md): rock shapes measured in game, how each rock's outline above the ground is worked out, and where products draw rocks.
- [Studio, tee to green](docs/history/index.html): an illustrated history of Course Designer Studio from the first experiments to 4.2, as one long golf hole with real product images (open the HTML file in a browser).
- [Hole illustrations](docs/hole-illustrations.md): one plate per hole, in watercolour and ink after the hole plates of Jim Ryan, illustrated by Tyler J. Rae, in pencil after Coore & Crenshaw's hole sketches, in ink and washes on a landscape page inspired by Fried Egg Golf, in ink over loose watercolour with drips and spatter, illustration style inspired by Charcoal Golf, as flow-hatched pen work on dune ground inspired by engraved hole maps, painted from above and to one side of the tee like a printed yardage guide, in ink and watercolour inspired by the hole illustrations of Stone Eagle Golf Club, inked on 10-yard squares with a contour plan of the green, inspired by Geoff Shackelford's Grounds for Golf, illustrated by Gil Hanse, or in black pen and stipple, inspired by the drawings in Bunkers, Pits & Other Hazards, by Forrest Richardson and Mark Fine.
- [Terrain map](docs/terrain-map.md): contour planning sheet of the plot with the routing as sticks and dots; terrain model notes and options.
- [3D view](docs/3d-view.md): the terrain map's ground as a 3D model in Studio, or as one web page from the command line; what it shows and what it can't.
- [Overhead playthrough](docs/overhead-playthrough.md): one hole or a run of holes played from straight above on a topographic map, in Studio or as one web page, with an MP4.
- [Plant list](docs/plant-list.md): which plants are trees and which are bushes, how tall, exceptions for one course, and buried trees.
- [View from the tee](docs/tee-view.md): what the game's tee camera sees of a sketched or built hole, with a pencil sketch of the view.
- [Compare saves](docs/compare-saves.md): the ground raised and lowered between two saves of a course, hole by hole.
- [Course Designer Studio](docs/studio.md): the desktop app, with a course library, a live terrain map, measurements, product viewers and builds.
- [Quick routing](docs/routing-test.md): sketch a routing in Studio with par 3, 4 and 5 arrows and add up par and approximate yards.
- [Course cards](docs/course-cards.md): compass rose, hole data card (hazards and green notes read from the course file), course data card, green size card, wind card and shot variety card; validation rules, settings, the 180° blind spot.
- [Course logo](docs/course-logo.md): a course's logo set (seal, mark and lockup, in colour, ink and light) and where each product prints it.
- [Publish readiness](docs/readiness.md): QA checks from the course file (length and width from a 300–350 yd design tee shot, corridors, elevation, green relief, speed, fringe, lighting, TGC Tours' minimums) with editable limits, and Hole QA with hole design notes for every hole.
- [Hole design simulator](docs/hole-simulator.md): one hole on demand. It shows a read-back to check against the game, asks you to confirm each assumption, and runs geometry-only tee shots across an aim sweep, valued in strokes gained. Its Strategy tab (5.3) grades the lines from tee to cup, plays each through the hole and names the shot types. A save watcher picks up new saves without leaving the section.
- [Strategy sheet](docs/strategy-sheet.md): what each hole asks, as one Letter-landscape page, a quieter Fried Egg sheet and a set of 3D pictures: the best plan and the next best, every tee shot compared, the best way in to each pin, and short notes on the ground.

## Solution layout

| Project | Purpose |
|---|---|
| `src/Pga2K25.CourseFormat` | Read-only `.course` decoder (`CourseFile`), typed read model (`CourseModel`: holes, pins, splines, surface brushes, height stamps), shared spline geometry |
| `src/Pga2K25.GreensBook` | Terrain replay, green analysis, calibration, SkiaSharp greens-book renderer |
| `src/Pga2K25.Maps` | Course feature layers, auto-rotating projection, themed scorecard-map renderer |
| `src/Pga2K25.HoleIllustrations` | Watercolour hole plates on the yardage book's hole analysis: raster washes and ink, vector type, PDF and PNG |
| `src/Pga2K25.YardageBook` | Per-hole analysis (hazard numbers, widths, spot heights, rock footprints) and the yardage page / PDF workbook renderer |
| `src/Pga2K25.TerrainMap` | Plot-scale terrain survey (contours, summits, per-hole elevations and green-site slope) and the terrain planning map renderer |
| `src/Pga2K25.View3D` | The 3D view: an engine-neutral scene from a terrain survey, the draped ground picture, and the one-file three.js page (see [docs/3d-view.md](docs/3d-view.md)) |
| `src/Pga2K25.Overhead` | The overhead playthrough: the simulator's plays, a map of the ground they cross, and the one-file page (see [docs/overhead-playthrough.md](docs/overhead-playthrough.md)) |
| `src/Pga2K25.TeeView` | The view from the tee: sight lines from the game's tee camera to flags, green, fairway and hazards, and the pencil drawing (see [docs/tee-view.md](docs/tee-view.md)) |
| `src/Pga2K25.CourseCard` | Course cards: data from the course file (bearings, scorecard yards), validation, rose / table / composite renderer (bundled Lora font) |
| `src/Pga2K25.CompareSaves` | Two saves of a course side by side: ground raised and lowered, what else changed, and the pictures (see [docs/compare-saves.md](docs/compare-saves.md)) |
| `src/Pga2K25.Readiness` | Publish-readiness checks from the course file against editable limits (see [docs/readiness.md](docs/readiness.md)) |
| `src/Pga2K25.Cli` | `pga2k25 info` / `greensbook` / `scorecard` / `yardage` / `terrain` / `view3d` / `cards` / `estimate` / `readiness` / `calibrate` command line |
| `src/Pga2K25.Studio` | **Course Designer Studio**, the desktop app (Avalonia; see [docs/studio.md](docs/studio.md)): a course library read from the game's Courses folder, app settings, and a per-course workspace. The workspace has a section menu (terrain map, measurements, course settings) and recent courses, a live terrain map, a hole inspector with in-game measurements against the model, a measurements page to add and remove readings, in-app viewers for every built product (page thumbnails, zoom and pan, open the PDF), and one-click product builds |
| `tests/Pga2K25.Tests` | xUnit: course decoding, metadata derivations, contouring, calibration regression, map projection, output builds |
| `tools/course_codec.py` | Python CLI to inspect / unpack `.course` files (read only) |
| `samples/courses/` | Sample `.course` files used as test fixtures (incl. Cassimbo, and the unbuilt routed plot Sagan-Khushun) |
| `samples/calibration/` | In-game green screenshots + spot-label captures used to calibrate the terrain model |

Requires the .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`).

```bash
dotnet test
```

The full suite takes a few minutes. While working, run the fast tier (`tools\test.ps1`, about 30 s) or one area (`tools\test.ps1 area HoleSim`); run everything before a commit or release. See [docs/testing.md](docs/testing.md).

```bash
dotnet run --project src/Pga2K25.Cli -- greensbook samples/courses/shinnecockhills.course -o out --studies
```

```bash
dotnet run --project src/Pga2K25.Cli -- scorecard samples/courses/cassimbo.course -o out
```

```bash
dotnet run --project src/Pga2K25.Cli -- yardage samples/courses/cassimbo.course -o out --png
```

```bash
dotnet run --project src/Pga2K25.Cli -- terrain samples/courses/sagan-khushun.course -o out
```

```bash
dotnet run --project src/Pga2K25.Cli -- cards samples/courses/sagan-khushun.course -o out --config samples/data/sagan-khushun-card.json
```

```bash
dotnet run --project src/Pga2K25.Studio
```

Studio reads every `.course` in `Documents\My Games\PGA TOUR 2K25\Courses`, plus any you add, and writes products to `Documents\PGA 2K25 Greens Books\<course>\`. Settings live in `%AppData%\CourseDesignerStudio\settings.json`. In-game route measurements go in `Measurements.csv` beside a course's products (same format as `samples/calibration/route-heights`). The workspace then shows game against model for each hole and an overall model check. Pass a `.course` path on the command line to open straight into that course.

Studio uses Avalonia 12 on .NET 10. The views load their XAML with `AvaloniaXamlLoader` and look up named controls themselves, so Avalonia's XAML source generator is switched off.

## Next steps

1. Add calibration captures from more courses and holes (`pga2k25 calibrate`).
2. Check yardage-book hazard numbers against in-game rangefinder readings on a second course.
3. Reproduce game-generated green outlines and levelling.

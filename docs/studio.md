# Course Designer Studio

The desktop app (`src/Pga2K25.Studio`, Avalonia 12 on .NET 8). It reads course files and never writes them.

```bash
dotnet run --project src/Pga2K25.Studio -c Release
```

Pass a `.course` path on the command line to open straight into that course.

## Library

- **What's listed:** every `.course` in the courses folder (default `Documents\My Games\PGA TOUR 2K25\Courses`), plus any added with **Add course…**.
- **Each card shows:**
  - the in-game thumbnail saved in the file
  - its status: *Routed*, *In progress* (greens or fairways drawn) or *Blank* (no holes)
  - holes, par and back-tee yards
  - when it was last saved
  - which products are already built
- **Finding a course:** filter by status, or search by name.
- **Archive (new in 3.4):** each card has an **Archive** button at the top right of its thumbnail (faint until you point at the card). It hides the course from the library and the counts, and from the Recent list in a course's menu; a green notice says so, with **Undo**. Nothing on disk changes: the course file stays in its folder (the game still lists it) and its products stay where they are. Once anything is archived, an **Archived · n** filter lists those courses greyed out, each with **Restore** and a note of when it was archived (and "saved since you archived it" if the designer has saved it again). The list is kept in `settings.json` (`Archived`) by the course's id, so a course renamed or moved in the designer stays archived; a Plot Starter copy or "Save as" has its own id and shows as usual. A file with no id is kept by its path.
- **Renamed in the designer:** a card whose course has been renamed since its products were built says "Renamed from …" and still counts its products; they take the new name when the course is opened (see **Renaming a course** below).
- **Settings:** the courses folder, the output folder (default `Documents\PGA 2K25 Greens Books`) and the **designer credit**. The credit is the user's own name, printed on the terrain map, hole sheets, greens book, yardage book, hole illustrations and scorecard maps. It is blank by default, and a blank credit prints nothing. **Allow online wind data** (off by default) lets a Place card fetch a real place's wind record; with it off Studio makes no network calls. Whatever the credit, every product also carries a small note: "Created using Alex Fleming's Course Designer Studio" (`CourseFormat.Attribution`). It goes in the terrain map's notes, the hole sheet, greens book, yardage book, hole illustration and scorecard footers, the course cards' bottom-right corner and above the estimate's footer rule. They're saved in `%AppData%\CourseDesignerStudio\settings.json`.

## Course workspace

The left-hand menu has the course's sections, its products with a built dot each, and recently opened courses (see **The section menu** below).

- **Terrain map:** drawn live by the same code as the printed terrain map. Once the terrain map product is built, **Open PDF** and **Open image** in the page header open it; before that, **Build terrain map** builds it.
  - Relief / Slope / Plain shading; Surfaces, Grid and Hilltops layers.
  - Zoom with the mouse wheel or the buttons, drag to pan, and turn it with right-drag, Shift + drag or the turn buttons. Fit (or **Whole map**) shows the whole map north up.
  - **Hole view** turns and zooms to the selected hole's sheet, tee at the bottom.
  - **Game view** turns the map the way the game first shows a plot: south at the top (+Z away, +X to the right), the north-up map turned round. **Whole map** then fits it that way round; the compass still points north. It is saved with the course's map choices, and printed maps stay north up.
  - **3D view** (new in 3.5.0) swaps the map for a 3D model of the same ground, with the surfaces, trees, water and holes on it. Pick a hole to stand on its tee; **Whole map** backs out. **Open in browser** opens the same page in your web browser. See [3D view](3d-view.md).
  - A plot whose pre-made hills setting is on gets an amber chip beside the title ("Pre-made hills 33 ft: not on this map"): that ground comes before any brush and the model can't see it.
  - **Hole sketches:** scanned hole sheets with pencil on them, laid on the ground, one hole or all at once, coloured per hole. See [Hole sketches and notes](hole-sketches.md).
  - **Notes:** pinned to the ground (Build, Planting, Concept, Note), saved in `Notes.json` beside the products.
  - **Not water…:** shown when the course has modelled ponds or creeks. Turn it on, then click a piece of water that is dry in game. It's marked with a ✕ pin, saved to `NotWater.json` beside the products, and the map re-surveys without it. Rebuild the products to update them. The marks are listed under Map options, each with Remove.
  - **Planting:** the trees, bushes, grass, flowers and walls placed in the designer, drawn into the map by the terrain renderer, with layer toggles and **Trees by type**. Its panel card counts each layer (≈ for scatter groups and planted areas) and lists the tree species. **On printed sheets** decides whether builds print it: on for the terrain map, off for hole sheets by default. Generated vegetation isn't shown. See [terrain-map.md](terrain-map.md#planting).
  - **Routing test:** drop par 3, 4 and 5 arrows of fixed placeholder length (185 / 420 / 545 yd), aim them, and bend par 4s and 5s into doglegs. Landing zones show drive and layup areas with their rise, and corridors flag holes that crowd each other. The Routing test panel adds up total par, approximate yards, walks and rise, and its table renumbers holes. Saved to `RoutingTest.json` beside the products; Studio only. See [routing-test.md](routing-test.md).
  - Hovering shows the ground height, slope and grid square.
  - Picking a hole centres on it. The hole panel then shows tee and green heights, the change between them, the green site's tilt and ±ft as it lies, and any in-game measurements for its legs against the model. **Water in play** lists the ponds and creeks the hole plays over and those within 30 m of its line (`TerrainMap.HoleWater`):
    - **Over the line:** the front and carry yards where the line of play enters and leaves the water, plus the yards from there to the green.
    - **Beside the line:** which side the water is on, how far off, and at what yardage.
    - Yards are measured on the line itself, so a carry can read a few yards shorter than the yardage book. The book takes the farthest bank within 15 m of the line, which matters where a creek crosses at an angle.
  - The model check above the map is the RMS difference over every measured leg.
  - **The right-hand panel** (`WorkspaceViewModel.Panel.cs`, `PanelStack`) shows one card open at a time; every other card is a single line with its summary (the hole's par, yards and heights; how many sketches; how many notes; the map options), and clicking a line opens that card in place. The open card starts as the hole. A tool you switch on is what you're working on: **Routing test**, **Planting** or a selected note jumps to the top, open and marked "working on", the newest on top. Switch it off (or close the note) and the card under it opens, back to the hole. Starting a scan import opens Hole sketches, and **+ Add note** opens Notes. Products are no longer listed here: the section menu shows what is built, and each product's page builds it.
  - **Surfaces** (new in 2.9.0, a card in the right-hand panel, `SurfacesSummary`): the theme and backdrop, the material of each Create Surfaces slot (bunker, green, fringe, fairway, the roughs and paths ① to ⑤) as material and source ("Fairway 43 · Renaissance Club"), the four Terrain Painting layers with how many strokes each has, and Surface Weathering: the texture each grass weathers to, the strokes painted and the edge blending. A slot you never changed has no name in the course file, so it reads "theme default" (runs of them fold into one line). Themes show by name where matched (Delta, Highlands, Tropical, Fjordlands), otherwise by number. Folded, the card reads like "Theme 2 · 16 of 19 chosen · weathered · 3 notes".
    - **Notes** (`SurfaceNotes.cs`): ✎ beside a line adds a note. By default it belongs to the material, so a note on Splat 1 · TPC Sawgrass shows on every course that uses it, saying which ("On 2 courses: Cassimbo, Berwick Coast"); those live in `%AppData%\CourseDesignerStudio\surface-notes.json`. A theme default's note goes with that theme's line (theme 2's Path ③ ④ ⑤). "<course> only" keeps a note to this course. Each group also takes one note on how its layers work together on this course ("These layers together on Cassimbo"). Course notes go in `SurfaceNotes.json` beside the products. A blank note is removed. Nothing is written to the course file.
  - **Map options** (a card in the right-hand panel):
    - **Area:** the routing plus a margin, the whole plot, or the buildable ground. A small margin (even 0) still keeps 20 m round every tee and green site.
    - **Contours:** the interval (blank for Auto) and how often an index line is drawn.
    - **Grid:** the grid square size.
    - **Water:** whether to show the sea, ponds and streams. **Water-plane outlines** dashes each plane's rectangle (where lowering the ground would flood). It is off by default and only redraws, without re-surveying. **Green-site circles on drawn greens** (on by default) can be turned off to drop the 15-yd circle and fall arrow wherever a green spline is drawn; greens not yet drawn keep theirs. It also only redraws.
    - **Printed resolution:** px per metre of the built PNG.
    - **Saving:** Apply saves the options with the course and redraws the map; it re-surveys when the area, contours or water change. Reset to defaults restores the standard options.
    - **Toolbar:** shading and layer choices are also saved per course.
- **Products:**
  - **Viewer:** each product's pages as thumbnails, with the selected page large (zoom, pan, fit). Open PDF, Open image, Show in folder and Rebuild are in the toolbar.
  - **Not built yet:** a product shows a Build button instead.
  - **Building:** use the product's page, or **Build all products**.
- **Measurements:** in-game measure-tool readings along the route, from the tee marker to the aim point and from the aim point to the green. The yards fill in from the course file. Heights can be typed as the tool shows them (`+13'6"`, `-0'7`, `13 ft 6 in`) or in decimal feet. Readings are saved to `Measurements.csv` in the course's output folder, in the same format as `samples/calibration/route-heights`.
  - **Read from the course file (new in 2.7.0).** The designer's measure tool saves every point it places, with the game's own ground height, in the course file (`distanceMarkers`, read into lines by `MeasureLines`). Draw a line from the tee marker to the aim-point marker and on to the green circle, save, and open the course again: each leg whose two ends sit within 5 yds of a hole's route markers becomes that leg's reading (`Measurements.FromCourse`), marked "course file" in the table and never written to the CSV. It replaces a typed reading for the same leg. Every other measure-line leg is listed as well, under its nearest hole (within 60 m of the line of play, else "—"), with the game's height change along it against the model's (`Measurements.OtherLegs`). A height change needs no datum, so any line laid anywhere checks the terrain. The model check covers both: "x ft RMS over N measured legs · y ft over M other measure-line legs".
- **Course settings:** the course's **Place**, **Holes** and **Logo**, the scorecard maps' **Bunker merge** (10 m by default; 6, 4 or 2 m keep the pots of a bunker complex apart), a course-card settings file for this course, and its **Files**. Each is a card, one open at a time (Place to start with); the others fold to a line saying what is set ("No place set", "Tees: Red, White · 3 holes named", "No logo", `WorkspaceViewModel.SettingsCards.cs`).
  - **Place** (`CoursePlace`) says where the course is, real or invented: up to three place lines, a one-line description, the sea side and the prevailing wind. It saves as you type to `Place.json` in the course's output folder, and every product reads it from there. The place lines print under the name on the Plan Sheet scorecard map (`--location` overrides them) and before the terrain map's subtitle. The description and sea side fill the course cards wherever the card settings file leaves them unset. The course data card's wind arrow follows the wind rose when there is one (as the Wind Card does), otherwise the card settings' wind, then "Prevailing wind from". "Detect from the plot" keeps the cards' surf-prop detection, shown under the box. **Locator** "The site" adds a site inset to the terrain map; "Generated region" adds an invented landscape round the course instead (shape, seed with **Reroll**, size, and a watermark box for the Plan Sheet), with a live preview on the card (see [Terrain map](terrain-map.md)). **Wind rose** adds a Wind Card to the course cards, a wind block to the terrain map and the rose to every scorecard map, with a live preview and hole summary on the card:
    - *Climate model (invented place)* (`CourseFormat.WindClimate`): trade winds, maritime westerlies, sea-breeze coast, monsoon, inland plains or mountain valley, with strength, steadiness and a seed with **Reroll**. Directions are a mix of von Mises lobes round the compass, speeds a Weibull curve per lobe; the main wind blows from "Prevailing wind from" (west if not set) and the sea-breeze lobe blows onshore from the sea side. The same settings always give the same rose.
    - *Real place (wind record)*: latitude and longitude, and a **Fetch wind data** button that shows only when Allow online wind data is on. Pressing it downloads ten whole years of hourly 10 m wind (ERA5 reanalysis from the free Open-Meteo archive, CC BY 4.0, about 2.5 MB; `Services.WindDataFetcher`), bins it into 16 directions × mph bands (`WindRose.FromOpenMeteo`) and saves the rose in `Place.json` with its source and date. Nothing is fetched otherwise. A saved record keeps working when the setting is turned off; until one is saved the climate model stands in. ERA5 cells are about 25 km across, so speeds read low on an exposed site; directions are reliable.
  - **Holes** (`CourseHoles`) holds what the course file can't say about its holes: tee set names (shortest first) and, per hole, a name and any hazards or green notes written by hand. It saves as you type to `Holes.json` in the course's output folder. Tee names head the yardage columns of the yardage book, scorecard maps and course cards (the course-card settings file's `teeNames` still wins there). Hole names add a Name row to the scorecard maps' strips (a Name column on the Plan Sheet, the hole data card and the Wind Card) and go in each yardage book page's header; with no names set, there is no Name column. Hazards and green notes typed here replace what the hole data card reads from the course file for that hole; blank boxes show the course file's text faintly. Tee names typed on the Publish readiness page carry over and stay in step. This replaces the hole-data workbook of earlier releases.
  - **Logo** (`CourseLogos`) holds the course's logo set: a seal, mark and lockup, each in colour, ink and light, as thumbnails on swatches of the paper they suit. Choosing a file copies it into the `Logos` folder in the course's output folder (listed in `Logos.json`); **Remove** deletes the copy. Every product prints the version that suits its background, falling back to the nearest one supplied (see [Course logo](course-logo.md)).
- **Publish readiness:** the QA checklist, with TGC Tours' published minimums, for getting a course ready to publish (see [Publish readiness](readiness.md)). The checks re-run when the section first opens and on **Re-read course file**. Every change saves at once to `Readiness.json` beside the products.
- **Hole design simulator:** one hole at a time: pick a hole, tee and pin, check the read-back against the game, confirm every assumption, then run tee shots valued in strokes gained, in calm or in the course's wind (see [Hole design simulator](hole-simulator.md)). While the section is open it watches the course file. When the designer saves again it lists what changed on that hole and reloads only when you click. Nothing is written to the course.
  - **Overview:** the publish gate and overall progress, the course-file findings and progress by stage. A Flag or High finding can be marked deliberate with its reason, and **Show hole** jumps to the hole on the terrain map. A Warning is provisional: it never holds the gate. The limits can be edited here; **Apply and re-check** runs the checks again.
  - **Hole QA:** one row per hole with up to 50 checks as small squares, clicked through Open, Done, Deliberate, N/A, in eight groups (a dot marks a TGC minimum; a check a hole isn't asked shows no square). Dashed green squares are the hole design notes, which close once written on the card. Beside the hole number, short chips show only the course-file figures outside a limit (fairway width at driver or 3-wood distance, or "No fairway built", short par 4s and par 5s, width swing, wider in the landing zone than the lay-up, elevation, relief, corridor, pins); dashed chips are provisional, blue ones marked deliberate. **TGC minimums** shows only the minimums; **Holes with open checks** hides finished holes. Click a hole number for its card:
    - every figure: card and straight-line yards, yards left after the design tee shot, the green against its approach, relief, tee to green, nearest other green
    - the landing zone: widths of the built fairway at 3-wood distance (260, 275, 290) and driver distance (300, 325, 350), each against its own range (green inside it, dashed when a warning, "not built" where the hole has no fairway spline by its line), 3-wood distance against driver distance, the fairway start with a box for your own figure, hazards by the line, and a **Shared fairway** mark (the override and the mark re-run the checks)
    - the hole design notes (par 4s and 5s): what a miss costs, what changes left, right or over each hazard, the par 5 second shot, and why the fairway is over 60 yds where it is
    - the pins (where, from the edge, slope at the cup), every check written out with **Mark the rest done** per group, and a note on the hole
  - **Checklists:** the pre-build gate, the course-level TGC minimums, the course review, the build checks and the publish gate. Each item has its status, source, note, and, when the file answers it, the evidence. An item the file answers counts as done until you set it yourself. You can add your own checks.
  - **Pins and playtest:** each pin's place on its green from the file, with its difficulty clicked through hard, medium, easy. Two playtest profiles track the winds played at high intensity, the tee sets and the pins.
  - **Publish gate:** the publish items, what still blocks the gate, designer, version and tee names, the sign-off, and the lighting recorded from the file. **Sign off this version** ties the sign-off to the course file's fingerprint, so a later change re-opens the gate.
  - **Import checklist backup…** reads the HTML checklist's Export backup and brings in the course of the same name, or asks which. It only fills what's still open or empty.
  - **Export record** writes `<course> - Readiness record <date>.html` (printable) and `.json` into the output folder: the final record of the course.

## Renaming a course (new in 2.9.0)

A course's products go in a folder named after the course, with file names that start with its name. Renaming a course in the designer used to leave all of that under the old name, so the course looked as if it had nothing built. Studio now follows the rename (`Services/CourseFolders.cs`, `WorkspaceViewModel.Rename.cs`):

- **How it knows.** The game keeps the course file and its id (`_id`, e.g. `offlineSavebyvwcvzpqavk`, read as `CourseModel.Id`) through a rename; a copy saved as a new file, by Plot Starter or "Save as", has its own. Studio writes `Course.json` into the product folder (the file's path and id, and the name the products were built under) when the course opens and after each build. A folder another course file has already stamped (two files with one name) is shared as before and not taken.
- **On open,** when the stamp's name differs from the course's, Studio renames the folder and every file or folder in it named "<old name> - …" (product files, the Hole Sheets and Sketches folders, readiness records). Notes, measurements, Place, Holes, Readiness and the logos move with the folder; files you put there yourself keep their names; nothing's contents change, and the course file is never touched. A course-card settings file kept in the folder moves with it.
- **The notice** above the page says what was renamed, with **Rebuild all products** (built pages print the old name until rebuilt, and their dots are amber after the save anyway), **Show folder** and **Undo rename**. Undo puts the old names back and releases the folder, so the renamed course starts a folder of its own.
- **When it can't** it changes nothing. If a folder of the new name already holds another course's products, the notice offers "<name> (2)". If a file is open in another app (or is still syncing), it lists them with **Try again**. Builds wait until the rename is done, so new files don't land under the old name. All files are checked before anything is renamed, and a failure part way puts back what was done.
- **Renamed before 2.9:** the folder isn't stamped, so Studio can't tell. **Find earlier products…** on the Files card lists product folders no course in the library claims (unstamped and not named after a course, released by Undo, or stamped by a file that has gone), and **Use for this course** renames one to the course's name the same way. It's refused when the course already has products of its own.
- A course file the game has moved (a new path) still finds its folder by its id, as long as nothing is left at the old path.

## What a Build makes

Products are written to `<output folder>\<course>\`:

Products are listed (and built by **Build all**) in this order: terrain map, hole sheets, course cards, greens book, yardage book, hole illustrations, construction estimate, scorecard map.

**Page layout.** Each page has its title alone at the top; the course's holes, par and yards sit under its name in the section menu. The model check and the sea-level datum show beside the title only on the terrain map and Measurements, where heights are read. Long explanations (Measurements, Course settings, Estimate inputs) are one line with a **How this works** link that opens the rest. On Measurements, a typed reading's ✕ shows when you point at its row. "Read only" is said once, in Settings: Studio never writes a course file.

**The section menu** (`WorkspaceViewModel.Menu.cs`), down the left of a course:

- **Library**, the course's thumbnail, name, status, holes, par and yards, then **Terrain map** on its own: the home page.
- **Design and check**: Hole design simulator, Measurements (with its count of readings) and Publish readiness. Once the readiness page has run its checks, an amber badge gives the number still to fix or mark deliberate.
- **Products**: every product but the terrain map, with "n of m built" on the heading (point at it for what the dots mean). Each has a dot: green when built, amber when it was built before the course file's last save (rebuild it to catch up), hollow when not built. Hover for the page count.
- **Course setup** (Course settings: Place, Holes, Logo, bunker merge; and Estimate inputs) and **Recent** courses start folded.
- Click a group's heading to fold or open it. **Fold the menu** at the foot shrinks the menu to a 60 px icon rail, so the terrain map gets the width: each page is an icon (hover for its name), and Products, Course setup and Recent open as pop-out lists. Which groups are folded, and the rail, are saved in `settings.json` (`ClosedMenuGroups`, `MenuCollapsed`).
- Icons are Windows' own icon font: Segoe Fluent Icons on Windows 11, Segoe MDL2 Assets on Windows 10.

| Product | Studio builds |
|---|---|
| Terrain map | The PNG and a PDF (vector contours and text, 250 dpi page) from the course's saved map options. Defaults: the routing plus a 150 m margin, relief shading, Auto contours, 4 px/m |
| Hole sheets | Every hole: PNGs and one PDF. They use the map options for area, shading, layers and water; each sheet picks its own finer contour interval. The map is a strip 75 yd past the route's widest point each side, with a green detail (a 50-yd square round the green, 1 ft contours) and the hole design notes from Readiness beside it |
| Course cards | From the course-card settings file, Place and Holes cards, including the Shot Variety Card (new in 3.3). A course with validation errors (an in-progress course such as Murray Estate, or one with fewer than 18 holes) still gets its cards, each marked DRAFT with the first error; the errors are in Card Validation.txt |
| Greens book | The sheet, a study PNG per green, and the PDF. With **3D green** ticked on its page (saved per course in `CourseExtras.Green3D`, with the **Magnification** slider's stop and the **Colour**): side-by-side study pages, the 3D sheet and the interactive viewer, which **Open 3D viewer** opens. See [Greens book](greens-book.md#3d-green) |
| Yardage book | The PDF and a PNG per hole; tee and hole names from the Holes card; fairway widths at 250 yds and across the design tee shot from Publish readiness; with **3D green card** ticked on its page (the **Add:** row, saved per course in `CourseExtras.YardageGreen3D`), a 3D green card on each page. See [Yardage book](yardage-book.md#3d-green-card-45) |
| Hole illustrations | The PDF and a PNG per hole (2550 × 3300 px; Fried Egg 4500 × 3000 landscape; Charcoal 5400 × 7200 portrait; Engraved 3300 × 4200 portrait) for each style ticked under **Styles to build** on its page (Watercolour, Coore & Crenshaw, Fried Egg, Charcoal, Engraved; none to start with, saved per course in `CourseExtras.IllustrationLooks`); tee and hole names from the Holes card, the designer credit from Settings. See [Hole illustrations](hole-illustrations.md) |
| Scorecard map | Vintage, Modern, Illustrated, RGD Style 1 (the Plan Sheet until 3.6.0), Modern Illustrated, Routing Plan, Course Portrait, Travis Sketch, MacKenzie Sketch, Hanse Design, RGD Style 2, Cutten Map, Thompson, Night, Gallery Print and Course Record, each as PNG and PDF; only the styles ticked under **Styles to build** on its page (none to start with, saved per course in `CourseExtras.ScorecardThemes`; with none ticked a build skips it and says so in the log); tee and hole names from the Holes card, the wind rose from the Place card; bunkers merged at the course's Bunker merge |

Everything else is on the command line (`src/Pga2K25.Cli`): hole subsets, scorecard orientation and waste, and so on. See each product's page in `docs/`.

## Packaging a release

```
powershell -ExecutionPolicy Bypass -File tools\package-release.ps1
```

This writes `CourseDesignerStudio-<version>-win-x64.zip` to `releases\` beside the repo (or `-OutDir <folder>`). The version is the `<Version>` in the Studio project. The zip contains:

- **`CourseDesignerStudio.exe`:** self-contained and single-file, so testers don't need to install .NET. 64-bit Windows 10 or 11.
- **`fonts\lora`:** the course cards load the fonts from beside the exe. The single-file bundler drops them, so the script copies them in.
- **`README.txt`:** for testers, from `docs/release-readme.txt`.

The exe isn't signed, so Windows SmartScreen asks testers to confirm the first run (More info → Run anyway).

## Notes for development

- **XAML loading:** Avalonia 12's XAML source generator needs a newer C# compiler than the .NET 8 SDK has. The views load their XAML with `AvaloniaXamlLoader` and look up named controls with `FindControl`, not `InitializeComponent`.
- **Web view:** the 3D view is shown in Avalonia's `NativeWebView` (WebView2). It needs `app.manifest`; see [3D view](3d-view.md).
- **SkiaSharp:** Avalonia 12.1.3 runs on the libraries' SkiaSharp 4.152.
- **Earlier app:** the WPF app (`src/Pga2K25.App`) was retired on 2026-10-03. Its last version is tagged `wpf-app-final`.

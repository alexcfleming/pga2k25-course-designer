# Hole sketches and notes

Sketch on the printed [hole sheets](terrain-map.md#hole-sheets), scan them, and the Studio lays the drawing on the live terrain map where it was drawn. Black pen on a colour scan reads best: its shapes come through as fairways, greens, bunkers, trees and tees, filled by type. Pencil comes through as lines. Notes can be pinned anywhere on the ground. Neither changes the course file.

## Importing scans

**Import…** in the map's *Hole sketches* panel (Tools menu) takes PDFs (a phone-scanner PDF with a page per sheet, such as TurboScan's) or JPG/PNG photos. From the command line:

```bash
dotnet run --project src/Pga2K25.Cli -- sketches <file.course> "Murray Full sketches.pdf" [-o <output dir>] [--sheets <Hole Sheets folder>]
```

For each page:

1. **Frame.** The printed map frame is found and straightened.
   - The left and right sides are line-fitted (RANSAC) to the darkest pixel across a band around where they should be.
   - The top and bottom are looked for only near where the sides end. The header's rule runs just above the frame and would otherwise pull the top line.
   - A perspective warp takes the four corners to a rectangle at 3 px per point.
   - One side that reads poorly (a curled edge, a shadow) is allowed when the other three are clear (7.9).
   - Pages with no frame (a plot map, a cover) are skipped.
2. **Hole, by its code (since 7.2).** Every sheet prints a 20 × 20 cell code beside the north arrow (`SheetCode`). It holds the hole's number, a hash of the course's name, where the back tee and the green are, the sheet's turn and window, the green detail's size and the height of 0 ft. A page with one is not matched by its looks at all.
   - **Which hole.** The hole of that number, when its tee and green are within 40 m of where the code has them. Otherwise the hole that is there now (the course has been renumbered since). Otherwise the hole of that number, when the course's name matches (it has been rerouted since). A code from another course is set aside and the page is matched by its looks.
   - **Where on the ground.** The sheet is drawn again with the view, green detail and 0 ft it was printed with, not today's. A drawing on a hole that has moved since stays on the ground it was drawn on.
   - **Reading it.** The frame's corners say where the code should be, within 5 pt either way, for both ways up. 21 of its 50 bytes are for correcting errors: up to 10 bytes can be misread, about four rows of cells struck through with a pen. Beyond that a checksum fails and the page is matched by its looks.
   - Whether the ground has been reshaped since printing is told by whether the page matches the sheet better with its contours than without them.
3. **Hole, by its looks.** For sheets printed before 7.2, or whose code can't be read. The page is compared (normalised cross-correlation of small thumbnails) with every hole's sheet, either way up.
   - On a strip sheet only the map strip is compared. The notes column holds handwriting, and its headings change with the hole's par.
   - **Pages in order (7.9, `PageOrder`).** When most of a file's pages run in hole order, a page that fits its own place nearly as well as any other goes there.
   - Page order doesn't matter otherwise, and a page that matches nothing is skipped: below 0.3, or below 0.2 when it is at least 0.1 ahead of every other hole (a pale scan of the right sheet).
   - Each hole takes its best page. A page that loses its hole to a better page takes its next hole only when that one matched nearly as well (within 0.05).
   - On Murray Estate, Berwick Coast and Sagan-Khushun, every sheet matched at 0.69–0.91, with the next-best hole at 0.22 or less.
   - **Printed heights.** Unless a course's heights are from the sea, a sheet measures them from the plot's lowest point. Reworking the ground there, or a terrain model change, moves that point and so every printed contour. For each scan file, the best-matched page searches for how far its print's heights are off, within one index-contour period around today's (`HoleSketches.FitDatum`):
     - quarter-interval steps, compared by thumbnail;
     - then sixteenths around the best, scored by how much of the print would be left as pencil.
   - The search reuses the hole's ground and re-traces only the contours. When the print is off, every hole is rendered that way too and the pages are matched again. The log gives the shift, for example "read 0.8 ft lower than today's".
   - Contours repeat every index period, so a print off by a whole period (10 ft at 2 ft contours) lines up anyway. Only its labels differ.
   - Wakinyan Dunes' sheets, printed before its low point moved 0.8 ft, matched at 0.30–0.48 (half the colour scans were skipped) and came in as a cloud of contours. Fitted, they match at 0.66–0.85 with no contours left.
   - **Ground reshaped since printing.** A sheet printed before the ground was reshaped has contours no render explains, and matches poorly (0.31–0.50 on Nodens Estate, whose sheets were printed 600 height stamps earlier). A page whose best match is under 0.55, and less than 0.15 ahead of the next hole, is matched again on what a sheet shows whatever its ground: its dark, neutral ink (the route, its ticks and numbers, the grid's labels), as a coarser thumbnail.
     - On that match a page must beat its next hole by 0.04, since two straight holes of a length look alike.
     - A page still without a hole takes the one its place in the scan gives, when the file's other pages run in hole order and that hole matched within 0.12 of its best. The log says to check its fit.
     - A page that fits no free hole is skipped. Its hole's routing has probably changed since printing, so the sheet's frame is no longer where today's would be.
     - Nodens Estate: 16 of 17 hole pages matched at 0.36–0.67; hole 1, re-routed since, was skipped.
   - **Old out-of-bounds lines (8.1).** Sheets printed before 8.1 show the course file's out-of-bounds areas. A hole that has any is drawn both ways, and the page is read against the one it has: with the line when the scan is dark along more than 0.6 of it.
4. **Pen.** When at least half of what is drawn is as dark as pen, the sheet is read by its ink (`PenSheet`), and steps 5 to 7 below are for pencil only.
   - **Contours have no say in it (8.1).** Ink on a printed contour, or warmer than the paper by 18 (red over blue), is contour unless it is as dark as pen, wherever today's ground has its contours. Before, a sheet with little drawn on it could hold more contour than pen and be read as pencil. Halvoy's six par 3s went from 0.44–0.70 pen to 0.94 or more, on ground reshaped by 6 % as well.
   - **Finer.** The page is straightened again from the scan at 4 px per point, and moved onto the sheet's print tile by tile where the paper wasn't flat.
   - **Ink.** Dark, neutral ink that the sheet doesn't have. Where a line crosses printed ink, the break is joined when both ends point at each other, and over a longer way only where the scan is dark all along it.
   - **Marks.** Letters, dots and crosses are kept as they are, not smoothed into outlines.
   - **Green detail.** What is drawn on the green detail goes on the ground at its true size, in place of what the strip shows there.
   - **Shapes.** Every closed shape is given a type. A cross inside is a bunker; a scalloped edge is trees; a plain box by the tee is a tee; the shape over the green site is the green; long narrow shapes are bunkers. The rules since 7.2:
     - An X that touches the outline, or runs past it, would hide the shape or cut it in pieces. Shapes are looked for with loose marks and spurs taken off the outline as well, and four small patches that meet where two strokes cross are put back together as one crossed shape.
     - Loose ends are led on to the ends they face, over 3 to 11 pt. A shape closed that way is taken only when three quarters of its outline was drawn.
     - A scalloped edge is counted by its bites (four or more), so a rough bunker outline isn't trees. A shape nothing can be told about, beside a tree its own size, is another tree.
     - Small trees (7.7): a tree's curves are read from the outside of its pen line, where they show, so a small scalloped shape with a squiggle in it is a tree and not a crossed bunker. It is filled out to that line.
     - A crossed shape cut by the edge of the strip is closed by the edge (7.7). Bunkers drawn inside a mound are bunkers, and the mound is left alone.
     - A green drawn with a pen that skipped is looked for in the fainter ink too, when nothing darker closes round the pin (7.7).
     - These are readings of a drawing and some will be wrong: click one on the map to set it.
   - **Fairways** are found across the whole course (`SketchFairways`), because an edge often stops at a green or a bunker, and two holes that share a fairway each show only one side of it. Every sheet's lines are put on the ground together. Line ends are carried on to the next line they point at, and an area counts as a fairway when a ball too big for the gaps left stays inside it, a good length of a hole's line of play runs through it, and it keeps within 55 yds of that line. An area that several holes play through is one fairway, listed with all of them. An end left open is closed straight across only when nothing else gives the hole a fairway.
     - **Sheet by sheet first (7.9, `SheetFairways`).** Every piece the pen closes along the hole's line of play is a fairway, so a fairway in two or three pieces, or split by a creek, comes through whole. Gaps in the outline are bridged, and a shape is taken only when enough of its edge was drawn. The search across sheets then fills in what one sheet alone can't.
     - **Round the greens (7.9).** An approach joined to the green, and the ground between a green and a line drawn round it, are fairway and not green.
     - **Out of bounds (7.9, `OutOfBounds`).** The letters OB are looked for beside a long line. That line, and what carries it on or repeats it on another sheet, is a boundary: drawn red, and never the edge of a fairway.
5. **Pencil.** Pencil is grey and darker than anything printed within 3 px on the matching sheet. Printed lines, labels and the route drop out even where the frame fit is a pixel or two off.
   - **Paper that isn't flat.** A phone scan of a curled sheet is still several pixels off in places after straightening. So the sheet is first moved onto the scan tile by tile (`SheetScan.AlignTo`, 40 pt tiles, up to 8 px each). A tile with too little print to tell, or one out of step with its neighbours, takes their median. Pencil within 8 px of the frame is dropped.
   - Coloured ink and the faded blue of the sea are rejected, and specks under 25 px are dropped.
   - Pencil that crosses the printed route or text is lost there in the pencil image; the traced lines bridge it.
   - **Print told by its ink.** When more than a fifth of what is left as pencil is contour brown (or the page was matched on its route and grid), today's contours aren't the printed ones. The page is then compared with the sheet without its brown ink, lined up on black ink alone, so today's contours don't cut the pencil. Printed ink is taken out by what it is made of (`SketchTracer.KeepHandInk`), before the lines are traced:
     - **Brown** (index contours and, on a scan that kept its colour, every contour): warmer, red over blue, than 15 and than the paper by 4. Ink as dark as black pen is never brown, even drawn along a contour.
     - **Green:** the green site's ring.
     - **Hairlines:** a phone scanner that whitens the paper leaves 1 ft contours pale and nearly grey. Ink darkness, measured over the ground around it, then has two peaks; the lighter one goes when the split is clean and that ink is in at least half of the strip's 40 pt tiles (hairlines cover the sheet; a light pencil drawing doesn't).
     - Lines that run along today's route (what is left of the printed one) are dropped, and the pencil image keeps only what is within 2 pt of a traced line.
     - A greyscale scan has no colour to go by, so only the hairline split applies.
     - Nodens Estate hole 12: 2,070 lines and 3,525 construction marks before, 58 lines after. The same holds for older scans whose course has moved on (Murray Estate hole 3: 4,323 and 5,657 before, 84 and 1 after).
6. **Lines.** The pencil is traced into lines:
   - **Growing.** Strokes are grown from confident pixels into fainter ones, so a stroke that fades stays whole.
   - **Tracing.** Strokes are thinned to centre lines and joined through junctions into long strokes, following the straightest way on.
   - **Bridging.** Breaks of up to 6 pt are bridged when both ends point at each other (where a line crossed the printed route or text).
   - **Stubs.** Strokes under 8 px are dropped (what is left of a printed line where it crossed the pencil).
   - **Smoothing.** The strokes are smoothed.
7. **Edges or construction.** Each stroke is judged whole.
   - **Edges:** tee, fairway, hazard and green outlines.
   - **Construction (hidden by default):**
     - a ruler-straight stroke (shot lines from the tee through lettered aim points to the green)
     - on a sheet drawn in two weights, a light stroke that is straight or short (aim dots, letters, hatch ticks), unless it belongs to a cluster of curving line such as a lightly drawn scalloped bunker
   - **Two weights:** the strokes' darkness splits cleanly, with the light group the smaller. Blackwolf Lenz Upper's sheets are pen outlines over pencil shot lines.
   - **One weight:** the sheet only loses its straight strokes.
8. **Reference sheet.** Each page is compared with a fresh render of the hole's sheet and, when present, with the **Hole sheets** build's PNG (`<course> - Hole Sheets/Hole_NN.png`, usually what was printed). Whichever matches better is used.
   - **Every layout:** every hole is rendered as today's strip sheet (with the green detail, since 3.2), as the strip sheet printed before 3.2 (no green detail) and as the full-width sheet printed before 2.5. The page is tied to the ground through whichever it matches, and the log says when it was a pre-2.5 sheet. Only pencil on the strip goes on the ground, so pencil on the green detail or the notes stays on the paper.
   - **Notes column:** on a strip sheet, only pencil on the map strip is kept. Writing in the notes column stays on the paper and isn't laid on the ground.
   - Where the ground has changed since printing, only the built PNG still explains the printed contours. A change that only moved the plot's lowest point is handled by the height fit in step 3.
   - If the sheets were rebuilt after printing *and* the ground the sheet shows was reshaped, nothing explains the old contours; they are told from the pencil by their ink (step 5). On a greyscale scan, some will come through as pencil.

Written to `<output folder>/<course> - Sketches/`:

- `Hole_NN lines.json`: the traced lines in world X/Z, each marked edge or construction, and the closed shapes with their types.
- `Hole_NN pencil.png`: the pencil on a transparent background, at 2 px per point.
- `Hole_NN scan.jpg`: the straightened scan.
- `sketches.json`: per hole, the source file and page, the match, and the **world X/Z of the frame's four corners**; and the course's fairways, each with the holes that share it.

Because the sketch is tied to the ground, it stays put if the map's area or the routing changes later. Re-importing a hole replaces it, and a type set by hand stays on the same shape drawn again; **Remove** in *Imported sheets* deletes it.

## On the map

- **Sketches** (on the Hole sketches card): *Off*, *This hole* (the selected one) or *All holes*.
  - *All holes* overlays every sheet to show overlaps and conflicts.
- **Colour:**
  - *By type* fills each shape by what it is, with a key, under plain lines. Sheets with no shapes (pencil, or imported by an earlier version) keep their hole's colour.
  - *By hole* gives each hole's lines their own colour (the swatches in *Imported sheets*); the selected hole is drawn on top.
  - *Plain* is lines alone.
- **Correcting a shape:** with *By type* on, click a shape and pick what it is under *This is*. *Something else* takes its fill away. A shape left unfilled because its outline has gaps can be clicked too (7.7): the loose ends of its lines are joined, up to 14 m apart, and it takes the kind you pick (`OpenShapes`). At least half of the outline must be drawn. It stays when the sheet is imported again. A shared fairway is one shape.
  - Any size can be clicked since 7.9, whole fairways included. A shape left open shows a dashed edge and its size first, exactly as it would fill. Pick a kind, or press **Fill it**; **Draw it instead** starts an outline by hand.
- **Out of bounds (7.9):** click a long line and set *This is* to *Out of bounds*, or back to *Drawn line*. The fairways are found again, and the choice stays when the sheet is imported again.
- **Drawing a shape (7.9):** **Draw a shape**, then click round its edge on the map. Points snap to pen lines near them. **Undo point** takes the last one back, and **Finish shape** fills it. It is kept with the hole it is on, and stays when the sheets are imported again.
- **Checking the guesses (7.9.1):** see [Check the sketches](#check-the-sketches-791).
- **Opacity** sets how strongly the sketches show.
- **Traced lines:** drawn as lines at a steady width at any zoom, in each hole's colour.
  - **Shot lines and aim points** adds the construction lines, thin and dashed.
  - **Raw pencil instead of traced lines** shows the pencil image as scanned.
  - Sketches imported before tracing existed show their pencil image until re-imported.
- **Whole scan for the selected hole:** shows the straightened scan itself instead of its pencil, for checking the fit.
- **Hole:** turns and zooms the map to the selected hole's sheet frame, tee at the bottom and green at the top, as on paper.
  - Picking another hole while in hole view moves to that hole's sheet.
  - **Fit** backs out, north up.
- **Moving the map:**
  - mouse wheel zooms about the pointer, and drag pans
  - right-drag or Shift + drag turns the map
  - the ⟲ ⟳ buttons turn it 15°
  - the north arrow shows north; click it to turn north up

## A picture to share

**Make a picture to share**, on the Hole sketches card, draws the whole course with every hole's sketch on the terrain as one JPG, for sending to someone while the course is still being designed (`SharePicture`).

- It follows the live map: the shading, the *Surfaces* and planting layers, the sketch colours (*By type*, *By hole* or *Plain*), the opacity, shot lines and raw pencil. Every sketch is on it, even with the map set to *This hole* or *Off*.
- The grid, hilltops, notes and small routing labels are left off. Each hole has a badge by its back tee with its number, par and yards, placed where it covers the least of the drawing.
- It shows the routing and everything drawn, with 60 m round it, and carries the course's name, *Work in progress*, the date, a key and a scale.
- About 4,000 px on the map's longer side and never over 6 MB, so it can be emailed.
- Saved as `<output folder>/<course> - Share Picture.jpg`. Making another replaces it.
- **Copy** puts it on the clipboard both as a file and as an image. **Open** and **Show in folder** do as they say.

## Check the sketches (7.9.1)

After an import, **Check sketches** above the map goes through the shapes the import guessed at (`SketchReview`). A shape is a guess when the drawing didn't say outright what it is: no cross, scallops or letters in it, a gap that was closed, or signs that disagree. The import keeps its reasons with each shape (`SketchWhy`), and the question gives them.

- One question at a time, the largest shape first, with that part of the scan beside it and the shape outlined on the map.
- Pick what it is, or **Keep as** what was read. **Ask me later** puts it at the end.
- A hole's doubtful trees are one question; **Ask about them one by one** splits it.
- Then what wasn't found: a green, or 50 yds or more of fairway. **Draw** starts an outline there; **Leave it as it is** stops the question.
- Answers are kept when the same sheets are imported again. Sheets imported before 7.9.1 have no reasons kept, so import them again to have them checked.

## Sketch against built (7.9.1)

In the **Hole** view, a hole with a sketch has **Sketch / Built / Both** above the map. *Sketch* is the drawing as before, *Built* fills the course's own fairways, greens and sand, and *Both* lays the pen lines over them and lists what came out different (`SketchComparison`):

- **Bunkers** within 60 yds of the line, from 25 sq yds: not built, not on the sketch, or moved 6 yds or more.
- **Fairway:** 5 yds or more wider or narrower for 10 yds or more, or missing for 30.
- **Green:** 10% or more larger or smaller, or moved 6 yds or more.

Numbers on the map match the list; pick a line to zoom to it. **Pin these as build notes** puts them on the ground as Build notes. **Keep as built** takes the picked one off the list, and **Put back** brings them back. The course file is never changed.

## Notes

- **Adding:** **+ Add note**, then click the map. The note goes to the selected hole if its route is within 120 m, otherwise to the nearest hole within 120 m, otherwise to the course. Change it with *Belongs to*.
- **Kinds:** Build, Planting, Concept or Note, each with its own pin colour.
- **Editing:** text is saved as you type. Drag a pin to move it, and click a pin or a list entry to select it.
- **Storage:** saved in `<output folder>/Notes.json` (world X/Z, kind, text, hole, times), beside `Measurements.csv`.

## Code

- `SheetScan` (`src/Pga2K25.TerrainMap`): frame finding, straightening, normalising, pencil and matching.
- `SketchReview`: what to ask about after an import. `Pga2K25.TeeView/SketchComparison`: the drawing against the built hole.
- `SharePicture`: the one picture of every sketch on the terrain. `SketchColours`: the sketches' colours, shared with the live map.
- `SheetCode`: the code on a sheet, with its error correction, and finding it on a scan.
- `PenSheet`: a pen sheet's ink, lines, marks and shapes.
- `SketchFairways`: fairways across all the sheets, shared ones included. `SheetFairways`: each sheet's own pieces, and the shape round a click.
- `OutOfBounds`: boundary lines and their letters. `PageOrder`: pages to holes. `DrawnShape`: shapes drawn by hand.
- `SketchTracer`: pencil to lines, and edges vs construction.
- `ScanPages`: page images from PDFs (PdfPig) or image files.
- `HoleSketches`: the import and `sketches.json`.
- `HoleSheet.LayoutFor`: a sheet's window, rotation and frame corners without surveying terrain.
- Studio: `Views/MapSurface` (the map canvas: view transform, sketch layers, pins, animation), `ViewModels/WorkspaceViewModel.Sketches`, `ViewModels/WorkspaceViewModel.SketchShapes` (fills and corrections), `ViewModels/WorkspaceViewModel.SketchDrawing` (boundary lines and drawing by hand), `ViewModels/WorkspaceViewModel.SketchChecks` (the two checks), `Services/CourseNotes`.
- Tests: `SketchReviewTests`, `SketchComparisonTests` and `StudioFiveFeaturesTests` for 7.9.1; `tests/Pga2K25.Tests/SketchFairwayTests.cs` for the 7.9 work, and `tests/Pga2K25.Tests/SketchTests.cs`, including an end-to-end import of a rendered, turned and pencilled sheet, one printed 0.8 ft off today's heights on bowed paper (Murray Estate), and one printed before a quarter of the height stamps were removed (the brown-ink test; the hairline split is only exercised by real scans); a pen sheet with a fairway, a crossed bunker and a green detail; fairways that two holes share; crossed, scalloped and gapped shapes; the code read with cells misread and off a scan either way up; and coded sheets printed before a renumbering and a rerouting.

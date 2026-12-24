# Routing Lab

Routing Lab treats a built course's holes as a **pool**. You define, compare and export other **routings**: the same corridors played in a different order, with holes spare or rested. A club might play holes 1–18 with a spare 19th, for example, while its tournament routing re-sequences the course and rests a par 3.

Studio stays read only. Routings are saved by Studio in its own folder, and the `.course` file is never written. Renumbering a course in the game is a job for a separate tool.

## Where it lives

| Piece | What |
|---|---|
| `src/Pga2K25.Routing` | `HolePool`, `CourseRouting` and `RoutingStore` (saving), `RoutingMetrics` and `ClubhouseLocator`, `SequenceSuggester`, `RoutingMap`, `RoutingCardExport` |
| Studio, **Routing Lab** (Design group) | `RoutingLabViewModel`, `Views/RoutingLabView.axaml` |
| CLI `routing` | the same library for listing, reports, the routing card and suggestions |

## The pool

- **Holes:** one pool entry per hole in the course file, numbered as the file numbers it (the "club number").
- **Each entry:** par, tees, route, green and pins.
- **Lengths:** the length for each tee set comes from the course file, hole by hole in whole yards. The course-order routing's yardages match the game's own scorecard exactly.
- **Holes played:** a routing plays 18 holes, or every hole on a smaller course. A course with more than 18 holes has spares. 9-hole loops on an 18-hole course aren't offered in this version.
- **Course order:** the course-order routing plays holes 1–18 in file order, and anything beyond 18 is spare. It is always there and can't be changed. Moving a hole in it starts a new routing from it.

## Saved routings

- **Where:** one JSON file per course, `<course>.routings.json`, in `%AppData%\CourseDesignerStudio\routings\`. That is not the per-course products folder.
- **What's in it:** each routing's name, tag, order (club numbers slot by slot), out-of-play holes (`spare` or `rested`, display labels only) and notes. The file also keeps the course file's hash.
- **Course file changed:** if the course file has changed since the routings were saved, a banner says so. Every figure is always worked out from the file as it is now. A routing that names a hole no longer in the course is marked invalid; it isn't guessed at.
- **Rules:** a routing can only be saved with the right number of distinct holes, all in the pool. Its out-of-play list is always the pool minus its order.

## Checks

Distances are straight lines in yards, shown with ≈.

- **Scorecard:** par by slot, out, in and total, and yards for every tee set. The tee picker chooses the one shown; it starts on the longest set.
- **Par mix:** par 3s and par 5s per nine.
- **Walks:**
  - Each walk runs from a green to the next slot's **back tee**, never tee to tee.
  - The checks show the turn walk (after slot 9), the longest walk and where it is, and all walks summed.
  - Any walk over **150 yds** is flagged. That's a starting value to tune.
- **Same-par runs:**
  - A run is three or more consecutive slots of the same par. Runs never cross the turn.
  - Each run lists its slots, par, count and yardage spread at the shown tee.
  - The lab only flags runs for review. Whether the holes play differently is a design call.
- **Tee-shot types (5.3):**
  - Each hole carries the hole simulator's tee-shot tag for the Power golfer from its back tee: a letter per pin, as on the [Shot variety card](course-cards.md#shot-variety-card) (H heroic, D detour, P penal, L lay-up, O open, a dot for no type). A hole with no calm grade on the course file as it is now shows "—", not analysed.
  - The tags come from `Hole Sim/strategy types.json`, written when a hole's calm [strategy sheet](strategy-sheet.md) is built or the Strategy tab sends its findings to Record. The lab reads it fresh on every change, so a sheet built while it's open shows on the next move.
  - **Same tee-shot runs:** three or more slots in a row whose holes share a type on every pin. Each type is followed on its own (Heroic + Detour, Detour, Detour is a detour run), runs never cross the turn, and a hole that isn't analysed or whose pins share no type breaks every run. With under half the holes analysed the check only says how many are.
  - The routing card PDF has a **Type** column in its hole table and the same check row; CLI `routing --report` prints it when `-o` points at the products folder.
- **Clubhouse:**
  - Any placed asset whose path contains "Clubhouse": the `Buildings/Clubhouses` models and the modular packs' clubhouses. If there are several, the one nearest the course-order 1st tee is used.
  - Without one, the routing's own 1st tee stands in, labelled "1st tee (no clubhouse in file)".
  - The checks give the 9th green, 10th tee and 18th green distances to it.
- **Exposure:** sun, wind, crossing lines and walks, and corridor buffers (5.0, below).

## Exposure checks

Added in 5.0. Every figure comes from the course file and the Place card; nothing is written.

- **Tee shot bearing:** from the back tee to the first point of the line of play at least 30 m out (else the green).
- **Sun:**
  - Sunrise swings over a year between the solstice bearings: 58°–122° at 40° N, narrower towards the equator, wider towards the poles. Sunset is its mirror in the west.
  - A tee shot within 15° of that arc heads into the low sun.
  - Morning slots are 1–3 and evening slots the last three. With **Two-tee start** ticked (Selected routing card), 10–12 count as morning and 7–9 as evening too.
  - The latitude is the Place card's. Without one, 40° N is assumed and the note under the checks says so.
  - **Into the course file's sun:** when the file's own lighting puts the sun under 25° high, any slot within 15° of it is listed.
- **Wind:** with a wind rose on the Place card, each slot is into the wind, downwind, crosswind or mixed (back tee to green, as on the yardage book's wind page). The checks give into and downwind counts out and in, and runs of three or more slots the same way within a nine. Without a rose they say "No wind rose on the Place card".
- **Lines of play crossing:** two playing holes whose lines cross.
- **Walks across a line of play:** a walk (green to the next back tee) that crosses another playing hole's line.
- **Corridors:** the closest the lines of two playing holes come, checked every 10 yds. Under **70 yds** they overlap (red); **70–100 yds** is tight (amber). These match quick routing's 70-yd corridors and 30-yd clearance. For back-to-back holes the first's last 60 yds and the next's first 60 yds are left out, since the green and the next tee are meant to sit close. Pairs that cross aren't listed again here.
- **In Studio:**
  - **Layers** above the map: Sun, Wind, Crossings and Buffers. Sun, Crossings and Buffers start on.
  - Sun glyphs sit beside tees that play into a low sun; corridors take the wind colours; crossings are red (lines) or amber (walks) crosses; buffers are drawn between the closest points with their yards.
  - Under the checks, **Issues** lists each finding. Clicking one picks it out on the map.
- **Suggester:** an opening tee shot into the morning sun, or a closing one into the evening sun, costs 250; so does a walk that crosses a placed hole's line. It uses the Place card's latitude.
- **Routing card and CLI:** the map shows sun, crossings and buffers, and an Exposure section follows the checks. `--report` prints the same rows when `-o` points at the products folder (else 40° N and no wind). A check value too long for the room beside its label carries on under it, two lines at most, ending "… and N more" when even that isn't enough; `--report` always prints it whole.

## Studio

- **Header:** the course file, its hole count, "read only" and where routings are saved. Buttons: **Duplicate routing**, **Export routing card (PDF)**, **Suggest sequences…** and **+ New routing from pool**.
- **Left: the sequence.** Reworked in 5.9 so the drag happens where you look.
  - A row per slot, top to bottom: a grip, the slot number, its par bar, the club number, par, yards, its tee-shot tag ("Tee shot HHD·") and the walk after it. Rows that play another club number have a gold edge, and a gap under the 9th marks the turn.
  - **To reorder:** press a row and drag it up or down. A dark tag follows the pointer and a gold line shows where it will land; let go and the hole plays there, the holes between shifting one. The ▲ and ▼ buttons move a row one place.
  - **Out of play** (below, when the routing leaves any out): each spare or rested hole with its club number, par, yards and chip. Drag one onto a row in the sequence to play it in that slot; the hole there goes out of play. A row dragged onto an out-of-play hole swaps the other way.
  - **From the keyboard (6.1.0):** click a row (or Tab to it) and it gets a gold ring; **Alt+↑** and **Alt+↓** move its hole one place, and the ring follows the hole. **↑** and **↓** alone move the ring to the row above or below.
  - **Scrolling while dragging (6.1.0):** hold a drag within about 56 px of the top or bottom of the page and the page scrolls that way, faster nearer the edge; the gold line or ring follows what is now under the pointer. The mouse wheel scrolls the page during a drag too.
  - Every edit recomputes every check, redraws the map and saves at once when the routing is valid. Moving a hole in the course order starts a new routing.
  - **Undo (6.1.0):** **↶ Undo** at the top of the page, or **Ctrl+Z** (outside a text box), steps back through the last 50 changes to the routings: moves, swaps, the two-tee start, duplicating, new, deleting, renaming and saving a suggestion. Each undo saves at once. Undoing the move that started a new routing removes that routing. A change that left everything as it was (a hole dropped back where it started) isn't kept, and the list starts empty each time the lab opens. Its tooltip names the change it would undo.
- **Centre: the map.**
  - A pill per routing, plus the tee picker.
  - Corridors in ink, greens as dots, and dotted gold walks.
  - Out-of-play holes dashed grey, with an ordinal badge ("19th").
  - The routing's slot numbers in badges ringed by par: green 3, orange 4, violet 5.
  - The clubhouse marker, with its source.
  - **The key under the map** draws each mark as the map does, and lists only the marks the ticked layers can show (`RoutingMapKey`).
  - **Drag on the map:** drag a numbered badge onto another and the two holes swap places in the order. Drag a grey badge onto a number to play that hole in that slot. The target badge is ringed in gold while you drag.
- **Right:**
  - **Routing cards:** name, tag, par, length, walks, and what's out of play.
  - **Selected routing:** rename, re-tag or delete it, and the two-tee start.
  - **Routing checks:** the selected routing beside one other (the **Compare with** picker, course order to start; hidden when there is nothing else to compare with, since a routing is never compared with itself), the same tee-shot runs, the exposure rows, then the same-par runs and the exposure **Issues**.
- **Suggest sequences…** opens the suggester (below). **Preview** shows a result on the map without saving; **Save as routing** names and saves it.
- **Export routing card (PDF)** writes `<course> - Routing Card (<routing>).pdf` to the products folder and opens it.

## Sequence suggester

It never runs by itself, only from **Suggest sequences…** (or CLI `--suggest`).

- **Search:** a deterministic beam search over slot-by-slot extensions, scored on total walk, with penalties for walks over 150 yds and for same-par runs. The same inputs always give the same results.
- **Hard constraints:**
  - holes that must play or must stay out;
  - par out and in;
  - a locked first and last hole;
  - the 9th green, 10th tee and 18th green within a distance of the clubhouse;
  - the longest single walk;
  - the longest same-par run.
- **Results:** each lists its order, par string, total walk, turn walk, longest walk and any runs, then any same tee-shot runs. Those are listed only: the score doesn't count them, since types are often only partly analysed.
- It only orders holes that exist. It never places new holes.
- One search runs at a time (**Search** is greyed out while it runs). An error in the search, a preview, an edit or saving shows as a message on the page and goes to the crash log; it doesn't close Studio.

On Cassimbo, with par 36 / 36, no run of three, and hole 1 first and 18 last, the best result is the course's own order (walks ≈1,453 yds).

## Routing card

One landscape 11 × 8.5 in PDF page:
- the routing map;
- the sequence and scorecard for every tee set (tee names from the Holes card), with moved club numbers in gold and the walk after each slot;
- the routing checks;
- the designer credit and the "Created using" note.

## CLI

```
pga2k25 routing <file.course> --list
pga2k25 routing <file.course> --report [--routing NAME] [--tee N|NAME] [--pdf out.pdf] [-o <products folder>]
pga2k25 routing <file.course> --suggest [--must-play 19] [--must-rest 10] [--par 72] [--par-out 36] [--par-in 36]
                [--first 1] [--last 18] [--turn-within 150] [--max-walk 250] [--max-run 2] [--results 5]
```

`-o` reads the Holes card's tee names and the Place card (latitude and wind rose) from the products folder; `--suggest` uses its latitude.

## Not yet

- `--routing NAME` for the scorecard map and yardage book, to renumber their holes by a routing.

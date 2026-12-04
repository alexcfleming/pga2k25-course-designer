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
- **Clubhouse:**
  - Any placed asset whose path contains "Clubhouse": the `Buildings/Clubhouses` models and the modular packs' clubhouses. If there are several, the one nearest the course-order 1st tee is used.
  - Without one, the routing's own 1st tee stands in, labelled "1st tee (no clubhouse in file)".
  - The checks give the 9th green, 10th tee and 18th green distances to it.
- **Not checked yet:** sun and wind exposure, crossing lines of play, and buffers between corridors.

## Studio

- **Header:** the course file, its hole count, "read only" and where routings are saved. Buttons: **Duplicate routing**, **Export routing card (PDF)**, **Suggest sequences…** and **+ New routing from pool**.
- **Left:**
  - **Routing cards:** name, tag, par, length, walks, and what's out of play.
  - **Selected routing:** rename, re-tag or delete it.
  - **Hole pool:** each hole's club number, par bar, par, yards and a chip. The chip reads "Plays n" (green when the hole plays its own number, gold when it has moved), "Spare" or "Rested".
- **Centre: the map.**
  - A pill per routing, plus the tee picker.
  - Corridors in ink, greens as dots, and dotted gold walks.
  - Out-of-play holes dashed grey, with an ordinal badge ("19th").
  - The routing's slot numbers in badges ringed by par: green 3, orange 4, violet 5.
  - The clubhouse marker, with its source.
- **Right: Routing checks.** The selected routing beside one other (the **Compare with** picker, course order to start), then the same-par runs.
- **Sequence strip:**
  - A card per slot: slot number, "from club n", par bar, par, yards and the walk after it.
  - Cards that play another club number have a gold edge, and a gap marks the turn.
  - **To reorder:** drag a card onto another slot, or use the arrows.
  - **To swap a hole in:** drag a hole from the pool onto a slot. The hole there goes out of play, or the two swap if the pool hole was already playing.
  - Every edit recomputes every check and saves at once when the routing is valid.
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
- **Results:** each lists its order, par string, total walk, turn walk, longest walk and any runs.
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

`-o` reads the Holes card's tee names from the products folder.

## Not yet

- `--routing NAME` for the scorecard map and yardage book, to renumber their holes by a routing.
- Sun and wind exposure, crossing lines of play, and corridor buffers.

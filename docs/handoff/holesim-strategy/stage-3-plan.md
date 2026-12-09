# Stage 3 plan: shot types on the Shot variety card (D6, card part)

**For:** Alex · **Date:** 9 Dec 2026 · **Status:** plan, answers in; awaiting go-ahead.

D6, as settled in `01-strategy-tab.md`:
- Add a shot-type row to the Shot variety card.
- Add a check there for three or more holes in a row with the same tee-shot type.
- Tag each hole with its shot type in the routing check.
- Count the D1 exceptions.
- Holes with no entry from their current save read **not analysed**, never a guessed type.

## What's there now

- **The types file.** `Hole Sim/strategy types.json` (`StrategyTypesFile`) holds one entry per hole: par, save hash, date, and a cell per pin and condition with its tee-shot types, next-shot types, flag and any D1 exception. `Entry(path, hole, hash)` returns a hole's entry only when its hash matches the save.
- **Who writes it.** Only the Strategy tab's **Send findings to Record** button, with whatever cells the tab has graded on that save.
- **The Shot variety card.** `ShotVariety.For` plays two golfers, Power from the back tee and Normal one tee forward (`VarietyGolfer.TeesUp`). The page holds a club grid (a row per hole), family bars, an approach-yards strip and eight checks per golfer. The checks' limits are constants in `ShotVariety`, and "Back to back" already uses `MaxRun = 2`.
- **References.** `Pga2K25.CourseCard` already references `HoleSim`, so the card can read the types file directly. `Pga2K25.Routing` doesn't; Studio references both.

## The plan

1. **A course-level reader.** Add `StrategyTypes.Load(outputDir, coursePath)` in HoleSim. It hashes the course file the same way the save watcher does and returns, for each hole number, either **not analysed** or, for each golfer:
   - **Cells:** the golfer's calm cells from their own tee (Power on the back tee, Normal one tee forward), matching the card's two golfers.
   - **Each pin's tee-shot type**, in pin order, or untyped when no rule passed.
   - **Shared type:** the type every pin has, if there is one.
   - **Exceptions:** any D1 exception among those cells.
   - **Not analysed:** a hole is not analysed for a golfer when its entry has no cell for that golfer's tee and calm.
2. **The Shot variety card.**
   - A **Type** column in the club grid: every pin's tag per golfer per hole, such as `Her·Her·Det·—`, with `·` for an untyped pin and "not analysed" for a hole with no entry. A key goes under the grid.
   - A ninth check, **Same tee shot**: "longest run of holes sharing a tee-shot type", passing at 2 or fewer. A hole counts toward a run only through a type all its pins share; a hole whose pins differ, or that isn't analysed, breaks the run. With fewer than half the holes analysed it reports only (no pass or fail) and says how many are analysed.
   - **Exceptions** shown on the check: "n penal or open exceptions".
   - The limit goes in `ShotVariety` beside `MaxRun`, as the other checks' limits do.
3. **Writing entries from the sheet.** **Build strategy sheet** already grades every pin for Power (back tee) and Normal (one forward), calm. It would also write the hole's entry to `strategy types.json`, so building a hole's sheet analyses it for the card. An entry from the same save keeps its other cells (a sheet build no longer wipes cells the tab sent, and the tab's send no longer wipes the sheet's); an entry from an older save is replaced whole, as now.
4. **Tests.**
   - Reader: majority, mixed, untyped, hash mismatch, missing file, the wrong tee ignored.
   - Variety check: run counting with breaks, the report-only case.
   - The card with no file shows "not analysed" everywhere and changes nothing else.
5. **Docs.** The Shot variety section in `course-cards.md`, `hole-simulator.md` and `strategy-sheet.md` (who writes the file), and the continuation note.

## Not in this stage

- The routing check's shot-type tags (Routing Lab), left for later at Alex's call.

- A batch "analyse every hole" run. At about two minutes a hole it would take over half an hour for 18 holes, and D8 rules out batch sheet builds.
- Wind conditions on the card. The card is calm, like the rest of its checks.

## Alex's answers (9 Dec 2026)

1. **Routing check:** card only for now. The Routing Lab tags wait.
2. **The hole's type:** every pin's type is shown; the run check uses the type all of a hole's pins share.
3. **Build strategy sheet writes the hole's entry:** yes.

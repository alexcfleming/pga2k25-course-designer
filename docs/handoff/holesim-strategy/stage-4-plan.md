# Stage 4 plan: shot types in the Routing Lab (D6, routing part)

**For:** Alex · **Date:** 9 Dec 2026 · **Status:** plan, answers in; awaiting go-ahead.

D6's last piece, from `01-strategy-tab.md`: a shot-type tag per hole in the routing check. Stage 3 put the types on the Shot variety card; this stage puts them in the Routing Lab. When it's done, the strategy feature is complete and 5.3.0 can be released.

## What's there now

- **The reader.** `StrategyTypes` (stage 3) gives, for a course hole and a golfer's tee, each pin's calm tee-shot types from the current save, or "not analysed".
- **Hole identity.** Routing Lab holes are pool holes keyed by their course hole number (`PoolHole.Id`, the "club number"). A hole keeps its id when it moves to another slot, so a tag keyed on the id follows the hole.
- **Places the tags would show:**
  - **Pool:** a row per hole with its club number, par bar, par, yards and chip.
  - **Sequence strip:** a card per slot with its slot number, "from club n", par bar, par, yards and walk.
  - **Routing checks:** the selected routing beside one other, then the same-par runs (three or more same-par slots in a row, never across the turn, flagged for review).
  - **Routing card PDF:** a slot table (Hole, Club, Par, a column per tee, Walk) and a "Routing checks" list that includes the same-par runs.
- **The suggester** scores sequences by walks and same-par runs.
- **References.** `Pga2K25.Routing` doesn't reference HoleSim; Studio references both.

## The plan

1. **Runs in Routing.** Add `RoutingMetrics.TypeRuns(slots, sharedTypes)`. It finds three or more slots in a row sharing a tee-shot type, the type all of a hole's pins have, as on the card. A hole whose pins differ, or that isn't analysed, breaks a run, and runs stop at the turn, as same-par runs do. Routing gets a hole → types function from its caller and stays free of HoleSim.
2. **Studio wiring.** The Routing Lab reads `StrategyTypes.ForCourse` when it opens and on each save. Each hole's tag is Power's from the back tee, the same letters as the card (`HHD·`, `—` for not analysed).
3. **Where the tags show:**
   - **Pool rows and strip cards:** a small "Tee shot HHD·" line, or "Tee shot —".
   - **Routing checks:** a **Same tee-shot runs** row for both routings compared, such as "slots 4–6, heroic", or "none", or "n of 18 holes analysed" when under half are.
   - **Routing card PDF:** a **Type** column in the slot table and the same row in the checks list.
4. **Not in the suggester's score.** It keeps scoring walks and same-par runs only. Each suggestion lists its type runs beside its same-par runs.
5. **Tests.**
   - Runs: across moves and swaps, broken by unanalysed or mixed holes.
   - The tag follows the hole when it changes slot.
   - The card PDF lays out with the new column on an 18-hole routing.
   - No file: every tag "—" and nothing else changes.
6. **Docs.** `routing-lab.md`, the continuation note, and the handoff README's "later" row marked done.

## Alex's answers (9 Dec 2026)

1. **Whose tag:** Power from the back tee only.
2. **The turn:** runs stop at the turn, as same-par runs do.
3. **The suggester:** report only; it doesn't steer away from type runs.

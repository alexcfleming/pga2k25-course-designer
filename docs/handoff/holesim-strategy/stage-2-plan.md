# Stage 2 plan: the strategy sheet

Spec: `02-strategy-sheet.md`. Stage 1 (branch `holesim-strategy-handoff`, 7916427) already gives the sheet its foundations:

- `YardageMapLayer` with `PlayRight` and its pixel-identical regression test (spec §6a, §10 first two tests)
- `LandingZone.Contour` with the ellipse fallback (D12)
- through-the-hole tee grades, line play-outs, shot types and the Strategy cache (E1–E5)

`RunSettings.KeepPoints` is 400, which is above the 150-finish fallback threshold (D12 check passes).

## Where the code goes

- **New project `Pga2K25.StrategySheet`**, referencing CourseFormat, Maps, YardageBook and HoleSim. HoleSim already references YardageBook, so the direction holds; Studio and the CLI reference the new project.
- `VarietyGolfer.TeesUp` lives in CourseCard, which the sheet can't reference without pulling in every product. As in stage 1, the sheet uses `ShotTypes.TeesForward`, which a test keeps equal to `TeesUp`.

## Steps

1. **Sheet rows.** The five `sheet.*` rows in `assumptions.json`, PLACEHOLDER, dated 2026-12-09.
2. **`StrategySheetData`.** Built once from the cache:
   - per player (Power from the back tee, Normal one forward): the through-the-hole tee grade, best line, aim-cost bands, and median distance
   - per pin: the heat map's side zones, the angle options, the shot types and each player's line and penalty
   - decisions and warnings
   - par 3: tee-shot angles from each tee; par 5: the go or lay-up plan at each player's second-shot spot
   - a JSON dump, for the numbers test
3. **Side zones and decisions.** Side zones from each pin's heat map (beat their own 10-yd band by `sheet.sideZoneMin`, merged at `sheet.sideZoneMerge`). The four decision templates, ranked by strokes at stake, top 4 kept, and "No decision worth more than {sheet.decisionMin} off the tee" otherwise (0.05 at first, raised to 0.10 at the calibration stop).
4. **Renderer.** `StrategySheetRenderer`, Letter landscape at 100 units/in:
   - header with badges
   - map strip: the layer, both tees, best lines, zones, aim-cost arcs, carry callouts, approach legs, side zones, decision discs
   - pin cards and footer
   - callouts placed with the green card's least-cover scoring
   - vector PDF with fixed metadata dates (so bytes are deterministic), plus an optional 300 dpi PNG
5. **Wind.** The calm sheet by default, with the wind-shift footer line when the course has a rose. A wind version is written to `HNN strategy sheet (<label>).pdf`.
6. **Studio.** A **Build strategy sheet** button under Hole › Strategy, with a "Build wind version" choice. It runs in the background with progress, saves to `<products>/Hole Sim/`, and the sheet lists any tee whose setup isn't confirmed.
7. **CLI.** `holesim <file> --hole N --strategy-sheet <file.pdf> [--png] [--wind ...]`.
8. **Tests.**
   - numbers match the JSON dump
   - no collisions between boxes, labels and cards
   - same seed gives the same bytes
   - flat open hole: no side zones, plus the "no decision" line
   - diagonal-bunker fixture: Power carry, Normal can't-carry, and a side zone
   - more than four pins stops with a flag
9. **Calibration stop (D4).** Sheets for Cassimbo 3 and Nodens 3 (plus Pilolcura 8 locally, never committed), shown to Alex with the decisions and the rows each one sat closest to. No tuning.
10. **Docs.** `docs/strategy-sheet.md`, links from the README and `hole-simulator.md`, and a continuation note.

Each step: the HoleSim tier while working, the full suite before each commit.

## Alex's answers (9 Dec 2026)

1. **Docs figures:** Cassimbo 3 and Nodens 3. Pilolcura 8 is run locally for the calibration stop only.
2. **Normal's card number:** position only. Price Normal's best landing and Power's with the same approach heat map for that pin; the card shows the gap.
3. **Card shot types:** Power's, plus a short "Normal: …" line only when Normal's differ.

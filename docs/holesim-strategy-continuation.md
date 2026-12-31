# Hole sim Strategy: where stages 1–4 stand (9 Dec 2026)

Stage 1 of `docs/handoff/holesim-strategy/` is built on branch `holesim-strategy-handoff`. User docs: [Strategy (5.3)](hole-simulator.md#strategy-53).

## Built

| Step | What | Where |
|---|---|---|
| E1 | Shared finish valuation; uncovered finishes take the nearest spots' difficulty | `ShotValue.cs` |
| E2 | Through-the-hole tee pricing, paired draws | `LineGrading.cs` (`LinePricing`) |
| E3 | Line play-outs with Double+ and Bogey+ | `StrategyPlayouts.cs` |
| E4 | Shot-type rules, Strategy threshold rows (PLACEHOLDER) | `ShotTypes.cs`, `assumptions.json` |
| E5 | Condition sweep and cache | `StrategyAnalysis.cs` |
| Map | Yardage map as a layer (play up or play right), landing zones, line overlay, risk and reward chart | `YardageMapLayer` in `YardagePageRenderer.cs`, `LandingZone.cs`, `StrategyMapRenderer.cs`, `StrategyChartRenderer.cs` |
| Tab | Hole › Strategy, Pricing on Lines (default through the hole) | `HoleSimViewModel.Strategy.cs`, `HoleSimView.axaml` |
| Record | Findings and `strategy types.json` | `StrategyFindings.cs`, `StrategyTypesFile.cs` |
| Verdicts | One-sentence verdict templates, shared by tab and CLI | `StrategyVerdicts.cs` |
| CLI | `holesim --strategy`, `--strategy-sweep`, `--strategy-png`, `--strategy-json` | `Pga2K25.Cli/Program.cs` |

The yardage book's page is unchanged pixel for pixel (`StrategyMapTests`).

## Decided along the way

- A fourth flag, **One line, not single**: one line, with the next play under 0.30 behind. The spec's three flags called this case a choice.
- Angle credit is shown against the best line, so the hole's own difficulty cancels.
- Findings go to Record from a button, as in the mockup, and that same send saves `strategy types.json`.
- The tab grades the bar's pin and condition first, then fills the grid in the background. (Changed in 8.6.0: the grid waits for a button, now **Grade every pin and wind**.)

## Open

- **Aim sweep against play-out.** Settled in 6.3: on Cassimbo hole 3, pin 1, the 3-wood over the scrub was priced 5.05 by the aim sweep and 6.34 by its full play-out. The sweep valued a scrub finish at the baseline's recovery value (about 4.0 to go from 230 yds), while the play-out's golfer, chopping out through the same scrub, took about 5.5. Native ground had the same gap, about 1.0 a drive: valued as rough, played with the heavier native spread. Finishes none of the maps value are now played on from (`PlayOnMap` in `PlayOn.cs`), and the line drops out. A smaller gap, 0.10 to 0.21, was settled in 7.7: the heat map and the short-game map value a spot by one shot and the baseline after it, while the play-out plays every chip. Every finish off the green and out of the water is now played on from, on par 3 tee shots too, and the two agree to within 0.06. The maps, the approach grades from the fairway and the play-outs didn't change. Test: `Cassimbo_aim_sweep_and_play_out_agree`.
- **Thresholds.** The seven Strategy rows are PLACEHOLDER. Don't tune them to taste; they need playtest verdicts on the findings.

## Stage 2: the strategy sheet

Built on the same branch. User docs: [Strategy sheet](strategy-sheet.md).

| What | Where |
|---|---|
| Sheet data: players, aim arcs, side zones, pin cards, decisions, wind-shift note, JSON dump | `Pga2K25.StrategySheet/StrategySheetData.cs` |
| The page (PDF and PNG), with a layout of every box for the overlap test | `Pga2K25.StrategySheet/StrategySheetRenderer.cs` |
| Sheet threshold rows (PLACEHOLDER) | `assumptions.json` (Sheet group), `SheetSettings` in `Assumptions.cs` |
| Studio: Build strategy sheet and Build wind version | `HoleSimViewModel.Sheet.cs`, `HoleSimView.axaml` |
| CLI: `--strategy-sheet`, `--sheet-png`, `--sheet-json` | `Pga2K25.Cli/Program.cs` |
| Tests: rows, pin names, five-pin stop, crossing and reaching, diagonal bunker, open hole, overlap, printed numbers, same bytes | `StrategySheetTests.cs`, fixtures in `StrategyFixtures.cs` |

### Calibration stop (D4)

Shown to Alex on Cassimbo 3, Nodens 3 and Pilolcura Analysis 8. What changed after it, at his call:
- `sheet.sideZoneMin` and `sheet.decisionMin` went from 0.05 to 0.10. On the flat open fixture, sampling noise alone made zones at 0.06.
- Shots with no type are left off the cards (the tab still shows them).
- A carry is priced against the best lay-up, a play whose line touches no hazard, landing included. Against aims crossing elsewhere, a diagonal hazard only priced how much you bite off (0.06 on the fixture; 0.49 against the lay-up).
- Pins share a side zone only when each overlaps every member, not the group's union, which had chained all four pins together.
- A player carrying the same hazard shorter gets "takes the short end", priced against its own lay-up, instead of "can't carry" with the other player's stake.
- The diagonal-bunker fixture's bunker is deeper (37 yds) and nearer the tee, and its test checks what it reliably shows: Power's carry leads, Normal takes the short end, the zones don't run all four pins together.

### Open

- Most side zones read "the middle of the fairway": the band average includes spots by the rough edge.
- Par 3 maps have no aim arc.
- The CLI picture option is `--sheet-png`, not the spec's `--png`, which `holesim` already uses.
- Pin names use the 3-yd front/back and left/right rule from the pin data; green sizes have no front/back thresholds.
- The same-bytes test covers rendering from one data build, not two builds of the data.

## Stage 3: shot types on the Shot variety card (D6, card part)

Plan: `handoff/holesim-strategy/stage-3-plan.md`. User docs: [Shot variety card](course-cards.md#shot-variety-card).

| What | Where |
|---|---|
| Reader: per hole and golfer, each pin's calm tee-shot types from the golfer's tee, this save only | `StrategyTypes.cs` |
| Same-save cells kept when an entry is written again | `StrategyTypesFile.cs` |
| A calm strategy sheet writes the hole's entry | `HoleSimViewModel.Sheet.cs` |
| Type rows (a letter per pin) and the Same tee shot check | `ShotVariety.cs`, `CourseCardRenderer.ShotVariety.cs`, `CourseCardBuilder.cs` |
| Tests | `ShotVarietyTypesTests.cs`, `ShotVarietyTests.cs`, `HoleSimStrategyTests.cs` |

Alex's answers: card only for now (Routing Lab later); every pin's type shown, the run check on the type all pins share; the sheet writes entries. The Same tee shot limit (2) is a constant beside the card's other limits, like them a first guess.

## Stage 4: shot types in the Routing Lab (D6, routing part)

Plan: `handoff/holesim-strategy/stage-4-plan.md`. User docs: [Routing Lab](routing-lab.md).

| What | Where |
|---|---|
| Tag and run records, `TypeRuns` (per type, never across the turn), report fields | `RoutingMetrics.cs` |
| Check row (before same-par runs, which Studio shows under its grid) and the card's Type column | `RoutingCardExport.cs` |
| Letters and shared names shared by the card and the lab | `StrategyTypes.cs` (`HoleShotTypes.Letters`, `SharedNames`) |
| Pool rows, strip cards, suggestion rows | `RoutingLabViewModel.cs`, `RoutingLabView.axaml` |
| CLI `routing --report` and `--pdf` | `Program.cs` |
| Tests | `RoutingTeeTypesTests.cs` |

Alex's answers: Power's back-tee tag only; runs stop at the turn; the suggester lists type runs but doesn't score them. Routing takes a hole → tag function, so it still has no reference to the simulator. With this stage D6 is complete, and the strategy feature with it.

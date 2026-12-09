# Hole sim Strategy: where stage 1 stands (9 Dec 2026)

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
- The tab grades the bar's pin and condition first, then fills the grid in the background.

## Open

- **Aim sweep against play-out.** On Cassimbo hole 3, pin 1, line B (3-wood over the scrub) is priced 5.05 by the aim sweep and 6.34 by its full play-out. The tab shows the note. The likely cause is how a scrub finish is valued per drive compared with playing on from it. Worth a look before the thresholds are tuned.
- **Thresholds.** The seven Strategy rows are PLACEHOLDER. Don't tune them to taste; they need playtest verdicts on the findings.
- **Stage 2.** The strategy sheet (`02-strategy-sheet.md`) reuses `YardageMapLayer`, `LandingZone.Contour` and the cache.
- **Later.** Shot types on the Shot variety card and in the routing check (D6), reading `strategy types.json`.

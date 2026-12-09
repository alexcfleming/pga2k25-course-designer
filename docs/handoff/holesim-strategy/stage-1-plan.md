# Stage 1 plan: Strategy tab

Written 9 Dec 2026 against `main` at 1483168 (Studio 5.2.1, with 1974 Print unreleased). It covers `01-strategy-tab.md` only. No code has changed yet.

## Facts checked against the code

| Handoff says | In the code | |
|---|---|---|
| `GeometryRun.Run` values each drive finish as `baseline.ExpectedStrokes(lie, distance)` | Yes, at straight-line distance to the pin; green finishes at 3× distance. No angle credit. | ✓ |
| `SecondShot.Value` is position-aware | Yes: putting map, then water/scrub through `ShotEngine.After`, then the short-game map, then the heat map (same lie only), then the baseline | ✓ |
| `HoleSummary.Scores` holds each play-out's score in draw order | Yes (`HolePlay.cs`) | ✓ |
| `HolePlan.DriveAim` steers the drive | Yes | ✓ |
| `Experiments.Compare` gives paired ranges | Yes | ✓ |
| `ShotContext.HeatMap(pin)` builds and caches the heat map | Yes (`Approach.cs`), one per context, so per wind | ✓ |
| The tee grader is `LineGrading.Tee` | It's `LineGrading.TeeShots`, and it takes a `GroundTable` and `LieMap`, not a `ShotContext` | ! Name differs; see Q4 |
| `VarietyGolfer.TeesUp` sets Normal one tee forward | Yes, but it lives in `Pga2K25.CourseCard`, which references `Pga2K25.HoleSim`. HoleSim can't call it. | ! See Q1 |
| The map uses `YardageMapLayer` / `PlayRight` | Neither exists yet. `02-strategy-sheet.md` §6a defines the extraction. `HoleSim` already references `YardageBook`, so the layer can live there. | ! See Q2 |
| `DriveShots3D` | Yes (`HoleSim/DriveShots3D.cs`) | ✓ |
| Pilolcura Analysis and Cassimbo samples | Cassimbo is in the repo's test samples. Pilolcura Analysis is a private, git-ignored sample, so it can only be used in a local calibration run, never in a test. | note |

## Build order

Each step ends with the fast tier (`tools\test.ps1 area HoleSim`). The full suite runs before each commit.

0. **Spec commit.** The handoff folder is copied to `docs/handoff/holesim-strategy/` on branch `holesim-strategy-handoff`. It's committed on its own, before any code, once you OK it.
1. **E1: shared finish valuation.**
   - `ShotValue.After(...)` returns the value and how it was valued (`ValuedBy`: Putting, ShortGame, HeatMap, Baseline, Hazard).
   - `SecondShot.Value` calls it.
   - Test: second-shot plans are identical before and after, with the same seed.
2. **E2: pricing.**
   - Add `enum LinePricing { DriveOnly, ThroughHole }`, and a `LineGrading.TeeShots` overload that takes a `ShotContext` for through-hole pricing.
   - The drive-only path stays byte-for-byte as it is. A regression test pins today's numbers on the calibration hole.
   - Each `LineCandidate` gains its drive-only E, its through-hole E, the angle credit and the share valued by each source.
   - Lines groups by the selected pricing.
3. **E3: per-line play-outs.**
   - `StrategyPlayouts` runs `HolePlay.Play` for the best aim of each line, with the same seed across lines so draws pair.
   - From `Scores` it reports E, the 95% range, Double+ and Bogey+.
   - Paired line differences get their 95% range, as in `Experiments.Compare`.
   - It adds the E2-versus-E3 disagreement note.
   - Test: telescoping to 1e-9, and the same seed gives the same ledger.
4. **Assumption rows.** Add the seven Strategy rows from §5 as PLACEHOLDER, dated 2026-12-09.
5. **E4: classifier.** `ShotTypes.Classify` covers Open, Lay-up, Penal, Detour and Heroic, with evidence lines, each label's strength in threshold units, at most two labels plus "+N more" (D5), Unclassified with its nearest miss, and the D1 exception marks.
   - **Bite** is measured along each drive's flight line over the hazard cells of the hole's grid.
   - The six synthetic fixtures from §10 are built like the calibration hole, in the test project.
6. **D4 calibration stop.** Run the fixtures, then Pilolcura Analysis hole 8 and Cassimbo hole 3 (every pin, calm, both players). I'll show you the labels, the evidence and the nearest threshold, and won't tune anything. **Work stops here until you confirm or edit the rows.**
7. **E5: sweep and cache.**
   - `StrategyAnalysis.Sweep` covers every pin × {Power calm, Power prevailing, Power across the year, Normal calm one tee forward}, plus the Wind sweep (H toward each of 8 directions).
   - It runs in the background, can be cancelled and reports progress.
   - Its cache is keyed by save hash, hole, tee, pin, player, wind and assumptions hash, and is cleared by the save watcher.
8. **Map layer.** Extract the yardage-book map into `YardageMapLayer` with `PlayRight`, per `02` §6a (see Q2). Then `StrategyMapRenderer` draws the line sticks, `LandingZone.Contour` (80% contour, ellipse fallback under 150 finishes), the approach legs and the letter chips.
9. **Studio tab.**
   - `HoleSimViewModel.Strategy.cs`, and a Strategy step between Experiments and Record in the Hole section.
   - On the page: badges, map, verdict card with the Pricing toggle, ledger, risk–reward chart (`LineChartRenderer` style), evidence card, robustness grid and actions.
   - The same toggle goes on Lines (D2). It defaults to Drive only until step 2's tests pass, then to Through the hole.
10. **Record and saved data.**
    - The four finding kinds, with pricing and wind in their ids.
    - `Hole Sim/strategy types.json` (D6), written only from a run on the current save.
11. **CLI:** `holesim --strategy`, `--strategy-sweep`, `--strategy-png` and `--strategy-json`. It prints the same ledger as the tab for the same seed.
12. **Docs:**
    - a "Strategy" section in `docs/hole-simulator.md`, with real-run figures only;
    - updates to the CLI block, the Record list and the README line;
    - a continuation note in `docs/`.

## Questions the code raises

- **Q1. Where the "Normal plays one tee forward" rule lives.** `VarietyGolfer.TeesUp` is in `CourseCard`, which depends on `HoleSim`, so the simulator can't read it. And this stage mustn't touch `ShotVariety.cs`.
  - *My suggestion:* a `TeesForward` value on the simulator's player setup (Power 0, Normal 1), plus a test that fails if it and `VarietyGolfer.TeesUp` ever disagree.
  - *The alternative:* move the value into HoleSim and have `ShotVariety` read it. That's a one-line change to `ShotVariety.cs`.
- **Q2. The tab's map comes before the stage that builds it.** The tab needs `YardageMapLayer`, which `02` §6a defines.
  - *My suggestion:* do that extraction in stage 1, so stage 2 starts with the layer in place.
  - *The alternative:* use `HoleMapRenderer` for now and switch in stage 2.
- **Q3. Version number.** The spec calls this "5.2" and "Strategy (5.2)". 5.2.0 and 5.2.1 are already released, and 1974 Print is waiting on main. Should this be **5.3** (doc heading "Strategy (5.3)")?
- **Q4. Penalties under through-hole pricing.** The spec says to value each drive finish as `1 + ShotValue.After(...) + penalty`. But `SecondShot.Value` already adds the penalty for water and scrub (it returns `ShotEngine.After`'s value plus its penalty). Adding the `LieMap` penalty on top would count it twice.
  - *My suggestion:* take `ShotValue.After` as the whole remaining cost, and add a penalty only where `After` doesn't already include one, with a test on a water finish.

## Notes, not questions

- **Run time.** Through-hole pricing builds a heat map per pin and per wind, and the default sweep on a 4-pin hole is 16 cells plus 8 wind cells. Expect the full sweep to take minutes, not seconds. It runs in the background and is cached, and I'll report real timings at the calibration stop.
- **The mockup link** in the handoff points to your private canvas. It's harmless in the public repo, since nobody else can open it, but you may prefer it removed before the spec commit.

## Answers (Alex, 9 Dec 2026)

- **Q1:** The simulator gets its own `TeesForward` value (Power 0, Normal 1), with a test that fails if it ever disagrees with `VarietyGolfer.TeesUp`. `ShotVariety.cs` stays untouched.
- **Q2:** The yardage-book map is extracted into `YardageMapLayer` (`PlayRight`) in stage 1, per `02` §6a. The Strategy tab uses it from the start.
- **Q3:** The version is **5.3**, and the docs heading is "Strategy (5.3)".
- **Q4:** The penalty is counted once. `ShotValue.After` is the whole remaining cost of a finish. A penalty is added only where `After` doesn't already include one, and a test covers a water finish. The spec's formula gets a note saying why.

Waiting on: OK to commit the handoff on `holesim-strategy-handoff`, then start building at step 1.

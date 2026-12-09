# Hole simulator 5.2: Strategy tab — design prompt for Claude Code

**Repo:** `alexcfleming/pga2k25-course-designer` · **Target:** Studio › Hole design simulator › Hole › **Strategy** (new tab between Experiments and Record) · **Mockup:** https://claude.ai/artifact/QQ4VNEi6n5iHzRx9xhUEmU · **Date:** 9 Dec 2026

Plan first, then build. The design decisions are already made (section 9 and `DECISIONS.md`); don't reopen them. Write the plan, list only questions the code raises that these documents don't answer, and wait for approval before you change code.

---

## 1. Governing idea

The simulator already grades each shot on its own (Lines, Approach Map, Second shot, Summary). It never says what **the hole's strategy** is, and it can't, for two reasons.

1. **Tee lines are priced on distance alone.** `LineGrading` tee candidates come from `GeometryRun.Run`. That function values each drive finish with `baseline.ExpectedStrokes(lie, distance)`. So a line that earns a better angle gets no credit for it. On a Cape or diagonal-hazard hole, the Lines tab can call the hole Forgiving or one-line when the angle decides it.
2. **Lines are mean-only.** There is no blow-up share, so the tab can't tell a heroic line from a safe one with the same mean.

The Strategy tab fixes both, adds Richardson's five shot types (penal, heroic, detour, lay-up, open) as evidence-backed labels, and shows whether the strategy holds across pins, wind and player.

## 2. Read first

- `docs/hole-simulator.md`, all of it, especially Lines (4.6), Approach maps (4c), Whole holes (4e) and the Session record.
- `src/Pga2K25.HoleSim/LineGrading.cs`, `GeometryRun.cs`, `SecondShot.cs` (`SecondShot.Value`), `ApproachMap.cs`, `HolePlay.cs` (`HoleSummary.Scores`), `SessionRecord.cs`, `Assumptions.cs`, `assets/holesim/assumptions.json`.
- `src/Pga2K25.Studio/ViewModels/HoleSimViewModel*.cs` (partials) and `Views/HoleSimView.axaml`.
- `src/Pga2K25.HoleSim/HoleMapRenderer.cs` and `LineChartRenderer.cs` for the drawing conventions.
- `src/Pga2K25.CourseCard/ShotVariety.cs`, to see whether shot types should feed it later. Don't change it in this stage.
- `docs/testing.md`.

## 3. Non-goals

- Never write `.course` files. The app stays analysis-only.
- Lines gets the same Pricing toggle (D2, decided). Its drive-only numbers stay exactly as they are today when the toggle is set to Drive only.
- No new physics. Reuse the existing shot engine, golfer fit, putting and short-game maps.
- No 18-hole or batch mode.
- Don't score the design or predict a reviewer's verdict. The tab describes the choices and their costs.

## 4. Engine changes (`src/Pga2K25.HoleSim`)

### E1. Shared finish valuation

Move `SecondShot.Value` into a shared `ShotValue.After(ShotContext c, ApproachHeatMap heat, FramePoint finish, Ground lie, int pin)`. Make `SecondShot` call it. The behaviour must not change: the existing second-shot tests stay green.

Also return **how** each finish was valued (putting map, short-game map, heat map or baseline). The tab reports the share valued by the heat map and adds a warning badge when that share is under `strategy.heatCoverageMin`.

### E2. Through-the-hole line pricing

Add `LineGrading.TeeThroughHole(...)`, or a `Pricing` parameter on the existing tee grader with values `DriveOnly` and `ThroughHole`. Rules:

- Use the same clubs (driver, 3-wood, 5-iron), the same aim sweep, the same draws and the same viability and band rules as `LineGrading.Tee`.
- Value each drive finish as `1 + ShotValue.After(...) + penalty`, the same pattern `LineGrading.Approach` already uses.
- Build the heat map once per pin through `ShotContext.HeatMap`, so it is shared with Approach Map and Summary.
- Keep the drive-only E alongside it for each candidate. Per candidate, compute **angle credit = E(through hole) − E(drive only)**.

On a par 3, the tee shot is already graded as an approach. Strategy uses that grade as it is.

### E3. Per-line play-out and blow-up

For the best member of each graded line (usually 4 or fewer), run `HolePlay.Play` with `DriveAim` set to that aim (`HolePlan` is otherwise unchanged).

- From `HoleSummary.Scores`, report **blow-up share** (score ≥ par + `strategy.blowup.over`), bogey-or-worse share, expected strokes and the 95% range.
- Pair the draws across lines so the line-versus-line differences carry a paired 95% range, as in `Experiments.Compare`.
- This full play-out is the number the ledger shows as "E, through hole". E2's cheaper per-sample value is only for grouping the aim sweep into lines. If the E2 and E3 values for the same aim differ by more than their combined 95% range, add a note to the result.

### E4. Shot-type classifier (`ShotTypes.cs`)

The classifier takes a `LineGrade` (priced through the hole), the hazards near play and each candidate's ground shares. It returns zero or more labels, ordered by strength. Every label carries evidence lines with the numbers that fired it.

| Type | Rule (thresholds are PLACEHOLDER assumption rows) |
|---|---|
| **Open** | Every candidate is viable (Forgiving), and the hazard share (bunker + water + scrub) of every viable candidate is ≤ `strategy.open.hazardMax`. |
| **Lay-up** | The best play's club isn't the driver, and no driver candidate is viable. Par 5 second shot: the `SecondShot` verdict is lay-up, and Go costs more than `LineBands.Good`. |
| **Penal** | Exactly one line, its median tee-to-landing path carries a hazard, and every play outside it costs ≥ `LineBands.SingleLineGap`. |
| **Detour** | At least `strategy.detour.minLines` lines, and two of them pass on opposite sides of the same hazard (the hazard's lateral centroid lies between their best aims), or one carries it and one goes around. |
| **Heroic** | Inside one club's viable aims, measured toward or over a hazard: Spearman ρ(bite, E) ≤ −`strategy.heroic.rho` (more bite, fewer strokes) and ρ(bite, hazard share) ≥ `strategy.heroic.rho`. The aims span ≥ `strategy.heroic.minSpan` yds. A viable alternative with a lower hazard share must exist; without one, the shot is Penal instead. |

Further rules:

- **Bite** is how far the drive's flight line runs over the hazard, measured along that line in yards.
- **Hybrids are allowed.** One shot can be both Heroic and Detour. If no rule fires, the label is **Unclassified**, with the nearest miss stated.
- Classify the **tee shot**, and the **approach** from the best tee line's typical finish. Use the 9 × 9 aim grid that `LineGrading.Approach` already uses, priced as it already is.
- Under drive-only pricing, the classifier doesn't run. The UI shows "Not judged".

### E5. Condition sweep

`StrategyAnalysis.Sweep(...)` runs E2–E4 for each pin × condition.

- Default conditions: Power Drive calm, Power Drive prevailing wind, Power Drive across the year, all from the bar's tee; and Normal calm **one tee forward of the back tee**, the Shot variety convention (`VarietyGolfer.TeesUp`, decided 9 Dec 2026 to match the strategy sheet's D10). That gives 16 cells on a 4-pin hole. Label the Normal column with its tee, e.g. "Normal · T3 · calm". On a one-tee hole it plays the only tee, and the label says so.
- Add **Wind sweep**, as the Lines tab has: H toward each of the 8 directions for the bar's pin.
- The sweep runs in the background, can be cancelled and reports progress.
- Cache results keyed by the course save hash, hole, tee, pin, player, wind and the assumptions hash.
- The save watcher's reload clears the cache, as it does for the other results.

## 5. Assumption rows

Add a new **Strategy** group to `assets/holesim/assumptions.json`. Every row is `source: PLACEHOLDER`, `date: 2026-12-09`, and goes through the normal confirm flow.

| id | Default | Meaning |
|---|---|---|
| `strategy.blowup.over` | 2 strokes | Blow-up means score ≥ par + this |
| `strategy.open.hazardMax` | 3 % | Hazard share allowed on every viable play for Open |
| `strategy.heroic.rho` | 0.6 | Rank correlation needed for Heroic |
| `strategy.heroic.minSpan` | 10 yd | Aim span the heroic gradient must cover |
| `strategy.detour.minLines` | 2 | Lines needed for Detour |
| `strategy.coupling.findingMin` | 0.10 strokes | Angle credit gap between lines that becomes a finding |
| `strategy.heatCoverageMin` | 80 % | Share of finishes valued by the heat map before a warning badge shows |

## 6. Studio UI (`HoleSimViewModel.Strategy.cs`, `HoleSimView.axaml`)

Match the mockup's layout and the existing Studio tokens (`Ground`, `Surface`, `Ink`, `Muted`, `Hairline`, `Accent`, `AccentTint`, the warning oranges `#B4471F` / `#FBE6DC` / `#E8B79E`, and Cascadia Mono for figures). Draw the map and chart with SkiaSharp renderers in the style of `HoleMapRenderer` and `LineChartRenderer`. Don't use web views.

1. **Warning badges, top.** The same badge set as other results: the PLACEHOLDER count, the green-contour state, the terrain gate state, the baseline id, the draw count and seed. Add **Shot-type thresholds: PLACEHOLDER** while any Strategy row is a placeholder.
2. **Lines map (full width, above the analysis).** Draw it with the yardage book's map layer, turned so play runs left to right (`YardageMapLayer`, `PlayRight`; see `02-strategy-sheet.md`, section 6a). It uses the Clubhouse palette and Archivo, and keeps the hazard numbers (dark from the tee, gold to the green), the green arcs every 25 yds, the width tag at the design station, the aim point and the green depth. Overlay it with `StrategyMapRenderer`:
   - Each line's tee-to-landing stick, with its landing zone: the smoothed 80% density contour shared with the strategy sheet (`LandingZone.Contour`; `02-strategy-sheet.md`, D12), with the ellipse fallback.
   - Its approach leg to the bar's pin, and the line's letter chip.
   - The best line (under the chosen pricing) drawn heavier.
   - Line colours: A blue `#1E5AC8`, B orange `#B4560C`, C grey `#56605A` dashed. Further lines use more distinct colours that differ in lightness, not only hue.
3. **Verdict card.**
   - Tee-shot and approach type chips, and the flag (Choice · N lines / Single ideal line / Forgiving).
   - A one-sentence verdict written from the numbers, never free text. Use templates per type and fill in the line letters, the cost gap and the blow-up ratio.
   - A **Pricing** toggle: Through the hole (default) / Drive only (Lines today).
4. **Line ledger.** Columns: Line | Club and aim | E drive only | E through hole | Angle credit | ±95% | Double+ | Bogey+ | vs best | Band. The selected pricing's E column is bold, and the cost and band follow it.
5. **Risk and reward chart.** x is blow-up share and y is E (up is fewer strokes), with 95% whiskers and quadrant labels.
6. **Evidence card.** The classifier's evidence lines with ✓ / ✗ / ! / · marks, plus the threshold row ids.
7. **"Does the strategy hold?" grid.** Rows are pins and columns are conditions. Each cell shows its type and flag. Cells are colour-coded with a lightness difference: choice green, single line orange, forgiving grey. The bar's pin row is outlined. Add a one-line summary count above the grid.
8. **Actions.** Grade every condition · Send findings to Record · See lines in 3D (reuse `DriveShots3D` with each line's kept drives) · Save picture (`Hole Sim/HNN strategy P{pin}.png`).

Gating follows the house pattern: the tab stays open while setup is unfinished, says what's left, and every result carries its warnings. A waiting save blocks the run, as it does for Run drives.

## 7. Session record

Add findings, each with a "how to check in playtest" line:

| Finding id | When |
|---|---|
| `strategy.tee-type.{pin}.{wind}` | Every classified tee shot |
| `strategy.single-line.{pin}.{wind}` | Single ideal line under through-hole pricing |
| `strategy.coupling.{pin}` | Angle credit gap between two lines ≥ `strategy.coupling.findingMin` |
| `strategy.pricing-disagrees.{pin}` | The best line, or the flag, differs between drive-only and through-hole pricing |

A finding made in a wind gets its own entry, as the Lines findings do.

## 8. CLI

`pga2k25 holesim <file.course> --hole N [--pin P] [--player ...] [--wind ...] --strategy [--strategy-sweep] [--strategy-png prefix] [--strategy-json file]`

As with the rest of `holesim`, it runs on flat ground with the shipped defaults, and every output is marked as such.

## 9. Decisions (all decided 9 Dec 2026; see DECISIONS.md)

- **D1. Decided (9 Dec 2026): Penal and Open are allowed exceptions.** A Single ideal line on a Penal or Open shot is still recorded, labelled "penal (exception)" or "open (exception)" rather than as a problem. It is marked intended only when Alex ticks it in the Record. A course-level count of the exceptions feeds the routing check.
- **D2. Decided (9 Dec 2026): Lines gets a Pricing toggle that defaults to Through the hole.** Switch the default only after E2's tests pass; until then, ship the toggle defaulting to Drive only. Each Lines finding records the pricing it was made under, and a rerun under the other pricing adds a new finding rather than overwriting the old one. Drive-only stays one click away for comparing against earlier sessions.
- **D3. Decided (9 Dec 2026): blow-up is double bogey or worse** (par + 2, `strategy.blowup.over`). It is the headline: the chart's x-axis, the ledger's Double+ column and the classifier's risk measure. Bogey or worse is shown as a second ledger column for context only; it doesn't drive the chart or the classifier.
- **D4. Decided (9 Dec 2026): ship the section 5 defaults as PLACEHOLDER, then calibrate as part of the build.**
  1. Every synthetic fixture in section 10 must produce its intended label.
  2. Run the classifier on Pilolcura Analysis hole 8 and Cassimbo hole 3, every pin, calm, both players.
  3. **Stop and show Alex** the labels, the evidence lines and which threshold each label sat closest to.
  4. Alex confirms or edits each row in the assumption sheet. Rows he changes are tagged ALEX, the usual way.
  Don't tune the thresholds to make the real holes "look right": report what fires and let Alex decide.
- **D5. Decided (9 Dec 2026): show at most two type labels, joined as "Heroic + Detour".** Order them by strength, meaning how far each rule cleared its threshold, in units of that threshold. Any further labels get a "+N more" marker on the chip and are listed in full in the evidence card. Apply the same rule to the verdict chips, the robustness grid cells, the sheet's pin cards and the Record finding text.
- **D6. Decided (9 Dec 2026): yes, in the next stage, on both the Shot variety card and the routing check. This stage only saves the data.**
  - **This stage:** write `<products>/Hole Sim/strategy types.json`, one entry per hole. Each entry holds the latest confirmed tee-shot and approach types per pin and condition, the D1 exception marks, the save hash and the date. Overwrite a hole's entry only from a run on its current save. Don't touch `ShotVariety.cs` or the cards.
  - **Next stage (not now):** add a shot-type row and a "three or more holes in a row with the same tee-shot type" check to the Shot variety card, and a shot-type tag per hole in the routing bar chart. Count D1 exceptions there. Holes with no confirmed entry, or whose entry's hash doesn't match the current save, show "not analysed", never a guessed type.

## 10. Tests (`tests/Pga2K25.Tests`, area `HoleSim`)

- **E1 refactor.** Second-shot results are identical before and after the move (same seed).
- **Pricing identity.** On a flat, round calibration green with a centre pin and a symmetric hole, angle credit is within noise of 0 for symmetric aims.
- **Classifier fixtures.** Build synthetic holes in the style of the calibration hole:
  - an open wide fairway → **Open**
  - a forced carry with no route around → **Penal**
  - a split fairway around a central bunker → **Detour**
  - a diagonal bunker with a green that opens from the carry side → **Heroic**
  - a short par 4 with water across at driver distance → **Lay-up**
  - one fixture where drive-only says Forgiving and through-hole says Single ideal line
- **Determinism.** The same seed gives the same ledger. Paired line differences come with ranges.
- **Telescoping.** Per-line play-outs still add their phases up to E(tee) − score, to 1e-9.
- Run the fast tier (`tools\test.ps1 area HoleSim`) while working, and the full suite before committing.

## 11. Docs

- Add **"Strategy (5.2)"** to `docs/hole-simulator.md` in the existing voice: plain sentences, what it does and doesn't do, and its assumption rows.
- Add Pilolcura hole 8 and Cassimbo hole 3 figures **only from real runs**, never from the mockup.
- Update the CLI block and the Session record list.
- Add a line to the README's Hole design simulator entry.

## 12. Acceptance

- [ ] The Strategy tab renders for par 3, 4 and 5 (par 5 adds the second-shot type), with every warning badge.
- [ ] The Through-the-hole / Drive-only toggle matches the mockup's behaviour, on Strategy and on Lines. Drive-only on Lines reproduces today's Lines numbers exactly (regression test).
- [ ] The ledger, chart, evidence and grid all come from one `StrategyResult` per condition. No number is computed in the view.
- [ ] Every shot-type label shows its evidence and threshold row ids. Unclassified states the nearest miss.
- [ ] Findings land in the Record with stable ids. Verdicts survive reruns and are marked stale on a new save.
- [ ] The CLI `--strategy` prints the same ledger the tab shows for the same seed.
- [ ] Docs are updated. The mockup's illustrative numbers appear nowhere in code, tests or docs.

## House rules

- Feet for heights and yards for distances, always.
- Flag discrepancies. Never resolve them silently.
- Any value without a measured source is PLACEHOLDER.
- Every result states its baseline id.
- At the end of the session, write a short continuation note in `docs/` covering what's built, what's open and the D-items still undecided.

# Hole simulator strategy: handoff package

**From:** design session, 9 Dec 2026 · **For:** Claude Code in `alexcfleming/pga2k25-course-designer` · **Start here.**

Two features, built in order. One new tab in Studio's hole design simulator, and one new print product per hole. They share an engine, a map layer and a landing-zone shape, so build them in sequence, not in parallel.

| Order | File | What it builds | Depends on |
|---|---|---|---|
| 1 | `01-strategy-tab.md` | **Hole › Strategy** tab (5.2). Engine: shared finish valuation (E1), through-the-hole line pricing (E2), per-line play-outs with blow-up share (E3), Richardson shot-type classifier (E4), condition sweep (E5). Plus the Pricing toggle on Lines, and `strategy types.json` | Simulator 5.1 as it is |
| 2 | `02-strategy-sheet.md` | **Strategy sheet**: one Letter-landscape PDF per hole. The yardage-book map turned so play runs left to right, with both players' landing zones, aim-cost arcs, decision callouts and one approach-angle card per pin | Stage 1's E1–E3 and its cache |
| 3 | `stage-3-plan.md` | Shot types on the Shot variety card (D6, card part). **Done** (7e77da4) | Stages 1 and 2 |
| 4 | `stage-4-plan.md` | Shot-type tags and same tee-shot runs in the Routing Lab and on the routing card (D6, routing part). **Built** | Stage 3 |

Also in the package:
- `DECISIONS.md`: every design decision, settled and dated. Don't reopen them.
- `mockup/`: the two mockup artboards, for reference.

## Where to put it

Copy this folder to `docs/handoff/holesim-strategy/` in the repo and commit it on its own branch, before any code changes. It's the spec, so it should live next to the docs it extends.

## The gates

1. **Planning gate, per stage.** Read the stage's file and the repo files it lists. Write the plan. List only the questions the code raises that these files don't answer. Wait for approval.
2. **Calibration stop (D4), at the end of stage 1's classifier work.** Run every synthetic fixture (each must give its intended label), then Pilolcura Analysis hole 8 and Cassimbo hole 3: every pin, calm, both players. Show Alex the labels, the evidence lines and which threshold each label sat closest to. Don't tune the thresholds to make the real holes look right. Alex confirms or edits the rows.
3. **Before each commit:** the full test suite. While working, use the fast tier (`tools\test.ps1 area HoleSim`).

## The mockups

Live canvas: https://claude.ai/artifact/QQ4VNEi6n5iHzRx9xhUEmU

| Artboard | Shows |
|---|---|
| `mockup/strategy-tab.dc.html` | The Strategy tab: the yardage-style map with play left to right, the verdict, the ledger with Double+ and Bogey+, the risk–reward chart, the evidence card, the robustness grid. Interactive: the pin buttons and the Pricing toggle work |
| `mockup/strategy-sheet.dc.html` | The strategy sheet at Letter landscape. Power from T4 and Normal from T3, 80% landing zones, aim-cost arcs, deep green decision discs, pin cards, the wind-shift footer line |

The `.dc.html` files are canvas components: they need the canvas runtime (`support.js`) and won't open on their own. Use them as layout and markup references, and open the link to see them working.

**Every number in the mockups is illustrative.** The example par 4 isn't a course file, and its figures were shaped to show behaviour, not computed. Keep them out of code, tests, fixtures and docs. Documented figures must come from real runs.

## Facts checked against the repo during design

These were checked against the code, so the plan can rely on them. Re-verify each as you go:
- `GeometryRun.Run` values every drive finish as `baseline.ExpectedStrokes(lie, distance)`. So today's Lines tee grading gives no credit for angle. This is the reason for E2.
- `SecondShot.Value` already does the position-aware valuation that E1 makes shared.
- `HoleSummary.Scores` holds each play-out's score in draw order, which is enough for blow-up share and paired line differences.
- `VarietyGolfer.TeesUp` sets Normal one tee forward and Power on the back tee (D10, and the tab's Normal column).
- The course format allows 1–4 pins per hole (`docs/course-format/pga2k25-course-format.md`), which is what D9 relies on.
- `YardagePageRenderer` draws on a 4.25 × 11 in portrait page at 100 units/in. Its map code is what stage 2 extracts into a layer.

## House rules (both stages)

- Never write `.course` files.
- Feet for heights and yards for distances.
- Any unmeasured value is a PLACEHOLDER row with a source tag and date.
- Every result and every printed figure carries its warning badges.
- Paired draws, with a 95% range on every comparison.
- Flag discrepancies. Never resolve them silently.
- At the end of each stage, write a short continuation note in `docs/`: what's built, what's open, and where the D4 calibration stands.

## Kickoff prompt to paste into Claude Code

> Read `docs/handoff/holesim-strategy/README.md`, then `DECISIONS.md`, then `01-strategy-tab.md`, and every repo file it lists under "Read first". Plan stage 1 only. The design decisions are made; don't reopen them. List only questions the code raises that the documents don't answer, then stop for my approval. Don't change code yet.

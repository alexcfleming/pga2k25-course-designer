# Strategy sheet — design prompt for Claude Code

**Repo:** `alexcfleming/pga2k25-course-designer` · **Mockup:** https://claude.ai/artifact/QQ4VNEi6n5iHzRx9xhUEmU (artboard "Strategy sheet") · **Depends on:** `01-strategy-tab.md`, engine items E1–E3 (through-the-hole pricing and per-line play-outs) · **Date:** 9 Dec 2026

Plan first. The design decisions are already made (section 9 and `DECISIONS.md`); don't reopen them. List only questions the code raises that these documents don't answer, and wait for approval before you change code.

---

## 1. Governing idea

A one-page print product per hole. Take the yardage book page, turn it sideways so play runs left to right, and lay the hole simulator's strategy over it. One visual should answer two questions:

1. **Off the tee, for a Normal and a Power Drive player:** where does each land, which aims are cheap or costly, and what does each decision trade?
2. **For the approach:** which angle into each pin is best, what the wrong side costs, and therefore which side of the fairway each player should be on.

The yardage book supplies the ground truth (surfaces, relief, arcs, hazard numbers, widths). The simulator supplies the strategy. Nothing on the sheet is drawn from free text. Every mark comes from a `HoleAnalysis` field or a simulator result.

## 2. Read first

- `docs/yardage-book.md` and `src/Pga2K25.YardageBook/*` (`HoleAnalysis`, `YardagePageRenderer`, `Relief`, `GreenCardRect` placement scoring).
- `docs/hole-simulator.md`, especially Drive, Approach maps (heat, angles, leave), Lines and the Session record.
- `src/Pga2K25.HoleSim/GeometryRun.cs`, `ApproachMap.cs`, `LineGrading.cs`, `HolePlay.cs`.
- `01-strategy-tab.md`, for E1–E3 and the shot-type classifier.
- `src/Pga2K25.Maps/MapProjection.cs`, for rotation and projection.

## 3. Non-goals

- The yardage book's own output doesn't change. Its PDF and PNGs must stay identical; add a regression test.
- No new physics. The sheet only draws results the simulator already produces once E1–E3 exist.
- Never write `.course` files.

## 4. Where it lives

- **Built from the Hole design simulator section**, per hole, with a **Build strategy sheet** action under Hole › Strategy. It ignores the bar's tee and player: it always runs Power from the back tee and Normal one tee forward (D10). Setup (read-back and assumptions) must be confirmed for both of those tees, and the sheet says which weren't.
- **Printed warnings.** The sheet carries the same warnings as the results it draws: the PLACEHOLDER physics badge, unverified contours and terrain, and the geometry-only label when that applies. They print in the header. A sheet built with unconfirmed setup says so on the page.
- **Output:** `<products>/Hole Sim/HNN strategy sheet.pdf` (vector), plus an optional 300 dpi PNG.
- **CLI:** `pga2k25 holesim <file.course> --hole N --strategy-sheet <file.pdf> [--png] [--wind ...]`. Like the rest of `holesim`, it runs on flat ground with the shipped defaults, and the sheet says so.
- **Per hole only (D8, decided).** There is no course workbook or batch build.

## 5. Page and layout

- **Letter landscape, 11 × 8.5 in.** Use 100 units/in to match the yardage book (1100 × 850). Margins are 0.4 in or more.
- **Clubhouse look**, from `YardagePageRenderer`'s palette:
  - Paper `#ffffff`, ground `#faf9f5`, the turf fills, Gold `#b07d2b`, DeepGreen `#23402f`, Ink `#23302a`.
  - Archivo with the same fallback chain.
  - Nothing smaller than 9 pt, and strokes of 1 px or more.
  - The sheet must read in grayscale: tell players apart by line style (Power solid, Normal dashed), not colour alone.

| Region | Approx. share | Contents |
|---|---|---|
| Header | 5% | Gold rule, course name in spaced caps (or the logo lockup), "Hole N · Par · yards · Strategy sheet", north arrow, warning badges |
| Map strip | 42% | The yardage-book map turned sideways, with the strategy overlays (section 6) |
| Pin cards | 31% | One card per pin, every pin (D9) |
| Footer | 8% | Par disc, player key, band key, how-to-read line, hole number ring, credit and Studio note |

## 6. The map strip

### 6a. Reuse the yardage map, rotated

- Extract the map-drawing part of `YardagePageRenderer` into a layer, for example `YardageMapLayer.Draw(canvas, analysis, targetRect, orientation)`.
  - `orientation` is `PlayUp` (today's page) or `PlayRight` (this sheet).
  - The layer draws: surfaces, ownership fading, water and walls, out of bounds, vegetation and rock masses, relief, distance arcs, hazard carry numbers, widths, spot heights, aim points and green depth.
- The yardage page calls the layer with `PlayUp`, and its output must not change.
- With `PlayRight`, the projection's rotation turns 90° clockwise:
  - The north arrow takes the real bearing.
  - Labels stay upright.
  - Green-centred arc labels move to the top edge, and back-tee arc labels to the bottom edge.
  - Width tags turn to read across play.
- **Keep these yardage elements on the sheet:** surfaces, relief, hazard numbers (dark from the tee, gold to the green), green arcs every 25 yds, widths at the design stations, aim points.
- **Drop these to reduce clutter:** spot heights and back-tee arcs. Each can come back as an option (`StrategySheetOptions`).

### 6b. Tee-shot overlays (both players)

| Element | Source | Drawing |
|---|---|---|
| Best line | `LineGrading` through-the-hole tee grade, best candidate per player | Tee to median landing. Power solid, Normal dashed |
| Landing zone | That candidate's kept finishes | Smoothed 80% density contour, ellipse fallback (D12), light tint |
| **Aim-cost arc** | Every aim in the sweep (60 L to 60 R), per player | An arc centred on the tee at that player's median total distance, cut into segments per aim and coloured by `LineBand` |
| Carry callouts | `HoleAnalysis` hazard numbers on the best line | The number the decision depends on, e.g. "322" at the far edge the Power line carries |

Band colours must step in lightness as well as hue: Best `#23402f`, Good `#6f9a5a`, Questionable `#d4a640`, Costly `#c06a32`, Big mistake `#7a3a1c`.

### 6c. Approach positioning

- **Approach legs:** from each player's median landing to every pin, as thin lines in the player's style.
- **Pin-side zones:** from each pin's approach heat map, find the fairway spots that beat their own 10-yd band by `sheet.sideZoneMin` or more. Pins whose zones overlap by `sheet.sideZoneMerge` or more share one zone. Draw each zone as a light tint with a label ("Pins 3·4 side"). Pins with no zone (angle doesn't matter) get none, and their card says so.

### 6d. Decision highlights (numbered deep green discs plus callout text; D13)

Generate the candidate decisions from the results, rank them by strokes at stake, and keep the top 4:

| Kind | Fires when | Template |
|---|---|---|
| Carry | A player's best line carries a hazard | "{Player} carries the {hazard}’s far edge ({yds}) aiming {aim}. That buys the angle for pins {list}." |
| Can’t carry | The other player's carry line isn't viable for them | "{Player} can’t carry it. Its best aim is {aim}, into the widest fairway ({width} at {station})." |
| Side zone | A pin-side zone is worth `sheet.sideZoneMin` or more | "The {where} is the place to be for pins {list}. {Consequence}." |
| Green guard | A pin's wrong-side cost is 0.10 or more and a hazard lies on that line | "Pin {n} sits behind the {hazard}. From the {side}, you carry the sand to reach it." |

- Place the callout boxes with the same least-cover scoring the 3D green card uses (`GreenCardRect`), so they never hide numbers, lines or landing clouds.
- When nothing clears the threshold, print "No decision worth more than 0.05 off the tee": a strategy-free hole is itself a finding.

## 7. Pin cards

One card per pin, 1–4 per hole (D9). Each card draws:

- **Header:** pin number and a position name. Derive the name from the pin's position relative to the green centre (front/back × left/right/centre, using `GreenSizes` thresholds), never from free text.
- **Shot types:** tee and approach, from the classifier, under through-the-hole pricing. Show at most two labels each (`01-strategy-tab.md`, D5).
- **Green:** the green outline and the greenside hazards near that pin, drawn larger, with play running left to right.
- **Angle spokes:** `ApproachMaps.Angles` from 150 yds, every 15° out to ±45° (extend to ±75° when the page has room). The ideal spoke is in ink; the others are coloured by cost against the ideal and labelled with it at the end.
- **Three lines of text:**
  1. The best direction, in words.
  2. The wrong side's cost.
  3. Each player's line and penalty, e.g. "Power A (heroic) · Normal +0.12", where Normal's penalty is the extra strokes from its reachable best landing against Power's for that pin.

On a par 3, the cards show the tee-shot angles from each tee instead (as in `TeeShots`). The map strip shows the tee-shot aim arc in place of the drive arcs.

On a par 5, add a small go/lay-up mark at each player's second-shot spot, from `SecondShot.Plan`.

## 8. Data and code

- Add `StrategySheetData`, built once, which the renderer only reads. It holds:
  - the `HoleAnalysis`
  - per player: the tee grade, the best line and its samples
  - per pin: the heat-map side zones, the angle options, the shot types and the player penalties
  - the decisions and the warnings
- Use the Strategy tab's cache, keyed the same way. When the tab has already run, building the sheet re-runs nothing.
- Add the renderer: `StrategySheetRenderer` in a new project `Pga2K25.StrategySheet`, referencing YardageBook and HoleSim. Check this against the solution's dependency direction first and propose an alternative if it's wrong.
- Add a **Sheet** group to `assumptions.json`, all PLACEHOLDER and dated 2026-12-09. Calibrate them in the same stop-and-show step as the Strategy thresholds (`01-strategy-tab.md`, D4):
  - `sheet.sideZoneMin` 0.05 strokes
  - `sheet.sideZoneMerge` 50%
  - `sheet.decisionMin` 0.05 strokes
  - `sheet.windShiftMin` 15 yd
  - `sheet.zoneMinSamples` 150 finishes

## 9. Decisions (all decided 9 Dec 2026; see DECISIONS.md)

- **D7. Decided (9 Dec 2026): Letter landscape, 11 × 8.5 in, one page per hole, as in the mockup.** The 11 × 4.25 in strip is out of scope.
- **D8. Decided (9 Dec 2026): per-hole sheets only.** No workbook, no Assemble action and no course-wide build in this stage.
- **D9. Decided (9 Dec 2026): every pin gets a card.** The course format spec allows 1–4 pins per hole (`docs/course-format/pga2k25-course-format.md`), so the row never holds more than four. With fewer pins, the cards widen to share the row, with a maximum card width of 3.5 in. The green and spokes scale with the card, but the text size doesn't. A pin where angle hardly matters keeps its card and says so: "Angle hardly matters (≤ 0.06)". If a file ever has more than four pins, stop and flag it rather than shrinking the cards.
- **D10. Decided (9 Dec 2026): always Power Drive and Normal, using the Shot variety card's tee convention.** Power plays from the back tee and Normal one tee forward (`VarietyGolfer.TeesUp`; read it from there, don't copy the number). The map draws both tee origins, each with its own label, and each player's aim-cost arc is centred on that player's tee. The header states both, e.g. "Power · T4 · Normal · T3". On a hole with one tee, both play from it, and the header says so. Card penalty lines compare each player from their own tee.
- **D11. Decided (9 Dec 2026): the sheet is built in calm by default, with an optional wind version and a printed wind-shift note.**
  - **Default:** calm, written to `HNN strategy sheet.pdf`.
  - **Build wind version:** uses the prevailing wind from `Place.json`, or any wind set the game's way. It writes `HNN strategy sheet (<wind label>).pdf`, and the header prints the wind label in large type in its own badge. A course with no wind rose offers only a wind set by hand.
  - **Wind-shift note on the calm sheet:** when the course has a wind rose, run each player's tee grade once more in the prevailing wind. If a best aim moves by `sheet.windShiftMin` (15 yd, PLACEHOLDER) or more, print one footer line, e.g. "In the prevailing wind (from NW 14 mph), Power's best aim moves to 40 L". Use the label convention from the docs, "from…" for rose winds and "toward…" for winds set the game's way.
- **D12. Decided (9 Dec 2026): landing zones are a smoothed 80% density contour on both the sheet and the Strategy tab.**
  - **How:** take the line's finishes (not its landings), build a smoothed density grid, and trace the smallest region holding 80% of them. Reuse the yardage book's rasterise–close–smooth–trace merge, simplified with Douglas–Peucker as `MapProjection.AddPolyline` already does.
  - **Fallback:** when the line keeps fewer than `sheet.zoneMinSamples` (150, PLACEHOLDER) finishes, draw a 10th–90th percentile ellipse instead and mark it as an ellipse in the legend.
  - **Shared code:** put it in one place, e.g. `LandingZone.Contour`, used by `StrategyMapRenderer` and `StrategySheetRenderer`, so the two products always draw the same shape.
  - The kept-samples cap (`RunSettings.KeepPoints`) must be at least the fallback threshold for every line drawn. Check it and flag it if it isn't.
- **D13. Decided (9 Dec 2026): decision markers are deep green (`#23402f`) discs with white numerals.** The callout boxes number to match, with a deep green numeral and ink text. Gold stays reserved for yardages, the line of play and the page accents, as in the yardage book. No new colour is added to the palette.

## 10. Tests

- **Yardage regression:** `PlayUp` output from the extracted layer is pixel-identical to today's yardage page on Cassimbo hole 3.
- **Rotation:** with `PlayRight`, the tee is left of the green, the north arrow matches the bearing ±1°, and labels are upright.
- **Numbers match the source:** every number on the sheet equals the `StrategySheetData` field it came from (check through the JSON dump).
- **No collisions:** decision boxes, labels and cards don't overlap. Reuse the yardage book's label collision checks.
- **Determinism:** the same seed gives the same PDF bytes, apart from the timestamp.
- **Fixtures:**
  - a flat open hole: no side zones, plus the "no decision worth…" line
  - the diagonal-bunker fixture from the Strategy tab tests: Power carry decision, Normal can't-carry decision, and a pins 3·4 side zone
- Run the fast tier while working and the full suite before committing.

## 11. Docs

- Add `docs/strategy-sheet.md` in the house voice: what it shows, how to read it, its limits and its assumption rows.
- Link it from the README and from `hole-simulator.md`.
- Use figures from real runs only (Pilolcura 8, Cassimbo 3). The mockup's numbers are illustrative and must not appear in code, tests or docs.

## House rules

- Feet for heights and yards for distances, always.
- Flag discrepancies. Never resolve them silently.
- Any unmeasured value is PLACEHOLDER.
- Every printed figure carries its warnings.
- End the session with a short continuation note in `docs/`.

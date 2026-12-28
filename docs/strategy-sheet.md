# Strategy sheet (5.3)

One Letter-landscape page per hole that says how to play it. Two players are shown: **Power Drive** from the back tee and **Normal** one tee forward, at every pin. The map is the yardage book's, turned so play runs left to right, with each player's landing zone and aim costs, up to four numbered decisions, and a card for each pin's best angle in. The sheet is built from the [hole simulator's Strategy](hole-simulator.md#strategy-53) results, so its numbers are the simulator's.

Every number on the sheet is a difference in **expected strokes to hole out**, the same scale as strokes gained. Numbers are shown as costs: `+0.12` means 0.12 strokes worse on average than the best choice it's compared with.

## Building it

- **Studio:** Hole › Strategy › **Build strategy sheet** writes `<products>/Hole Sim/HNN strategy sheet.pdf`. **Build wind version** writes `HNN strategy sheet (<wind>).pdf` in the bar's wind or, with a calm bar, the course's prevailing wind. The sheet ignores the bar's tee and player. It reuses the Strategy tab's grades when they match the save and assumptions, so it's quicker after **Grade every condition**. A calm sheet also writes the hole's tee-shot types to `Hole Sim/strategy types.json`, which the [Shot variety card](course-cards.md#shot-variety-card) reads.
- **Pin cards in the simulator:** the Approach map step draws the same cards above each pin's heat map (see [Approach maps](hole-simulator.md#approach-maps-stage-4c)).
- **Built sheets:** the **Built sheets** button beside them lists every hole with a sheet in `Hole Sim` ("4 of 18 holes have a sheet"), calm and wind versions, each with when it was built and an **Open PDF** button. A Fried Egg sheet has its own row under the sheet it was built with, also with when it was built and an **Open PDF** button. A sheet written before the course's last save is marked, since that hole may have changed. **Open folder** opens `Hole Sim`. The list is read again each time it opens and after each build.
- **CLI:** `pga2k25 holesim <file.course> --hole N --strategy-sheet sheet.pdf [--sheet-png] [--sheet-json sheet.json] [--wind …] [--place <products folder>]`. `--sheet-png` writes a picture next to the PDF, and `--sheet-json` writes every printed number with the field it came from. With `--place`, the calm sheet gets the prevailing-wind note. The CLI runs on flat ground outside the green.
- A sheet takes about two minutes for a four-pin hole from cold. More than four pins stops with a message, rather than shrinking the cards.

## Reading the page

- **Header:** course, hole, par and length, the two players and tees, and the wind. Badges list what the results rest on: unconfirmed assumptions, PLACEHOLDER rows, terrain, and any tee whose read-back isn't confirmed.
- **Map:**
  - **Sticks:** each player's stick runs from its tee to the middle of its landing zone (the median across and along). Power is solid and Normal dashed.
  - **Landing zones:** the smallest area holding 80% of the drives. With fewer than `sheet.zoneMinSamples` drives it falls back to an ellipse, dashed.
  - **Aim arc:** every aim tried, coloured by its cost against the best aim averaged over the pins (Best, Good, Questionable, Costly, Big mistake), using the cheapest club for each aim.
  - **Side zones:** tinted fairway where the approach to one or more pins plays better than the rest of the fairway at the same distance, labelled with the pins.
  - **Go marks:** on a par 5, where each player should go for the green in two.
  - **Decisions:** numbered discs on the map, each with a callout box. A carry's disc shows the far-edge yardage.
- **Pin cards:** one per pin.
  - The pin's name: front or back, and left, right or centre.
  - The shot types a rule classified. A shot with no type is left off, and Normal's types are shown only when they differ from Power's.
  - The green with spokes for each approach angle, coloured by cost against the best angle. When the spread across angles is 0.06 or less, the card says the angle hardly matters.
  - The worst cost from the wrong side.
  - Power's line and Normal's position penalty. This is Normal's landing spot against Power's on the same pin's approach map, with distance taken out, so it measures position only.
- **Footer:** par, the player key with each player's best club and aim, the band key, how to read the sheet, the wind-shift note and the seed.

## Decisions

Each kind of decision is priced in strokes. The sheet keeps those worth at least `sheet.decisionMin`, dearest first, at most four. With none, it prints "No decision worth more than 0.10 off the tee".

| Kind | Example | What it's worth |
|---|---|---|
| Carry | "Power carries the bunker’s far edge (278) aiming at the aim marker." | The best play against the best lay-up: a play whose line touches no hazard, landing included. A drive finishing in the sand isn't a lay-up. With no lay-up to compare, there's no carry decision |
| Short end | "Normal takes the short end, carrying its far edge (269) aiming 20 left." | When the other player carries the same hazard further, as on a diagonal. Priced against the player's own best lay-up |
| Can't carry | "Normal can’t carry it. Its best aim is …, into the widest fairway (…)." | When the player crosses nothing and can't take the other's carry. Priced against its cheapest play that carries the hazard anywhere |
| Side zone | "The middle of the fairway, 61–91 yds out, is the place to be for pins 2·3·4." | How much easier the zone plays than the rest of the fairway at the same distance, averaged over its spots |
| Green guard | "Pin 1 sits behind the bunker. From the right, you carry the sand to reach it." | The wrong side's cost, when it's at least 0.10 and a hazard sits on that line 3–40 yds out from the pin |

**Side zones in detail.**
- A fairway spot 60 yds or more from a pin joins that pin's zone when it beats its own 10-yd distance band by `sheet.sideZoneMin`.
- Pins share a zone only when each pin's zone overlaps every other pin's already in it by `sheet.sideZoneMerge` of the smaller zone, so one broad zone can't chain the rest together.
- The side word compares the zone's average position with the band averages, within 5 yds counting as the middle.

## Thresholds

The **Sheet** group on the assumption sheet. All five are PLACEHOLDER until confirmed.

| Row | Value | Used for |
|---|---|---|
| `sheet.sideZoneMin` | 0.10 strokes | A spot joins a side zone. Raised from 0.05 at the calibration stop: on a flat hole with no hazards, sampling noise alone reached 0.065 |
| `sheet.sideZoneMerge` | 50% | Pins share a side zone |
| `sheet.decisionMin` | 0.10 strokes | A decision is printed. Raised from 0.05 with the row above |
| `sheet.windShiftMin` | 15 yd | The calm sheet's prevailing-wind note |
| `sheet.zoneMinSamples` | 150 drives | A landing zone is drawn as a contour, not an ellipse |

## Examples

CLI runs, calm, flat ground outside the green, the shipped assumptions (most of them PLACEHOLDER), seed 7.

**Cassimbo hole 3** (par 5, 537 yds; Power from T4, Normal from T3), 2 min 16 s:
- Decisions:
  1. The middle of the fairway, 61–91 yds out, is the place to be for pins 2·3·4 (0.26).
  2. The same for pin 1, 71–143 yds out (0.20).
  3. Normal carries the scrub’s far edge (260) aiming 60 left (0.14).
- Power's best is the driver 25 left. Normal's best is the driver 60 left, at the edge of the aim sweep.
- Normal's position penalty is 0.01 or less at every pin.

**Nodens Estate hole 3** (par 5, 570 yds; Power from T3, Normal from T2), 2 min 1 s:
- Decisions:
  1. Pin 1 sits behind the bunker; from the right you carry the sand (0.41).
  2. The middle of the fairway, 62–101 yds out, for pin 4 (0.25).
  3. The middle of the fairway, 62–209 yds out, for pins 1·2·3 (0.23).
  4. Pin 2 sits behind the bunker; from the left you carry it (0.19).
- Pin 3's card says the angle hardly matters.
- In the prevailing wind (from SW 11 mph), Power’s best aim moves to 10 right and Normal’s to 5 right.

## Limits

- **Side zones read "middle".** Most zones so far say "the middle of the fairway", because each spot is compared with every fairway spot at its distance, including those along the rough edge.
- **Par 3 maps** show the landing zones but no aim arc.
- **The wind version** runs in a single wind. The tab's eight-direction sweep isn't on the sheet.
- **Same bytes:** two builds with the same date give the same PDF bytes. A Studio build stamps the time it was made.

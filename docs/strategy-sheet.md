# Strategy sheet (5.3)

What a hole asks off the tee and into the green, drawn three ways from one set of results:

- **Strategy sheet:** one Letter-landscape page with the hole's map, every tee shot compared as bars, the green, and what each direction in costs each pin.
- **Fried Egg sheet:** a quieter page on a yard grid, with handwritten notes beside what they speak of and lines for your own notes. Inspired by Fried Egg Golf and Meh Shots.
- **3D pictures:** three or four tall pictures from the 3D view, with the lines and notes drawn on. Inspired by Meh Shots.

All three show the same two plans. **A** is the best play for **Power Drive** from the back tee, and **B** is the next best play that is really different. **N** is the **Normal** player's best, one tee forward. Letters are plans; numbers are always pins. The results are the [hole simulator's Strategy](hole-simulator.md#strategy-53) results, so the numbers are the simulator's.

Costs are differences in **expected strokes to hole out**, the same scale as strokes gained: `+0.12` means 0.12 strokes worse on average than the best choice it's compared with.

## Building it

- **Studio:** Hole › Sheets and film › **Build strategy sheet** writes `<products>/Hole Sim/HNN strategy sheet.pdf`. **Build wind version** writes `HNN strategy sheet (<wind>).pdf` in the bar's wind or, with a calm bar, the course's prevailing wind. The sheet ignores the bar's tee and player. **Also the Fried Egg sheet** (ticked to start with) and **Also the 3D pictures** (not ticked) write the other two beside it: `HNN strategy sheet - Fried Egg.pdf` and the folder `HNN strategy pictures`. They show in a row when they're done, and a click opens one large. They are drawn last, by Studio's built-in browser out of sight, so if they can't be made the PDFs are already saved and the status line says why. It reuses the Strategy tab's grades when they match the save and assumptions, so it's quicker after **Grade every pin and wind**. A calm sheet also writes the hole's tee-shot types to `Hole Sim/strategy types.json`, which the [Shot variety card](course-cards.md#shot-variety-card) reads.
- **Pin cards in the simulator:** the Approach map step draws a card for each pin above its heat map (see [Approach maps](hole-simulator.md#approach-maps-stage-4c)).
- **Built sheets:** the **Built sheets** button beside them lists every hole with a sheet in `Hole Sim` ("4 of 18 holes have a sheet"), calm and wind versions, each with when it was built and an **Open PDF** button. A Fried Egg sheet has its own row under the sheet it was built with, also with when it was built and an **Open PDF** button. A 3D picture set has a row too, with **Open pictures**, which opens its folder. A sheet written before the course's last save is marked, since that hole may have changed. **Open folder** opens `Hole Sim`. The list is read again each time it opens and after each build.
- **CLI:** `pga2k25 holesim <file.course> --hole N --strategy-sheet sheet.pdf [--sheet-png] [--sheet-json sheet.json] [--fe-sheet fe.pdf] [--strategy-pictures <folder>] [--wind …] [--place <products folder>]`. `--sheet-png` writes a picture next to the PDF, and `--sheet-json` writes every printed number with the field it came from. With `--place`, the calm sheet gets the prevailing-wind note. The CLI runs on flat ground outside the green. The pictures need Microsoft Edge; on a machine without it, set `PGA2K25_BROWSER` to another Chromium browser's program (and `PGA2K25_BROWSER_ARGS` for its options).
- A sheet takes about two minutes for a four-pin hole from cold. More than four pins stops with a message, rather than shrinking the page.

## The plans

- **Plan A** is the club and aim with the lowest expected score, averaged over the pins. When two aims score within 0.01 strokes, the one that finds at least 5 in 100 fewer balls into sand, water or scrub is taken, and the other's share is told: "9% find sand (5 right: 22%, same score)".
- **Plan B** is the cheapest play that finishes at least 20 yds shorter or longer than A, no more than 0.50 strokes behind, and that offers something for it: next to no cost, or fewer balls in trouble, or more on the fairway. When nothing is, there is no B.
- The names say what the plan does: **Go for it**, **Drive it long** or **Lay back**. A par 5 adds the second shot after A: go for the green, or lay up.
- On a **par 3**, A is the green and B is the side to miss on: the easiest place to get down from.

## The notes

Short notes point at the ground they speak of. Each comes from a measurement and appears only when its rule is met; the most useful are kept, at most six on a page and four on a picture.

| Note | Shown when |
|---|---|
| Ground up or down to the green | The green is 10 ft or more above or below the tee, or the ground dips or rises 10 ft or more on the way |
| Fairway falls left or right | It leans 2.5% or more the same way over a stretch. "Shape it right to left to hold it" is a rule of thumb from the slope, not a simulated shot |
| Ground cuts in, fairway narrows, two fairways | One edge steps in 10 yds or more, or the fairway plan A plays to is pinched, or it splits |
| Bunkers, scrub, water, trees | They're beside the line of play or the green. A bunker note adds how often plan A finds it, or what a small change of aim would cost |
| Long, right or short falls away | The ground just off the green drops 3 ft or more in 10 yds round at least half of that side |
| High bank | The ground just off the green rises 3 ft or more in 15 yds round at least half of that side |
| Best fairway for pins … | A side zone: see below |

Small arrows on the fairway and round the green point downhill.

## Reading the strategy sheet

- **Header:** course, hole, name, par, length and wind. "Some settings are estimates" shows while any assumption behind the numbers isn't confirmed.
- **Map:** the yardage book's map turned so play runs left to right. Each line runs from its tee to the middle of its landing zone. The dashed shape holds 80% of the shots; with fewer than `sheet.zoneMinSamples` shots it falls back to an ellipse.
- **Tee shots compared:** each club's best aim for each player as a bar of where the balls finish, the yards it leaves, and its cost against that player's best. On a par 3 there's a bar for each pin.
- **The green:** seen from the way in, with its pins, its run-off arrows and, when the pins that care agree on a side, an arrow for the best way in.
- **Coming in:** a row for each pin, from 45° left to 45° right at 150 yds, coloured by what each direction costs, and what it comes to in words.
- **Along the bottom:** what the comparison comes down to, and the dearest decisions (below). A calm sheet adds the prevailing-wind note.

## The 3D pictures

A par 4 has a picture for each plan, the shot in and the green from above. A par 3 has the tee, the green and above; a par 5 has the second shot. Each is a 1080 × 1350 JPEG. The lines follow the shot's height as the 3D view draws it, and the dashed shape and arrows lie on the ground. Building the set again replaces its own pictures and leaves anything else in the folder alone.

## Decisions

Each kind of decision is priced in strokes. The sheet keeps those worth at least `sheet.decisionMin`, dearest first, at most four, and prints the two dearest that the plans and notes don't already tell. `--sheet-json` has them all.

| Kind | Example | What it's worth |
|---|---|---|
| Carry | "Power carries the bunker’s far edge (278) aiming at the aim marker." | The best play against the best lay-up: a play whose line touches no hazard, landing included. A drive finishing in the sand isn't a lay-up. With no lay-up to compare, there's no carry decision |
| Short end | "Normal takes the short end, carrying its far edge (269) aiming 20 left." | When the other player carries the same hazard further, as on a diagonal. Priced against the player's own best lay-up |
| Can't carry | "Normal can’t carry it. Its best aim is …, into the widest fairway (…)." | When the player crosses nothing and can't take the other's carry. Priced against its cheapest play that carries the hazard anywhere |
| Side zone | "The middle of the fairway, 61–91 yds out, is the place to be for pins 2·3·4." | How much easier the zone plays than the rest of the fairway at the same distance, averaged over its spots |
| Green guard | "Pin 1 sits behind the bunker. From the right, you carry the sand to reach it." | The wrong side's cost, when it's at least 0.10 and a hazard sits on that line 3–40 yds out from the pin |

**Side zones in detail.**
- Only the hole's own fairway counts, short of its green, and a spot is compared only with other fairway. Until 8.4.0 another hole's fairway behind or beside the green could be called the place to be.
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

**Blackwolf Lenz Heights hole 10** (par 4, 350 yds):
- **A, Go for it:** driver 5 left of the aim marker, stopping near 324, just short of the green. 9% find sand; 5 right scores the same but finds it 22% of the time.
- **B, Lay back:** 3-wood 25 right, stopping near 285, short of every bunker, leaving about 72 yds. It costs 0.06.
- Notes: five bunkers short right, the run-off long, right and short, rough ground cutting in from the left, and the whole fairway falling left to right.

**Nodens Estate hole 1** (par 4, 467 yds):
- **A, Drive it long:** driver 5 left, stopping near 353, 16% in sand, leaving about 106 yds.
- **B, Lay back:** 3-wood 10 left, stopping near 291, 5% in sand, leaving about 164 yds. It costs 0.29.
- Pin 1 sits behind the scrub from the left (0.15).

## Limits

- **Notes are measured, not judged.** They don't know what you meant by a feature, only where it is and what it does to the shots tried.
- **Two builds of the 3D pictures** can differ by a shade between computers, since each one's graphics card draws them.
- **The wind version** runs in a single wind. The tab's eight-direction sweep isn't on the sheet.
- **Same bytes:** two builds with the same date give the same PDF bytes. A Studio build stamps the time it was made.

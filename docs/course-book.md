# Course book

A plain-text course book for the whole course, and the hole facts it's built from as JSON, added in 5.6. The book is Markdown, meant as a context file for writing sessions (hole descriptions, a course guide, release notes); the JSON is for products that want the same numbers. Read-only like everything else: it reads the course file and the course's output folder, and writes two files beside the other products.

```
pga2k25 coursebook <file.course> [-o <dir>] [--credit "NAME"] [--tee N]
```

Output: `<course> - Course Book.md` and `<course> - Hole Facts.json`. Studio builds both from **Products → Course book**, with the designer credit from Settings and the notes written out for the tee picked in **Notes for** at the top of the page (6.1.0; the back tee to start with, saved per course, and "Build again" applies it); the viewer shows the book's text, with **Open course book** and **Show in folder**. `--tee N` writes the notes out for tee set N (1 is the shortest).

## What's in the book

- **Course:** name, designer credit, par, number of holes, the Place card's place lines, description and **About the course** paragraph.
- **Scorecard:** a row of card yards for every tee set (shortest first, the Holes card's tee names), out, in and total, then par; the hole names under it when any are set.
- **Each hole:** name, par, back-tee yards and the Holes card's template; then its facts (below), the designer's notes for the chosen tee, the Holes card's green notes, and the Strategy tab's verdicts (from `Hole Sim/strategy types.json`, each pin and condition's tee-shot type, flag and next-shot type) when they were made on this save, else "not analysed on this save".
- **Data-quality notes:** everything the book couldn't measure or measured a fallback way, every notes sentence left out on a tee, unreadable note tokens, hazards behind a tee, and pars longer than the shortest of the par above. Each says what and why; nothing is changed or filled in.

## Hole facts

Worked out from the same per-hole reading as the yardage book (`HoleFacts.From`, on `HoleAnalysis`), so the hole's own shapes only: another hole's fairway, bunkers or water near the line are left out, as the yardage book fades them. Distances are yards along the line of play from the back tee (back tee → aim points → green), heights feet.

| Fact | How |
|---|---|
| Tees | Each tee set's card yards and how far forward of the back tee it sits along the line |
| Elevation | Each tee's climb or fall to the green centre: "climbs 20 feet", "falls 14 feet", "level" under 4 ft. The low and high point along the line, against the back tee |
| Profile | Height every 2 yds along the line against the back tee (`profile` in the JSON). Since 6.1.0 the same heights draw the profile graphs on yardage book pages and Fried Egg and Field Guide plates (`HoleProfile`) |
| Fairway | Where the hole's own fairway starts on the line; widths at 150, 200, 250, 300 and 350 yds with each edge's side of the line (measured as the yardage book measures them, to the game's edge about 1 m past the spline); the narrowest and widest point, every 5 yds from 100 (or the start) to 60 short of the green |
| Hazards | Every bunker or water body within 40 yds of the line: its side (left, right or crossing the line), where it starts and ends along the line, and how near the line it comes. Pieces of one kind closer than 10 yds join into a chain |
| Carries | From each tee, the yards to clear every hazard that crosses the line ahead of it (not within 10 yds of the green's end of the line) |
| Behind | For each tee, any hazard near the line that ends within 10 yds of it or behind it |
| Green | Depth along the line of play, width across it, and the bunkers within 10 yds of its edge with their sides (front, back, left, right and between) |

Waste areas aren't a hazard kind of their own here: the course file's bunker shapes are bunkers, and water is water.

## Notes that read from every tee

The Holes card has a **Notes** box under each hole. Write distances from the back tee as `{t:255}`; each tee set reads `round5(255 − its offset)`. A sentence whose distance comes out under 10 yds from a tee (the hazard is behind it or on top of it) is left out on that tee and listed in the data-quality notes; "from {t:40} to {t:180}" with the first value behind the tee reads "from the tee to 120". A token that isn't `{t:number}` prints as written and is listed. Full stops inside numbers ("2.5 ft") don't end a sentence; line breaks keep paragraphs.

## Tests

`CourseBookTests`: notes round to 5, drop and list sentences under 10 yds, read "from the tee to", keep decimals and paragraphs and list unreadable tokens; the hole frame puts the player's right on the right and round-trips on a dogleg; Cassimbo hole 3's facts are consistent (offsets, climbs against the yardage book's tee heights, the profile, widths at the stations, hazards in order with matching sides, the green); the book and JSON are written with notes for the back tee and a dropped sentence listed, and again for the White tee; the tee choices and Studio's "Notes for" pick (back tee saved as null, a missing tee falls back to the back tee); the two readiness checks; the Studio viewer shows the book as text; the Holes card keeps the notes.

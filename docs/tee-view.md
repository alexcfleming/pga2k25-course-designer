# View from the tee

What the game's tee camera sees of a hole, before you build it. The camera sits a little above the golfer and behind the marker, so ground or trees you would look over at eye level can hide a flag. This check says which flags, how much of the green and fairway, and which hazards show, what is in the way, and what would open the view up. It also draws the view as a quick pencil sketch with soft colour under the lines.

It works on a hole you have only sketched (see [Hole sketches](hole-sketches.md)), on the ground as it is in the course file, and on a hole as built when it has no sketch.

## In Studio

**Map > Tools > View from the tee** opens its card beside the map.

1. Pick the hole, and the tee when it has more than one. Tees go by their names on the Holes card, or front and back.
2. Pick a mark and click the map: **1 to 4** are pins, **A to D** are key fairway positions. After a pin the next one is picked for you. Drag a mark to move it. With no pins of your own, the course file's are used.
3. **Draw the view from the tee.** The sheet opens over the map, and the results stay on the card. **Back to the map** puts it away.

**Camera and tree heights** holds three estimates: the camera 6 ft up and 10 ft behind the marker, and sketched trees 25 ft tall. None was measured in game, and a sketch doesn't say how tall its trees are.

Marks and heights are saved in `TeeView.json` beside the products. Pictures go in `<course> - Tee Views`: the whole sheet (`Hole_07 tee view.png`) and the drawing on its own (`Hole_07 tee sketch.png`). The course file is only read.

### Every hole on one sheet (7.9.1)

**All the holes on one sheet** draws every hole's view from the tee picked, small, in order, with the flags that show and how much of the green. It counts tees from the back, so a hole with fewer tees is seen from its front one. A red edge marks a hole where something you would want to see is hidden: a flag, a bunker, or all but 12% of the green (`HoleView.NearlyHidden`). That line is a first draft. Holes with key positions placed also show the view from each of A to D, at standing eye height. It takes about half a minute; **Stop** ends it. The sheet is saved with the other pictures (`All holes tee view.png`).

## From the command line

```bash
dotnet run --project src/Pga2K25.Cli -- teeview <file.course> --holes 7,12 [-o <output dir>] [--tee 1] [--trees 25] [--camera 6] [--back 10]
```

`--holes sheet` makes the one sheet of every hole. `--tee 1` is the shortest tee; without it the back tee is used. `--holes all` does every hole on a page of its own. Marks are read from `TeeView.json` in the output folder.

## How it works (`src/Pga2K25.TeeView`)

- **The scene** (`TeeScene`). The hole's surfaces at four cells a yard. A sketch replaces the built hole kind by kind: a sketch with greens and no water keeps the course's ponds. Over a pond, a creek or the sea the surface is the water's level, not the bed under it.
- **Two readings of the ground.** The replay as it is, and smoothed 4 m. Neither has been checked against the game's camera, so shares are given as a range across both.
- **Sight lines** (`TeeViewCheck`). A spot shows when the straight line from the camera clears the ground and the trees. A flag counts when some of its 7 ft shows. Trees count as solid from the ground up, so a view under a canopy reads as hidden. Bushes and grasses are left out; the [plant list](plant-list.md) says which plants are bushes.
- **What would open it up.** The marker is tried around the tee, within the drawn tee when there is one and within 5 yds when not. Then the check is run without the trees in the way, and the ground to lower is measured. Only changes that help are listed.
- **The drawing** (`TeeViewPencil`). Each pixel is the first ground its line of sight meets. Heights are stretched up to 2 times so a far green can be read, less on a steep short hole; the sheet says how much. Hidden flags and positions are red and dashed. A hole draws the same way every time.

## Not checked

The camera's height and distance, and either reading of the ground, against a screenshot of the game's tee camera.

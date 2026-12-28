# Plant list

What each tree and bush is drawn as. The game files some large bushes with its trees, so going by the folder alone turned them into 36 ft trees on every map and view. The plant list says what each item really is, once, and everything follows it. Nothing here changes a course file.

## In Studio

Map > Tools > **Planting** > **How a plant is drawn**. Choose a plant (the list holds the trees and bushes on this course: what the game files with its trees first, then the bushes, most used first), then:

- **It is a:** tree, large bush or small bush (under 4 ft).
- **Shape:** round-headed or conifer for a tree; rounded, spiky like gorse, or open and twiggy for a bush.
- **Height:** in feet, for the plant at size 1. A plant placed larger or smaller is scaled from it. Heights are estimates; tick **Height checked in the game** once you have measured one.
- **On this course only:** makes it an exception. Without it the change holds for every course.

**Save plant** reads the course again with the change. **Put back** undoes your own change to that plant. Products built before the change are built again next time.

## What it feeds

The 3D view and drone, the overhead playthrough, the hole simulator (only trees stop shots), the view from the tee (bushes hide nothing), scorecard maps, hole illustrations, the yardage book, the terrain map's planting and every count of trees and bushes.

## Shipped marks

| Item | Drawn as | Where |
|---|---|---|
| `Maple_Red_904` | Rounded bush, 6 ft (estimate) | Every course |
| `Oak_White_904` | Rounded bush, 6 ft (estimate) | Courses named Pilolcura only, until it is looked at in the game; a tree everywhere else |

Anything else is what its folder says. Bushes take their shape from their name: gorse, heather and the nature pack are spiky, Afghan and winter bushes twiggy, the rest rounded.

When several marks fit, the strongest wins: yours for this course, the shipped one for this course, yours for every course, the shipped one for every course.

## Buried trees

Designers bury trees: they enlarge one and sink it so that only the top shows, as filler that looks like a bush. Each plant's own height is read and set against the ground:

- Sunk less than 3 ft: drawn standing on the ground. The rebuilt ground is about that far out in places.
- Sunk 3 ft or more: drawn that much lower, so only the top shows.
- Sunk deeper than the plant is thought to be tall: 5½ ft of it still shows. Nobody buries a tree to hide all of it, so there the height estimate is what is wrong.
- A buried tree showing less than 10 ft counts as a bush: it stops no shots and maps draw it as one. The readiness list of placed objects still counts it as a tree.

A plant raised above the ground is drawn on the ground.

## How it is built

`PlantBook` (`src/Pga2K25.CourseFormat`) holds the shipped marks and reads the designer's from `plants.json` in the app's settings folder. `CourseFile.ReadModel` gives every placed object, scatter group and planted area its `Species` through it, so nothing else looks at a folder name to tell a tree from a bush. `BuriedPlants.AsPlanted` (`src/Pga2K25.GreensBook`) is the course's objects as they show: sizes from the list, buried plants cut down. Renderers read that, not `PlacedObjects`, when they draw plants.

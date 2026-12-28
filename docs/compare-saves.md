# Compare saves

What moved between two saves of a course (new in 7.9.1). **Check > Compare saves**.

1. Pick the earlier and the later save. The lists hold this course's saves in your courses folder: the same name, or a file saved on from the same course. **Add a save** takes one from anywhere else.
2. The map shows ground raised in red and lowered in blue, strongest at 8 ft or more. **What changed** lists what else is different: fairways, greens and bunkers added, taken away or reshaped, tees and greens moved, and planting.
3. The table has a row for each hole: the most raised and most lowered within 40 yds of its line, in feet, and the ground changed, in square yards. Changes under 0.5 ft are left out.
4. Pick a hole for its two pictures: from above, and the ground under its line before and after, from the back tee to the green.

**Save pictures** puts the map, and the picked hole's two pictures, in the course's output folder. Both files are only read.

The designer keeps one file per course, so an earlier save is a copy you kept, or one saved under another name.

Heights are Studio's model of the ground, not readings from the game. Both saves are modelled the same way, so a difference is more dependable than either height.

Code: `src/Pga2K25.CompareSaves` (`SaveComparison`, `SaveChanges`, `SavePictures`), `ViewModels/CompareSavesViewModel`, `Views/CompareSavesView`. Tests: `CompareSavesTests`, `StudioFiveFeaturesTests`.

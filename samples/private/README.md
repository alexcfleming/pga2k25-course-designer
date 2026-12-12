# Private samples

Course files other designers have shared for testing, kept out of the public repository (this folder is git-ignored apart from this note). Tests that use them are marked `[PrivateSampleFact("file.course")]` and are skipped when the file isn't here.

| File | From | Used for |
|---|---|---|
| `luke-normal-golf-course.course` | Luke Muscat (beta tester), "Luke Muscat's Normal Golf Course" | Water planes, walking paths, the hole 1 creek channel (`WaterTests`, `TerrainMapTests`) |
| `sangoma.course` (+ `sangoma-screenshots/`) | Scrabby, "Sangoma", with in-game shots of the ponds at holes 1–2, 4, 11 and 14 | Water planes over 103,803 stamps; 2,290 distance markers with in-game heights; stamps centred on the plot edge (`SangomaTests`) |
| `sagan-khushun-2026-10-26.course` | Alex's own Sagan-Khushun, as saved 2026-10-26 (newer than the public `samples/courses/sagan-khushun.course`) | Green 9 pin 1 crown from two small flatten dabs (`FlattenSampleTests`) |
| `devils-perch.course` | drgnslyr221 (beta tester), "M@hr C.C: Devil's Perch" (reported 2026-10-29: par 3 greens missing, pins off the green) | Par 3 aim points on the green; greens drawn as overlapping splines (`GreenOutlineTests`) |
| `sangoma-scrabby-2026-11-01.course` | Scrabby, updated Sangoma (reported 2026-11-01: dark patches on Modern Illustrated fairways, bunker complexes merged, water off, terrain map cutting green sites at margin 0). Three planes shrunk, the strip plane gone, no distance markers | Overlapping fairway splines (`ScorecardMapTests`) |
| `devils-perch-2026-10-31.course` | drgnslyr221, updated save (reported 2026-10-30: streams and ponds missing from the maps, weathering drawn as fairway) | Running-water and body-of-water paths (`WaterPathTests`); 1,203 surface-18 weathering brushes |
| `pilolcura-analysis-2026-11-02.course` | Alex's own Pilolcura Analysis, as saved 2026-11-02 (`0ey4x84zq4ef.course`) | Hole design simulator pilot, hole 8 (`HoleSimTests`) |
| `links-lowland-2026-12-08.course` | Alex's own Links Lowland, as saved 2026-12-08 with 75 measure points along its shores and at its tees | Big measured flattens that set the sea; tees and greens above it (`LinksLowlandTests`) |
| `point-defiance-2026-12-12.course` | A beta tester's "Point Defiance" (reported 2026-12-12: mulch reference outlines showing as water in the 3D view) | Closed, unfilled outlines in path slot 3 (Mulch07) drawn as rings, not water (`PathSurfaceTests`) |

Ask the file's owner for a copy; don't commit it.

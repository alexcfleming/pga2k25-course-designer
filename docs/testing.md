# Testing

The suite is one xUnit project, `tests/Pga2K25.Tests`. Every test is labelled with an **area** and, when it takes a few seconds or more, **Speed=Slow**, so you can run the part that matches the risk of a change.

## How to run it

```powershell
tools\test.ps1                 # fast: every test under 3 s, about 30 s of testing (plus the build)
tools\test.ps1 area HoleSim    # one area, slow tests included
tools\test.ps1 slow            # only the slow end-to-end tests
tools\test.ps1 full            # everything: before a commit, a push or a release
```

Or with `dotnet test` directly: `--filter "Speed!=Slow"`, `--filter "Area=Products"`, `--filter "Speed=Slow"`.

### On GitHub

Every pull request and every merge to main builds the solution and runs the whole suite on Windows (`.github/workflows/tests.yml`), split into four parts that run at the same time. A red cross on a pull request means a test failed there. Tests that need the private courses skip themselves, because those files aren't in the repository; the full run on a computer that has them still matters before a release.

A fifth part makes the strategy pictures and three short MP4s in Studio's built-in browser, in a real window, on a computer set not to let Microsoft Edge be controlled (as many company computers are). It runs the command line tool's own commands through `tests/Pga2K25.BrowserCheck`, which works on Windows only, and keeps what it made for a look.

### The 3D view page

The 3D view's page is checked separately, in a headless browser, because its camera, walk and drives replay run in the page's script and the .NET tests never run it:

```powershell
dotnet run --project src/Pga2K25.Cli -- view3d samples/courses/cassimbo.course -o $env:TEMP\v3d
node tools/check-view3d.mjs "$env:TEMP\v3d\Cassimbo - 3D View.html"
```

It needs Node 22 or later and Edge or Chrome. It drives the page on a steady 60 fps clock (so timings are exact), checks that a redirected glide keeps its speed, that a flick coasts and a stopped drag doesn't, that the walk starts, pauses and carries on with Space and ends with Esc, that the data card's yards and feet match the page's own ground while walking and flying, that a flight pauses and one hole's walk stops at its green, and that drives replay and clear, that each greens book green stays hidden from afar, shows in place at its green (lifted under 1 m) and goes when its box is unticked, that the native grass grows only near the eye and goes when its box is unticked, that every plant is drawn once, that the finished light changes the picture but not the greens book's colours, and that the wind and sea sound plays only while moving, with no console errors. It saves screenshots and `results.json` to `--out` (default `%TEMP%\view3d-check`) and exits 1 on any failure. It draws on the graphics card; `--software` draws on the processor for a machine without one, at about a second a frame. Run it after changing `view3d.html` or `look.js`.

**Picture check.** Add `--pictures` before a release that touches the look. It takes the same six views each time (the whole course, a tee, a par 3 green, a walk, a flight and a par 4 green) with the finished light off and on, checks that nothing is burnt out or lost in the dark, and writes `picture check.html`: the pairs side by side with a table to score by eye.

| Tier | When | What it covers |
|---|---|---|
| **Fast** | every change, as you work | Course decoding, strokes gained, routing, estimates, the Studio view models, assumption sheets, the session record, the readiness checks and the simulator's shot model: the logic, on small inputs. |
| **Area** | after a change in that area | All of an area's tests, slow ones included: `Core`, `HoleSim`, `Products`, `Readiness`, `Water`. |
| **Full** | before committing or pushing to main, and before a release | Everything, including whole-product builds (cards, maps, books), whole-course water traces and the private-sample checks. |

Areas:

- **Core:** course format, calibration, the Studio, sample flattening, green outlines.
- **HoleSim:** the hole design simulator and strokes gained.
- **Products:** course cards, scorecard maps, yardage and greens books, terrain map, sketches, hole notes, plantings, wind, estimates, routing test.
- **Readiness:** publish readiness and hole sheets.
- **Water:** water tracing and water in play (Luke's course, Sangoma).

## What's slow and why

The slow tests are the end-to-end ones: a whole-course water trace (Sangoma's took about a minute and a half until the replay was reworked on 13 Nov 2026, and takes a few seconds now), building every card, map or book for a course, and the simulator's play-outs on Pilolcura. They're kept because they catch the regressions the fast tests can't: product output, water in play and real-course figures. They run in the full suite.

## Keeping it quick

- **Build expensive things once per run.** `Samples` (in the test project) holds course models, the Cassimbo readiness measuring, traced water maps and the Pilolcura simulator setup, shared by every test class. They're read-only: a test that changes a course (a not-water mark, say) loads its own copy with `Samples.Fresh`.
- **Long test classes are split into nested classes**, which xUnit runs in parallel with the rest (for example `SangomaTests.NotWaterMarks`). A nested class can use its outer class's shared samples.
- **A test builds only what it checks.** Card tests that don't look at the hole notes turn off `AutoHoleNotes` and draw at low DPI.
- **Give a long test a class of its own.** xUnit runs one class's tests one after another, so a class holding several minute-long builds finishes last however many cores are free. Move each test over about 20 s into a nested class of its own (`HoleIllustrationTests.CharcoalBuild`, say), and split a slow theory into one nested class per case (`SketchTests.SaganStrip`).
- **Start the longest single tests first.** `[RunFirst]` (in `RunFirst.cs`) starts a class before the rest, so a test that can't be split, such as the whole-course difficulty run, doesn't begin late and run on alone. Keep it for the one or two longest; marking many classes only makes them crowd each other.
- **Use the fixture courses for quick product checks.** `samples/fixtures` holds small courses built to a known answer (below); a whole product builds on them in seconds.
- **Label a new test slow** (`[Trait("Speed", "Slow")]`) if it takes 3 s or more, and give a new class its `[Trait("Area", "...")]`. A test that only looks fast because another test built its shared sample first still belongs in the slow tier: run `tools\test.ps1 fast` and check nothing in it takes seconds.

## Fixture courses

`samples/fixtures` holds courses built to a known answer, listed in `fixtures.json`:

- **`clean.course`** passes every readiness check the course file can answer: 18 straight holes in rows, par 72, 7,395 yds, on ground that tilts gently across the rows.
- **One copy per readiness check** (21 of them, such as `no-green.course` or `long-walk.course`), each the clean course with one thing changed so that one check fails. `FixtureTests` checks each fails its own check, names the right holes, and that the same check passes on the clean course.
- **`features.course`**: three holes (par 4, 3 and 5) with four bunkers, a pond dug short of the par 3 green under a water plane, a filled mulch bed and an unfilled mulch outline. `FeatureCourseTests` builds the yardage book, course book and a scorecard map on it in the fast tier.

They're for testing how Studio reads a course, not for matching the game: the real courses stay for that.

## Timings (6 Nov 2026, 16 cores)

| | Before | After |
|---|---|---|
| Full suite, wall clock (with the build) | 4 m 13 s | 2 m 18 s |
| Sum of all test times | 2,187 s | 1,377 s |
| Readiness tests (one class, in sequence) | 248 s | 26 s |
| Fast tier | — | 280 tests, about 10 s |

What's left in the full run is mostly Sangoma's whole-course water traces (each one is needed: different settings, or a course with its own not-water mark), which now run side by side with everything else.

### 12 Nov 2026: back up after the measured brush model

The full run had crept to 4 m 16 s (539 tests, PGA 2K25 closed; about 7 minutes with the game running, which takes most of the CPU). Two causes, both from the measured brush model (8dabe76): each Sangoma trace got about 20% slower (now about a minute and a half alone), and `NotWaterMark_DropsTheStripBesideHole11sPond` gained two icon-model traces of its own, run one after the other in the same class as the dry-ground mark. The two traces now run side by side and the dry-ground mark has its own class (`SangomaTests.NotWaterOnDryGround`): 3 m 35 s, nothing weakened. The longest classes are now all 1½–2½ minutes of CPU on a saturated machine, so the next gain has to come from a faster terrain replay, not from moving tests around.

### 13 Nov 2026: a faster terrain replay

`TerrainReplay` was reworked to do the same arithmetic with less around it, and the output is the same to the last bit: old and new were compared cell by cell on six courses (Cassimbo, Sagan-Khushun, Berwick Coast, Sangoma, Devil's Perch, Luke's) over greens, holes, the course extent and the whole plot, with both brush models.

| | Before | After |
|---|---|---|
| Full suite, test time (544 tests, PGA 2K25 closed) | 3 m 49 s | 3 m 3 s |
| Full suite, wall clock with the build | 3 m 55 s | 3 m 8 s |
| Fast tier | — | 358 tests, 13 s |
| Sangoma's flatten shifts (once per set of terrain settings) | 50–85 s | 2 s |
| Replay of Sangoma's course extent at 0.5 m | 10.0 s | 4.4 s |
| Replay of a whole plot at 1 m (Cassimbo / Sangoma) | 0.74 s / 5.4 s | 0.26 s / 2.2 s |
| Replay of 18 greens at 0.25 m (Cassimbo / Sangoma) | 0.5 s / 3.1 s | 0.15 s / 0.7 s |
| `TerrainReplay.Smooth`, 8 m on a whole plot at 1 m | 0.65 s | 0.013 s |

What changed: the flatten shifts look up the earlier stamps near each small flatten on a grid (they used to check every earlier stamp, which is what took Sangoma a minute); each stamp's brush is sorted out once, not at every cell; a stamp only visits the cells its brush can reach; the rows are replayed in parallel bands, not one parallel loop per stamp; and the blur runs its rows in parallel. A whole Sangoma water trace at 1 m is now about 2 s of shifts and 1.4 s of replay and tracing.

### 13 Nov 2026: the hole simulator

The same day, the same treatment for the hole simulator and the shape merger its hole read depends on. Again the results are identical: a benchmark wrote every output of the old and new code (the putter and golfer fits, every putting, short-game and heat-map cell, 600 play-out scores a pin, second-shot plans, hazards, widened fairways, the smoothed terrain round each green and the merged bunker and vegetation outlines, on Pilolcura holes 3, 8 and 10, Cassimbo's bunkers and the calibration hole) and the two files, 13.6 MB each, match byte for byte.

| | Before | After |
|---|---|---|
| Full suite, test time (544 tests, PGA 2K25 closed) | 3 m 3 s | 2 m 24 s |
| Full suite, wall clock with the build | 3 m 8 s | 2 m 29 s |
| Sum of all test times | 2,304 s | 1,805 s |
| Fast tier | 358 tests, 13 s | 358 tests, 10 s |
| Reading a hole when the caller has no layers (Pilolcura 10 / 3) | 1.3 s / 1.2 s | 0.3 s / 0.05 s |
| Merging every bunker (Pilolcura / Cassimbo) | 1.5 s / 1.2 s | 0.4 s / 0.35 s |
| Fitting the putter, then each later setup | 1.2 s, 0.27 s | 0.4 s, nothing |
| Fitting the golfer | 2.9 s (40 s of CPU) | 2.0 s (28 s of CPU) |
| Approach heat map (Pilolcura 8, 420 spots) | 0.43 s | 0.17 s |
| Putting map, one pin | 0.40-0.50 s | 0.24-0.29 s |
| A whole-hole play-out again on the same pin | 0.6 s | under 0.01 s |

What changed:

- **Layers are kept per course** when `HoleModelBuilder.Build` isn't given any. They hold the whole course's merged bunkers, which every hole read used to merge again.
- **`ShapeMerger`** runs the lines of its distance transform and the rows of its blur side by side.
- **A shot context keeps each pin's heat map** (`ShotContext.HeatMap`), as it keeps putting and short-game maps, so play-outs, experiments and the second shot share one.
- **The fitted putter keeps its flat-green table**, and its sweeps run in parallel.
- **Numbered shots read their draws from a table** (`ShotDraws`) and the golfer fit makes its play-outs' draws once; each used to seed a new generator per shot or play-out, always to the same numbers.
- **The rolling ball** looks its friction up only when the ground changes, and a putt works out its per-putt figures once and skips measuring to the hole when it is plainly out of reach.
- **Tidying:** the four copies of the flood fill are `SurfaceGrid.StepsFrom`, and the three copies of the normal draw are `ShotDraws.Normal`.

The longest tests are now a mixed bag (a Sangoma not-water trace, a par 5 second shot, the Murray sketch import, product builds), each 50-80 s on a saturated machine and none of them one function's fault.

### 12 Dec 2026: long classes split

The suite had grown to 904 tests and 6 m 50 s, with most of the end of the run spent on a few classes whose minute-long builds ran one after another (`HoleIllustrationTests` alone was over 6 minutes in a row). Each test over about 20 s now has a class of its own and the two slow theories have a class per case, and the whole-course difficulty and pin-rating runs start first. Nothing a test checks changed.

| | Before | After |
|---|---|---|
| Full suite, test time (904 tests, PGA 2K25 closed) | 6 m 50 s | 5 m 15 s |
| Sum of all test times | 4,059 s | 4,612 s |

With the fixture courses added the same day (29 tests: the readiness copies and the feature course's products), the full suite is 933 tests in 5 m 36 s and the fast tier 657 tests in 34 s. The fixtures' 22 readiness reports are worked out side by side on first use: one after another they took 30 s.

The sum rises because more runs at once and each test shares the processor more; the run ends sooner because nothing waits in line behind a long class. 4,600 s of work on 16 cores is about 4 m 50 s at best, so the run is now close to the processor's limit, and the next gain has to come from less work: the longest single test is the whole-course difficulty run (about a minute alone, five in the crowd).

### 6 Nov 2026: the readiness checker

The biggest single win was in the product, not the tests: `ReadinessChecker` now skips fairway polygons a point can't be in (a bounding-box check before each containment test), which took a Cassimbo readiness run from 17 s to 0.7 s with byte-identical reports on three courses. Studio's Readiness page and the readiness record get the same speed-up. `ReadinessChecker.Prepare` also measures a course once for runs with different limits.

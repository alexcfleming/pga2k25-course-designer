# Overhead playthrough

One hole, or a run of holes, played from straight above on a topographic map. The map carries the course's ground (shaded relief and 2 ft contours) with its surfaces laid over in the Field Guide scorecard map's colours. The camera frames the hole, closes in for each shot and again for the putts, then walks on to the next tee. A height profile beside the map follows the ball. The style is inspired by GroundWorthKnowing, and the page says so.

| Where | Files |
|---|---|
| Studio, **Playthrough video** | `OverheadViewModel`, `Views/OverheadView.axaml` |
| The plays, the map and the page | `src/Pga2K25.Overhead` (`OverheadPlans`, `OverheadMap`, `OverheadBuilder`, `Web/overhead.html`, `Web/overhead.js`) |
| The MP4 | `PlaythroughVideo` in `src/Pga2K25.View3D`, shared with the drone playthrough |

## In Studio

1. Pick **From hole** and **To hole** (the same hole for one), the tee, the pin and the player, and press **Build playthrough**. A hole takes about 5 to 15 seconds; all 18 holes of Cassimbo took a little over a minute. The course file is read afresh each time and never written.
2. The clip plays at once. On the page: **A** and **B** switch between two ways to play the hole, the arrows step between holes, the slider scrubs, Space pauses, and **Relief** and **Sound** turn off. Leaving the section pauses it.
3. **Save MP4** films it with sound, at 30 frames a second, into the products folder's `Overhead playthroughs` folder: widescreen (1920 × 1080) or phone (1080 × 1920), along the best way (A) or the second (B). A hole with one way plays that one. Saving the same choices again replaces the file. Studio's built-in browser, out of sight, draws the frames, as for the [drone playthrough](hole-simulator.md#drone-playthrough-60).

## What is being played

- **The shots are the hole design simulator's.** Each hole is graded as the Strategy tab does (through the hole, with the assumptions confirmed in the simulator), and its two best lines are each played once by `Playthrough.Plan`, the drone playthrough's own play: the line's middle drive, the best aim after it, a chip if the green is missed, and two putts. No spread is drawn, so it is a typical play, not a prediction.
- **The words** beside the map are made from the simulator's figures: carry, run, lie, yards left and expected strokes against the other way.
- **Calm air only.** The simulator's wind isn't offered here yet.
- **PLACEHOLDER:** how high and how long a shot flies is estimated (`FlightShape`); since 7.1 a tree or high ground in its way stops it ([Trees and high ground](hole-simulator.md#trees-and-high-ground-71)). On the map the ball grows and its shadow falls away as it climbs.
- A hole the simulator can't play (no green built, say) is left out, and Studio says which and why.
- A tee shot that reaches a par 4 green is still followed by the plan's approach shot, so it can show a short chip from the green. The drone playthrough does the same.

## The map

- The window is the holes played (tees, pins, line of play, every shot) plus 330 m, replayed at 1 m, fading into the paper at its edges.
- The relief is lit from the upper left with north up and heights exaggerated 2.6 times, drawn at 54% over the surfaces. Bunkers and greens are drawn above it.
- Contours are left out where they would run together: the 2 ft lines on ground steeper than 42%, every fifth line above 85%.
- Holes not being played are drawn faint, with their numbers.
- Distances are arcs from the pin every 50 yards, 100 to 300.

## Command line

```
pga2k25 overhead <file.course> --holes 6-9 [--tee N|NAME] [--pin 1] [--player power|normal] [--samples 1500]
               [-o out.html] [--mp4 out.mp4] [--phone] [--way A|B] [--place <products folder>] [--credit "NAME"]
```

Writes one self-contained page that needs no network (about 3.7 MB for two holes and 5.8 MB for 18 on Cassimbo). `--place` reads the Holes card's hole and tee names. `?t=12.5` on the page's address freezes the clip at 12.5 seconds and `?way=1` starts every hole on its second way; `window.overheadPlaythrough` has `play`, `pause`, `restart`, `draw(t)`, `total` and `timeline`.

## Sounds

The driver, iron, putt and cup recordings are the drone playthrough's, listed with their licences in [3D view](3d-view.md#drone-playthrough-60). The cup recording's credit is on the page and in the video.

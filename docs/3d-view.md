# 3D view

A course's ground as a 3D model you can turn, zoom and stand in. It is the terrain map's own ground (the same brush replay, sea and water) seen from any angle, with the drawn surfaces laid over it, the planted trees and bushes standing on it, and a view down every hole.

It is one web page. Studio shows it in place of the terrain map; the command line writes it as a file that opens in any browser with no network, so it can be sent to someone who doesn't have Studio.

## In Studio

On the **Map** page, **3D** swaps the map for the model. The first time takes a few seconds while the page is built.

- **Drag** to orbit, **right-drag** (or Shift + drag) to move, **scroll** to zoom, **double-click** the ground to centre on it. Let go of a drag while still moving and the view carries on briefly and slows to a stop; stop first and it stays put.
- Every move eases: picking another hole, or scrolling, part-way through a move carries on from the camera's current speed instead of starting again from a standstill. With Windows' "show animations" turned off, the view jumps straight to each place.
- **Pick a hole** in the Holes strip to stand behind its back tee. The box at the top left then offers **From the tee** and **At the green**.
- **Fly the hole**, **Walk the hole** and **Walk the course** are the three ways to travel (the selected hole, or hole 1). A walk keeps the eye 6 ft above the ground, from the back tee along the line of play to the green; **Walk the course** carries on straight to the next tee (at twice the pace between holes) and backs out to the whole course at the 18th green. A flight follows the hole from behind and above, usually about 30 to 60 ft up. Contour lines switch on at 1 ft (every fifth heavier) for a walk and go back to how they were when it ends. **Space** or **Pause** stops and carries on; while paused you can drag and zoom to look round, and it carries on from where it stopped. **+** and **−** change the pace (18 mph walking and 85 mph flying to start), picking a hole carries on from its tee, and **Esc** or the gold **Stop** button ends it.
- **The data card** sits under that box while you walk or fly, and keeps up with you. Everything on it is measured from the ground point straight below the eye:
  - **View height** above that ground, the ground's own height, and the speed.
  - **From the tees**: yards from every tee set, back tee first, and how far the ground below you is above or below that tee. A tee you haven't reached yet reads "ahead". Tee names are the Holes card's, or the colours the game saved.
  - **To the green**: yards to its front and center, and how far up or down each is from the ground below you. The front is where the line of play comes onto the green, as in the yardage book; a hole with no green yet shows only the center.
  - Yards are straight lines, as a rangefinder reads them, so on a dogleg they don't add up to the hole's yardage.
  - **The strip at the bottom** is the hole's ground from the back tee to the green's center (at least 20 ft tall, so flat ground looks flat), with a gold line where you are.
- **Hole** goes to the selected hole's tee again; **Whole course** backs out to the whole course.
- **Greens up close.** Within about 80 m of a green, the map's green gives way to the greens book's own: its 0.25 m ground at true scale, coloured as the course's greens book is (elevation or slope, from its 3D green choices), with its contours, slope arrows and each pin's cup and height against the green's centre. A key at the bottom right names the hole and gives the colour range. The greens book's ground is finer than the map's, so the green is lifted just clear of the map's ground (about 0.1 m on Cassimbo) with a grey skirt down to it. **Greens book greens up close** in the panel turns it off.
- **Native grass up close** (7.1): within about 75 m of the eye, native ground grows tufts of grass. They are made up, for looks: the course file holds no grass. They stand in the same spots every time, only on native ground and, shorter and greener, in heavy rough (7.7), and the box in the panel turns them off. A computer that draws the view slowly (under about 14 pictures a second for a while) turns them off by itself, once.
- **Finished light** (7.3, on to start with): a warmer sun and cooler shade, soft shading where things meet the ground, a slight glow and gentler highlights. It changes the look only: heights, edges and the greens book's own colours stay as they are. If the view is still slow after the native grass has turned itself off, this turns itself off too, once.
- **Wind and sea sound** (7.3, on to start with) plays while a walk or flight is moving, and stops when it is paused, ended or out of sight. The sea is loudest at the shore and silent from about 450 m inland.
- The panel at the top right has three groups: **On the course**, **Guides** and **Light and sound**. It turns trees, contour lines, routing lines, hole numbers, shadows and the close-up greens on and off, and moves the sun through the day. **Moving waves** (only when there is a sea, off to start with) sets the sea's swell and foam moving; the page then draws all the time instead of on demand, about 30 pictures a second.
- The readout at the bottom left gives the height and slope under the pointer.
- **Open in browser** opens the same page in your web browser.

The model covers the same area as the map (Map options: routing with its margin, whole plot or buildable ground) and is rebuilt whenever the map is surveyed again, for instance after a "not water" mark. The map's own layers (shading, grid, notes, sketches, quick routing) aren't shown in 3D yet.

## From the command line

```
pga2k25 view3d <file.course> [-o <dir>] [--margin 200] [--full-plot] [--grid 1400] [--texture 4096] [--plants 60000] [--cell 1.0]
```

Writes `<course> - 3D View.html` (about 9.9 MB for Sagan-Khushun with its 18 greens book greens, built in about 10 seconds). `--grid` is the most ground points along the longer side, `--texture` the ground picture's longer side in pixels, `--plants` the most trees and bushes.

## Drone playthrough (6.0)

The hole simulator's **Hole › Sheets and film › Drone playthrough** tab uses this page for one hole: the area around the hole's tees, pins and shots plus 110 m, built finer than the whole-course view (0.35 m ground, about 12 pixels a metre), with only that hole's greens book green and the plan's shots inside. A drone camera chases each shot's tracer, then the clip shows two putts. See [Hole simulator › Drone playthrough](hole-simulator.md#drone-playthrough-60). From the command line:

```
pga2k25 holesim <file.course> --hole 3 --playthrough "Hole 3 playthrough.html" [--playthrough-json plan.json] [--playthrough-mp4 "Hole 3 playthrough.mp4"]
```

The clip's four sounds are recordings from Freesound, cut to one hit each (32 kHz mono), faded and levelled, and packed into the page (about 300 KB). The tee shot with a wood plays the driver; irons, wedges and chips the iron (chips softer); putts are softer the shorter they are; the end chime is made in the page.

| Sound | Recording | Licence |
| --- | --- | --- |
| Driver | "Driver hitting golf ball.wav" by Scottrex05 (freesound.org/s/593483) | CC0 |
| Iron | "golf club hit series.wav" by Mikes-MultiMedia (freesound.org/s/402994), one hit | CC0 |
| Putt | "putt.wav" by 170129 (freesound.org/s/408260), one take | CC0 |
| Cup | "Drop ball in cup-1.wav" by AGFX (freesound.org/s/20428) | CC BY 4.0, credited on the clip's end card |

`--playthrough-mp4` also saves the clip as an MP4 (the page beside it when `--playthrough` isn't given); the video is made by a hidden Microsoft Edge (in Studio, its built-in browser) drawing each frame (`dronePlaythrough.exporter`), and `Mp4Writer` writes the file. `?t=12.5` on the page's address freezes the clip at 12.5 seconds (for stills); `window.dronePlaythrough` has `play`, `pause`, `restart`, `draw(t)` and `total`.

## What it shows, and what it doesn't

| Shown | How |
|---|---|
| Ground | The terrain replay on a regular grid (at most 1,400 points along the longer side: 1.13 m for Sagan-Khushun), cut out as a block with earth sides. |
| Greens up close | The greens book's own greens (see In Studio), one per hole with a green, analysed side by side while the page is built. |
| Sea | A flat surface at sea level, when the map has a sea. |
| Ponds and lakes | Flat surfaces at their level, inside their traced shores. Painted streams are drawn on the ground. |
| Water colour | Sea and ponds take their colour from the depth of ground under them: pale and clear over the shallows, dark over deep water, fading out at the shore. Seen low they reflect the sky, and fine ripples break up the sun's highlight, which is softened from far off. The water stands still unless **Moving waves** is ticked. |
| Swell and foam | Sea only; ponds stay calm. A low swell runs from the middle of the sea towards the middle of the land, with broken foam in the shallows along the shore. Both are drawn by light and colour on a flat surface, and both fade out where there is little open sea within about 60 m (creeks, narrow inlets). They are for looks: not a wave or tide model, and the course's wind isn't used. |
| Surfaces | Heavy rough (long grass, under the rough and fairway; it was painted as mown rough until 7.7), rough, fairway (with mowing stripes), green and fringe, bunkers, waste, paths and roads, from the same layers the scorecard maps use. |
| Surface texture | Turf, sand, native ground and bare rock on steep native faces have their own fine detail, and the sand just inside a bunker's edge is shaded as a lip. All of it is light and colour on the same ground: heights and surface edges are unchanged. |
| Sky | Clouds and a sun, standing where the light comes from. For looks: not the course's weather. |
| Light | With **Finished light**, the shading near the ground and the glow are worked out from the picture itself, for looks: not the game's lighting. |
| Sound | Wind and sea made from noise in the page, with no recordings. For feel: the course's own wind isn't used. |
| Trees and bushes | Every one placed singly, where the file puts it. Scatter groups and planted areas get the right number, at made-up spots (the game scatters them from a seed the file doesn't hold). The spots are the same every time, and are the ones the hole simulator's shots meet. |
| Holes | Routing line, tee markers, a flag at the first pin, and numbers at tee and green. |
| Contours | Drawn from each pixel's height at the terrain map's interval, every fifth one heavier. |

Not shown, or only roughly:

- **The game's look.** Its tree models, grasses and lighting aren't available. Plants are five leafy stand-in shapes (broadleaf, conifer, and a spiky, a rounded and a twiggy bush; simpler ones beyond 160 m), sized from the plant's scale and the height in the [plant list](plant-list.md) and tinted by species. A buried tree shows only its top.
- **Trees right beside the eye.** Anything of a tree within 20 m of the camera (3 m for a bush) is cut away, so a tee or green among trees still gives a clear view; the tree keeps its shadow.
- **The course's grass and flowers** (the native grass up close is made up), and anything the game plants by itself (that vegetation isn't in the course file).
- **Rocks, buildings and other props.**
- **The sun's real path.** The view opens lit by the course's own sun (the clock reads "as in game"), so shadows fall the game's way. The game's sun runs a circle across the sky: at noon it stands at the course's sun orientation (a compass bearing), at its sun inclination above the horizon, and it rises 90° to the left of that bearing and sets 90° to the right, 15° an hour; the time of day places it on that circle. Moving the slider moves the sun along the same circle. This was checked in game: on a test plot the shadows fell within 7° of where it puts them and the sun's height came out within 1.5°.
- **Pre-made hills**, as on the terrain map.

## How it is made

`src/Pga2K25.View3D`:

- **`Scene3D`** turns a `TerrainSurvey` into an engine-neutral scene: heights on a grid, water surfaces, plants and holes. Studio passes the live map's survey (`Scene3D.From`), so the two never disagree.
- **`GroundPicture`** draws the draped picture with SkiaSharp, looking straight down: flat colour only, the page does the lighting. It also draws a second, plain picture of what each spot is (red sand, green mown grass, dark green heavy rough, blue bare ground, black native; red and blue together waste), which tells the page's shader where each texture goes and where grass may grow.
- **`View3DBuilder`** packs everything into `Web/view3d.html`: the scene as JSON, the heights as gzipped 16-bit steps, the picture as a JPEG, the surface picture as a PNG, and three.js itself.
- **`Web/look.js`** (7.1) is the natural look: the sky, the ground's detail, the leafy plants and the native grass. It is put inside the page's own script. Whatever draws a picture must call `dress(eye, look)` first: it sorts the plants into near and far and fills in the grass round the eye.
- **`Web/finish.js`** (7.3) is the finished light. The view is drawn into a picture that can hold brighter-than-white light, then shading near the ground, glow, exposure and colour are added in one last pass. Both the shading and the exposure fade with distance, so the whole-course view stays clear. Pixels drawn with alpha 0 (the greens book's greens) keep their own colours. Shaders that write their own colours ask `finishOn`.
- **`Web/air.js`** (7.3) is the wind and sea sound. `air.tell()` is called on every drawn frame; if the page stops drawing for a second and a half, the sound stops by itself.
- The **drone playthrough** starts with the finished light off, so its clips look as they did.
- **three.js r159** (MIT) is bundled as `Web/three.min.js`. It is the last release with a classic, non-module build, which is what lets the page be one file.

Two things to know when changing it:

- **Handedness.** The game's ground plane is X/Z with height up, left-handed. three.js is right-handed, so world Z is negated on the way in. Seen from above the model then matches the map and isn't mirrored (checked against Sagan-Khushun's terrain map).
- **Studio's web view** is Avalonia's `NativeWebView` (package `Avalonia.Controls.WebView`, Microsoft Edge WebView2 on Windows, which Windows 10 and 11 already have). It is a native window inside Studio's, so nothing of Studio's can draw on top of it, and it needs `app.manifest` in the Studio project: without the manifest Windows refuses the child window and the view stays blank. Its browser profile is kept in `%LocalAppData%\CourseDesignerStudio\WebView2`, and built pages in `%TEMP%\CourseDesignerStudio\3D view`.

`CourseDesignerStudio.exe <file.course> --3d` opens a course straight into the 3D view.

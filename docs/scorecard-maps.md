# Scorecard Maps

A one-page overhead course map traced from a `.course` file. It shows fairways, tees, greens, bunkers, waste areas, paths, the hole routes and numbers, and the scorecard. The output is a PNG at 300 dpi on an 11 × 8.5 in page (3300 × 2550 px), with an optional PDF.

```bash
dotnet run --project src/Pga2K25.Cli -- scorecard "path/to/course.course" -o out
```

Options:

- `--theme vintage|modern|illustrated|plansheet|modernillustrated|routingplan|portrait|travis|mackenzie|hanse|rgd2|cutten|thompson|night|gallery|record|club|1974|fieldguide|artisan|ocm|hurdzan|strantz|wood|rgd3|coore|sanisidro|homecourseprints|holland|aerial|plaque|fairwayframe|hodgemap|both|all`, or a comma list such as `vintage,routing-plan` (default `all`; `both` is Vintage and Modern)
- `--landscape` / `--portrait` (default: landscape, unless portrait draws the course at least 15% larger)
- `--north-up`: disable auto-rotation
- `--waste`: draw stippled waste areas (off by default; on desert courses everything off the fairway is waste)
- `--raw-bunkers` / `--bunker-merge M`: draw raw bunker pieces, or change the merge distance (default 10 m)
- `--no-paths`
- `--pdf`
- `--credit "NAME"`, `--subtitle "TEXT"`
- `--title "TEXT"`, `--year N`, `--no-coast`: Course Portrait only (the title under the art, default the course name in capitals; the year after the credit, default this year; leave out the sea)
- `--about "TEXT"`: 1974 Print only, the paragraph printed top left (default: the Place card's About the course)
- `--location "PLACE, REGION"`: Plan Sheet only, printed under the course name, one line per comma-separated part. Without it the place lines come from the course's `Place.json` (the Studio Place card); with neither, nothing prints.

Tee set names and hole names come from `Holes.json` in the output folder (`-o`), which the Studio's Holes card writes. The course seal comes from `Logos.json` there (see [Course logo](course-logo.md)): in colour on Modern and Modern Illustrated, in ink on Vintage and Illustrated, before the course name in the strip; on the Plan Sheet, on a parchment disc in the emptiest top corner of the map; on the Routing Plan, in colour in its title box. The wind rose comes from `Place.json` there (the Studio Place card's Wind rose), when it has one. Pars and yardages always come from the course file. (Earlier releases took tee names from a `--data holes.xlsx|.csv` workbook; it is retired.)

[Course Designer Studio](studio.md) builds the themes ticked in the gallery on the Artwork page as PNG and PDF, for Build and Build all alike. None is ticked to start with (since 3.6.0), and the ticks are saved per course; with none ticked, a build skips scorecard maps and says so in the log. It uses the names from the course's Holes card and the bunker merge from its Course setup (**Bunker merge**: 10, 6, 4 or 2 m, saved per course). A style unticked after an earlier build keeps its old files, which still show in the viewer until they are deleted. The viewer shows every built style as a card in its style gallery, newest first (5.0), from the style list itself (`Products.ScorecardFiles`); before 5.0 its list stopped at Thompson, so Night, Gallery Print and Course Record maps were built but never shown. Vintage and Illustrated share one tile there (Vintage: plain, with land), and so do Modern, Modern Illustrated and Night (Modern: plain, with land, night). They keep their own theme names, file names and ticks, so older ticks and maps carry over. The other options are on the command line.

## Themes

| | Vintage | Modern | Illustrated |
|---|---|---|---|
| Inspired by | Engraved course guides (e.g. the Sand Valley / Lido card) | Contemporary flat illustrations (e.g. the ClubTFE Lido map) | Old engraved estate maps |
| Ground | Parchment `#ebe0c2`, double ink frame | Sand `#f6e7ba` | As Vintage, with the landscape below |
| Fairway / tee corridor | Parchment fill with an ink outline around the union of shapes | Flat green `#adbb69` | As Vintage |
| Greens | Darker parchment, ink outline | Dark green `#3b481c` | As Vintage |
| Bunkers | Solid ink | Orange `#d98b3a` | As Vintage |
| Waste areas (optional) | Ink stipple | Tan with orange stipple | As Vintage |
| Ball flight | Dashed ink, back tee → aim points → green | Thin solid line | As Vintage |
| Hole numbers | Circled, on the middle of the hole | Bold on a soft disc, on the middle of the hole | As Vintage |
| North | 32-point compass rose | As Vintage, in Modern's ink | As Vintage |

## RGD Style 1 (Plan Sheet)

Called the Plan Sheet until 3.6.0 (`MapThemeKind.PlanSheet`, CLI `--theme plansheet` or `rgd1`); its files are now named "Scorecard Map (RGD Style 1)". The Plan Sheet is the Illustrated map laid out as a hand-drawn course plan, in the style of the RGD Artworks Course Graphics Dept. (Renaissance Golf Design). The sheet credits that style first, then the designer credit.

- **Always landscape.** A title column on the left holds "A Plan of the", the course name (broken at spaces and hyphens, as large as fits), the optional location line, and the scorecard: the championship tees, the front and back nines side by side. When the course has a wind rose (Place card), it sits under the scorecard, north-up with its mph key.
- **Ball flight:** red arrows, one per shot (back tee → aim points → green), each stopping just short of its target.
- **Golf hole direction dial:** one ray per hole from the back tee towards its green, with North, East, South and West arrows. Directions are on the page, so the dial turns with the map. A hole label near a cardinal arrow starts past its word. Labels of holes within 8° of each other step outwards on a dotted leader. The dial is sized to fit between the scorecard and the credits.
- **Bar scale:** yards in 100 yd segments (50 yd at large scales), two rows with alternate segments hatched, and the print ratio (100 yd = 3,600 in over the bar's printed length, to the nearest 100). It sits on a cartouche in the map corner with the least of the course under it.
- **Credits:** "In the style of the RGD Artworks Course Graphics Dept., Renaissance Golf Design, Inc.", then "Designed by" and the credit when set. The "Created using" note sits under the map.
- **Type:** Federo for display and Josefin Sans (SemiBold, set on the variable font) for small labels, both OFL and bundled in `assets/fonts/plansheet` (copied to `fonts/plansheet` next to the app); installed fonts, then Bahnschrift, if missing.
- **Region watermark:** with Locator "Generated region" on the Place card (and its watermark box ticked), or `--region SHAPE [--seed N] [--region-km K]`, the invented region is drawn faint behind the map, the course on its mark and place line 1 naming the land (see [Terrain map](terrain-map.md)).
- No legend and no compass rose on the map.

## Modern Illustrated

Modern with the land painted in, and room for every tee set in the table. Everything comes from the course file (`Scenery`, `ScorecardMapRenderer.ModernIllustrated.cs`).

- **Always landscape**, with the scorecard strip every theme uses (see [Layout](#layout)), drawn as a card with a green header and the Out / In / Total columns banded. Its legend lists just what the map shows.
- **Ground:** a soft hillshade on sand from the replayed terrain (2 m cells, slope across 12 m), lit from the upper left of the page whatever the map's rotation. It is a raster at 1.5 samples per page unit under the vector course, drawn smoothed.
- **Sea:** ground below the sea level (ocean props' height, else 0 m) is tinted from pale shallows to deep blue-green over 8 m of depth.
- **Grass:** rough and heavy rough in one green, then the fairways (closed surface-2 splines, `CourseLayers.Fairways`) mown lighter. Since 3.8 the stripes follow the course's mowing settings: none when fairway mowing is off (0, as on Cassimbo, Sagan-Khushun and Sangoma), the theme's diagonal stripes when it's left at the game's default (−1), and when it's set, stripes spaced by its tiling (read as repeats per metre: 0.05 is a 20 m repeat, drawn as stripes half that apart, kept between 4 and 14 page units) and stronger with its intensity. Greens get faint fine stripes only when green mowing is set above 0. How the game orients its pattern isn't known, so the stripes keep the theme's diagonal. Overlapping fairway splines are unioned into one mown area (in one path, two outlines drawn round opposite ways would cancel where they overlap and leave rough-coloured patches, as on Sangoma before 2.4.0). Greens have a lighter collar. Bunkers (merged as on the other themes) have a dark lip and a lit far edge. Tee pads are pale with a fine edge.
- **Water:** ponds, creeks and water areas get a pale shore band and short ripple strokes; streams are drawn at their width with the same band.
- **Planting:** every placed tree is a canopy sized by its scale (4 m radius at scale 1). Broadleaf trees are round and lit on the upper left. Conifers (pine, larch, cedar, spruce and the like, by species) are darker seven-point stars. Each tree throws a soft shadow to the lower right, and all the shadows are drawn first, so woods read as massed crowns. Bushes are small lit blobs, grasses three-stroke tufts and flowers coloured dots. Walls are grey lines and fences dashed brown.
- **Scatter groups and planted areas:** the game places those plants itself, so they are spread at random (seeded, so every build is the same) inside the group's circle or the area's outline. They are right in number and area, but not plant by plant. A group is capped at 0.6 plants per square page unit, so a 250,000-plant grass area prints as a texture.
- **Furniture:** the compass rose and wind rose in the map's emptiest corners (as on every theme, panels in lit sand), the scale bar on a sand panel bottom left, the hole numbers in circles, and the "Created using" note under the strip.

On Sagan-Khushun (4,305 trees) and Devil's Perch, a PNG and PDF build in 7–15 seconds. The PDF is 5–10 MB.

## Routing Plan

A routing plan in the manner of a Beau Welling Design plan: the land as a grey aerial, the golf lifted out in soft greens. The sheet credits that style ("In the style of a Beau Welling Design routing plan") before the designer credit, and carries no Beau Welling branding. Everything comes from the course file (`Aerial`, `Scenery`, `ScorecardMapRenderer.RoutingPlan.cs`).

- **Always landscape.** The aerial runs under the whole page. The course is fitted to the largest of four frames (left of the scorecard box at full height, the same below the title box, or the full width with or without the title band) whose course points stay clear of the title and scorecard boxes, each at its best rotation.
- **Only the golf the holes play:** grass, greens, bunkers, water and waste shapes with a point within 40 m of a hole route, kept whole (`CourseLayers.RoutedOnly`). Practice areas and unfinished corners of the plot are left out, except up to two putting greens (below).
- **Aerial:** the replayed terrain (2 m cells, slope across 12 m) as a grey hillshade lit from the upper left, with a fine seeded noise texture for scrub and ground. Ground below the sea level is grey-blue.
- **Property:** grass, greens and tees grown by 26 m and merged, with pockets under 9,000 square page units (about 0.9 sq in) filled; larger open land between loops stays aerial. The same terrain shows through it in soft greens, with a feathered edge.
- **Contours:** white, traced from the same terrain. The interval is the first of 0.5, 1, 2, 2.5, 5 and 10 m that gives no more than 26 lines over the relief along the hole routes; every fifth line is heavier. They are faint over the aerial, brighter on the property and in between over the corridors. Each segment is drawn once, in its zone, chained into polylines, so the PDF stays 7-12 MB.
- **Golf:** fairway, rough and heavy rough as one light-green field with a darker edge line and a soft shadow, the fairways a touch lighter; greens darker with a fine edge; tees and bunkers cream, bunkers with a shaded lip; water blue-green with a darker bank; cart paths pale.
- **Planting:** trees are lobed crowns spread 1.45 times their canopy, so stands read as masses, with one shadow layer under them. Trees within 34 m of the property are in colour and trees further out grey, so the canopy rings the golf wherever the designer planted it. A course with no trees, such as Cassimbo, has no ring. Bushes, grasses and flowers are olive scrub on the property and grey beyond; every other grass tuft is drawn, as a tiny square, gathered into one path per colour.
- **Shot lines:** thin black lines, back tee to aim points to green, with a circled cross at every waypoint. Hole numbers are white discs with a black ring, beside the line about a third of the way along, clear of each other and of the boxes.
- **Facilities:** clubhouse, maintenance and range buildings as small roofs, with one label of each kind; up to two greens no hole plays, within 160 m of the first tee or the last green, labelled Putting Green. Labels are spaced small capitals on a white halo, stepped clear of the numbers and of each other.
- **Title box** (top left): the course seal in colour when there is a logo set, the name in spaced capitals, and "Routing Plan · PGA TOUR 2K25".
- **Scorecard box** (lower right): Hole, a yardage column for each of the longest four tee sets (longest first, named from the Holes card, else Back Tee and Front Tee on two sets or Tee n), Par; Total on nine holes, Out, In and Total on more. Under it a bar scale in yards, the contour interval, a north arrow, the style credit, "Designed by" and the credit when set, and the "Created using" note.
- **Wind rose:** in a white box in the map spot with the least of the course under it, clear of the title and scorecard boxes.

On Luke Muscat's Normal Golf Course (3,760 trees, 170,000 grass plants) a PNG and PDF build in about 16 seconds.

## Course Portrait

A wall print rather than a scorecard: the whole course as a watercolour aerial cut-out on white paper, with a centred spaced-caps title underneath, adapted from Brush & Birdie's course prints. Every print carries "IN THE STYLE OF BRUSH & BIRDIE" under the designer credit: the print is the designer's work in their visual language, not their product. `CoursePortraitRenderer`.

- **Page:** 12 × 16 in (3600 × 4800 px at 300 dpi), or 16 × 12 when the parcel is wider than tall. North up, no rotation. No scorecard, hole numbers, ball flight, legend, scale bar, seal or wind rose.
- **Property parcel** (`PortraitParcel`): every hole route (back tee through the waypoints) widened 42 m, and every fairway (surface 2), green, tee and bunker within 60 m of a line of play widened 18 m; closed so the gaps between holes fill (grow 170 m, shrink 150 m); the largest piece with no holes. It is built on a 2 m raster with exact distance transforms, not NetTopologySuite, so the closing has round joins. The Portrait uses the **soft parcel**: it reaches 22 m further and keeps its round joins (simplified to 2.5 m only), so the land reads as land, not a surveyed lot. (The architect plans use the plain parcel, simplified to 16 m into long straight property-line facets.) The parcel fills the art box (x 10–90 %, y 8–80 % of the page).
- **Outside the parcel:** white paper with a soft green watercolour bleed off the property line. Where the course has `OceanFoam` objects (345 on Cassimbo), the foam joined in order of bearing round the parcel's centre is the land (closed by 45 m); the sea beyond it is a pale blue-grey wash fading with distance from the foam. No foam, no sea: water is never invented.
- **Inside, in order:** mottled rough `#55722f`; waste scrub from surface-15 brushes and areas; rough and heavy rough splines darker; weathering (surface 18) as a light fairway tint, since it is a tint over the ground, not a surface (Cassimbo's carries the fairway green out over the rough); fescue tufts (`/Grass/Fescue` objects); roads and cart paths; fairways `#8fb24a`, lighter in the middle; 9 × 5 m tee pads; inland water (the traced ponds and creeks of `water[]` and water-tool paths); bush and tree masses with a soft shadow and sunlit rim; rocks; bunkers (the merged outlines at the course's Bunker merge) in cream sand with a faint lip; greens `#b3d466` with a 1.4 m collar; satellite grain. The land's edge is soft and a little ragged, like a wash that dried where it stopped: it fades out over about 16 px (300 dpi), nudged in and out by the big washes, with the pigment pooling slightly darker just inside it. Nothing but the bleed and sea falls outside the parcel.
- **Type** (Lora, vector in the PDF): the title 22 pt with +22 % tracking at 88.5 % of the page height; the designer credit in capitals and the year (7.5 pt, just the year without a credit); "IN THE STYLE OF BRUSH & BIRDIE" (6.5 pt); the Course Designer Studio attribution (5 pt).
- **Output:** PNG, and a PDF with the art embedded as a JPEG (about 1 MB for Cassimbo) and the type drawn as vectors. The noise is seeded from the course name, so a course renders the same twice. Cassimbo builds in about 15 seconds.

Not done yet: the `links` and `desert` palettes and the framed presentation preview from the hand-off. Bushes are discs; at print scale they read as tree masses.

## Travis Sketch, MacKenzie Sketch and Hanse Design

Three hand-drawn plan styles after course architects' own drawings, added in 3.6.0 (`ScorecardMapRenderer.Sketches.cs`). Each prints a style credit before the designer credit, as Plan Sheet and Routing Plan do: "In the style of a Walter J. Travis plan", "… an Alister MacKenzie plan" and "… a Hanse Golf Course Design plan". All three are always landscape (11 × 8.5 in) and turn the course to fill the map like the other styles. They share:

- **The property line** from the Course Portrait's parcel (`PortraitParcel`).
- **Room for the boxes** (as on RGD Style 2, Cutten Map and Thompson): the map is fitted round the title, card, legend and signature boxes rather than to the whole sheet. Each box may take one of a few spots; the map takes the largest scale, and at that scale the most central position, where no tee, line of play, green, grass, bunker or water outline near play falls under a box (6 units clear), trying every way of placing the boxes. Auto-rotated sheets also try other turns every 10° within 90° of north-up and take one that draws the course over 5% larger. The property parcel and every bunker and pond near play are kept whole on the sheet. A course that can't clear the boxes at 60% of its full size or more falls back to full size with each box where the least play lies under it (`ScorecardMapRenderer.Boxes.cs`).
- **Planting** from the placed trees, bushes, scatter groups and planted areas (`Scenery`), and **slopes and sea** from the engraved landscape (`Landscape`).
- **A pen line**: outlines jittered slightly along their length and rounded again (a discrete path effect under a corner effect), so they look drawn rather than plotted.
- **A scale in feet to the inch**, worked out from the print and rounded to 10 ft.
- **Fonts** bundled in `fonts/sketches` (SIL Open Font License): Architects Daughter (hand lettering), Caveat (signatures), Old Standard TT (MacKenzie's serif) and Macondo (the Hanse title). Without them Studio falls back to installed lookalikes.
- **Textures as tiles**: sand stipple, native flecks and fairway mottling are small repeating image tiles, and the many ticks, rings and plants are batched into one path per tone, so the PDFs stay 3–10 MB.

**Travis Sketch** (after Walter J. Travis's ink plans): black pen on white. Fairways and the mown corridor are one wobbly outline with no fill. Rough is a field of short ticks over the property, kept off the corridor, water and sea. Bunkers are "mounds with sand pits": a heavy shadowed lip over stippled sand. Trees are small rings and bushes dots. Greens are outlined with the hole number and a flag inside; each hole's number is also circled behind its back tee. Water is outlined with short ripple dashes, paths are drawn as two fine lines, and the sea is ruled. A band across the bottom, under the map, holds a north arrow turned to game north, "SCALE 1" = N'", a hand-lettered legend, the title in spaced capitals, a ruled two-nines card of the longest tees and "NAME / GOLF COURSE ARCHITECT".

**MacKenzie Sketch** (after Alister MacKenzie's pen plans): greens have a heavy black outline round white and a flag on the pin. Woods are clumps of small scalloped crowns (three per tree, one per bush, drawn over paper so they pile up). Slopes are shaded with the landscape's strokes, fainter and finer, and kept off the corridor, which has only a fine edge. Bunkers are outlined and hatched on their shaded face; water and creeks have heavy banks; paths are dashed; the property is a long-dash boundary. Plain bold numerals sit beside each shot line. "PLAN OF / NAME / GOLF COURSE" (and the place lines) is in a ruled title box in a top corner; the card is in a hatched double frame in a bottom corner; opposite it are "Scale – 1 inch to N feet", the designer's signature with "Golf Course Architect · Month Year", and the style credit.

**Hanse Design** (after Hanse Golf Course Design's coloured plans): the property is painted as a cut-out on cream inside a ruled double border with four corner boxes (the colour seal, or a flag without a logo). Inside the property: pale grey native ground with flecks; mottled lime rough and brighter mottled fairways; water deep blue in the middle and paler towards a dark bank, with a fine depth line at each band; grey cart paths; tree and bush masses in dark green with lit tops; salmon bunkers with a brown lip and a lit face; round tee pads and mid-green greens. Thin shot lines, small hand numerals and red pin flags go on top. The left column has a framed two-nines card for **every tee set**, longest first, each headed by its name from the Holes card; the cards shrink to fit (`HanseCards`). The title, "The NAME Golf Course" (the words "Golf Course" are left off a name that already has Golf, Links or Club), is set in gold with a dark edge in a corner of the map, with the place lines, the signed credit and the style credit under it. The month and year, the scale and a hand-drawn north arrow are at the foot of the column.

## RGD Style 2 (grassing plan)

A grassing plan after Renaissance Golf Design's, added in 3.6.0 (`MapThemeKind.GrassingPlan`, `ScorecardMapRenderer.GrassingPlan.cs`, CLI `--theme rgd2`). The sheet prints "Inspired by RGD" before the designer credit. Landscape or portrait, whichever draws the course larger (`--landscape` / `--portrait` force one); the map fills the page inside a thin violet border.

- **Survey contours** in rose over the whole sheet, every fifth heavier, from the Routing Plan's terrain model (`Aerial`) asked for up to 45 lines over the holes' relief (1 m on Cassimbo); the sea in pale violet strokes and the property line (`PortraitParcel`) in violet.
- **Fairway / rough:** the mown corridor on white, hatched in fine horizontal lines, with a thin edge.
- **Fairways** in a green wash, lighter towards the middle, with a dark pen edge and a fine stipple; **greens** checkered dark and mid green (putting surfaces); **tees** as pink ovals along the line of play; **bunkers** ochre with a brown edge; water pale blue.
- **Shot lines** thin red with a dot at each aim point; **hole numbers** red italic beside the line.
- **Title block** in plum italic (Old Standard TT) in a corner: "A / Grassing Plan / for / NAME", the place lines, month and year, "Designed by …" underlined and "Inspired by RGD". A **Grassing Legend** (teeing grounds, fairways / rough, putting surfaces, sand) with a red note giving the contour interval and the scale goes in another corner, and a small ruled card of the longest tees in a third; the map is fitted round all three, as on the architect plans.
- Textures are tiles, as on the hand-drawn styles; Cassimbo's PDF is about 6 MB.

## Cutten Map

An aged parchment course map after Keith Cutten's course map art, added in 3.6.0 (`MapThemeKind.CuttenMap`, `ScorecardMapRenderer.Cutten.cs`, CLI `--theme cutten`). The sheet prints "IN THE STYLE OF KEITH CUTTEN" at the bottom right, where the original carries its "Drawn by" line. Landscape or portrait, whichever draws the course larger.

- **Paper:** sepia, mottled (a large soft tile) with a fine grain and darker towards the edges.
- **Property:** the parcel (`PortraitParcel`) as a cut-out in a deeper wash, its line torn like an old pirate map (`TornOutline`: walked every 1.8 units and pushed in and out by three waves of noise, up to about 6 units, with a few deeper bites into the land, seeded by the course name), burnt-brown bands inside the tear and a dark scorched rim.
- **Inside:** faint brown contours (`Aerial`, up to 30 lines over the holes' relief); the corridor and fairways lighter and soft-edged; tree and bush masses as one darker wash with ink edges (every plant a disc, the union outlined); ink-edged pale bunkers; ponds with an ink bank and dotted fill, creeks and cart paths dotted.
- **Play:** tee pads, ink greens with an inner ring and a pin, fine shot lines with a dot at each aim point, small serif hole numbers beside the line.
- **Furniture:** the course name in large and small capitals, the place lines, the course seal (ink) and "Designed by" the credit in a top corner; "Card of the Course" (hole, par and yards for each nine, Front, Back and Total, without rules) along the bottom; a compass rose turned to game north; a 0 / 150 / 300 yds bar scale bottom left. The map is fitted round all of them, as on the architect plans.

## Thompson

A blueprint after Stanley Thompson's course plans, added in 3.6.0 (`MapThemeKind.Thompson`, `ScorecardMapRenderer.Thompson.cs`, CLI `--theme thompson`). The sheet prints "IN THE STYLE OF A STANLEY THOMPSON PLAN" at the bottom right, where the original has its "Plan drawn by" note. Landscape or portrait, whichever draws the course larger.

- **Ground:** blueprint blue, lighter in the middle, with a fine paper grain. Everything else is chalk white, slightly wobbled.
- **Property** as a ruled line; **fairways** (the mown corridor) as a white outline with a stippled rim inside it, the blue left open in the middle; **trees and bushes** as clumps of stippled crowns with fine rings; **bunkers** and **tee boxes** in white line; **roads** as double lines; ponds with a bank and level dashes.
- **Greens** outlined, each in a circle holding its hole number and a flag. No shot lines, as on the original.
- **Furniture:** "PROPOSED / NAME", the place lines and "SCALE 1" = N'" hand-lettered (Architects Daughter) in a top corner, the credit with "GOLF & LANDSCAPE ARCHITECT" between two rules, and a chalk card of the longest tees in another corner. Both sit on a patch of plain blueprint so no tree stipple runs through the chalk, and the map is fitted round them, as on the architect plans.

## Night

Modern after dark, added in 4.5 (`MapThemeKind.Night`, CLI `--theme night`). It is Modern's flat drawing and layout in a dark palette, made for screens (Discord posts, course announcements, a phone wallpaper) more than for print. A full dark page uses a lot of ink.

- **Ground** night blue. **Fairways** deep green, **greens** pale green so they stand out, **bunkers** sand, **water** deep teal, paths a blue-grey.
- **Type, rules, shot lines and the compass** in cream, the muted ink a blue-grey.
- **The course seal** is the logo set's light version, kept since 2.3 for a dark style.
- Rocks keep their painted look.

## Gallery Print

A wall print, added in 4.6 (`MapThemeKind.Gallery`, `GalleryRenderer.cs`, CLI `--theme gallery`). Each hole is a smooth dark-olive island on bare paper, after Green Side Gallery's course prints; every page prints "IN THE STYLE OF GREEN SIDE GALLERY". Everything is drawn from the course file.

- **Page:** 16 × 20 in portrait at 300 dpi (4800 × 6000 px), or 20 × 16 when the course, turned for the best fit, is more than 1.15 times wider than tall. The map sits in the upper 70 % with a wide paper margin, turned within 90° of north-up (`--north-up` turns it off).
- **Islands** (`GalleryRenderer.BuildIslands`):
  - **Pieces:** each hole's island is built from its own pieces: fairways, greens, bunkers and waste within 45 m of its line of play, a 9 × 5 m pad at every tee, and the green anchor.
  - **Tee strip:** on par 4s and 5s, a 16 m strip along the first 90 m of the route joins the tee to its fairway. A par 3, or a hole with no fairway built, stays as separate tee and green islands.
  - **Shape:** the pieces get a 10 m halo, then are closed at 30 m and blurred at 10 m. The edge is a smooth envelope round the hole, not the outline of every bunker and fairway notch.
  - **Joining:** holes are joined on one grid with no further closing, so neighbours fuse only where their islands touch.
  - **Water:** ponds and walled water, plus 3 m clear, are then cut out, so a carry over water stays two islands.
- **Inside the islands:**
  - fairways and tee ovals in a lighter olive, greens lighter still, each with a pale keyline;
  - bunkers butter yellow with no outline;
  - sand or waste over 1,500 sq yd as yellow fields with olive scrub islets.
- **Water:** ponds are pale grey-blue with a darker edge. Creeks within 60 m of play are a thin grey double line, drawn over the islands.
- **Routes:** a hairline from a dot at the back tee to a dot at the pin. A black badge with a white ring and the hole number sits halfway along. A badge that would land on a green or another badge slides along its route, then 8 m off it.
- **Type (Lora):**
  - the course name in widely spaced capitals;
  - one line of place (the Place card's lines, or `--location`), par and length (the back tees, hole by hole in whole yards);
  - then the designer credit and year, "IN THE STYLE OF GREEN SIDE GALLERY", and the "Created using" note.
- **Not drawn:** no terrain, trees, paths, legend, frame, compass or scorecard.
- **Paper grain:** seeded from the course name, so a course renders the same twice. The PDF is vectors throughout and leaves out the grain.

## Course Record

A sepia, hand-inked architect's record of the course, added in 4.6 (`MapThemeKind.Record`, `CourseRecordRenderer.cs`, CLI `--theme record`). It follows Hoffman Golf Design's renovated-record plans, and every page prints "PLAN STYLE INSPIRED BY HOFFMAN GOLF DESIGN". Everything is drawn from the course file; no reference artwork, logo or lettering is used.

- **Page:** 16 × 12 in landscape at 300 dpi (4800 × 3600 px).
  - The map fills the left 70 %, fitted to the course's property parcel and turned within 90° of north-up (`--north-up` turns it off).
  - The right-hand column holds the title, the scorecard and the credit.
- **Ground:**
  - parchment with a burned edge, a seeded paper grain and cloud;
  - inside the parcel, mottled tan with a feathered edge;
  - faint contours (every fifth a little heavier), kept off fairways, greens, sand, water and tree stands.
- **Playing surfaces:**
  - **Fairways:** cream, with a heavy outer ink line, a narrow first-cut band and a thin inner line. Overlapping fairway pieces are joined first, so the lines run only round the outside.
  - **Greens:** cream, with a heavy ink ring and a small pennant at the pin.
  - **Tees:** 9 × 5 m cream pads with an ink edge, or ring dots when too small to read.
  - **Bunkers:** pale and stippled (denser toward the upper left), with a scalloped lip and a soft shadow. Sand over 1,500 sq yd also gets small ground islets.
- **Water and trees:**
  - **Ponds:** dark umber, lighter toward the shore, with an ink edge. Creeks near play are an ink-edged umber line.
  - **Tree stands:** bushes and trees inside the parcel merged into stands (a disc each, closed at 6 m) and kept 2 m off play. Brown, with a mottled fill, a scalloped edge and "c" scribbles.
  - All ink lines carry a small seeded wobble.
- **Routes and labels:**
  - **Routes:** yellow with an olive edge, ruled straight from a ring dot at the back tee to the green's edge, with an open chevron at each landing point and at the green.
  - **Labels:** "NO. 7" in hand lettering (Architects Daughter), about a third along the route and 14–22 m to the side with less under it.
- **Right-hand column:**
  - **Title:** the course name in Rye (bundled in `fonts/record` with its OFL licence) with a letterpress shadow.
  - **Subtitle:** "A RECORD OF THE COURSE" in Lora Italic (or the Subtitle option), with a swash rule.
  - **Scorecard:** a ruled panel with one column per tee set, longest first, headed with the Holes card's names, then par. Rows run 1–9, Out, 10–18, In, then Total. Yardages are each tee set's own length, hole by hole in whole yards.
  - **Credit block:** a hill-profile line; the designer credit and "GOLF COURSE DESIGN" (when a credit is set); the style credit; the "Created using" note.
  - **Watermark:** the course seal, as a faint ink watermark behind the column, when the course has a logo.
- **PDF:** the PDF leaves out the paper grain and burned edge.

## Club Map

A watercolour club map, added in 5.2.0 (`MapThemeKind.ClubMap`, `ClubMapRenderer.cs`, CLI `--theme club`). It follows Maintenance Monday's painted club maps, and every page prints "MAP STYLE INSPIRED BY MAINTENANCE MONDAY". Everything is drawn from the course file; no reference artwork, figure or lettering is used, and the cartouche is drawn for this style.

- **Page:** 18 in on the short side, at 300 dpi.
  - The shape follows the course: square (18 × 18), 4:3 (24 × 18) or 3:2 (27 × 18), wide or upright. Each shape gets its own best layout, and the one where the course covers the most paper wins (square wins a near tie, by 6 %). Nodens Estate comes out 18 × 24 upright, Cassimbo 27 × 18 wide.
  - The layout tries every 3° of turn and a few placements, and keeps the largest course that stays clear of the four corner panels and 1.2 in inside the page edge. The search uses a thinned outline; the winner is then checked against every point.
  - Cream paper, with a heavy outer rule and a thin inner one.
- **The land:** one wash for the whole property, shaped from the hole corridors and the trees near play, with a soft, ragged edge, a faint bleed onto the paper and pigment pooled where it dried. Trees outside it aren't drawn.
- **Features**, each a wash with a pen line taken from its edge:
  - **Fairways and tees:** pale yellow-green. **Greens:** a touch deeper.
  - **Bunkers:** bare paper with a crisp outline.
  - **Trees:** merged into clumps, dark green with teal and deeper shadow, with a scalloped outline.
  - **Water:** lavender. **Buildings:** grey-violet.
  - **Paths and roads:** bare paper with a line each side.
  - **Out of bounds** is not drawn since 8.1.
- **Routes and numbers:** a thin wobbly line from tee to green, and a hand-drawn circle with the number in Architects Daughter, halfway along, slid off greens and other circles.
- **Corners:**
  - **Top left, the table:** HOLE, YDS, PAR, HCP, with OUT, IN and the course total. Yardages are the longest tee set's. HCP is each hole's stroke index from the [course difficulty](course-difficulty.md) play-out (odd numbers on the harder nine), run whenever the style is built (about a minute on Nodens); if it can't run, the column shows dashes.
  - **Top right, the cartouche:** a scalloped ochre oval with C-scrolls and leaves, "MAP OF", the course name in Sancreek (bundled in `fonts/clubmap` with its OFL licence) on a gentle arc, and the Place card's lines in spaced capitals.
  - **Bottom left:** a 16-point compass with a fleur-de-lis, turned to game north.
  - **Bottom right:** the designer credit in hand lettering, the style credit and the "Created using" note.
- **PDF:** the painted art goes in as a JPEG at 200 dpi under vector type, rules and ornaments (about 2 MB for Nodens).

## 1974 Print

A felt-tip architect's print, added in 5.3 (`MapThemeKind.Print1974`, `Print1974Renderer.cs`, CLI `--theme 1974`). It follows James Paterson Izatt's 1974 course prints, as restored by Ted's Vintage Art, and every page prints "MAP STYLE INSPIRED BY JAMES PATERSON IZATT (1974), VIA TED'S VINTAGE ART". Everything is drawn from the course file; no reference artwork, crest, vignette or lettering is used.

- **Page:** 24 × 18 in either way up, or 27 × 18 for a long course, whichever the course fills most. The map is turned for the biggest fit, kept clear of the four panels, and the compass shows where north ended up. Off-white paper inside a thin double rule.
- **The woods are the course:**
  - The planted trees and bushes on the property are merged generously into one forest, flat marker green with long slanted streaks, darker toward its edge, a few paper flecks and a heavy scalloped pen outline. Trees off the property aren't drawn.
  - The holes are clearings cut into it: a corridor along every line of play and every playing surface grown by 9 m. Open ground is pale mint stippled with teal dots, densest toward the trees. A course with few trees comes out as open clearing.
  - Lone trees in a clearing are small black crowns.
- **Mounds:** nested pen rings round the humps and hollows in the open ground: contours of the ground minus its 18 m blur, every 0.45 m, leaving out rings packed tight on steep banks.
- **By the sea:** ground below the sea plane is left as paper, with a yellow dune band about 18 m deep along the shore.
- **Features:**
  - **Fairways:** near-white with a pen outline and an inner cut line.
  - **Tees:** small green pads. **Greens:** mid green with a pen outline and a darker inner ring.
  - **Bunkers:** butter-yellow star-splats.
  - **Water:** flat violet.
  - **Paths and roads:** tan double lines. **Buildings:** burnt orange.
- **Routes:** a fine dashed line from tee to green. There are **no hole numbers on the map**, as on the print; the table identifies the holes.
- **Around the map:**
  - **Top left:**
    - the Place card's **About the course** paragraph, in narrow capitals (nothing when it's blank);
    - the course seal as a crest;
    - "CHAMPIONSHIP COURSE" and one line per hole (number, the Holes card's name, the longest tee set's yards), with out and in after each nine and the course total.
  - **Bottom left:**
    - three site lines worked out from the course: SEASIDE, LAKESIDE or INLAND COURSE; WOODLAND, PARKLAND, LINKSLAND or HEATHLAND (tree cover near play), then FLAT, GENTLY ROLLING, UNDULATING or HILLY (relief along the holes); and ALTITUDE (SEA LEVEL, or the height in feet);
    - a chequered scale bar in yards.
  - **Top right:** a sixteen-point compass of black and white points, with a tail toward north.
  - **Bottom right:**
    - the course name, then the place lines, in condensed Didone capitals;
    - the course mark;
    - "depicted by", the designer credit and "GOLF COURSE ARCHITECT", the copyright year, the style credit and the "Created using" note.
- **PDF:** the marker art goes in as a JPEG at 200 dpi under vector type, rules and ornaments.

## Field Guide

A quiet topographic course map, added in 5.5 (`MapThemeKind.FieldGuide`, `FieldGuideRenderer.cs`, CLI `--theme field-guide`). It follows the course maps on GroundWorthKnowing, and every page prints "Inspired by GroundWorthKnowing". Everything is drawn from the course file; no reference artwork or lettering is used.

- **Page:** 18 × 24 in portrait, the map above a title panel.
- **Ground:** warm paper with thin tan contours from the terrain (at most about 55 levels, every fifth darker). They fade outside the property line and stay off greens, sand and water. The property line is a fine dash-dot.
- **Features:** a soft pale rough halo round each hole; trees as faint blurred blobs; fairways a pale semi-transparent green with a darker edge; tee ovals; bunkers near-white with a dark outline; greens mid green with a dark outline; water flat.
- **Routes:** purple for the front nine, dark green for the back, each with a tee dot, a flag and a numbered disc part way along.
- **Map corner:** a compass and a "100 yards" bar.
- **Title panel:** the course name in Old Standard, "Laid out by" the designer credit and the year in italic, a ruled scorecard (hole, up to four tee rows, par), the style credit and the "Created using" note.

## Artisan Plan

An inked renovation master plan, added in 5.8 (`MapThemeKind.ArtisanPlan`, `ArtisanPlanRenderer.cs`, CLI `--theme artisan`). It follows Artisan Golf Design's master plans, and every page prints "Inspired by Artisan Golf Design". Everything is drawn from the course file; no reference artwork or lettering is used.

- **Page:** 40 × 24 in landscape on white, no border, compass, scale bar or legend. PNG at up to 200 dpi (8000 × 4800 px) and a PDF.
- **View:** an oblique bird's-eye view (`ObliqueView`), not a plan. Every turn in 3° steps and every view angle from about 37° to 59° above the horizon is tried, and the one whose bounds fill the map area best is kept; north is not shown. Ground heights are drawn at true scale, so the relief shows. Hole numerals and all page text stay upright.
- **Playing features:** inked cels. Flat olive fairways and darker greens with a heavy black outline, small outlined tee pads at every tee set (spots within 9 m share one pad), pale tan bunkers with a thin edge, slate water with the heavy outline, a tiny white-and-blue flag on every green and a bold condensed white numeral with a dark outline on each fairway.
- **Scrub:** soft mottled grey-green watercolour clumps with a darker rim and a sketchy edge, merged from the trees, bushes and grasses placed within 90 m of the holes (scatter groups and planted areas too). Fairways and greens keep clumps apart, and a margin of bare sand separates scrub from play. With nothing placed the ground stays bare sand.
- **Ground:** pale warm sand under the holes, scrub and water, fading softly into the white page.
- **Sea (6.3.0):** ground below the sea level (ocean props' height, else 0 m), the same test as the other styles, as a soft blue-grey wash, a shade deeper away from the shore, with a thin ink shoreline. It is drawn flat at the sea level, reaches 120 m past the drawn ground with bare sand along its shore, and fades into the white page with the ground. Patches under 2,000 sq m are left off. Ponds and streams keep their slate fill and heavy outline, so the two read apart. A course on raised ground ringed by 0 m ground, such as Cassimbo above its cliffs, prints as an island.
- **Slope ticks:** the only landform cue, from the course's heights. A band of short ticks across a fairway where the grade along the line of play passes 9% (one band per 50 m at most), and ticks fanning out from a green where the ground falls away past 10%. Both thresholds are placeholders, to be set against the built course. Tick length and spacing are fixed on the page.
- **Title block:** upper left, the course name in large bold caps (Montserrat), then small centred lines: the Place card's place lines if any, "GOLF COURSE MASTER PLAN" and the date.
- **Scorecard strip:** bottom, right of centre, borderless: HOLE, YARDS (the back tee set) and PAR, holes 1–9, OUT, 10–18, IN and TOTAL in bold, totals summed from the holes.
- **Foot:** the course mark in the bottom right corner, then "Master plan by" the designer credit, the year and the style credit in small tracked caps, and the "Created using" note.

## OCM Style

A flat-colour course plan, added in 6.5 (`MapThemeKind.OcmStyle`, `OcmPlanRenderer.cs`, CLI `--theme ocm`). It follows the course plans of OCM Golf, and every page prints "Inspired by OCM Golf". Everything is drawn from the course file; no reference artwork, logo or lettering is used.

- **Page:** 17 × 11 in landscape inside a double black frame. PNG at 300 dpi (5100 × 3300 px) and a vector PDF.
- **Placing:** the renderer tries turns up to 90° either way from north-up and every pair of corners for the two boxes, and keeps the largest scale at which no line of play, tee, green, fairway or bunker near play lies under a box. `--north-up` keeps north at the top. If nothing clears at 60% of full size, the course keeps its full size and a box may cover some golf.
- **Colours:** tan native ground, mid-green fairways and tees, grey-green rough, pale greens, cream sand and pale blue water, each with a thin black outline. Tee sets are small squares turned along the line of play.
- **Contours:** over the whole page, in feet, at 1, 2, 5, 10, 20 or 40 ft, the finest step that gives no more than 40 lines. Every fifth is heavier and labelled.
- **Woods:** tree canopies merged into flat dark green masses with a hard black shadow. Bushes count as woods only when the course has fewer than 300 trees (`FewTrees`).
- **Scrub:** waste areas within 25 m of a line of play, as warm grey patches. Left off when they would cover more than 35% of the land (`ScrubShareLimit`), as on a desert course.
- **Water:** ponds and creeks as on the other styles, and the sea from the same test (ground below the sea level, patches of 2,000 sq m or more).
- **Buildings:** plain grey roofs with a ridge line. The course file gives a building's place and turn but not its size, so roof sizes are stand-ins by kind of building.
- **Lines of play:** solid with a dot at the tee and each turn, an arrow at the green and a numbered disc. Dotted on a course with fewer than 18 holes.
- **Scorecard panel:** comb-edged, with the course name in Montserrat, the plan line in Berkshire Swash and hole, par and length from the back tees in Gelasio italic; out, in and total are summed from the holes. A course with no holes prints the name only.
- **Title plate:** the plan line ("Full Course", "Short Course" when the average par is under 3.5, "N-Hole Course", or `--subtitle`), the month, a north arrow, the style credit, the designer credit and the course seal when there is one.

## Hurdzan Style

The whole course as a painted landscape seen at an angle (`MapThemeKind.HurdzanStyle`, `HurdzanStyleRenderer.cs`, CLI `--theme hurdzan`). It follows Michael Hurdzan's routing plan for Erin Hills, and every page prints "Inspired by Michael Hurdzan's Erin Hills routing plan". Everything is drawn from the course file; no reference artwork, logo or lettering is used.

- **Page:** 17 × 11 in landscape on warm grey paper, with no frame. PNG at 300 dpi (5100 × 3300 px) and PDF. The painting itself is made at 200 dpi (a JPEG in the PDF); lines, numbers and type are drawn over it at full resolution.
- **View:** from about 35° above the horizon (`Foreshortening` 0.57), turned to the largest fit (`--north-up` looks north), with heights drawn 1.5 times true. A near ridge hides the ground behind it.
- **Ground:** gold native grass in upright strokes with brown, russet and olive patches, lit from the upper left. Hollows and slopes facing away go dark. Everything planned sits in a dark halo that lifts it off the gold.
- **Golf:** olive fairways with slanted mowing, darker bands where the ground dips and a pale rim; darker greens; a pad at each tee set, the back one rimmed in orange; cream sand with ragged edges, joined over gaps up to 4 m (`BunkerMergeMetres`). Golf more than 60 m from a line of play is left off, except practice golf by the first tee and last green.
- **Planting:** only placed trees are drawn as trees: stippled crowns, thinned to one per 5 m, never over a green or tee. A bush is always a low mound at its own size, however few trees the course has. Placed grasses become paler, taller fescue. Scatter groups and planted areas store no positions, so their plants are spread at random inside them.
- **Water:** ponds, creeks and walled water, and the sea from the same test as the other styles.
- **Buildings:** small pale buildings with a ridged roof. Their sizes are stand-ins by kind of building, as on the OCM Style.
- **Mist:** the land and sea lose their colour and fade into the paper away from the golf. Fairways, greens, sand and lines of play stay clear.
- **Lines of play:** thin red, with a dot at the tee and green and a pair of ticks at each turn. White hole numbers sit by the back tees, each in the quietest spot clear of greens, sand and the other numbers.
- **Foot:** the course name in red Caveat script, a one-line scorecard (hole, yards from the back tees and par; out, in and total are summed from the holes), then the style credit, the designer credit and the "Created using" note. A course with no holes prints no scorecard.

The painting is seeded from the course name, so a course looks the same every time it is built. It is made once and shared by the PNG and the PDF; Cassimbo takes about 13 seconds.

## Strantz Style

An ink routing plan in a tooled-leather frame (`MapThemeKind.StrantzStyle`, `StrantzPlanRenderer.cs` and `StrantzPlanRenderer.Frame.cs`, CLI `--theme strantz`). It follows the routing plans of Michael Strantz Studios, and every page prints "Inspired by Michael Strantz Studios" round its seal. Everything is drawn from the course file and in code; no reference artwork, logo, seal, figure or lettering is used.

- **Page:** 14 × 11 in landscape, black, white and grey only. PNG at 300 dpi (4200 × 3300 px), and a PDF whose plan, ropes and lettering are vector over a picture of the leather.
- **Placing:** the renderer tries turns up to 90° either way from north-up and keeps the largest scale at which no line of play, tee, green, fairway or bunker near play lies under the yoke, the title plate, the seal or the lasso (`IsOpen`). `--north-up` keeps north at the top. If nothing clears at 46% of full size, the course is fitted below the yoke and may run under the seal.
- **Fairways:** two ink lines. The outer line is drawn on its own, at a distance from the fairway's edge that drifts from touching to 0.1 in, so the two are never parallel. The gap is pale grey.
- **Water:** bare paper inside the heaviest line on the plan. The sea adds two faint lines offshore, each drifting on its own.
- **Marsh and woods:** the only tone. Trees within 120 m of a line of play, merged into flat grey masses with a scalloped edge, each tree a small inked crown at its own place; lone trees stand on bare paper. Bushes count only when the course has fewer than 300 trees, as patches with short dashes; patches under 170 sq m are left off.
- **Sand:** white with one thin line. Bunkers over 1,500 sq yd are stippled, because bare they read as ponds.
- **Greens:** a heavy double ring. **Tees:** small grey pads turned along the line of play.
- **Numbers:** each slides along its own line of play to the spot that best clears greens, sand, tees, fairway edges, other numbers and other lines.
- **Property line:** long dash and two dots, the same made-up outline round the holes as on the Course Portrait.
- **Frame:** the title plate carries the course name (two lines when it is long), the club logo or a flag, and "GOLF COURSE" unless the name already says golf, links or club. The seal holds the designer credit, or the plan's month when there is none. The scorecard is stamped into the bottom rail: hole, yards from the back tees and par; out, in and total are summed from the holes, and up to nine holes print a total only. A course with no holes has a plain rail.
- **Same every time:** the hand-drawn wander is seeded, so the same course always draws the same page.

## Layered Wood

The course as a laser-cut wooden wall map (`MapThemeKind.LayeredWood`, `LayeredWoodRenderer.cs` and `LayeredWoodRenderer.Sheet.cs`, CLI `--theme wood`). It follows the layered maps of The Golf Project Co., and every page prints "Inspired by @thegolfprojectco". Everything is drawn from the course file and in code; no reference artwork, club logo or lettering is used.

- **Page:** 14 × 11 in landscape in a grey wooden frame. PNG at 300 dpi (4200 × 3300 px), and a PDF with vector lettering over a picture of the wood. The lettering is Quicksand (`fonts/wood`).
- **The layers:** the land is bare birch. Each other board is seen down through a burnt-edged opening with a shadow from the upper left, in this order: sea (two depths), rough, fairway, ponds and creeks (two depths, cut through the turf), then bunkers in dark brown. The tree sheet lies on top. Lines of play, greens, tees, numbers and lettering are engraved.
- **Wood:** the grain is made in code (`WoodGrain`) from fixed seeds, one board per layer.
- **Placing:** the renderer tries turns up to 90° either way from north-up and keeps the largest scale at which no line of play, tee, green, fairway or bunker near play lies under the title or the facts corner (`IsOpen`). `--north-up` keeps north at the top. Scale stops at 1.5 page units to a metre, so a course of a few holes isn't blown up.
- **Rough:** a dark green collar 10.5 to 26 m wide round the fairways, following drawn rough where there is some. It is a design choice, not the course's whole rough.
- **Cut to size:** outlines are rounded like a cutter's path (`PageMask`). Gaps in rough and sand under 1,500 sq m are filled, unless fairway or green shows there. No bunker is left off.
- **Trees:** a crown for each placed tree within 120 m of a line of play, unless it is already under another crown or has no room beside the turf, sand, water or tees. Crowns that touch join into one sheet. Bushes are never drawn as trees.
- **Numbers:** on the hole's own fairway where there's room, else on bare birch beside the line of play.
- **Lettering:** the course name, the place lines (or the subtitle), a north arrow, then length, par and the designer (left out when there is no credit). The original's rating and slope aren't in the course file, so neither prints. The scorecard along the foot adds up from the holes; a course with no holes has none.
- **Clubhouse:** a plain symbol where the first clubhouse near play stands, left off if there's no room.
- **Left off:** paths, waste areas, rocks and the club logo.

## RGD Style 3 (site plan)

A painted overall site plan after Renaissance Golf Design's (`MapThemeKind.SitePlan`, `SitePlanRenderer.cs`, `SitePlanRenderer.Sheet.cs` and `PaintedLand.cs`, CLI `--theme rgd3`). Every page prints "Inspired by RGD", as RGD Style 2 does. Everything is drawn from the course file and in code; none of the original artwork is used.

- **Page:** 14 × 11 in landscape. PNG at 300 dpi (4200 × 3300 px), and a PDF with vector lines of play and lettering over a picture of the painting. The lettering is Federo (`fonts/plansheet`).
- **The land** is an island reaching 95 m past the golf, fading through a white glow into rose plaster paper. It is lit from the upper right: gold, olive and rust on the lit side, dark strokes running downhill on the shaded side, pale ridge lines, and rosier ground near the holes. The shading follows the replayed terrain and is exaggerated to suit the course's own relief, up to a limit so flat ground stays flat.
- **Contours** in brown over everything, every fifth heavier, darker green on the fairways. The interval is the first of 0.5, 1, 2, 5, 10 and 20 m that gives no more than 45 over the land shown.
- **The golf** is flat: fairways in mid green, greens lime, bunkers white, tees dark green pads (a stand-in size, since the file has tee spots only). Mown rough is a thin sage wash; rough inside a fairway shows through it. Ponds, creeks and sea are blue with an ink edge.
- **Trees** are inked clumps, one for each placed tree within 120 m of a line of play that stands on the painted land. Bushes are never drawn as trees; they darken the ground where they stand.
- **Clubhouse:** the first one near play, with a pointer and a label where there's room. A clubhouse put together from modular pieces is found too (the piece named Clubhouse and the walls within 45 m of it). The outline is an estimate, since the file holds no building sizes.
- **Placing:** north stays up unless turning the course draws it at least 20% larger, and the arrow turns with it. The lettering moves to the right side when that draws the course at least 5% larger. `--north-up` never turns it.
- **Lettering:** north arrow, course name, place lines, par and the rise from the lowest to the highest ground on the land shown, the scorecard by nines with up to three tee sets (the shortest and longest when there are more), "OVERALL SITE PLAN", and the designer when there is a credit. A course with no holes has no scorecard.
- **Left off:** waste areas, rocks, the wind rose and the club logo.

## Coore & Crenshaw

A grey pencil routing plan seen at an angle (`MapThemeKind.CooreCrenshaw`, `CooreCrenshawRenderer.cs` and `CooreCrenshawRenderer.Sheet.cs`, CLI `--theme coore`). It follows the routing plans of Coore & Crenshaw, and every page prints "Inspired by the routing plans of Coore & Crenshaw". Everything is drawn from the course file and in code; no reference artwork, logo or lettering is used. The hole illustration look of the same name is separate.

- **Page:** 17 × 11 in landscape on white paper, black, white and grey only, with no frame. PNG at 300 dpi (5100 × 3300 px), and a PDF of vector lines over a soft picture of the pencil tone. The PDF leaves out the paper's fine grain and the breaks in the contours.
- **View:** from about 44° above the horizon (`Foreshortening` 0.70), with true heights, turned to draw the course as large as it goes (`--north-up` looks north). A course of a few holes stops at 1.6 page units to a metre.
- **The land:** fine broken contours, every fifth a little heavier, at the first of 1, 2, 5 and 10 m that gives no more than 60 over the relief round the golf. The land fades into the paper 60 to 210 m from the golf, along a wandering line.
- **Holes:** fairways and green surrounds as one flat grey shape with a ragged ink edge (`Ragged`), darker greens, and sand as bare paper with a thin lip, joined over gaps up to 4 m. A small pad at each tee set. Golf more than 60 m from a line of play is left off, except practice golf by the first tee and last green. Painted fairway and waste are not drawn, and `--waste` has no effect.
- **Grass strokes:** loose strokes where grasses are placed, running along the contour: close and dark beside the golf, sparse further out. A course with next to no placed grass gets strokes on its steeper ground instead.
- **Planting:** placed trees stand upright as close as they were planted (5,000 at most, thinned past that) and never over a green, with soft shade under them, so a wood is a mass and an open stand stays open. Broadleaf trees are round-headed, conifers narrow. A bush is a short dash, never a tree. Scatter groups and planted areas store no positions, so their plants are spread at random inside them.
- **Water:** ponds, creeks and walled water are bare paper with an ink bank and a few ripples. The shore is one thin line, and the sea is bare paper.
- **Tracks and buildings:** paths and roads as a white strip between two lines; a road that carries on past the drawing ends in an open arrowhead. A clubhouse is a plain block, not its real outline.
- **Lines of play:** from the back and front tees to the turn and the green, with a tick at each turn and a flag. Circled numbers sit on or beside the line, clear of greens, sand, tees and each other. Up to two greens no hole plays to are lettered PRACTICE.
- **Foot:** the course name, the place lines (or "COURSE ROUTING"), "Designed by" the credit when there is one, the style credit and the "Created using" note, then the card: up to four tee sets, longest first, and par. Out, in and total are summed from the holes. The lettering is Architects Daughter (`fonts/sketches`).

The hand-drawn wander is seeded from the course name, so the same course always draws the same page.

## San Isidro

A black ink and stipple plan (`MapThemeKind.SanIsidro`, `SanIsidroRenderer.cs` and `SanIsidroRenderer.Sheet.cs`, CLI `--theme sanisidro`). It follows Dr. Alister MacKenzie's 1930 plan for San Isidro, and every page prints "Inspired by San Isidro, Dr. A. MacKenzie, 1930". Everything is drawn from the course file and in code; none of the plan's artwork or lettering is used. MacKenzie Sketch is a separate style.

- **Page:** 14 × 11 in landscape, black ink on near-white paper with no frame. PNG at 300 dpi (4200 × 3300 px) and a vector PDF. The course is turned to draw as large as it goes clear of the title, table, compass and scale (`--north-up` looks north). A course of a few holes stops at 1.1 page units to a metre.
- **Fairways:** a pale grey at 11% strength with no outline, under all the ink, so dots and planting show through.
- **Greens and sand:** bare paper with an ink edge, ringed by short spikes that are longer where the ground falls away. Bunker pieces join over gaps up to 4 m. Painted waste is not drawn, and `--waste` has no effect.
- **Banks:** steep ground near the lines of play is inked with a crest line and tapering strokes running downhill: slopes over 20%, and no more than about the steepest tenth.
- **Planting:** a tree is a ring with a shaded side and a short tail, a bush a smaller ring. They are thinned where they crowd and kept off greens and sand. Scatter groups and planted areas store no positions, so their plants are spread at random inside them.
- **Water:** sea, ponds, creeks and walled water in close, even dots inside an ink shore. A wide sea thins out to bare paper.
- **Dots on the land:** thin near the golf and thicker toward the page edge and where grasses are placed.
- **Lines of play:** one thin line a hole from the back tee through its turns to a small square flag, with a hooked mark at each tee set drawn and a bold number beside the line. The clubhouse is a crossed square, not its real outline. Paths and roads are left out.
- **Table:** par and the yards from the longest and shortest tee sets, with out, in and total summed from the holes. Tee names come from the Holes card. A course with no holes has no table.
- **Lettering:** Josefin Sans (`fonts/plansheet`) and Old Standard (`fonts/sketches`), and a 16-point compass whose longest ray is the game's north.

The hand-drawn wander is seeded from the course name, so the same course always draws the same page.

## Home Course Prints

A flat, quiet wall print (`MapThemeKind.HomeCoursePrints`, `HomeCoursePrintsRenderer.cs` and `HomeCoursePrintsRenderer.Sheet.cs`, CLI `--theme homecourseprints`). It follows the prints of homecourseprints.com, and every page prints "Inspired by Home Course Prints". Everything is drawn from the course file and in code; none of the original artwork is used.

- **Page:** 12 × 16 in on cream paper in a thin frame, upright or wide, whichever draws the course larger (`--landscape` and `--portrait` choose). PNG at 300 dpi (3600 × 4800 px) and a vector PDF.
- **Placing:** the course is turned to draw as large as it goes clear of the north arrow. North stays within 45° of up unless turning further draws the course over 8% larger (`--north-up` never turns it). A course of a few holes stops at 1.2 page units to a metre.
- **The land:** pale green ground reaching 40 m past the lines of play, a little past fairways, greens, sand, ponds and tees, with gaps between holes up to 200 m filled. It is worked out from the golf; it is not a property line.
- **Sea:** where the sea is within about 100 m, the land runs on to the shore, with a band of sea about 42 m wide beside it. The rest of the sea is bare paper.
- **Golf:** flat fairways, greens and sand with a thin darker edge. Bunker pieces join over gaps up to 4 m. Tees are small ovals of a stand-in size, since the file has tee spots only. Ponds, creeks and walled water within 60 m of play are blue.
- **Planting:** trees run together into sage masses. Bushes are a paler mass of their own, never drawn as trees. Scatter groups and planted areas store no positions, so their plants are spread at random inside them.
- **Lines of play:** one dashed line a hole from the back tee through its turns to the green, with the number in a dark disc on the back tee, moved a little where it would crowd another number, a green or another hole's line.
- **Lettering:** the course name (Playfair Display), then in Inter the place lines, the designer when there is a credit, and holes, par and yards from the longest tees; north arrow and yard scale. Both faces are in `fonts/homeprint`.
- **Scorecard:** the yards from the longest and shortest tee sets, and par, with out, in and total summed from the holes: one strip on a wide page, a strip for each nine on an upright one. Tee names come from the Holes card. A course with no holes has no scorecard.
- **Left off:** waste areas, contours, buildings, rocks, the wind rose and the club logo.

## Holland Print

Line work in one cream ink on flat dark green (`MapThemeKind.HollandPrint`, `HollandPrintRenderer.cs` and `HollandPrintRenderer.Sheet.cs`, CLI `--theme holland`). It follows a print of Holland Country Club, Michigan (1922-2009), whose maker isn't known here, and every page prints "Inspired by a print of Holland Country Club, Michigan". Everything is drawn from the course file and in code; none of the original artwork is used.

- **Page:** 16 × 12 in in a double frame, wide or upright, whichever draws the course larger (`--landscape` and `--portrait` choose). PNG at 300 dpi (4800 × 3600 px) and a vector PDF.
- **Placing:** the title, scorecard and logo stand in the corners, and the course is turned to draw as large as it goes clear of them. The usual corners (title left, scorecard right, logo at the foot) are kept unless others draw the course about 6% larger, and north stays within 45° of up unless turning further, to any angle, draws it about 7% larger (`--north-up` never turns it). A course of a few holes stops at 1.2 page units to a metre.
- **Golf:** a fairway is an outline that runs on round its solid green. Bunkers are hairlines that stop at the fairway's line, or whole outlines where they lie in it; pieces join over gaps up to 4 m. Practice greens near a hole are drawn too.
- **Tees:** a tee inside a drawn fairway or tee outline shows that outline. Any other is a ring of a stand-in size, since the file has tee spots only.
- **Lines of play:** dots from the back tee through its turns to the green, with the number in a ring near the middle, moved along the line where it would crowd another number, a green, a tee or sand.
- **Water:** a fine check with a thin edge: ponds, creeks and walled water within 60 m of play, and a band of sea about 100 m wide beside the golf. The rest of the sea is left bare.
- **Lettering:** the course name, the place and the designer when there is a credit (PT Serif, in `fonts/ptserif`; the hole numbers are Inter Light). The logo is the course's lockup in its light version.
- **Scorecard:** par and yards from the longest tees, with out, in and total summed from the holes, and one line for the shortest tees. Tee names come from the Holes card. A course with no holes has no scorecard.
- **Left off:** trees, bushes, paths, waste areas, contours, the wind rose, a north arrow and a scale, as on the original; course rating and slope, which the course file doesn't hold.

## Aerial

The whole course seen from the air at a slant, like a small model in late sun, with a scorecard under it (`MapThemeKind.Aerial`, `AerialRenderer.cs`, `AerialRenderer.Scene.cs` and `AerialRenderer.Sheet.cs`, CLI `--theme aerial`). Every page prints "Inspired by Dusenberry GC Design". It is a still picture, drawn from the course file in code; none of the original artwork is used.

- **Page:** 17 × 11 in landscape. PNG at 300 dpi (5100 × 3300 px, about 16 MB). The PDF carries the picture as a JPEG with vector numbers and card, about 2 MB. `--portrait` and `--waste` have no effect.
- **The view:** it stands where the sun lights the land from the side, and moves round to face the shore on a coast. `--north-up` looks due north. The course fills the picture, clear of its edges.
- **Ground:** the shaped terrain on a 2,000 m square, with heights drawn 1.5 times so the shapes read. The land to about 40 m past the golf is sharp and clear, then blurs and pales. Inland, land past the edge of the plot is eased away and isn't from the file.
- **Light:** the course's own sun direction, never lower than 17°, with cast shadows and a little cloud shade that isn't from the file.
- **Colours:** drier and more golden with few trees, greener with many. Fairways, greens, rough outlines, sand, paths and water come from the course's shapes; the grasses are not the game's own colours.
- **Planting:** every placed tree and bush, trees drawn 1.15 times and bushes 1.5 times their size so they show. Scatter groups and planted areas store no positions, so their plants are spread at random inside them.
- **Water:** sea where the ground is below the sea level, and ponds, creeks and walled water laid flat.
- **Numbers and flags:** a number just behind each back tee, moved apart where two would touch, and a flag on each green, drawn larger than life.
- **Scorecard:** par and yards from the longest tees, with out, in and total summed from the holes. A course with no holes has no scorecard.
- **Lettering:** National Park (`fonts/aerial`).
- **Left off:** buildings, rocks, tee boxes without an outline, the wind rose, a north arrow, a scale and the club logo.

The picture is worked out on the processor, not the graphics card, so it is the same on every PC.

## Compass Plaque

The course as a round bronze plaque set in granite, with the scorecard round its rim (`MapThemeKind.CompassPlaque`, `CompassPlaqueRenderer.cs`, `CompassPlaqueRenderer.Sheet.cs` and `CompassPlaqueRenderer.Bronze.cs`, CLI `--theme plaque`). Every page prints "Inspired by gradegolf". Everything is drawn from the course file; none of the original artwork is used.

- **Page:** 12 × 12 in, always north up. PNG at 300 dpi (3600 × 3600 px, about 16 MB). The PDF carries the picture as a JPEG with vector small print, about 3 MB. `--landscape`, `--portrait`, `--north-up` and `--waste` have no effect.
- **Compass rose:** one line a hole, through the middle of the plaque, from its number at the tee end to an arrow at the green end. It points from the back tee straight to the green, whatever the hole does between, and is as long as the hole's yardage; the very shortest are drawn a little longer so they show. Numbers move out or aside to keep clear of each other. The rose sits at the middle of the plaque, not at a place on the course.
- **Course:** fairways, greens, bunkers and a small box for every tee, cut in as thin lines. Practice greens and trees are left off.
- **Landform:** raised and weathered green, at the course's own scale. With sea on the plaque it is the land above the sea. Without, it is the plot's high ground, split from the low at the height that parts the two best; the build log gives that height. Only the largest piece is raised, and it stops at the ring, or at the edge of the plot. A flat plot has none.
- **Flag:** on the last hole's green, shorter where the rim is close.
- **Scorecard:** a cell a hole round the rim, clockwise from north, with par and yards from the longest tees. The totals are under the course's name. A course with no holes has neither.
- **Lettering:** the course's name as large as it goes without covering anything; the designer credit over the year (this year, or `--year`), only when there is a credit. Lora (`fonts/lora`).
- **Not from the file:** the metal, its weathering and scratches, and the stone.
- **Left off:** place lines and coordinates, ponds and creeks, paths, the wind rose, a scale and the club logo.

## FairwayFrame

The course on warm parchment, its dunes softly shaded and fading into bare paper, with the scorecard below (`MapThemeKind.FairwayFrame`, `FairwayFrameRenderer.cs`, `FairwayFrameRenderer.Land.cs` and `FairwayFrameRenderer.Sheet.cs`, CLI `--theme fairwayframe`). Every page prints "Inspired by FairwayFrame". Everything is drawn from the course file; none of the original artwork is used.

- **Page:** 18 × 24 in, always upright. PNG at 300 dpi (5400 × 7200 px, about 34 MB). The PDF carries the ground as a JPEG with the golf and lettering as vectors, about 2 MB. The map turns to draw the course as large as it can, with north never more than a quarter turn from up; `--north-up` stops it turning. `--landscape`, `--portrait` and `--waste` have no effect.
- **Land:** the course's own ground, lit from the page's upper left with its heights exaggerated so gentle dunes show. It is full strength near the golf and fades out between about 40 and 135 m from it. Sea is drawn in slate with a shoreline.
- **Golf:** olive fairways with fine mowing lines, darker greens, stippled bunkers, slate ponds and creeks, and faint paths. A dashed line runs from each back tee to the green. The file has tee spots, not outlines, so the tee pads are a stand-in size. Practice greens are left off.
- **Planting:** trees and bushes near the golf run together into faint patches, not single trees.
- **Numbers:** in a disc behind each back tee, moved aside to keep clear of the golf and each other. One that had to stand off is tied to its tee by a thin line.
- **Under the name:** the place from the Place card, then the designer credit; blank with neither.
- **Scorecard:** par, the longest tees, the shortest tees when there is more than one set, and the handicap (HCP), which comes from [Course difficulty](studio.md), not from the course file. The first build of a save plays every hole for it, which takes several minutes; later builds reuse the result. If it can't be worked out, the line is left off.
- **Lettering:** Lora (`fonts/lora`) for the name and credits, Inter (`fonts/homeprint`) for the rest. The compass takes the corner of the map with the most room.
- **Left off:** the club logo, a scale, the wind rose, course rating and slope.

## Hodge Map

A Victorian engraved plan: the course on old buff paper, its greens named, with a title scroll and the distances set out as a paragraph (`MapThemeKind.HodgeMap`, `HodgeMapRenderer.cs` and its `Places`, `Sheet` and `Scroll` parts, CLI `--theme hodgemap`). Every page prints "After the Hodge Map of St Andrews Links, W. & A. K. Johnston, Edinburgh, 1875". Everything is drawn from the course file; none of the original artwork is used.

- **Page:** 18 × 27 in, always upright. PNG at 300 dpi (5400 × 8100 px, about 40 MB). The PDF carries the paper as a JPEG with every line and letter as vectors, about 5 MB. The scroll and the table each take a clear corner, and the map turns to draw the course as large as it can beside them, with north never more than a quarter turn from up; `--north-up` stops it turning. `--landscape`, `--portrait` and `--waste` have no effect.
- **Golfing ground:** a paler patch round everything mown near play, inside a wandering dotted edge. Fairways are a faint green with no outline. Practice greens are left off.
- **Lines of play:** from an open ring at the back tee to a dot at the green, dashed for the first nine and dotted after that.
- **Bunkers:** ochre, hatched on the upper left lip. The smallest are drawn as one round dot, so they still show.
- **Hillocks:** up to 46 of the rises near play that stand highest above the ground around them (at least 1.5 m), in dotted outline. Any that would run off the map or under the lettering is left out.
- **Names:** each hole's name by its green and its number by its back tee. Names come from the Holes card; a hole with none is called "Third Hole" and so on, as the original calls some of its own. Names move to the clearest spot near their own green, but on a tight course they can cross a line or a bunker.
- **Table:** par and yards from the longest tees, going out, coming home and all together, in miles and yards.
- **Scroll:** the course's name, then "Laid out by" with the designer credit and the place from the Place card; blank with neither.
- **Also shown:** sea with its coastline, ponds and creeks, paths and roads (unless paths are turned off), single trees within about 95 m of the golfing ground, the clubhouse when Studio can tell which building it is, shelters, a compass and a scale of yards. A tree under a name is left out.
- **Lettering:** Old Standard (`fonts/sketches`), with Manufacturing Consent and Bowlby One SC (`fonts/hodge`) on the scroll.
- **Left off:** bushes, the club logo, the wind rose, and the names of bunkers, which the original is known for but the course file doesn't hold.

## Illustrated landscape

The Illustrated theme is Vintage with the land around the holes drawn like an old engraved map (`Landscape`). Everything comes from the course file, and the course is drawn on top, so fairways, greens and bunkers stay clean.

- **Hills:** hachures, short strokes running downhill, from the replayed terrain (2 m cells, as on the terrain map). Slope is measured across 24 m and drawn only above 11 %, so dune humps and gentle ground stay quiet and the big landforms show. Steeper ground gets longer, heavier, darker strokes.
- **Sea:** engraved water lines below the sea level (ocean props' height, else the game's 0 m sea plane): every row in the shallows, every second below 2 m, every third below 6 m. Ponds and creeks keep Vintage's hatch.
- **Trees:** every placed tree ([plant list](plant-list.md)) is a canopy (a centre puff and four lobes) sized by its scale, with a shadow to the lower right, drawn back to front so woods read as massed crowns. Sagan-Khushun has 3,045.
- **Bushes:** a stipple dot per bush (Cassimbo has 4,810).
- **Scale bar** on a parchment panel.
- **Legend:** adds Trees and Hills when the course has them.

The landscape is built once per map and shared by the PNG and the PDF. On Sagan-Khushun and Cassimbo, the Illustrated map builds in about 12 seconds. Its PDF is 6–7 MB, because every hachure is a vector stroke.

## Layout

- **Compass.** Game north is **-Z** (east is -X), fitted from the designer's tee/approach bearings. North-up is a 180 degree rotation of the raw X/Z plane.
- **Auto-rotation.** Every rotation within 90 degrees of north-up is tried, so north always points into the upper half of the page, and the one that fills the map area at the largest scale is kept. Both page orientations are tried, and the better fit wins unless one is forced.
- **Zoom.** The fit uses hole routes, tees, and the parts of features within 60 m of a hole, so outlying shapes don't shrink the map. Paths and roads are drawn only within 45 m of a hole.
Vintage, Modern, Illustrated and Modern Illustrated share one layout (`ScorecardMapRenderer.Strip.cs`); the Plan Sheet keeps its title column and the Routing Plan its title and scorecard boxes.

- **Landscape** (the default, and always for Modern Illustrated) puts the map across the whole page, 10.4 × 6.1 in (10.2 × 5.9 in inside the Vintage frame). Under it, a title column holds the course name, the subtitle and designer credit on one line, and the legend in two columns. Beside that is the **scorecard strip**.
- **Portrait** is chosen only when it draws the course at least 15% larger (or with `--portrait`). The title goes across the top, the map in the middle, then the strip across the page with the totals, credit and legend in a row under it.
- **Scorecard strip:** the holes run 1–9, Out, 10–18, In, Total (a nine-hole course has 1–9 and Total). There is a row for each tee set, longest first and in bold, up to five (a course with more shows its longest five), then a Par row. Tee names come from the Holes card (with a colour dot for Red / Blue / White and the like), else "Tee n", or "Yards" for a single set. With hole names on the Holes card, a Name row follows the hole numbers; each name wraps onto two lines, then shrinks, then is cut with "…" to fit its column. Yardages always come from the course file using the game's own rule, `|tee - waypoints[1]| + route to the green`, which matches `CourseMetadata.teeSetInfos` exactly.
- **Compass rose and wind rose:** a 32-point compass rose turned to game north, and, when the Place card has a wind rose, the rose (north-up, with its mph key, as on the Wind Card) on a 1.7 × 1.5 in panel. Each goes where the least of the course lies under it (grass and green outlines, and points along every route): the top corners and bottom right first, then spots along the map's edges, never the bottom left (the scale bar's corner). The wind rose chooses first, as it needs the most room, and the compass rose keeps clear of it.
- **Hole numbers** sit on the middle of each hole, halfway along the back-tee to green route. If two numbers collide, a label slides along its own hole until it's clear.
- **Scale bar** in yards.

## How features are traced

| Map layer | Source in the `.course` file |
|---|---|
| Fairway / tee corridor | Closed `surfaceSplines2` with surface 2 (fairway), 3 (rough) or 4 (heavy rough) |
| Greens | Closed surface-1 splines |
| Turf lines | Open fairway, rough and heavy rough splines at their own width, fairway over rough (`TurfLines`). Slits under about 2 m between fairways close, as the game's fairway runs about 1 m past its outline, but never within 3 m of sand, where the strip of rough is meant. Any wider patch the fairway is drawn round stays open. Every map, hole look, yardage page, the 3D view and the simulator use the same shapes. |
| Bunkers | Closed surface-0 splines, open surface-0 splines (ribbons) and surface-0 paint brushes, **merged**: rasterised at 0.35 m, morphologically closed (grow by R, fuse, shrink by R; R = half the merge distance) so gaps and pinholes under about 10 m fill, lightly rounded, and traced back to smooth outlines. The closing may not bridge across fairways or greens, except within 1 m of a real bunker piece |
| Waste areas | Surface-15 splines, ribbons and brushes (drawn only with `--waste`) |
| Water | Closed surface-10 splines and open ones at least 4 m wide (narrower ones are walking paths). Also ponds and creeks from `water[]` (water planes and painted streams) and from the designer's running-water and body-of-water tools (object paths), all traced by `WaterTracer`: those reaching within 60 m of play are drawn whole with dry islands and count towards the page extent, and ponds out in the scenery are left off. Cassimbo has none. |
| Cart paths / roads | Open surface-7 / surface-8 splines |
| Tee pads | A 5 × 9 m pad at each tee marker, aligned with the hole |
| Ball flight | Back tee → `holes3[].waypoints[1..]` |

**How the surface IDs were identified.** Surfaces 0/1/2/3/4/7 are consistent across every sample course. Surface 10, once read as water, is path slot 3 (mulch, pine straw): open ones are drawn as paths, filled ones as path areas in the 3D view. Surfaces 8 and 15 were identified by matching Cassimbo's layers against an in-game overhead capture; 18 comes from the designers who use it:

- **18** is surface weathering, splines and brushes alike: a colour tint over the ground beneath, not a playing surface, so it is not drawn. drgnslyr221 uses it for bare ground on Devil's Perch. On Cassimbo, "reverse weathering" splines along the fairway edges carry the green out over brown heavy rough. From overhead they look like a lighter fairway cut, which is how this page first read them.
- **15** is the grey waste scrub.
- **8** is the winding service road.

Surfaces 14, 16 and 17 appear only as a few brushes and are not drawn yet.

## Known limits

- Brush footprints are treated as circles, since the game's brush shapes aren't stored in the file. Merging hides this at map scale.
- A 10 m merge can join genuinely separate bunkers that sit close together: Sangoma's pot complexes, painted as dabs, print as one big bunker. Choose 4 m for such a course (Studio: Course setup, Bunker merge; CLI: `--bunker-merge 4`). It can't be the default: Cassimbo's sand areas are painted as scattered dabs and turn to lace below about 8 m, and some of Devil's Perch's bunkers break into dots at 4 m.
- Game-generated greens (no spline) aren't drawn.
- Hole-number placement is greedy. Very crowded junctions can still sit close together.

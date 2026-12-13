# Hole illustrations

One illustrated plate per hole, in any of seven looks: watercolour and ink (below), Coore & Crenshaw pencil (see **Coore & Crenshaw look**), Fried Egg ink and washes on a landscape page (see **Fried Egg look**), Charcoal mixed media on an 18 × 24 in portrait page (see **Charcoal look**) Engraved flow-hatched pen work on an 11 × 14 in portrait page (see **Engraved look**), Raynor coloured pencil on 30-yard grid paper (see **Raynor look**) and Field Guide topographic hole maps (see **Field Guide look**). The watercolour plate is on US Letter portrait (8.5 × 11 in), after the hole plates posted by Jim Ryan (`jimryangcdesign`), such as the Wakonda Club plates illustrated by Tyler J. Rae, and every plate credits both in its footer, before the designer credit, the same way the Plan Sheet scorecard map credits the RGD Artworks Course Graphics Dept.

Every look draws the hole's own surfaces, decided as on the [yardage book](yardage-book.md) (where other holes' shapes are faded): one green, the one holding the pin, so a practice green by the tee and its apron and bunkers are not the hole's; and a neighbour's fairway that passes near the line but mostly lies by the neighbour's line stays the neighbour's.

```
pga2k25 illustrations <file.course> [-o <dir>] [--holes 1,4,11] [--png] [--no-pdf] [--waste]
                      [--credit "NAME"] [--year 2026] [--look watercolour|coore|fried-egg|charcoal|engraved|raynor|field-guide] [--verbose]
                      [--seed-offset N] [--layers]          (Charcoal)
```

Output: `<course> - Hole Illustrations.pdf` (one plate per page) and, with `--png`, `<course> - Hole Illustrations/Hole_NN.png` at 300 dpi (2550 × 3300 px). The Studio builds both from **Products → Hole illustrations**, with the designer credit from Settings.

Tee set names and hole names come from `Holes.json` in the output folder (the Studio's Holes card). Every number comes from the course file.

## What the plate shows

The plate is the yardage book's per-hole geometry (`HoleAnalysis`) with almost all of the yardage detail left out: no distance arcs, carries, widths, spot heights, green depth or north arrow.

- **Header:** the course name in spaced capitals, the hole's name in italic under it (only when the Holes card has one; there's never a placeholder), and `HOLE NO. n`, `PAR p` and the back-tee yards on the right.
- **Ruler:** a tick every 50 yds up the left side, `0 YDS.` at the back tee. The ruler is fitted to each hole: its top is the back-tee yards plus 30, rounded up to the next 50 (Cassimbo H5 218 yds → 250, H1 374 → 450, H7 629 → 700). The map is drawn at the ruler's scale, so plates of the same par don't share a scale. Ticks measure straight up the page from the back tee, as on the Wakonda plates; they are not distances along a dogleg. On Cassimbo H5 the green sits at 207 on the ruler: 218 yds along the line of play, which bends at an aim point.
- **Art:** play runs up the page (the yardage book's rotation), centred on the line of play's spread. A sage rough wash wraps this hole's fairways, greens, tees, bunkers and the line of play (buffered 28 yds), with a ragged edge 32 yds out; other holes' surfaces, planting, rock and paths fade into the paper beyond it. Then, in order: water, other holes' fairways and sand (pale, unlined), fairways (straw, 12-yd mow bands, faint contour hatching, one ink line round the union), tee pads (5 × 9 m), tree masses (scalloped canopies with a cast shadow and leaf speckle), rock outcrops, paths (white ribbons with grey edges), waste, bunkers, greens (blush pink inside a collar, the firmest ink line) and the dashed line of play from the back tee through the aim points to the green centre.
- **Bunkers:** white sand with stipple, a grey lip, a wobbled ink edge and a hachured face on the side the player looks into: toward the green for a bunker within 45 yds of the green centre, else toward the back tee.
- **Waste:** a merged bunker over 1,500 sq yd (Cassimbo H1 and H5's sandy expanses) is drawn as waste: a peach wash, sparse stipple and a soft line, no hachures. `--waste` also draws surface-15 waste areas this way.
- **Footer:** "AFTER THE HOLE PLATES OF JIM RYAN · ILLUSTRATED BY TYLER J. RAE", then "DESIGNED BY *credit* · *year*" when a credit is set, then "PGA TOUR 2K25 · ILLUSTRATED FROM THE COURSE FILE" and the studio's "Created using Alex Fleming's Course Designer Studio" note; the tee sets and their yards on the right.

Type is Lora only (bundled in `fonts/lora`; Georgia if it's missing, which the build log says).

## How it's drawn

The art is raster, the type is vector. `HoleIllustrationRenderer` renders the art zone (x 147–806, y 132–973 in page units of 1/100 in) at 300 dpi in float RGB over white paper (`WatercolourCanvas`, in `Pga2K25.Maps` since 2.8.0 and shared with the Course Portrait scorecard map): masks rasterised from the projected shapes, three seeded value-noise fields, Gaussian blur, a Euclidean distance transform for the rough corridor and its fade, multiply washes with pigment pooling at the edges, opaque covers, and ink drawn with Skia and composited in. The noise and every random choice are seeded by the hole number, so a hole renders the same pixels every time. The art feathers to paper inside the zone's edges (more tightly under the tee).

The PDF embeds each plate's art as a JPEG (quality 90) and draws the frame, ruler and every word as vectors on top, so the text is sharp and selectable. A plate is about 0.5 MB.

The hole analysis is the yardage book's, with 30 m behind the tee and 45 m past the green, its window widened and lengthened to cover the whole art zone at the plate's scale (`HoleIllustrationBuilder.Analyze`).

## Coore & Crenshaw look

Added in 3.6.0: graphite pencil on cream, after Coore & Crenshaw's hand-drawn hole sketches (`SketchPlateRenderer`, `IllustrationLook.CooreCrenshaw`, CLI `--look coore`). In Studio the Hole illustrations page has a **Styles to build** tick for each look, like the scorecard maps (none ticked to start with, saved per course in `CourseExtras.IllustrationLooks`; with none ticked a build skips hole illustrations and says so in the log). Each look writes its own files: `<course> - Hole Illustrations (Coore & Crenshaw).pdf` and `<course> - Hole Illustrations (Coore & Crenshaw)/Hole_NN (Coore & Crenshaw).png`, so a course can have both. Same page size, scale and geometry as the watercolour plate.

- **Fairway:** one heavy wobbling pencil outline round graphite shading (a tile of slanted strokes). **Green:** drawn over everything else, on fresh paper so no fairway line or shading shows through it; denser graphite, the heaviest outline, a flag on the first pin.
- **Bunkers:** paper inside with a light stipple and a heavy lip on the face the player looks into (toward the green within 45 yds of it, else toward the tee). A sandy expanse over 1,500 sq yd is drawn lightly as waste: sparse stipple and a soft line.
- **Tees:** shaded pads marked T. **Pines** as asterisks, other trees as scribbled rings (near play only). Water as an outline with level strokes.
- **Slopes:** short strokes running downhill wherever the ground falls more than 7 %, longer, heavier and darker the steeper, lighter on the fairway and fading out 34–62 yds from the line of play. From the hole analysis's heightfield.
- **Page:** no frame or ruler; the drawing is centred across the page by where its pencil is. A hand-lettered caption (Architects Daughter, from `fonts/sketches`) at the bottom right: the course, the hole's name when the Holes card has one, `HOLE NO. n` and `yards YARDS PAR p`. At the bottom left: "IN THE STYLE OF COORE & CRENSHAW'S HOLE SKETCHES", the designer credit and year, and the Studio note.
- The art is a raster; the caption and credits are vector. Seeded by the hole number, so a plate renders the same pixels every time.

## Tests

`HoleIllustrationTests`: the ruler formula; the back tee on the `0 YDS.` line and the green at its up-page yards on Cassimbo H1, H5 and H7; the hole-name line only when a name is given; byte-identical re-renders; no art at the zone's edges; and a built PDF set in Lora with a PNG per hole.

## Fried Egg look

Added in 4.3.0: ink and flat washes on yellow paper, inspired by Fried Egg Golf's hole sketches (`FriedEggPlateRenderer`, `IllustrationLook.FriedEgg`, CLI `--look fried-egg`; a **Fried Egg** tick under **Styles to build**). It writes `<course> - Hole Illustrations (Fried Egg).pdf` and `<course> - Hole Illustrations (Fried Egg)/Hole_NN (Fried Egg).png`.

- **Page:** landscape, 15 × 10 in for every hole (4500 × 3000 px). Play runs left to right: the hole is turned a quarter turn from the yardage book's rotation, so the player's right is down the page. Each hole is fitted to the page (its length plus 75 m across, its lateral spread plus 110 m down), so holes don't share a scale.
- **Turf:** rough within 45 yds of the line of play in a pale olive, fairway over it in a deeper olive, the ground's rise and fall shaded into both from the heightfield. Each outline stops where the surface over it starts: rough under fairway, both under the green.
- **Slopes:** combs of short ink strokes hanging downhill from 0.5 m contour lines wherever the ground falls more than 12 % (the contours themselves aren't drawn); fainter on the turf, fading out 35–55 yds from play.
- **Bunkers:** ochre with a stipple, an ink edge and a fringe of short strokes on the face the player looks into. Sand over 1,500 sq yd is a pale waste with a light stipple and a soft edge.
- **Green:** drawn last, over everything: a pale wash, 6 in contour rings, fall arrows, the firmest line, a flag on the first pin. Tees as small olive pads.
- **Around the hole:** fescue tufts on the paper, thinning out away from play; trees and bushes near play as scalloped crowns (never on the fairway or green); rock outcrops in pale stone; water and walled water. The art fades into the paper at its edges.
- **Type:** Lora italic: the course and its place lines top left (`PGA TOUR 2K25` when the course has no place), `Hole n · Par p` and the back-tee yards top right with the hole's name under them, the designer credit and year bottom left, and the course seal (when the course has a logo), "Inspired by Fried Egg Golf" and the Studio note bottom right. Small handwritten yardages (Caveat) along the top every 100 yds, or every 50 on a hole of 260 yds or less, measured straight across the page from the back tee.
- The art is a raster; the type is vector. Seeded by the hole number, so a plate renders the same pixels every time.

## Charcoal look

A mixed-media plate, illustration style inspired by Charcoal Golf (@charcoalgolf) (`CharcoalPlateRenderer`, `IllustrationLook.Charcoal`, CLI `--look charcoal`; a **Charcoal** tick under **Styles to build**). It writes `<course> - Hole Illustrations (Charcoal).pdf` and `<course> - Hole Illustrations (Charcoal)/Hole_NN (Charcoal).png`. The look is built procedurally from the hole data: no Charcoal Golf artwork or lettering is traced, sampled or embedded, and no signature is drawn.

- **Page:** portrait 18 × 24 in (5400 × 7200 px at 300 dpi). Green at the top, tees at the bottom, the turf set a little left of centre and fitted to about 68% of the page height, so plates don't share a scale. The right side is left open for the title.
- **Turf:** reworked in 5.7 after more Charcoal Golf plates (a Prairie Dunes sheet): the fairway reads inside the rough, as on the originals.
  - **Rough:** a deep blue-green corridor hugging the fairway: about 18 yds either side of the line of play, 14 yds past the fairway's edge and round the green (28 yds round a par 3's green). The ring round the fairway and green is always drawn, whether or not the course draws rough there (the game's ground outside the splines is rough); the course's own rough is drawn only inside that reach and stops short of the tees. Neither crosses water. The edge swells every 30 to 40 yds and is ragged every 6 or 7. Slivers under 10 yds wide and scraps under 20 yds across are dropped. The wash is laid as paint: mottling, brushwork along the hole, pigment grain and a dark, irregular rim where it pooled.
  - **Fairway:** the hole's fairways, each whole and true to its spline, laid over the rough in a pale yellow-green with a light mottle, soft brushwork up the hole, a darker pool just inside the edge and a fine ink line. A fairway another hole mostly owns (under half its outline within 75 yds of this hole's line) is left out rather than cut to fit.
  - **Halo:** an ochre, sienna and lavender stain feathers out from the edge into the paper, with hundreds of thin pencil, sienna and ink scratches flicked outward like grass (mostly short, a few long, now and then one laid along the edge).
- **Tees:** each tee spot is a small rounded island (spots within 9 m share one), about 7 × 11 m and never under 9 × 13 pt, with a rough rim, a pale top and a slightly wobbly ink line. Pads that would touch are pushed apart, so a staggered set reads as separate islands. They float on the paper with no band joining them to the fairway; where the course draws fairway under the tees, that fairway and its ring of rough are drawn.
- **Green:** the palest, cleanest shape: a pale wash with a darker collar, a smooth double outline and a small flag tick.
- **Bunkers:** near-white with a jagged lip, a lavender shadow under the lip on the upper-left side (light from the upper left), heavy ink and a short hatch on the far lip (away from the tee) and a mostly lavender bleed round them. Sand over 1,500 sq yd is drawn as a scalloped white waste field. Water is a blue-grey wash with a darker edge.
- **Ink:** wobbly contours with a thinner second pass along part of the length and short gaps; 45° hatching inside the edge all round, deeper and denser on the shadow side; clustered hair strokes; two to five seismograph lines running off the left and right edges into a burst of peaks. Trees near play are dark starbursts; a lone big tree is a pencil circle labelled TREE.
- **Behind and on top:** a near-white paper, pencil construction lines and topo arcs, dry-brush wash bands behind the title and rulers, ten to twenty-two paint drips with bulb ends, ochre and grey splatter and a paper grain. Since 5.7 there are no translucent circles and no mowing checker (the `--no-mowing` option is gone).
- **Type:** Studio's own single-stroke capitals (`StrokeCaps`), drawn with a seeded wobble on guide rules. A yardage ruler for each tee set from the margin to its tee, "NNN YDS" at the outer end, with a drop line when two rulers would share a height. The title block in the open side, placed so it touches neither turf nor tees: the course name, `NO. n  PAR p`, and the hole's name in Lora italic when the Holes card has one. The designer credit and year on a short rule under it. Along the bottom margin: "ILLUSTRATION STYLE INSPIRED BY CHARCOAL GOLF (@CHARCOALGOLF)" and the Studio note.
- **Seed:** every chance the plate takes is seeded from the hole (its number and back-tee position), so a render is identical each time. `--seed-offset N` (`IllustrationOptions.SeedOffset`) rerolls it.
- **Layer contact sheet:** `--layers` writes `Hole_NN (Charcoal) - layers.png` beside each PNG: a thumbnail after each band (paper, construction lines, wash bands, earth halo, rough wash, fairway wash, water, green wash, bunkers, hatching, contours, scratches, hair strokes, seismographs, trees, tees, green ink, drips, splatter, grain), the finished page, then each band alone. It comes from one render, through `CharcoalPlateRenderer.OnBand`.
- Colours, weights and counts are in `CharcoalPlateRenderer.Style`. The art is a raster; the rulers and lettering are vector.

## Engraved look

Added in 4.4.0, brought to the Charcoal plate's true shapes in 5.0: flow-hatched pen work on sandy dune ground, inspired by engraved hole maps (`EngravedPlateRenderer`, `IllustrationLook.Engraved`, CLI `--look engraved`; an **Engraved** tick under **Styles to build**). It writes `<course> - Hole Illustrations (Engraved).pdf` and `<course> - Hole Illustrations (Engraved)/Hole_NN (Engraved).png`.

- **Page:** portrait 11 × 14 in (3300 × 4200 px). Green at the top, the hole fitted to about 86% of the page height, a little right of centre, so plates don't share a scale.
- **Ground:** a sandy paper, mottled, covered in fine specks and short dry strokes. Dark scrub clumps built from many small dabs stand round the course's trees and bushes and are scattered over the dunes, a few in blue-black.
- **Turf:** one body, kept on the page, from the course's own outlines (since 5.0):
  - **Fairways and the green** are drawn whole, as their splines outline them, never cut to fit. A fairway with less than half its outline within 75 yds of the line of play is another hole's and is left out (`CharcoalPlateRenderer.ShowsFairway`).
  - **Rough** is drawn within 35 yds of the line of play and 18 yds of every tee, so rough the course draws round a tee stays and the tee pad sits on it. Slivers under 5 yds wide and pieces under 20 yds across that the cut leaves are dropped; a narrow neck of rough the course draws is kept. (Charcoal starts its rough past the front tee; on a tester's course with far-spread tees that dropped about 150 yds of real rough, so Engraved doesn't.)
  - **Strokes:** thousands of long pen strokes run along the line of play and turn to follow the ground's contours where it slopes, toned by a patch map into light and dark streaks with olive-brown earth, darker where the turf meets sand and dunes. Fairway strokes are a shade lighter than the rough round them.
  - **Green:** a lighter under-colour, strokes swirling round its centre, a dark collar just inside its edge and a firmer ink line. A fine ink line runs round turf and sand.
- **Tees:** an inked pad of turf strokes per tee spot (tees within 4 m share one), 5 × 9 m along the line of play. Where neither rough nor fairway reaches the tees, a pale band of light strokes runs from them up the line of play to the turf, under it; none is drawn across water or onto a green (`CharcoalPlateRenderer.TeeBand`).
- **No turf in the file:** a hole whose course file draws no fairway, rough or green still gets its tee pads, its line of play dashed in ink and a ring at the pin, not a blank page.
- **Shapes for checking:** `EngravedPlateRenderer.OnShape` is called with each settled shape in raster pixels ("fairway", "rough", "green", "tee band", "tee pads", "turf"). The cartouche keeps clear of the turf, the tee band and the pads.
- **Sand:** pale cream with faint parallel strokes and a soft darker edge. Sand over 1,500 sq yd is drawn only near play. **Water:** blue-black hatching. **Paths:** a fine double line.
- **Cartouche:** bottom left, a framed panel with stepped corners in Lora: the course, the hole's name in italic when the Holes card has one, `Hole n`, the back-tee yards, `Par p` and `Architect: credit` when a designer credit is set. Bottom right: "Inspired by engraved hole maps" and the Studio note.
- **Seed:** seeded from the hole (its number and back-tee position) and `--seed-offset`, so a render is identical each time. A plate takes about a minute: the turf is many thousands of strokes.

## Raynor look

Added in 5.5 (spec: Raynor hole plate template, 11 Dec 2026): coloured pencil on faint grid paper, after Seth Raynor's drawing of holes 3 to 7 at Ocean Links, Newport (Beinecke Library, Yale), the only known Raynor sheet of single holes on grid paper (`RaynorPlateRenderer`, `IllustrationLook.Raynor`, CLI `--look raynor`; a **Raynor** tick under **Styles to build**). It writes `<course> - Hole Illustrations (Raynor).pdf` and `<course> - Hole Illustrations (Raynor)/Hole_NN (Raynor).png` (US Letter portrait, 2550 × 3300 px). What it copies is the restraint: three pencil colours, one straight line, a yardage and a template name.

- **Locked (11 Dec 2026):** one hole per plate; fixed 30-yd squares behind every hole; one pencil-script font for all text; the template name along the line and a "Designed by …" signature; the credit "Inspired by Seth Raynor drawings". **One scale for the whole course**: the longest hole, 40 yds past its green and two squares top and bottom fit the page height, so short holes sit small on their page, as Raynor's 120-yd No. 6 sits beside his 340-yd No. 5. Not carried over: his "For ___" dedication and strike-throughs.
- **Orientation:** the back tee to the first pin runs straight up the centre of the page, whatever the true north; the line stays straight on a dogleg and the fairway bends away from it. A grid line runs through the tee, so the squares count up from it.
- **Drawn:** the fairway in pale mint strokes running up the hole with a soft wavering edge; the green deep green with light cross-hatching and a darker outline; bunkers solid gold with short graphite hachures on the face, the edge facing the tee (all sand as bunkers; Raynor has no waste style); the back tee a small dark-green block; the pin an open circle with the flag leaning right; rough as loose clusters of short upright ticks with the odd scrub asterisk, one square wide round the fairway, green and sand but not along the bare line; neighbouring holes left off.
- **Proposed defaults, open to change:** lettering in Architects Daughter (`--raynor-font caveat` for the looser Caveat); back tee only; water (which the Raynor sheet doesn't show) as level graphite lines, and trees in the rough band as scrub asterisks; the hachured face toward the tee even where the ground says otherwise.
- **Lettering:** "No. N" above the green; the yardage (the back tee's scorecard yards, so plates match the card) left of the line and the template name right of it, reading bottom to top between the tee and the fairway; the signature and credit bottom right, with the studio's attribution line under them. The paper round the lettering is kept clear of ticks.
- **Template names** are entered per hole on the Holes card (the **Template** column, saved as `template` in Holes.json beside the hole's name) and never inferred from the hole's shape; `--template 3=Redan` sets one from the command line. Blank prints nothing.
- **Pencil marks keep their size on the page** (ticks about 1/14 in), whatever the course's scale; only the shapes scale. Plates are seeded by hole, so a plate redraws the same.
- **Not yet:** the hand-placed overlays from the sheet (a hachured ridge across a fairway, horseshoe arcs or a squared plateau in a green), SVG output, and a hole name under "No. N".
- **Tests** (`HoleIllustrationTests`): the line runs up the centre at the course's scale and a plate renders the same twice; the scale fits the longest hole; templates come from the Holes card (and Holes.json keeps them); the build writes its own files at the longest hole's scale; the green covers the fairway outline under it.

## Field Guide look

Added in 5.5: a quiet topographic hole map, after the hole maps on GroundWorthKnowing, and every plate prints "Inspired by GroundWorthKnowing" (`FieldGuidePlateRenderer`, `IllustrationLook.FieldGuide`, CLI `--look field-guide`; a **Field Guide** tick under **Styles to build**). It goes with the Field Guide scorecard map. It writes `<course> - Hole Illustrations (Field Guide).pdf` and `<course> - Hole Illustrations (Field Guide)/Hole_NN (Field Guide).png` (US Letter portrait, 2550 × 3300 px).

- **Orientation:** the back tee to the first pin runs straight up the page, the player's right on the right; the compass shows where north is. Each hole is fitted to its own page: 45 yds below the tee and to each side, 28 yds beyond the green.
- **Ground:** tan contours from the terrain at 1, 2, 5 or 10 ft, whichever gives at most about 60 lines, every fifth darker. Neighbouring holes are drawn faintly.
- **Drawn:** a pale rough halo, trees as faint blobs, the fairway, tee ovals, bunkers with an inner shade, the green with a purple-pennant flag, and a grey line of play.
- **Distance arcs:** short dashed purple arcs from the pin every 50 yds from 100 to 300, reaching 62 yds either side of the line, labelled at the end on the player's right (`PinArcs`, shared with the yardage book's **Distance arcs from the pin** choice).
- **Tee markers:** a pair of small squares at each tee set; the back tee's filled purple.
- **Title panel:** a big purple hole number, the hole name (the Holes card's, else the course name), "PAR n · YYY YARDS" in spaced capitals, the tee sets' yards, "Laid out by" the designer credit, the course name and the style credit.
- **Tests** (`HoleIllustrationTests`): play runs straight up the map inside the map area, contours are drawn, a plate renders the same twice; the player's right stays on the right; the build writes its own files; the green covers the fairway outline under it.

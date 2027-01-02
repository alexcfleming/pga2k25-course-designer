COURSE DESIGNER STUDIO - release 8.9.1
Analysis and print products for PGA TOUR 2K25 course designer files.
By Alex C. Fleming

WHAT IT DOES
Reads your .course files and makes printable products from them:
  - Terrain map: contours, relief and the routing for the whole course
    (PNG and PDF)
  - Hole sheets: a terrain sketch sheet per hole (PNG and PDF)
  - Greens book: slope and fall of every green, and each green in 3D
  - Yardage book, scorecard maps (thirty styles) and course cards
    (including a Wind Card when the course has a wind rose)
  - Hole illustrations: a plate per hole in watercolour (after the hole
    plates of Jim Ryan, illustrated by Tyler J. Rae), Coore & Crenshaw
    pencil, Fried Egg ink and washes on a landscape page, Charcoal
    mixed media, Engraved pen hatching, Raynor coloured pencil on
    grid paper, Field Guide topographic maps, Oblique painted views
    from above and beside the tee, Trent Jones charcoal strips, Stone
    Eagle ink and watercolour, Shackelford gridded sheets with a plan
    of the green or Hazards Book black pen and stipple (PNG and PDF)
  - Course book: a plain-text book of the course, hole by hole, with
    measured hole facts and your notes
  - Construction estimate: what the course might cost to build as a real
    course, with a low / likely / high range (illustrative, not a bid)
  - View from the tee: what the game's tee camera sees of a sketched or
    built hole, with a light pencil sketch of the view (PNG), or every
    hole on one sheet
  - Course variety: the pairs of holes that feel alike, and how the course
    compares with your others (PNG and PDF)
And a Hole design simulator that plays one hole thousands of times, tee
to cup, and values every shot in strokes gained, to test design
changes and read each hole's strategy (with a strategy sheet per hole, a
Fried Egg sheet and a set of 3D pictures),
an Overhead playthrough that plays holes from straight above on a
topographic map (and saves an MP4), and a Routing Lab for trying the
holes in a different playing order (with checks for low sun, wind,
crossing holes and crowded corridors).
It is read only. It never changes or writes a course file. It works
offline: the one online feature (wind data) is off unless you turn it on.

INSTALL
1. Unzip this folder anywhere (for example Documents\Course Designer Studio).
2. Run CourseDesignerStudio.exe. Nothing else needs installing.
   Keep the "fonts" and "estimate" folders next to the exe; the course
   cards, the yardage book, the hole illustrations, the Plan Sheet, Travis,
   MacKenzie, Hanse, Course Record, Club Map, Artisan Plan, OCM Style,
   Hurdzan Style, Strantz Style, Layered Wood, RGD Style 3, Coore &
   Crenshaw, San Isidro and Home Course Prints maps, the view from the tee
   and the construction estimate use them.
3. Windows may show "Windows protected your PC" because the app is not
   signed. Click "More info", then "Run anyway".
Needs 64-bit Windows 10 or 11.

FIRST RUN
The library lists every .course file in
  Documents\My Games\PGA TOUR 2K25\Courses
Products are saved to
  Documents\PGA 2K25 Greens Books\<course name>
Change either folder in Settings (top right of the library).
Also in Settings: "Designer credit". Type your name there to print it on
the products as the course designer. It is blank to start with, and a
blank credit prints nothing. "Allow online wind data" (off to start with)
lets a course fetch real wind records; see Wind rose below.

USING IT
- Open a course from the library to see its home page: what's waiting,
  and every product with its state.
- Map: hover for ground height and slope; pick a hole to centre on it.
- Map options (in the map's Tools menu): area (routing, whole plot or buildable
  ground), contour interval, grid and printed resolution. Lower printed
  resolution means smaller terrain map files.
- Build all products from Course home, or build each one from its page.
- Hole sketches: draw on the printed hole sheets, scan them (a phone
  scanner PDF or photos) and click "Import..." on the map's Hole sketches
  card (Tools menu). Each page is placed by the code printed on it (or, on
  sheets from before 7.2.0, matched to its hole) and your drawing is laid
  on the map where you drew it. Show one hole or all holes (a colour per hole)
  to spot overlaps between holes.
  Your sketch is traced into clean lines (tee, fairway, hazard and green
  edges). Straight shot lines through lettered aim points are set aside;
  tick "Shot lines and aim points" to show them dashed. Scans imported
  with an earlier version show the old pencil image until imported again.
- Hole view: turns and zooms the map to the selected hole's sheet, tee
  at the bottom. "Course" backs out. Mouse wheel zooms, right-drag
  turns the map.
- 3D view (new in 3.5.0): "3D" above the map shows the
  same ground as a 3D model. Drag to orbit, right-drag to move, scroll
  to zoom. Pick a hole to stand behind its tee. See NEW IN 3.5.0.
- Notes: Tools > Add a note, then click the map to pin a build, planting or
  concept note. Notes are saved in Notes.json beside the products.
- Construction estimate: build it from Cards and estimate. The
  report covers the summary and range, a table per hole, scenarios,
  every assumption and price source, and a cut/fill map per hole. Ground
  inside the play splines counts as built; everything else is natural.
  Many prices are placeholders and are marked as such.
- Estimate inputs (a tab of Cards and estimate): set a zone class per hole (how much of
  the ground is natural), the fidelity offset, regional factor,
  contingency and fees, and which course-wide items the course needs
  (0 for no practice range, for example). These are saved for that
  course in Estimate.json beside its products. Unit prices can be
  replaced with quotes (with source and year); those apply to every
  course and are kept in %APPDATA%\CourseDesignerStudio\estimate.
  Everything saves as you type; rebuild the estimate to see it.
- Green sizes (new in 1.4.0): the greens book sheet draws every green
  at one scale, so their sizes compare at a glance, with the square
  footage under each. Each green study page shows how the green differs
  from the course mean and median, its size rank, and its outline length
  against a 100-120 yd target. The course cards add a Green Size Card.
  Only drawn greens count; greens the game generates are left out.
- Ponds and water planes (new in 1.5.0): water planes show only where
  the ground dips below the plane, as in the game, so islands stay dry
  and creeks keep their shape. Shallow creeks dug with lower brushes stay
  joined up. Ponds are tinted by depth and labelled with their level on
  the terrain map and hole sheets. They are also drawn in the yardage
  book and on the scorecard maps.
  The yardage book numbers water like other hazards (front edge and
  carry), including short forced carries off the tee. The hole panel
  lists the water each hole plays over or beside. "Water-plane outlines"
  in Map options shows where lowering the ground would flood. Narrow
  blue paths drawn with the water surface now show as walking paths.
- Measurements: type in-game measure-tool readings (for example +13'6")
  to check the terrain model against the game, or (new in 2.7.0) draw
  measure lines in the designer and save: they're read from the course
  file.
- Publish readiness (new in 1.6.0, left menu): the course QA and tour
  checklist in the Studio. The course file answers what it can:
  scorecard and tee totals, same-par runs, drivable par 4s and the par-5
  test (enter your test drive in Limits), green size and landing width
  against the course median, elevation, green relief, lines of play near
  other greens, green speed (as Stimp), fringe and lighting. Mark a flag
  "deliberate" with your reason, or fix it, save in the designer and press
  "Refresh". Tick the judgement calls by hole and by stage, set pin
  difficulty, and track playtest winds, tees and pins. Progress saves as
  you go in Readiness.json beside the products. "Import checklist
  backup..." brings in the HTML checklist's Export backup. "Sign off this
  version" ties the sign-off to the course file, and "Export record"
  writes a dated, printable record of the whole checklist when the course
  is done. Every limit can be changed per course.
- Not water in game (new in 1.6.0): if the map shows water somewhere
  that is dry in the game, pick Tools > Mark dry water, then
  click that piece. It's marked with a cross, saved in NotWater.json
  beside the products, and left out of every product you build after
  that. Remove marks under Map options.
- Green-site circles (new in 1.6.0): untick "Green-site circles on drawn
  greens" in Map options to hide the 15-yd circle and fall arrow once a
  hole's green is drawn.
- Quick routing (Routing test before 7.0): pick it from the Tools menu
  to try out a routing quickly. Pick Par 3, Par 4 or Par 5, press on the
  map where the tee goes and drag toward the green. The arrows are fixed
  placeholder lengths (185, 420 and 545 yd) drawn to scale, with a faint
  band showing each par's usual range. Drag an arrow to move it, or drag
  the dashed circle at its head to aim it. The panel adds up total par,
  approximate yards, the walks from each green to the next tee and the
  rise of each hole. Holes number in the order you drop them; the arrow
  buttons in the table renumber them. There is one quick routing per
  course, saved in RoutingTest.json beside the products. "Clear quick
  routing" deletes it. It stays in the Studio and is never printed.
  (1.7.1 fixes walks of 100 yd or more being cut off in the table.)
- Terrain map PDF (new in 1.7.0): building the terrain map now also makes
  a PDF. Contours, routing and labels stay sharp at any zoom or print
  size, and the file is much smaller than the PNG.
- Illustrated scorecard map (new in 1.7.0): a third scorecard style next
  to Vintage and Modern. It keeps Vintage's parchment and scorecard and
  draws the land like an old engraved map: shaded hills, a canopy for
  every tree you placed, stipple for bushes, lines on the sea and a
  compass rose. Building the scorecard map now makes all three styles.
- Routing test doglegs (new in 1.8.0): par 4s bend once at 275 yd, where
  the drive lands, and par 5s bend at 218 and 436 yd. Select a hole and
  drag the dashed circle at the end of a leg to swing it; the legs after
  it follow, and bends snap to 5 degrees. A hole's yards stay the same
  however it bends. "Straighten" takes the bends out.
  Landing zones show the drive area (250-300 yd) on par 4s and 5s, and
  the layup (420-470 yd) on par 5s, each with its rise from the tee.
  Corridors draw a 70 yd band along each hole and flag holes closer than
  100 yd, centre line to centre line (red overlaps, amber tight).
  Back-to-back holes may sit close at the green and the next tee.
  "Landing zones" and "Corridors" switch on the map toolbar; "Ranges" now
  starts off. Routing tests saved by 1.7 open with straight holes.
- Planting (new in 1.8.0): pick "Planting" from the map's Tools menu to see
  the trees, bushes, grass, flowers, walls and fences you placed. Trees
  are drawn at their canopy size, conifers darker ("Trees by type" off
  draws one green). Scatter groups show as dashed circles with their
  count, and planted areas are hatched with an estimate. The Planting
  card counts each layer and lists the tree species. Builds print the
  planting on the terrain map (on by default) and on the hole sheets
  (off by default); hole sheets leave flowers off. Vegetation the game
  generates by itself isn't in the course file and isn't shown.
- Yardage book look (new in 1.8.0): the same information and layout in
  a new style. It has soft fills, gold for yards to the green, rounded
  width tags, a deep green par disc and the Archivo font. Contour lines
  are replaced by a soft hillshade and hachures down the slopes, fainter
  on fairways. Planting is drawn in masses, with conifers darker. The
  designer credit now sits at the bottom right of each page.
- Game budget (new in 1.8.0): the terrain map's side panel shows rough
  Objects and Memory meters for the designer's budget counters, which
  the course file doesn't store. They are estimated from what the file
  holds and fitted to four courses' in-game readings, so treat them as
  a guide; the game's own counters are the real figures.
- Plan Sheet scorecard map (new in 1.9.0): a fourth scorecard style,
  after the hand-drawn course plans of the RGD Artworks Course Graphics
  Dept. (Renaissance Golf Design), who are credited on the sheet before
  the designer credit. The Illustrated map sits in a framed panel beside
  a title column with the course name and scorecard. Red arrows show
  each shot, a dial shows the direction of every hole, and a bar scale
  gives the print ratio. It is always landscape. Building the scorecard
  map now makes all four styles.
- Greens (fixed in 1.9.0): a par 3 whose aim point sits on the green no
  longer collapses that green to a dot in the greens book. A green drawn
  as two overlapping splines is read as one green, so pins stay on it
  and its size and perimeter count the whole green.
- Terrain (improved in 1.9.0): small flatten brushes are read as the
  game's own ground height where they were dabbed. This removes false
  crowns on some greens and fits in-game measurements more closely.
- Place (new in 2.0.0): the Place card at the top of Course setup
  says where the course is, real or invented: up to three place lines
  (for example "Olkhon Island", "Lake Baikal"), a one-line description,
  the sea side (detected from the surf props unless you choose) and the
  prevailing wind. It saves as you type in Place.json beside the
  products. The place lines print under the name on the Plan Sheet map
  and before the terrain map's subtitle, and the course cards take the
  description and sea side from it, and the wind when there is no wind
  rose.
- Locator (new in 2.0.0, on the Place card): "The site" adds a small
  north-up map of the whole plot, its sea and the course to the top of
  the terrain map's panel. "Generated region" invents a landscape round
  the course instead: an island, peninsula, bay, lake shore or inland
  country, its shore turned to face the plot's sea side, with the plot in
  the corner. Pick the shape and size, and press Reroll for another
  coast; the same seed always draws the same coast. Place line 1 names
  the land. It is also drawn faintly behind the Plan Sheet map (untick
  the watermark box to leave it off).
- Wind rose (new in 2.0.0, on the Place card): how often the wind blows
  from each direction, by speed, with the calm hours in the middle.
  "Climate model" invents one for a made-up place: trade winds, maritime
  westerlies, sea-breeze coast, monsoon, inland plains or mountain
  valley, with strength, steadiness and a seed. "Real place" uses ten
  years of hourly wind for a latitude and longitude. To fetch it, turn on
  "Allow online wind data" in Settings, then press "Fetch wind data" on
  the Place card (about 2.5 MB from the free Open-Meteo archive). Nothing
  is fetched until you press it, and the finished rose is saved with the
  course, so it keeps working if you turn the setting off again.
  Builds add a Wind Card to the course cards: the rose, and a table of
  how each hole plays in it (the share of breezy hours into the wind,
  across from the left or right, and downwind), with the holes into the
  wind and downwind. The terrain map's panel shows the rose too, and the
  course data card's wind arrow follows it. The game sets the wind each
  round, so this is a design aid.
- Hole data card (new in 2.0.0): the Hazards and Green Contours & Hole
  Positions columns are filled in from the course file: fairway bunkers
  by carry, cross bunkers, water, greenside bunkers; and each green's
  shape and size, which way it falls, any tier, spine, crown or bowl, and
  where the pins sit. Anything written by hand on the Holes card wins.
  Building the course cards takes about a minute longer for it.
- Printed terrain map: build it, open its PDF or its image from Tools >
  Map options.

NEW IN 8.9.1
- Greens that Studio drew far too steep: on a green levelled many times in
  small patches, Studio could show a deep trench that isn't there. It now
  draws such a green at the heights it was levelled to. Every page and
  view that uses the ground's heights follows. Build a course's products
  again to see the change.
Worth knowing: this was found and fixed on one green. Across 12 courses no
other green changed, and no height has been measured in the game for it
yet. If a green still looks wrong, check it in the game.

NEW IN 8.9.0
- A new scorecard map style, Hodge Map (after the Hodge Map of St Andrews
  Links, W. & A. K. Johnston, Edinburgh, 1875): your course as a Victorian
  engraved plan on old buff paper. A title scroll, a fleur-de-lis compass
  and a scale of yards, every hole named at its green and numbered at its
  tee, and the par and yards set out as a table that adds up in miles and
  yards. 18 x 27 in, PNG and PDF. That makes thirty scorecard map styles.
- A new hole illustration style, Hazards Book (inspired by the drawings in
  Bunkers, Pits & Other Hazards, by Forrest Richardson and Mark Fine): each
  whole hole in black pen and stipple, with its distances. US Letter, PNG
  and PDF. That makes twelve hole illustration styles.
- The golf architect William Watson's plan symbols in two hole styles,
  found from your course's own ground. Trent Jones marks mounds.
  Shackelford marks grassy hollows with their depth, and swales in the plan
  of the green. A page with none of them carries no symbols.
Not checked yet: these changes have not been tried by hand on Windows or
printed on paper, and Hodge Map has not been tried on a real course with
ponds or creeks. Distances on Hazards Book pages are straight lines, so a
figure can differ a little from the yardage book's.

NEW IN 8.8.0
- A new scorecard map style, FairwayFrame (inspired by FairwayFrame): your
  course on warm parchment, its dunes softly shaded and fading into bare
  paper, with numbered holes and the scorecard below. 18 x 24 in, upright,
  PNG and PDF. Its handicap row comes from Course difficulty, so the first
  build of a saved course takes several minutes longer. Later builds reuse
  the result.
- The scorecard map page is shorter, with no look taken out. Vintage and
  Illustrated now share one Vintage tile (Plain, With land). Modern, Modern
  Night and Modern Illustrated share one Modern tile (Plain, With land,
  Night). Tick as many versions as you like. The drawings and file names
  are the same, and your earlier ticks and built maps carry over.
- A course saved by a newer version of the game is now named as such in
  the Library, and the card says the course file is unchanged. Before, it
  could open with trees or surfaces missing and no warning.
Not checked yet: these changes have not been tried by hand on Windows, and
FairwayFrame has not been tried on a real course with ponds or creeks.

NEW IN 8.7.0
- The hole design simulator has a shorter menu, with nothing taken out.
  Under Hole there are now four pages, and the first three have tabs that
  reopen where you left them:
    Strategy         Chosen pin, Every pin and wind, Approach
    Scoring          Every pin (was Summary), Design changes (was
                     Experiments)
    Sheets and film  Strategy sheet and pictures, Drone playthrough
    Record           as before
  The Lines page is now part of Strategy: its aim chart, its map of where
  the shots finish, and each line's best aim, fairway and trouble shares.
- One button, "Grade every pin and wind", replaces "Grade every pin",
  "Wind sweep" and "Grade every condition" for the tee shot. Each cell now
  shows the best line and its expected score. The Approach tab keeps its
  own two buttons.
- A line keeps one colour in every chart and map, and the wide tables no
  longer run off the page.
- Fixed: when a hole was graded for a player on a different tee from the
  one you had chosen, the green's slopes were read in the wrong place, so
  that player's scores were wrong. This also reached strategy sheets, so
  build yours again.
Not checked yet: these changes have not been tried by hand on Windows.

NEW IN 8.6.0
- See the 3D pictures inside Studio (Hole > Strategy). After a build with
  "Also the 3D pictures" ticked they appear in a row under the buttons.
  Click one to see it large, go round the set with the arrow keys, copy it
  or show its file. In Built sheets, "Show pictures" opens a set the same
  way.
- Strategy opens faster: it grades only the pin you have chosen. Press
  "Grade every condition" for every pin, the prevailing wind, the year and
  the game's wind each way. A strategy sheet still works out every pin by
  itself.
- Quick routing: a par button clears after one arrow, so further clicks on
  the map no longer add more holes. Pick a par again for the next one.
- Fixed: on some computers the 3D pictures and both Save MP4 buttons (the
  drone and overhead playthroughs) stopped with "Microsoft Edge didn't
  open its control port". Studio now makes them in its own built-in
  browser, the one that shows the 3D view, and no longer has to control
  Edge.
Not checked yet: these changes have not been tried by hand on Windows.

NEW IN 8.5.0
- Strategy sheet, redrawn (Hole > Strategy > Build strategy sheet). It now
  shows the best plan for the hole (A) and the next best (B) on one map,
  with the Normal player's best beside them. Short notes point at the
  ground they speak of: bunkers, slopes, where the fairway narrows, which
  side of the green falls away. Below are every tee shot as a bar of where
  the balls finish, the green with the best way in, and what coming in from
  each side costs each pin. Inspired by Meh Shots.
- Fried Egg sheet, redrawn: the same two plans, with handwritten notes on
  the drawing instead of a numbered list, ground heights from the tee, and
  lines for your own notes. Numbers on it are always pins. Inspired by
  Fried Egg Golf and Meh Shots.
- 3D pictures, new: tick "Also the 3D pictures" and Studio makes three or
  four tall pictures of the hole from the 3D view, one for each plan, the
  shot in and the green from above, with the lines and notes drawn on.
  They have their own row under Built sheets, with "Open pictures". This
  needs Microsoft Edge, which comes with Windows.
- Fixed: a strategy sheet could call another hole's fairway "the place to
  be". Only the hole's own fairway counts now. Build your sheets again.
- When two aims score the same, the sheet shows the one that finds less
  sand, water or scrub.
- Compass Plaque, a new scorecard map style: your course as a round bronze
  plaque, with a compass rose that has a line for every hole, the course
  outlines over the raised landform, and the scorecard round the rim.
  12 x 12 in. Inspired by gradegolf.
Not checked yet: these changes have not been tried by hand on Windows.

NEW IN 8.4.0
- Hole design simulator: Normal is now a good amateur who scores 70 to 83,
  with its own clubs, distances and misses, which fall short far more often
  than long. It used to hit a Tour player's irons, so its scores go up, and
  hole difficulty and suggested handicaps can change. The greens it hits
  were set against Mark Broadie's 2008 study of real golfers.
- Every tee club has its own roll, for both players, and a cross wind moves
  irons and woods more for their length than a driver. Power Drive's 3-wood
  off the tee goes 290 yds in all (it was 309).
- See where shots land. In the drone playthrough, a yellow outline shows
  where half of such shots land and a white one the outer edge, 49 in 50.
  "See drives in 3D" shows both too, and now plays the shots that follow
  the drive. Drives are drawn at the height the simulator uses.
- Aerial, a new scorecard map style: the whole course from the air at a
  slant, like a small model in low sun, over a scorecard. Inspired by
  Dusenberry GC Design.
- Fairways and rough are drawn closer to the game on every map, hole
  illustration, yardage page and in 3D. Overlapping shapes no longer leave
  bare patches, open fairway and rough lines are drawn, and a patch the
  fairway goes round stays open. Build products again to use it. The
  fairway total can change.
Not checked yet: these changes have not been tried by hand on Windows. The
players' distances and misses are estimates until measured in the game.

NEW IN 8.3.0
- Pocket yardage book: a 4.25 x 6.87 in booklet to print and fold. Tick
  "Pocket book to print and fold" on the Yardage book page. Each hole has
  its map on the left; on the right are the green, plays-like yards, the
  profile, and boxes for your score. "Open pocket book to print" opens a
  PDF for Letter paper: print it at 100%, on both sides, flipped on the
  long edge. 18 holes take 10 sheets.
- Slope colours: the Greens book page can show slope as cream to plum
  instead of green to red. It only gets darker as the ground gets steeper,
  so it reads if you can't tell red from green, or print in grey. The
  pocket book and the 3D greens follow your choice.
- Yardage book: a long green is no longer cut off at the top of its page.
  Build the book again to use it.
Not checked yet: these changes have not been tried by hand on Windows, and
the pocket book has not been printed and folded.

NEW IN 8.2.0
- Holland Print, a new scorecard map style: the whole course in cream lines
  on dark green, with a dotted line of play, the hole numbers in rings, the
  scorecard and your club logo. Studio picks a wide or an upright page,
  whichever draws the course larger, and you can choose either yourself.
  Inspired by a print of Holland Country Club, Michigan.
Not checked yet: this style has not been tried by hand on Windows, or on a
real course with ponds or creeks.

NEW IN 8.1.0
- Sketches drawn in pen come in as pen, even when little is drawn on a
  sheet full of contours, or the ground has been reshaped since it was
  printed. The printed contours could be taken for your drawing. Import
  the sheet again to use it.
- Out-of-bounds areas saved in the course file are no longer drawn on any
  map, sheet or book: the terrain map, hole sheets, picture to share,
  yardage book, strategy sheet and Club Map. An old one can stay in the
  file after you stop using it. Sheets you printed with one on still
  import. Lines you label OB on a sketch still show in red, and
  Publish readiness still checks the areas in the file.
Not checked yet: these two changes have not been tried by hand on Windows.

NEW IN 8.0.0
Bushes look like bushes, and buried trees are buried.
- The game files some large bushes with its trees, so Studio drew them as
  36 ft trees. They are now bushes everywhere: 3D view, drone clip,
  playthrough video, simulator, view from the tee, scorecard maps, hole
  illustrations, yardage book and plant counts. A course that uses them
  may show more flags from the tee, and fewer shots stopped by trees.
- How a plant is drawn (Map > Tools > Planting): say whether a plant is a
  tree, a large bush or a small bush, pick its shape and set its height.
  It holds for every course, or for this one only. Your course file isn't
  changed.
- Three bush shapes in the 3D view: spiky, rounded, and open and twiggy.
- Buried trees: a tree you sank into the ground now shows only its top.
- Make a picture to share (Map > Tools > Hole sketches): the whole course
  with every hole's sketch on it, as one JPG.
- Hole design simulator, Strategy: Fried Egg sheets are in the Built sheets
  list, each with its own Open PDF button.
Plant heights are estimates until you check them in the game.
Not checked yet: this version has not been opened on Windows.

NEW IN 7.9.1
Five new tools. None of them changes a course file.
- Check sketches (Map): after you import your hole sheets, Studio asks only
  about the shapes it had to guess at, the largest first, with your pen
  drawing beside each question. It also asks about a missing green or a gap
  in a fairway. Import your sheets again to use it; types you set by hand
  are kept.
- Sketch, Built, Both (Map, in the Hole view): once a hole is built, lay
  your pen lines over it. A list says what came out different: bunkers
  missing, added or moved, and the fairway and green larger or smaller.
  Pin the list to the ground as build notes, or keep one as built.
- Compare saves (new page, under Check): pick two saves of a course and see
  the ground raised and lowered between them in feet, hole by hole, with
  the picked hole from above and along its line of play.
- All the holes on one sheet (Tools > View from the tee): every hole's view
  from one tee, with a red edge where a flag, a bunker or nearly all of the
  green is hidden. Holes with A to D marked show the view from those too.
- Course variety (Cards and estimate): pairs of holes with the same par
  that feel alike in length, bend, direction, green size and rise. Set your
  other courses beside it to compare. The limits are a first draft.
- Fixed: importing sketches could save the same shape more than once.

NEW IN 7.9.0
- Scanned sketches: far more fairways fill by themselves. Fairways drawn in
  several pieces, approaches joined to a green and the ground round a green
  now come through as fairway.
- Out of bounds is its own thing. Lines you label OB show in red and no
  longer count as the edge of a fairway. Click any long line to mark it.
- Click any size of unfilled shape, whole fairways included. A dashed edge
  shows what will be filled before you fill it.
- Draw a shape: click round the edge of anything the import can't fill.
  Points snap to your pen lines, and the shape stays when you import again.
- Pages of a scan find their holes more reliably.
- Import your sheets again to use the new reading. Types you set by hand
  are kept.

NEW IN 7.8.0
No new products. Faults put right, less waiting, and tidier pages.
Your work
- Everything you type beside a course (hole names, notes, readiness,
  tee names, place, logos, "not water" marks) now keeps a second copy. If
  a file is damaged, Studio uses the second copy, sets the damaged one
  aside and tells you, instead of starting again from nothing.
- One set of products builds at a time. Leaving a course and coming back
  no longer starts a second build beside the first.
- Tee names are one list: change them on Course setup or on Publish
  readiness and both follow. With none typed, products use the game's
  colours (Red, Green, White, Blue, Black) instead of T1, T2.
- Water you mark "not water in game" is left out everywhere: the cards,
  Course difficulty, simulator, readiness, Routing Lab, greens book and
  estimate too.
- Build all notices when the strategy results have changed. A page you
  have switched off (such as the Wind Card) no longer stays behind from an
  earlier build.
Speed
- Painted pictures use 40 to 55% less memory at their peak. The largest,
  the watercolour hole pictures, also build in about half the time.
- The Artisan Plan, Coore & Crenshaw, RGD Style 3, Routing Plan and Course
  Record maps build in a quarter to three quarters of the time.
- Trent Jones hole pictures finish on courses with very big woods. One hole
  could hold the build up for a quarter of an hour or more.
- Opening the simulator on a large course no longer freezes the window for
  several seconds.
- The library only re-reads courses you have saved since.
Pages and screens
- Long course names no longer run over the hole number, and captions on
  the hole sheets, green studies and terrain map keep clear of each other.
- Simulator, Green: every column fits, with where each pin is.
- Map: a hole's measure lines are summed up, with a button for them all.
- Measurements are listed hole by hole. Terrain checks read in feet.
- Buttons and boxes have darker edges, and a screen reader can name every
  box you type in.
- A climb or drop that rounds to the limit no longer fails the check.
- 1974 Print: only trees make a course "woodland", not bushes.
- The sample pictures show Blackwolf Lenz Heights.
Updated: the drawing, window and PDF libraries Studio is built on.
Not checked yet: this version has not been opened on Windows.

NEW IN 7.7.0
Four fixes.
- 3D view: heavy rough now shows as long grass. It was painted as if it
  were mown. The drone clip shows it the same way.
- Greens book PDF: the colours of the "From above" map are smooth. They
  used to break into blocks, in every PDF viewer. Other PDFs keep their
  pictures at full quality too. The PNG pictures were always right.
- Strategy: a line's price from the aim sweep now agrees with its full
  play-out. It used to come out 0.1 to 0.2 strokes too low, because the
  shot after next was taken from a table instead of played. A line that
  only just counted before may drop out, or a new one may appear. Lines
  uses the same prices when it is set to Through the hole.
- Hole sketches: small trees, bunkers inside a mound, crossed shapes cut
  by the edge of the sheet and faintly drawn greens are read better.
  Import a scan again to get this. A shape left unfilled because its
  outline has gaps can now be clicked on the map: pick what it is under
  This is, and it fills in and stays.
Not checked yet: this version has not been opened on Windows.

NEW IN 7.6.2
One new hole illustration style. Tick Shackelford under Styles to build on
the Hole illustrations page.
- Shackelford: each hole inked on 10-yard squares, inspired by Geoff
  Shackelford's Grounds for Golf, illustrated by Gil Hanse. A contour plan
  of the green sits above a par 3 and beside a longer hole, with 10 ft
  squares, contours every 2 in, downhill arrows and the four hole
  locations. PNG and PDF, 11 x 17 in.
- The hole shows its form lines, banks, bunkers, trees and water, with
  distances to the green, bunker carries and ground heights in feet.
- Key points A to D are the ones you place with Tools > View from the tee
  on the Map page. A hole with none gets points worked out from its
  fairway's shape, for drives of up to 290 yards, and its sheet says so.
That makes eleven hole illustration styles.
Not checked yet: the new style has not been run in the app on Windows or
printed, and ponds have been tried with a made-up one only.

NEW IN 7.6.1
One new scorecard map style. Tick Home Course Prints under Styles to build
on the Scorecard map page.
- Home Course Prints: a flat, quiet wall print on cream paper, inspired by
  homecourseprints.com. Pale green land, plain shapes for fairways, greens,
  sand, woods and water, a dashed line of play a hole with its number at
  the back tee, then the course name and a scorecard. PNG and PDF, 12 x 16
  in, upright or wide, whichever draws the course larger.
- The scorecard gives par and the yards from the longest and shortest tees.
  Name your tees on the Holes card to see those names in it. The place line
  comes from the Place card, and the designer from Settings.
- Bushes are a paler shade than trees. The edge of the land is worked out
  from your holes; it is not a property line.
That makes twenty-eight scorecard map styles.
Not checked yet: the new style has not been run on Windows, and ponds and
creeks have been tried with made-up ones only.

NEW IN 7.6.0
See a hole from the tee before you build it. On the Map page, pick a hole,
then Tools > View from the tee.
- Pick a mark and click the map: 1 to 4 are pins, A to D are key fairway
  positions. Drag a mark to move it. Without pins of your own it uses the
  course file's.
- Press "Draw the view from the tee". You get a light pencil sketch of the
  view, which flags, green, fairway, bunkers and water show, what is in
  the way, and what would open the view up.
- A hole with an imported sketch is checked from the sketch, on the ground
  in the course file. Any other hole is checked as built.
- Marks are saved with the course's products (TeeView.json), and pictures
  go in "<course> - Tee Views".
- The camera (6 ft up, 10 ft behind the marker) and the height of sketched
  trees (25 ft) are estimates. Change them on the card.
Not checked yet: the new card has not been opened on Windows, and the view
has not been compared with the game's own tee camera.

NEW IN 7.5.2
One new scorecard map style. Tick San Isidro under Styles to build on the
Scorecard map page.
- San Isidro: a black ink and dot plan inspired by Dr. A. MacKenzie's 1930
  plan for San Isidro. Spiky banks round the greens and on steep ground,
  bare white bunkers, dotted water, trees and bushes as small rings, one
  thin line of play a hole, a star compass and a boxed table of hole
  distances. Fairways are a pale, see-through grey with no outline. PNG
  and PDF, 14 x 11 in. MacKenzie Sketch is separate and hasn't changed.
- The table gives par and the yards from the longest and shortest tees.
  Name your tees on the Holes card to see those names in it.
That makes twenty-seven scorecard map styles.
Not checked yet: the new style has not been run on Windows, and ponds and
creeks have been tried with made-up ones only.

NEW IN 7.5.1
Six styles draw trees and woods better. Nothing new to tick.
- Coore & Crenshaw map: woods stand as thick as they were planted, not
  thinned to an even sprinkle, with round-headed trees for broadleafs
  and narrow ones for conifers.
- RGD Style 3 map: the land no longer runs off the top of the page on
  some courses, and trees stand only on the painted land.
- Strantz Style map: woods are small inked crowns, not flat dashes, and
  lone trees and small groups now show.
- Hurdzan Style map: very steep hillsides are broken into gullies, not
  painted as one flat dark face.
- Oblique hole illustrations: a yardage a tree would cover moves across
  the fairway and is measured again from there. If there is no clear
  spot, it is left out.
- Stone Eagle hole illustrations: more natural crowns, spiky ones for
  conifers, and trees a little further out from the hole.

NEW IN 7.5.0
Three new styles. Tick the ones you want under Styles to build: the two
maps on the Scorecard map page, the hole look on the Hole illustrations
page.
- RGD Style 3 (scorecard map): a painted overall site plan inspired by
  RGD. The land is a painted island on rose plaster paper, with gold
  ridges, dark shaded slopes, fine contours, the trees, the clubhouse and
  a scorecard. PNG and PDF, 14 x 11 in.
- Coore & Crenshaw (scorecard map): a grey pencil routing plan seen at an
  angle, inspired by the routing plans of Coore & Crenshaw, with loose
  grass strokes, contours, lines of play with flags and a scorecard at
  the foot. PNG and PDF, 17 x 11 in. The hole illustration style of the
  same name is separate and hasn't changed.
- Stone Eagle (hole illustrations): each hole in ink and watercolour on
  cream paper, inspired by the hole illustrations of Stone Eagle Golf
  Club. The rough is painted paler than the fairway, so the two read
  apart. Building all 18 holes takes a minute or more.
That makes twenty-six scorecard map styles and ten hole illustration
looks.
Not checked yet: the new styles have not been run on Windows, and have
been tried with made-up ponds only, not on a real course with ponds,
creeks or heavy woods.

NEW IN 7.4.0
Course home:
- Each product's tile shows its own first page. A product that isn't
  built yet shows a grey page marked "Sample".
- What's next stays still while the course is being checked, so the
  button you reach for doesn't move.
Products that aren't built yet show a sample page, what the product is
for and what the build saves.
Hole design simulator:
- You can run drives before you confirm the assumptions: "Run drives
  with estimates" does it, and "Review 83 assumptions" (or however many
  are left) opens them. The results say "Estimated" and what wasn't
  confirmed. Confirm and run again to clear it.
- Plainer words in the bar ("Tee 4, 374 yds"). The random seed is now
  under Details.
- The notes beside the assumptions keep their width in a small window.
Routing Lab: the map has a drawn key, and a routing is no longer
compared with itself.
3D view: the boxes in the panel are in three groups (On the course,
Guides, Light and sound), and the hole buttons fit on one line.
Small fixes:
- The menu item you are on stays green when you point at it.
- Hints inside boxes are darker and easier to read.
- A library search that finds nothing says so, with "Show all courses"
  to go back.
- Build messages no longer show log text.

NEW IN 7.3.0
A better looking 3D view, with sound:
- Finished light: a warmer sun and cooler shade, soft shading where
  trees, banks and bunkers meet the ground, and gentler highlights. It
  changes the look only: heights, edges and the greens book's colours
  stay the same. "Finished light" in the panel at the top right turns it
  off. A computer that draws the view slowly turns off the native grass
  first, then this, by itself.
- Wind and sea sound while you walk or fly a hole. The sea grows louder
  near the shore and can't be heard far inland. It stops when you pause,
  finish or leave the 3D view, and "Wind and sea sound" in the panel
  turns it off. The sound is made up, for feel: it isn't the course's
  own wind.
- A walk or flight now pauses when you leave the 3D view.
- Drone clips keep the look they had.
Walking and flying:
- "Fly the hole", "Walk the hole" and "Walk the course" now sit side by
  side, and a data card under them keeps up as you move. It gives your
  view height, the yards from every tee set and how far the ground below
  you is above or below each tee, and the yards and elevation change to
  the front and center of the green. Yards are straight lines, like a
  rangefinder. A small strip shows the hole's ground and where you are
  on it.
- Walking is now 6 ft above the ground (it was about 8). Flying keeps its
  own height and can be paused and sped up or slowed down like a walk.
- Tee markers in the 3D view have the colours saved with the course.
Layered Wood, the twenty-fourth scorecard map style:
- The course as stacked, laser-cut wood in a grey frame, 14 x 11 in,
  with its hole-by-hole card. Inspired by @thegolfprojectco.

NEW IN 7.2.0
- Coded hole sheets: every hole sheet now prints a small square code at
  the bottom right, beside the north arrow. When you import a scan, the
  code says which hole the sheet is and exactly where on the course it
  was printed from, so the page always lands on its own hole. Pages can
  be in any order and either way up. It still works after you renumber
  the holes, and after you move a hole: the drawing stays on the ground
  you drew it on.
- Build your hole sheets again to get the code. Sheets you have already
  printed have none and are matched by their looks, as before. If a
  code can't be read (torn, smudged or cropped off), its page is matched
  by its looks too. Try not to draw over the code.
- Smarter sketch shapes: an outline crossed with an X is read as a
  bunker even when the X touches or runs past the edge, so fewer bunkers
  come through as trees. Small gaps in an outline are closed so the
  shape fills. Trees drawn in a row are read alike.
  Import your scans again to get the new shapes; types you set by hand
  are kept. Shapes are still a reading of a drawing: click any that are
  wrong and pick what they are.

NEW IN 7.1.0
A more natural 3D view and drone clip:
- Leafy trees and bushes, textured turf, sand and rock, shaded bunker
  lips, and a sky with clouds and a sun.
- Tufts of native grass close to the eye. They are made up, for looks:
  the course file holds no grass. "Native grass up close" in the panel at
  the top right turns them off.
- The ground, the surfaces and the trees you placed are where they were.
  Trees and bushes in scatter groups and planted areas, whose spots are
  made up, may have moved a little.
- Drone clips no longer show other holes' tee markers and flags as specks
  on the horizon.
Shots that meet the course, in the Hole design simulator:
- A tree in the way of a shot now stops it, and so does high ground when
  terrain is on. This applies to every shot it plays, so the results of a
  hole with trees in play will change. A hole with nothing in the way
  gives the same results as before.
- Three new rows under Ground in the assumptions set the rule, or turn it
  off. How high shots fly, and how big the trees are, are estimates until
  measured in the game.
Better sketch import:
- Scanned pages land on the right holes more often, lines are cleaner,
  and greens keep their detail. Shapes are filled by type (fairway,
  green, bunker, trees, tee); click one to correct it.
Build the 3D view and drone clips again to see the new look.
Not checked yet: 7.1.0 has not been run on Windows.

NEW IN 7.0.0
A simpler Studio. Every product and tool is still here, and what the
products say has not changed. Your course files are still only read.
- Course home: each course opens on a page that says what is waiting
  (products older than your last save, checks to look at, styles to
  pick), with the button that does it, and every product with its state.
  Mark a course In progress, Finished or Published there.
- Twelve menu entries in place of eighteen. Books holds the hole sheets,
  greens book, yardage book and course book. Artwork holds the scorecard
  maps and hole illustrations. Cards and estimate holds the course cards,
  the construction estimate and its inputs.
- One row of controls above the map: Tools, shading, Course / Hole / 3D
  and the layers. The hole's card takes that hole straight to the
  simulator, its yardage page or its readiness checks.
- Names that changed: Terrain map is now Map, Course settings is Course
  setup, Overhead playthrough is Playthrough video, and Routing test is
  Quick routing.
- Artwork is picked from pictures. Tick the styles you want; "Build 2 new
  styles" makes only those that are missing or older than your last save.
- Publish readiness shows what needs a look first, with the checks that
  passed folded away.
- Everything saves as you type; there are no Save buttons to remember.
- It fits a small window (960 x 640), and values not yet measured in the
  game are marked "estimated".
The map:
- Lines and lettering stay sharp at any zoom, and read the right way up
  however the map is turned.
Building:
- Products build faster, with several pages drawn at once. PNG files are
  about a tenth larger.
- Build all products leaves alone what nothing has changed for. To build
  one again anyway, use Rebuild on its page.
- A build can be cancelled, and afterwards says what was and wasn't
  built, and why.
- When you save the course again in the designer, Studio notices and
  offers to refresh.
Studio now runs on .NET 10 (included; there is nothing to install).
Not checked yet: 7.0.0 has not been run on Windows.

NEW IN 6.7.0
Overhead playthrough: play one hole, or a run of holes, from straight
above on a shaded topographic map (Design group in the left menu).
- Pick the holes, tee, pin and player and press "Build playthrough".
  The camera follows each shot, then walks on to the next tee, and a
  height profile follows the ball.
- "A" and "B" switch between two ways to play a hole, where it has two.
  The shots are the hole design simulator's typical ones, in calm air.
- "Save MP4" films it with sound, widescreen or phone shape. It needs
  Microsoft Edge.
- How high and how long a shot flies is only a picture (PLACEHOLDER).
Two new hole illustration looks, under Styles to build on the Hole
illustrations page:
- Oblique: the hole painted from above and to one side of the tee, like
  a printed yardage guide, with carries from every tee and a closer view
  of the green. Heights are drawn 1.5 times true.
- Trent Jones: an overhead charcoal sketch on a tall strip, inspired by
  a 1938 brochure sketch by Robert Trent Jones Sr.
Two new scorecard maps, under Styles to build on the Scorecard map page:
- Hurdzan Style: the whole course painted as a landscape seen at an
  angle, inspired by Michael Hurdzan's Erin Hills routing plan
  (17 x 11 in, PNG and PDF).
- Strantz Style: an ink routing plan in black, white and grey inside a
  tooled-leather frame, with the scorecard stamped into the bottom rail,
  inspired by the plans of Michael Strantz Studios (14 x 11 in, PNG and
  PDF).
Not checked yet: the overhead playthrough and the four new styles have
not been run on Windows, Hurdzan Style has not been tried on a real wooded
course, and Strantz Style has not been tried on a real course with ponds.

NEW IN 6.6.0
Better sea water in the 3D view.
- The sea has a low swell running in towards the land, and broken white
  foam along beaches and round rocks. Creeks, narrow inlets and ponds
  stay calm.
- The sun's reflection no longer turns into a big white patch on the
  water when you look from high up.
- "Moving waves" in the panel at the top right sets the swell and foam
  moving. It is off to start with, because the view then draws all the
  time and uses more power. It shows only when the course has a sea.
Build the 3D view again to get the new water in a page saved earlier.

NEW IN 6.5.0
OCM Style: a new scorecard map style, a flat-colour course plan inspired
by OCM Golf's plans, on a 17 x 11 in landscape page (PNG and PDF).
- Clean greens, cream sand and tan native ground with thin black
  outlines, dark woods with a hard black shadow, and contour lines with
  heights in feet across the whole page.
- A comb-edged scorecard panel (hole, par and length from the back tees)
  and a small title plate with the date, a north arrow, "Inspired by OCM
  Golf" and your designer credit. The course is turned and sized to
  keep the holes clear of both boxes.
- The sea, ponds, roads, paths and buildings come from the course file.
  Waste painted beside the holes shows as warm grey scrub.
- A course with fewer than 18 holes gets dotted lines of play and is
  titled "Short Course" (mostly par 3s) or, say, "9-Hole Course".
- Bushes are drawn as woods only when the course has fewer than 300
  trees.
Tick "OCM Style" under Styles to build on the Scorecard map page.

NEW IN 6.4.0
Fried Egg strategy sheet.
- A quieter, one-page version of the strategy sheet, built beside it
  when "Also the Fried Egg sheet" is ticked on the Strategy step
  (ticked by default). Saved as "HNN strategy sheet - Fried Egg.pdf"
  in the Hole Sim folder.
- The Fried Egg plate on a 10-yd grid fitted to the hole, with 50-yd
  lines and yards along the top from the back tee, spot heights in
  feet from the back tee, and the scratch player's line.
- A ruled header (course, hole name, designer; hole, par, yards for
  each tee set), four or five numbered notes keyed to numbered discs
  on the drawing, and a ruled Notes area to write on.
- One player only: Power Drive from the back tee, called Scratch.
  Every figure in a note comes from the strategy sheet's run or the
  hole's measurements: the tee spread and height, the scratch landing,
  the biggest decisions in strokes, the pin where the angle in matters
  most, and the green's depth and costliest wrong side.
Fried Egg plates: tees float, and ridges show on the fairway.
- The tees no longer sit in a blob of rough. They float as pads with a
  thin edge, joined to the fairway by a narrow mown strip.
- Ridges and hollows inside the fairway are combed in deep olive at
  full strength (from an 8% bank), where they were half strength.

NEW IN 6.3.3
Strategy: Grade every condition works again.
- On the hole design simulator's Strategy step, Grade every condition
  could stop with "The strategy failed: Object reference not set to
  an instance of an object." It happened with the terrain on, in the
  game's H wind, when a drive finished in scrub or native out of
  reach of the green. A shot at a target out of reach now spreads
  like the longest shot the lie allows, so those play-outs finish the
  hole and every condition is graded.

NEW IN 6.3.2
3D greens print in colour.
- The 3D greens in the greens book and yardage book PDFs now print
  in colour. They had printed white since 4.4, while the pictures
  were coloured. PDFs are a little larger for it.
Version on screen.
- The Library page shows the version you are running in a green chip
  next to "Course Designer", and the window title reads "Course
  Designer Studio" with the version.

NEW IN 6.3.1
Course Details Card: bunkers join the fairway and green totals.
- A third total, Bunkers, in square feet, square yards and acres,
  with the one bar now split three ways so fairways, greens and
  bunkers sit on the same scale. Percentages are of all three
  together, and the line under the bar adds the sand for every
  100 sq ft of fairway.
- Bunkers are all the sand: bunker outlines, bunker lines at their
  width, painted bunker and pot bunkers, with overlaps counted once.
- A bunker outline filled with water is a walled stream or pond, so
  it counts as water, not sand. Waste areas aren't counted.
- Pot bunker size is an estimate, so a course with any carries
  "PLACEHOLDER pot bunker size" under the figure.

NEW IN 6.3.0
Artisan Plan: the sea. Coastal courses now show their sea as a soft
blue-grey wash, a shade deeper away from the shore, with a thin ink
shoreline and bare sand along the coast, fading into the page with
the rest of the plan. Ponds and streams keep their slate colour, so
the two read apart. A course on raised ground ringed by sea prints as
an island.
Raynor plates: the hole's name from the Holes card now sits under
"No. N" in a smaller hand. A hole with no name is lettered as before.
The scattered rough marks land in slightly different places than in
6.2.0; the look is the same.
Hole design simulator:
- Drone playthrough: a more realistic ball flight. Full shots climb
  to about 28 m, peak a little past halfway and drop in steeply, with
  5.5 to 6.2 seconds in the air; pitches and chips fly lower, shorter
  and rounder. The heights and times are still placeholders until
  read off the game.
- Strategy: a drive that finishes in scrub, native ground or heavy
  rough is now priced by playing on from it, so the aim sweep and a
  line's full play-out agree. On some holes a line that looked good
  only on the sweep drops out.

NEW IN 6.2.0
Course Details Card: fairway and green totals across the foot.
- Total fairway and total green in square feet, square yards and
  acres, each one's percentage of the two together, a bar split the
  same way, and the green for every 100 sq ft of fairway.
- Fairway is the ground that shows as fairway: overlapping outlines
  count once, and greens, bunkers and waste inside a fairway are
  taken off. Fairway painted with the brush isn't counted.
- Greens match the Green Size Card. On a course still being built the
  card says how many greens are drawn so far.

NEW IN 6.1.0
Hole profiles: a graph of the ground from tee to green along the line
of play, from the same heights as the course book's hole facts.
- Yardage book: a band under each hole's map, in feet against the
  green, yards from the back tee, with gold dots and heights at the
  250, 300, 400 and 500 yard marks.
- Fried Egg plates: a pencil strip under the art on the art's own yard
  scale, marking the green, the low point and the high point. The
  caption says how much the heights are stretched.
- Field Guide plates: a small "Profile - tee to green" panel beside
  the hole name, marking the low point.
A flat hole stays flat: the graph always spans at least 20 ft.
Routing Lab:
- Click a hole in the sequence and press Alt+Up or Alt+Down to move
  it one place; the gold ring follows it. Up and Down alone move the
  ring.
- Hold a drag near the top or bottom of the page and the page scrolls;
  the mouse wheel scrolls during a drag too.
- Undo (and Ctrl+Z) steps back through the last 50 changes: moves,
  swaps, the two-tee start, new, duplicate, delete, rename and saved
  suggestions. Each undo saves at once.
Course book: "Notes for" at the top of its page picks the tee the
notes are written out for, saved for each course (the back tee to
start with). Build again to apply it.

NEW IN 6.0.0
Hole design simulator: Drone playthrough, a new tab under Hole (after
Strategy). It films the Strategy tab's best plan for the bar's hole,
tee, pin, player and wind in 3D, as a clip of about half a minute.
- The plan is played once with no spread: the best tee line's middle
  drive, the next shot at its best aim (a par 5 goes for the green or
  lays up as the second-shot plan says), a chip if it misses the green,
  and two putts rolled over the green's slopes. A middle approach that
  stops beside the hole is one tap-in.
- A drone chases each shot along its tracer, watches it land and roll,
  then drops to the green. The hole is built sharper than the 3D view,
  with 1 ft contours and the greens book's green.
- Recorded sounds for the driver, irons, putts and the cup, on from
  the start; Mute on the clip's bar turns them off. The cup recording
  is credited on the end card.
- Save MP4 saves the clip as a 1920 x 1080 video with sound (about
  40 MB and 40 seconds for a par 5), one hole at a time, in a Drone
  playthroughs folder in the course's products folder. It uses
  Microsoft Edge, already on Windows 10 and 11, hidden; Cancel stops it.
- Open in browser plays the clip full-window; Play again restarts it.
How high and how long shots fly is only a picture, and the club names
for the second shot and approach come from the carry.

NEW IN 5.9.1
Routing Lab fix: the buttons and tick boxes on the page (routing
pills, tee picks, layer ticks, routing cards, arrows) answer clicks
again. 5.9.0's new dragging had stopped them.

NEW IN 5.9.0
Routing Lab: drag and drop reworked so it works where you look.
- The sequence is now a list down the left. Press a hole and drag it
  up or down: a dark tag follows the pointer and a gold line shows
  where it will land. Let go and it plays there; the holes between
  shift one, and the map redraws straight away.
- Holes out of play are listed under the sequence. Drag one onto a
  hole in the sequence to play it in that slot instead.
- On the map, drag a hole's number onto another to swap the two.
  Drag a grey (out-of-play) number onto a hole to play it there.
- The routings and their checks moved to the right-hand side. The
  strip of cards at the bottom of the page is gone.

NEW IN 5.8.0
Artisan Plan: a new scorecard map style, an inked renovation master
plan inspired by Artisan Golf Design, on a 40 x 24 in landscape page.
- The course is seen from high overhead at an angle, turned and tilted
  to fill the page, with the ground's heights showing in the drawing.
- Fairways, greens and tee pads (every tee set) are flat olive with a
  heavy black outline; bunkers pale tan; water slate blue-grey.
- Scrub is soft grey-green watercolour, merged from the trees, bushes
  and grasses you placed near the holes, on pale sand that fades into
  the white page.
- Short black ticks mark where a fairway steps down and where ground
  falls away from a green.
- A title block, a three-row scorecard strip (back tees), your course
  mark and a credit line.
Tick "Artisan Plan" under Styles to build on the Scorecard map page.

NEW IN 5.7.0
3D view: zoom in on a green (within about 80 m) and the greens book's
own 3D green appears in place on the map, at true scale, coloured as
your greens book is (elevation or slope), with its contours, slope
arrows and each pin's height. A key at the bottom right names the hole.
"Greens book greens up close" in the panel turns it off.
3D view: the ground is drawn a little finer (up to 1,400 points along
the longer side, from 1,024).
Charcoal hole illustrations reworked: the fairway is now a pale
yellow-green inside a darker blue-green band of rough that hugs it,
with a scratchy ochre and sienna edge. Tees are small separate islands,
bunkers have a lavender shadow, and the mowing checker and see-through
circles are gone. Rebuild Charcoal plates to pick it up.

NEW IN 5.6.1
Fixed: mulch and pine straw drawn as Create Surfaces path material 3
showed as water (blue in the 3D view, ponds on the maps, and counted
as water hazards and carries). They now show as path areas, and open
lines of it as paths.
Fixed: a closed outline left unfilled (for routing or building
reference) was drawn as a filled shape. It now draws as a ring.

NEW IN 5.6.0
Field Guide: a new scorecard map and hole illustration look, a quiet
topographic style inspired by GroundWorthKnowing.
- Scorecard map: an 18 x 24 in portrait course map with thin contours,
  soft rough halos, purple (front nine) and dark green (back nine)
  routes, and a title panel with a ruled scorecard.
- Hole plates: the back tee to the pin straight up the page, contours,
  dashed purple distance arcs from the pin every 50 yds from 100 to 300,
  tee markers at each tee set, and a big purple hole number.
- Tick Field Guide under Styles to build on either page.
Yardage book: a "Distance arcs from the pin" tick swaps the circles from
the green centre for short arcs from the pin, across the hole only.
Course book (new product): one plain-text (Markdown) book for the whole
course: the scorecard for every tee, and per hole its climb from each
tee, fairway widths, hazards near the line, carries, the green, your
notes and the simulator's Strategy verdicts, plus a data-quality list.
The facts are also written as "<course> - Hole Facts.json".
Course settings > Holes has a Notes box under each hole. Write distances
from the back tee as {t:255} and each tee set reads its own distance; a
sentence under 10 yds from a tee is left out on that tee.
Publish readiness: two new notes, a par longer than a par above it and a
hazard behind a forward tee.
Fixed: Raynor plates were mirrored left to right in 5.5.0. Rebuild them.

NEW IN 5.5.0
Hole illustrations: a Raynor look, after Seth Raynor's hole drawings.
- Coloured pencil on faint 30-yard grid paper, one hole per plate, the
  back tee to the pin straight up the centre: mint fairway strokes, gold
  bunkers hachured on the face toward the tee, a cross-hatched green,
  rough ticks round the hole. Every plate shares the scale of the
  course's longest hole, so short holes sit small on their page.
- Lettered in pencil script: No. N, the scorecard yardage and the hole's
  template name along the line, and your signature.
- Tick Raynor under Styles to build on the Hole illustrations page.
- Course settings > Holes has a new Template column (Redan, Eden,
  Biarritz...). What you type prints on the hole's Raynor plate; blank
  prints nothing.

NEW IN 5.4.0
Hole design simulator: every pin side by side on the Approach map, and a
calmer layout.
- Shots > Approach > Map opens with a column per pin: the pin's card as
  the strategy sheet draws it (best direction in, what the wrong side
  costs) above its heat map, then its best spot and what it's worth. The
  maps share one scale, so the yard lines line up across the pins.
  Open details shows that pin's tables, leave map and ideal angle below.
- The bar is one line of chips (hole, tee, pin, player, wind): click one
  to change it. Details opens the file, wind and terrain notes. An orange
  chip goes to Set up while it's unfinished.
- Every step is in one rail down the left, grouped Set up, Shots and
  Hole, with Approach's Play a shot and Map under it and a count of
  findings on Record.
- Each page's explanation folds under How to read, and the extras (3D
  views, Save picture, Send findings to Record) sit in a ... menu.

NEW IN 5.3.2
Hole design simulator: a Built sheets list on the Strategy tab.
- Built sheets, beside Build strategy sheet (Hole > Strategy), lists every
  hole with a strategy sheet ("4 of 18 holes have a sheet"): calm or which
  wind, when it was built, and an Open PDF button on each. Open folder
  opens the Hole Sim folder.
- A sheet built before the course's last save is marked, since that hole
  may have changed. The list is read again each time it opens and after
  each sheet you build.

FIXED IN 5.3.1
Routing Lab: the routing card's long check values no longer overlap their
labels.
- A value too long for its line (corridors overlapping or tight on a busy
  routing) now wraps under its label, two lines at most, ending "... and N
  more". The routing --report command still prints every value whole.

NEW IN 5.3.0
Hole design simulator: a Strategy tab and a strategy sheet. Scorecard
maps: a new style, 1974 Print, eighteen in all.
- Strategy tab (Hole > Strategy): which lines off the tee are worth
  taking, what each risks, and whether it holds across the pins and
  conditions.
  - Every tee aim is valued two ways: by where the drive finishes, or by
    what the rest of the hole costs from there, so a better angle into
    the pin counts. Lines has the same switch; both start on the second.
  - Each line is played out through the whole hole: expected score, 95%
    range, and how often it makes double bogey or worse.
  - The tee shot and next shot are named as Richardson's shot types
    (heroic, detour, penal, lay-up, open), with the rule that passed and
    the nearest miss shown.
  - A map turned so play runs left to right, with each line's landing
    zone, and a grid of every pin in calm, the prevailing wind and
    across the year, Power from the back tee and Normal one forward.
  - The type thresholds are placeholders until checked in game.
- Strategy sheet: Build strategy sheet writes a one-page PDF per hole,
  Power and Normal at every pin: landing zones, aim costs, where the
  approach plays better for each pin, up to four numbered decisions
  (carries, guards, side zones) and a card per pin with its best angle
  in. Build wind version does the same in a wind. Every number is a
  difference in expected strokes, the same scale as strokes gained.
- Shot variety card: each hole's row shows its tee-shot type for both
  golfers, a letter per pin, and a ninth check flags three or more holes
  in a row with the same type. Holes not analysed on the current save
  show a dash, never a guess.
- Routing Lab: every hole carries its tee-shot type, and a new check
  lists same-type runs of three or more within a nine. The routing card
  gains a Type column.
- 1974 Print scorecard map: a felt-tip architect's print, inspired by
  James Paterson Izatt's 1974 course prints via Ted's Vintage Art and
  credited on every page. The woods are one marker-green forest with the
  holes cut into it as clearings; mounds in pen rings, bunkers as yellow
  splats, no hole numbers on the map, and panels with the course story,
  hole table, site lines, scale and compass.

NEW IN 5.2.1
Terrain: big flattens are read more closely to the game.
- Flattens over 300 m drawn with the soft round, hard round or big square
  brush no longer go all the way to their set height; they move the ground
  part of the way, as a raise does. Smaller flattens (greens, tees,
  finishing work) are unchanged.
- Low coastal plots whose sea is shaped with big flattens no longer show
  their shore too low. On a links plot checked against 75 in-game measure
  points the ground was 6 ft low and seven tees and greens drew in the sea
  on the hole sheets; it now fits within about 1 ft, all on dry land.
- Everything built on the terrain follows: terrain map, hole sheets, water,
  greens book, yardage book, scorecard maps, 3D view and the simulator.
NEW IN 5.2.0
Scorecard maps: a new style, Club Map, seventeen in all.
- A watercolour club map, inspired by Maintenance Monday's painted club
  maps and credited on every page. The property is one soft wash, with
  fairways, greens, bunkers, tree clumps, water, buildings and paths
  painted and outlined in pen, and hand-drawn hole circles.
- Out of bounds shows as a pink band just inside each out-of-bounds line.
- Corners: a HOLE / YDS / PAR / HCP table (the longest tees), a
  cartouche with the course name, a compass rose turned to north, and
  your credit.
- HCP is each hole's handicap from the Course difficulty play-out, worked
  out when the map is built (about a minute for 18 holes). If it can't be
  worked out, the column shows dashes.
- The page is 18 in on its short side and takes the course's shape:
  square, 4:3 or 3:2, wide or upright.
- Tick it under Styles to build on the Scorecard map page.
NEW IN 5.1.0
Hole design simulator: the ball plays more like the game's.
- Firmness and speed: the course's firmness and speed sliders now change
  how each ground bounces and rolls. Firmer ground hops further and keeps
  more speed; faster ground rolls further. A slider in the middle, or left
  at the game's default, plays as before. The green still rolls at its
  Stimp; only its bounce follows the green firmness.
- Bounce: a drive landing kicks a little off line, more on firm ground.
  Chips and approaches land softly and aren't kicked.
- Sloped lies: a shot from a slope (with terrain on) spreads more, flies
  shorter uphill and longer downhill, and pulls left with the ball above
  the feet (right below). The golfer allows for it, but not perfectly.
- Wind: a strong wind now does more than its share, and short shots fly
  low and feel less of it. Type the carry a club loses into each of the
  game's wind strengths (L, M, H, VH) into the new "Head wind readings"
  row and the simulator uses your readings instead.
- All the new numbers are starting points (PLACEHOLDER) until measured in
  the game: edit them on the Assumptions tab.
NEW IN 5.0.0
- Style gallery: hole illustrations and scorecard maps open on a gallery,
  one card per style you have built, newest first. Click a card to see
  that style's pages alone, with buttons for holes 1-18, the same hole in
  every other style along the bottom (click one to switch style and stay
  on the hole), and "All styles" (or Esc) to go back. Left and right
  arrows step through the pages. "Open PDF" opens that style's own PDF.
- Scorecard maps: the Night, Gallery Print and Course Record maps were
  built but never shown on the Scorecard map page. Every style shows now.
- Engraved plates are true to the course, like the Charcoal plates in
  4.9.0: the hole's own fairways drawn whole, rough round the tees and
  along the line of play, a tee band and tee pads, a fairway tone and a
  collar round the green. A hole with no turf in the file still gets its
  tees and a dashed line of play.
- Routing Lab exposure checks, for each routing:
  - tee shots into the low sun on the first and last three holes (and
    holes 7-12 with a two-tee start), from the Place card's latitude
    (40 N if it has none), and into the course file's own sun when low;
  - with a wind rose on the Place card, holes into the wind and downwind
    out and in, and runs of three or more the same way;
  - lines of play that cross, and walks that cross another hole;
  - corridors under 70 yds apart (overlapping) or 70-100 yds (tight).
  Layers on the map show the sun, wind, crossings and gaps, and the
  issues list picks each one out. The routing card prints them too, and
  Suggest sequences avoids opening or closing into a low sun.
NEW IN 4.9.0
- Hole illustrations draw only the hole's own green, fairways and the
  surfaces near its line of play. A practice green by the tee, with its
  apron and bunkers, is no longer drawn as part of the hole, and a
  neighbour's fairway that passes close to the line stays the neighbour's
  (it is faded on the yardage book, as other holes' shapes are).
- Charcoal plates: fairways and greens are drawn true to their outlines.
  They were sometimes cut with straight edges, and a straight band along
  the line of play was drawn as fairway. A pale rough band now runs from
  the tees up to the fairway instead (none across water or onto a green).
NEW IN 4.8.1
- Twelve more rock shapes measured in game: the mini-putt rock sets, the
  Nordic medium boulders, more autumn stones and rocks, and a Pebble Beach
  cliff piece. They were drawn at a guessed size before, some far too big
  (a rock set at a large scale came out 68 m wide; it is 9 m).
NEW IN 4.8.0
- Stretched brushes: a brush stretched in the designer's advanced
  settings (a different size each way) now shapes the terrain the way it
  does in game. They were read as square before, so a long, thin flatten
  reached far past its real edge: on one course's coast it cut vertical
  pits and sank three holes below the sea. The terrain map, hole sheets,
  greens book, 3D view and everything measured from the ground use it.
- Rocks on the maps: rocks in a theme's colours (autumn, winter and so on)
  now draw at their measured size. They were drawn as a typical stone, up
  to twice the size they show in game.
NEW IN 4.7.0
- Fairway widths now match the game's measure tool. The game's fairway
  runs about a metre past the drawn fairway edge on each side, so widths
  read about 2 yds narrow before. The yardage book, the scorecard and
  hole maps, the hole design simulator and Publish readiness all measure
  to that edge now. Checked against 140 measure lines laid edge to edge
  across a finished course's fairways: nearly all agree within a yard.
  Fairway start and width checks in Publish readiness move with it.
- Hole design simulator:
  - Fairway widths on the Hole read-back are measured from the tee being
    played, as the measure tool reads them there (the yardage book still
    prints them from the back tee).
  - Sightlines tab: what a golfer on each tee can see of the hole. Hidden
    ground is shaded on the map, pins are ringed by whether the flag top
    shows, and a card gives the share of the 300-350 fairway in view,
    where the line of play drops out of view, the share of the green in
    view and how many flags show, for every tee. "Look from the tee in
    3D" stands you behind the tee in the 3D view.
  - Approach map: hover a spot for its yards, lie and expected strokes;
    click to pick it and compare it with the best angle. "Play 600 shots
    from here" and "Grade lines from here" run from the picked spot. Esc
    clears the pick.
  - Assumptions: "Confirm all assumptions" beside "Confirm this group"
    confirms every row at once, values unchanged (placeholders stay
    placeholders). Undo takes it back.
NEW IN 4.6.0
- Routing Lab (left menu, Design). Your holes become a pool you can play
  in any order without touching the course file:
  - Drag holes into a new sequence, or swap in a hole from the pool;
    holes left out are marked rested. Save each order as a named routing
    (kept in Studio's own folder, never in the course file).
  - For each routing: par out, in and total, yardage for every tee set,
    the walk from each green to the next tee (long walks over 150 yds
    flagged), the turn, and runs of three or more holes of the same par.
  - Suggest sequences: set par out and in, first and last hole, the
    longest walk and the longest same-par run, and Studio searches for
    the orders that fit best. Preview a suggestion or save it.
  - Export a one-page routing card (PDF): the map in the new order with
    its numbers and checks.
- Hole design simulator: a Lines tab grades a hole's strategy. Tee shots
  (driver, 3-wood, 5-iron across the aim sweep) and approaches (a grid
  of aims round the pin) are costed in strokes against the best play
  from the same spot and banded Best, Good, Questionable, Costly or Big
  mistake. Neighbouring good aims group into lettered lines, and a hole
  with a single ideal line is flagged. Runs for every pin in the bar's
  wind and for the game's wind from its eight directions.
- Game-style wind in the simulator: set the direction the wind blows
  toward and a strength (L, M, H, VH), as the game shows it. Wind-rose
  winds still say "from".
- Scorecard maps: two new styles, sixteen in all.
  - Gallery Print: each hole a soft olive island on bare paper, with
    butter-yellow bunkers, grey water and hairline routes. 16 x 20 in.
  - Course Record: a sepia architect's record on parchment, with
    stippled bunkers, scalloped tree stands, hand-lettered holes and a
    card of every tee set. 16 x 12 in.
  Tick them under Styles to build.
- 3D view:
  - Water takes its colour from the depth under it: pale shallows, dark
    deep water and a soft shoreline, reflecting the sky when seen low.
  - Walk the course: a near-ground walk of the routing, tee to green and
    on to the next tee. Space pauses, + and - change the pace, Esc stops.
  - "See drives in 3D" in the simulator replays the best line's drives
    (flight, roll and where they finish).
  - Smoother camera moves: a move can change course part-way without
    stopping, and a released drag coasts to a stop.
NEW IN 4.5.0
- Wind in the Hole design simulator. A Wind choice on the bar, beside
  the player, used by every step (drives, second shots, approaches, the
  approach maps and the whole hole):
  - Calm (as before), Prevailing (the busiest direction on the course's
    wind rose at its usual speed), Set... (a direction and mph), or
    Across the year: every shot draws its own wind from the rose, as
    often as each direction and speed blows, so you see how the hole
    plays over a season.
  - Drives take the wind in full, and the aim sweep finds the best line
    in it. Other shots allow for the wind and misjudge it a little;
    into a strong wind a long shot comes up short when the club runs out.
  - How far the wind moves a shot is set by four new Wind rows on the
    Assumptions tab (placeholders until measured in playtest).
  - The rose comes from the Place card. A course without one offers
    Calm and Set... only.
- Yardage book: a 3D green card. Tick "3D green card" on the Yardage
  book page. Each page gets a small card with the green as a 3D slab
  (seen from the approach, heights x5), in green-to-gold to suit the
  page, with the green's fall. It goes in the map corner that keeps
  clearest of the hole and its numbers.
- Scorecard maps: Night, a fourteenth style. Modern's flat colour on a
  night-blue ground, with pale greens, sand bunkers, cream type and the
  light version of your course seal. Made for screens: posts,
  announcements and wallpapers. Tick it under Styles to build.
NEW IN 4.4.0
- Greens book in 3D. Tick "3D green" on the Greens book page:
  - Each green study shows the green twice, side by side: from above
    and as a 3D slab seen from the approach, coloured from low (blue) to
    high (red), with contours, slope arrows and flags at the pins.
  - A Magnification slider stretches the heights (x1, x3, x5, x8, x12)
    so the shape shows; the stretch is printed on every view. Colour can
    be elevation or slope.
  - A 3D sheet with every green, and an interactive 3D viewer page:
    pick a hole, drag to turn it, pinch to zoom, switch to a top-down
    heat map. It works offline and on a phone. "Open 3D viewer" opens it.
  - A green with no drawn outline, or one that comes out implausibly
    steep, says so on the 3D view.
- Publish readiness: a Macdonald score. How your course scores on C.B.
  Macdonald's ideal course table (Golf Illustrated, 1907), as a card on
  the readiness overview. Soil and turf are set by the game, so the
  other 61 points are measured from your course and scaled to 100; the
  card names your weakest lines. For information only: it never holds
  the publish gate.
- Hole illustrations in two more looks (tick them under Styles to build):
  - Charcoal, an 18 x 24 in mixed-media plate: watercolour turf with ink
    contours, paper-white bunkers, drips and splatter, yardage rulers
    for every tee and a hand-lettered title. Illustration style inspired
    by Charcoal Golf (@charcoalgolf).
  - Engraved, an 11 x 14 in plate: turf in long pen strokes following
    the line of play and the ground, on sandy dune ground, with a framed
    cartouche. Inspired by engraved hole maps.
NEW IN 4.3.0
- Hole illustrations in a third look, inspired by Fried Egg Golf's hole
  sketches: a landscape page (15 x 10 in) with play running left to
  right, ink and flat washes on yellow paper. Rough and fairway in olive
  washes with your ground's rise and fall shaded in, slopes as soft
  pencil strokes, ochre bunkers, fescue tufts, trees and rocks, and the
  green on top with its contours and fall arrows. The course and its
  place top left, the hole and yards top right, your course seal and
  the credits bottom right, small handwritten yardages along the top.
  Tick "Fried Egg" under Styles to build on the Hole illustrations page.
- Coore & Crenshaw pencil plates: the fairway's outline no longer shows
  through the green.
FIXED IN 4.2.1
- The game's sun now stands where the game puts it. A course's sun
  direction and height are where the sun stands at noon; Studio now
  moves it along its path to the course's time of day, as the game
  does. The terrain map's "Light the relief from the game's sun" and
  the 3D view are lit from the right side, and the 3D view's time
  slider moves the sun the way the game would.

NEW IN 4.2.0
- Rocks are drawn as they show in game, on every scorecard map style,
  the Course Portrait, the yardage book, hole sheets, hole illustrations
  and the 3D view. Each rock shape's size was measured in game, so
  shoreline boulders, rock walls beside ponds and big cliffs show at
  their real size instead of as small dots or circles.
- Rocks you bury in a hill show only the part above the ground: a
  deeply sunk rock shows just its top, and a rock sunk out of sight
  isn't drawn.
- Each rock is turned and scaled as you placed it.
- The terrain map leaves rocks off, as it does waste areas.

NEW IN 4.1.0
- Travis Sketch, MacKenzie Sketch, Hanse Design, RGD Style 2, Cutten
  Map and Thompson fit the map round their title, scorecard and legend
  boxes, so no box sits over a hole any more. The property line and
  every bunker near play stay on the sheet instead of running off it.
- Thompson's title and card sit on plain blueprint, so the chalk
  lettering reads cleanly; the card is a little larger.
- Travis Sketch puts its scale, legend, title and card in a band under
  the map instead of across the top.
- Course Portrait's land has a soft, slightly ragged watercolour edge
  instead of a crisp property line, and reaches further with rounded
  corners, so bunkers near the edge are no longer cut off.

NEW IN 4.0.0
- Streams and ponds built from a bunker wall filled with water planes
  (instead of the retaining-wall tool) are drawn as water edged with a
  stone wall on every product: every scorecard map style, the terrain
  map, hole sheets, yardage book, hole illustrations and the 3D view.
  Before, they showed as a long sand ribbon with a separate strip of
  water wandering beside it.
- They also play as water: a penalty in the hole design simulator and
  the course difficulty, and a water crossing with carry numbers in the
  yardage book and Publish readiness.
- How it's recognised: a closed bunker outline with water on it, either
  at least 3 water planes at one level, or a water-tool body of water
  drawn round it (often lined with retaining-wall pieces). Long and thin
  is a stream; rounder is a pond or lake.
- The water covers whatever was drawn under the pond; surfaces drawn
  after the bunker (a fairway run out to the edge) stay on top.

FIXED IN 3.9.1
- Course difficulty no longer stops when a hole can't be played yet
  (no green drawn, no tee marker, no route or no pins). That hole is
  left out and keeps its row on the scorecard saying why, and the
  headline and totals say which holes they leave out. The handicap is
  numbered by rank until all 18 holes can be played.

NEW IN 3.9.0
- Course difficulty (a new product): every hole and pin played by the
  hole design simulator, for Power Drive and Normal from the back tees,
  on one sheet. On the left, the expected score for each player, the
  round's figures (fairways, greens, scrambling, birdies, bogeys) and
  where the strokes go (tee, approach, short game, putting). On the
  right, a difficulty scorecard: each hole's expected scores, strokes
  over par, birdie / par / bogey split, pin range, difficulty rank and
  a suggested handicap (odd numbers on the harder nine, each nine
  hardest first).
  - It takes a minute or more, so Build all leaves it out: build it
    from its own page.
  - Treat the totals as an estimate (the simulated golfer reads harder
    than the Tour); the hole ranking is the sturdier figure.
  - A hollow ring marks a green the replay makes too steep to hold a
    ball: check that hole in game.

NEW IN 3.8.0
- Studio reads much more of the course file, so the products match the
  game more closely.
- Out of bounds is drawn on the terrain map, hole sheets and yardage
  book: the ground beyond hatched grey, its edge a dark line with white
  stakes.
- Course Details Card (a new course card): what players see before a
  round (par, length by tee set, difficulty, green speed, pins, wind,
  time of day, weather, theme) and the settings behind it (firmness and
  speed sliders, playoff holes, tee colours, tee markers, flyover
  cameras, placed objects, pars set by hand).
- Tee names default to the tee colours the game saved with the course
  (Red, Green, White, Blue ...) when you haven't named them.
- Publish readiness has the course designer's own checks:
  - every hole has a tee marker and a route;
  - the scorecard the game saved matches the holes as drawn (its "Keep
    Yardages" option can hold old lengths);
  - tees, greens and lines of play clear of out of bounds;
  - playoff holes chosen, not left at the default 18 and 10;
  - a flyover camera on every hole;
  - everything placed, by kind (buildings, bridges, signs, furniture
    ...);
  - the designer's four meters under their limits. Type what the
    designer shows on the Sign-off card; readings win over Studio's
    estimates. The terrain meter has no estimate, so it needs a reading;
  - bunker depths will be cut (high-resolution bunkers on, memory to
    spare).
- Planting overlay: a Cleared layer showing where you cleared the game's
  own trees and detail, with the acres on the Planting card.
- Light the relief from the game's sun: a terrain option (off by
  default, so hills keep reading as hills). The 3D view now opens lit by
  the course's own sun.
- Modern Illustrated: fairway stripes follow the course's fairway mowing
  (none when it's off), and greens get fine stripes when green mowing is
  set.
- Pot bunkers placed as objects are drawn as bunkers.
- CLI: --bunker-depths cuts bunkers below their edges from the bunker
  depth sliders (off by default: the game's distance markers don't
  include the cut, so its shape is a judgement); --sun-light.

NEW IN 3.7.0
- Publish readiness: "Rate pins from the greens" on the Pins page plays
  every pin with the hole design simulator's green putting model and
  sets each pin's difficulty for you, ranked across the whole course:
  the hardest third by average putts from the whole green Hard, the
  easiest third Easy, the rest Medium. A pin whose cup is too steep for
  a ball to stop on is always Hard. Big, sloping greens can come out
  with every pin Hard, and small flat ones every pin Easy.
  - It fills only the pins you haven't set; a rated pin shows a small
    diamond, and its putting figures are in its tip. Click one to set
    it yourself, and rating again won't change it.
  - After you save the course in the designer, the page says the
    ratings are out of date; rate again to bring them up to date.
  - 18 holes take about half a minute.

FIXED IN 3.7.0
- Yardage book fairway widths now match what you measure in game. A
  width is taken where that yardage's arc from the back tee crosses the
  line of play (so the 300 width sits on the 300 arc), edge to edge
  across the fairway and square to the line of play there. Before, the
  station was measured along the bent line of play (up to 12 yds short
  on a dogleg), the width ran straight across the page (too wide where
  the fairway angles away) and it stopped at any bunker in the
  fairway. Rebuild your yardage books to pick it up.
- Publish readiness, the Hole Data Card and the yardage book now print
  the same width at the same station. Some readiness width warnings
  shift by a yard or two; on a sharp dogleg the width can change more.

NEW IN 3.6.0
- Three new scorecard map styles, drawn like course architects' own
  plans. Each prints "In the style of ..." before your designer credit.
  - Travis Sketch, after Walter J. Travis's ink plans: black pen on
    white, rough as short ticks, bunkers as mounds with sand pits,
    hole numbers circled at the tees, and a hand-lettered title,
    legend, scale and scorecard across the top.
  - MacKenzie Sketch, after Alister MacKenzie's pen plans: greens in a
    heavy black outline with a flag, woods as clumps of small crowns,
    pen shading on the slopes, a boxed "PLAN OF" title, a scorecard in
    a hatched frame and your signature with the month and year.
  - Hanse Design, after Hanse Golf Course Design's coloured plans: the
    property painted on cream (lime fairways, grey native ground, dark
    trees, salmon bunkers, blue water with depth lines), a framed
    scorecard for every tee set and a gold ornamental title.
  Their fonts are in the "fonts\sketches" folder next to the exe, so
  keep it there.
- RGD Style 2, a scorecard map drawn as a grassing plan: light rose
  survey contours from your ground across the whole sheet, the
  fairway / rough corridor hatched, fairways in a green wash, checkered
  greens, pink tee ovals, ochre bunkers, red shot lines and numbers, an
  italic "A Grassing Plan for ..." title, a grassing legend and a small
  scorecard. It's landscape or portrait, whichever fits the course
  better, and prints "Inspired by RGD" before your designer credit.
- Cutten Map, a scorecard map on aged parchment after Keith Cutten's
  course map art: the property as a cut-out with a torn, burnt edge
  like an old chart, faint contours, tree masses in a darker wash, ink
  greens and bunkers, a "Card of the Course", a compass rose and a bar
  scale. It prints "In the style of Keith Cutten".
- Thompson, a scorecard map drawn as a blueprint after Stanley
  Thompson's plans: chalk-white fairways with stippled rims, stippled
  tree clumps, greens circled with their hole numbers, a hand-lettered
  "PROPOSED" title and a small card, on blueprint blue. It prints "In
  the style of a Stanley Thompson plan".
- The Plan Sheet scorecard map is now called RGD Style 1. Its files are
  named "Scorecard Map (RGD Style 1)"; files built under the old name
  stay until you delete them, and a course with it ticked keeps it.
- Hole illustrations in pencil, as Coore & Crenshaw sketches: graphite
  on cream, heavy pencil outlines, the green shaded dark with a flag,
  heavy-lipped bunkers, tees marked T, your ground's slopes as short
  pencil strokes round the hole and a hand-lettered caption. The Hole
  illustrations page now has "Styles to build" ticks like the scorecard
  maps: Watercolour, Coore & Crenshaw or both, saved for each course.
  None is ticked to start with, so tick Watercolour to keep building
  the plates you had.
- Scorecard maps are built only for the styles you tick. Each course
  starts with none ticked under "Styles to build" on the Scorecard map
  page, so Build all no longer makes thirteen maps you didn't ask for.
  Tick the styles you want for a course (they're saved for it) and
  build. With none ticked, the build log says so. This applies to
  courses you built before too: tick their styles again.

NEW IN 3.5.0
- 3D view: on the Terrain map page, "3D view" swaps the map for a 3D
  model of the same ground, with the fairways, greens, bunkers and
  paths laid over it, the sea and ponds, and the trees and bushes you
  planted. The first time takes a few seconds.
  - Drag to orbit, right-drag (or Shift + drag) to move, scroll to
    zoom, double-click the ground to centre on it.
  - Pick a hole in the Holes strip to stand behind its back tee. The
    box at the top left then offers "From the tee", "At the green"
    and "Fly the hole". "Hole view" goes back to the tee; "Whole
    map" backs out to the whole course.
  - The panel at the top right turns trees, contour lines, routing
    lines, hole numbers and shadows on and off, and moves the sun
    through the day. The bottom left gives the height and slope under
    the pointer.
  - "Open in browser" opens the same model as a page in your web
    browser.
  It covers the same area as the map (Map options) and is rebuilt when
  the map is, for instance after a "not water" mark.
- 3D view, what it is not: it is not the game's picture. The game's
  tree models, grasses and lighting aren't in a course file, so trees
  are simple stand-in shapes (broadleaf, conifer, bush) sized from each
  plant's scale. Trees placed one by one stand where you put them;
  scatter groups and planted areas have the right number in made-up
  spots. Grass, flowers, rocks, buildings and anything the game plants
  by itself are left out, and so are the map's own layers (notes,
  sketches, grid, routing test). The ground is the terrain map's, so
  check critical grades in the game as before.
- 3D view needs Microsoft Edge WebView2, which Windows 10 and 11
  already have. If it can't start, Studio says so and "Open in
  browser" still works. Nothing is sent anywhere: the model is a page
  on your own computer.

NEW IN 3.4.0
- Library: an Archive button on each course card hides a course you're
  no longer working on. Nothing is deleted or moved: the course file
  stays in your Courses folder and its products stay where they are.
  An "Archived" filter lists the courses you've hidden, with Restore to
  bring one back, and Undo is offered straight after archiving. A
  course you rename in the designer stays archived; a copy saved as a
  new file shows as usual.
- Publish readiness: the fairway width check now uses a tester's
  ranges, at two distances from the back tee: 25 to 35 yds wide at
  driver distance (your design tee shot, 300 to 350) and 30 to 50 yds
  at 3-wood distance (260 to 290). A fairway narrower or wider than its
  range gets a provisional warning, which never holds the publish gate.
  These replace the 25 to 70 warning and 35 to 50 target; "reason
  needed over 60" stays. Hole QA shows six width boxes on a hole, three
  at each distance.
- Publish readiness: the width check says what it measured. Widths come
  from built fairway (the fairway splines in the course file) only. A
  hole with no fairway built by its line is listed as "not measured, no
  fairway built", and is no longer called too narrow. A fairway you
  sketched on a hole sheet isn't in the course file, so build it to
  have it checked.
- Publish readiness, Limits: "Width at driver distance", "3-wood
  distance" and "Width at 3-wood distance" replace the landing width
  target and the width warning limits. If you had changed those for a
  course, set the new ones.
- Hole Data Card: two new columns, Width 3W and Width Dr, show each
  par 4 and 5's fairway width at 3-wood and driver distance, the
  narrowest to the widest of three stations. A width outside its range
  is red; "not built" marks a hole with no fairway built by its line.
  They are the same figures Publish readiness checks.
- Course cards, all rebuilt to match each other. Nothing printed before
  has been taken off.
  - The Hole Data Card is now 17 in wide like the other cards, with the
    same header. If you print it, check your page size.
  - A hole is the same par-coloured numbered disc on every card,
    now on the Hole Data Card and the Wind Card tables too.
  - Compass Rose: each hole's tee and approach bearing is printed
    beside its marker.
  - Course Data Card: the "sorted by length" chart shows each par's
    shortest and longest hole and marks the largest gap in length.
  - Shot Variety Card: the "Off the tee" row prints "Dr" for driver.
  - Green Size Card: a green with no outline drawn yet is a short
    hatched stub marked "est.", no longer a full bar.
  - Hole Data Card: a dogleg of over 45 degrees has its bearings in
    red, and is named under the table.
  - OUT/IN and the rose's distance labels no longer sit under a bar's
    yardage or a hole marker.
- Course cards: one "Course Cards" PDF holds every card, a page each,
  so there is a single file to send. The separate files are still
  written, and Open PDF opens the combined one.
- Course cards: when a card isn't drawn (no Wind Card without a wind
  rose, for one), the build log and Card Validation.txt say which and
  why in one line.

FIXED IN 3.4.0
- Hole sketches: scans of sheets printed before you reshaped the ground
  came in covered in contour lines, with your own lines cut into
  hundreds of short pieces, and some pages landed on the wrong hole or
  were skipped. The old contours on the paper no longer match the
  course, so Studio now tells your pencil or pen from the print by its
  ink (contours are brown or pale; your lines are dark and grey or
  black), and matches such a page to its hole by its route line, ticks
  and grid. This needs a colour scan. A page whose hole has been
  re-routed since it was printed can't be placed and is skipped, with a
  message saying so. Import the scans again to replace sketches brought
  in before.

NEW IN 3.3.0
- Course cards: a Shot Variety Card. Every hole is played by two
  golfers, a Power Drive player from the back tees and a Normal player
  from one tee forward, and the card shows the club each hole asks for
  into the green. A grid of holes against clubs, the club families
  used, the yards into each green on one line and eight checks show
  whether the course spreads its shots out: how many different clubs,
  the most-used club, the tightest cluster of yards, the same club on
  holes in a row, every club family used, par 3s on different clubs,
  and holes where driver isn't the play. The club distances stand for a
  typical player of each kind. Rebuild Course cards to get it.

NEW IN 3.2.0
- Hole sheets: a green detail at the top of the notes column. It is a
  close-up of the ground round the green, 50 x 50 yds, turned the same
  way as the sheet, with contours every foot (index every 5 ft). It
  shows the green and bunkers, a 10-yd grid, the pins numbered with
  their heights, and a cross at the green's centre. A dashed square on
  the map shows where it is. Rebuild Hole sheets to get it. Scans of
  sheets printed before 3.2 still import.

FIXED IN 3.1.1
- Terrain map: a course with no Surface Weathering strokes (a blank
  plot, for one) stuck on "Rendering the terrain map..." and never drew.
  The Surfaces card failed on its "Painted: none" line and stopped the
  map loading. It now opens, and a fault in the Surfaces card can no
  longer hold up the map.

FIXED IN 3.1.0
- Hole design simulator: the approach played to pin 1 whatever pin you
  had picked in the bar. The first time the Approach step opened on a
  hole or tee, it started over at pin 1; it now plays to the pin in the
  bar, as the green read, map and second shot already did.

NEW IN 3.0.0
- Much faster terrain. Everything that rebuilds the ground from your
  brush strokes (the terrain map, hole sheets, greens and yardage books,
  traced water and the simulator) does it about three times faster, and
  a course with a great many strokes opens far sooner: on Sangoma
  (140,000 strokes) one step that took about a minute now takes two
  seconds. The heights are exactly the same as in 2.9.0, so nothing in
  your products changes and nothing needs rebuilding.
- A faster hole simulator, with exactly the same results. Reading a
  hole, the putting maps, the approach map and fitting the golfer are
  all quicker, and playing a pin again (the "before" side of an
  experiment, for one) reuses the approach map it already has. On a
  course with water planes, tracing the water when the course opens now
  takes a few seconds, not a minute.
- Bunker and planting outlines on the maps and books are traced about
  three times faster.
- A new app icon: contours with a CD badge.

NEW IN 2.9.0
- Renaming a course in the designer no longer loses its products.
  Studio knows the course by its file, so when you rename it, the
  product folder and the products in it take the new name the next time
  you open the course: nothing is moved, copied or rebuilt, and your
  notes, measurements and settings come too. A notice says what was
  renamed, with Rebuild all products (built pages still print the old
  name until rebuilt) and Undo. If the new name's folder already holds
  another course's products, Studio offers "<name> (2)"; if a product
  file is open in another app, it changes nothing until you close it
  and press Try again. Studio writes a small Course.json in each product
  folder to remember which course it belongs to.
  For a course renamed before 2.9, open it, then Course settings >
  Files > "Find earlier products...": pick the folder under the old name
  and press "Use for this course".
- Hole sheets: a small width marker at the top of each map, centred on
  the line of play, shows 45, 35 and 25 yds at the sheet's scale, to
  check a fairway you sketch against. Nothing else on the sheet changes.
- Surfaces card (beside the terrain map): the course's theme and
  backdrop, the material you chose for each surface (bunker, green,
  fringe, fairway, roughs and paths), the four Terrain Painting layers
  with how much of each is painted, and Surface Weathering (the texture
  each grass weathers to, strokes painted and edge blending), all read
  from the course file. Anything you never changed says "theme default",
  since the file only names what you changed.
  Click the pencil beside any line to keep a note on it. A note stays
  with the material, so it shows on every course that uses it (or tick
  "this course only"), and each group has a note for how its layers
  work together on this course.

FIXED IN 2.9.0
- Ponds under very large soft-round brushes came out too big. The
  measured brush shapes from 2.8.0 were taken on soft rounds up to size
  400; stretched over bigger ones (Sangoma has ten at 720), they sank
  the ground several metres too far, and hole 14's pond ran to the edges
  of its water plane: 4,300 square metres where the game shows a small
  banked pond. Soft rounds over size 450 now use the brush picture's
  shape, as before 2.8.0: hole 14's pond reads about 2,100, and the
  modelled ground also fits Sangoma's in-game heights better. Rebuild
  your products to pick it up.

NEW IN 2.8.0
- A more accurate terrain model. Studio now uses the brush strengths and
  shapes measured in game by its sister tool: soft brushes are stronger
  than their palette icons suggest, and the big square and hard round
  have their real edges. Against the measure points saved in course
  files, heights fit much better (Sangoma 2.7 -> 1.5 ft, Halvoy 8.1 ->
  4.3 ft, a calibration plot 11.6 -> 1.4 ft), and greens match their
  in-game spot heights more closely. Every product uses it, so rebuilt
  maps and books may change a little, ponds included.
- Publish readiness checks the routing: green-to-tee walks (240 yds),
  walks climbing through a gorge, any one shot rising or falling more
  than 60 ft, tees, aim points and greens on cliff-steep ground, shots
  played over a gorge (listed as carries), holes near the plot edge
  (200 m, room to hide it) and doglegs all bending one way. Limits came
  from your own courses and are editable. All are warnings or notes.
- Pre-made hills: a plot whose pre-made hills setting is on now says so
  beside the terrain map and in Publish readiness, since that ground
  isn't in the map.
- Game budget: the Objects meter now counts terrain stamps (fitted to
  six in-game readings), and a rough File size meter joins it.
- Game view: a toggle on the terrain map turns it the way the game first
  shows a plot, south at the top.
- A tidier workspace. Page titles stand alone (the course's holes, par
  and yards are under its name in the left menu), and the model check
  shows only on the terrain map and Measurements. Course settings is a
  stack: Place, Holes, Logo, Scorecard maps, Course card settings and
  Files, one open at a time, the others folded to a line saying what's
  set. Long explanations are one line with a "How this works" link.
  On Measurements, a typed reading's remove button is a small cross that
  shows when you point at the row.
- A shorter right-hand panel beside the terrain map. One card is open at
  a time and the others fold to a single line with a summary; click a
  line to open that card. The card you're working with comes to the
  top: turn on Routing test or Planting, or pick a note, and its card
  jumps up, open, marked "working on". Turn it off and the hole card
  comes back. The products list has gone from the panel; the left menu
  shows what's built.
- A new left menu in each course. Every page has an icon, and the pages
  sit in groups you can fold: the terrain map at the top, then "Design
  and check" (Hole design simulator, Measurements, Publish readiness),
  Products, Course setup (course settings and estimate inputs) and
  Recent. Each product has a dot: green when built, amber when built
  before your last save of the course, hollow when not built yet.
  Publish readiness shows how many checks are still open once you've
  opened it. "Fold the menu" at the bottom shrinks it to a strip of
  icons so the map gets the room; Products, Course setup and Recent then
  open as pop-out lists. Studio remembers your folds.
- Course Portrait: a seventh scorecard map style, made as a wall print.
  The whole course is a watercolour aerial cut out along a property
  line, north up, on white paper, with the sea washed in where the
  course has ocean foam, and the course name, your designer credit and
  the year centred underneath. 12 x 16 in (or 16 x 12 for a wide
  course), PNG and PDF. Adapted from Brush & Birdie's course prints and
  credited on every print as "In the style of Brush & Birdie". No
  scorecard, numbers or legend.
- Scorecard map: choose which styles to build. The Scorecard map page
  has a "Styles to build" tick for each of the seven styles, saved for
  each course. Build and Build all make only the ticked ones (all seven
  to start with; one always stays ticked). Files from a style you
  untick stay in the folder until you delete them.

NEW IN 2.7.0
- Measurements from the course file: nothing to type. In the designer,
  draw a measure line on a hole from the tee marker to the aim-point
  marker and on to the green circle, then save. The course file keeps
  every measure point with the game's own height, so the Measurements
  page reads those legs straight from it when you open the course
  again, marked "course file". Every other measure line in the file is
  listed too, under its nearest hole, with the game's height change
  along it against the map's, so a line laid anywhere checks the
  terrain. Delete a line in the game to drop it.
- Hole design simulator, Live checks from the course file: lay the
  height readings down instead of typing them. One measure line per
  hole: start on the chosen tee, click each suggested spot in turn (by
  its TO TEE and TO GREEN yards), then G, then the spots round each pin,
  and save. The order doesn't matter, and a click a few yards off a spot
  is fine: the reading is taken where the point is. Other points near
  the hole become extra readings. The simulator's save watcher picks up
  the save and fills the rows; drives and the sightline are still typed.
- Live checks: no reading is held back unless you tick "Hold back"
  (every fourth spot and each pin's across spot used to be ticked to
  start with). A fitted correction is tested only on held-back
  readings, so tick two or more when you want one judged.

NEW IN 2.6.0
- Routing Plan scorecard map: a sixth scorecard style, in the manner of
  a Beau Welling Design routing plan (credited on the sheet). The land
  is a grey aerial with white contours; the golf the holes play is
  lifted out in soft greens, with tree canopy in colour near the golf
  and grey beyond, thin black shot lines with target dots, labelled
  clubhouse, range and putting greens, a title box, and a white
  scorecard box with up to four tee sets. Practice areas and unfinished
  parts of the plot are left out. Building the scorecard map now makes
  all six styles.
- Hole illustrations: a new product, one watercolour-and-ink plate per
  hole on US Letter portrait, after the hole plates of Jim Ryan,
  illustrated by Tyler J. Rae (both credited on every plate, before
  your designer credit). The hole plays up the page from the back tee
  on the "0 YDS." line, beside a yardage ruler fitted to that hole
  (back-tee yards plus 30, up to the next 50).
  Fairways in straw with mow bands, greens in blush pink, white bunkers
  with stipple and a hachured face, big sand (over 1,500 sq yd) as a
  peach waste wash, tree masses as scalloped canopies, all fading into
  the paper away from the hole. The header has the course name, the
  hole's name from the Holes card (when it has one), the hole number,
  par and back-tee yards; the footer has the tee sets. Find it under
  Products, after the yardage book; it builds a PDF and a PNG per hole.

FIXED IN 2.6.0
- Hole sketches: scans of sheets printed a while ago came in covered in
  the printed contours, traced as if they were pencil. The heights on a
  sheet are measured from the plot's lowest point, so reshaping the
  ground there (or a terrain model update) moves every printed contour
  off today's. Import now finds how far the print's heights are off
  (the log says, for example, "read 0.8 ft lower than today's") and
  matches the contours as printed. It also allows for a page that wasn't
  lying flat when it was scanned. Pages that matched poorly or were
  skipped (colour scans especially) now match. Import the scans again to
  replace sketches brought in before.
- Terrain and sea: flatten strokes dragged off the side of the plot were
  left out of the map, so a coast shaped that way came out wrong. Links
  Lowland showed a few inland lakes where the game has ocean down both
  sides. They now count. Land past the routing can change on other
  courses, sometimes a lot, and rebuilt maps may gain sea at the plot's
  edge. Holes barely move.

NEW IN 2.5.0
- Hole design simulator, new layout: a bar along the top picks the hole,
  tee, pin and player for every view. Under it are three sections:
  Set up (Hole, Assumptions, Live checks, Terrain), done once per hole
  and showing how far along it is ("2 of 4"); Shots (Drive, Second shot
  on par 5s, Approach or Tee shot on a par 3, Green); and Hole (Summary,
  Experiments, Record). "Run" is now "Drive", and its button "Run drives".
- Green: expected putts from every spot on the green to the chosen pin,
  with arrows showing which way it falls and the parts too steep for a
  ball to stop on hatched. The green's speed comes from the course's
  Stimp. The putter is fitted to the Tour putting figures. Live checks add
  two or three height readings round each pin, and the Terrain step
  compares the green's contours with them.
- Approach (Play a shot): 600 shots at the green from a spot you choose
  (yards and side, where the best drive finishes, or the tee on a par 3),
  at the best aim, the pin, the green's centre, an aim distance or a
  point. Shows how many hold the green, how close they finish, where the
  misses go and the strokes gained for the shot. The simulated golfer is
  fitted to the Tour figures; "Spreads" tries a weaker player.
- Approach (Map): a heat map of where to approach each pin from (spots
  coloured against others the same distance away, the best angle
  ringed), a map of where to leave the ball round the green, and the
  ideal direction in from the green's contours. On a par 3: tee shots
  from every tee, and the ideal direction from the chosen tee's distance
  with each tee's own line drawn in.
- Second shot (par 5s): go for the green with your longest fairway club,
  or lay up to any fairway spot in reach, each valued by the shot it
  leaves. Set your club's carry and roll for each player in Assumptions.
- Hole > Summary: every pin played tee to cup, with the score, strokes
  gained off the tee, on approach, around the green and putting,
  fairways, greens in regulation, scrambling, birdies and bogeys.
- Hole > Experiments: the landing zone 5 yds wider or narrower, or a
  hazard taken out, played against the hole as it is with the same
  shots, every pin. After you reload a new save, your last edit is
  played against the save before it.
- Hole > Record: every result is logged as it finishes in a session
  record for the hole and day (Hole Sim folder beside the products, with
  a .md copy). Results worth checking in the game become findings, each
  with how to check it; mark each Confirmed, Not seen or Contradicted.
- Publish readiness is much faster: reading a course's checks takes
  seconds instead of most of a minute on a big course. The results are
  exactly the same.
- Hole sheets are narrower. Each side now shows 75 yd past the widest
  point the route reaches on that side (tees, aim points and green), or
  75 yd past the tee-to-green line on a side the route never goes. A
  straight hole is about L75 to R75; a dogleg shows more on its corner
  side. Before, a sheet was as wide as the page allowed, about 560 yd
  across on a long par 5. The map is a strip down the left of the page,
  at the same scale as before.
- The space beside the strip holds the hole's design notes from the
  Readiness card: Miss cost and Hazards on par 4s and 5s, and Second
  shot on par 5s. Why wide appears once you've written it, and the
  hole's own note goes last. Written notes print as text. Unwritten ones
  print their question and lines to write on, and the rest of the column
  is ruled. Par 3s get a ruled column.
- Hole sketches: scans of sheets printed before this version still
  import and land in the right place. On the new sheets, writing in the
  notes column stays on the paper and isn't laid on the map.

FIXED IN 2.5.0
- Hole design simulator: picking holes quickly could leave the simulator
  on an earlier hole while the hole box showed the new one. It now always
  shows the hole picked last, and drive results from a hole you've left
  are dropped.
- Hole design simulator: an approach map interrupted by a change in the
  setup (the terrain switched on while it built) stayed busy and never
  finished. It now builds again for the new setup.

FIXED IN 2.4.1
- Hole design simulator: the red "Depends on" line under a run's results
  listed the other player's placeholder values too (a Power Drive run
  named the Normal player's carry). It now lists only what the run used:
  the chosen player's values, the ground and scoring values, and the
  terrain values only when the terrain was on. The results were right;
  only the list was wrong.

NEW IN 2.4.0
- Hole design simulator (left menu, under Terrain map): a test session
  for one hole at a time, with the game open in playtest. Pick the hole,
  tee and pin, check the read-back (par, yards, aim marker, fairway
  widths, green, pins, hazards near the line) against the game, and
  confirm every assumption. Values you confirmed before fill in, but still
  need confirming, and unvalidated defaults stay orange. Then run
  thousands of tee shots across aims left and right of the game's aim
  marker for a Power Drive or Normal player. Each finish is valued in
  strokes gained against a PGA Tour baseline (only the published anchor
  values for now, so read the shape, not the exact numbers).
  Live checks: MEASURE spots along the hole, each listed with its yards to
  the tee and to the green, so you can place the cursor by matching the
  game's readout. Type the height against your tee as the game shows it
  (the arrows work), copy GREEN HEIGHT from the tee table, say how much
  of the fairway you can see, and enter a few drives. Readings save as you
  type in a Hole Sim folder beside the products.
  Terrain gate: your readings are compared with the terrain model. Under
  10% of the height range is Trustworthy, 10-18% Indicative, more is
  Check. Only a pass lets runs roll the ball on the slopes and change
  carry for height; otherwise runs stay on flat ground, or you can
  override with a visible "terrain unverified" label.
  Save watcher: while the section is open it notices when the designer
  saves the course again and lists what changed on that hole. It reloads
  only when you click "Reload this hole", so you don't have to back out
  to the library. It never runs anything by itself.
- Course cards for unfinished courses: a course still being built (tees
  out of order, fewer than 18 holes) now gets its cards. Each card has a
  red DRAFT line along the bottom naming the first problem; the full list
  is in Card Validation.txt.
- New order: products are listed, and built by "Build all", as hole
  sheets, course cards, greens book, yardage book, construction estimate,
  scorecard map.
- Bunker merge (Course settings): painted bunker dabs closer than this
  print as one bunker on the scorecard maps. 10 m is the default and
  suits sand painted as scattered dabs. Choose 4 m for a course built
  from tight pot bunker complexes, so each pot stays separate. Rebuild
  the scorecard maps after changing it.
- Publish readiness, Hole QA: the "By hole" tab is now Hole QA, one
  compact grid of every hole's checks. Each check is a small square you
  click through Open, Done, Deliberate, N/A. The three per-hole stages
  are one list of 39 checks in six groups, with your earlier ticks kept.
  Next to each hole, short notes show only the course-file figures that
  are outside a limit. Click a hole number for its card: every figure,
  its pins, every check written out, and a note.
- TGC Tours' published minimums are in the checks: 14 per hole (marked
  with a dot; "TGC minimums" shows only those) and a new course-level
  checklist. From the course file: total par 69-74 with par 3, 4 and 5
  holes only, a range of yardages for each par, and each pin's distance
  from the edge and slope at the cup.
- Design tee shot: one course setting, 300-350 yds by default. Yards
  left, fairway widths and the yardage book's width stations all follow
  it. The test drive stays as a record to check it against.
- Length and width checks (provisional: warnings only, never a pass or
  fail): median par 4 430+, at most 3 par 4s under 400, shortest par 5
  560+, and fairway width at 300, 325 and 350 yds between 25 and 70
  (35-50 is the target; over 60 needs a reason written on the hole).
  Shared fairways count. Also: width swings past 200 yds, and holes
  wider in the landing zone than the lay-up.
- Hole design notes on par 4s and 5s: what a miss costs, what changes
  if you go left, right or over each hazard, the par 5 second shot, and
  why a fairway is over 60 yds. Each is required and closes once
  written. New ticks for hazards a 350 drive flies, blind hazards in the
  landing area, unused fairway, pin run-out, and a Finish group.
- Prompts with no limit: hazards near the line in the landing zone,
  green size against the approach, forward tees reaching the fairway,
  card against straight-line yards, the main fairway start, and green
  size against the course median. Every limit can be changed.
- Retired: drivable par 4s per nine, par 5s leaving 220 after the test
  drive, every tee set 6,500-7,500, and landing width against the
  course median.
- Yardage book: fairway widths at 250 yds and across the design tee
  shot (300, 325 and 350 by default), instead of 200, 250 and 300.

FIXED IN 2.4.0
- Modern Illustrated scorecard map: fairways no longer show darker
  rough-coloured patches. Where two fairway shapes overlapped, the
  overlap was drawn as rough; it is fairway now.
- Terrain map: with a small margin (even 0), green sites at the edge of
  the sheet were cut in half. The sheet now always keeps 20 m round every
  tee and green site. The default 150 m margin map is unchanged.

NEW IN 2.3.0
- Modern Illustrated scorecard map: a fifth scorecard style. It keeps
  Modern's colours and paints the land in: soft hill shading, the sea
  shaded by depth, mown stripes on the fairways, and every tree, bush,
  grass and flower you placed (conifers as darker stars, each tree with
  a shadow). Ponds and streams get a pale shore. The map runs across the
  whole page, with a scorecard strip underneath like the other styles.
  Plants the game scatters in groups or planted areas are spread at
  random inside them, right in number but not plant by plant. Building
  the scorecard map now makes all five styles.
- Scorecard map layout: every style except the Plan Sheet now puts the
  map across the whole page with a scorecard strip underneath: holes
  1-9, Out, 10-18, In, Total, a row for each tee set (up to five,
  longest first) and Par. The map is larger than before and no longer
  shares the page with a tall table of one column. Tall courses still
  get a portrait page, with the strip under the map.
- Compass rose and wind rose on every scorecard map: a compass rose
  turned to the map's north, and the course's wind rose when the Place
  card has one, each in the corner of the map with the least course
  under it. The Plan Sheet shows the wind rose in its title column,
  with the front and back nines side by side above it.
- Course logo (new Logo card in Course settings, under Holes): add your
  course's logo in as many versions as you have - a seal (round, with
  the name), a mark (no text) and a lockup (mark beside the name), each
  in colour, ink (one dark colour) and light. Every product prints the
  version that suits its paper: the seal before the title on the
  scorecard maps (ink on Vintage, Illustrated and the Plan Sheet),
  greens book and course cards, and at the foot of the terrain map's
  panel; the mark in each yardage page's header, on green studies, hole
  sheets and the readiness record; the lockup on the estimate. A missing
  version falls back to the nearest one. The files are copied into a
  Logos folder beside the products.

NEW IN 2.2.0
- Holes card (in Course settings, under Place): tee set names, and a
  name for each hole. The names add a Name column to every scorecard
  table (the four scorecard maps, the hole data card and the Wind Card)
  and go in each yardage book page's header; with no names set there is
  no Name column. You can also write a hole's hazards or green notes by
  hand there; blank boxes show, faintly, what is read from the course
  file. It saves as you type in Holes.json beside the products. Tee names
  typed on the Publish readiness page carry over and stay in step.
- The scorecard maps' table now shows only the championship (longest)
  tees, so hole names have room; the yardage book and hole data card
  still list every tee set. Tee headers and the Out / In / Total figures
  no longer run together in narrow tables.
- The hole-data workbook (.xlsx / .csv) is retired, and its box has gone
  from Course settings. Tee names and hole names come from the Holes
  card; pars, yardages and bearings from the course file; hazards and
  green notes from the course file unless written on the Holes card. If
  you used a workbook, type its tee names (and any hand-written notes)
  into the Holes card once.
- The course data card's prevailing-wind arrow now matches the Wind
  Card: with a wind rose it points from the rose's most common direction,
  named the same way (for example WNW). A wind set by hand that differs
  is noted in the card validation file. Without a rose the arrow follows
  the card settings, then Prevailing wind from on the Place card.

FIXED IN 2.1.0
- Streams and ponds made with the designer's "running water" and
  "create a body of water" tools now show on every map: terrain map,
  hole sheets, scorecard maps, yardage book and hole notes. Before, only
  water planes and painted water appeared. A stream is drawn at its path's
  width; one whose water amount is set near zero holds no water in game
  and is left off.
- Surface weathering (bare-ground or "reverse weathering" splines and
  brushes) is no longer drawn as fairway on the scorecard maps or counted
  as fairway in the yardage book.
- A tree or rock island splitting a fairway still gets its carry numbers
  in the yardage book when it spills past the fairway edges.
- Pins hang from the exact green point the game uses when a hole's last
  two route points sit on top of each other.

GOOD TO KNOW
- Terrain is rebuilt from the course's brush strokes, so check critical
  grades in the game. Plots with pre-made terrain (set before any
  brushes) will not map correctly; set it to zero and flatten first.
- Green sites are shown as the ground lies before shaping.
- Brushes dragged past the edge of the plot are left out of the terrain
  (new in 1.6.0): the game doesn't apply them, and on one tester's course
  they had sunk the ground and flooded a pond's whole rectangle.
- Fetched wind is from the ERA5 reanalysis, whose cells are about 25 km
  across, so speeds read low for an exposed site; directions are
  reliable. Wind data: Open-Meteo.com, CC BY 4.0.
- The hole data card leaves out the sea, cliffs, trees and rocks as
  hazards for now.

FEEDBACK
Please send Alex any problems, with the course file and a screenshot if
you can. Settings live in %APPDATA%\CourseDesignerStudio\settings.json.
If something goes wrong, please also send crash.log from the same folder.

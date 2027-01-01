# PGA TOUR 2K25 `.course` File Format

Reverse-engineered specification, derived from the sample courses in `samples/courses/` (Shinnecock Ridge, Delta Test and Jungle Plot 2 at first, all saved from the 2K25 Course Designer, format `version: 49`), later many more designers' courses, and checks in game.

Confidence markers used below:

| Marker | Meaning |
|---|---|
| **Confirmed** | Observed consistently across the sample courses, or checked in game |
| **Inferred** | Consistent with the data but not proven |
| **Unknown** | Present in the data; purpose not yet determined |

All distances are **metres**. The world plane is **X/Z**; **Y is up**. Compass: **north = -Z, east = -X**. This was fitted from the Cassimbo designer's 36 tee/approach bearings (residual about 14 degrees RMS against estimated bearings) and confirmed by the designer. Seen from above with north up, +X points west and +Z points south.

---

## 1. Container layers (Confirmed)

A `.course` file is a three-layer onion:

```
.course  (file on disk)
└─ gzip
   └─ UTF-16 LE text (with BOM FF FE)
      └─ JSON  "outer envelope"
         {
           "data": {},
           "binaryData": {
             "CourseDescription": "<base64>",   ← the course itself
             "Thumbnail":         "<base64>",   ← JPEG preview wrapper
             "CourseMetadata":    "<base64>"    ← summary / browse info
           }
         }
            each <base64> value decodes to:
            └─ gzip
               └─ UTF-16 LE text (with BOM)
                  └─ JSON document
```

Decode (Python):

```python
outer = json.loads(gzip.decompress(open(p, "rb").read()).decode("utf-16"))
def blob(name):
    raw = gzip.decompress(base64.b64decode(outer["binaryData"][name]))
    return json.loads(raw.decode("utf-16"))
desc, meta, thumb = blob("CourseDescription"), blob("CourseMetadata"), blob("Thumbnail")
```

Encoding notes:

- Python's `"utf-16"` codec emits a BOM + little-endian, which matches the game output byte-for-byte at the start of the stream.
- Game files are gzip with header `XFL=0`; compressed sizes are close to zlib level 6–9. A file written at `compresslevel=1` is about 1.9× larger and still loads.
- JSON is compact (`separators=(',', ':')`) with non-ASCII characters left unescaped.
- A round-trip `decode → encode → decode` with this recipe returned an identical object for all three samples. This was tested while the codec could still write; it is read only now.

Sizes (Shinnecock Ridge): file 204 KB → outer JSON 409 KB → CourseDescription 969 KB of UTF-16 text (~485 K characters).

---

## 2. Format version detection (Confirmed)

The game generation can be told from marker keys in `CourseDescription`:

| Condition | Returned version | Game |
|---|---|---|
| `useV43AltSurfaceSplineScale` **and** `holes3` present | `25` | PGA 2K25 |
| `useV30Rough` **and** `holes2` present | `23` | PGA 2K23 |
| `useV19DetailPlacement` **and** `holes` present | `19` | PGA 2K21 |
| otherwise | `-1` | unsupported |

Separately, `CourseDescription.version` is the designer save-schema number (`49` in every sample) and `CourseMetadata.courseVersion` mirrors it. A file with a save version above the newest one checked (`CourseModel.NewestKnownSchema`) is reported as unsupported whatever its markers say, because a newer game can keep the markers and move other lists. Raise the constant only after checking real files of the new version.

**Spline coordinate axis differs by generation**: for 2K25 (`25`) spline points use `x`/`z`; older generations stored the second planar coordinate in `y`.

---

## 3. Shared primitive shapes

### 3.1 Vector3

```json
{"x": -805.7563, "y": 0.0, "z": -706.1112}
```

`position.y` is the **string** `"-Infinity"` on every brush / stamp / placed object that should snap to terrain (2,626 of 2,626 height stamps; 66 of 70 placed objects). A numeric `y` means an explicitly elevated object. Our serializer must preserve the literal string `"-Infinity"`, **not** a float `-inf`. **Confirmed**

### 3.2 Brush (a.k.a. stamp / pixel)

Used by `height[]`, `surfaceBrushes2[]`, and the `brushes[]` of every map-edit layer.

```json
{
  "tool": 0,                                   // height[] only
  "surfaceCategory": 18,                       // surfaceBrushes2[] only
  "position": {"x": 494.5, "y": "-Infinity", "z": -474.1},
  "rotation": {"x": 0.0, "y": 56.925, "z": 0.0},   // only Y (yaw, degrees) is used
  "scale":    {"x": 809.4, "y": 1.0, "z": 809.4},  // brush diameter-ish in metres; x == z
  "type": 54,                                  // brush shape / falloff id
  "value": 5.61,                               // meaning depends on array + tool
  "holeId": -1                                 // always -1 in samples (course-wide)
}
```

Stamps carrying extra keys such as `_orientation`, `radius` and `orientation` (all `0.0`) still load; the game ignores keys it doesn't use.

### 3.3 Spline

Used by `surfaceSplines2[]`, map-edit layers (`clearTrees`, `clearDetail`, …) and object paths.

```json
{
  "waypoints": [
    {
      "pointOne": {"x":…, "y":0.0, "z":…},   // incoming Bézier handle
      "waypoint": {"x":…, "y":0.0, "z":…},   // anchor point
      "pointTwo": {"x":…, "y":0.0, "z":…},   // outgoing Bézier handle
      "width": 4.7
    }
  ],
  "width": 4.7,
  "hasCurves": false,
  "state": 3,
  "absoluteY": false
}
```

**Curve evaluation (Confirmed):** each segment `a → b` is a cubic Bézier with control points
`P0 = a.waypoint`, `P1 = a.pointTwo`, `P2 = b.pointOne`, `P3 = b.waypoint`.
A closed spline also joins the last waypoint back to the first.

**Closed vs open (Confirmed):** `state` holds two flags, 1 = closed and 2 = filled. `3` (closed and filled) is every filled outline; `0` is an open line such as a cart path. `1` is a closed loop left unfilled, used for reference outlines: the surface runs round the loop as a line and the inside is left alone (a tester's mulch outlines; a few weathering loops on Cassimbo and Blackwolf, whose ends lie 1–5 m apart). Water-tool bodies are object paths saved as `2`. Older files may use `isClosed` / `isFilled` booleans instead.

When `hasCurves` is `false`, handles usually coincide with neighbouring anchors or are colinear (the "Designer Smooth" feature rewrites them to create curves).

---

## 4. `CourseDescription` — top-level map

~140 top-level keys. They are grouped by role below.

### 4.1 Identity and save info

| Key | Type | Notes |
|---|---|---|
| `name` | string | Course display name |
| `_id` | string | e.g. `offlineSaveilsphs4wqxbe`; shared with Metadata (`<id>-Meta`) and Thumbnail (`<id>-Thumb`) |
| `version` | int | Save schema (49) |
| `timeStamp` | int | Unix epoch **milliseconds** |
| `type` | string | `"course"` |
| `seed`, `courseSeed`, `terrainSeed` | int | Procedural generator seeds |

### 4.2 Behaviour flags (compat switches)

`useV4Height`, `useWaypointHeight`, `useSrgbBrushes`, `useOldFairwayEdges`, `useV19DetailPlacement`, `useV20ClusterRotation`, `useV21PathBrush`, `useV21HeavyRough`, `blurHeight`, `useV28FairwaySeed`, `useV30Rough`, `useV31SplatControlMasking`, `useV43AltSurfaceSplineScale`, `useV44IgnoreBunkerWaterLevelClipping`, `useV46HeightFieldDiscretization`, `useV47OverlaySplineScale`, `useV48ThemeAssetPack`, `legacyTerrain`.

These are booleans that switch the game between legacy and current generator behaviour. **Any writer must leave them untouched.**

### 4.3 Environment

| Key | Notes |
|---|---|
| `theme` (int), `backdrop` (int) | Theme and backdrop enums (samples: themes 8, 10, 50; backdrops 0, 3) |
| `timeOfDay` (0–1), `sunOrientation`, `sunInclination` (degrees) | Lighting |
| `weather` (int), `weather3` {…} | Cloud layers (`cloudLayer1/2`: `typeName`, `cloudiness`, `scale`, `offset`), `highCloudLayer1..3`, `haze`, `fogCeiling`, `fogDensity`, `rain` |
| `cartPathTexture`, `teeTexture`, `flagSet`, `teeType`, `teeColour`, `teeColours[5]`, `showFurniture` | Cosmetic enums |

### 4.4 Playing conditions

`greenSpeed`, `greenFirmness`, `fairwaySpeed`, `fairwayFirmness`, `roughSpeed`, `roughFirmness`, `heavyRoughSpeed`, `heavyRoughFirmness`, `bunkerSpeed`, `bunkerFirmness`, `terrainFirmness`. All are normalized floats; **`-1.0` means "use the game default"**. `greenSpeed` reads as a Stimp value in game: 0.97 shows 10.9 (Cassimbo) and 0.905 shows 10.1 (Sagan-Khushun). `greenFringeRadius` 0.5 shows no visible fringe on both. `CourseModel` reads `greenSpeed`, `greenFringeRadius` and the lighting (`Atmosphere`: time of day, sun, both cloud layers, fog, haze, rain) for the publish-readiness checks.

### 4.5 Procedural generator parameters

These are used when the designer auto-generates a course. They are usually inert on hand-built courses, but must be preserved:

- Noise blocks `{period, scale, persistence, octaves}`: `greenNoise`, `fairwayNoise`, `roughNoise`, `unplayableNoise`, `terrainNoise`, `perturbationNoise`, `fairwayEdge2`. Edge blocks `{period, scale}`: `roughEdge`, `fairwayEdge`, `greenEdge`.
- Radii and shape: `fairwayRadius`, `fairwayStart`, `fairwayEnd`, `greenRadius`, `greenPoints`, `greenVariance`, `teeRadius`, `teeHeight`, `teeMarkerWidth`, `roughRadius`, `heavyRoughRadius`, `roughTerrainFalloff`, `greenFringeRadius`, `fairwayNoiseScale`.
- Mowing: `GreenMowTiling`, `GreenMowIntensity`, `FairwayMowTiling`, `FairwayMowIntensity`, `grassWeatheringEdgeBlend`.
- Hazards and density: `hazardDepth`, `hazardThreshold`, `hazardRadius`, `hazardFairwayPeriod`, `hazardGreenCount`, `hazardFairwayCount`, `treeOptions.density`, `detailDensity`, `rockDensity`, `plantDensity`, `treeDensityScale`, `treeDensityMap[]`.
- Layout generator: `holeCount`, `par3Count`, `par4Count`, `par5Count`, `holeSeparation`, `waypointHeight`, `courseIterations`, `minimumDoglegPositon` (sic, typo is in the game key), `maximumDoglegPosition`, `maximumDoglegAngle`, `allowFairwayCrowd`, `flattenFairways`, `flattenGreens`, `waterLevel`, `waterAmount`, `hillsAmount`, `hillsHeight`.
- Bunker shaping: `bunkerSettings2` = `{highResStamping, regularBunkerDepressionSettings{baseDepth, lipStart, lipDepth, lipSteepness}, potBunkerDepressionSettings{…}, flatFloor, stampDepth}`, `bunkerBrushMaskFairwayGreen`, `bunkerSplineMaskFairwayGreen`.

### 4.6 Surface material table (Confirmed against the designer, 12 Nov 2026)

`surfaces2[15]` and `secondarySurfaces[15]` are arrays of `{name?, blend, maskWater}`. A present `name` is the material the designer chose for that slot; an absent `name` means the theme's default, which the file doesn't name. The slots follow the designer's Create Surfaces list, then its Terrain Painting list (Halvoy's `Mulch08` sits in slot 3, the designer's ③ Mulch):

| Slot | Designer | Example material |
|---|---|---|
| 0 | Bunker | `Sand50_StAndrews`, `Sand56_FriscoGC` |
| 1, 2 | Cart path ①, ② | `Concrete01`, `Cobbles06`, `SandPebbles01` |
| 3 | ③ (Mulch by default) | `Mulch08` |
| 4, 5 | Cart path ④, ⑤ | `Gravel05`, `Asphalt01B` |
| 6 | Green | `Green46_Pinehurst` |
| 7 | Fringe | `Fringe46_Pinehurst` |
| 8 | Fairway | `Fairway43_RenaissanceClub` |
| 9 | Light rough | `LightRough48` |
| 10 | Heavy rough | `HeavyRough48` |
| 11–14 | Terrain Painting: Grass / Topsoil, Subsoil A, Subsoil B, Bedrock | `Splat0_Nordic` … `Splat3_Desert` |

A name reads as material, version and source course: `Fairway43_RenaissanceClub` is Fairway 43 from Renaissance Club.

`secondarySurfaces` is **Surface Weathering**: the texture each grass turns into where weathering is painted (the designer's Green, Fairway, Light Rough and Heavy Rough Texture; slot 7 holds a fringe beside a weathered green). Only slots 6–10 are ever named. Its **Edge Blending** is `grassWeatheringEdgeBlend` (0.85 shows as 85). Weathering strokes are paint surface 18, and the four Terrain Painting layers' strokes are paint surfaces 14–17 (§4.9).

`theme` and `backdrop` are numbers only. The designer's themes are Desert, Boreal, Tropical, Countryside, Harvest, Winter, Delta, Rustic, Swiss, Steppe, Autumn, Highlands, Temperate and Fjordlands; so far 10 is Delta, 15 Highlands, 50 Tropical and 54 Fjordlands (2, 5, 8, 12 and 13 are used by sample courses but not yet named). `backdrop` is 0–5, one of the theme's six backdrop pictures (Studio shows it as Backdrop 1–6; the pictures differ from theme to theme, so the number names no particular backdrop). `CourseModel.Look` (`CourseSurfaces`) reads all of this.

`surfaces[9]` is a legacy array (all `null`).

### 4.7 Holes — `holes3[]` (Confirmed)

The 2K25 hole list. 2K23 used `holes2` and 2K21 used `holes`.

```json
{
  "waypoints": [ {x,y,z}, {x,y,z}, {x,y,z} ],   // route: [0]=route start (usually the back tee) … [-1]=green centre
  "tees":  [ {"position": {x, y, z}} , … ],    // 1–5 tee markers, ordered FRONT → BACK
  "pins":  [ {"position": {x, y, z}, "description": 0}, … ],  // 1–4 pins, RELATIVE to waypoints[-1]
  "par": 4,
  "creatorDefinedPar": -1,                     // -1 = auto; otherwise the designer override
  "name": "",
  "flagOffset": {"x": 0.0, "y": 0.0},
  "greenRadius": -1.0, "teeRadius": -1.0, "fairwayRadius": -1.0,
  "fairwayStart": -1.0, "fairwayEnd": -1.0, "fairwayNoiseScale": -1.0,
  "roughRadius": -1.0, "heavyRoughRadius": -1.0,
  "hazardGreenCount": -1.0, "hazardFairwayCount": -1.0, "hazardFairwayPeriod": -1.0,
  "teeHeight": -1.0, "greenSeed": -1, "fairwaySeed": -1, "teeTexture": -1
}
```

Key rules:

- `waypoints[0]` is the **route start**. In 53 of 54 sample holes it equals the back (last) tee, but Shinnecock hole 18 is an exception: its route starts 10–43 m from every tee, so don't assume the two coincide. `waypoints[-1]` is the **green centre / pin anchor**. Intermediate waypoints are dogleg aim points (1 in all samples, giving 3 waypoints total).
- **Pin coordinates are offsets from `waypoints[-1]`**. A single `(0, 0)` pin means "at the green centre".
- `y` is `0.0` on route, tee and pin points. The game projects them onto the terrain.
- Per-hole numeric overrides use `-1` / `-1.0` for "inherit the course-level value".

### 4.8 Terrain — `height[]` (Confirmed structure; brush-type semantics partly Inferred)

An **ordered edit log** of terrain stamps. The game replays it top-to-bottom to build the heightfield, so **order matters** and appending is the safe way to add edits.

| `tool` | Meaning |
|---|---|
| `0` | **Absolute** height stamp. `value` = target elevation (m). |
| `1` | **Relative / local** stamp: raise, lower or level. `value` = local offset; `0.0` with type 9 = "flatten at 0.0 ft". |

**Brush shape (`type`)** — the designer's landscaping palette slot: slot + 8 for slots 0–29, slot + 9 for slots 30–68 (type 38 is not in the palette). Found on a test plot with one dab of each brush (`samples/courses/brush-test-plot.course`); the 69 shapes are in `assets/brushes` (`catalog.png` numbers them). The brush image spans ±`scale` metres, top towards +Z at rotation 0, turned by `rotation.y` like a Unity Y rotation. Common ones: 54 = soft round (slot 45, the most used), 55 = soft oval (46), 53 = rough streak (44), 49 = faint splatter (40), 39 = rock speckle (30), 72 = hard square (63; ten 1000-scale squares flatten a blank plot), 73 = hard circle (64).

Observed `type` usage across the samples:

| type | tool 0 (n) | tool 1 (n) | Notes |
|---|---|---|---|
| 8–18 | common | some | Small to medium shaped brushes |
| 9 | 8 | 1 | **Level/flatten brush**, as used for tee levelling (tool 1, value 0.0) |
| 10 | 17 | – | **Round smooth stamp**, as used for cart-path levelling (tool 0, absolute) |
| 23, 24, 45 | few | few | Tiny detail brushes (scale 1–6 m) |
| 39, 40 | – | 365 | Large soft relative brushes (hill shaping) |
| 42, 49, 53, 54, 55 | many | many | Large area brushes (scale up to 1,000 m); 54/55 dominate |
| **72** | blank plots | – | Hard square (slot 63). Ten 1000-scale squares flatten a new plot. LiDAR/heightmap import tools ("TGC Tool") also lay a fine lattice of small type-72 absolute stamps; none of our samples has one. |

`scale.x` ranges from 1.1 m to 1,000 m, and `rotation.y` is used on most shaped brushes. `scale.z` is usually the same as `scale.x`; it differs where a brush was stretched in the designer's advanced settings (784 of a tester's 104,568 stamps, about 14,000 of Sangoma's), and the image is then stretched along its own Z.

`terrainHeight[]` (empty) is a legacy raw-heightfield slot.

### 4.9 Surfaces

#### 4.9.1 `surfaceSplines2[]` — painted surface areas and paths

Spline (§3.3) plus:

| Key | Notes |
|---|---|
| `surface` | Surface id (table below) |
| `secondarySurface`, `secondaryWidth` | Edge/collar surface and its width (`-1` = none) |
| `opacity` | 1.0 in samples |
| `bunkerOverrideParameters` | Optional per-bunker `{baseDepth, lipStart, lipDepth, lipSteepness, flatFloor}`. `-1` = inherit |

Surface ids (Confirmed across the sample courses, with sample counts):

| id | Meaning | Closed? | Notes |
|---|---|---|---|
| 0 | **Bunker** | closed | secondary often 3 (rough lip) |
| 1 | **Green** (and some tee pads) | closed | secondary 4 is common; the tool decides tee vs green by which hole anchor lies inside |
| 2 | **Fairway** | closed | Imported tee pads are often surface 2 or 3 |
| 3 | **Rough** | closed | |
| 4 | **Heavy rough** | closed or open | Also the `surfaceCategory` used for heavy-rough paint brushes |
| 7 | **Cart path** | open (`state 0`) | Classified as a cart path when `width >= 1.9` and not filled |
| 8, 16, 17 | Unknown (path/waste-area variants) | open/closed | Observed in Jungle Plot 2 and Delta Test |
| 10 | **Path slot 3** (often mulch or pine straw) | open or closed | Once read as water. Every save with surface-10 splines has a material in path slot 3 (Mulch04, Mulch08, PineStraw02/08, SandPebbles01), and Luke Muscat's twenty open ones are gravel footpaths in game. Splines never hold water: water is `water[]` entries and water-tool object paths. Path slot 5 is surface 13 on every save with a slot 5 material |

#### 4.9.2 `surfaceBrushes2[]` — painted surface stamps

Brush (§3.2) plus `surfaceCategory`. `value` is the paint opacity (0–1).

| surfaceCategory | Observed types | Notes |
|---|---|---|
| 0–4 | 8, 11, 14–22, 42, 48, 49, 59 | Same ids as spline surfaces (bunker, green, fairway, rough, heavy rough) |
| 7 | 38 | Cart-path paint |
| 14–17 | 9, 12, 13, 17, 18, 42, 48, 49, 53, 55 | **Terrain Painting** layers: 14 Grass / Topsoil, 15 Subsoil A, 16 Subsoil B, 17 Bedrock (materials in `surfaces2` slots 11–14) |
| **18** | 13, 18, 49, 54, 55 (10, 48, 49 and 50 are also seen) | **Surface Weathering** paint (value 0.02–0.6; textures in `secondarySurfaces`) |

`surfaceBrushes[]` (empty) is the legacy array.

### 4.10 Map-edit layers (Confirmed)

Each layer is `{ "brushes": [Brush], "splines": [Spline], "IsEmpty": bool }`:

| Key | Purpose |
|---|---|
| `clearTrees` | Remove procedurally scattered trees |
| `clearDetail` | Remove grass/detail scatter |
| `outOfBounds2` | OB boundaries |
| `crowdMap2` | Gallery/crowd zones |
| `AllMapEdits[4]` | Array of the same layer shape. Contents mirror `clearDetail` / `clearTrees` (likely an aggregate the game rebuilds) |

`costMap[]` and `walkingDestinations[]` are empty in all samples. `distanceMarkers[]` is empty except in Sangoma (a private sample), which has 2,290 entries of `{ "position": Vec3, "adjacentMarkers": [Vec3] }`, linked in chains. `position.y` is the game's own ground height at the marker, the only in-game elevation a course file stores, so `CourseModel.DistanceMarkers` keeps the markers to check the terrain replay against. They are the designer's measure tool: each leg of a measure line is two entries pointing at each other (`adjacentMarkers` holds the other end), and a line clicked on through several points repeats the shared point once per leg (Halvoy, Cary Model, Devil's Perch, Berwick Coast; Devil's Perch has a line of 13 points). `MeasureLines.Read` joins legs that share a point into lines (`CourseModel.MeasureLines`), which the Studio's Measurements page and the hole simulator's live checks read.

Height stamp centres are clamped to the plot, ±1000 m. A stamp sitting exactly on that edge is one the designer dragged past it. The game doesn't apply raises and lowers there, but it does apply flattens (see [terrain-map.md](../terrain-map.md), "Terrain model").

`water[]` holds painted water: Brushes (§3.2) with `surfaceCategory` 9, `type` 72, `value` = water level (m, also in `position.y`) and an extra `options: {flowOrientation, flowSpeed}`. Berwick Coast has 55, all at 8.507 m: one stream stroke stored as dabs of a 10 m brush, 10–17 m apart, rotated along the flow. In game the stroke is continuous water with cut banks, so the terrain map draws the whole joined stroke as water.

The same records also hold **water planes**: Luke Muscat's Normal Golf Course (a private sample, `samples/private/luke-normal-golf-course.course`, not in the public repository) has nine, 35–99 m on their longer half-size. A plane is a flat rectangle of ±`scale.x` × ±`scale.z` around `position`, turned by `rotation.y` like the brushes. The game leaves the ground alone, and water shows only where the land inside the rectangle lies below `value`. Luke's in-game shots matched that, ring pond island and all, with rounded shorelines everywhere. A half-size rectangle would cut the ponds square, and a double-size one adds ponds the game doesn't show. Nothing in a record marks which kind it is, and the ground doesn't separate them either, so `WaterTracer` goes by size: a stroke whose entries have a median longer half-size of 30 m or more is a plane. `CourseModel.Water` keeps both scale axes; `WaterBrushes` keeps only `scale.x`.

Narrow channels between planes are often dug with chains of small lower brushes (tool 1, negative value). The replay can leave their bed a metre or more above the water where the game shows a continuous shallow creek. `WaterTracer` joins two bodies along the lowest route over that dug ground when its high point is within 2 m of the level (Luke's hole 1 creek, +1.65 m), and draws a 4 m channel.

### 4.11 Placed objects — `placedObjects4[]` (Confirmed)

A list of `{Key, Value}` pairs (a serialized C# dictionary keyed by asset path):

```json
{
  "Key":   {"path": "Assets/Foliage/SpeedTree8/Trees/Oak_LiveMoss/Prefabs/Oak_LiveMoss_904"},
  "Value": {
    "items":    [ {"position": {x, "-Infinity", z}, "rotation": {x, y, z}, "scale": {x, y, z}, "metadata": "<json string>"?} ],
    "clusters": [],
    "splines":  [],
    "objectPaths2": [ ObjectPath ],
    "IsEmpty": false
  }
}
```

- Asset path families seen: `Assets/CourseProps/{Equipment,Signs,Furniture,Buildings,Seasonal,ModularPacks}`, `Assets/Foliage/SpeedTree` and `SpeedTree8`, `Assets/CourseGen/{Detail,Bundle}`.
- `items[].metadata` (optional) is a **JSON-encoded string**. For example, `CameraPlaceholder` stores broadcast camera settings (`shotIndex`, `cameraIndex`, `BeautyShotType…` flags).
- `placedObjects3[]` (empty) is the legacy array.

**ObjectPath** (objects laid along a spline, e.g. fences, walls, **and native water**):

```json
{
  "path": Spline,
  "height": 0.0,
  "spacingRule": 3, "flexibilityRule": 1, "heightRule": 0,
  "spacing": 4.0,
  "disableHeightOffset": false, "disableSurfaceTexture": false,
  "isWater": false
}
```

**Native water** is an ObjectPath under the asset key `Assets/CourseGen/Detail/Walls/GeneratedRiverSetupPrefab`. A typical one looks like this:

```json
{
  "path": {"surface": 0, "secondarySurface": -1, "secondaryWidth": -1.0, "opacity": 1.0,
           "waypoints": [...], "width": 3.0, "hasCurves": true, "state": 2, "absoluteY": true},
  "height": <water level m>,
  "spacingRule": 0, "flexibilityRule": 0, "heightRule": 1, "spacing": 0.25,
  "disableHeightOffset": false, "disableSurfaceTexture": false,
  "heightOffset": -2.0, "edgeHeightOffset": 0.5,
  "water": {"flowDirection": 1.0, "flowSpeed": 0.0},
  "isWater": true
}
```

---

## 5. `CourseMetadata` (Confirmed)

This is the browse/lobby summary. **It duplicates data from `CourseDescription`, and nothing keeps it in sync automatically.** A tool that edits a course without rewriting it leaves stale metadata after tees or pins change.

| Key | Derivation (verified against samples) |
|---|---|
| `_id` | `CourseDescription._id + "-Meta"`; `version: 2`, `type: "metadata"` |
| `name`, `author` (`s<steamId64>`), `authorName` | Identity |
| `courseId` | `CourseDescription._id` |
| `holes`, `par`, `par3s`, `par4s`, `par5s`, `pars[]` | From `holes3[].par` |
| `length` | **Sum over holes of the polyline length of `holes3[].waypoints`** (metres, back-tee route). Verified to 0.1 m on all 3 samples |
| `teeSetInfos[]` | One per tee set: `{color, holeLengths[]}`. `color` order matches `teeColours` (`[4,0,3,2]`). Set *i* uses `tees[i]` of each hole (front → back); holes with fewer tees reuse their tee. Length = `|tee − waypoints[1]| + route length from waypoints[1] to waypoints[-1]` (i.e. the tee replaces `waypoints[0]`). Verified to 0.1 mm on all 54 holes × 4 sets |
| `pinSets` | Maximum pins per hole |
| ⚠ `pinPositions[hole][]` | Holds **absolute TEE positions** (equal to `holes3[].tees[].position`) — the key names are swapped in the game data |
| ⚠ `teePositions[hole][]` | Holds **absolute PIN positions** (`waypoints[-1] + pin offset`) |
| `greenSpeed`, `greenFirmness`, `terrainFirmness`, `timeOfDay`, `weather` | Mirrors of description conditions |
| `courseTheme`, `courseBackdrop`, `courseVersion` | Mirrors of `theme`, `backdrop`, `version` |
| `surfaces2` | Copy of the description material table |
| `PlayoffHolesSuddenDeath` (`[17, 9]`), `PlayoffHolesAggregate`, `PlayoffHoleFront9/Back9/FullCourse` (`-1`) | Playoff config (0-based hole indices) |
| Ratings / plays / awards / `favourites` / `challenges` / `scratchRating` / `slopeRating` / `bogeyRating` / `suggestionWeight` / `newFlag` / `newExpiry` / `isCareerValid` / `isHBCourse` / `isRealCourse` / `difficulty` | Online/lobby stats; zeros/false for offline saves |
| `timeStamp` | epoch ms |

## 6. `Thumbnail` (Confirmed)

```json
{"image": "<base64 JPEG (JFIF)>", "timeStamp": 1785977393737,
 "_id": "<courseId>-Thumb", "version": 1, "type": "thumbnail"}
```

The JPEG is an overhead render of about 35–55 KB.

---

## 7. Writing

This app is **read only**: it analyses course files and never writes them. A tool that does write them should preserve unknown keys, append to `height[]`, keep the `"-Infinity"` sentinel, regenerate `CourseMetadata`, and never overwrite the source.


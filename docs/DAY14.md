# Day 14: ground on the phone, real flyovers, lay-bys, roadside, stand life, sound, missions, journeys, night

## Fixed
- **"Water everywhere" on the phone.** It was the sky showing through: the terrain is made at run time, no built scene
  contained a Terrain, so the Android build left URP's `Terrain/Lit` shader out and the ground drew nothing (the Day 13 APK
  log compiles only the grass shaders). RoadBuilder now saves `Materials/Terrain_Lit.mat` (instanced, per-pixel normals) and
  the scene references it, so the shader and its variants are built.
- **"Read/Write is disabled ... grass_tuft"** console spam: grass detail textures are imported readable (ArtImport).
- **Karanja (Ghadge) stop closed off.** The real NH 53 flyover over Karanja (Ghadge) runs 14 610 - 15 378 m and the stop is
  under it, so the road there was the flyover deck: no lay-by, the stop below beside a crash barrier. Now, where a stop lies
  under a town flyover (Karanja Ghadge, Murtizapur, Seloo) the bus road stays at grade, the carriageways split around a
  median 18.8 m wide, and the flyover rises out of the median on RE-wall ramps and crosses the town on single-column piers.
  The lay-by, the junction (median gap) and the town road under it work as on any stop.
- **Soil over the lay-by.** The terrain blended into the road edge without counting the lay-by (or U-turn) widening, so the
  land rose over the lay-by asphalt. It now blends from the paved edge (TerrainField.PavedHalf).
- **Things the bus drove through.** Electricity poles, lamp posts, level-crossing posts, village houses, sign posts and
  milestones now have colliders; trees keep their trunk colliders; poles and avenue trees are set back from lay-bys and
  U-turn widenings, and nothing is placed on flyover ramps or service roads.

## Roads
- Over-bridges carrying our road: ramps between vertical reinforced-earth walls (Poly Haven `concrete_panels`), New-Jersey
  concrete barriers, lamp posts, and on town flyovers a two-lane service road at grade each side with kerb, paver footpath
  and street lights. The land beside a ramp keeps its own level (no earth mound), so climbing and coming down reads.
- Wider: 3.75 m lanes on highways and state roads, paved shoulders 2.0 m (2.5 m on four-lane roads), up to 3 m curve
  widening for a 12 m bus. Gentler curves: town corners 36 m (were 24), district roads 200 m.
- Speed humps (IRC 99: 3.7 m, 10 cm) on every road before and after each stop and where the towns begin, with warning boards.
- Petrol pumps (made-up "Sahyadri Fuels": canopy, islands, dispensers, sales room, price pole), highway hotels and lodges,
  and 12 m x 4 m hoardings with Marathi adverts for made-up local businesses (`tools/make_roadside_art.py`).
- Sharper textures: Poly Haven textures at 2k (`tools/fetch_polyhaven.py`).

## Stands, sound, missions, journeys
- Two buses per city stand come and go: in through the gate, nose-in to their own bay, later reverse out (alarm) and leave;
  your bay is never theirs. Ordinary traffic never comes within 55 m of a stand.
- Engine as three rpm layers per engine type (front-engine ordinary, rear-engine coach, Volvo-type, electric whine), turbo,
  load-dependent tone; air brakes (valve hiss, "pssht" at stops, dryer purge), spring-brake hiss, reversing alarm, tyre roar.
- Stand loudspeakers play the radio adverts in `Resources/Audio/Ads` between the announcements (through a PA filter);
  crowd murmur around the stands and stops; vendors call out (phone voice, or recordings in `Resources/Audio/Vendors`).
- Missions (three a trip): school zone speed limit, elderly passenger (no harsh braking), on time, police checkpoint, chai
  break at a dhaba. Points show on the result screen.
- Long journeys: chains of routes (Nagpur → Amravati → Karanja (Lad), Amravati → Karanja → Washim ...) in the menu; the result
  screen of each leg offers "Continue to ...". New route Amravati → Karanja (Lad) via Badnera.

## HUD and camera
- Layout like the Indian truck sims: steering wheel bottom left with the indicators above it, pedals bottom right, gear
  selector, spring brake and horn half-way up on the right, a dashboard strip with the speedometer and switches, the mirrors
  top centre (they no longer cover the minimap or the stop panel).
- Settings > View width: Normal / Wide (default) / Extra wide field of view.

## Night
- Headlights: one shaped beam per side with a light cookie (bright to the horizon, falling off towards the bus, sharp dipped
  cut-off with a left kick-up), instead of plain cones that burnt the near road white; matte asphalt (no glare streaks).
- Moonlit night: brighter ambient and moonlight. Street lamps: the six nearest are real lights, every lamp within 160 m
  paints a pool of light on the road; lamps at every stop's lay-by and village junction as well as at the median gaps.

## Size
Google Play's 200 MB limit is for the base module of a bundle; menu 19 now builds with Split Application Binary, so the game
data is an install-time Play Asset Delivery pack and the game is not capped at 200 MB.

## Check pictures
`BatchShots.Capture` adds every lay-by and flyover; `PlayShotsRunner.Run` (Play mode, `NIGHT=1` for night) saves driver and
chase views at the stand, on the highway, at each lay-by, on the flyovers and in the end town.

## Known limits
- Traffic vehicles are still made in code. Realistic free models (CGTrader, Sketchfab) need a logged-in download: put the
  files in a folder in the project and they can be imported (scale, LODs, colliders, credits).
- The two adverts are the brands' own: fine for testing, not for a public release without permission.
- Vendor calls use the phone's text-to-speech unless recordings are added.

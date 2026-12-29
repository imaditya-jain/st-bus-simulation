# Day 13: real-scale roads streamed around the bus, driving feel, depot, sky and rain

## What changed

### Roads and world
- **Longer, smoother roads.** The open road is shortened at most 9 times (it was about 45 times); cities, ghats, every stop
  (±280 m) and the bridges with their approaches are at full size. Routes are now 6 to 30 km of game road
  (Nagpur - Amravati 30 km), so a trip takes 15 to 40 minutes of driving.
- **Curve-limited alignment** (tools/fetch_real.py `smooth_route`): small wiggles are removed (tolerance by road class), corners
  that cannot be rounded to the ruling radius with a minimum straight between them are merged, then every corner is filleted:
  700 m expressway, 380 m four-lane NH, 240 m state road, 170 m district road, 32 m ghat hairpins, 24 m city corners.
- **Real heights**: SRTM 30 m elevation along the road (grades kept, at most 4.5 %, 7.5 % on ghats), and on ghats the real
  hillside and valley across the road.
- **Cross-section** (RoadBuilder): lanes at least 3.5 m; four-lane city streets with a kerb divider; extra width on curves
  (IRC 73); superelevation on curves (V²/225R, 7 % max); two lanes into the stands.
- **Median gaps** about every 1.2 km, at village turnings, after every stop and at city chowks, with paved widening for U-turns.
- **Bus lay-bys** at every stop: taper in, 32 m bay, taper out, bay markings and a zebra crossing; a raised waiting platform.
- **Real bridges** from OpenStreetMap: river, canal and nala bridges over carved valleys with water, road over-bridges over
  the railway or another road (ramps, the tracks below), rail bridges over the road, level crossings on district roads.
  Deck, parapets with railings, piers, abutments, expansion joints, river name boards.
- **Villages beside the road** at the real OpenStreetMap places, with their names on green boards (Marathi when mapped).
- **Land use**: farms (cotton, soybean, jowar, sugarcane fields with bunds), forest (teak, mixed trees, bamboo,
  undergrowth), orchards, settlements: from OpenStreetMap where mapped, typical Vidarbha otherwise.
- **Road works**: one or two gravel (murrum) diversions per state and district road, with cones, barricades, a road roller.
- **Trees**: neem (and the white-red painted avenue neem), tamarind, banyan with aerial roots, mango, peepal, babool,
  eucalyptus, teak, bamboo, palm; branching trunks with Poly Haven bark and alpha-cut leaf clusters, three levels of detail.
- **Cities**: real chowks on the bus's road with blue name boards and working traffic signals (Variety Square, Jhansi Rani
  Square, Law College Square...; Rajkamal, Irwin, Rajwada chowks in Amravati); the real Nagpur Metro viaducts and stations
  (Sitabuldi, Zero Mile, Jhansi Rani Square, Cotton Market), real flyovers, landmarks (stadiums, statues, monuments,
  forts on their hills). Buildings now stand on the real ground.
- **Streaming** (WorldStreamer): the terrain (512 m tiles) and the road (200 m chunks) are built around the bus at run time,
  a few milliseconds a frame, and dropped behind it. The scene stores only the road's data, so long routes stay small.

### Driving
- Air brakes with a short build-up, a progressive pedal, ABS; rolling resistance and air drag so the bus slows by itself.
- Spring brake (handbrake) locks the rear axle: a hard, skidding stop.
- Analog pedals (press near the top = gently, lower = harder); keyboard pedals ramp up progressively.
- Gear knob: an H-gate (R 1-6, N in the middle channel) for manual, P R N D for automatic; refused shifts spring back.
- Headlights: near and far beams per side, dipped 95 m or high beam 175 m (K / HUD), brake, tail and reversing lamps.
- Wipers (U / HUD: OFF, INT, LO, HI, AUTO) with rain drops on the windscreen that the blades clear.
- Live rear-view mirrors (Settings > Mirrors), shown as insets in the driver's view.
- The camera no longer looks around while you turn the wheel; the driver's view is head-stabilised; the chase camera follows
  the bus's path smoothly. Settings > Drag to look.
- Tow van (HUD button, pause menu or T): puts the bus back on the road (fee from the trip's pay), roadside repair if broken.

### Around the trip
- Sky: new STBus/Sky shader: night, blue hour, sunrise and sunset glow, golden hour, day; sun, moon, stars, moving clouds.
  The clock (Settings > Day speed: Auto) still runs so the trip takes as long as the real bus journey.
- Rain: denser streaks, splashes on the road, lightning with thunder a few seconds later, dark clouds.
- Traffic: shaped cars (hatchback, sedan, SUV), auto-rickshaws, goods trucks (open and tarpaulin), private buses, tractors
  with trolleys, motorbikes with riders.
- Vendors: tea and snack carts at every village stop, hawkers at the city stands; one comes to your door when you stop.
- Route map: vector map of Maharashtra, every town joined by its real road (NH numbers), pinch / scroll / buttons to zoom,
  drag to move, tap a road to choose the route.
- Depot (main menu): hire drivers and conductors, buy more buses, plan trips that your crews run (also while the game is
  closed), report book; take a conductor along on your own trip.

## How to rebuild
1. `python3 tools/fetch_real.py` (or `--offline` to re-plan from the cache), `python3 tools/gen_routes.py`,
   `python3 tools/make_boards.py`, `python3 tools/make_vegetation.py` (and `--clouds` once).
2. Unity: menu **14. Build ALL routes** (or `BatchBuild.RunAll`); one route: `ROUTE=<id> ... -executeMethod BatchBuild.RunOne`.
3. Pictures: `ROUTE=<id> Unity -batchmode -quit -projectPath . -executeMethod BatchShots.Capture`.
4. Test drive: `ROUTE=<id> Unity -batchmode -projectPath . -executeMethod PlayTest.Run -logFile play.log`, read the PLAYTEST lines.
5. Menu 22 previews the streamed world around the bus in the editor (not saved with the scene).

## Measured in the automated test drive (Nagpur - Amravati, no traffic, editor)
| | |
| --- | --- |
| 0 - 60 km/h | 20 s |
| coasting at 54 km/h | 0.5 m/s² (slows gradually; more at higher speed) |
| 30 % brake from 55 km/h | 9.6 s, 76 m |
| full brake from 55 km/h | 2.4 s, 20 m (0.65 g, ABS working) |
| spring brake from 50 km/h | 3.1 s, 22 m, rear wheels skidding |
| start area built | 3.1 s (12 terrain tiles, 4 road chunks), the rest streams in while driving |
| frame in the editor | 16.9 ms average; single frames up to 160 ms when a terrain tile is finished (to check on the phone) |

The test found and fixed: wheel-collider instability (vehicle sub-steps, realistic wheel inertia), double drag (Rigidbody
damping on top of explicit drag), engine braking through all six wheels, and a crash when a terrain tile was unloaded.

## Known limits (be honest about these)
- Vehicles, trees and buildings are generated in code with CC0 textures, not photographed commercial models: much better
  than the old boxes, not the photoreal look of paid asset packs.
- OpenStreetMap is thin in places: small towns (Karanja, Manora, Risod) have few mapped buildings, so generated buildings
  fill them; land use is mostly unmapped, so typical Vidarbha farmland and forest patches are used there.
- "Off-road" is the gravel road-works diversion on the road itself, not driving across fields.
- There is no Nagpur - Karanja (Lad) route; the map shows the real roads that join Karanja to Amravati and Akola.
- Not yet tested on the phone: check the frame rate on Medium (Settings > Show FPS), the load time and hitches when terrain tiles stream in.
- `Assets/_Game/Models/Road` (about 350 MB) and 34 old tree prefabs in `Assets/_Game/Prefabs/CityProps` are left over from the baked roads; no scene uses them any more and they can be deleted.

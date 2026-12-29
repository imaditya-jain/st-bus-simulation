# Architecture

Everything is plain Unity C# in `Assets/_Game/Scripts`; scenes are built by one-click editor menus (`Assets/_Game/Editor`), not by hand. Art that needs Marathi text is made by `tools/make_art.py` (Pillow with complex text layout), because Unity's built-in text cannot shape Devanagari.

## Scenes
| Scene | Made by | Purpose |
| --- | --- | --- |
| Boot | menu 10 | loads settings and progress, splash, opens MainMenu |
| MainMenu | menu 10 | choose bus, route (list or Maharashtra map), service, time of day; garage and workshop; settings; credits |
| World_Vidarbha | menu 12b | Nagpur - Butibori - Seloo - Wardha, two-lane state road |
| World_NagpurAmravati | menu 12 | Nagpur - Kondhali - Karanja - Talegaon - Amravati, four-lane NH 53 (old NH 6) |
| World_WardhaAmravati | menu 13 | Wardha - Pulgaon - Dhamangaon - Amravati, two-lane state road |
| World_Samruddhi | menu 13b | Nagpur - Wardha on the six-lane Samruddhi expressway, non-stop |
| Day1 ... Day6 | menus 2, 4, 5, 6, 7, 8 | the stages the game was built in |

`BatchBuild.RunAll` rebuilds every route and the menu headless; `BatchBuild.DevApk` makes the test APK; `BatchShots.Capture` renders check pictures of every route to `Logs/shots`.

## Bus (`Scripts/Bus`)
- `BusController`: WheelCollider physics; 6-speed gearbox with neutral and reverse, automatic (kick-down) or manual (auto clutch, lugging, rev limiter, refused over-revving down-shifts); brakes, handbrake; workshop upgrades and the bus's condition change torque, top speed, braking and grip.
- `BusDamage`: wear per kilometre and crash damage (by impact speed); the condition is saved per bus.
- `BusInput`: keyboard plus touch; events for door, indicators, camera, reverse, shift up / down (C / Z, Left Shift / Left Ctrl).
- `CameraRig`: nine views (chase, close, driver, bumper, passenger, door, reverse, top, roadside TV), picked from the camera menu; the driver's head leans with braking and cornering.
- `DestBoard`: Marathi LED destination board (`Resources/DestBoards`). `BusDoors`, `BusIndicators`, `BusLights`, `BusAudio`.
- The placeholder bus (editor `Day1Setup`) is hollow: floor, seats with cushions, cabin lights, low dashboard and ring steering wheel, so seated passengers show through the windows.

## World and road
- `Network/RoadPath`: the road centre line plus its cross-section (lanes per direction, lane width, median, shoulder, the taper to two lanes near the towns). `PoseAt`, `Project`, `LaneLateral`, `HalfWidthAt` are used by traffic, stops, cameras and the towns.
- Editor `RouteSpec`: waypoints with corner radii (real bends and 90-degree town junctions), lanes, median type, barriers, concrete, villages, bridge. `RoadBuilder` builds terrain, road (in 250 m chunks), markings, median, crash barriers, rumble strips or speed breakers, bilingual signboards and expressway gantries, electricity poles, painted roadside trees and dhabas. `StandBuilder` builds the stands and village stops (with Marathi boards). `TownBuilder` builds the towns at both ends and the village clusters from the facade atlas (shops with Marathi/English signs, houses, temple, school, petrol pump, side streets, footpaths, street lights, city arch). `RouteBuilder` runs every step in one click (see `docs/ADD_CITY.md`).
- `Core/DayNight`: the real sun position for Nagpur (date, latitude, longitude, IST) from `Core/GameClock`; night, blue hour, golden hour and day colours; street lamps, town windows and the bus's cabin lights switch on at dusk. Settings > Day speed: real time, x10 or x60.

## Streamed world (`Scripts/World`)
- `WorldSpec` (saved in the scene by RoadBuilder): everything along and beside the road: surface per point, bridges, median gaps, lay-bys, villages, signs, dhabas, road works, land use per side, the ghat valley, the pads the builders flattened.
- `WorldStreamer`: builds terrain tiles (`TileBuilder`, 512 m, heights, four layers, trees, instanced crops) and road chunks (`CorridorBuilder`, 200 m: surface, markings, median, barriers, bridges, poles, signs, dhabas, road works; `VillageBuilder`) around the bus within a frame budget, and drops them behind it.
- `TerrainField`: the ground as a function of position (the same in the editor and the game); `MeshKit` / `RoadGeo`: mesh building.
- Editor: `RoadBuilder` (cross-section, placement, materials), `VegetationFactory` (tree species with LODs, crops), `CityBuilder` (real buildings, chowks and signals, metro, flyovers, landmarks), `StandBuilder` (stands, stops, vendor carts).

## Graphics (`Scripts/Gfx`)
- `GfxDirector` adds the effects to every scene as it loads; `Gfx` holds what they share. See `docs/DAY18.md` for each effect, its script and its shader (`Assets/_Game/Shaders/ST*`).
- `Editor/GfxSetup` with `Editor/GfxMaterials.json`: which shader and maps each material gets (menu 23, and before every build).

## Depot (`Scripts/Core/FleetSystem.cs`, `Scripts/UI/DepotUI.cs`)
Staff (drivers, conductors), extra buses, the timetable and the report book are saved with the progress; `FleetTicker` runs crew trips in real time (a tenth of the real journey), also catching up after the game was closed.

## Trip (`Scripts/Stops`, `Scripts/Trips`, `Scripts/Passengers`)
- `BusStop`: trigger zone; serves when the bus is stopped, door open, inside and aligned; `Occupied` = the bay the bus stands in.
- `TripManager`: passengers get off, then waiting ones board (1 per second, only to stops this service serves, limited by seats), paying `FareTable` fares; exposes counts and boarding progress for the HUD.
- `HumanBuilder` / `HumanAnimator`: people built from code as one skinned mesh each (men, women in sarees, elders with topi, school children, students, staff in khaki, police with peaked caps) that walk, idle, climb the step and sit with bent knees; constables give hand signals (stop, wave on, checking papers). `HumanBuilder.Baked` freezes a person in a pose (sit, drive, car seat, handlebar, astride a bike or sports bike, pillion; helmets) as a static mesh. `PassengerFactory`, `PassengerAgent`, `BusSeats`. `StandCrowd`: the everyday crowd at city stands, only while the bus is near.
- `Occupants` / `OccupantSet` / `SeatedPeople`: the people IN vehicles - drivers, riders and pillions (women side-saddle), auto drivers in khaki, passengers, truck cleaners, farmers on tractor trolleys. A seat layout per vehicle model (VehicleKit shapes by mesh name, imported models by slug, the stand buses); each vehicle's people are baked and merged into ONE mesh (a full bus = one draw call), legs hidden by the body cut away, a few random fillings per layout shared, culled by distance (LODGroup).
- `StopHud`: next stop, progress, passengers, money, clock; the stop panel (what to do next, getting off, waiting, seats free, boarding progress); toasts.

## Traffic (`Scripts/Traffic`)
- `TrafficManager`: pooled vehicles in every lane: trucks keep left, cars use the fast lanes and change lanes to overtake; expressways have no autos, bikes or tractors; never inside the stands.
- `TrafficFactory`: builds stand-in vehicles, or uses `Resources/Traffic/<type>` prefabs; every vehicle gets its people (Occupants, a new set on each respawn), see-through tinted glass (`Resources/Materials/VehicleGlass`; VehicleKit glass is submesh 1, with a dark cabin lining, seats, dashboard and right-hand wheel behind it) and its own engine sound (a real recording per type, 3D, pitched by speed, played only near the listener).

## Audio (`Scripts/Audio`)
- Real recordings, cut by a three-step pipeline: `tools/fetch_sounds.py` (sources in `tools/sounds.json`: public domain, CC0, CC-BY only) -> Unity `SoundDecode.Run` (decodes to WAV with Unity's own importer, writes spectrograms) -> `tools/make_sounds.py build` (seamless loops at whole engine cycles, one-shots, `Resources/Audio/engine_bank.json`). `make_sounds.py analyse|peaks|steady|follow` read engine speeds from the firing-order harmonics.
- `BusAudio`: the player's bus engine is a Mercedes-Benz six-cylinder (Citaro G recording): idle 552, cruise 916 and 1140, pulling 1427 rpm, equal-power cross-faded by engine speed, each layer pitched by (rpm / its own rpm), the game's 650-2600 rpm mapped to the recorded 552-1800; starter at the trip start; load and overrun; in-cab / outside mix by where the engine is (front or rear); turbo, body rattle (speed and bumps), tyre roar, air brakes, the Indian bus horn, relay, door, conductor's bell.
- `SoundBank`: loads `Resources/Audio/<name>`; generates only what has no recording (reverse beep, wind, rain, thunder, chime, crowd).
- `MarathiVoice`: Android text-to-speech (Google Marathi voice, Hindi or Indian English as fallback). `MarathiText`: MSRTC stand announcements ("गाडी संख्या …, … ते …, … मार्गे जाणारी गाडी फलाट क्रमांक … वर लागली आहे"), next stop and arrival lines. `AnnouncementPlayer` plays a recording if there is one in `Resources/Announcements`, else speaks, else shows the subtitle. `AnnouncementDirector` decides when, including other buses announced while you wait at a stand.

## Road events (`Scripts/Trips`)
- `PoliceCheckpoint`: a nakabandi - barricades, cones, a police SUV with a flashing light bar, constables; AI traffic crawls through and about one in three is stopped for a check (queues); the player stops for a document check or is fined. One or two per ordinary route (`PlanTrip`); the duty mission uses the same.
- `JunctionPolice`: traffic constables on striped pedestals under the traffic umbrella at half the signalled chowks, signalling with the lights.
- `TollPlaza`: the Samruddhi Mahamarg entry and exit plazas - canopy with the Samruddhi board, booths with collectors, a boom per lane; FASTag under 20 km/h, a broken boom is fined; AI slows and lifts its boom.

## Modes and story (`Scripts/Core`)
- `SessionConfig.Mode`: Duty (the career), FreeDrive (no timetable, duty or score; ticket money minus diesel and fines kept), Story.
- `Story` / `StoryChapter`: "Lalpari", six chapters (route, bus, hour, weather, story missions, goals, reward, dialogue). `StoryDirector`: the dialogue card on the road (in the radio slot), lines at a share of the way and when story missions end, `Judge()` at the end; a won chapter opens the next and pays. The menu's MODE row switches lists (routes / chapters) and opens the chapter card before a chapter.

## Game flow and tools (`Scripts/Core`, `Scripts/UI`)
- `SessionConfig`, `BusCatalog`: what the menu chose; buses, services, routes, workshop prices and effects.
- `GameSession`: applies the choice (paint, upgrades, condition, destination board), pause menu, end of trip, score, result screen, saves progress and wear.
- `SaveSystem`: money, trips, best scores, unlocked buses, and per bus condition, kilometres and upgrade levels (JSON in PlayerPrefs, version 3).
- `GameSettings`: graphics, frame rate, volume, subtitles, steering, gearbox, day speed, Marathi voice.
- `WeatherSystem`, `PerfOverlay`, `AdaptiveQuality`, `DrivingStats`.
- `UiKit`, `SettingsPanel`, `MainMenuUI`, `GarageUI` (details and workshop tabs), `RouteMapUI` (Maharashtra and Vidarbha maps from Natural Earth, public domain), `BootLoader`, `BusUI` (pedals, steering, shifter, camera menu, door prompt), `Minimap`.

## Money and score (per trip)
+200 per required stop served, -300 per required stop missed, +300 on time (or minus the minutes late, at most 300), up to +200 smooth braking (-20 per harsh stop), -250 per crash, +2 per passenger. Stars: 850+ three, 600+ two.
The wallet gains: ticket money + driver's pay (9 rupees per km, x1.25 on time) + one rupee per score point. Leaving a trip early still keeps the ticket money collected. Crashes and wear lower the bus's condition instead of taking money; repairs and upgrades are bought in the garage workshop. New players (and older saves, once) start with 2,500 rupees.

## Release (`Assets/_Game/Editor`)
`ReleaseConfig` (identity in `release_config.json`), `ReleaseBuilder` (menus 18-20: checks, signed AAB/APK, placeholder art). Signing secrets come from environment variables only. See `docs/RELEASE.md`.

# Day 17: a real Mercedes engine, people in every vehicle, the police on the road, Samruddhi tolls, story and free drive

## Sound (real recordings, no more synthesis)
- **Your bus is a modern Mercedes-Benz six-cylinder diesel** (BS6 / Euro VI class): four loops cut from a public-domain
  recording of a Mercedes-Benz Citaro G - idle 552 rpm, cruise 916 and 1140, pulling 1427 rpm, measured from the engine's
  firing-order harmonics. They are cross-faded by engine speed and each is pitched by (rpm / its own rpm), so it always
  sounds like one engine. The starter turns it over when the trip begins. Pressing the throttle opens the sound up; lifting
  off drops it to the quieter overrun. In the cab of the front-engine buses the engine is right beside you; in the
  rear-engine coaches (Shivshahi, Shayanyaan, Shivneri) it is far behind and muffled - and the other way round outside.
- **The horn is a real Indian bus** leaving its terminal (Kozhikode, Kerala); it loops for as long as you hold it.
- Real air brakes (the "pssht" at a stop, the brake-valve hiss, the dryer purge, the spring brake), pneumatic door,
  indicator relay (tick / tock), a London Routemaster conductor's bell, the tyre roar of a coach on the highway, and the
  body rattle of an Indian bus (strongest in the ordinary Lalpari, faint in the premium coaches).
- **Traffic has engines**: auto-rickshaw (an Indian auto), motorbike, truck, car, tractor and bus, each in 3D with a gentle
  Doppler as it passes, pitched by its speed; real car, truck and auto horns.
- Pipeline: `tools/fetch_sounds.py` -> Unity `SoundDecode.Run` -> `tools/make_sounds.py build` (sources and licences in
  `tools/sounds.json`, credits in `CREDITS.md`).

## People in every vehicle
- Every bike has a rider (most in helmets), half with a pillion - women in sarees ride side-saddle; the sports bike's rider
  leans over the clip-ons. Every auto has its driver in khaki at the handlebar and passengers on the back bench.
- Cars have a driver on the right (India drives on the left) and passengers, seen through tinted glass with seats and a
  dashboard behind it; trucks a driver and often a cleaner; tractors a farmer at the wheel, sometimes one sitting on the
  trolley's load; buses a driver in khaki and rows of passengers at the windows; the tow van its driver and mechanic.
- The buses in the stand bays have passengers waiting (and often the driver); the ones that come and go always have a
  driver. The broken-down bus of the rescue mission has its passengers aboard and its crew standing by the door.
- Each vehicle's people are one mesh (a full bus is a single draw call) and disappear beyond 90-140 m: the phone's frame
  rate is not touched.

## The police and the Samruddhi entry
- **Police nakabandi** on every ordinary route (one, two on the long ones): barricades and cones, a white police SUV with
  its red-blue light bar flashing, constables in khaki with peaked caps - one raises his palm to stop the traffic and waves
  it on. Traffic crawls through and about one vehicle in three is stopped for a check, so queues form. Stop beside the
  constable for the document check; driving through, or leaving during the check, is a ₹1,000 fine.
- **Traffic police** stand on striped pedestals under the red-and-white umbrella at half the signalled chowks, signalling
  stop and go with the lights.
- **Samruddhi Mahamarg toll plazas** at the entry (where you leave Nagpur's streets for the expressway) and the exit before
  Wardha: a canopy with the Samruddhi board and FASTag signs, booths with their collectors, a boom over every lane. Come
  up to the boom under 20 km/h and it lifts (FASTag: the toll is paid by MSRTC); hit it fast and it breaks (₹2,000 fine).

## Modes: duty, free drive, story
- **MODE** on the main menu (right panel): DUTY is the career as before; **FREE DRIVE** - any route your way, no timetable,
  no duty missions, no score (the ticket money is kept, minus diesel and fines); **STORY**.
- **Story - "Lalpari"**: Sameer Jadhav, whose late father drove the Nagpur - Wardha Lalpari for thirty years, joins Ganeshpeth
  depot while a private operator, Royal Travels, tries to grab ST's route permits. Six chapters on the game's real roads -
  Pehli Duty (Nagpur - Wardha), Varat (a wedding party to Amravati before the muhurta), Raatrani (the night bus in the rain,
  a woman in labour), Samruddhi (the expressway with an inspector aboard), Melghat (the ghat in the monsoon) and Khandala
  (the Shivneri down the ghat at night, where it all comes to a head). The conductor, the control room, your mother, the
  inspector and the police speak through a dialogue card on the road; each chapter has goals and a reward, and a win opens
  the next one (NEXT CHAPTER on the result screen).

## Checks
- `OccupantPreview.Run` renders every vehicle with its people from four sides (`Logs/previews/occ_*.png`).
- `BatchBuild.RunAll` and the route, bus, fare and save checks pass.

## After the first test on the phone
- **How to play is the first thing you see**: after the title, "HOW DO YOU WANT TO PLAY?" with three big cards - CAREER
  (MSRTC driver: the timetable, passengers, duty, pay, the depot), STORY (Lalpari, with the chapter you are on) and FREE
  DRIVE. The hub's top bar always shows the mode, with CHANGE to go back to the cards; a banner at the start of a trip says
  which mode you are in (free drive, or the chapter and its goal).
- **The camera menu is on top**: it has its own sorting layer above the trip card, the duty and story cards and the toasts,
  so a mission or story popup can no longer cover the camera choices.
- **Traffic is quieter**: engines at about 40 % of before and audible over shorter distances (your bus is always the loudest
  thing you hear); horns only from a vehicle held up behind something for a long while, at most one every six seconds on
  the whole road, never at checkpoints or toll booths, half as loud; the stand buses idle more softly.
- **Real props on the town buildings**: rolling shutters pulled down over about one shop front in seven - a CC0 Poly
  Haven model (`tools/fetch_polyhaven_models.py`), placed by the town builder, static and gone beyond about 60 m. Poly
  Haven's AC unit was tried too and dropped: about 20 k triangles a copy, too heavy for the phone at 60 fps.

## Your own AC buses and the sleeper

- `BusSkin` (Scripts/Bus/BusSkin.cs) dresses your bus by service, in the trip (GameSession.Dress) and in the garage/menu
  pictures (MenuBackdrop.Show): Shivneri, Shivshahi and Shivai lose the window pillars for one dark-tinted panoramic
  band, get luggage-bay doors between the axles, a chrome line under the glass and the roof AC unit; Shayanyaan gets
  the livery over the saloon glass with two decks of curtained berth windows. Five combined meshes, no shadows.
- Fixed: the garage renders several buses in one frame, so an old skin waiting for Destroy() was found again and a
  newer one leaked onto the next bus; old skins are now detached before they are destroyed.
- Checked in Logs/shots/menu_bus_{shivneri,shayanyaan,lalpari}.png (MenuShots), APK rebuilt and installed.

## Samruddhi Mahamarg like the real one (the user's reference photos in sammrudhdhi/)

- Bridges: the expressway's median (bare ground with the hedge between the crash barriers) stopped at every bridge,
  leaving an open grey strip between the two carriageways. A divided expressway bridge now carries a raised concrete
  median (kerb height) with a New Jersey barrier down the middle (CorridorBuilder.Bridges). Water bridges less than
  150 m apart are one bridge (RoadBuilder, MergeBridgeGap) instead of two decks, two pairs of abutments and a dip.
- Cement-concrete lanes: tools/make_road_textures.py makes `samruddhi_concrete` from Poly Haven's CC0
  brushed_concrete_04 (tined grooves): neutral light grey, sealed saw-cut joints, tyre tracks; one tile per slab, the
  joints on the lane lines (Ribbon's new uOff starts the texture at the median's edge).
- Lane-wise speed limits 80 / 100 / 120: `gantry_lanes` boards (make_art.py lane_limits) on LaneLimits portals every
  2 km; TrafficRules gives the limit of the lane the bus is in (120 by the median, 100 middle, 80 left lane and
  shoulder); the dashboard display shows the limit as a traffic-sign roundel (flashes when over); traffic keeps lane
  discipline on the expressway (lorries and tractors left, buses middle, cars middle and fast lane, under the limit).
- Toll plaza in the Samruddhi style: a white pylon in the median with the emblem disc, stay cables, two curved roof
  wings red on top and white underneath, columns only at the verges and in the median; never on a bridge (the entry
  plaza used to stand on the 550 m Pohara River bridge).
- Round entry/exit points: `Interchange` builds a cloverleaf just past each plaza: the cross road on embankments and a
  bridge over the expressway, four 270-degree loops and four outer slip ramps with crash barriers, grassed
  embankments, and a garden in each loop (lawn, ring path, hedge, spokes). Scenery only, built near the bus.

## Real coach bodies, MSRTC liveries from the user's photographs, Indian traffic

- CGTrader downloads through the user's own Chrome login (tools/cgtrader: open_browser.sh keeps the login in the
  git-ignored Staging/cgtrader-profile; search/info/download scripts drive it; Royalty Free only, Editorial and custom
  licences skipped). Downloaded: Ecoline and AdiPutro JetBus coaches, UTC 1512C Tata bus, Tata 1615 lorry, Maruti 800,
  an auto-rickshaw, a transformer, an apartment block, a food stall (and others that came as .rar/.max/CATPart: not usable
  without unrar or the authoring tools).
- PlayerBodies (editor) turns the Ecoline into Resources/PlayerBodies/ecoline: parts merged by material (Paint, Trim,
  Dark, Interior, Glass, Lamps; 78k triangles in 6 renderers), the tyres and rims split into four corner groups with their
  pivots on the axles. BusSkin.Body puts it on the player's bus for Shivneri, Shivshahi, Shivai, Hirkani and Shayanyaan:
  the box body hidden (BusSkinState remembers and restores), the model's wheels hung under the physics wheels (they spin
  and steer), the collider and the seat layout (floor 1.5 m, 0.82 m pitch) fitted to the coach, the indicators as side
  repeaters, the destination board inside the windscreen, the driver's eye at the coach's own seat.
- Liveries as in the user's photographs (no badges, names or wordmarks): Shivneri sky blue with a white lower side,
  sky-blue streaks and a gold line; Shivshahi white with the orange-red swoosh and orange skirt line; Shivai white with a
  green roof edge and orange speed lines; Hirkani white with the magenta roof edge, lower front, waist and rear stripes;
  Shayanyaan the same in pale sky blue with two decks of dark window bands. Painted ribbons follow the wheel arches; the
  body's real outline comes from its paint mesh. Lalpari is still the box bus (next: the Tata UTC body).
- Traffic: the Ecoline (white) and JetBus (maroon and gold) as private luxury coaches, the black-and-yellow auto with its
  photographed textures, the Tata 1615 lorry (Tata badge removed) and the Maruti 800, brought down from 205k and 705k
  triangles to 26k and 20k by MeshReduce (Unity's MeshLodUtility levels copied out as compact meshes); expressway lane
  discipline (lorries left, buses middle, cars middle and fast lane).
- Driver's view wider (68 degrees, about 115 across on the phone), the eye a little back from the glass.
- Nothing in the road: the toll booths stand off both verges, the booms hinge at the carriageway edges and lift for the
  bus at any speed (no barrier fine), the traffic constable's pedestal is on the kerb corner, the checkpoint barricades and
  constables stand just off the road edges; none of them has a collider.

## More Samruddhi, real cities, the map

- New route Wardha → Karanja (Lad) on the Samruddhi Mahamarg (138.8 km real, 25.6 km of game road, 34 bridges after
  merging): fetch_real.py finds via points on the Samruddhi carriageway between any two towns in the direction of travel
  (samruddhi_route_vias), so OSRM joins the expressway at the interchange nearest the start and leaves it at the one
  nearest the end; Wardha's and Karanja's real streets at the ends; toll plazas and cloverleaf interchanges by itself.
  More of the user's list (Mehkar, Jalna, Chhatrapati Sambhajinagar, Shirdi, Igatpuri with the Kasara ghat tunnels,
  Thane) follows the same way, a few routes at a time (new towns need their stand, Marathi names, map and boards).
- The expressway's median is closed outside the cities (no U-turn openings on Samruddhi).
- City streets by class: main roads with dashed centre lines, black-and-yellow kerbs and raised paver footpaths, local
  streets asphalt, lanes cement concrete. Where the map has few buildings, the road through the city gets its frontage
  (FillFrontage: shop rows near the centre, houses further out, street mouths and chowks kept open).
- The GPS map shows the city's real street network (MapStreets, baked per city) in grey under the route; the expand
  button opens it big at the top of the screen over the HUD and back; tap the big map for 350 m / 900 m / 2.5 km.
- The Tata 1615's Bangladeshi lettering repainted for Maharashtra (tools/repaint_tata.py: MH 32 plates, HORN OK PLEASE,
  NATIONAL PERMIT; the TATA wordmark and the company name removed).

## Day 18: what the phone build showed, fixed

- **Coach bodies on the road** ("size not proportionate, collides with every vehicle", magenta bars, wheels and mirrors
  outside the body): BusSkin measured the downloaded body with world-axis bounding boxes, right only while the bus faced
  the world's z axis (the garage). On a bus standing at an angle the width and length came out metres too big: the
  livery stripes, the mirrors' glass and the side lamps were thrown off the body and the collider grew far bigger than the
  coach. The body is now measured in the bus's own frame (BoundsIn).
- **Tail lamps**: the coach's own lamps were one cream material front and back. The lamps on the last 70 cm are now a red
  TailLight part that BusLights lights at night and brightens on the brakes (RefreshLamps after the body changes).
- **Lalpari**: the box bus (mirrors on rods, boxy wheels) is replaced by a downloaded body. The UTC 1512C model was tried
  and rejected (no lower side panels: you could see through the bus over the wheels); the Lalpari is now built from the
  MSRTC-painted Ashok Leyland (the user's reference photo is a Leyland): its tyres found by shape and split per corner so
  they spin and steer with the physics wheels, stretched along to the game's 6.3 m wheelbase, vermilion with the yellow
  bands and a white swoosh at the back, its own red tail lamps.
- **Flyovers in the cities** ("big gap where bridges/flyovers join"): OpenStreetMap maps a flyover as many bridge pieces
  and its approaches as ordinary roads. Each piece was built on its own at full height: short pieces floated with open
  ends and long flyovers dipped to the ground between pieces. Now the pieces are joined into whole flyovers, each comes
  down along its real approach road on a ramp between solid walls, and a branch meeting another flyover stays up. Short
  culvert bridges are carried at street level (they had left holes in the streets). The expressway's bridge decks and
  ramps overlap their approach barriers (no open segment where they met).
- **Buildings in the river**: the river valley under a city bridge is wider and straighter than the real river; buildings
  and plots are kept out of it.
- **Mesh simplifier**: models with several materials were simplified with the wrong index ranges (a building's walls drawn
  with its glass's triangles). Each material is now simplified on its own; buildings of a few ten thousand triangles are
  kept whole (simplifying a wall closes its window openings).

- **Traffic vehicles' backs** ("tail lamps outside the body, vehicle back not properly created"): the built vehicles are
  lofted with ends that narrow (to a fifth of the width on cars, under half on buses and coaches) while their lamps,
  bumpers, grilles, plates, windscreens and livery stripes were placed at full width at the very tip, floating beside the
  body. Cars now carry them on the lofted surface itself (VehicleKit.SurfZ, facing along it); buses, coaches, sleepers and
  truck cabs have flat ends with chamfered corners, as real ones do, and everything fits inside. Back-seat passengers'
  legs no longer hang under cars and autos (clipped at the floor). The downloaded traffic models are rebuilt with the
  fixed simplifier (the Tata 1615's load body had been mangled by it).

## The city kit (downloaded buildings, CGTrader free, Royalty Free)

- Eight prefabs (Assets/_Game/Prefabs/CityKit): a three-storey commercial block with shop fronts, a two-storey school
  block, a four-storey residential block, two apartment towers, a nine-storey housing block, a city apartment block, a
  plastered town house, a street booth. Photographed facades; turned to face the road, scaled to their real size, no
  metal or glow settings carried over from the files, the sites' logos left out.
- Real footprints near the road (OpenStreetMap) that a kit building fits within 20 % get that building, its front to the
  road (up to 60 a city); the frontage plots get shops, houses and schools from the kit, and tea booths in front of some
  shops. Nagpur: 105 kit buildings, Amravati: 97. Kit buildings are left out of static batching (the SRP batcher draws
  the shared meshes; batched, every copy's vertices would be stored again).
- The whole town filled, not just the road's frontage (FillBlocks): everything already there is mapped (the real
  buildings, every street at its width with a footway, the chowks, flyovers, our road, the river valley), then lots in
  rows parallel to the road out to 200 m on both sides, with lanes between them, take buildings (taller towards the
  centre), gardens and playgrounds; the town's open ground is dusty grass instead of bare soil.
- Not usable: two downloads were .blend / .max only (no Blender here), two had no free file; two were low quality (a
  flat brown block, an untextured strip) and were dropped; the coffee kiosk carried a brand logo and was dropped.

## Streets that join up, junctions and chowks

- City streets meet our road properly: each is cut where it runs on to the road (the map's own copy of our road is left
  out), carried right to the road's edge (or on to it where the map's end stops a few metres short), brought up to the
  road's level over its last 12 m (there had been a step and a gap), opened out with rounded kerb flares, a stop line and
  on main streets a zebra crossing; the footpath and kerb along our road stay open across every mouth.
- Junctions between streets (T, Y and crossroads, found where the map's streets share a point): the streets stop short
  of one junction surface with rounded corners, the footpaths wrap round the corners with their kerbs, and main streets
  get zebra crossings at the junction (they had simply crossed over one another).
- Each street is cement concrete or bitumen, as the municipality laid it: most lanes and many residential streets cement,
  main roads mostly bitumen with some cement ones.
- Chowks on our road: zebra crossings across both arms and a leader's statue on a stone plinth at the corner (signals
  and the name board as before); roundabouts in the town get their raised island with a kerb, a lawn and a statue or a
  memorial column, sized to the streets round them.

## Tunnels and the last Samruddhi stretches

- Routes Sambhajinagar - Shirdi (122 km), Shirdi - Igatpuri (130 km) and Igatpuri - Thane (114 km, seven tunnels; the
  longest bore 5.0 km real). The via points on the expressway now carry the carriageway's bearing to OSRM (a via on the
  other carriageway had sent the route to the next interchange and back: 208 km and a 130 km "tunnel").
- Tunnels from OpenStreetMap (tunnel=yes): the portals and the first 150 m at full size, the bore shortened like the road,
  the road on a straight grade through it. The hill stays over the road (TerrainField), the land is opened at the portal
  (terrain holes; URP's terrain-hole support switched on), each carriageway in its own bore: light wall panels, a grey
  arch, two lamp lines, a raised walkway, jet fans every 120 m, green SOS cabinets every 150 m; a concrete portal with
  the tunnel's board (Marathi and English, its real length). Inside, the sun and sky light fade (DayNight.Shade) and the
  headlights come on; a toast at the portal. Signs before it: TUNNEL AHEAD / HEADLIGHTS ON, NO OVERTAKING.
- Monuments for the new cities: Shri Saibaba Samadhi Mandir (Shirdi), the Dhamma Giri pagoda (Igatpuri), Thane Fort and
  the first-train memorial (Thane).

## Day 19: the review of the phone screenshots (19 pictures, 13 items)

- Obstacles off the roads: every built city street is a tree-free strip (WorldSpec clears, read by TerrainField.Blocked),
  street lights along our road skip the street mouths and are solid; the city check takes any post off a street.
- Streets: the map's own copy of our road beside it is dropped (it had stood as a slab of concrete in the dirt), Y merges
  are joined to the road's edge, street groups not joined to the road network are dropped; the built network is baked
  (StreetNet) for the satnav and the city traffic.
- Flyovers and metro along our road are put over its median (piers and deck together; the piers had stood apart from a
  deck hanging over the lanes); a flyover's two carriageways are built as one deck; a ramp that would come down on our
  road is not built (its walls had stood across the lanes at Rahate Square): that end has a barrier and falsework.
  Metro deck with parapets, plinths and four rails. Flyovers, ramps, the metro viaduct and stations are solid.
- Buses: wheel triangles split into rubber and painted steel by radius, the axle shaft left out, pivots from the tyres'
  bounds (the Lalpari's rear axle had been chrome and stood out of the arch), wheels kept inside the body by their own
  width; the Shivai's green roof line on the real roof edge. Bus checks now include a top view and eight views round.
- Buildings: eight modern wall styles (plaster with chajjas, cladding with ribbon windows, balconies, glass curtain wall,
  office fins, brick, grills, charcoal) chosen by height; the school (giant roof) and the nine-storey block (see-through)
  are out of the kit; nothing is built across a street; lots fill right behind the frontage; the town ground is grass.
- Traffic: leaders and spawns by overlap, not lane number (vehicles had driven through each other where lanes merge);
  StreetTraffic: cars, autos and bikes on the city streets, keeping left, turning at junctions, waiting at mouths and
  turning on to and off our road (shared pool with TrafficManager).
- Controls: tilt steering reads the angle of gravity in the screen's plane (it read the wrong axis in landscape), dead
  zone, smoothing, recentre; the wheel is 460 px.
- Hotel halts (RoadsideBuilder.HotelHalt, HotelHalt): a food plaza with bus bays, a covered walkway, restaurant, the
  drivers' rest rooms, toilets, parking and lamps; open the door and the passengers go in, eat and come back to their
  seats; the driver may eat and sleep; a notice when the halt is complete.
- Satnav (Navigator): the best way to the next stop over our road and the streets, recomputed as the bus moves; leave the
  route and it re-routes (the map shows the new way, the next turn, distance and ETA, alternatives on a chip); no fine for
  driving on a street beside the road, the tow service knows a street is a road.
- City check (CityBuilder.Audit, CITYAUDIT in the build log): pass-through structures made solid, kit buildings upright,
  posts off streets, dead-end streets counted.

## Still to do
- People in photo quality (Microsoft Rocketbox, MIT licence) instead of the built figures.
- A sleeper model for the Shayanyaan at the stands (the parked AC seaters are now the real coach).
- A broader graphics pass (higher-resolution clouds, facade materials).

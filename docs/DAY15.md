# Day 15: solid ground everywhere, duty missions, traffic rules, a truck-sim HUD, MSRTC buses, jungle and farms, metro

## Fixed
- **Falling into the sky off the road.** The phone build stripped Unity's terrain physics (no built scene contains a
  Terrain: the tiles are made at run time), so the ground had no collider. `Assets/link.xml` now keeps `TerrainCollider`
  (and the audio filters made at run time). Checked in the editor with a Play-mode probe (`PROBE=1`): the bus rests on the
  ground 18 to 40 m off the road.
- **Things in the road.** Signs are pushed at least 1.5 m beyond the paved edge (shoulder, lay-by or U-turn widening); the
  village stop board and the shelter posts moved behind the lay-by; poles, signs, pumps and dhabas keep clear of the flyover
  service roads.
- **Tow van** puts the bus back facing the next stop of the trip.

## Driving
- **Duty missions** (`Trips/TripMissions`): at the stand a "TODAY'S DUTY" board offers missions to accept or decline;
  along the road the depot radio offers more (15 s to decide). Pay only on completion, nothing for a failed one. On time to the
  stand, next stop by a time, school children, varat (wedding party), ST parcel, milk cans for the dairy, dindi (pilgrims),
  medical emergency, diesel saver, clean record, night duty (dip for oncoming traffic), monsoon care, chai break, police
  nakabandi, school zone, refuel, breakdown rescue (a broken-down MSRTC bus with its hazards on), silent hospital zone,
  festival crowd, flying-squad ticket check.
- **Traffic rules** (`Trips/TrafficRules`): red lights (the AI traffic stops for them too), speed limits by place (town 40,
  villages 50, by road class, 80 km/h bus limit), wrong side, no indicator at a stop. Fines come off the trip's pay.
- **Diesel** (`Bus/FuelSystem`): a 200 litre tank, refuel at the Sahyadri Fuels pumps, the tow van brings diesel when empty;
  the **speed limiter** (- 60 +) on the dashboard.
- **Every bus sounds different**: Lalpari (Leyland, front engine, open exhaust), Hirkani (Tata), Shivshahi (rear engine),
  Shayanyaan (heavy sleeper), Shivneri (Volvo-type, turbo whistle), Shivai (electric).

## Look
- **HUD like the Indian truck sims**: pause and camera top left; MAP / INFO panel top right (heading-up GPS map: the road, the
  route ahead in saffron, stops, stands; INFO: passengers, tickets, diesel, bus, missions, fines); gear pill (P R N D, or
  + / - in manual), spring brake, horn and speed limiter on the right; pedals bottom right; dashboard with speedometer,
  tachometer, diesel and bus bars and the light / high beam / hazard / wiper switches; dashboard-style icons
  (`tools/make_icons.py`).
- **Settings** rebuilt: tabs (Display, Driving, Sound, Account), a card per setting with an explanation, switches and pills.
- **Picture**: HDR with neutral tone mapping, bloom on lamps and headlights, richer colour, MSAA 2x (4x on High).
- **MSRTC bus**: the Leyland model painted in the Lalpari livery (red, yellow waist stripe, cream roof), doors on the left;
  in the stands (also the buses that come and go) and in traffic. Imported vehicles in traffic: auto-rickshaw (CNG green),
  sport bike, tipper, tanker.
- **Jungle**: groves of 8 - 15 mixed trees on both sides of the road; more and denser forest; the CGTrader tree pack.
- **Farms in 3D**: fences, mud huts with thatch or tin roofs, haystacks, bullock carts, desi cattle, wells, scarecrows.
- **No flat plants**: grass as 3D blade tufts, crops as stems with many leaves.
- **Nagpur Metro trains** run on the viaducts (both ways, station stops).
- **Flyover or under it**: service roads run past the ramp toes with slip lanes from the highway; green direction boards
  before every flyover ("FLYOVER / SERVICE ROAD", "FLYOVER - no stop / BUS STOP - town road").

## Checks
- `PlayShotsRunner.Run` (ROUTE, NIGHT=1) renders day / night driver and chase views with the HUD drawn in; `PROBE=1` checks the
  ground off the road. The runner survives Play mode's domain reload ([InitializeOnLoad] + SessionState).

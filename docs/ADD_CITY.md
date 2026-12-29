# Adding a route (and its cities)

Every route is described by one `RouteSpec` and built with one menu click. Nagpur - Wardha and Nagpur - Amravati are the worked examples.

## Steps
1. **Describe the route** in `Assets/_Game/Editor/RouteSpec.cs`, in `RouteSpecs`: copy `NagpurAmravati`, give it a new name, **add it to the `All` list at the bottom** (menus 15 to 17 and the build list use that list), and change
   - `id`, `sceneName` (the game scene that will be built), `roadName`, `fromCity`, `toCity`;
   - `realKm` (check on a map) and `gameLength` in metres. The scale decides how long the drive takes: about 14 to 17 game metres per real km, i.e. 1.5 real minutes per 78 km at the usual 50 km/h average;
   - `shoulder` (1.5 state road, 2.5 national highway) and `trafficSpeedScale` (1.0, or about 1.15 on a highway);
   - the road's bends: `xAmp/xPeriod` (sideways swing) and `baseY/yAmp/yPeriod` (hills). Different numbers give a different road;
   - `bridgeCentre` (metres along the road, or -1 for none) and `speedBreakers` (metres along the road);
   - `villages`: id (capital letters, used in code), display name, position in metres (real km x metres per km), population;
   - the two stands: `stopId`, display name, name board text, one destination per bay, city size (population weight).
2. **Add the route to the menu** in `Assets/_Game/Scripts/Core/BusCatalog.cs`, `Routes`: same `id`, name, `km`, `finalStopId` (the end stand's `stopId`), the scene name, `available = true`.
3. **Add announcement lines** to `Assets/_Game/Scripts/Audio/AnnouncementLines.cs` for every new stop id in lowercase: `next_<id>`, `arrive_<id>` and (for an end stand) `depart_<id>`. Then run **ST Bus Sim > Export Recording Script** and record them (`docs/RECORDING_SCRIPT.md`).
4. **Add a menu item** in `Assets/_Game/Editor/RouteBuilder.cs` that calls `Build(RouteSpecs.YourRoute)`.
5. Run the menu item. It builds the road, terrain, stands, village stops, passengers, announcements, day and night, traffic and the game session, saves the scene and updates the build list.
6. Run **ST Bus Sim > 15. Check routes**: it verifies the stops and their order, wait points, the menu entry, announcement lines and the build list.
7. Open `Boot`, choose the route and drive it. Village positions and distances are estimates: compare with a map and fix `RouteSpec`. Compare a few real fares on the MSRTC booking site and adjust `Resources/fares.json` if needed.

## Fares and stops
Fares are computed from the real distance between stops (`realKm` scaled by position along the road), so nothing else needs changing. The first stand is order 0, villages follow in road order, the end stand is last.

## What is not automatic yet
- Real photos: stands use a generic kit; replace the look once photos arrive.
- Roads that are not two-lane (four-lane divided highways, ghat roads with hairpins) need new road code.
- A route that does not start at Nagpur needs a different first stand title in `RouteSpec.from`.

## Stands are shared
Define a city's stand once in `RouteSpecs` (`NagpurStand`, `WardhaStand`, `AmravatiStand`) and use it in every route that visits it. `theme` picks the hall and roof colours (0 cream/red, 1 yellow/green, 2 grey/blue).

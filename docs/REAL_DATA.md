# Real roads and cities

Routes are built from real map data, so each road has its real bends and each city its real streets and buildings.

| Step | Command | What it does |
| --- | --- | --- |
| 1 | `python3 tools/fetch_real.py` | Downloads (once, cached in `tools/data/real`): town centres and MSRTC bus stands (OpenStreetMap via Overpass), the real driving route between the stands through the real stops (OSRM), and the streets, building footprints and named shops / landmarks within ~1 km of each stand. Then makes a game plan per route. |
| 1b | `python3 tools/make_boards.py` | Name boards (villages, rivers, chowks, metro stations) for every route, Marathi when mapped. |
| 2 | `python3 tools/gen_routes.py` | Writes `Assets/_Game/Scripts/Core/RouteData.cs`: the route list (real distance, real bus journey time, stops, unlock order) and the route-map lines. |
| 3 | `python3 tools/make_art.py Staging/Art` | Makes the maps (all of Vidarbha, Pune region), Marathi/English sign boards, LED destination boards, the town facade atlas and one sign sheet per city with its real shop names. Copy `Staging/Art/*` into `Assets/_Game/Art` and `Assets/_Game/Resources` (Map, DestBoards). |
| 4 | Unity menu 14 (or `BatchBuild.RunAll`) | Builds every route scene. |

## How a real route becomes a game road
- The cities (1 to 3.6 km from the stand), the last 7.5 km of a ghat, ±280 m around every stop and the bridges with their approaches stay at full size: the bus drives the real streets past the real buildings, chowks, metro and flyovers.
- The open road between them is shortened at most 9 times (about 180 m of game road per real km overall), keeping the shape of its big bends.
- The alignment is curve-limited: small wiggles removed, corners merged when they cannot be rounded to the ruling radius (700 / 380 / 240 / 170 m by road class, 32 m ghat hairpins, 24 m city corners) with a straight between them, then filleted.
- Heights come from SRTM (30 m), grades kept (at most 4.5 %, 7.5 % on ghats); on ghats the real hillside and valley across the road are sampled too.
- Bridges, crossings, villages and land use come from OpenStreetMap along the corridor (tools/real_world.py).
- Stops are the real towns on the way, placed where the real road passes them.
- The clock (Settings > Day speed: Auto) runs so the trip takes as long as the real bus journey.

## Adding a route
Add the towns to `TOWNS`/`APPROX` and a line to `ROUTES` in `tools/fetch_real.py`, a `RouteSpec` in `Assets/_Game/Editor/RouteSpec.cs` (stand, kind of road), the scene name in `tools/gen_routes.py`, the Marathi name in `MarathiText`, then run steps 1-4.

## Licences
Map data © OpenStreetMap contributors (ODbL): the game credits must say so (Assets/_Game/Models/OSM_USED.txt turns the line on). Elevations: SRTM via OpenTopoData (public domain). State outline: Natural Earth (public domain). Routing: OSRM. Fonts in pictures: Noto Sans Devanagari, Rajdhani (SIL OFL).

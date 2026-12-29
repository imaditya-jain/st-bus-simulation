# Day 9 — Amravati stand, Wardha → Amravati, route picker

## Your steps
1. Menu **ST Bus Sim > 13. Build route: Wardha - Amravati (all steps)**. Saves `World_WardhaAmravati.unity` and adds it to the build list.
2. To get the new stand look on the older routes too (Wardha and Amravati stands now have their own colours), rebuild them: **12** (Nagpur - Amravati) and **12b** (Nagpur - Wardha). Or run **14. Build ALL routes** once (a few minutes).
3. Menu **15. Check routes**. The Console should end with `ALL CHECKS PASSED`. It opens each route scene and checks: the stops are the right ones in the right order, each has wait and exit points, the menu entry matches, announcements exist for every stop, the bus starts in the bay that names the destination, the scene is in the build list. It also prints the real distance and the Lalpari fare from the start to each stop.
4. Open `Boot`, press Play, open the route list: Nagpur → Wardha, Nagpur → Amravati (NH 53), Wardha → Amravati. Start each, drive to Amravati, serve every stop (door open in a bay) and finish the trip.
5. Check the real world: Pulgaon about 30 km and Dhamangaon about 85 km from Wardha are my estimates; Kondhali and Talegaon (Nagpur - Amravati) too. Tell me the right distances, and which village stops to add, and I will fix the route data.
6. Marathi lines: new names Pulgaon, Dhamangaon added to `docs/RECORDING_SCRIPT.md`; check the spelling with a native speaker.

## What is new
- **Wardha → Amravati**: 125 km state road (about 2 real minutes), two village stops, own bends, bridge and speed breakers. Wardha is the start stand now (3 bays: Nagpur, Amravati, Chandrapur).
- **Stands are shared**: Nagpur, Wardha and Amravati are each defined once, so a city looks the same on every route. Each has its own hall and roof colours (Nagpur cream and red, Wardha grey and blue, Amravati yellow and green) so you can tell where you are. Real looks wait for photos.
- **The bus now starts in the bay that names the destination** (for example Platform 2, AMRAVATI), so the announcement and the board agree.
- **Route picker**: three routes with distance and the stops on the way; Pune → Mumbai shown as coming later.
- **Route check tool** (menu 15) so a new route can be verified in seconds.

## Known limits
- Amravati's stand is still the generic kit with new colours, not a copy of the real one.
- Routes only run one way (towards Amravati from Nagpur or Wardha); the return trip is not a menu choice yet.
- Wardha → Amravati also needs a real Wardha–Amravati link check on a map (road names and stops).

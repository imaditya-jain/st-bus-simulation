# Day 6 — traffic

## Your steps
1. Menu **ST Bus Sim > 8. Build Day 6 (traffic)** (needs the Day 5 scene from menu 7). Saves `Day6_Traffic.unity`.
2. Press Play and drive the whole route, once by day and once at night (TIME +1 h button or N). Check:
   - traffic flows in both lanes for the whole route, nothing stands blocking the road;
   - slow vehicles (tractors, autos) ahead make you overtake, and there are gaps long enough to do it;
   - nothing drives into your bus by itself (hitting something yourself shows COLLISION and counts "Crashes");
   - at night: fewer cars, mostly trucks, headlights and tail lights lit.
3. Download the free vehicle models from the list (cars, trucks, auto-rickshaw, motorbike, tractor). For each, make a prefab named `car`, `truck`, `auto`, `bike`, `tractor` in `Assets/_Game/Resources/Traffic/`: pivot at the ground in the middle, nose along +z, 1 unit = 1 m. They replace the stand-in boxes automatically. Add them to `CREDITS.md`.
4. Report frame rate on the phone with traffic on, and anything that felt wrong (too many/few, too fast, honks too often).

## How it behaves
- Left-hand traffic: our direction in the left lane, oncoming in the right lane. A fixed pool of 34 vehicles is reused and never destroyed; 22 are active by day (plan: 15–25 near the bus), 8 at night.
- Mix by day: cars 38%, bikes 24%, autos 16%, trucks 14%, tractors 8%. At night: trucks 55%, cars 28%, bikes 13%, autos 4%, no tractors.
- Speeds (km/h): car 55–80, truck 40–55, auto 30–40, bike 40–55, tractor 15–22. The bus tops out at 105, so you can pass everything.
- Each vehicle keeps a safe gap to the one ahead and to your bus; it brakes hard if needed. Vehicles in one lane are spawned at least 45–90 m apart, so overtaking gaps exist. If you overtake into the oncoming lane, oncoming vehicles brake for you.
- Vehicles are solid: you cannot drive through them. They honk when stuck behind something slow and now and then when passing you; never more than one horn per 0.7 s.
- Vehicles appear and disappear out of sight (ahead beyond 300 m, behind beyond 260 m) and when they reach the end of the road.

## Known limits
- Traffic stays on the highway. Stand-area traffic (autos and bikes near the gates) is not in yet.
- AI vehicles never overtake each other, so a tractor holds up the line behind it until you pass. Stand-in vehicles are plain boxes.

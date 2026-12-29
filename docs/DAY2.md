# Day 2 — the road (Nagpur → Wardha)

## Your steps
1. Open the project in Unity and wait for scripts to compile (fix nothing; paste any red errors to Claude).
2. Menu **ST Bus Sim > 4. Build Day 2 Road (Nagpur-Wardha)**. It takes 10–30 seconds and saves `Assets/_Game/Scenes/Day2_NagpurWardha.unity`.
3. Press Play. Drive the whole road and time it (target about 1.5 minutes). Report the time.
4. Optional, for the realistic look: download these CC0 textures from Poly Haven (1k is enough) and drop them in `Assets/_Game/Textures/PolyHaven/`, then run step 2 again.
   - asphalt (file name contains `asphalt`)
   - gravel for the shoulders (`gravel` or `rock`)
   - green grass (`grass`), dry grass/field (`dry`), soil (`soil`, `dirt` or `ground`)
   Only colour/diffuse maps are used; normal/roughness/displacement files are skipped.
5. Add each texture you used to `CREDITS.md` (CC0, no credit needed, but we list it anyway).

EasyRoads3D is not needed: the road is built by our own script so it can be rebuilt with one click.

## What gets built
- 1,300 m of road = 78 km real (16.7 m per real km). Two 3.5 m lanes, 1.5 m shoulders, white edge lines, dashed centre line, gentle curves and slopes.
- Terrain with patchy green / dry / fallow fields, hills at the edges, about 700 low-poly trees (rows along the road, scattered and groves).
- A river with a concrete bridge (3 piers, parapets) at about 745 m.
- 4 speed breakers with warning signs 45 m before each.
- Milestones every 100 m on the left, showing WARDHA / NAGPUR km. 4 green direction boards and 5 yellow warning boards (English only for now; Marathi needs a Devanagari font).
- A `RoadPath` component on `Road_Nagpur_Wardha` holds the centre line for later traffic, stops and fares.

## Tuning
Edit the constants at the top of `Assets/_Game/Editor/RoadBuilder.cs` (curves, hills, bridge position, breaker positions) and run the menu again.

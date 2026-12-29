# Day 3 — bus stands

## Your steps
1. Send 10–20 photos of Ganeshpeth (Nagpur) and Wardha stands: bays, platforms, sheds, boards, canteen, gate. (Needed to replace the generic look; the kit works without them.)
2. Menu **ST Bus Sim > 5. Build Day 3 Stands**. It opens the Day 2 road scene, adds the stands and saves `Day3_Stands.unity`. Day 2 stays untouched.
3. Press Play. You start in Nagpur bay 2. Drive out of the gate, optionally stop at the village pull-out, then park in a Wardha bay.
4. To serve a stop: bay or pull-out, nose along the painted bay, below 1 km/h, door open (F or DOOR button) for about half a second. A green "STOP SERVED" banner appears and the top line shows the next stop.
5. Tell me the real name of the halfway village (it is "Village Stop" for now) and whether bay positions and platform side feel right.

## What gets built
- **Nagpur (Ganeshpeth)** behind the road start: 4 bays, platform with shed and benches, destination boards (Wardha, Amravati, Chandrapur, Bhandara), waiting hall with the stand name, enquiry kiosk, canteen, gate with name board, compound wall, lamps.
- **Wardha** beyond the road end: same kit, 3 bays (Nagpur, Amravati, Chandrapur).
- **Village stop** about 500 m in (about 30 km real) on the left: pull-out, shelter, bench, yellow stop sign.
- Terrain is flattened under all three and trees are removed from them (Day 3 uses its own terrain copy).
- Stop zones are `BusStop` trigger boxes; yellow in the Scene view, green once served.

## Change things
Names, destinations and sizes are constants and strings at the top of `Assets/_Game/Editor/StandBuilder.cs`. Edit, then run the menu again.

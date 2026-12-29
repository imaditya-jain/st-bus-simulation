# Day 8 — Nagpur to Amravati (NH 53)

## Your steps
1. Menu **ST Bus Sim > 12. Build route: Nagpur - Amravati (NH 53, all steps)**. It takes about a minute (bigger terrain) and saves `World_NagpurAmravati.unity`. Menus 9 (URP asset) and 10 (Boot and MainMenu) must have been run once.
2. Open `Boot`, press Play, choose **Nagpur → Amravati (NH 53)** in the menu and start. Or open the scene and play directly.
3. Drive the whole route. Check:
   - the drive takes about 2.5 real minutes at normal speed;
   - the road looks different from Nagpur - Wardha (more bends and hills, wider paved shoulders, a river and bridge about 45% of the way);
   - the stops are Nagpur, Kondhali, Talegaon, Amravati; the announcements say the right names;
   - fares for Nagpur to Amravati are 26 stages (155 km / 6): Lalpari 26 x 11.40 = ₹296;
   - traffic is a little faster than on the state road.
4. Check the village positions on a map. I placed Kondhali about 30 km and Talegaon about 100 km from Nagpur from memory; tell me the real distances (and Karanja and Tiwsa positions if you want them in later) and I will correct them.
5. Wardha route is unchanged. If you want it rebuilt with the new code (different terrain edges), run menu 12b.

## What changed under the hood
- The road, stand and village builders are now driven by a `RouteSpec` (`Assets/_Game/Editor/RouteSpec.cs`) instead of Nagpur - Wardha constants. Menu 12 runs every step (road, stands, passengers, announcements, day and night, traffic, session) for any route in one go. `docs/ADD_CITY.md` explains how to add the next route.
- Scale: 13.9 game metres per real km on NH 53 (16.7 on Nagpur - Wardha) so the 155 km drive is about 2.5 minutes. Fares and the on-time schedule use the real km.
- Services: semi-fast and non-stop skip the village stops (Kondhali, Talegaon), as before.

## Known limits
- Amravati's stand uses the generic stand kit. Day 9 refines it and links Wardha to Amravati.
- NH 53 is built as a two-lane road with wide shoulders, not a four-lane divided highway.
- Karanja (Ghadge) and Tiwsa, also on the plan's list, are not included.

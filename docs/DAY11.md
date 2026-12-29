# Day 11 — polish: rain, graphics presets, performance, bug fixes

I cannot run Unity or your phone from here, so the plan's goal for today ("no drops under 60 fps on Medium") is **not yet verified**. This day fixes what I could find by reading the code, adds rain, tightens the presets and gives you tools to find the rest.

## Your steps
1. **First, open the project in Unity and look at the Console.** Ten days of code were written without ever being compiled. If there are red errors, paste them to me before anything else: that is the quickest win for the whole project.
2. Rebuild the routes (menu **14. Build ALL routes**) so the cheaper traffic vehicles and nothing else stale are in the scenes. (Rain needs no rebuild: the game adds it itself.)
3. Run **17. Scene statistics**. It estimates draw calls and triangles near the road for each route against the plan's budget (under 200 draw calls, under 500k triangles) and shows which objects use the most.
4. In the main menu pick **Weather: Rain or Heavy rain** (next to Time of day) and drive. Check the look, the sound and that the bus is a little less grippy but still controllable.
5. On the A35: development build (menu 11b), Settings > Show FPS, play each route on **Medium** at 60 fps, in clear weather and in heavy rain, by day and at night. Send me `perf_log.csv` and a Profiler screenshot of the worst moment. That is how we get to "no drops under 60".

## Bugs fixed (found by reading the code)
- **A second trip started with every stop already "served"**, and the crash count carried over (after "Drive again", or after returning to the menu). Both now reset every time a scene loads.
- **Garbage every frame**: the HUD built text strings and a StringBuilder every frame, and the speedometer a new string each frame. They now update only when the value changes (the trip lines 4 times a second). On a phone, garbage causes small frame hitches.
- **Indicator lamps** switched shader keywords every frame; now only when a lamp actually changes.
- **Sun, ambient light, fog and sky** were recomputed every frame; now 5 times a second (a game minute is one real second, so you cannot see the difference).

## Performance changes
- **Traffic draw calls cut from about 130 to about 22**: each stand-in vehicle used 6 materials; it now uses one, colours coming from a tiny palette texture, and the lamps glow at night through an emission map. (Real vehicle models you add later can use their own materials.)
- **Presets** (Settings > Graphics) now also scale: rain streak count (Low 25%, Medium 60%, High 100%), people waiting at stops (Low 60%), traffic (55% / 100% / 115%), tree and terrain detail, render scale (60 / 80 / 100%), shadows (off / hard / soft). Auto quality still steps the render scale down if the phone cannot keep up.

## Rain
Chosen in the menu (Clear, Rain, Heavy rain), builds up from the start:
- sky darkens, fog closes in and turns grey;
- rain streaks follow the camera; rain and thunder sounds (quieter inside AC buses);
- the road turns darker and glossy;
- the bus has up to 22% less grip, traffic drives up to 18% slower with longer gaps.

## Known limits
- Nothing in the project has been compiled yet (see step 1).
- Rain has no splashes on the ground, no windscreen drops or wipers.
- The scene statistics are an estimate; the terrain and trees are not counted.

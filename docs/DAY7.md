# Day 7 — menus, HUD, performance, APK

## Your steps
1. **Menu 9 first.** It creates and assigns a mobile URP pipeline asset. Without one, URP materials render pink. Earlier days only installed the URP package and never assigned an asset, so if your scenes looked pink, this is the fix. If menu 9 prints a message that it could not create the asset, follow it (Create > Rendering > URP Asset (with Universal Renderer), then assign it in Project Settings > Graphics and Quality).
2. If scenes were pink, re-run menus 2, 4, 5, 6, 7, 8 in order.
3. **Menu 10**: builds Boot, MainMenu and World_Vidarbha and sets the build list to those three. Open `Boot` and press Play: splash, menu, pick a bus and route, start the trip.
4. Play a full trip. At Wardha with the door open you get the result screen (score, stars, money). Money unlocks the other buses; check that unlocking works and the choice is remembered after quitting.
5. Menu 3 (Android settings), then **menu 11b**: builds a development APK with the profiler and installs it on the A35 (USB debugging on).
6. On the phone: Settings > Show FPS: On. Play the whole route three times (plan) and note: fps average and 1% low, any hitch spots, phone heat after 15 minutes, anything that crashed or looked wrong.
7. Send me `perf_log.csv` (`adb pull /sdcard/Android/data/com.stbussim.game/files/perf_log.csv`) and the Profiler screenshot of a slow moment (Window > Analysis > Profiler while the dev build runs). I will fix what is below 60 fps from that.

## What is in
- **Main menu**: 6 buses (Lalpari free; Hirkani, Shivshahi, Shivai, Shayanyaan, Shivneri unlock with ticket money), routes (Nagpur to Wardha playable, others greyed), service (Ordinary / Semi-fast / Non-stop; non-ordinary skip the village stop), time of day (morning, afternoon, evening, night). Settings and credits. Other buses use the placeholder body in their own colours until real models exist.
- **HUD**: speed, gear, clock, next stop and distance, passengers and money (from earlier days), plus a pause button (Esc in the editor).
- **Trip result screen**: stops served, on time, smooth braking, crashes, passengers, ticket money, 1-3 stars; saved progress.
- **Settings**: graphics preset Low / Medium / High (render scale 60 / 80 / 100%, shadow distance, tree and terrain detail, traffic amount), frame rate 30 / 60 / 90 / 120, volume, subtitles, Show FPS, Auto quality. Default Medium and 60 fps, as the plan says for heat and battery.
- **Performance tools**: FPS overlay with 1% low, memory and traffic count; per-second CSV log; automatic render-scale drop (then shadows off) if the phone cannot hold the frame rate; static batching on stands, signs and milestones.
- **APK build**: menus 11 and 11b, IL2CPP, ARM64, Android 8+, landscape.

## What I could not check
I cannot run Unity or the phone from here, so the 60 fps goal is **not yet verified**: that needs your A35 numbers. The plan's budgets are: under 200 draw calls, under 500k triangles, under 600 MB textures, 15-25 traffic vehicles, shadows on the bus only. The likely costs are traffic (about 6 draw calls per vehicle), trees, the terrain and real-time shadows; the settings above already scale those.

## Known limits
- Menu and result text are English only (Unity text cannot join Devanagari letters).
- Only the Nagpur - Wardha route exists; other routes are placeholders in the menu.
- Shivai has no fare in the plan's table, so it uses the Shivshahi rate until you check the real one.

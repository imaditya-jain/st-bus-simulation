# ST Bus Sim

A mobile driving game: drive MSRTC-style buses between Maharashtra cities, stop at stands, carry passengers, collect real fares. Unity 6 (6000.6.3f1 or newer), URP, Android (Samsung Galaxy A35 target, 60 fps).
Fan-made; no official MSRTC logos or livery.

## Quick start
1. **Install**: Unity Hub, then Unity **6000.6.3f1** with the **Android Build Support** module (OpenJDK, SDK and NDK ticked). On your phone turn on Developer options and USB debugging.
2. **Open**: Unity Hub > Projects > Add > Add project from disk > this folder, with editor 6000.6.3f1. The first open takes a few minutes. Open **Window > General > Console**: it should have no red errors.
3. **Play**: in the Project window open `Assets/_Game/Scenes/Boot.unity` and press Play. Splash, then the main menu: pick a bus, route, time of day and weather, press START TRIP.
4. **Rebuild the scenes** (only if you change the builders, or on a fresh clone without the generated scenes): menu **ST Bus Sim > 14. Build ALL routes**, then **10. Build Day 7 scenes**. A fresh machine can do all of it without opening a window:
   `Unity -batchmode -nographics -quit -projectPath . -executeMethod BatchBuild.RunAll -logFile build.log` (look for "BATCH" lines in the log).
5. **Check**: menus **15. Check routes**, **16. Check buses, fares and saves**, **17. Scene statistics**.
6. **On your phone**: menu **3. Android Build Settings**, plug the phone in, then **11b. Build Development APK and Run on phone**. Settings > Show FPS shows the frame rate.

How to drive in the editor: W/S throttle and brake, A/D steer, F opens the door (needed to stop at a bay), Space handbrake, R drive/reverse, V camera, Esc pause. Full list below.

If the **ST Bus Sim** menu is missing, Unity has compile errors: look in the Console.

## Details
1. Install Unity Hub, Unity 6000.6.3f1+ with Android Build Support (OpenJDK, SDK, NDK), Blender, Git and Git LFS (`git lfs install`).
2. Unity Hub > Add > Add project from disk > this folder.
3. First time only, in this order (menus under **ST Bus Sim**; each saves its own scene):
   1. Install URP, then **9. Project setup (URP asset, mobile)**
   2. 2 (Day 1 test), 4 (road), 5 (stands), 6 (passengers), 7 (night, sounds, announcements), 8 (traffic), 10 (game scenes)
4. Other routes: **12** Nagpur - Amravati, **13** Wardha - Amravati (or **14** for all), then **15. Check routes**. Adding routes: `docs/ADD_CITY.md`. **16. Check buses, fares and saves** verifies services, fares and save/load without playing; **17. Scene statistics** estimates draw calls and triangles.
5. Open `Assets/_Game/Scenes/Boot.unity` and press Play: splash > main menu > trip.

Keyboard in the editor: W/S throttle and brake (pressed progressively), A/D steer, Space spring brake, R drive/reverse, C/Z shift up/down (manual), H horn, F door, Q/E/X indicators and hazard, V camera, L headlights, K high beam, U wipers, T tow van, N skip an hour, F3 FPS overlay, Esc pause. What changed on Day 13: `docs/DAY13.md`.

## Build the APK
- **11. Build Android APK** > `Builds/STBusSim.apk`; install with `adb install -r Builds/STBusSim.apk`.
- **11b. Build Development APK** builds with the profiler connected and runs it on the plugged-in phone (USB debugging on).
- Frame-rate log: `adb pull /sdcard/Android/data/<package id>/files/perf_log.csv` (package id is set in menu 3; default `com.stbussim.game`).

## Release to Google Play (internal testing)
See `docs/RELEASE.md`: menus **18** (check), **19** (signed AAB), **19b** (signed APK to test), **20** (placeholder icon and store pictures). Texts: `docs/STORE_LISTING.md`, `docs/PRIVACY_POLICY.md`. Signing passwords come from environment variables, never from the project.

## Release checklist
- Fill `CREDITS.md` (every third-party asset, source, licence); the release build copies it into the in-game credits screen, and menu 18 fails if third-party files exist but none are listed.
- Check wording of the Marathi announcements with a native speaker; record them (`docs/RECORDING_SCRIPT.md`).
- Compare 5-10 real MSRTC fares and set `correction` per service in `Assets/_Game/Resources/fares.json`.
- Legal advice on branding before any public release. If OpenStreetMap data is ever used, add the file `Assets/_Game/Models/OSM_USED.txt` and the credits screen will show "Map data (c) OpenStreetMap contributors" (required by its licence).
- Push to Git every day (large files go in LFS via `.gitattributes`).

## More
- `docs/ARCHITECTURE.md`: what each script does.
- `docs/DAY1.md` ... `docs/DAY18.md` (18: the graphics upgrade): what each day built and how to check it.
# st-bus-simulation

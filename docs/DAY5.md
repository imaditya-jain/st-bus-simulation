# Day 5 — Marathi announcements, sounds, day and night

## Your steps
1. Menu **ST Bus Sim > 7. Build Day 5 (announcements, sounds, day-night)**. It opens the Day 4 scene and saves `Day5_Night.unity`.
2. Press Play. The scene starts at 17:30. After 2.5 s an announcement plays at Nagpur (chime, then the lines; English subtitles show because there are no recordings yet).
3. Drive off. At 18:30 (about a minute of play) it gets dark: street lamps and headlights come on. Use the **TIME +1 h** button (or N) to jump ahead; L toggles the headlights by hand.
4. Record the lines (see `docs/RECORDING_SCRIPT.md`): one file per line, named exactly as listed, dropped in `Assets/_Game/Resources/Announcements/`. Have a native speaker check the Marathi wording first. If you prefer TTS, tell me and I will set it up (the AI4Bharat model is gated: confirm commercial terms first).
5. Optional: real sound files. Any file named `engine_loop`, `horn_loop`, `bell`, `door_open`, `door_close`, `gear_thunk`, `tick`, `tock`, `ambience_stand`, `wind_loop`, `announce_chime` placed in `Assets/_Game/Resources/Audio/` replaces the generated placeholder. Add each to `CREDITS.md` (Freesound: CC0 or CC BY only).
6. Report: is the announcement clear and well timed, is night dark enough but still drivable, do headlights/lamps look right, are any sounds too loud or annoying on the phone?

## When announcements play
- Nagpur, 2.5 s after start, before you leave: welcome, platform number, "bus to Wardha will leave shortly".
- On serving a stop: "we have reached ..." (village, Wardha, Nagpur). At the first stop it plays the departure lines if they have not played yet.
- After you pull away from a stop (above 8 km/h): "next stop ...".

## Sounds
Engine (pitch follows rpm), gear thunk on shifts, horn, door open/close, indicator tick-tock, conductor's bell (rings when the door closes after a stop), crowd ambience near the Nagpur and Wardha stands, wind that grows with speed.

## Day and night
GameClock: 1 real second = 1 game minute (a full day is 24 minutes). Sun and moon, sky, fog and ambient light follow the clock. Night is 18:30–06:00: street lamps glow, headlights switch on. Real-time lights are limited to the two headlights to keep phones fast.

## Known limits
- Subtitles are English only: Unity's built-in text cannot draw Devanagari conjuncts correctly.
- No street lamps along the open highway, only at the stands and the village stop.

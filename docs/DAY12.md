# Day 12 — signed release build, Play Console internal testing, credits

**Done when:** friends install from the internal test link. That last step needs your Google account, so it is yours; everything before it is automated. The full walk-through is `docs/RELEASE.md`.

## Your steps (about an hour, plus Google's waiting time)
1. Open Unity and check the Console for red errors first (the project has never been compiled; paste any to me).
2. Edit `Assets/_Game/Editor/release_config.json`: your **application id** (permanent once uploaded), company name, version.
3. `tools/create_keystore.sh`, back the keystore up, then set the four `STBUS_...` environment variables in the shell you start Unity from (`docs/RELEASE.md` step 1). Never send the keystore or passwords to anyone, including me.
4. Menus: **20** (icon), **18** (check; fix every FAIL), **19b** (signed APK: install and play a full trip), **19** (signed AAB).
5. Play Console: create the app, complete the declarations with the answers in `docs/STORE_LISTING.md`, host the privacy policy (fill in your name and email), upload the `.aab` to Internal testing, add your friends' Gmail addresses, send them the opt-in link.
6. Report: did menu 18 pass, did the release APK play correctly (no debug buttons), did the upload go through, did a friend manage to install?

## What is new
- **Release identity** in one file (`release_config.json`); the Android settings menu (3) reads it. Target API is "Auto" (newest SDK you have installed).
- **Menu 18**: checks the identity, build list, every route scene, IL2CPP/ARM64, URP asset, credits, store documents, icon and signing, and tells you what to fix.
- **Menus 19 / 19b**: signed release AAB (Google Play) or APK (for testing): Development off, no Unity splash, version code +1 only on a successful build, keystore passwords read from environment variables and removed from the project afterwards, warning near the 200 MB limit.
- **Menu 20**: placeholder app icon and 1024 x 500 feature graphic drawn in code (replace with real art before production).
- **Credits made honest**: the in-game credits and the splash used to name OpenStreetMap, Poly Haven, Mixamo and Freesound whether or not they were used (no OSM data is used at all). They now list only what is really in the project, plus every row of `CREDITS.md`. Menu 18 fails if third-party files exist and `CREDITS.md` lists none.
- **Documents**: `docs/RELEASE.md`, `docs/PRIVACY_POLICY.md` (no data collected, no network, no ads), `docs/STORE_LISTING.md` (descriptions, content rating and data-safety answers).

## Known limits
- I cannot sign, upload or test on a phone from here, and the release build has never been run.
- Placeholder icon and graphics; no screenshots yet.
- The privacy statement that no Unity services are used must be confirmed by you in Package Manager and Project Settings > Services.
- Google's rules (minimum target API, 16 KB pages, closed-test requirement for new personal accounts) change: check the Play Console messages.

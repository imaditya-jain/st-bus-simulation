# Release guide: signed build and Google Play internal testing

Goal (Day 12): your friends install the game from a Google Play internal-testing link.
I cannot do the Google Play steps for you (they need your Google account); everything else is automated by menus 18, 19 and 20.

## 0. Before you start
- A Google Play developer account (one-time fee, identity check). If it is a personal account created after November 2023, Google also requires a closed test with a minimum number of testers for 14 days before you can publish to production (check the current rule in Play Console). Internal testing, which is what we do now, has no such wait.
- Decide the **application id** (for example `com.yourname.stbussim`) and your **company name**. Put them in `Assets/_Game/Editor/release_config.json`. **The application id can never be changed after the first upload.**
- Do not use "MSRTC", its logo or its livery in the name, icon or screenshots (plan: legal advice before a public release).

## 1. Create the signing key (once)
1. `tools/create_keystore.sh` (needs `keytool`: it is inside your Unity install, see the script header). It asks for two passwords and your name.
2. **Back up the keystore file and both passwords** (cloud drive and an offline copy). Never commit them, never paste them into any chat.
3. In the terminal you start Unity (or Unity Hub) from:
   ```
   export STBUS_KEYSTORE_PATH="$HOME/stbussim-upload.keystore"
   export STBUS_KEYSTORE_PASS='...'
   export STBUS_KEY_ALIAS=upload
   export STBUS_KEY_PASS='...'
   ```
   The build menu reads these, signs with them and clears them from the project afterwards.
   This key is the *upload key*: Google Play re-signs your app with its own key (Play App Signing), so a lost upload key can be reset through Play Console support.

## 2. Check and build
1. Menu **20. Generate placeholder icon and store pictures** (writes `store/icon_512.png`, `store/feature_graphic_1024x500.png`, sets the app icon).
2. Menu **18. Release: check everything**. Fix every FAIL; read every WARN.
3. Menu **19b. Release: build signed APK**, install it (`adb install -r Builds/STBusSim_*.apk`) and play a full trip on the phone: this is the same code and signing as the store build. Check there is no TIME +1 h button, the FPS overlay is off, the credits screen is right.
4. Menu **19. Release: build signed AAB (Google Play)** -> `Builds/STBusSim_<version>_<code>.aab`. The version code goes up by one on every successful build; Google Play needs a higher one for every upload.

## 3. Prepare Play Console (once)
Play Console > Create app: name `ST Bus Sim`, default language, App (Game), Free, accept the declarations. Then Dashboard > "Set up your app":
- **Privacy policy**: host `docs/PRIVACY_POLICY.md` as a web page (GitHub Pages works) and paste the URL. Fill in your name and contact email in it first.
- **App access**: all features available without login.
- **Ads**: none. **Content rating**: answer the questionnaire from `docs/STORE_LISTING.md`. **Target audience**: your choice (see the note there). **Data safety**: no data collected or shared (answers in `docs/STORE_LISTING.md`). **Government app / news app / financial features / health**: none.
- Store listing: name, short and full description from `docs/STORE_LISTING.md`, icon and feature graphic from `store/`, at least 2 phone screenshots (landscape, taken on the A35). Internal testing does not need the finished listing, production does.

## 4. Internal testing
1. Play Console > **Testing > Internal testing > Testers**: create an email list and add your friends' Google (Gmail) addresses (up to 100). Save.
2. **Releases > Create new release**: accept Play App Signing, upload the `.aab`, name the release (for example `0.1.0 (1)`), add release notes, **Save > Review release > Start rollout to Internal testing**.
3. On the Testers tab copy the **"Join on Android" link** (opt-in URL) and send it to your friends.
4. Each friend opens the link on their phone while signed in with the invited Google account, taps **Accept / Become a tester**, then installs from the Play Store page that opens. The first release can take from a few minutes to a few hours to appear.
5. Next versions: bump nothing by hand, run menu 19 again, upload the new `.aab` as a new release; testers get the update through Play Store.

## 5. If something goes wrong
- *Upload rejected, "version code already used"*: menu 19 again (it increments), or the earlier build failed after uploading: check `Builds/`.
- *"Your app targets an API level that is too low"*: install the newest Android SDK in Unity Hub (Add modules), the target is `Auto` = newest installed.
- *16 KB page size warning*: use the newest Unity 6 patch and NDK that Unity Hub offers; Google requires 16 KB support for new apps on recent Android targets.
- *Size*: Google Play limits the base module of a bundle to 200 MB. Menu 19 builds with "Split Application Binary" on, so the game data goes into an install-time Play Asset Delivery pack (downloaded with the app, with a separate, much larger allowance), and the game itself is not capped at 200 MB. Side-loaded APKs (19b, 11, 11b) stay in one file.
- *Build fails at signing*: check the four environment variables are set in the shell Unity was started from (menu 18 tells you which are missing).
- Test a bundle on a phone without Google Play: `bundletool build-apks --bundle=Builds/x.aab --output=x.apks --ks=$STBUS_KEYSTORE_PATH --ks-key-alias=upload --connected-device` then `bundletool install-apks --apks=x.apks`.

## 6. Before production (not today)
Real icon and screenshots, a native-speaker check of the Marathi announcements and recordings, fare check against MSRTC prices, legal advice on branding, `CREDITS.md` complete, the closed-test requirement for new personal accounts, the A35 performance numbers (60 fps on Medium).

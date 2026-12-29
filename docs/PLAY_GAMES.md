# Saving progress to the player's Google Play account

The game already has the code (`Assets/_Game/Scripts/Core/CloudSave.cs`): when a player signs in from
**Settings > Sign in with Google Play**, every save also goes to their Play Games "Saved Games" slot, and on a new
phone the cloud copy is used if it has more finished trips. It switches on when these steps are done (they need your
Google accounts, so they cannot be done for you):

1. **Play Console**: create the app (package `com.stbussim.game` or your own id in `release_config.json`), then
   *Grow > Play Games Services > Setup and management > Configuration*: create a Play Games Services project.
2. In that configuration turn on **Saved Games**.
3. **Credentials**: add an *Android* credential with your app's package name and the SHA-1 of your **upload key**
   (and of the Play App Signing key, shown in Play Console > Setup > App integrity). Note the **Project ID** (a number).
4. Add your Google account (and testers) under *Testers* while the game is unpublished.
5. In Unity: download the **Google Play Games plugin for Unity** (github.com/playgameservices/play-games-plugin-for-unity,
   latest `.unitypackage` from Releases) and import it (*Assets > Import Package > Custom Package*).
6. *Window > Google Play Games > Setup > Android setup*: paste the resources XML from Play Console
   (Configuration > *Get resources*), set the package name, click **Setup**. Let the dependency resolver run.
7. *Edit > Project Settings > Player > Android > Scripting Define Symbols*: add `PLAY_GAMES_PLUGIN`.
8. Build a release (menu 19) signed with your upload key and install it through a Play testing track
   (internal testing is fastest): Play Games sign-in only works for builds whose certificate is registered in step 3.

Never put the keystore or its passwords in the project; the release builder reads them from environment variables
(see `docs/RELEASE.md`).

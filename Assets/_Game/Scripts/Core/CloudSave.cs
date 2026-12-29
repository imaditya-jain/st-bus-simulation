using System;
using System.Text;
using UnityEngine;
#if PLAY_GAMES_PLUGIN
using GooglePlayGames;
using GooglePlayGames.BasicApi;
using GooglePlayGames.BasicApi.SavedGame;
#endif

/// <summary>
/// Progress in the player's Google Play account (Play Games Services "Saved Games"), so it survives a new phone.
/// Works once the Google Play Games plugin is imported and the scripting define PLAY_GAMES_PLUGIN is set
/// (see docs/PLAY_GAMES.md); without it this does nothing and progress stays on the phone (PlayerPrefs).
/// The cloud copy is used when it has more finished trips than the phone's copy.
/// </summary>
public static class CloudSave
{
    const string SlotName = "stbus_progress";
    public static bool Available =>
#if PLAY_GAMES_PLUGIN
        true;
#else
        false;
#endif
    public static bool SignedIn { get; private set; }
    public static string Status { get; private set; } = Available ? "Not signed in" : "Google Play not set up in this build";
    public static event Action Changed;

    public static void SignIn()
    {
#if PLAY_GAMES_PLUGIN
        PlayGamesPlatform.Activate();
        PlayGamesPlatform.Instance.Authenticate(status =>
        {
            SignedIn = status == SignInStatus.Success;
            Status = SignedIn ? "Signed in: " + PlayGamesPlatform.Instance.GetUserDisplayName() : "Sign-in failed (" + status + ")";
            Changed?.Invoke();
            if (SignedIn) Pull();
        });
#endif
    }

    /// <summary>Called by SaveSystem.Save: writes the progress to the cloud too.</summary>
    public static void Push(string json)
    {
#if PLAY_GAMES_PLUGIN
        if (!SignedIn) return;
        Open((ok, game, client) =>
        {
            if (!ok) return;
            var meta = new SavedGameMetadataUpdate.Builder().WithUpdatedDescription("ST Bus Sim progress").Build();
            client.CommitUpdate(game, meta, Encoding.UTF8.GetBytes(json), (s, g) => { Status = s == SavedGameRequestStatus.Success ? "Saved to Google Play" : "Cloud save failed"; Changed?.Invoke(); });
        });
#endif
    }

    /// <summary>Reads the cloud copy and keeps it if it is further along than the phone's.</summary>
    public static void Pull()
    {
#if PLAY_GAMES_PLUGIN
        Open((ok, game, client) =>
        {
            if (!ok) return;
            client.ReadBinaryData(game, (s, data) =>
            {
                if (s != SavedGameRequestStatus.Success || data == null || data.Length == 0) return;
                var cloud = JsonUtility.FromJson<SaveData>(Encoding.UTF8.GetString(data));
                if (cloud != null && cloud.trips > SaveSystem.Data.trips) { SaveSystem.Replace(cloud); Status = "Progress loaded from Google Play"; }
                Changed?.Invoke();
            });
        });
#endif
    }

#if PLAY_GAMES_PLUGIN
    static void Open(Action<bool, ISavedGameMetadata, ISavedGameClient> then)
    {
        var client = PlayGamesPlatform.Instance.SavedGame;
        client.OpenWithAutomaticConflictResolution(SlotName, DataSource.ReadCacheOrNetwork, ConflictResolutionStrategy.UseLongestPlaytime,
            (status, game) => then(status == SavedGameRequestStatus.Success, game, client));
    }
#endif
}

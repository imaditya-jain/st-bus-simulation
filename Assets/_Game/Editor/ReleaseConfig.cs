using System.IO;
using UnityEngine;

/// <summary>
/// Release identity, read from Assets/_Game/Editor/release_config.json. Edit that file; do not put passwords in it.
/// The application id is permanent once an app is uploaded to Google Play: choose it before the first upload.
/// </summary>
[System.Serializable]
public class ReleaseConfig
{
    public const string Path = "Assets/_Game/Editor/release_config.json";
    public const string PlaceholderId = "com.stbussim.game";
    public const string PlaceholderCompany = "YourName";

    public string applicationId = PlaceholderId;
    public string productName = "ST Bus Sim";
    public string companyName = PlaceholderCompany;
    public string versionName = "0.1.0";

    public static ReleaseConfig Load()
    {
        try { if (File.Exists(Path)) return JsonUtility.FromJson<ReleaseConfig>(File.ReadAllText(Path)) ?? new ReleaseConfig(); }
        catch (System.Exception e) { Debug.LogWarning("release_config.json unreadable, using defaults: " + e.Message); }
        return new ReleaseConfig();
    }

    public bool IsPlaceholder => applicationId == PlaceholderId || companyName == PlaceholderCompany;

    public bool ValidId
    {
        get
        {
            if (string.IsNullOrEmpty(applicationId)) return false;
            return System.Text.RegularExpressions.Regex.IsMatch(applicationId, @"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$");
        }
    }
}

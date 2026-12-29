using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The sound of the stops around the bus: a crowd murmur near the city stands (louder as you pull in) and a smaller one at
/// village stops, and vendors calling out what they sell ("चहा, गरम चहा!", "वडापाव!", "थंडगार पाणी!") while the bus stands
/// there. A vendor call is a recording from Resources/Audio/Vendors when there is one, else the phone's voice at a
/// vendor's pitch, and only when the stand loudspeakers are quiet (the announcements always come first).
/// </summary>
public class StopSoundscape : MonoBehaviour
{
    static readonly string[] Calls =
    {
        "चहा, गरम चहा!", "वडापाव, गरमागरम वडापाव!", "शेंगदाणे, चिक्की, शेंगदाणे!", "थंडगार पाणी, पाणी बॉटल!",
        "आजचा पेपर, पेपर!", "केळी, संत्री, घ्या!", "भेळ, भेळ, ताजी भेळ!", "कणीस, भाजलेलं कणीस!",
    };
    static readonly string[] CallsEn =
    {
        "Chai, garam chai!", "Vada pav, hot vada pav!", "Peanuts, chikki!", "Cold water, water bottle!",
        "Today's paper!", "Bananas, oranges!", "Bhel, fresh bhel!", "Roasted corn!",
    };

    BusController bus;
    readonly List<(Vector3 pos, bool village)> stops = new List<(Vector3, bool)>();
    AudioSource crowd, calls;
    AudioClip[] recorded;
    float callTimer = 6f;
    readonly System.Random rnd = new System.Random();

    void Start()
    {
        bus = FindAnyObjectByType<BusController>();
        if (bus == null) { enabled = false; return; }
        var seen = new HashSet<string>();
        foreach (var s in FindObjectsByType<BusStop>()) if (seen.Add(s.stopId + s.transform.position.ToString("F0"))) stops.Add((s.transform.position, s.villageStop));
        crowd = gameObject.AddComponent<AudioSource>();
        crowd.clip = SoundBank.Get("crowd_babble"); crowd.loop = true; crowd.volume = 0f; crowd.spatialBlend = 0f; crowd.Play();
        calls = gameObject.AddComponent<AudioSource>();
        calls.spatialBlend = 0f; calls.playOnAwake = false;
        recorded = Resources.LoadAll<AudioClip>("Audio/Vendors");
    }

    void Update()
    {
        float nearStand = float.MaxValue, nearVillage = float.MaxValue;
        var p = bus.transform.position;
        foreach (var (pos, village) in stops)
        {
            float d = Vector3.Distance(p, pos);
            if (village) nearVillage = Mathf.Min(nearVillage, d); else nearStand = Mathf.Min(nearStand, d);
        }
        // BusAudio already plays the big stands' ambience close in; this carries it further out and adds the village crowds
        float want = 0.22f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(40f, 160f, nearStand)))
                   + 0.12f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(15f, 70f, nearVillage)));
        crowd.volume = Mathf.Lerp(crowd.volume, want * GameSettings.MasterVolume, 2f * Time.deltaTime);

        // vendors call while the bus is slow near a stop
        float near = Mathf.Min(nearStand, nearVillage);
        if (near > 70f || bus.SpeedKmh > 12f) return;
        callTimer -= Time.deltaTime;
        if (callTimer > 0f) return;
        callTimer = 7f + (float)rnd.NextDouble() * 9f;
        var ann = AnnouncementPlayer.Instance;
        if (ann != null && ann.Busy) return;
        if (recorded != null && recorded.Length > 0)
        {
            calls.PlayOneShot(recorded[rnd.Next(recorded.Length)], 0.5f * Mathf.Lerp(1f, 0.4f, near / 70f) * GameSettings.MasterVolume);
            return;
        }
        if (!GameSettings.MarathiVoice || !MarathiVoice.Ready || MarathiVoice.IsSpeaking) return;
        int k = rnd.Next(Calls.Length);
        MarathiVoice.Speak(MarathiVoice.SpeaksDevanagari ? Calls[k] : CallsEn[k], 0.85f + (float)rnd.NextDouble() * 0.5f, 1.05f);
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Decides which announcement to play when, MSRTC bus-stand style (spoken in Marathi by the phone's voice):
///   at the first stand, a few seconds after the scene starts: "गाडी संख्या 1752, नागपूर ते अमरावती, कोंढाळी, तळेगाव मार्गे
///   जाणारी गाडी फलाट क्रमांक 1 वर लागली आहे";
///   while the bus waits at a city stand: other buses being announced on the stand loudspeakers;
///   on arriving at a stop: "कोंढाळी आले आहे ..." / "आपण अमरावती बसस्थानकावर पोहोचलो आहोत ...";
///   after pulling away from a stop: "पुढील थांबा ...".
/// </summary>
public class AnnouncementDirector : MonoBehaviour
{
    public BusController bus;
    public float startDelay = 2.5f;
    [Tooltip("Seconds between other buses being announced while you wait at a stand")]
    public Vector2 standGap = new Vector2(28f, 48f);

    class Stop { public string id; public int order; public bool village; public List<BusStop> zones = new List<BusStop>(); }
    readonly List<Stop> stops = new List<Stop>();
    int direction = +1;
    int servedIndex = -1;
    bool departureAnnounced, pendingNext;
    int busNumber;
    float standTimer = 20f;
    AudioClip[] adverts;
    int standCalls;
    readonly System.Random rnd = new System.Random();

    void Start()
    {
        if (bus == null) bus = FindAnyObjectByType<BusController>();
        foreach (var g in FindObjectsByType<BusStop>().GroupBy(z => z.stopId).OrderBy(g => g.First().order))
        {
            var s = new Stop { id = g.Key, order = g.First().order, village = g.First().villageStop };
            s.zones.AddRange(g);
            stops.Add(s);
        }
        busNumber = MarathiText.BusNumber(SessionConfig.RouteId, SessionConfig.BusId);
        adverts = Resources.LoadAll<AudioClip>("Audio/Ads");          // radio adverts the stand loudspeakers play between announcements
        foreach (var ad in adverts) ad.LoadAudioData();
        Debug.Log($"[Announcements] {adverts.Length} stand advert(s)");
        if (GetComponent<StopSoundscape>() == null) gameObject.AddComponent<StopSoundscape>();   // crowd and vendors at the stops
        BusStop.Served += OnServed;
        StartCoroutine(Startup());
    }

    void OnDestroy() { BusStop.Served -= OnServed; }

    IEnumerator Startup()
    {
        yield return new WaitForSeconds(startDelay);
        if (servedIndex < 0 && bus.SpeedKmh < 1f) AnnounceDeparture(BayNumber(NearestZone(stops.Count > 0 ? stops[0] : null)));
    }

    BusStop NearestZone(Stop s)
    {
        if (s == null) return null;
        BusStop best = null;
        float bestD = float.MaxValue;
        foreach (var z in s.zones)
        {
            float d = Vector3.Distance(z.transform.position, bus.transform.position);
            if (d < bestD) { bestD = d; best = z; }
        }
        return best;
    }

    static int BayNumber(BusStop z)
    {
        if (z == null) return 0;
        var digits = new string(z.bayLabel.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out int n) ? n : 0;
    }

    string[] ViaStops(int from, int dir)
    {
        var list = new List<string>();
        for (int i = from + dir; i >= 0 && i < stops.Count; i += dir)
            if (i != (dir > 0 ? stops.Count - 1 : 0)) list.Add(stops[i].id);
        return list.ToArray();
    }

    void AnnounceDeparture(int bay)
    {
        var player = AnnouncementPlayer.Instance;
        if (player == null || stops.Count < 2) return;
        int fromIdx = direction > 0 ? 0 : stops.Count - 1, toIdx = direction > 0 ? stops.Count - 1 : 0;
        var (m, e) = MarathiText.Departure(busNumber, stops[fromIdx].id, stops[toIdx].id, ViaStops(fromIdx, direction), SessionConfig.BusId, bay);
        player.SayText(m, e, "depart_" + stops[toIdx].id.ToLowerInvariant());
        departureAnnounced = true;
        standTimer = Random.Range(10f, 15f);                      // the loudspeakers carry on soon: an advert first
    }

    void OnServed(BusStop zone)
    {
        var player = AnnouncementPlayer.Instance;
        int idx = stops.FindIndex(s => s.id == zone.stopId);
        if (player == null || idx < 0) return;

        bool terminal = (idx == stops.Count - 1 && direction > 0) || (idx == 0 && direction < 0);
        if (terminal)
        {
            var (m, e) = MarathiText.Arrive(stops[idx].id, true);
            player.SayText(m, e, "arrive_" + stops[idx].id.ToLowerInvariant());
            direction = -direction;                 // the next run goes back
        }
        else if (idx == 0 && direction > 0)
        {
            if (!departureAnnounced) AnnounceDeparture(BayNumber(zone));
        }
        else
        {
            var (m, e) = MarathiText.Arrive(stops[idx].id, false);
            player.SayText(m, e, "arrive_" + stops[idx].id.ToLowerInvariant());
        }
        servedIndex = idx;
        pendingNext = true;
    }

    void Update()
    {
        StandAmbience();
        if (!pendingNext || bus.SpeedKmh < 8f) return;
        pendingNext = false;
        departureAnnounced = false;
        int next = servedIndex + direction;
        if (next >= 0 && next < stops.Count && AnnouncementPlayer.Instance != null)
        {
            var (m, e) = MarathiText.NextStop(stops[next].id);
            AnnouncementPlayer.Instance.SayText(m, e, "next_" + stops[next].id.ToLowerInvariant());
        }
    }

    /// <summary>While the bus is slow inside a city stand, the loudspeakers announce other buses now and then.</summary>
    void StandAmbience()
    {
        var player = AnnouncementPlayer.Instance;
        if (player == null || player.Busy || bus.SpeedKmh > 15f) return;
        standTimer -= Time.deltaTime;
        if (standTimer > 0f) return;
        standTimer = Random.Range(standGap.x, standGap.y);
        foreach (var s in stops)
        {
            if (s.village) continue;
            var z = NearestZone(s);
            float dist = z == null ? float.MaxValue : Vector3.Distance(z.transform.position, bus.transform.position);
            if (dist > 90f) continue;
            // MSRTC stands: other buses announced, and every other time an advert on the loudspeakers in between
            if (adverts != null && adverts.Length > 0 && (standCalls++ % 2) == 0)
            {
                var ad = adverts[rnd.Next(adverts.Length)];
                player.PlayAdvert(ad, "(advertisement on the stand loudspeakers)", Mathf.Lerp(1f, 0.45f, Mathf.InverseLerp(20f, 90f, dist)));
                return;
            }
            var (m, e) = MarathiText.OtherBus(s.id, rnd);
            player.SayText(m, e);
            return;
        }
    }
}

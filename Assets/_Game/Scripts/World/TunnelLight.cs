using UnityEngine;

/// <summary>
/// The light in a tunnel bore (TunnelSpec), as the eye meets it driving in: over the first 40 m past the portal the sun and
/// the sky's light fall away (DayNight.Shade) and the bore is lit by its own lamp lines (CorridorBuilder's lining); the
/// headlights come on (BusLights.ForceOn, as the sign before the portal asks); driving out, the daylight comes back over
/// the last 40 m. At the portal a toast names the tunnel and its real length.
/// Added by GameSession on routes that have tunnels.
/// </summary>
public class TunnelLight : MonoBehaviour
{
    WorldStreamer ws;
    RoadPath road;
    TunnelSpec current;
    StopHud hud;

    void Start()
    {
        ws = FindAnyObjectByType<WorldStreamer>();
        road = FindAnyObjectByType<RoadPath>();
        if (ws == null || ws.spec == null || ws.spec.tunnels == null || ws.spec.tunnels.Length == 0 || road == null) { enabled = false; return; }
    }

    void OnDisable() { DayNight.Shade = 0f; BusLights.ForceOn = false; }

    void Update()
    {
        var cam = Camera.main;
        if (cam == null) return;
        road.Project(cam.transform.position, out float s, out float lat);
        float want = 0f;
        TunnelSpec inside = null;
        foreach (var t in ws.spec.tunnels)
        {
            if (s < t.s0 - 5f || s > t.s1 + 5f) continue;
            if (Mathf.Abs(lat) > road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length)) + 3f) continue;
            // under the hill: how far in from the nearer portal (the eye adjusting over 40 m)
            float into = Mathf.Min(s - t.s0, t.s1 - s);
            want = Mathf.Max(want, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-4f, 40f, into)));
            if (into > -2f) inside = t;
        }
        DayNight.Shade = Mathf.MoveTowards(DayNight.Shade, want, Time.deltaTime * 1.6f);
        BusLights.ForceOn = inside != null;
        if (inside != current)
        {
            current = inside;
            if (inside != null)
            {
                if (hud == null) hud = FindAnyObjectByType<StopHud>();
                if (hud != null)
                {
                    float km = inside.realM / 1000f;
                    string len = inside.realM >= 1000 ? $"{km:0.0} KM" : $"{inside.realM} M";
                    hud.Toast($"TUNNEL {len} - HEADLIGHTS ON, NO OVERTAKING", Ic.Lights, UiKit.Selected);
                }
            }
        }
    }
}

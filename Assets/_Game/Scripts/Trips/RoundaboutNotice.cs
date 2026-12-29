using UnityEngine;

/// <summary>
/// "ROUNDABOUT AHEAD" for the driver, 350 m before each roundabout (WorldSpec.roundabouts) the bus is heading for, the
/// way the toll plazas warn: slow to about 30 km/h, keep to the left round the island. Added by GameSession on routes
/// that have roundabouts.
/// </summary>
public class RoundaboutNotice : MonoBehaviour
{
    RoadPath road; WorldStreamer ws; BusController bus; StopHud hud;
    bool[] warned;

    void Start()
    {
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        bus = FindAnyObjectByType<BusController>();
        hud = FindAnyObjectByType<StopHud>();
        if (road == null || ws == null || ws.spec == null || ws.spec.roundabouts == null || ws.spec.roundabouts.Length == 0 || bus == null) { enabled = false; return; }
        warned = new bool[ws.spec.roundabouts.Length];
    }

    void Update()
    {
        road.Project(bus.transform.position, out float bs, out _);
        int dir = Vector3.Dot(bus.transform.forward, road.DirectionAt(Mathf.Clamp(bs, 0f, road.Length))) >= 0f ? 1 : -1;
        for (int k = 0; k < warned.Length; k++)
        {
            var r = ws.spec.roundabouts[k];
            float ahead = (r.x - bs) * dir - WorldSpec.RoundHalf(r.y);
            if (!warned[k] && ahead > 0f && ahead < 350f)
            {
                warned[k] = true;
                if (hud != null) hud.Toast("ROUNDABOUT AHEAD - SLOW DOWN, KEEP LEFT", Ic.Route, UiKit.Selected);
            }
            else if (warned[k] && Mathf.Abs(r.x - bs) > 900f) warned[k] = false;       // ready again for the drive back
        }
    }
}

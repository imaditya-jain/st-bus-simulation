using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The breakdown van: when the bus is stuck (off the road, on its side, in a ditch, up on another vehicle) or broken down,
/// the driver calls the tow van (HUD button, pause menu or T). After a short wait the screen fades, the van is seen backing
/// up to the bus, the bus is put back on the road in a clear lane of its direction, upright and stopped, and the van drives
/// off. The spot is checked first: nothing solid where the bus will stand (it moves along the road or across a lane if
/// something is), and the traffic standing there or about to run into it is sent away while the screen is black - the
/// bus had been set down on top of a car in its lane, the car then waited for the bus "ahead" of it and every later call
/// put the bus back on the same car. If the engine is wrecked (condition below the driving minimum) the van's mechanic
/// makes a roadside repair so the bus can limp on. The fee is taken from the trip's pay at the end.
/// </summary>
public class TowService : MonoBehaviour
{
    public const int TowFee = 1500, RoadsideRepairFee = 1200;
    public static int Charges { get; private set; }
    public static int Calls { get; private set; }
    /// <summary>Until this time a traffic vehicle touching the bus is not the driver's crash (the van setting it down).</summary>
    public static float GraceUntil { get; private set; }

    BusController bus;
    BusInput input;
    BusDamage damage;
    RoadPath road;
    Rigidbody rb;
    RectTransform canvas;
    UiKit.Btn button;
    GameObject confirm;
    Image fade;
    float stuckTime;
    bool busy;
    float vehicleCheck, onVehicleTime;
    readonly Collider[] hits = new Collider[64];

    // where to try to set the bus down, metres from the nearest point (towards the next stop first, then back)
    static readonly float[] SpotSteps = { 0f, 14f, -14f, 28f, -28f, 42f, -42f, 60f, -60f, 80f, -80f, 110f, -110f, 150f, -150f };
    const float VanGap = 2.5f;                 // between the bus's nose and the van's tail
    const float ClearBehind = 30f;             // the bus's own lane kept free behind it (nothing runs into it at once)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Charges = 0; Calls = 0; GraceUntil = 0f; }

    void Start()
    {
        bus = FindAnyObjectByType<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        if (bus == null || road == null) { enabled = false; return; }
        input = bus.GetComponent<BusInput>();
        damage = bus.GetComponent<BusDamage>();
        rb = bus.GetComponent<Rigidbody>();
        if (input != null) input.TowPressed += Ask;
        Charges = 0; Calls = 0; GraceUntil = 0f;
        canvas = UiKit.NewCanvas("TowCanvas", 30, transform);
        button = UiKit.RoundIcon(canvas, "Tow", Ic.Build, new Vector2(1f, 1f), new Vector2(-540f, -66f), 92f, Ask);    // left of the map panel
        UiKit.UseIcon(button, "tow", 0.7f);
        button.image.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        var lbl = UiKit.Label(button.image.transform, "TOW", 18, TextAnchor.LowerCenter, Color.white, -1f, true);
        UiKit.Fit(lbl, 0f, -24f);
        fade = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0f), "TowFade");
        fade.raycastTarget = false;
    }

    void OnDestroy() { if (input != null) input.TowPressed -= Ask; }

    /// <summary>True when the bus needs help: tipped over, off the road and not moving, up on another vehicle, or too
    /// damaged to drive.</summary>
    public bool Needed
    {
        get
        {
            if (bus == null) return false;
            bool tipped = Vector3.Dot(bus.transform.up, Vector3.up) < 0.55f;
            road.Project(bus.transform.position, out float s, out float lat);
            // (a city street is a road too: the bus waiting at a junction there is not stuck)
            bool offRoad = Mathf.Abs(lat) > road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length)) + 3f && !NearStand(s) && !StreetNet.OnAnyStreet(bus.transform.position, 3f);
            bool broken = bus.condition < BusCatalog.MinConditionToDrive;
            return tipped || broken || FuelSystem.Empty || onVehicleTime > 1.5f || (offRoad && stuckTime > 4f);
        }
    }

    bool NearStand(float s) => s < 120f || s > road.Length - 120f;

    void Update()
    {
        if (bus == null || busy) return;
        stuckTime = bus.SpeedKmh < 1.5f && input != null && input.Throttle > 0.3f ? stuckTime + Time.deltaTime : bus.SpeedKmh < 1.5f ? stuckTime : 0f;
        // up on a car or truck (after a crash, or set down there): looked at twice a second, only when (nearly) standing
        vehicleCheck -= Time.deltaTime;
        if (vehicleCheck <= 0f)
        {
            bool on = bus.SpeedKmh < 4f && OnTopOfVehicle();
            onVehicleTime = on ? onVehicleTime + 0.5f - vehicleCheck : 0f;
            vehicleCheck = 0.5f;
        }
        bool need = Needed;
        // the button pulses when help is needed
        float p = need ? (Mathf.Repeat(Time.time * 2f, 1f) < 0.5f ? 1f : 0f) : 0f;
        button.image.color = need ? Color.Lerp(UiKit.HudGlass, UiKit.Red, p) : UiKit.HudGlass;
        button.image.rectTransform.localScale = Vector3.one * (need ? 1f + 0.1f * Mathf.Sin(Time.time * 10f) : 1f);
    }

    public void Ask()
    {
        if (busy || confirm != null || bus == null) return;
        bool repair = bus.condition < BusCatalog.MinConditionToDrive;
        int fee = TowFee + (repair ? RoadsideRepairFee : 0);
        var root = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0.6f), "TowConfirm");
        confirm = root.gameObject;
        var panel = UiKit.RoundedPanel(root.transform, UiKit.Panel, "Panel", 0.3f, 0.28f, 0.7f, 0.72f);
        var col = UiKit.VBox(panel.transform, "Col", 14f, 28f);
        var rt = (RectTransform)col; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        UiKit.Label(col, "CALL THE TOW VAN?", 48, TextAnchor.MiddleCenter, UiKit.Selected, 70f, true);
        UiKit.Label(col, repair ? $"The engine needs a roadside repair.\nTow and repair: ₹{fee:N0} (taken from this trip's pay)"
                                : $"The van puts the bus back on the road.\nFee: ₹{fee:N0} (taken from this trip's pay)", 30, TextAnchor.MiddleCenter, UiKit.Text, 110f);
        var row = UiKit.HBox(col, "Row", 20f, 96f);
        UiKit.MakeButton(row, "CALL", 40, UiKit.Selected, () => { Destroy(confirm); confirm = null; StartCoroutine(Tow(fee, repair)); }, 300f, 90f, Ic.Check);
        UiKit.MakeButton(row, "CANCEL", 40, UiKit.Button, () => { Destroy(confirm); confirm = null; }, 300f, 90f, Ic.Close);
    }

    /// <summary>A call in progress (the van on its way, the bus being set down, the van leaving).</summary>
    public bool Busy => busy;

    /// <summary>The van called without the question (the play-mode checks: PlayShots TOWTEST).</summary>
    public void CallNow()
    {
        if (busy || bus == null) return;
        bool repair = bus.condition < BusCatalog.MinConditionToDrive;
        StartCoroutine(Tow(TowFee + (repair ? RoadsideRepairFee : 0), repair));
    }

    /// <summary>The bus is up on a car, truck, auto or bike now (the play-mode checks).</summary>
    public bool OnVehicleNow => bus != null && OnTopOfVehicle();

    /// <summary>+1 if the next required stop not yet served lies ahead along the road (increasing s), -1 if behind.</summary>
    public int TowardsDestination(float s)
    {
        BusStop next = null;
        foreach (var z in FindObjectsByType<BusStop>())
            if (z.required && !BusStop.IsServed(z.stopId) && (next == null || z.order < next.order)) next = z;
        if (next == null) return Vector3.Dot(bus.transform.forward, road.DirectionAt(s)) >= 0f ? 1 : -1;
        road.Project(next.transform.position, out float ns, out _);
        return ns >= s ? 1 : -1;
    }

    // ------------------------------------------------------------------ the spot

    /// <summary>The bus's body box (local centre and half size), from its BoxCollider (the coach skin resizes it).</summary>
    void BusBox(out Vector3 center, out Vector3 half)
    {
        var box = bus.GetComponent<BoxCollider>();
        if (box != null) { center = box.center; half = box.size * 0.5f; }
        else { center = new Vector3(0f, 1.8f, 0f); half = new Vector3(1.25f, 1.2f, 5.25f); }
    }

    /// <summary>A pose on the road facing the trip's way (+1 increasing s), upright (the road's slope, not its banking).</summary>
    void PoseOnRoad(float s, float lat, int dir, out Vector3 pos, out Quaternion face)
    {
        road.PoseAt(s, lat, out pos, out var rot);
        var fwd = rot * Vector3.forward;
        if (dir < 0) fwd = -fwd;
        face = Quaternion.LookRotation(fwd, Vector3.up);
    }

    /// <summary>Something solid where the bus would stand: a wall, a barrier, a parked vehicle, a toll booth, a pillar.
    /// Not the ground, kerbs or the road's own surface (the box starts 0.45 m up), not the bus itself, and not traffic
    /// (which the van clears away).</summary>
    bool Blocked(Vector3 pos, Quaternion face)
    {
        BusBox(out var c, out var h);
        float bottom = Mathf.Max(0.45f, c.y - h.y), top = Mathf.Max(bottom + 0.5f, c.y + h.y);
        var lc = new Vector3(c.x, (bottom + top) * 0.5f, c.z);
        var lh = new Vector3(h.x + 0.25f, (top - bottom) * 0.5f, h.z + 0.6f);
        int n = Physics.OverlapBoxNonAlloc(pos + face * lc, lh, hits, face, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var col = hits[i];
            if (col == null || col is TerrainCollider || col.transform.IsChildOf(bus.transform)) continue;
            if (col.GetComponentInParent<TrafficVehicle>() != null) continue;
            return true;
        }
        return false;
    }

    /// <summary>The first clear lane of the trip's direction at the nearest point, then a little further on or back. If
    /// none is clear (it never should be), the outer lane at the nearest point, as before.</summary>
    void ChooseSpot(float s0, int dir, out float s, out float lat, out Vector3 pos, out Quaternion face)
    {
        foreach (float step in SpotSteps)
        {
            float si = Mathf.Clamp(s0 + step * dir, 60f, road.Length - 60f);
            int lanes = road.LanesAt(si);
            for (int k = 0; k < lanes; k++)
            {
                float li = road.LaneLateral(si, dir, k);
                PoseOnRoad(si, li, dir, out var p, out var f);
                if (Blocked(p, f)) continue;
                s = si; lat = li; pos = p; face = f;
                if (step != 0f || k != 0) Debug.Log($"TOW: set down {step:+0;-0;0} m along, lane {k} (the nearest spot was blocked)");
                return;
            }
        }
        Debug.LogWarning("TOW: no clear spot within 150 m, the outer lane at the nearest point");
        s = s0; lat = road.LaneLateral(s0, dir, 0);
        PoseOnRoad(s, lat, dir, out pos, out face);
    }

    /// <summary>A car, truck, auto or bike under the bus's floor (inside its outline): the bus is up on top of it.</summary>
    bool OnTopOfVehicle()
    {
        BusBox(out var c, out var h);
        var t = bus.transform;
        var lc = new Vector3(c.x, c.y - h.y - 0.3f, c.z);
        var lh = new Vector3(h.x * 0.85f, 0.35f, h.z * 0.9f);
        int n = Physics.OverlapBoxNonAlloc(t.TransformPoint(lc), lh, hits, t.rotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var col = hits[i];
            if (col == null || col.transform.IsChildOf(t)) continue;
            if (col.GetComponentInParent<TrafficVehicle>() != null) return true;
        }
        return false;
    }

    /// <summary>The screen is black: road and street traffic in the bus's and the van's place, or in the bus's lane just
    /// behind it, goes back to the pool (no one sees it go).</summary>
    void ClearTraffic(Vector3 pos, Quaternion face, float behind, float ahead)
    {
        BusBox(out _, out var h);
        float halfWidth = h.x + 1f;
        int n = 0;
        var tm = FindAnyObjectByType<TrafficManager>();
        if (tm != null) n += tm.ClearAround(pos, face, halfWidth, behind, ahead);
        var st = StreetTraffic.Instance;
        if (st != null) n += st.ClearAround(pos, face, halfWidth, behind, ahead);
        if (n > 0) Debug.Log($"TOW: {n} vehicle(s) cleared from the spot");
    }

    /// <summary>The van, on the road just ahead of the bus with its beacons on, and its crew. Null if it could not be made
    /// (the bus is set down all the same).</summary>
    GameObject MakeVan(float s, float lat, int dir, out Light beacon, out float ahead)
    {
        beacon = null; ahead = 0f;
        GameObject van = null;
        try
        {
            van = TrafficFactory.Model("tow", new Color(0.95f, 0.95f, 0.92f), new Color(0.95f, 0.72f, 0.05f), new Color(0.3f, 0.3f, 0.3f));
            BusBox(out var c, out var h);
            var box = van.GetComponent<BoxCollider>();
            float vcz = box != null ? box.center.z : 0f, vhz = box != null ? box.size.z * 0.5f : 3f;
            ahead = c.z + h.z + VanGap + vhz - vcz;                   // the van's origin, metres in front of the bus's
            PoseOnRoad(Mathf.Clamp(s + dir * ahead, 0f, road.Length), lat, dir, out var vp, out var vf);
            van.transform.SetPositionAndRotation(vp, vf);
            var vrb = van.AddComponent<Rigidbody>();                   // moved by script when it leaves
            vrb.isKinematic = true;
            ahead += vcz + vhz;                                        // its nose
            var mr = van.GetComponent<MeshRenderer>();
            mr.material.SetColor("_EmissionColor", Color.white * 1.5f);
            var pf = FindAnyObjectByType<PassengerFactory>();
            Occupants.Fill(van, "TowTruck", pf != null ? pf.placeholderMaterial : null);          // the driver and the mechanic
            beacon = new GameObject("Beacon").AddComponent<Light>();
            beacon.transform.SetParent(van.transform, false);
            beacon.transform.localPosition = new Vector3(0f, 3.1f, 2.1f);
            beacon.type = LightType.Point; beacon.color = new Color(1f, 0.6f, 0.05f); beacon.range = 18f; beacon.intensity = 6f;
            return van;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("TOW: the van could not be made: " + e.Message);
            if (van != null) Destroy(van);
            beacon = null; ahead = 14f;
            return null;
        }
    }

    // ------------------------------------------------------------------ the call

    IEnumerator Tow(int fee, bool repair)
    {
        busy = true;
        bool held = false;
        GameObject van = null;
        try
        {
            var hud = FindAnyObjectByType<StopHud>();
            if (hud != null) hud.Toast("TOW VAN ON ITS WAY", Ic.Build, UiKit.Selected);
            yield return new WaitForSeconds(2.5f);
            // fade out
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.6f) { fade.color = new Color(0f, 0f, 0f, t); yield return null; }
            fade.color = Color.black;

            // where to put the bus: a clear lane of the direction of the trip's next stop, on the road surface
            Physics.SyncTransforms();
            road.Project(bus.transform.position, out float s0, out _);
            s0 = Mathf.Clamp(s0, 60f, road.Length - 60f);
            int dir = TowardsDestination(s0);                 // facing the next stop of the trip, whatever way the bus ended up
            ChooseSpot(s0, dir, out float s, out float lat, out var pos, out var face);

            GraceUntil = float.MaxValue;
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }   // (a kinematic body's are not set)
            rb.isKinematic = true;
            held = true;
            var lifted = pos + Vector3.up * 0.6f;
            bus.transform.SetPositionAndRotation(lifted, face);
            rb.position = lifted; rb.rotation = face;
            Physics.SyncTransforms();

            van = MakeVan(s, lat, dir, out var beacon, out float vanNose);
            BusBox(out var bc, out var bh);
            ClearTraffic(pos, face, -(bc.z - bh.z) + ClearBehind, vanNose + 4f);

            if (repair && damage != null) { bus.condition = Mathf.Max(bus.condition, BusCatalog.MinConditionToDrive + 10f); }
            if (FuelSystem.Fraction < 0.2f) FuelSystem.Deliver(40f);              // the van carries a can of diesel
            Charges += fee; Calls++;
            yield return new WaitForSeconds(0.4f);
            rb.isKinematic = false;
            held = false;
            GraceUntil = Time.time + 2.5f;
            stuckTime = 0f; onVehicleTime = 0f;
            for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / 0.8f) { fade.color = new Color(0f, 0f, 0f, t); yield return null; }
            fade.color = new Color(0f, 0f, 0f, 0f);
            if (hud != null) hud.Toast(repair ? $"BACK ON THE ROAD, ROADSIDE REPAIR  -₹{fee:N0}" : $"BACK ON THE ROAD  -₹{fee:N0}", Ic.Check, UiKit.Go);

            // the van waits a moment with its beacons flashing, then drives away
            if (van != null)
            {
                float wait = 3.5f;
                while (wait > 0f && van != null) { wait -= Time.deltaTime; if (beacon != null) beacon.intensity = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f ? 8f : 0f; yield return null; }
                for (float t = 0f; t < 8f && van != null; t += Time.deltaTime)
                {
                    float v = Mathf.Min(14f, t * 2.5f);
                    van.transform.position += van.transform.forward * v * Time.deltaTime;
                    road.Project(van.transform.position, out float vs, out _);
                    road.PoseAt(Mathf.Clamp(vs, 0f, road.Length), lat, out var vp, out _);
                    van.transform.position = new Vector3(van.transform.position.x, vp.y, van.transform.position.z);
                    if (beacon != null) beacon.intensity = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f ? 8f : 0f;
                    yield return null;
                }
            }
        }
        finally
        {
            // whatever happened on the way (an error part-way had left the bus frozen, the screen black and the van
            // never callable again until the game was restarted), the bus is free and the button works
            if (held && rb != null) rb.isKinematic = false;
            if (GraceUntil == float.MaxValue) GraceUntil = Time.time + 2.5f;
            if (fade != null) fade.color = new Color(0f, 0f, 0f, 0f);
            if (van != null) Destroy(van);
            stuckTime = 0f; onVehicleTime = 0f;
            busy = false;
        }
    }
}

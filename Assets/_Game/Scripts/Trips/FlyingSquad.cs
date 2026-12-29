using System.Collections;
using UnityEngine;

/// <summary>
/// MSRTC's flying squad: on some trips (two in five), two ticket inspectors wait at one of the village stops, board with
/// the passengers and check every ticket while the bus stands with its door open (about 15 seconds). With no conductor the
/// driver issues the tickets himself and a few riders slip through; a hired conductor misses fewer (his skill). Each
/// ticketless rider is a ₹200 remark against the crew; a clean bus gets an "all in order". Driving off before they have
/// finished is a ₹500 fine.
/// Added by GameSession.
/// </summary>
public class FlyingSquad : MonoBehaviour
{
    string stopId;
    bool checking, done;
    BusController bus; TripManager trip; StopHud hud;
    float leftAt = -1f;

    void Start()
    {
        bus = FindAnyObjectByType<BusController>();
        trip = FindAnyObjectByType<TripManager>();
        if (bus == null || trip == null || SessionConfig.Mode == SessionConfig.PlayMode.FreeDrive || Random.value > 0.4f) { enabled = false; return; }
        // one of the village stops between the stands
        var villages = new System.Collections.Generic.List<BusStop>();
        foreach (var z in FindObjectsByType<BusStop>()) if (z.villageStop && z.order > 1) villages.Add(z);
        if (villages.Count == 0) { enabled = false; return; }
        stopId = villages[Random.Range(0, villages.Count)].stopId;
        BusStop.Served += OnServed;
    }

    void OnDestroy() { BusStop.Served -= OnServed; }

    void OnServed(BusStop z)
    {
        if (done || checking || z.stopId != stopId) return;
        StartCoroutine(Check(z));
    }

    IEnumerator Check(BusStop z)
    {
        checking = true;
        if (hud == null) hud = FindAnyObjectByType<StopHud>();
        if (hud != null) hud.Toast("MSRTC FLYING SQUAD AT THIS STOP: TICKET CHECK - WAIT WITH THE DOOR OPEN", Ic.People, UiKit.Selected);
        // the two inspectors walk up to the door and get in
        var pf = FindAnyObjectByType<PassengerFactory>();
        var tmpl = pf != null ? pf.placeholderMaterial : null;
        var door = bus.transform.TransformPoint(new Vector3(-1.9f, 0f, 3.8f));
        var inspectors = new GameObject[2];
        for (int i = 0; i < 2; i++)
        {
            var h = HumanBuilder.Create(HumanBuilder.Kind.Staff, tmpl);
            h.name = "FlyingSquad";
            h.transform.position = door + bus.transform.forward * (1.5f + i * 1.2f) - bus.transform.right * 1.5f;
            h.transform.rotation = Quaternion.LookRotation(door - h.transform.position);
            var anim = h.GetComponent<HumanAnimator>(); if (anim != null) anim.gesture = 3;     // papers in hand
            inspectors[i] = h;
        }
        float t = 0f;
        while (t < 2.5f) { t += Time.deltaTime; foreach (var h in inspectors) if (h != null) h.transform.position = Vector3.MoveTowards(h.transform.position, door, 1.3f * Time.deltaTime); yield return null; }
        foreach (var h in inspectors) if (h != null) h.SetActive(false);                  // aboard, going down the aisle

        // the check: 15 seconds standing at the stop
        int riders = trip.OnBoard;
        float t0 = Time.time;
        while (Time.time - t0 < 15f)
        {
            if (bus.SpeedKmh > 5f)
            {
                TrafficRules.Penalty("DROVE OFF DURING THE TICKET CHECK", 500);
                foreach (var h in inspectors) if (h != null) Destroy(h);
                done = true; checking = false;
                yield break;
            }
            yield return null;
        }
        // who slipped through: more with the driver selling the tickets himself
        var conductor = FleetSystem.Person(SessionConfig.ConductorId);
        float missChance = conductor != null ? Mathf.Lerp(0.03f, 0.005f, conductor.skill / 5f) : 0.06f;
        int ticketless = 0;
        for (int i = 0; i < riders; i++) if (Random.value < missChance) ticketless++;
        if (ticketless > 0) TrafficRules.Penalty($"FLYING SQUAD: {ticketless} WITHOUT TICKETS", 200 * ticketless);
        else if (hud != null) hud.Toast("FLYING SQUAD: ALL TICKETS IN ORDER - WELL DONE", Ic.Check, UiKit.Go);
        // they get off and walk away
        for (int i = 0; i < 2; i++) if (inspectors[i] != null) { inspectors[i].SetActive(true); inspectors[i].transform.position = door - bus.transform.right * 0.6f; }
        t = 0f;
        while (t < 3f)
        {
            t += Time.deltaTime;
            for (int i = 0; i < 2; i++) if (inspectors[i] != null) inspectors[i].transform.position += (-bus.transform.right * 0.9f + bus.transform.forward * (i == 0 ? 0.6f : -0.6f)) * Time.deltaTime;
            yield return null;
        }
        foreach (var h in inspectors) if (h != null) Destroy(h);
        done = true; checking = false;
    }
}

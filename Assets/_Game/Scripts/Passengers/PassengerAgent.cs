using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One passenger. Walks a queue of legs (no NavMesh needed on flat stands): to the door, up the step,
/// down the aisle, into a seat; and the reverse when getting off. Works with a Mixamo model (Animator with
/// parameters Speed, Climb, Sit) or with the generated placeholder figure.
/// </summary>
public class PassengerAgent : MonoBehaviour
{
    public enum Mode { Waiting, Boarding, Riding, Alighting, Leaving }

    public string originId, destId;
    public int originIndex, destIndex;
    public bool child;
    public int fare;
    public Mode mode = Mode.Waiting;
    public Vector3 waitPos;

    public Action<PassengerAgent> onBoarded;     // ticket is issued here
    public Action<PassengerAgent> onLeft;        // walked off and removed

    class Leg
    {
        public Func<Vector3> target;
        public bool inBus;
        public bool climb;
        public float speed = 1.4f;
        public Func<bool> gate;      // wait here until this is true
        public Action start, done;
        public bool started;
    }

    readonly Queue<Leg> legs = new Queue<Leg>();
    Leg cur;
    Animator anim;
    HumanAnimator human;             // HumanBuilder person
    Transform visual;                // old placeholder figure root, for bobbing and sitting
    Transform bus;
    BusSeats seats;
    int seatIndex = -1;
    bool sitting;
    float bob;

    public bool CanAbort => mode == Mode.Boarding && transform.parent == null && (cur == null || !cur.climb);

    void Awake()
    {
        anim = GetComponentInChildren<Animator>();
        human = GetComponent<HumanAnimator>();
        var v = transform.Find("Visual");
        visual = v != null ? v : null;
    }

    // ------------------------------------------------------------------ commands

    public void BeginBoarding(BusSeats busSeats, int seat, Func<bool> doorReady)
    {
        seats = busSeats; bus = busSeats.transform; seatIndex = seat;
        mode = Mode.Boarding;
        ClearLegs();
        Add(new Leg { target = () => seats.ApproachWorld, speed = 1.5f });
        Add(new Leg
        {
            target = () => seats.EntryWorld, climb = true, speed = 1.0f, gate = doorReady,
            done = () => { transform.SetParent(bus, true); mode = Mode.Riding; onBoarded?.Invoke(this); }
        });
        Add(new Leg { target = () => seats.GangwayLocal, inBus = true, speed = 1.0f });     // round the driver's cabin
        Add(new Leg { target = () => seats.AisleLocal(seatIndex), inBus = true, speed = 1.2f });
        Add(new Leg { target = () => seats.SeatLocal(seatIndex), inBus = true, speed = 0.8f, done = Sit });
    }

    public void BeginAlighting(Transform exitPoint, Func<bool> doorReady)
    {
        mode = Mode.Alighting;
        ClearLegs();
        Vector3 aisle = seats.AisleLocal(seatIndex);   // captured: StandUp frees the seat index
        Add(new Leg { target = () => aisle, inBus = true, speed = 0.8f, start = StandUp });
        Add(new Leg { target = () => seats.GangwayLocal, inBus = true, speed = 1.0f });     // round the driver's cabin
        Add(new Leg { target = () => seats.doorEntryLocal, inBus = true, speed = 1.2f });
        Add(new Leg
        {
            target = () => seats.ApproachWorld, climb = true, speed = 1.0f, gate = doorReady,
            start = () => { transform.SetParent(null, true); },
        });
        Add(new Leg
        {
            target = () => exitPoint.position, speed = 1.5f,
            start = () => { mode = Mode.Leaving; },
            done = () => { onLeft?.Invoke(this); Destroy(gameObject); }
        });
    }

    // ------------------------------------------------------------------ a hotel halt (HotelHalt): off for a meal, back to the same seat

    public bool OnBreak { get; private set; }

    /// <summary>Gets down for the halt (the seat stays theirs), walks to the hotel's door and goes in.</summary>
    public bool GoForBreak(Func<Vector3> place, Func<bool> doorReady, Action arrived)
    {
        if (seats == null || seatIndex < 0 || mode != Mode.Riding) return false;
        OnBreak = true;
        mode = Mode.Alighting;
        ClearLegs();
        Vector3 aisle = seats.AisleLocal(seatIndex);
        Add(new Leg { target = () => aisle, inBus = true, speed = 0.8f, start = () => { sitting = false; } });
        Add(new Leg { target = () => seats.GangwayLocal, inBus = true, speed = 1.0f });     // round the driver's cabin
        Add(new Leg { target = () => seats.doorEntryLocal, inBus = true, speed = 1.2f });
        Add(new Leg { target = () => seats.ApproachWorld, climb = true, speed = 1.0f, gate = doorReady, start = () => { transform.SetParent(null, true); } });
        Add(new Leg
        {
            target = place, speed = 1.4f, start = () => { mode = Mode.Leaving; },
            done = () => { gameObject.SetActive(false); arrived?.Invoke(); }       // inside the hotel
        });
        return true;
    }

    /// <summary>Out of the hotel's door and back on board to the same seat.</summary>
    public void BackFromBreak(Vector3 door, Func<bool> doorReady, Action boarded)
    {
        transform.position = door;
        gameObject.SetActive(true);
        mode = Mode.Boarding;
        ClearLegs();
        Add(new Leg { target = () => seats.ApproachWorld, speed = 1.5f });
        Add(new Leg
        {
            target = () => seats.EntryWorld, climb = true, speed = 1.0f, gate = doorReady,
            done = () => { transform.SetParent(bus, true); mode = Mode.Riding; }
        });
        Add(new Leg { target = () => seats.GangwayLocal, inBus = true, speed = 1.0f });     // round the driver's cabin
        Add(new Leg { target = () => seats.AisleLocal(seatIndex), inBus = true, speed = 1.2f });
        Add(new Leg { target = () => seats.SeatLocal(seatIndex), inBus = true, speed = 0.8f, done = () => { Sit(); OnBreak = false; boarded?.Invoke(); } });
    }

    /// <summary>The bus is leaving the halt: whoever is still off runs back and is in the seat at once.</summary>
    public void RecallFromBreak()
    {
        if (!OnBreak) return;
        ClearLegs();
        gameObject.SetActive(true);
        transform.SetParent(bus, true);
        transform.localPosition = seats.SeatLocal(seatIndex);
        mode = Mode.Riding; Sit(); OnBreak = false;
    }

    /// <summary>Development checks only: already sitting in this seat (no walk in).</summary>
    public void SeatNow(BusSeats busSeats, int seat)
    {
        seats = busSeats; bus = busSeats.transform; seatIndex = seat;
        ClearLegs();
        transform.SetParent(bus, false);
        transform.localPosition = seats.SeatLocal(seat); transform.localRotation = Quaternion.identity;
        mode = Mode.Riding; Sit();
    }

    /// <summary>The bus drove off while this passenger was still walking to it.</summary>
    public void ReturnToWait()
    {
        if (seats != null && seatIndex >= 0) seats.Release(seatIndex);
        seatIndex = -1;
        mode = Mode.Waiting;
        ClearLegs();
        Add(new Leg { target = () => waitPos, speed = 1.2f });
    }

    void Sit() { sitting = true; transform.localRotation = Quaternion.identity; }
    void StandUp() { sitting = false; if (seats != null) seats.Release(seatIndex); seatIndex = -1; }

    void Add(Leg l) => legs.Enqueue(l);
    void ClearLegs() { legs.Clear(); cur = null; }

    // ------------------------------------------------------------------ movement

    void Update()
    {
        float moveSpeed = 0f;
        bool climbing = false;

        if (cur == null && legs.Count > 0) cur = legs.Dequeue();

        if (cur != null)
        {
            if (cur.gate != null && !cur.gate())
            {
                // waiting at the door
            }
            else
            {
                if (!cur.started) { cur.started = true; cur.start?.Invoke(); }
                Vector3 to = cur.target();
                Vector3 now = cur.inBus ? transform.localPosition : transform.position;
                Vector3 delta = to - now;
                if (!cur.climb) delta.y = 0f;
                float step = cur.speed * Time.deltaTime;

                if (delta.magnitude <= step)
                {
                    if (cur.inBus) transform.localPosition = new Vector3(to.x, to.y, to.z);
                    else if (cur.climb) transform.position = to;
                    else transform.position = new Vector3(to.x, transform.position.y, to.z);
                    var done = cur;
                    cur = null;
                    done.done?.Invoke();
                }
                else
                {
                    Vector3 move = delta.normalized * step;
                    if (cur.inBus) transform.localPosition += move; else transform.position += move;
                    Vector3 worldDir = cur.inBus && transform.parent != null ? transform.parent.TransformDirection(delta) : delta;
                    worldDir.y = 0f;
                    if (worldDir.sqrMagnitude > 0.0001f)
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(worldDir), 8f * Time.deltaTime);
                    moveSpeed = cur.speed;
                    climbing = cur.climb;
                }
            }
        }

        // Outside the bus the feet follow the ground (platform, pad, terrain)
        if (transform.parent == null && !climbing && !(cur != null && cur.climb && cur.gate != null))
            StickToGround();

        Animate(moveSpeed, climbing);
        HideAtLens();
    }

    Renderer[] bodyRenderers;
    bool hiddenAtLens;

    /// <summary>
    /// Nobody is ever drawn through the camera: a passenger whose body comes within 0.75 m of the lens (the driver's or
    /// a cabin camera, inside the bus) is hidden until they have walked on, as games do with a near-camera fade, instead
    /// of filling the screen with the inside of a shirt.
    /// </summary>
    void HideAtLens()
    {
        var cam = Camera.main;
        if (cam == null) return;
        var c = cam.transform.position; var p = transform.position;
        float dy = c.y - p.y;                                  // the camera against the body's height (feet to 1.8 m)
        bool near = dy > -0.3f && dy < 2.1f && new Vector2(c.x - p.x, c.z - p.z).sqrMagnitude < 0.75f * 0.75f;
        if (near == hiddenAtLens) return;
        hiddenAtLens = near;
        if (bodyRenderers == null) bodyRenderers = GetComponentsInChildren<Renderer>(true);
        foreach (var r in bodyRenderers) if (r != null) r.enabled = !near;
    }

    void StickToGround()
    {
        var p = transform.position;
        if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore))
            transform.position = new Vector3(p.x, hit.point.y, p.z);
    }

    void Animate(float speed, bool climbing)
    {
        if (human != null) { human.Set(speed, sitting, climbing); return; }
        if (anim != null && anim.runtimeAnimatorController != null)
        {
            anim.SetFloat("Speed", speed);
            anim.SetBool("Climb", climbing);
            anim.SetBool("Sit", sitting);
            return;
        }
        if (visual == null) return;
        bob += speed * Time.deltaTime * 6f;
        float y = speed > 0.01f ? Mathf.Abs(Mathf.Sin(bob)) * 0.04f : 0f;
        visual.localPosition = new Vector3(0f, sitting ? -0.08f + y : y, 0f);      // seated: head about 1.2 m above the floor, seen through the windows
        visual.localScale = new Vector3(1f, sitting ? 0.72f : 1f, 1f);
    }
}

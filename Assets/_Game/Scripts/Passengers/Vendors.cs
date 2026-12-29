using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The sellers of a bus journey: a vendor stands at every stall at the village stops, and hawkers with baskets on their
/// heads walk the platforms of the city stands. When your bus stops with the door open, the nearest one comes to the door
/// calling out what they sell (tea, vada pav, fruit, peanuts and chikki, water) and goes back when you leave.
/// People are made only while the bus is near, so they cost nothing on the open road.
/// </summary>
public class Vendors : MonoBehaviour
{
    public float activeRange = 230f;

    class Seller
    {
        public Vector3 home; public Quaternion homeRot; public int kind; public string stopId;
        public GameObject go; public HumanAnimator anim; public bool atDoor; public float called;
    }

    readonly List<Seller> sellers = new List<Seller>();
    Transform bus;
    BusController ctrl;
    BusDoors doors;
    Material template;
    StopHud hud;
    float timer;

    void Start()
    {
        ctrl = FindAnyObjectByType<BusController>();
        if (ctrl == null) { enabled = false; return; }
        bus = ctrl.transform;
        doors = ctrl.GetComponent<BusDoors>();
        var factory = FindAnyObjectByType<PassengerFactory>();
        template = factory != null ? factory.placeholderMaterial : null;
        foreach (var st in FindObjectsByType<VendorStall>())
        {
            var t = st.transform;
            sellers.Add(new Seller { home = t.position + t.forward * -0.9f, homeRot = Quaternion.LookRotation(t.forward), kind = st.kind, stopId = st.stopId });
        }
        // hawkers on the city stands' platforms
        int n = 0;
        foreach (var z in FindObjectsByType<BusStop>())
        {
            if (z.villageStop || z.waitPoints == null || z.waitPoints.Length == 0 || n > 10) continue;
            if ((n++ % 2) != 0) continue;
            var w = z.waitPoints[z.waitPoints.Length - 1];
            sellers.Add(new Seller { home = w.position + w.right * 1.5f, homeRot = w.rotation, kind = 2 + (n % 2), stopId = z.stopId });
        }
    }

    void Update()
    {
        if (bus == null) return;
        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            timer = 0.5f;
            foreach (var s in sellers)
            {
                bool near = (s.home - bus.position).sqrMagnitude < activeRange * activeRange;
                if (near && s.go == null) Spawn(s);
                else if (!near && s.go != null) { Destroy(s.go); s.go = null; s.atDoor = false; }
            }
        }
        // the bus stopped with the door open near a seller: they come to the door
        bool open = doors != null && doors.IsOpen && ctrl.SpeedKmh < 1f;
        var door = bus.TransformPoint(new Vector3(-2.3f, 0f, 3.6f));
        Seller chosen = null; float best = 40f;
        if (open)
            foreach (var s in sellers)
            {
                if (s.go == null) continue;
                float d = Vector3.Distance(s.home, door);
                if (d < best) { best = d; chosen = s; }
            }
        foreach (var s in sellers)
        {
            if (s.go == null) continue;
            var target = s == chosen ? door : s.home;
            var p = s.go.transform.position;
            var to = target - p; to.y = 0f;
            float dist = to.magnitude;
            float speed = dist > 0.4f ? 1.3f : 0f;
            if (speed > 0f)
            {
                s.go.transform.position = p + to.normalized * Mathf.Min(dist, speed * Time.deltaTime);
                s.go.transform.rotation = Quaternion.Slerp(s.go.transform.rotation, Quaternion.LookRotation(to), 8f * Time.deltaTime);
            }
            else if (s != chosen) s.go.transform.rotation = Quaternion.Slerp(s.go.transform.rotation, s.homeRot, 4f * Time.deltaTime);
            else
            {
                var face = bus.position - p; face.y = 0f;
                s.go.transform.rotation = Quaternion.Slerp(s.go.transform.rotation, Quaternion.LookRotation(face), 4f * Time.deltaTime);
            }
            // keep the feet on the ground
            if (Physics.Raycast(s.go.transform.position + Vector3.up * 2f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody == null)
                s.go.transform.position = new Vector3(s.go.transform.position.x, hit.point.y, s.go.transform.position.z);
            if (s.anim != null) s.anim.Set(speed, false, false);
            if (s == chosen && dist < 3f && Time.time - s.called > 9f)
            {
                s.called = Time.time;
                if (hud == null) hud = FindAnyObjectByType<StopHud>();
                if (hud != null && GameSettings.Subtitles) hud.Toast(VendorStall.Calls[Mathf.Clamp(s.kind, 0, VendorStall.Calls.Length - 1)], Ic.Voice, UiKit.Selected);
            }
        }
    }

    void Spawn(Seller s)
    {
        var kind = Random.value < 0.75f ? HumanBuilder.Kind.Man : HumanBuilder.Kind.Woman;
        s.go = HumanBuilder.Create(kind, template);
        s.go.name = "Vendor";
        s.go.transform.SetPositionAndRotation(s.home, s.homeRot);
        s.anim = s.go.GetComponent<HumanAnimator>();
        // hawkers carry their basket on the head
        if (s.kind >= 2)
        {
            var basket = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(basket.GetComponent<Collider>());
            basket.transform.SetParent(s.go.transform, false);
            basket.transform.localPosition = new Vector3(0f, 1.82f, 0f);
            basket.transform.localScale = new Vector3(0.55f, 0.07f, 0.55f);
            var heap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(heap.GetComponent<Collider>());
            heap.transform.SetParent(basket.transform, false);
            heap.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            heap.transform.localScale = new Vector3(0.9f, 2.2f, 0.9f);
            var mr = heap.GetComponent<MeshRenderer>();
            mr.material.color = s.kind == 2 ? new Color(0.95f, 0.75f, 0.15f) : new Color(0.7f, 0.5f, 0.3f);
            basket.GetComponent<MeshRenderer>().material.color = new Color(0.55f, 0.38f, 0.2f);
        }
    }
}

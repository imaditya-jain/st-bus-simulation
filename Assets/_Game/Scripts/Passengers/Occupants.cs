using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The people in vehicles, so nothing on the road drives itself: drivers, auto-rickshaw drivers in khaki, riders (most in
/// helmets) and pillion riders (women in sarees side-saddle), passengers, a truck's cleaner, a farmer on a tractor trolley.
/// Each vehicle model has a seat layout (Layouts below: the built-in VehicleKit shapes, the imported traffic models, the
/// stand buses). A vehicle's people are HumanBuilder people baked in their seated pose and merged into ONE static mesh,
/// so a full bus costs a single draw call; a few random fillings are made once per layout and shared between vehicles.
/// Whatever the body hides for good (legs below a bus's window line) is cut away when the mesh is made, and a LODGroup
/// hides the people beyond the layout's distance.
/// </summary>
public static class Occupants
{
    public enum Who { Driver, CarDriver, BusDriver, AutoDriver, Rider, SportRider, Pillion, Passenger, Cleaner, Farmer }

    public struct Seat
    {
        public Vector3 hip;                 // H-point: where the hip joint goes (vehicle space: +z forward, y up, ground 0)
        public float yaw;                   // which way the person faces (0 = forward)
        public HumanBuilder.Pose pose;
        public Who who;
        public float chance;                // how often the seat is taken (1 = always)

        public Seat(Who who, HumanBuilder.Pose pose, float x, float y, float z, float chance = 1f, float yaw = 0f)
        {
            this.who = who; this.pose = pose; hip = new Vector3(x, y, z); this.chance = chance; this.yaw = yaw;
        }
    }

    public class Layout
    {
        public string id;
        public readonly List<Seat> seats = new List<Seat>();
        public float clipBelow = float.NegativeInfinity;   // cut away what lies below this height (hidden by the body)
        public float cullDistance = 110f;
        public int fillings = 6;
        public float fill = 1f;                            // scales every passenger seat's chance (a busy or a quiet bus)
    }

    static readonly Dictionary<string, Layout> layouts = new Dictionary<string, Layout>();
    static readonly Dictionary<string, Mesh[]> made = new Dictionary<string, Mesh[]>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { layouts.Clear(); made.Clear(); }

    // ------------------------------------------------------------------ public API

    /// <summary>The layout for a built-in VehicleKit mesh (by its name) or an imported model / stand bus (by its id); null if none.</summary>
    public static Layout Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (layouts.Count == 0) Define();
        if (!layouts.TryGetValue(id, out var l) && Aliases.TryGetValue(id, out var alias)) layouts.TryGetValue(alias, out l);
        return l;
    }

    // imported models seated like a built-in shape: the downloaded coaches (private and luxury buses in traffic) as the coach
    static readonly Dictionary<string, string> Aliases = new Dictionary<string, string> { { "ecoline", "Coach" }, { "jetbus", "Coach" }, { "auto_green", "rickshaw" }, { "tata1615", "truck36" }, { "maruti800", "Car_Hatch" } };

    /// <summary>
    /// Seats people in a vehicle: adds (or reuses) its "Occupants" child and gives it one of the layout's fillings.
    /// template: any lit material (the people's palette material is made from it once). Returns null if the id has no layout.
    /// </summary>
    public static OccupantSet Fill(GameObject vehicle, string layoutId, Material template = null, int pick = -1)
    {
        var layout = Get(layoutId);
        if (layout == null) return null;
        var set = vehicle.GetComponentInChildren<OccupantSet>(true);
        if (set == null)
        {
            var go = new GameObject("Occupants");
            go.transform.SetParent(vehicle.transform, false);
            set = go.AddComponent<OccupantSet>();
            set.Init(HumanBuilder.Material(template));
        }
        set.Show(layout, pick);
        return set;
    }

    /// <summary>One of the layout's ready-made fillings (made on first use).</summary>
    public static Mesh Filling(Layout layout, int pick)
    {
        if (!made.TryGetValue(layout.id, out var list))
        {
            list = new Mesh[Mathf.Max(1, layout.fillings)];
            for (int i = 0; i < list.Length; i++) list[i] = Build(layout, new System.Random(Hash(layout.id) * 31 + i * 7919));
            made[layout.id] = list;
        }
        return list[(pick < 0 ? Random.Range(0, list.Length) : pick) % list.Length];
    }

    static int Hash(string s) { int h = 17; foreach (char c in s) h = h * 31 + c; return h & 0x7fffffff; }

    // ------------------------------------------------------------------ building a filling

    static Mesh Build(Layout layout, System.Random r)
    {
        var parts = new List<CombineInstance>();
        foreach (var s in layout.seats)
        {
            bool always = s.who == Who.Driver || s.who == Who.CarDriver || s.who == Who.BusDriver || s.who == Who.AutoDriver || s.who == Who.Rider || s.who == Who.SportRider;
            float chance = always ? s.chance : Mathf.Clamp01(s.chance * layout.fill);
            if (r.NextDouble() >= chance) continue;
            var kind = KindFor(s.who, r);
            var pose = s.pose;
            float yaw = s.yaw;
            Vector3 hip = s.hip;
            int helmet = 0;
            if (s.who == Who.Rider || s.who == Who.SportRider) helmet = r.NextDouble() < (s.who == Who.SportRider ? 0.95 : 0.7) ? 1 + r.Next(3) : 0;
            if (s.who == Who.Pillion)
            {
                if (kind == HumanBuilder.Kind.Woman && r.NextDouble() < 0.75)
                {
                    pose = HumanBuilder.Pose.Sit; yaw = -90f;                       // side-saddle, legs to the left
                    hip += new Vector3(-0.04f, -0.03f, 0.02f);
                }
                else if (r.NextDouble() < 0.2) helmet = 1 + r.Next(3);
            }
            if (s.who == Who.Passenger || s.who == Who.Farmer) yaw += (float)(r.NextDouble() * 8.0 - 4.0);
            int variant = r.Next(24);
            var mesh = HumanBuilder.Baked(kind, variant, pose, helmet);
            float scale = kind == HumanBuilder.Kind.Child ? 1f : 0.95f + 0.09f * (float)r.NextDouble();
            float hipH = HumanBuilder.HipHeight(pose) * scale * (kind == HumanBuilder.Kind.Child ? 0.72f : 1f);
            var rot = Quaternion.Euler(0f, yaw, 0f);
            parts.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(hip - new Vector3(0f, hipH, 0f), rot, Vector3.one * scale) });
        }
        var m = new Mesh { name = "Occupants_" + layout.id };
        if (parts.Count == 0) return m;
        int verts = 0;
        foreach (var p in parts) verts += p.mesh.vertexCount;
        if (verts > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.CombineMeshes(parts.ToArray(), true, true);
        if (!float.IsNegativeInfinity(layout.clipBelow)) ClipBelow(m, layout.clipBelow);
        m.RecalculateBounds();
        m.UploadMeshData(true);                    // never changed again: free the CPU copy
        return m;
    }

    static HumanBuilder.Kind KindFor(Who who, System.Random r)
    {
        double x = r.NextDouble();
        switch (who)
        {
            case Who.BusDriver: return HumanBuilder.Kind.Staff;                                                    // MSRTC khaki
            case Who.AutoDriver: return x < 0.7 ? HumanBuilder.Kind.Staff : HumanBuilder.Kind.Man;                // Maharashtra autos: khaki
            case Who.Driver: case Who.Cleaner: return x < 0.9 ? HumanBuilder.Kind.Man : HumanBuilder.Kind.Elder;
            case Who.CarDriver: return x < 0.78 ? HumanBuilder.Kind.Man : x < 0.93 ? HumanBuilder.Kind.Woman : HumanBuilder.Kind.Elder;
            case Who.Rider: return x < 0.66 ? HumanBuilder.Kind.Man : x < 0.84 ? HumanBuilder.Kind.Student : HumanBuilder.Kind.Woman;
            case Who.SportRider: return x < 0.8 ? HumanBuilder.Kind.Man : HumanBuilder.Kind.Student;
            case Who.Pillion: return x < 0.45 ? HumanBuilder.Kind.Woman : x < 0.7 ? HumanBuilder.Kind.Man : x < 0.85 ? HumanBuilder.Kind.Child : HumanBuilder.Kind.Elder;
            case Who.Farmer: return x < 0.45 ? HumanBuilder.Kind.Elder : HumanBuilder.Kind.Man;
            default: return HumanBuilder.RandomKind(x < 0.1);
        }
    }

    /// <summary>Removes every triangle lying wholly below y, then the vertices nothing uses any more.</summary>
    static void ClipBelow(Mesh m, float y)
    {
        var v = m.vertices; var n = m.normals; var uv = m.uv; var t = m.triangles;
        var keep = new List<int>(t.Length);
        for (int i = 0; i + 2 < t.Length; i += 3)
            if (v[t[i]].y >= y || v[t[i + 1]].y >= y || v[t[i + 2]].y >= y) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
        var map = new int[v.Length];
        for (int i = 0; i < map.Length; i++) map[i] = -1;
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nuv = new List<Vector2>();
        for (int i = 0; i < keep.Count; i++)
        {
            int o = keep[i];
            if (map[o] < 0) { map[o] = nv.Count; nv.Add(v[o]); nn.Add(n[o]); nuv.Add(uv[o]); }
            keep[i] = map[o];
        }
        m.Clear();
        m.indexFormat = nv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        m.SetVertices(nv); m.SetNormals(nn); m.SetUVs(0, nuv); m.SetTriangles(keep, 0);
    }

    // ------------------------------------------------------------------ the seat layouts

    static Layout L(string id, float cull = 110f, int fillings = 6)
    {
        var l = new Layout { id = id, cullDistance = cull, fillings = fillings };
        layouts[id] = l;
        return l;
    }

    /// <summary>A bus saloon: rows of 2 + 2 seats from frontRow back to backRow (pitch along z), H-point height y.</summary>
    static void Rows(Layout l, float frontRow, float backRow, float pitch, float y, float chance, float inner = 0.47f, float outer = 0.92f)
    {
        for (float z = frontRow; z >= backRow - 0.01f; z -= pitch)
            foreach (float x in new[] { -outer, -inner, inner, outer })
                l.seats.Add(new Seat(Who.Passenger, HumanBuilder.Pose.Sit, x, y, z, chance));
    }

    static void Define()
    {
        var P = HumanBuilder.Pose.Sit; var D = HumanBuilder.Pose.Drive;

        // built-in shapes (VehicleKit), keyed by mesh name; seats match the cabins built there
        for (int style = 0; style < 3; style++)
        {
            var s = VehicleKit.CarSeats(style);
            var l = L(style == 0 ? "Car_Hatch" : style == 1 ? "Car_Sedan" : "Car_SUV", 90f);
            var CP = HumanBuilder.Pose.CarSit;
            l.seats.Add(new Seat(Who.CarDriver, HumanBuilder.Pose.CarDrive, s.x, s.y, s.z));
            l.seats.Add(new Seat(Who.Passenger, CP, -s.x, s.y, s.z, 0.5f));
            float rz = style == 0 ? -0.95f : style == 1 ? -0.85f : -0.45f, ry = s.y + 0.03f;
            foreach (float x in new[] { -0.38f, 0f, 0.38f }) l.seats.Add(new Seat(Who.Passenger, CP, x, ry, rz, x == 0f ? 0.12f : 0.3f));
            if (style == 2) foreach (float x in new[] { -0.36f, 0.36f }) l.seats.Add(new Seat(Who.Passenger, CP, x, ry + 0.02f, -1.3f, 0.2f));
            l.clipBelow = s.y - 0.34f;           // the cabin floor: legs never show under the car
        }
        foreach (var id in new[] { "Truck_Open", "Truck_Tarp" })
        {
            var l = L(id, 120f);
            l.seats.Add(new Seat(Who.Driver, D, VehicleKit.TruckSeat.x, VehicleKit.TruckSeat.y, VehicleKit.TruckSeat.z));
            l.seats.Add(new Seat(Who.Cleaner, P, -VehicleKit.TruckSeat.x, VehicleKit.TruckSeat.y, VehicleKit.TruckSeat.z, 0.55f));
        }
        {
            var l = L("TowTruck", 120f, 2);
            l.seats.Add(new Seat(Who.Driver, D, VehicleKit.TowSeat.x, VehicleKit.TowSeat.y, VehicleKit.TowSeat.z));
            l.seats.Add(new Seat(Who.Cleaner, P, -VehicleKit.TowSeat.x, VehicleKit.TowSeat.y, VehicleKit.TowSeat.z, 1f));
        }
        {
            var l = L("Auto", 100f);
            l.seats.Add(new Seat(Who.AutoDriver, HumanBuilder.Pose.Handlebar, 0f, 0.98f, 0.2f));
            l.seats.Add(new Seat(Who.Passenger, P, -0.4f, 0.86f, -0.82f, 0.65f));
            l.seats.Add(new Seat(Who.Passenger, P, 0f, 0.86f, -0.82f, 0.35f));
            l.seats.Add(new Seat(Who.Passenger, P, 0.4f, 0.86f, -0.82f, 0.6f));
            l.clipBelow = 0.5f;                  // the auto's floor: the back-seat riders' feet stay inside
        }
        {
            var l = L("Bike", 100f, 8);
            l.seats.Add(new Seat(Who.Rider, HumanBuilder.Pose.Ride, 0f, 1.0f, -0.22f));
            l.seats.Add(new Seat(Who.Pillion, HumanBuilder.Pose.Pillion, 0f, 1.04f, -0.58f, 0.5f));
        }
        {
            var l = L("Tractor", 110f);
            l.seats.Add(new Seat(Who.Driver, D, 0f, 1.58f, -0.52f));
            l.seats.Add(new Seat(Who.Farmer, P, -0.82f, 2.12f, -2.6f, 0.3f, -90f));      // sitting on the load, legs over the side
            l.seats.Add(new Seat(Who.Farmer, P, 0.82f, 2.12f, -3.6f, 0.25f, 90f));
        }
        {
            var l = L("Bus", 140f, 4);
            l.seats.Add(new Seat(Who.BusDriver, D, VehicleKit.BusSeat.x, VehicleKit.BusSeat.y, VehicleKit.BusSeat.z));
            Rows(l, VehicleKit.BusRowFront, VehicleKit.BusRowBack, VehicleKit.BusRowPitch, 1.5f, 0.55f);
            l.clipBelow = 1.62f;
        }

        {
            // the AC coach: passengers on the high floor show through the tinted band
            var l = L("Coach", 140f, 4);
            l.seats.Add(new Seat(Who.BusDriver, D, VehicleKit.CoachSeat.x, VehicleKit.CoachSeat.y, VehicleKit.CoachSeat.z));
            Rows(l, VehicleKit.CoachRowFront, VehicleKit.CoachRowBack, VehicleKit.CoachRowPitch, VehicleKit.CoachHip, 0.6f);
            l.clipBelow = 1.5f;
        }
        {
            // an AC coach waiting in its bay: passengers settling in, the driver not always at the wheel yet
            var l = L("Coach_bay", 120f, 3);
            l.seats.Add(new Seat(Who.BusDriver, D, VehicleKit.CoachSeat.x, VehicleKit.CoachSeat.y, VehicleKit.CoachSeat.z, 0.5f));
            Rows(l, VehicleKit.CoachRowFront, VehicleKit.CoachRowBack, VehicleKit.CoachRowPitch, VehicleKit.CoachHip, 0.45f);
            l.clipBelow = 1.5f;
        }
        {
            // the sleeper: curtains drawn on the berths, the driver (and his helper) in the glazed cab
            var l = L("Sleeper", 120f, 2);
            l.seats.Add(new Seat(Who.BusDriver, D, VehicleKit.SleeperSeat.x, VehicleKit.SleeperSeat.y, VehicleKit.SleeperSeat.z));
            l.seats.Add(new Seat(Who.Cleaner, P, -0.6f, 1.6f, 4.6f, 0.6f, -20f));
            l.clipBelow = 1.4f;
        }

        // imported traffic models (Resources/Traffic/<type>/<slug>), keyed by slug; positions in the prefab (ground 0, nose +z)
        {
            var l = L("rickshaw", 100f);
            l.seats.Add(new Seat(Who.AutoDriver, HumanBuilder.Pose.Handlebar, 0f, 0.86f, 0.42f));
            foreach (var (x, c) in new[] { (-0.38f, 0.65f), (0f, 0.35f), (0.38f, 0.6f) }) l.seats.Add(new Seat(Who.Passenger, P, x, 0.76f, -0.55f, c));
        }
        {
            var l = L("sportbike", 100f, 6);
            l.seats.Add(new Seat(Who.SportRider, HumanBuilder.Pose.RideSport, 0f, 0.93f, -0.22f));
            l.seats.Add(new Seat(Who.Pillion, HumanBuilder.Pose.Pillion, 0f, 1.05f, -0.6f, 0.25f));
        }
        { var l = L("construction5", 120f, 3); l.seats.Add(new Seat(Who.Driver, D, 0.62f, 1.95f, 3.1f)); l.seats.Add(new Seat(Who.Cleaner, P, -0.62f, 1.95f, 3.1f, 0.4f)); }
        { var l = L("truck36", 120f, 3); l.seats.Add(new Seat(Who.Driver, D, 0.6f, 1.7f, 3.65f)); l.seats.Add(new Seat(Who.Cleaner, P, -0.6f, 1.7f, 3.65f, 0.5f)); }
        {
            var l = L("leyland1", 140f, 4);
            l.seats.Add(new Seat(Who.BusDriver, D, 0.72f, 1.4f, 4.55f));
            Rows(l, 3.2f, -4.6f, 0.78f, 1.45f, 0.6f);
            l.clipBelow = 1.6f;
        }
        // a bus waiting in its bay: sometimes no driver yet, passengers already seated
        {
            var l = L("leyland1_bay", 120f, 4);
            l.seats.Add(new Seat(Who.BusDriver, D, 0.72f, 1.4f, 4.55f, 0.5f));
            Rows(l, 3.2f, -4.6f, 0.78f, 1.45f, 0.45f);
            l.clipBelow = 1.6f;
        }
        // the plain stand buses (StandBuilder.ParkedBus: boxes, floor 1.0 m, window line 1.85 m)
        {
            var l = L("parked", 120f, 4);
            l.seats.Add(new Seat(Who.BusDriver, D, 0.75f, 1.45f, 4.5f, 0.6f));
            Rows(l, 3.4f, -4.4f, 0.78f, 1.48f, 0.45f);
            l.clipBelow = 1.7f;
        }
        {
            var l = L("parked_moving", 120f, 3);
            l.seats.Add(new Seat(Who.BusDriver, D, 0.75f, 1.45f, 4.5f));
            Rows(l, 3.4f, -4.4f, 0.78f, 1.48f, 0.55f);
            l.clipBelow = 1.7f;
        }
        {
            var l = L("leyland1_moving", 120f, 3);
            l.seats.Add(new Seat(Who.BusDriver, D, 0.72f, 1.4f, 4.55f));
            Rows(l, 3.2f, -4.6f, 0.78f, 1.45f, 0.55f);
            l.clipBelow = 1.6f;
        }
    }
}

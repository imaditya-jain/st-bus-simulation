using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What each service looks like on your own bus (the same body underneath, so the cab, the saloon and the physics stay):
///   Shivneri, Shivshahi, Shivai   AC coaches - no window pillars (one continuous dark-tinted panoramic band), luggage-bay
///                                 doors between the axles, a chrome line under the glass, the roof AC unit
///   Shayanyaan                    the AC sleeper - the saloon's windows covered in the livery with two decks of curtained
///                                 berth windows; the cab, the door and the windscreen stay glass; the roof AC unit
///   Lalpari, Hirkani              as before (sliding windows, pillars, the roof carrier)
/// The added panels are a few combined meshes (one draw call per material, no shadows, no colliders).
/// Used by GameSession (the trip) and MenuBackdrop (the garage and menu pictures). Apply() can be called again for another
/// bus: it undoes the last one first.
/// </summary>
public static class BusSkin
{
    public static bool IsCoach(string id) => id == "shivneri" || id == "shivshahi" || id == "shivai";
    public static bool IsSleeper(string id) => id == "shayanyaan";

    static readonly Color ClearGlass = new Color(0.1f, 0.15f, 0.19f, 0.55f), TintedGlass = new Color(0.03f, 0.05f, 0.07f, 0.8f);
    static Mesh cube;

    public static void Apply(Transform bus, BusOption o)
    {
        if (bus == null || o == null) return;
        // every earlier skin, detached first: Destroy() waits for the end of the frame and the garage pictures dress
        // several buses in one frame, so a skin still waiting to go must not be found (and kept) again
        for (Transform old; (old = bus.Find("Skin")) != null;) { old.SetParent(null, false); Kill(old.gameObject); }
        bool coach = IsCoach(o.id), sleeper = IsSleeper(o.id);
        CameraRig.EyeOverride = null;                    // the box bus's eye unless the body below sets its own
        var state = bus.GetComponent<BusSkinState>();
        if (state != null) state.Restore();
        if (BodyFor(o.id) != null && Body(bus, o, sleeper))       // the downloaded body when it is there
        {
            var lights = bus.GetComponent<BusLights>(); if (lights != null && Application.isPlaying) lights.RefreshLamps();
            return;
        }
        { var lights = bus.GetComponent<BusLights>(); if (lights != null && Application.isPlaying) lights.RefreshLamps(); }
        Enable(bus, "WindowPillars", !coach && !sleeper);
        Tint(bus, "Windows", coach || sleeper ? TintedGlass : ClearGlass);
        Tint(bus, "RearWindow", coach || sleeper ? TintedGlass : ClearGlass);
        var ac = bus.Find("AcUnit"); if (ac != null) ac.gameObject.SetActive(o.cabinNoise < 0.75f);
        var carrier = bus.Find("RoofCarrier"); if (carrier != null) carrier.gameObject.SetActive(o.id == "lalpari" || o.id == "hirkani");
        if (!coach && !sleeper) return;

        var template = Template(bus);
        if (template == null) return;
        var skin = new GameObject("Skin").transform;
        skin.SetParent(bus, false);
        var dark = new List<(Vector3, Vector3)>(); var chrome = new List<(Vector3, Vector3)>();
        var body = new List<(Vector3, Vector3)>(); var accent = new List<(Vector3, Vector3)>(); var curtain = new List<(Vector3, Vector3)>();
        foreach (float sgn in new[] { -1f, 1f })
        {
            // luggage bays between the axles (front axle z 3.3, rear -3.0) and one behind the rear axle: body-coloured doors
            // with a dark seam round each and a chrome handle
            foreach (var (z, len) in new[] { (-1.45f, 1.5f), (0.15f, 1.5f), (1.75f, 1.5f), (-4.45f, 1.2f) })
            {
                dark.Add((new Vector3(sgn * 1.262f, 1.22f, z), new Vector3(0.02f, 0.64f, len)));
                body.Add((new Vector3(sgn * 1.268f, 1.22f, z), new Vector3(0.02f, 0.58f, len - 0.06f)));
                accent.Add((new Vector3(sgn * 1.274f, 1.2f, z), new Vector3(0.02f, 0.22f, len - 0.06f)));
                chrome.Add((new Vector3(sgn * 1.28f, 1.42f, z), new Vector3(0.02f, 0.04f, 0.3f)));
            }
            chrome.Add((new Vector3(sgn * 1.276f, 1.83f, -0.2f), new Vector3(0.02f, 0.05f, 9.7f)));   // chrome line under the glass
            if (!sleeper) continue;
            // the sleeper: livery over the saloon glass from the back to the door, two decks of berth windows (chrome frame,
            // dark glass, a curtain half drawn), a livery band between the decks
            body.Add((new Vector3(sgn * 1.272f, 2.3f, -0.95f), new Vector3(0.025f, 0.94f, 8.3f)));
            accent.Add((new Vector3(sgn * 1.289f, 2.28f, -0.95f), new Vector3(0.02f, 0.08f, 8.3f)));
            int i = 0;
            for (float z = 2.4f; z > -4.9f; z -= 1.62f)
                foreach (float y in new[] { 2.04f, 2.52f })
                {
                    chrome.Add((new Vector3(sgn * 1.288f, y, z), new Vector3(0.02f, 0.34f, 1.44f)));
                    dark.Add((new Vector3(sgn * 1.296f, y, z), new Vector3(0.02f, 0.27f, 1.34f)));
                    float side = (i++ % 2 == 0 ? 1f : -1f) * 0.42f;
                    curtain.Add((new Vector3(sgn * 1.302f, y, z + side), new Vector3(0.015f, 0.27f, 0.5f)));
                }
        }
        Part(skin, "SkinDark", dark, Copy(template, new Color(0.04f, 0.045f, 0.05f), 0.85f));
        Part(skin, "SkinChrome", chrome, Copy(template, new Color(0.8f, 0.82f, 0.85f), 0.9f, 0.85f));
        Part(skin, "SkinBody", body, Copy(template, o.body, 0.72f));
        Part(skin, "SkinAccent", accent, Copy(template, o.accent, 0.5f));
        Part(skin, "SkinCurtain", curtain, Copy(template, new Color(0.42f, 0.08f, 0.12f), 0.2f));
    }

    /// <summary>An opaque Lit material already on the bus (the trim), so the copies use a shader variant that ships.</summary>
    static Material Template(Transform bus)
    {
        foreach (var r in bus.GetComponentsInChildren<Renderer>(true))
            if (r.name == "Skirt" && r.sharedMaterial != null) return r.sharedMaterial;
        foreach (var r in bus.GetComponentsInChildren<Renderer>(true))
            if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("Bus_Red")) return r.sharedMaterial;
        return null;
    }

    static Material Copy(Material template, Color c, float smooth, float metal = 0f)
    {
        var m = new Material(template) { name = "Skin_" + template.name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        return m;
    }

    static void Part(Transform parent, string name, List<(Vector3 pos, Vector3 size)> boxes, Material m)
    {
        if (boxes.Count == 0) return;
        if (cube == null)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = tmp.GetComponent<MeshFilter>().sharedMesh;
            Kill(tmp);
        }
        var parts = new CombineInstance[boxes.Count];
        for (int i = 0; i < boxes.Count; i++)
            parts[i] = new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(boxes[i].pos, Quaternion.identity, boxes[i].size) };
        var mesh = new Mesh { name = name };
        mesh.CombineMeshes(parts, true, true);
        mesh.RecalculateBounds();
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // ------------------------------------------------------------------ the downloaded coach body (PlayerBodies)

    /// <summary>The body model for a service (Resources/PlayerBodies), or null: the AC coaches and the sleeper use the coach.</summary>
    public static string BodyFor(string id) => IsCoach(id) || IsSleeper(id) || id == "hirkani" ? "ecoline" : id == "lalpari" ? "leyland1" : null;

    // the box bus's own body parts, hidden under a downloaded body (the cockpit, the mirrors' glass, the rain on the windscreen
    // and the lamps stay: they are moved to the new body's corners instead)
    static readonly HashSet<string> BoxParts = new HashSet<string>
    {
        "BodyShell", "Skirt", "Stripe", "Windows", "CabGlass", "Roof", "Windscreen", "WindowPillars", "Cabin", "SeatBacks", "Details",
        "RearWindow", "WheelArch", "BumperFront", "BumperRear", "NumberPlate", "MirrorArm", "MirrorArmDrop", "MirrorArmLow",
        "MirrorHousing", "DoorPanel", "AcUnit", "RoofCarrier", "CabinLights", "DestBoard", "Tyre", "Rim", "Hub", "WiperArm", "WiperBlade",
        "Dashboard", "Gauges", "CockpitWheel",          // the coach has its own dashboard, lower down: the box bus's would float in the view
    };

    // where the driver's eyes are in each body (its own driver's seat): the Ecoline's seat is lower and further right
    static readonly Dictionary<string, Vector3> BodyEye = new Dictionary<string, Vector3>
    {
        { "ecoline", new Vector3(0.6f, 2.12f, 4.12f) },
        { "leyland1", new Vector3(0.72f, 2.25f, 4.95f) },         // the Leyland's driver at the front right, beside the door
    };
    // each body's saloon: floor height, first seat row behind the nose, row pitch, the door's step (in from the nose)
    static readonly Dictionary<string, (float floor, float firstRow, float pitch, float door)> BodySaloon = new Dictionary<string, (float, float, float, float)>
    {
        { "ecoline", (1.5f, 2.45f, 0.82f, 1.35f) },
        { "leyland1", (1.0f, 2.3f, 0.78f, 1.2f) },               // the ordinary: low floor, the door at the front
    };

    static bool Body(Transform bus, BusOption o, bool sleeper)
    {
        string slug = BodyFor(o.id);
        var prefab = slug != null ? Resources.Load<GameObject>("PlayerBodies/" + slug) : null;
        if (prefab == null) return false;
        var state = bus.GetComponent<BusSkinState>() ?? bus.gameObject.AddComponent<BusSkinState>();

        var skin = Object.Instantiate(prefab, bus, false).transform;
        skin.name = "Skin";
        if (BodyEye.TryGetValue(slug, out var eye)) CameraRig.EyeOverride = eye;
        skin.localPosition = Vector3.zero; skin.localRotation = Quaternion.identity;
        // measured in the bus's own frame (a renderer's world bounds are axis-aligned in the world: on a bus standing at an
        // angle on the road they came out several metres too wide and long, which threw the livery, the mirrors' glass and
        // the side lamps off the body and made the collider far bigger than the coach)
        var b = new Bounds(Vector3.zero, Vector3.zero); bool first = true;
        foreach (var r in skin.GetComponentsInChildren<Renderer>())
        {
            var e = BoundsIn(bus, r);
            if (first) { b = e; first = false; } else b.Encapsulate(e);
        }
        float front = b.max.z, rear = b.min.z, half = b.extents.x, top = b.max.y, windowBottom = 1.6f;
        // the side and the nose of the body (the overall size includes the mirrors): the glass is flush with both
        var glassPart = skin.Find("Body/Glass");
        if (glassPart != null)
        {
            var gb = BoundsIn(bus, glassPart.GetComponent<Renderer>());
            half = Mathf.Max(Mathf.Abs(gb.min.x), Mathf.Abs(gb.max.x)) + 0.02f;
            front = Mathf.Min(front, gb.max.z + 0.07f);
            windowBottom = gb.min.y;
        }

        // the livery: the paint tinted to the service's colour (MSRTC; no badges or names)
        foreach (var r in skin.GetComponentsInChildren<MeshRenderer>())
        {
            if (r.name == "Paint") { var m = r.material; m.SetColor("_BaseColor", o.body); }
            // the panels the model leaves white or grey (an unpainted model's whole body): the service's body colour
            if (r.name == "Accent") { var m = r.material; m.SetColor("_BaseColor", o.body); }
        }

        // the body's real outline from its paint mesh (the overall bounds include the roof's AC pod and the mirrors): the side
        // wall's top edge, and the nose at bumper height
        float sideTop = top - 0.25f, nose = front;
        var paintMf = skin.Find("Body/Paint")?.GetComponent<MeshFilter>();
        if (paintMf != null && paintMf.sharedMesh != null && paintMf.sharedMesh.isReadable)
        {
            float st = 0f, nz = float.MinValue;
            foreach (var p in paintMf.sharedMesh.vertices)
            {
                if (Mathf.Abs(p.x) > half - 0.045f && p.z > rear + 1f && p.z < front - 2f) st = Mathf.Max(st, p.y);
                if (p.y > 0.35f && p.y < 0.8f && Mathf.Abs(p.x) < 0.8f) nz = Mathf.Max(nz, p.z);
            }
            if (st > 2f) sideTop = st;
            if (nz > front - 1.5f) nose = nz;
        }
        // the roof's edge (the top of the side wall over the windows) and how far out the body is at a height: a coach's
        // sides lean in above the waist, so a stripe up there at the waist's width had hung in the air beside the glass
        // (the Shivai's green roof line across the middle of its windows)
        float roofEdge = sideTop;
        var paintV = paintMf != null && paintMf.sharedMesh != null && paintMf.sharedMesh.isReadable ? paintMf.sharedMesh.vertices : null;
        if (paintV != null)
        {
            float re = 0f;
            foreach (var p in paintV) if (Mathf.Abs(p.x) > half - 0.32f && p.z > rear + 1f && p.z < front - 2f && p.y < top - 0.05f) re = Mathf.Max(re, p.y);
            if (re > sideTop) roofEdge = re;
        }
        float HalfAt(float y)
        {
            if (paintV == null) return half;
            float hx = 0f;
            foreach (var p in paintV) if (Mathf.Abs(p.y - y) < 0.1f && p.z > rear + 1f && p.z < front - 2f) hx = Mathf.Max(hx, Mathf.Abs(p.x));
            return hx > 0.5f ? hx : half;
        }

        // where the model's axles are (its wheel arches), before the wheels move under the physics wheels
        var fl = skin.Find("Wheel_FL"); var rl = skin.Find("Wheel_RL");
        float frontAxle = fl != null ? fl.localPosition.z : 3.2f, rearAxle = rl != null ? rl.localPosition.z : -2.9f;
        float wheelR = fl != null ? fl.localPosition.y : 0.51f;
        float ArchTop(float z)
        {
            const float r = 0.68f;
            float t = 0f;
            foreach (float az in new[] { frontAxle, rearAxle }) { float dz = z - az; if (Mathf.Abs(dz) < r) t = Mathf.Max(t, wheelR + Mathf.Sqrt(r * r - dz * dz)); }
            return t;
        }

        // the model's wheels hung under the physics wheels (they spin and steer with them); the box wheels hidden
        foreach (var (corner, wheelName) in new[] { ("Wheel_FL", "Wheel_FL"), ("Wheel_FR", "Wheel_FR"), ("Wheel_RL", "Wheel_RL_out"), ("Wheel_RR", "Wheel_RR_out") })
        {
            var w = skin.Find(corner); var phys = bus.Find(wheelName);
            if (w == null) continue;
            if (phys == null) { w.gameObject.SetActive(false); continue; }
            var pivotInBus = w.localPosition;
            w.SetParent(phys, false);
            // measured from the wheel's collider - its mounting on the bus, fixed in the bus's frame - not from the drawn
            // wheel: that only reaches the collider's pose in BusController.Update, and a body fitted at the start of a trip
            // (before the first Update) had read it on the bus's centre line, so every tyre stood a whole track width out
            WheelCollider wcol = null;
            foreach (var c in bus.GetComponentsInChildren<WheelCollider>(true)) if (c.name == "WC_" + wheelName.Substring(6)) { wcol = c; break; }
            var physLocal = bus.InverseTransformPoint(wcol != null ? wcol.transform.position : phys.position);
            // the corner's tyres stay where the model has them across, never outside the body's side (a wide track stuck out)
            // (by the wheel's own width: a twin rear set is twice as wide as a front tyre)
            var wmf = w.GetComponent<MeshFilter>();
            float wHalf = wmf != null && wmf.sharedMesh != null ? Mathf.Clamp(wmf.sharedMesh.bounds.extents.x, 0.12f, 0.45f) : 0.17f;
            float wx = Mathf.Sign(pivotInBus.x) * Mathf.Min(Mathf.Abs(pivotInBus.x), half - wHalf - 0.03f);
            w.localPosition = new Vector3(wx - physLocal.x, 0f, 0f);
            w.localRotation = Quaternion.identity;
            state.added.Add(w.gameObject);
        }

        // hide the box bus (keeping the cockpit), remembering what was hidden
        foreach (var r in bus.GetComponentsInChildren<Renderer>(true))
        {
            if (r.transform.IsChildOf(skin) || !r.enabled) continue;
            bool boxPart = BoxParts.Contains(r.name) || BoxParts.Contains(r.transform.parent != null ? r.transform.parent.name : "");
            if (r.name == "Tyre" || r.name == "Rim" || r.name == "Hub" || r.name == "Headlight" || r.name == "TailLight") boxPart = true;
            if (!boxPart) continue;
            r.enabled = false; state.hidden.Add(r);
        }
        // lamps, indicators, the destination board and the mirrors' glass to the coach's front and back
        foreach (var t in bus.GetComponentsInChildren<Transform>(true))
        {
            if (t.IsChildOf(skin)) continue;
            Vector3 p = t.localPosition; bool move = true;
            switch (t.name)
            {
                // the blinking indicators as slim side repeaters flush on the body (the coach's own lamps show front and back)
                case "Ind_L": case "Ind_R":
                    p = new Vector3(Mathf.Sign(p.x) * (half + 0.006f), 1.24f, p.z > 0f ? front - 1.25f : rear + 1.1f);
                    state.moved.Add((t, t.localPosition, t.localRotation));
                    t.position = bus.TransformPoint(p);
                    state.scaled.Add((t, t.localScale));
                    t.localScale = new Vector3(0.02f, 0.09f, 0.32f);
                    continue;
                case "DestQuad": p = new Vector3(0f, sideTop - 0.4f, front - 0.45f); break;
                case "MirrorGlass_L": case "MirrorGlass_R": p = new Vector3(Mathf.Sign(p.x) * (half + 0.18f), 2.25f, front - 0.75f); break;
                default: move = false; break;
            }
            if (!move || t.parent == null) continue;
            state.moved.Add((t, t.localPosition, t.localRotation));
            // the positions above are in the bus's frame; these parts sit under Body (which is at the bus's origin)
            t.position = bus.TransformPoint(p);
        }

        // the livery of the service (as MSRTC paints them, without badges or names), on both sides
        var template = skin.Find("Body/Paint")?.GetComponent<Renderer>()?.sharedMaterial;
        if (template != null)
        {
            var liv = new GameObject("SkinLivery").transform;
            liv.SetParent(skin, false);
            var accentMat = Copy(template, o.accent, 0.65f);
            var bodyMat = Copy(template, o.body, 0.75f);
            var glassMat = Copy(template, new Color(0.035f, 0.045f, 0.055f), 0.92f, 0.2f);
            var frameMat = Copy(template, new Color(0.14f, 0.15f, 0.16f), 0.5f, 0.3f);
            var orange = Copy(template, new Color(0.98f, 0.56f, 0.12f), 0.65f);
            var yellow = Copy(template, new Color(0.97f, 0.8f, 0.15f), 0.6f);
            float side = half + 0.012f, zA = rear + 0.35f, zB = front - 0.55f;
            if (o.id == "lalpari")
            {
                // the MSRTC ordinary (as in the photograph): vermilion, a yellow waist line under the windows along the
                // whole side, white swooshes sweeping up over the rear wheel
                // (the Leyland's own paint carries the yellow waist bands; a body without them gets the line)
                float sill = Mathf.Clamp(windowBottom - 0.08f, 1.2f, 2.2f);
                if (slug != "leyland1") Ribbon(liv, "Waist", yellow, side, z => sill - 0.09f, z => sill, zA, zB - 0.3f, 0.3f);
                var white = Copy(template, new Color(0.96f, 0.96f, 0.95f), 0.7f);
                float w0 = rearAxle - 1.9f, w1 = rearAxle + 1.6f;
                float Sw(float z, float lift) { float t = Mathf.Clamp01((z - w0) / (w1 - w0)); return Mathf.Lerp(0.95f + lift, 1.55f + lift, t * t); }
                Ribbon(liv, "Swoosh", white, side + 0.002f, z => Mathf.Max(ArchTop(z) + 0.05f, Sw(z, 0f)), z => Mathf.Max(ArchTop(z) + 0.05f, Sw(z, 0f)) + 0.1f, w0, w1, 0.12f);
                Ribbon(liv, "Swoosh2", white, side + 0.002f, z => Mathf.Max(ArchTop(z) + 0.05f, Sw(z, -0.2f)), z => Mathf.Max(ArchTop(z) + 0.05f, Sw(z, -0.2f)) + 0.05f, w0 + 0.6f, w1 - 0.3f, 0.12f);
            }
            else if (o.id == "shivshahi")
            {
                // white, the window band dark, an orange-red swoosh sweeping up the lower side from the front axle to the back
                // (over the wheel arches), an orange band riding on it and an orange line along the skirt
                float zs = frontAxle + 0.2f;
                float Up(float z) { float t = Mathf.Clamp01((zs - z) / (zs - zA)); return Mathf.Lerp(0.78f, 1.72f, t * t * (3f - 2f * t)); }
                Ribbon(liv, "Swoosh", accentMat, side, z => Mathf.Max(0.52f, ArchTop(z) + 0.04f), Up, zA, zs, 0.15f);
                Ribbon(liv, "SwooshEdge", orange, side + 0.002f, z => Mathf.Max(Up(z) + 0.015f, ArchTop(z) + 0.04f), z => Up(z) + 0.11f, zA, zs, 0.15f);
                Ribbon(liv, "Skirt", orange, side, z => Mathf.Max(0.43f, ArchTop(z) + 0.03f), z => Mathf.Max(0.49f, ArchTop(z) + 0.09f), zA, zB, 0.15f);
            }
            else if (o.id == "shayanyaan" || o.id == "hirkani")
            {
                // the MSRTC magenta family (as in the photographs): Hirkani white, the Shayanyaan sleeper pale sky blue; a magenta
                // roof edge, a yellow waist line with a magenta one under it, a slanted magenta stripe low at the back, the lower
                // front in magenta. The sleeper: over the saloon's glass from the back to the door, two decks of long dark window
                // bands in slim frames
                if (o.id == "shayanyaan")
                {
                    float z0 = rear + 0.45f, z1 = front - 2.25f;
                    Ribbon(liv, "SleeperSide", bodyMat, half + 0.02f, z => 1.42f, z => sideTop - 0.13f, z0, z1, 0.5f);
                    foreach (var (y0, y1) in new[] { (1.64f, 2.12f), (2.5f, 3.0f) })
                    {
                        Ribbon(liv, "DeckFrame", frameMat, half + 0.028f, z => y0 - 0.04f, z => y1 + 0.04f, z0 + 0.25f, z1 - 0.2f, 0.5f);
                        Ribbon(liv, "DeckGlass", glassMat, half + 0.034f, z => y0, z => y1, z0 + 0.29f, z1 - 0.24f, 0.5f);
                        for (float z = z1 - 1.45f; z > z0 + 0.6f; z -= 1.45f)
                            Ribbon(liv, "Mullion", frameMat, half + 0.04f, zz => y0, zz => y1, z - 0.035f, z + 0.035f, 0.07f);
                    }
                }
                Ribbon(liv, "RoofEdge", accentMat, HalfAt(roofEdge - 0.08f) + 0.012f, z => roofEdge - 0.15f, z => roofEdge + 0.005f, rear + 0.15f, front - 1.7f, 0.5f);
                Ribbon(liv, "Waist", yellow, side, z => Mathf.Max(1.3f, ArchTop(z) + 0.03f), z => Mathf.Max(1.36f, ArchTop(z) + 0.09f), zA, zB, 0.2f);
                Ribbon(liv, "WaistMagenta", accentMat, side + 0.001f, z => Mathf.Max(1.22f, ArchTop(z) + 0.03f), z => Mathf.Max(1.27f, ArchTop(z) + 0.08f), zA, zB, 0.2f);
                float s0 = rear + 1.0f, s1 = rear + 3.6f;
                Ribbon(liv, "RearStripe", accentMat, side + 0.002f, z => Mathf.Max(ArchTop(z) + 0.04f, Mathf.Lerp(0.62f, 0.86f, (z - s0) / (s1 - s0))),
                       z => Mathf.Max(ArchTop(z) + 0.1f, Mathf.Lerp(0.78f, 1.02f, (z - s0) / (s1 - s0))), s0, s1, 0.15f);
                // the lower front: a magenta apron under the windscreen
                var apron = new List<(Vector3, Vector3)> { (new Vector3(0f, 0.57f, nose + 0.012f), new Vector3(half * 2f - 0.9f, 0.36f, 0.02f)) };
                Part(liv, "FrontApron", apron, accentMat);
            }
            else if (o.id == "shivai")
            {
                // the electric Shivai (as in the photograph): white, the window band dark, a bright green roof edge, orange-red
                // speed lines low on the side ahead of the rear axle, a dashed line above them
                Ribbon(liv, "RoofEdge", accentMat, HalfAt(roofEdge - 0.08f) + 0.012f, z => roofEdge - 0.16f, z => roofEdge + 0.005f, rear + 0.15f, front - 1.7f, 0.5f);
                var red = Copy(template, new Color(0.9f, 0.24f, 0.1f), 0.6f);
                float l0 = rearAxle + 1.0f, l1 = frontAxle - 1.4f;
                Ribbon(liv, "SpeedLine", red, side, z => 0.6f, z => Mathf.Lerp(0.66f, 0.7f, (z - l0) / (l1 - l0)), l0, l1, 0.4f);
                for (float z = l1 - 0.2f; z > l1 - 2.6f; z -= 0.55f)
                    Ribbon(liv, "SpeedDash", orange, side + 0.001f, zz => 0.75f, zz => 0.8f, z - 0.3f, z, 0.3f);
            }
            else if (o.id == "shivneri")
            {
                // the electric Shivneri (as in the photograph): sky blue, the lower side white with sky-blue streaks rising towards
                // the back, a gold line at the waist under the dark window band
                var white = Copy(template, o.accent, 0.75f);
                var gold = Copy(template, new Color(0.9f, 0.72f, 0.2f), 0.7f, 0.3f);
                float w0 = frontAxle - 0.9f;
                Ribbon(liv, "LowerWhite", white, side, z => Mathf.Max(0.5f, ArchTop(z) + 0.035f), z => 1.36f, zA, w0, 0.15f);
                for (int k = 0; k < 4; k++)
                {
                    float zs = rearAxle - 0.4f + k * 1.35f, L = 2.6f, lift = 0.16f * k;
                    Ribbon(liv, "Streak", bodyMat, side + 0.002f,
                           z => Mathf.Max(ArchTop(z) + 0.05f, Mathf.Lerp(1.18f - lift, 0.56f, (z - zs) / L)),
                           z => Mathf.Min(1.34f, Mathf.Max(ArchTop(z) + 0.05f, Mathf.Lerp(1.18f - lift, 0.56f, (z - zs) / L)) + 0.1f),
                           Mathf.Max(zA, zs), Mathf.Min(w0, zs + L), 0.12f);
                }
                Ribbon(liv, "Gold", gold, side, z => 1.38f, z => 1.44f, zA, zB, 0.5f);
            }
            else
            {
                // any other coach: two waist stripes in the accent colour above the wheel arches
                Ribbon(liv, "Waist", accentMat, side, z => Mathf.Max(1.15f, ArchTop(z) + 0.03f), z => Mathf.Max(1.39f, ArchTop(z) + 0.27f), zA, zB, 0.2f);
                Ribbon(liv, "WaistThin", accentMat, side, z => 1.53f, z => 1.59f, zA, zB, 0.5f);
            }
        }

        // the collider round the longer, taller coach; the seats at the coach's raised floor (2+2, 0.82 m pitch)
        var box = bus.GetComponent<BoxCollider>();
        if (box != null)
        {
            state.colliderSaved = true; state.colCenter = box.center; state.colSize = box.size;
            box.center = new Vector3(0f, (0.62f + top) * 0.5f, (front + rear) * 0.5f);
            box.size = new Vector3(half * 2f, top - 0.62f, front - rear);
        }
        var seats = bus.GetComponent<BusSeats>();
        if (seats != null)
        {
            state.seatsSaved = true;
            state.floorY = seats.floorY; state.firstRowZ = seats.firstRowZ; state.rowPitch = seats.rowPitch;
            state.doorEntry = seats.doorEntryLocal; state.doorApproach = seats.doorApproachLocal;
            var sal = BodySaloon.TryGetValue(slug, out var sv) ? sv : (1.5f, 2.45f, 0.82f, 1.35f);
            seats.floorY = sal.Item1; seats.firstRowZ = front - sal.Item2; seats.rowPitch = sal.Item3;
            seats.doorEntryLocal = new Vector3(-0.75f, sal.Item1, front - sal.Item4);
            seats.doorApproachLocal = new Vector3(-(half + 1.2f), 0f, front - sal.Item4 + 0.25f);
            seats.SetCapacity(seats.capacity);
        }
        return true;
    }

    /// <summary>A renderer's bounds in the bus's frame (its own local bounds' corners carried over), whatever way the bus faces.</summary>
    static Bounds BoundsIn(Transform bus, Renderer r)
    {
        var lb = r.localBounds;
        var to = bus.worldToLocalMatrix * r.transform.localToWorldMatrix;
        var outB = new Bounds(to.MultiplyPoint3x4(lb.center), Vector3.zero);
        for (int k = 0; k < 8; k++)
        {
            var c = lb.center + Vector3.Scale(lb.extents, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f));
            outB.Encapsulate(to.MultiplyPoint3x4(c));
        }
        return outB;
    }

    /// <summary>
    /// A painted band on both sides of the body: the plane x = ±side, between heights y0(z) and y1(z) from z0 to z1 (step
    /// metres along), facing out; parts of it thinner than 1 cm are left out. One mesh for both sides.
    /// </summary>
    static void Ribbon(Transform parent, string name, Material m, float side, System.Func<float, float> y0, System.Func<float, float> y1, float z0, float z1, float step)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
        foreach (float sgn in new[] { -1f, 1f })
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / step));
            for (int k = 0; k < steps; k++)
            {
                float za = Mathf.Lerp(z0, z1, k / (float)steps), zb = Mathf.Lerp(z0, z1, (k + 1) / (float)steps);
                float a0 = y0(za), a1 = y1(za), b0 = y0(zb), b1 = y1(zb);
                if (a1 - a0 < 0.01f && b1 - b0 < 0.01f) continue;
                a1 = Mathf.Max(a1, a0); b1 = Mathf.Max(b1, b0);
                int i = v.Count;
                v.Add(new Vector3(sgn * side, a0, za)); v.Add(new Vector3(sgn * side, a1, za)); v.Add(new Vector3(sgn * side, b1, zb)); v.Add(new Vector3(sgn * side, b0, zb));
                for (int q = 0; q < 4; q++) n.Add(new Vector3(sgn, 0f, 0f));
                // facing out: clockwise seen from outside
                if (sgn > 0f) { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
                else { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2); }
            }
        }
        if (v.Count == 0) return;
        var mesh = new Mesh { name = name };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    static void Enable(Transform bus, string part, bool on)
    {
        foreach (var t in bus.GetComponentsInChildren<Transform>(true))
            if (t.name == part) { var r = t.GetComponent<Renderer>(); if (r != null) r.enabled = on; }
    }

    static void Tint(Transform bus, string part, Color c)
    {
        if (!Application.isPlaying) return;      // never change the shared glass asset from the editor
        foreach (var t in bus.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != part) continue;
            var r = t.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null) continue;
            var m = r.material;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        }
    }

    static void Kill(GameObject g)
    {
        if (Application.isPlaying) Object.Destroy(g); else Object.DestroyImmediate(g);
    }
}

using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Places beside the highway for one road chunk (WorldSpec.roadside, placed by RoadBuilder on flattened ground):
///   petrol pump  concrete forecourt open to the road, a canopy on four columns with the (made-up) Sahyadri Fuels band and
///                lights under it, three islands with two dispensers each, the sales room, a price pole facing the traffic
///   hotel        a two-storey highway hotel / lodge with a balcony, its name board on the roof, a forecourt for buses and
///                trucks, cots and tables in front
///   hoarding     a 12 m x 4 m advert on two steel columns, turned towards the traffic
/// Everything is solid (colliders), and set back beyond the shoulder so nothing stands in the driving lanes.
/// </summary>
public static class RoadsideBuilder
{
    public static void Build(WorldStreamer ws, Transform parent, int from, int to)
    {
        var spec = ws.spec;
        if (spec.roadside == null || spec.roadside.Length == 0) return;
        var g = ws.Geo;
        float s0 = g.cum[from], s1 = g.cum[to];
        foreach (var site in spec.roadside)
        {
            if (site.s < s0 || site.s >= s1) continue;
            int i = g.Index(site.s);
            var root = new GameObject(site.kind == 0 ? "PetrolPump" : site.kind == 1 ? "Hotel" : site.kind == 3 ? "HotelHalt" : "Hoarding").transform;
            root.SetParent(parent, false);
            var p = g.pts[i];
            root.SetPositionAndRotation(p, g.Rot(i));
            float e = g.outer[i] + 0.2f;              // the paved edge on this side (no lay-by or U-turn widening here)
            switch (site.kind)
            {
                case 0: PetrolPump(ws, root, site.side, e); break;
                case 1: Hotel(ws, root, site.side, e, site.variant); break;
                case 3: HotelHalt(ws, root, site.side, e, site.variant); break;
                default: Hoarding(ws, root, site.side, e, site.variant, i); break;
            }
        }
    }

    static void PetrolPump(WorldStreamer ws, Transform root, int sd, float e)
    {
        var a = ws.assets;
        var mk = new MeshKit(5);    // 0 concrete, 1 white paint / canopy, 2 dark (dispensers, glass), 3 yellow trim, 4 lamps
        float X(float d) => sd * (e + d);
        // forecourt open along the road (paved from the shoulder), kerb at the back
        mk.Box(0, new Vector3(X(21f), -0.12f, 0f), Quaternion.identity, new Vector3(42f, 0.3f, 50f), 0.25f);
        // canopy on four columns, lights underneath
        float cx = X(19f);
        mk.Box(1, new Vector3(cx, 6.1f, 0f), Quaternion.identity, new Vector3(15f, 0.7f, 28f));
        foreach (float dx in new[] { -5f, 5f }) foreach (float dz in new[] { -9f, 9f }) mk.Post(1, new Vector3(cx + dx, 0f, dz), 5.8f, 0.32f, 10);
        for (int k = 0; k < 6; k++) mk.Box(4, new Vector3(cx + (k % 2 == 0 ? -3.5f : 3.5f), 5.72f, -9f + (k / 2) * 9f), Quaternion.identity, new Vector3(2.4f, 0.06f, 0.8f));
        // islands and dispensers
        foreach (float dz in new[] { -8f, 0f, 8f })
        {
            mk.Box(3, new Vector3(cx, 0.12f, dz), Quaternion.identity, new Vector3(1.3f, 0.25f, 5.2f));
            foreach (float oz in new[] { -1.4f, 1.4f })
            {
                mk.Box(2, new Vector3(cx, 1.15f, dz + oz), Quaternion.identity, new Vector3(0.7f, 1.8f, 1.0f));
                mk.Box(1, new Vector3(cx, 2.1f, dz + oz), Quaternion.identity, new Vector3(0.75f, 0.2f, 1.05f));
            }
        }
        // sales room behind, with a glass front
        float bx = X(35f);
        mk.Box(1, new Vector3(bx, 1.9f, 0f), Quaternion.identity, new Vector3(8f, 3.8f, 12f));
        mk.Box(2, new Vector3(bx - sd * 4.02f, 1.5f, 0f), Quaternion.identity, new Vector3(0.05f, 2.2f, 9f));
        mk.Box(3, new Vector3(bx, 3.95f, 0f), Quaternion.identity, new Vector3(8.4f, 0.3f, 12.4f));
        // price pole near the entrance
        mk.Box(1, new Vector3(X(3.5f), 3.6f, -21f), Quaternion.identity, new Vector3(2.7f, 7.2f, 0.4f));
        var go = mk.Emit(root, "PumpBody", new[] { a.bridgeConcrete, a.wallCream, a.wire, a.signYellow, a.lamp != null ? a.lamp : a.wallCream }, true, true);
        LampHeads.Attach(go, new System.Collections.Generic.List<Vector3> { root.TransformPoint(new Vector3(cx, 5.6f, -6f)), root.TransformPoint(new Vector3(cx, 5.6f, 6f)) });
        if (go != null) go.GetComponent<MeshRenderer>().receiveShadows = true;
        // the brand band all round the canopy, and the price board facing the traffic
        Board(ws, root, "pump_fascia", new Vector3(cx - sd * 7.52f, 6.1f, 0f), Quaternion.Euler(0f, sd < 0 ? -90f : 90f, 0f), 28f, 0.7f);
        Board(ws, root, "pump_fascia", new Vector3(cx, 6.1f, -14.02f), Quaternion.identity, 15f, 0.7f);
        Board(ws, root, "pump_fascia", new Vector3(cx, 6.1f, 14.02f), Quaternion.Euler(0f, 180f, 0f), 15f, 0.7f);
        Board(ws, root, "pump_totem", new Vector3(X(3.5f), 4.2f, -21.22f), Quaternion.identity, 2.4f, 6f);
    }

    static void Hotel(WorldStreamer ws, Transform root, int sd, float e, int variant)
    {
        var a = ws.assets;
        var walls = new[] { a.wallCream, a.wallOchre, a.wallBlue };
        var mk = new MeshKit(5);    // 0 concrete, 1 walls, 2 glass / dark, 3 tin, 4 wood
        float X(float d) => sd * (e + d);
        mk.Box(0, new Vector3(X(15f), -0.12f, 0f), Quaternion.identity, new Vector3(30f, 0.3f, 46f), 0.25f);      // forecourt (buses, trucks)
        float bx = X(34f);
        mk.Box(1, new Vector3(bx, 3.6f, 0f), Quaternion.identity, new Vector3(10f, 7.2f, 24f));                     // two storeys
        mk.Box(1, new Vector3(bx, 7.6f, 0f), Quaternion.identity, new Vector3(10.4f, 0.8f, 24.4f));                 // roof parapet
        float face = bx - sd * 5.02f;
        mk.Box(2, new Vector3(face, 1.6f, 0f), Quaternion.identity, new Vector3(0.05f, 2.4f, 20f));                  // ground floor: glass front
        for (int k = 0; k < 6; k++) mk.Box(2, new Vector3(face, 5.0f, -10f + 2f + k * 3.2f), Quaternion.identity, new Vector3(0.05f, 1.4f, 1.6f));   // rooms' windows
        mk.Box(0, new Vector3(bx - sd * 6.2f, 3.6f, 0f), Quaternion.identity, new Vector3(2.4f, 0.2f, 24f));         // balcony
        mk.Box(4, new Vector3(bx - sd * 7.3f, 4.25f, 0f), Quaternion.identity, new Vector3(0.08f, 1.1f, 24f));       // balcony railing
        // a tin verandah with cots and tables in front
        mk.Box(3, new Vector3(X(26f), 3.1f, 0f), Quaternion.identity, new Vector3(6f, 0.1f, 16f));
        foreach (float dz in new[] { -7.6f, 7.6f }) mk.Post(4, new Vector3(X(23.2f), 0f, dz), 3.05f, 0.08f, 6);
        foreach (float dz in new[] { -5f, -1.5f, 2f, 5.5f })
        {
            mk.Box(4, new Vector3(X(26f), 0.5f, dz), Quaternion.identity, new Vector3(0.9f, 0.08f, 1.9f));
            mk.Box(4, new Vector3(X(27.5f), 0.75f, dz), Quaternion.identity, new Vector3(0.8f, 0.06f, 0.8f));
        }
        var go = mk.Emit(root, "HotelBody", new[] { a.bridgeConcrete, walls[variant % walls.Length], a.wire, a.tin, a.wood }, true, true);
        if (go != null) go.GetComponent<MeshRenderer>().receiveShadows = true;
        // name board on the roof, facing the road
        Board(ws, root, "hotel_" + (variant % 4), new Vector3(face - sd * 0.3f, 9.6f, 0f), Quaternion.Euler(0f, sd < 0 ? -90f : 90f, 0f), 16f, 4f);
    }

    // ------------------------------------------------------------------ the premium hotel halt (HotelHalt plays it)

    /// <summary>Where a hotel halt's parts are, metres from the road's paved edge (lateral) and along the road from the site.</summary>
    public const float HaltBayIn = 9f, HaltBayOut = 13.5f, HaltWalk = 22f, HaltDepth = 72f, HaltHalf = 46f;
    public static readonly float[] HaltBays = { -18f, 0f, 18f };          // bay centres along the road (16 m bays)

    /// <summary>
    /// A modern highway food plaza where the buses stop for their meal halt, as the big authorised halts on Maharashtra's
    /// highways are now: a landscaped island between the road and a concrete forecourt (in at one end, out at the other),
    /// three marked bus bays along a raised walkway under a steel canopy (the passengers step down on to it), the food
    /// plaza behind - a glass front between slim mullions, the name in lights over it, tables out under the canopy - the
    /// drivers' and conductors' rest rooms in a two-storey block, the toilets, car parking, lawns and planters, tall lamps,
    /// and the pylon at the entrance saying what the halt offers. Everything solid except the paint.
    /// </summary>
    static void HotelHalt(WorldStreamer ws, Transform root, int sd, float e, int variant)
    {
        var a = ws.assets;
        var mk = new MeshKit(7);     // 0 concrete, 1 walls, 2 glass, 3 steel, 4 wood, 5 pavers, 6 lawn
        var paint = new MeshKit(2);  // 0 white, 1 yellow (no collider)
        float X(float d) => sd * (e + d);
        var flip = Quaternion.identity;
        // forecourt, the island along the road (entry at the back end, exit at the front end), its kerbs and lawn
        mk.Box(0, new Vector3(X(HaltWalk * 0.5f), -0.12f, 0f), flip, new Vector3(HaltWalk, 0.3f, HaltHalf * 2f), 0.25f);
        mk.Box(0, new Vector3(X(2.6f), 0.08f, 0f), flip, new Vector3(2.2f, 0.18f, 54f));
        mk.Box(6, new Vector3(X(2.6f), 0.18f, 0f), flip, new Vector3(1.9f, 0.04f, 53.6f));
        // bay lines and the bay kerb (yellow), arrows of the one-way flow painted as chevrons
        foreach (float bz in HaltBays)
        {
            foreach (float zz in new[] { bz - 8f, bz + 8f }) paint.Box(0, new Vector3(X((HaltBayIn + HaltBayOut) * 0.5f), 0.045f, zz), flip, new Vector3(HaltBayOut - HaltBayIn, 0.02f, 0.15f));
            paint.Box(0, new Vector3(X(HaltBayIn), 0.045f, bz), flip, new Vector3(0.15f, 0.02f, 16f));
            paint.Box(1, new Vector3(X((HaltBayIn + HaltBayOut) * 0.5f), 0.046f, bz + 5.5f), flip, new Vector3(2.6f, 0.02f, 0.4f));   // stop bar
        }
        foreach (float cz in new[] { -34f, -26f, 26f, 34f })
            for (int k = 0; k < 2; k++)
                paint.Box(0, new Vector3(X(6f) + sd * (k == 0 ? -0.6f : 0.6f), 0.045f, cz + 0.6f), Quaternion.Euler(0f, k == 0 ? 40f : -40f, 0f), new Vector3(0.18f, 0.02f, 1.8f));
        // the walkway (raised, pavers) with its yellow kerb, the canopy on steel columns
        float w0 = HaltBayOut, w1 = HaltWalk;
        mk.Box(5, new Vector3(X((w0 + w1) * 0.5f), 0.09f, 0f), flip, new Vector3(w1 - w0, 0.18f, 64f), 0.5f);
        paint.Box(1, new Vector3(X(w0 + 0.12f), 0.19f, 0f), flip, new Vector3(0.25f, 0.02f, 64f));
        mk.Box(3, new Vector3(X((w0 + w1) * 0.5f + 0.5f), 4.3f, 0f), flip, new Vector3(w1 - w0 + 1f, 0.25f, 64f));
        for (float z = -30f; z <= 30.1f; z += 10f)
            foreach (float d in new[] { w0 + 1.2f, w1 - 0.6f }) mk.Post(3, new Vector3(X(d), 0.18f, z), 4.1f, 0.13f, 8);
        // tables and benches under the canopy
        for (float z = -26f; z <= 26f; z += 6.5f)
        {
            if (Mathf.Abs(z) < 4f) continue;
            mk.Box(4, new Vector3(X(w1 - 3.2f), 0.93f, z), flip, new Vector3(1.0f, 0.06f, 1.6f));
            mk.Post(3, new Vector3(X(w1 - 3.2f), 0.18f, z), 0.75f, 0.05f, 6);
            foreach (float o in new[] { -0.85f, 0.85f }) mk.Box(4, new Vector3(X(w1 - 3.2f + o), 0.6f, z), flip, new Vector3(0.35f, 0.06f, 1.6f));
        }
        // the food plaza: walls, the glass front facing the bays with mullions and a door, the roof and its fascia
        float b0 = HaltWalk, b1 = HaltWalk + 16f, bh = 5.4f;
        mk.Box(1, new Vector3(X(b1 - 0.15f), bh * 0.5f, 0f), flip, new Vector3(0.3f, bh, 48f));
        foreach (float zz in new[] { -24f, 24f }) mk.Box(1, new Vector3(X((b0 + b1) * 0.5f), bh * 0.5f, zz), flip, new Vector3(16f, bh, 0.3f));
        mk.Box(2, new Vector3(X(b0 + 0.1f), 2.0f, 0f), flip, new Vector3(0.06f, 4.0f, 47.6f));
        for (float z = -24f; z <= 24.1f; z += 3f) if (Mathf.Abs(z) > 1f) mk.Box(3, new Vector3(X(b0 + 0.06f), 2.0f, z), flip, new Vector3(0.16f, 4.0f, 0.12f));   // (the doors in the middle)
        foreach (float z in new[] { -1.6f, 1.6f }) mk.Box(3, new Vector3(X(b0 + 0.06f), 1.3f, z), flip, new Vector3(0.18f, 2.6f, 0.14f));
        mk.Box(3, new Vector3(X(b0 + 0.06f), 4.05f, 0f), flip, new Vector3(0.18f, 0.12f, 48f));
        mk.Box(1, new Vector3(X(b0 + 0.15f), 4.75f, 0f), flip, new Vector3(0.3f, 1.3f, 48f));                 // the band over the glass
        mk.Box(0, new Vector3(X((b0 + b1) * 0.5f - 0.6f), bh + 0.2f, 0f), flip, new Vector3(17.6f, 0.4f, 49.2f));   // roof slab, its overhang
        mk.Box(1, new Vector3(X((b0 + b1) * 0.5f), bh + 0.8f, 0f), flip, new Vector3(15.4f, 0.8f, 47.4f));          // the parapet round the roof
        for (int k = 0; k < 4; k++) mk.Box(3, new Vector3(X(b1 - 4f - k * 2.6f), bh + 1.6f, -14f + k * 9f), flip, new Vector3(1.6f, 1.2f, 2.4f));   // AC units on the roof
        // the hotel: rooms on four floors over the drivers' rest rooms (a lobby of glass at the foot), continuous glass bands
        // with balconies on the side facing the road, a cladding frame, the name on the roof; and the toilets
        float r0 = b1 + 3f, r1 = r0 + 13f;
        const float floorH = 3.4f; const int floors = 4;
        float hh = floors * floorH;
        mk.Box(1, new Vector3(X((r0 + r1) * 0.5f), hh * 0.5f, 22f), flip, new Vector3(13f, hh, 24f));                 // the block
        mk.Box(0, new Vector3(X((r0 + r1) * 0.5f), hh + 0.2f, 22f), flip, new Vector3(13.6f, 0.4f, 24.6f));          // roof slab
        mk.Box(1, new Vector3(X((r0 + r1) * 0.5f), hh + 0.9f, 22f), flip, new Vector3(13f, 1.0f, 24f));              // parapet
        mk.Box(2, new Vector3(X(r0 - 0.03f), 1.6f, 22f), flip, new Vector3(0.06f, 3.0f, 22f));                       // the lobby glass
        for (int fl = 1; fl < floors; fl++)
        {
            float y0 = fl * floorH;
            mk.Box(2, new Vector3(X(r0 - 0.03f), y0 + 1.7f, 22f), flip, new Vector3(0.06f, 1.9f, 22f));             // the window band
            mk.Box(0, new Vector3(X(r0 - 0.75f), y0 + 0.08f, 22f), flip, new Vector3(1.5f, 0.16f, 22.4f));          // the balcony slab
            mk.Box(2, new Vector3(X(r0 - 1.48f), y0 + 0.65f, 22f), flip, new Vector3(0.04f, 1.0f, 22.4f));          // its glass rail
            for (float z = 11f; z <= 33.1f; z += 3.6f) mk.Box(1, new Vector3(X(r0 - 0.75f), y0 + 0.65f, z), flip, new Vector3(1.5f, 1.1f, 0.12f));   // between rooms
            mk.Box(2, new Vector3(X(r1 + 0.03f), y0 + 1.7f, 22f), flip, new Vector3(0.06f, 1.4f, 22f));             // windows at the back
            foreach (float zz in new[] { 9.97f, 34.03f }) mk.Box(2, new Vector3(X((r0 + r1) * 0.5f), y0 + 1.7f, zz), flip, new Vector3(9f, 1.4f, 0.06f));
        }
        foreach (float zz in new[] { 10f, 34f }) mk.Box(3, new Vector3(X(r0 - 0.15f), hh * 0.5f, zz), flip, new Vector3(0.5f, hh, 0.5f));   // the cladding frame
        mk.Box(3, new Vector3(X(r0 - 0.15f), hh - 0.25f, 22f), flip, new Vector3(0.5f, 0.5f, 24.4f));
        mk.Box(3, new Vector3(X((r0 + r1) * 0.5f), hh + 2.6f, 22f), flip, new Vector3(0.3f, 2.6f, 14f));              // the frame for the name
        mk.Box(1, new Vector3(X(r0 + 3.5f), 1.75f, -22f), flip, new Vector3(7f, 3.5f, 12f));
        mk.Box(0, new Vector3(X(r0 + 3.5f), 3.6f, -22f), flip, new Vector3(7.4f, 0.2f, 12.4f));
        // paths from the walkway round the plaza to the rest rooms and the toilets
        mk.Box(5, new Vector3(X((b1 + r0) * 0.5f), 0.07f, 0f), flip, new Vector3(r0 - b1 + 0.2f, 0.14f, 52f), 0.5f);
        mk.Box(5, new Vector3(X((b0 + b1) * 0.5f), 0.07f, 26.5f), flip, new Vector3(16f, 0.14f, 4.6f), 0.5f);
        mk.Box(5, new Vector3(X((b0 + b1) * 0.5f), 0.07f, -26.5f), flip, new Vector3(16f, 0.14f, 4.6f), 0.5f);
        // car parking behind, lawns and planters
        mk.Box(0, new Vector3(X(r1 + 9f), -0.1f, -24f), flip, new Vector3(18f, 0.26f, 40f), 0.25f);
        for (float z = -42f; z <= -6f; z += 3f) paint.Box(0, new Vector3(X(r1 + 9f), 0.04f, z), flip, new Vector3(5.5f, 0.02f, 0.12f));
        mk.Box(6, new Vector3(X(r1 + 9f), 0.02f, 24f), flip, new Vector3(18f, 0.06f, 40f));
        foreach (float z in new[] { -40f, -32f, 32f, 40f }) { mk.Box(0, new Vector3(X(w1 - 1f), 0.35f, z), flip, new Vector3(1.6f, 0.7f, 1.6f)); mk.Box(6, new Vector3(X(w1 - 1f), 0.72f, z), flip, new Vector3(1.4f, 0.06f, 1.4f)); }
        // tall lamps on the island, their arms over the forecourt (nothing standing in the driveway), and the pylon at the
        // island's entry end facing the oncoming buses
        var heads = new System.Collections.Generic.List<Vector3>();
        foreach (float z in new[] { -22f, -7f, 8f, 23f })
        {
            mk.Post(3, new Vector3(X(2.6f), 0.18f, z), 9f, 0.14f, 8);
            mk.Box(3, new Vector3(X(2.6f) + sd * 1.1f, 9.0f, z), flip, new Vector3(2.2f, 0.12f, 0.3f));
            heads.Add(root.TransformPoint(new Vector3(X(2.6f) + sd * 2.0f, 8.85f, z)));
        }
        mk.Box(1, new Vector3(X(2.6f), 3.3f, -25.6f), flip, new Vector3(2.1f, 6.6f, 0.6f));
        var go = mk.Emit(root, "HaltBody", new[] { a.bridgeConcrete, a.wallCream, a.wire, a.steel, a.wood, a.footpath != null ? a.footpath : a.bridgeConcrete, Lawn(a) }, true, true);
        if (go != null) { go.GetComponent<MeshRenderer>().receiveShadows = true; LampHeads.Attach(go, heads); }
        var pg = paint.Emit(root, "HaltPaint", new[] { a.marking, a.markingYellow != null ? a.markingYellow : a.marking }, false, false);
        // the boards: the name over the glass (facing the bays), the pylon (both faces), the rest rooms, the toilets
        var face = Quaternion.Euler(0f, sd < 0 ? -90f : 90f, 0f);
        Board(ws, root, "halt_fascia_" + (variant % 4), new Vector3(X(b0 - 0.02f), 4.75f, 0f), face, 20f, 3.1f);
        Board(ws, root, "halt_totem", new Vector3(X(2.6f), 3.5f, -25.92f), Quaternion.identity, 1.9f, 5.7f);
        Board(ws, root, "halt_totem", new Vector3(X(2.6f), 3.5f, -25.28f), Quaternion.Euler(0f, 180f, 0f), 1.9f, 5.7f);
        Board(ws, root, "halt_rest", new Vector3(X(r0 - 0.05f), 3.05f, 22f), face, 9f, 1.9f);
        Board(ws, root, "halt_fascia_" + (variant % 4), new Vector3(X((r0 + r1) * 0.5f - 0.2f), 4f * 3.4f + 2.6f, 22f), face, 13.5f, 2.1f);   // the name on the roof
        Board(ws, root, "halt_wc", new Vector3(X(r0 - 0.05f), 2.9f, -22f), face, 5f, 1.05f);
    }

    static Material lawn;
    /// <summary>A mown lawn (the halts' lawns and planters): plain green on the concrete's lit material.</summary>
    static Material Lawn(WorldAssets a)
    {
        if (lawn != null) return lawn;
        lawn = new Material(a.bridgeConcrete) { name = "Halt_Lawn" };
        if (lawn.HasProperty("_BaseMap")) lawn.SetTexture("_BaseMap", null);
        lawn.SetColor("_BaseColor", new Color(0.30f, 0.50f, 0.20f));
        if (lawn.HasProperty("_Smoothness")) lawn.SetFloat("_Smoothness", 0.05f);
        return lawn;
    }

    static void Hoarding(WorldStreamer ws, Transform root, int sd, float e, int variant, int i)
    {
        var a = ws.assets; var g = ws.Geo;
        float x = sd * (e + 9f);
        // stand on the real ground there
        var wp = root.TransformPoint(new Vector3(x, 0f, 0f));
        float ground = ws.Field.Height(wp.x, wp.z, i, Mathf.Abs(x), x) - root.position.y;
        var frame = new GameObject("Frame").transform;
        frame.SetParent(root, false);
        frame.localPosition = new Vector3(x, ground, 0f);
        frame.localRotation = Quaternion.Euler(0f, sd * 22f, 0f);     // turned towards the oncoming traffic
        var mk = new MeshKit(1);
        foreach (float dz in new[] { -4f, 4f }) mk.Box(0, new Vector3(dz, 4.2f, 0.4f), Quaternion.identity, new Vector3(0.35f, 8.4f, 0.35f));
        mk.Box(0, new Vector3(0f, 7.6f, 0.12f), Quaternion.identity, new Vector3(12.4f, 4.4f, 0.2f));                // back panel
        mk.Box(0, new Vector3(0f, 5.3f, -0.4f), Quaternion.identity, new Vector3(12f, 0.12f, 0.8f));                 // walkway
        mk.Emit(frame, "HoardingFrame", new[] { a.steel }, true, true);
        Board(ws, frame, "hoarding_" + (variant % 8), new Vector3(0f, 7.6f, -0.01f), Quaternion.identity, 12f, 4f);
    }

    /// <summary>A picture quad (Art/Signs by name), seen from local -z before the rotation (yaw -90 shows it to +x, +90 to -x).</summary>
    static void Board(WorldStreamer ws, Transform p, string key, Vector3 local, Quaternion rot, float w, float h)
    {
        var m = ws.assets.Sign(key);
        if (m == null) return;
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        CorridorBuilder.Kill(q.GetComponent<Collider>());
        q.name = key;
        q.transform.SetParent(p, false);
        q.transform.localPosition = local;
        q.transform.localRotation = rot;
        q.transform.localScale = new Vector3(w, h, 1f);
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }
}

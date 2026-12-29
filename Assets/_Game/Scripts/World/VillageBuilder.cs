using UnityEngine;

/// <summary>
/// Villages beside the road, at the real places OpenStreetMap names along the route: a murrum lane from the road,
/// single-storey houses painted blue, ochre, pink and white (flat RCC roofs with a black water tank, or Mangalore
/// tiled roofs), a small temple with a saffron flag, a well, haystacks and a cattle shed, and the green name board at
/// the turning. Built with the road chunk that holds the village's turning.
/// </summary>
public static class VillageBuilder
{
    const int CellPx = 256, AtlasPx = 2048, PadPx = 6;

    static Vector4 Cell(int col, int row)
    {
        float u0 = (col * CellPx + PadPx) / (float)AtlasPx, u1 = ((col + 1) * CellPx - PadPx) / (float)AtlasPx;
        float v1 = 1f - (row * CellPx + PadPx) / (float)AtlasPx, v0 = 1f - ((row + 1) * CellPx - PadPx) / (float)AtlasPx;
        return new Vector4(u0, v0, u1, v1);
    }

    public static int HouseCount(VillageSite v) => v.kind == "town" ? 24 : v.kind == "suburb" ? 16 : v.kind == "village" ? 12 : 6;
    public static float Radius(VillageSite v) => 16f + 4.2f * Mathf.Sqrt(HouseCount(v)) * 2f;

    /// <summary>Centre of the village (world), on the ground.</summary>
    public static Vector3 Centre(WorldStreamer ws, VillageSite v, out int idx)
    {
        var g = ws.Geo;
        idx = g.Index(v.s);
        float lat = v.side * (g.outer[idx] + v.off);
        var p = g.Pt(idx, lat, 0f);
        p.y = ws.Field.Height(p.x, p.z, idx, Mathf.Abs(lat), lat);
        return p;
    }

    public static void BuildIn(WorldStreamer ws, Transform parent, float s0, float s1, System.Random rnd)
    {
        foreach (var v in ws.spec.villages)
            if (v.s >= s0 && v.s < s1) Build(ws, parent, v);
    }

    static void Build(WorldStreamer ws, Transform parent, VillageSite v)
    {
        var g = ws.Geo; var a = ws.assets;
        var centre = Centre(ws, v, out int idx);
        var rnd = new System.Random(Mathf.RoundToInt(v.s * 13f) + ws.spec.seed);
        var root = new GameObject("Village_" + v.name).transform;
        root.SetParent(parent, false);
        var fwd = g.Tangent(idx);
        var toRoad = -g.right[idx] * v.side;                 // from the village towards the road
        root.SetPositionAndRotation(centre, Quaternion.LookRotation(fwd));

        // 0 facades atlas, 1 murrum lane, 2 black tank / dark, 3 saffron, 4 hay, 5 tin
        var mk = new MeshKit(6);
        // the lane: from the road edge to the village centre
        var laneStart = g.Pt(idx, v.side * (g.outer[idx] - 0.2f), -0.02f);
        var laneDir = (centre - laneStart); laneDir.y = 0f;
        float laneLen = laneDir.magnitude; laneDir /= Mathf.Max(0.01f, laneLen);
        var laneSide = Vector3.Cross(Vector3.up, laneDir);
        for (float d = 0f; d < laneLen; d += 4f)
        {
            float d1 = Mathf.Min(laneLen, d + 4f);
            Vector3 P(float dd, float x)
            {
                var q = laneStart + laneDir * dd + laneSide * x;
                float lat = v.side * (g.outer[idx] + dd);
                q.y = Mathf.Max(ws.Field.Height(q.x, q.z, idx, g.outer[idx] + dd, lat), dd < 3f ? laneStart.y : -1e6f) + 0.06f;
                return q;
            }
            mk.Quad(1, P(d, -2.6f), P(d, 2.6f), P(d1, 2.6f), P(d1, -2.6f), new Vector2(0f, d / 5f), new Vector2(1f, d1 / 5f));
        }

        // houses on a loose grid on both sides of the lane's end, facing it
        int n = HouseCount(v);
        float spacing = 13f;
        int placed = 0;
        for (int ring = 0; placed < n && ring < 6; ring++)
            for (int k = 0; placed < n && k < 6 + ring * 4; k++)
            {
                float ang = (k / (float)(6 + ring * 4)) * Mathf.PI * 2f + ring * 0.6f;
                float r = 14f + ring * spacing + (float)rnd.NextDouble() * 4f;
                var local = new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                var world = centre + Quaternion.LookRotation(fwd) * local;
                // stay well away from the main road
                ws.road.Project(world, out float hs, out float hl);
                if (Mathf.Abs(hl) < g.outer[g.Index(hs)] + 14f) continue;
                world.y = ws.Field.Height(world.x, world.z, g.Index(hs), Mathf.Abs(hl), hl);
                var face = centre - world; face.y = 0f;
                var rot = Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? -face.normalized : fwd);
                float w = 6f + (float)rnd.NextDouble() * 4f, dpt = 6f + (float)rnd.NextDouble() * 3f, h = 3.1f + (float)rnd.NextDouble() * 0.5f;
                House(mk, world, rot, w, dpt, h, rnd);
                ws.AddCollider(root, world + Vector3.up * h * 0.5f, rot, new Vector3(w, h + 1f, dpt));
                placed++;
            }

        // temple with a shikhara and a saffron flag, beside the lane
        var tpos = centre + laneSide * 9f + laneDir * -6f;
        tpos.y = ws.Field.Height(tpos.x, tpos.z, idx, g.outer[idx] + v.off, v.side * (g.outer[idx] + v.off));
        Temple(mk, tpos, Quaternion.LookRotation(-laneSide));
        // well (round parapet) and haystacks
        var well = centre - laneSide * 8f; well.y = tpos.y;
        mk.m = Matrix4x4.TRS(well, Quaternion.identity, Vector3.one);
        mk.Tube(0, Vector3.zero, Vector3.up * 0.9f, 1.1f, 1.1f, 12, 1f, false);
        mk.m = Matrix4x4.identity;
        for (int k = 0; k < 4; k++)
        {
            var hp = centre + Quaternion.LookRotation(fwd) * new Vector3(((float)rnd.NextDouble() - 0.5f) * 60f, 0f, -30f - (float)rnd.NextDouble() * 15f);
            ws.road.Project(hp, out float s2, out float l2);
            hp.y = ws.Field.Height(hp.x, hp.z, g.Index(s2), Mathf.Abs(l2), l2);
            mk.Tube(4, hp, hp + Vector3.up * 3.2f, 2.2f, 0.15f, 10);
        }
        // cattle shed: tin roof on posts
        var shed = centre + Quaternion.LookRotation(fwd) * new Vector3(-22f, 0f, -8f);
        shed.y = tpos.y;
        mk.Box(5, shed + Vector3.up * 2.5f, Quaternion.LookRotation(fwd) * Quaternion.Euler(6f, 0f, 0f), new Vector3(6f, 0.08f, 4f));
        foreach (var c in new[] { new Vector3(-2.8f, 0f, -1.8f), new Vector3(2.8f, 0f, -1.8f), new Vector3(-2.8f, 0f, 1.8f), new Vector3(2.8f, 0f, 1.8f) })
            mk.Post(2, shed + Quaternion.LookRotation(fwd) * c, 2.4f, 0.08f, 6);

        // everything is in world space: undo the root transform
        var inv = root.worldToLocalMatrix;
        for (int i = 0; i < mk.v.Count; i++) mk.v[i] = inv.MultiplyPoint3x4(mk.v[i]);
        mk.Emit(root, "Houses", new[] { ws.FacadesInstance, a.gravel, a.wire, a.signRed, a.medianGround, a.tin }, true, true);

        // the name board at the turning, facing the traffic coming towards it
        if (v.board >= 0) CorridorBuilder.AtlasBoard(ws, parent, v.s - 25f, v.side, v.board, false);
        else
        {
            var t = new GameObject("VillageName").transform;
            t.SetParent(parent, false);
            var p = g.Pt(g.Index(v.s - 25f), v.side * (g.outer[idx] + 2.2f), 0f);
            t.SetPositionAndRotation(p, Quaternion.LookRotation(fwd));
            CorridorBuilder.Part(t, new Vector3(0f, 2.6f, 0f), new Vector3(2.8f, 0.8f, 0.05f), a.signGreen);
            CorridorBuilder.Part(t, new Vector3(0f, 1.1f, 0f), new Vector3(0.1f, 1.1f, 0.1f), a.post, true);
            CorridorBuilder.Text(t, v.name.ToUpperInvariant(), 0.28f, Color.white, new Vector3(0f, 2.6f, -0.04f));
        }
    }

    static void House(MeshKit mk, Vector3 pos, Quaternion rot, float w, float d, float h, System.Random rnd)
    {
        var house = Cell(rnd.Next(8), 6);
        var wall = Cell(rnd.Next(8), 4);
        var roof = Cell(rnd.Next(8), 5);
        Vector3 P(float x, float y, float z) => pos + rot * new Vector3(x, y, z);
        float hw = w * 0.5f, hd = d * 0.5f;
        var uMin = new Vector2(house.x, house.y); var uMax = new Vector2(house.z, house.w);
        var wMin = new Vector2(wall.x, wall.y); var wMax = new Vector2(wall.z, wall.w);
        // front (+z) with door and windows, the other walls plain
        mk.Quad(0, P(hw, 0f, hd), P(-hw, 0f, hd), P(-hw, h, hd), P(hw, h, hd), uMin, uMax);
        mk.Quad(0, P(-hw, 0f, -hd), P(hw, 0f, -hd), P(hw, h, -hd), P(-hw, h, -hd), wMin, wMax);
        mk.Quad(0, P(-hw, 0f, hd), P(-hw, 0f, -hd), P(-hw, h, -hd), P(-hw, h, hd), wMin, wMax);
        mk.Quad(0, P(hw, 0f, -hd), P(hw, 0f, hd), P(hw, h, hd), P(hw, h, -hd), wMin, wMax);
        // plinth
        mk.Box(1, pos + rot * new Vector3(0f, 0.05f, 0f), rot, new Vector3(w + 0.4f, 0.3f, d + 0.4f));
        var rMin = new Vector2(roof.x, roof.y); var rMax = new Vector2(roof.z, roof.w);
        if (rnd.NextDouble() < 0.55)
        {
            // flat RCC roof with a parapet and a black water tank
            mk.Quad(0, P(-hw, h, -hd), P(hw, h, -hd), P(hw, h, hd), P(-hw, h, hd), wMin, wMax);
            mk.Box(0, P(0f, h + 0.25f, hd), rot, new Vector3(w, 0.5f, 0.15f));
            mk.Box(0, P(0f, h + 0.25f, -hd), rot, new Vector3(w, 0.5f, 0.15f));
            mk.Box(0, P(-hw, h + 0.25f, 0f), rot, new Vector3(0.15f, 0.5f, d));
            mk.Box(0, P(hw, h + 0.25f, 0f), rot, new Vector3(0.15f, 0.5f, d));
            var tank = P(hw - 1.2f, h, -hd + 1.2f);
            mk.Tube(2, tank, tank + Vector3.up * 1.3f, 0.6f, 0.6f, 10);
            if (rnd.NextDouble() < 0.4) mk.Box(0, P(-hw + 1.3f, h + 1.2f, -hd + 1.3f), rot, new Vector3(2.2f, 2.4f, 2.2f));      // stair cabin
        }
        else
        {
            // Mangalore-tiled gable roof
            float ridge = h + 1.6f;
            mk.Quad(0, P(-hw - 0.4f, h - 0.1f, hd + 0.5f), P(hw + 0.4f, h - 0.1f, hd + 0.5f), P(hw + 0.4f, ridge, 0f), P(-hw - 0.4f, ridge, 0f), rMin, rMax);
            mk.Quad(0, P(hw + 0.4f, h - 0.1f, -hd - 0.5f), P(-hw - 0.4f, h - 0.1f, -hd - 0.5f), P(-hw - 0.4f, ridge, 0f), P(hw + 0.4f, ridge, 0f), rMin, rMax);
            mk.Tri(0, P(-hw, h, hd), P(-hw, ridge, 0f), P(-hw, h, -hd));
            mk.Tri(0, P(-hw, h, -hd), P(-hw, ridge, 0f), P(-hw, h, hd));
            mk.Tri(0, P(hw, h, -hd), P(hw, ridge, 0f), P(hw, h, hd));
            mk.Tri(0, P(hw, h, hd), P(hw, ridge, 0f), P(hw, h, -hd));
        }
    }

    static void Temple(MeshKit mk, Vector3 pos, Quaternion rot)
    {
        var sp = Cell(0, 7);
        var uMin = new Vector2(sp.x, sp.y); var uMax = new Vector2(sp.z, sp.w);
        Vector3 P(float x, float y, float z) => pos + rot * new Vector3(x, y, z);
        mk.Box(0, P(0f, 0.3f, 0f), rot, new Vector3(5f, 0.6f, 5f));
        mk.Box(0, P(0f, 2.0f, 0f), rot, new Vector3(3.6f, 2.8f, 3.6f));
        mk.Quad(0, P(1.8f, 0.6f, 1.81f), P(-1.8f, 0.6f, 1.81f), P(-1.8f, 3.4f, 1.81f), P(1.8f, 3.4f, 1.81f), uMin, uMax);
        // shikhara: stacked, narrowing tiers and a pointed top
        for (int k = 0; k < 4; k++)
        {
            float s = 3.2f - k * 0.65f;
            mk.Box(0, P(0f, 3.6f + k * 0.75f, 0f), rot, new Vector3(s, 0.75f, s));
        }
        mk.Tube(0, P(0f, 6.3f, 0f), P(0f, 7.6f, 0f), 0.55f, 0.02f, 8);
        mk.Beam(2, P(0f, 7.2f, 0f), P(0f, 9.4f, 0f), 0.05f);
        mk.Tri(3, P(0f, 9.4f, 0f), P(0f, 8.7f, 0f), P(0.01f, 9.05f, 1.1f));
        mk.Tri(3, P(0f, 8.7f, 0f), P(0f, 9.4f, 0f), P(0.01f, 9.05f, 1.1f));
    }
}

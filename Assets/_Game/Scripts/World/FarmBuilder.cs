using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The farms beside the road for one chunk, in 3D (the crops themselves are the terrain's instanced plants):
///   fences       bamboo posts with two wires along the road side of a field
///   farmsteads   one or two mud huts with thatch or tin roofs, a haystack, a bullock cart, a few cattle
///   wells        an open well with a stone parapet and a pulley frame
///   scarecrows   in the green fields
///   cattle       small herds grazing on the stubble and the open land
/// Only on farmland (TerrainField zone 1) away from the towns, villages, stops, rivers and the road's paved area; everything
/// the bus can reach is solid.
/// </summary>
public static class FarmBuilder
{
    public static void Build(WorldStreamer ws, Transform parent, int from, int to, System.Random rnd)
    {
        var g = ws.Geo; var spec = ws.spec; var f = ws.Field; var a = ws.assets;
        if (a.hay == null) return;                                       // a scene built before farms existed
        var mk = new MeshKit(9);   // 0 mud wall, 1 thatch, 2 tin, 3 wood, 4 hay, 5 cow white, 6 cow brown, 7 dark (doors, wire), 8 stone
        var mats = new[] { a.mud, a.thatch, a.tin, a.wood, a.hay, a.cowWhite, a.cowBrown, a.wire, a.parapet != null ? a.stone : a.bridgeConcrete };
        float s0 = g.cum[from], s1 = g.cum[to];
        for (float s = Mathf.Ceil(s0 / 40f) * 40f; s < s1; s += 40f)
            foreach (int side in new[] { -1, 1 })
            {
                double r = rnd.NextDouble();
                if (spec.InCity(s) || spec.BridgeAt(s, 60f) != null || spec.OverRampAt(s, 30f) != null || spec.MidFlyoverAt(s, 200f) != null || spec.InTunnel(s, 300f)) continue;
                int i = g.Index(s);
                // fences: a run along the field next to the road
                if (r < 0.22) Fence(ws, mk, s, side, 10f + (float)rnd.NextDouble() * 4f, 30f + (float)rnd.NextDouble() * 50f, s1);
                else if (r < 0.30) Farmstead(ws, mk, s, side, 32f + (float)rnd.NextDouble() * 50f, rnd);
                else if (r < 0.34) Well(ws, mk, s, side, 22f + (float)rnd.NextDouble() * 40f);
                else if (r < 0.42) Herd(ws, mk, s, side, 25f + (float)rnd.NextDouble() * 70f, rnd);
                else if (r < 0.48) Scarecrow(ws, mk, s, side, 18f + (float)rnd.NextDouble() * 60f);
            }
        mk.Emit(parent, "Farms", mats, true, true);
    }

    /// <summary>The ground point `off` metres beyond the road's paved edge at s on `side`, if it is open farmland; else null.</summary>
    static Vector3? Spot(WorldStreamer ws, float s, int side, float off, float clearance, bool farmOnly = true)
    {
        var g = ws.Geo; var f = ws.Field;
        int i = g.Index(s);
        float lat = side * (f.PavedHalf(i, side) + off);
        var p = g.Pt(i, lat, 0f);
        f.Refine(p.x, p.z, i, out int id, out float d, out float l);
        if (f.Blocked(p.x, p.z, id, d, clearance) || ws.NearVillageHouses(p.x, p.z)) return null;
        if (farmOnly && f.ZoneAt(g.cum[id], l, p.x, p.z) != 1) return null;
        p.y = f.Height(p.x, p.z, id, d, l);
        return p;
    }

    static Quaternion Along(WorldStreamer ws, float s, float extraYaw = 0f) => ws.Geo.Rot(ws.Geo.Index(s)) * Quaternion.Euler(0f, extraYaw, 0f);

    static void Fence(WorldStreamer ws, MeshKit mk, float s, int side, float off, float length, float sMax)
    {
        Vector3? last = null;
        for (float t = 0f; t <= length && s + t < sMax; t += 2.6f)
        {
            var p = Spot(ws, s + t, side, off, 2f);
            if (p == null) { last = null; continue; }
            mk.Post(3, p.Value + Vector3.down * 0.2f, 1.35f, 0.045f, 5);
            if (last != null)
                foreach (float hgt in new[] { 0.55f, 1.0f })
                    mk.Beam(7, last.Value + Vector3.up * hgt, p.Value + Vector3.up * hgt, 0.012f);
            last = p;
        }
    }

    static void Farmstead(WorldStreamer ws, MeshKit mk, float s, int side, float off, System.Random rnd)
    {
        var p = Spot(ws, s, side, off, 8f);
        if (p == null) return;
        var rot = Along(ws, s, (float)rnd.NextDouble() * 30f - 15f);
        Hut(mk, p.Value, rot, rnd.NextDouble() < 0.6);
        if (rnd.NextDouble() < 0.5) Hut(mk, p.Value + rot * new Vector3(side * 6.5f, -0.05f, 4.5f), rot * Quaternion.Euler(0f, 90f, 0f), rnd.NextDouble() < 0.5);
        Haystack(mk, p.Value + rot * new Vector3(-side * 5.5f, 0f, -3f), 1.4f + (float)rnd.NextDouble() * 0.5f);
        Cart(mk, p.Value + rot * new Vector3(side * 1.5f, 0f, -6.5f), rot * Quaternion.Euler(0f, 70f, 0f));
        for (int k = 0; k < 2; k++) Cow(mk, p.Value + rot * new Vector3(-side * (3f + k * 2.5f), 0f, 5f + k), rot * Quaternion.Euler(0f, 40f + k * 70f, 0f), rnd.NextDouble() < 0.6);
    }

    static void Hut(MeshKit mk, Vector3 p, Quaternion rot, bool thatch)
    {
        const float w = 4.2f, d = 3.4f, h = 2.3f;
        mk.Box(0, p + rot * new Vector3(0f, h * 0.5f - 0.1f, 0f), rot, new Vector3(w, h, d), 0.5f);
        mk.Box(7, p + rot * new Vector3(0f, 0.95f, -d * 0.5f - 0.02f), rot, new Vector3(0.9f, 1.8f, 0.05f));            // door
        // a pitched roof overhanging the walls
        float rw = w * 0.5f + 0.5f, rd = d * 0.5f + 0.55f, ridge = h + 1.3f;
        Vector3 P(float x, float y, float z) => p + rot * new Vector3(x, y, z);
        int sub = thatch ? 1 : 2;
        mk.Quad(sub, P(-rw, h - 0.1f, -rd), P(rw, h - 0.1f, -rd), P(rw, ridge, 0f), P(-rw, ridge, 0f), Vector2.zero, new Vector2(2f, 1f));
        mk.Quad(sub, P(rw, h - 0.1f, rd), P(-rw, h - 0.1f, rd), P(-rw, ridge, 0f), P(rw, ridge, 0f), Vector2.zero, new Vector2(2f, 1f));
        mk.Tri(0, P(-w * 0.5f, h - 0.1f, -d * 0.5f), P(-w * 0.5f, ridge - 0.15f, 0f), P(-w * 0.5f, h - 0.1f, d * 0.5f));
        mk.Tri(0, P(w * 0.5f, h - 0.1f, d * 0.5f), P(w * 0.5f, ridge - 0.15f, 0f), P(w * 0.5f, h - 0.1f, -d * 0.5f));
    }

    static void Haystack(MeshKit mk, Vector3 p, float r)
    {
        mk.Tube(4, p + Vector3.down * 0.1f, p + Vector3.up * r * 1.5f, r, r * 0.25f, 10);
        mk.Tube(4, p + Vector3.up * r * 1.5f, p + Vector3.up * r * 1.9f, r * 0.25f, 0.05f, 8);
    }

    static void Cart(MeshKit mk, Vector3 p, Quaternion rot)
    {
        mk.Box(3, p + rot * new Vector3(0f, 0.95f, 0f), rot, new Vector3(1.4f, 0.12f, 2.4f));
        foreach (float x in new[] { -0.8f, 0.8f })
        {
            var c = p + rot * new Vector3(x, 0.75f, -0.1f);
            mk.Tube(3, c - rot * Vector3.right * 0.06f, c + rot * Vector3.right * 0.06f, 0.75f, 0.75f, 14);
        }
        mk.Beam(3, p + rot * new Vector3(0f, 0.95f, 1.2f), p + rot * new Vector3(0f, 0.75f, 3.4f), 0.1f);               // shaft
        mk.Beam(3, p + rot * new Vector3(-0.9f, 0.8f, 3.3f), p + rot * new Vector3(0.9f, 0.8f, 3.3f), 0.09f);             // yoke
        foreach (float x in new[] { -0.65f, 0.65f }) mk.Beam(3, p + rot * new Vector3(x, 1.0f, -1.2f), p + rot * new Vector3(x, 1.0f, 1.2f), 0.06f, 0.35f);   // side rails
    }

    static void Cow(MeshKit mk, Vector3 p, Quaternion rot, bool white)
    {
        int sub = white ? 5 : 6;
        var body = p + Vector3.up * 1.0f;
        mk.Tube(sub, body - rot * Vector3.forward * 0.8f, body + rot * Vector3.forward * 0.8f, 0.36f, 0.33f, 8);
        foreach (float x in new[] { -0.2f, 0.2f })
            foreach (float z in new[] { -0.6f, 0.6f })
                mk.Post(sub, p + rot * new Vector3(x, 0f, z), 0.85f, 0.07f, 5);
        var head = body + rot * new Vector3(0f, 0.25f, 1.05f);
        mk.Box(sub, head, rot * Quaternion.Euler(25f, 0f, 0f), new Vector3(0.28f, 0.34f, 0.5f));
        mk.Box(sub, body + rot * new Vector3(0f, 0.32f, 0.55f), rot, new Vector3(0.3f, 0.22f, 0.3f));                    // the hump of desi cattle
        foreach (float x in new[] { -1f, 1f }) mk.Beam(7, head + rot * new Vector3(x * 0.1f, 0.2f, -0.05f), head + rot * new Vector3(x * 0.25f, 0.42f, -0.12f), 0.035f);   // horns
        mk.Beam(sub, body - rot * Vector3.forward * 0.8f, body - rot * Vector3.forward * 0.95f + Vector3.down * 0.6f, 0.04f);                                  // tail
    }

    static void Herd(WorldStreamer ws, MeshKit mk, float s, int side, float off, System.Random rnd)
    {
        int n = 2 + rnd.Next(4);
        for (int k = 0; k < n; k++)
        {
            var p = Spot(ws, s + (float)rnd.NextDouble() * 14f, side, off + (float)rnd.NextDouble() * 10f, 4f, false);
            if (p == null) continue;
            if (ws.Field.ZoneAt(ws.Geo.cum[ws.Geo.Index(s)], side, p.Value.x, p.Value.z) == 2) continue;   // not inside the forest
            Cow(mk, p.Value, Along(ws, s, (float)rnd.NextDouble() * 360f), rnd.NextDouble() < 0.65);
        }
    }

    static void Well(WorldStreamer ws, MeshKit mk, float s, int side, float off)
    {
        var p = Spot(ws, s, side, off, 5f);
        if (p == null) return;
        var c = p.Value;
        mk.Tube(8, c + Vector3.down * 0.2f, c + Vector3.up * 0.85f, 1.25f, 1.25f, 14);
        mk.Tube(7, c + Vector3.up * 0.3f, c + Vector3.up * 0.86f, 1.05f, 1.05f, 14, 1f, false);                          // the dark inside
        foreach (float x in new[] { -1.1f, 1.1f }) mk.Post(3, c + new Vector3(x, 0.8f, 0f), 1.6f, 0.07f, 6);
        mk.Beam(3, c + new Vector3(-1.2f, 2.35f, 0f), c + new Vector3(1.2f, 2.35f, 0f), 0.09f);
        mk.Tube(3, c + new Vector3(-0.2f, 2.2f, 0f), c + new Vector3(0.2f, 2.2f, 0f), 0.16f, 0.16f, 10);                 // pulley
    }

    static void Scarecrow(WorldStreamer ws, MeshKit mk, float s, int side, float off)
    {
        var p = Spot(ws, s, side, off, 3f);
        if (p == null) return;
        var c = p.Value;
        var rot = Along(ws, s, 90f);
        mk.Post(3, c, 2.2f, 0.04f, 5);
        mk.Beam(3, c + rot * new Vector3(-0.8f, 1.65f, 0f), c + rot * new Vector3(0.8f, 1.65f, 0f), 0.04f);
        mk.Box(1, c + Vector3.up * 1.4f, rot, new Vector3(0.7f, 0.7f, 0.25f));                                            // straw shirt
        mk.Box(5, c + Vector3.up * 2.0f, rot, new Vector3(0.3f, 0.32f, 0.3f));                                            // white cloth head
        mk.Box(7, c + Vector3.up * 2.2f, rot, new Vector3(0.45f, 0.06f, 0.45f));                                          // hat
    }
}

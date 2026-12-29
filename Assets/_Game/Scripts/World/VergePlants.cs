using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The ground cover along the open road, as the open-world games grow it: photoscanned grass clumps, weeds and wild
/// flowers at the edge of the verge, shrubs, dry scrub, stones and the odd basalt rock and tree stump further out towards
/// the fields (Poly Haven CC0 models, brought to a phone's budget by VergeImport into Resources/Vegetation/Verge).
/// Drawn with GPU instancing within about 110 m of the camera (70 m on Medium, none on Low), placed by a hash of the
/// place so it is the same every drive; none in the towns, on bridges and in tunnels, at roundabouts, on the builders'
/// pads, in rivers, or on the paving; thicker by woods and fields, thinner by villages.
/// </summary>
public class VergePlants : MonoBehaviour
{
    class Proto { public Mesh mesh; public Material[] mats; public int kind; public float h0, h1; public readonly List<Matrix4x4> at = new List<Matrix4x4>(); }

    readonly List<Proto> protos = new List<Proto>();
    readonly List<Proto>[] byKind = { new List<Proto>(), new List<Proto>(), new List<Proto>(), new List<Proto>(), new List<Proto>() };
    WorldStreamer ws;
    Vector3 lastBuild = new Vector3(1e9f, 0f, 0f);
    GameSettings.Preset builtFor = (GameSettings.Preset)(-1);
    static readonly Matrix4x4[] batch = new Matrix4x4[1023];
    int logs;

    void Start()
    {
        ws = FindAnyObjectByType<WorldStreamer>();
        foreach (var info in Resources.LoadAll<VergePlantInfo>("Vegetation/Verge"))
        {
            var mf = info.GetComponent<MeshFilter>(); var mr = info.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null) continue;
            var p = new Proto { mesh = mf.sharedMesh, mats = mr.sharedMaterials, kind = Mathf.Clamp(info.kind, 0, 4), h0 = info.h0, h1 = info.h1 };
            foreach (var m in p.mats) if (m != null) m.enableInstancing = true;
            protos.Add(p); byKind[p.kind].Add(p);
        }
        if (protos.Count == 0 || ws == null) enabled = false;
    }

    void Update()
    {
        var cam = Camera.main;
        if (cam == null || ws == null || ws.Geo == null || ws.Field == null) return;
        var c = cam.transform.position;
        if ((c - lastBuild).sqrMagnitude > 12f * 12f || builtFor != GameSettings.Graphics) Rebuild(c);
        bool shadows = GameSettings.AtLeastHigh;
        foreach (var p in protos)
        {
            if (p.at.Count == 0) continue;
            for (int sub = 0; sub < p.mesh.subMeshCount && sub < p.mats.Length; sub++)
            {
                var rp = new RenderParams(p.mats[sub])
                {
                    shadowCastingMode = shadows && p.kind != 2 ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true,
                    worldBounds = new Bounds(lastBuild, Vector3.one * 400f),
                };
                for (int i = 0; i < p.at.Count; i += batch.Length)
                {
                    int n = Mathf.Min(batch.Length, p.at.Count - i);
                    p.at.CopyTo(i, batch, 0, n);
                    Graphics.RenderMeshInstanced(rp, p.mesh, sub, batch, n);
                }
            }
        }
    }

    static float Hash(float a, float b) => Mathf.Abs(Mathf.Sin(a * 12.9898f + b * 78.233f) * 43758.5453f) % 1f;

    void Rebuild(Vector3 c)
    {
        lastBuild = c; builtFor = GameSettings.Graphics;
        foreach (var p in protos) p.at.Clear();
        var g = ws.Geo; var spec = ws.spec; var field = ws.Field;
        // High: 110 m and thick; Medium: 70 m; Low (the phone's fallback): a short, sparse band still - the verge is never bare
        float range = GameSettings.Graphics == GameSettings.Preset.Ultra ? 130f : GameSettings.Graphics == GameSettings.Preset.High ? 100f : GameSettings.Graphics == GameSettings.Preset.Medium ? 70f : 45f;
        float density = GameSettings.AtLeastHigh ? 1f : GameSettings.Graphics == GameSettings.Preset.Medium ? 0.6f : 0.35f;
        ws.road.Project(c, out float s0, out _);
        const float Slot = 2.5f;
        int nCity = 0, nSkip = 0, nZero = 0, nBlocked = 0;
        var why = new int[7];
        for (float s = Mathf.Floor((s0 - range) / Slot) * Slot; s <= s0 + range; s += Slot)
        {
            if (s < 30f || s > g.Length - 30f) continue;
            if (spec.InCity(s)) { nCity++; continue; }
            if (spec.BridgeAt(s, 8f) != null || spec.InTunnel(s, 10f) || spec.RoundaboutAt(s, 12f) >= 0) { nSkip++; continue; }
            int idx = g.Index(s);
            foreach (int side in new[] { -1, 1 })
            {
                // how much grows here: the land use beside the road (woods and scrub more, villages less, water none)
                int zi = Mathf.Clamp(Mathf.FloorToInt(s / Mathf.Max(1f, spec.zoneStep)), 0, int.MaxValue);
                var zones = side < 0 ? spec.zoneL : spec.zoneR;
                int zone = zones != null && zi < zones.Length ? zones[zi] : 0;
                float rich = zone == 5 ? 0f : zone == 2 ? 1.5f : zone == 4 ? 0.5f : zone == 3 ? 1.2f : 1f;
                int count = Mathf.FloorToInt(Hash(s, side * 3.1f) * 3.2f * rich * density);
                if (count == 0) nZero++;
                for (int k = 0; k < count; k++)
                {
                    float h1 = Hash(s + k * 1.7f, side * 7.3f), h2 = Hash(s * 1.3f + k, side * 11.1f), h3 = Hash(s * 0.7f - k, side * 5.9f);
                    float edge = g.outer[idx] + 0.7f;
                    float across = edge + Mathf.Pow(h1, 1.6f) * 11f;            // most at the verge's edge, fewer further out
                    float along = s + (h2 - 0.5f) * Slot;
                    int i = g.Index(along);
                    var pos = g.Pt(i, side * across, 0f);
                    int bw = field.BlockedWhy(pos.x, pos.z, i, across, 0.5f);
                    if (bw != 0) { nBlocked++; why[bw]++; continue; }
                    pos.y = field.Height(pos.x, pos.z, i, across, side * across) - 0.04f;
                    // what grows: grass, weeds and wild flowers by the road; shrubs and scrub further; a stone or a rock now and then
                    int kind;
                    float pick = h3;
                    if (across < edge + 2.5f) kind = pick < 0.5f ? 2 : pick < 0.9f ? 1 : 4;
                    else kind = pick < 0.35f ? 0 : pick < 0.6f ? 2 : pick < 0.82f ? 1 : pick < 0.92f ? 4 : 3;
                    var list = byKind[kind].Count > 0 ? byKind[kind] : protos;
                    var p = list[Mathf.Min(list.Count - 1, Mathf.FloorToInt(Hash(along, k * 2.3f) * list.Count))];
                    float h = Mathf.Lerp(p.h0, p.h1, Hash(along * 0.37f, k + side));
                    var rot = Quaternion.Euler((h2 - 0.5f) * 8f, h1 * 360f, (h3 - 0.5f) * 8f);
                    p.at.Add(Matrix4x4.TRS(pos, rot, Vector3.one * h));
                }
            }
        }
        if (logs < 4)
        {
            logs++; int total = 0; foreach (var q in protos) total += q.at.Count;
            Debug.Log($"VERGEPLANTS: {total} plants round s={s0:0} ({protos.Count} kinds, {GameSettings.Graphics}); skipped slots: town {nCity}, bridge/tunnel/roundabout {nSkip}, none by hash {nZero}, blocked {nBlocked} (paved {why[1]}, service {why[2]}, river {why[3]}, crossing {why[4]}, pad {why[5]}, clear {why[6]})");
        }
    }
}

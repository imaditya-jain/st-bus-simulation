using System.Collections.Generic;
using UnityEngine;

/// <summary>Lamp heads of a streamed road chunk (flyovers, median gaps, stops, pumps), in this object's local space.</summary>
public class LampHeads : MonoBehaviour
{
    public Vector3[] heads = new Vector3[0];
    public static readonly HashSet<LampHeads> Live = new HashSet<LampHeads>();
    void OnEnable() { Live.Add(this); }
    void OnDisable() { Live.Remove(this); }

    public static void Attach(GameObject go, List<Vector3> worldHeads)
    {
        if (go == null || worldHeads.Count == 0) return;
        var lh = go.AddComponent<LampHeads>();
        lh.heads = worldHeads.ConvertAll(p => go.transform.InverseTransformPoint(p)).ToArray();
    }
}

/// <summary>
/// Street lighting at night that a phone can afford: the six lamps nearest the camera get a real down-light (warm sodium
/// in the towns, white LED on the highways), and every lamp within 160 m paints a soft pool of light on the road under it
/// (one additive mesh). Lamps register themselves (LampHeads on streamed chunks); the towns' and stands' lamp heads built
/// into the scene are found by their material. Off by day (DayNight.LampsOn).
/// </summary>
public class StreetLightPool : MonoBehaviour
{
    const int RealLights = 6;
    const float PoolRange = 160f, PoolRadius = 8.5f;

    readonly List<Vector3> sceneHeads = new List<Vector3>();
    readonly List<(Vector3 head, Vector3 ground)> candidates = new List<(Vector3, Vector3)>();
    readonly Dictionary<Vector3, Vector3> groundCache = new Dictionary<Vector3, Vector3>();
    readonly Light[] lights = new Light[RealLights];
    Mesh poolMesh; Material poolMat; GameObject poolGo;
    float timer;
    static StreetLightPool instance;

    /// <summary>The lamps nearest the camera, nearest first (xyz the head, w 1 near .. 0 at `far` metres), for the glow round
    /// them in the air and the insects in their light. Returns how many it filled in.</summary>
    public static int Near(Vector4[] into, float near, float far)
    {
        var cam = Camera.main;
        if (instance == null || cam == null) return 0;
        int n = Mathf.Min(into.Length, instance.candidates.Count);
        for (int i = 0; i < n; i++)
        {
            var h = instance.candidates[i].head;
            into[i] = new Vector4(h.x, h.y, h.z, Mathf.InverseLerp(far, near, Vector3.Distance(h, cam.transform.position)));
        }
        return n;
    }

    void Awake() { instance = this; }

    void Start()
    {
        for (int i = 0; i < RealLights; i++)
        {
            var go = new GameObject("StreetLight_" + i);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot; l.spotAngle = 125f; l.innerSpotAngle = 60f; l.range = 17f; l.intensity = 0f;
            l.color = new Color(1f, 0.83f, 0.58f); l.shadows = LightShadows.None; l.renderMode = LightRenderMode.ForcePixel;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            l.enabled = false;
            lights[i] = l;
        }
        // lamp heads built into the scene (town streets, stands, the village stops). A town's heads are built four to a
        // mesh: each lamp is found as its own cluster of the mesh's vertices (the renderer's middle had stood for all four,
        // so the pools lay between lamps, mid-road or under it); a lone head is its renderer's middle
        foreach (var r in FindObjectsByType<MeshRenderer>())
        {
            var m = r.sharedMaterial;
            if (m == null || r.sharedMaterials.Length != 1) continue;
            if (!m.name.StartsWith("StreetLamp") && !m.name.StartsWith("Stand_Lamp")) continue;
            if (r.GetComponent<LampHeads>() != null) continue;                 // registered head by head (LampHeads)
            var mf = r.GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : null;
            if (r.bounds.size.magnitude > 3f && mesh != null && mesh.isReadable) Clusters(mesh, r.transform, sceneHeads);
            else sceneHeads.Add(r.bounds.center);
        }
        var ws = FindAnyObjectByType<WorldStreamer>();
        poolMat = ws != null ? ws.assets.lampPool : null;
        if (poolMat != null)
        {
            poolGo = new GameObject("LampPools");
            poolGo.transform.SetParent(transform, false);
            poolMesh = new Mesh { name = "LampPools" };
            poolMesh.MarkDynamic();
            poolGo.AddComponent<MeshFilter>().sharedMesh = poolMesh;
            var mr = poolGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = poolMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        }
    }

    /// <summary>The middles of the separate lamp heads in one mesh: vertices within 1.5 m of a head's first vertex.</summary>
    static void Clusters(Mesh mesh, Transform t, List<Vector3> into)
    {
        var verts = mesh.vertices;
        var sums = new List<Vector3>(); var counts = new List<int>(); var firsts = new List<Vector3>();
        foreach (var lv in verts)
        {
            var p = t.TransformPoint(lv);
            int k = -1;
            for (int i = 0; i < firsts.Count; i++) if ((firsts[i] - p).sqrMagnitude < 2.25f) { k = i; break; }
            if (k < 0) { firsts.Add(p); sums.Add(p); counts.Add(1); }
            else { sums[k] += p; counts[k]++; }
        }
        for (int i = 0; i < sums.Count; i++) into.Add(sums[i] / counts[i]);
    }

    readonly RaycastHit[] groundHits = new RaycastHit[8];

    Vector3 Ground(Vector3 head)
    {
        if (groundCache.TryGetValue(head, out var g)) return g;
        // the highest surface at least 3 m under the head (not the lamp's own arm or a vehicle passing under it)
        g = head + Vector3.down * 8.5f;
        float best = float.NegativeInfinity;
        int n = Physics.RaycastNonAlloc(head + Vector3.down * 0.5f, Vector3.down, groundHits, 30f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = groundHits[i];
            if (h.rigidbody != null || h.point.y > head.y - 3f) continue;
            if (h.point.y > best) { best = h.point.y; g = h.point; }
        }
        if (groundCache.Count > 4000) groundCache.Clear();
        groundCache[head] = g;
        return g;
    }

    void Update()
    {
        bool on = DayNight.LampsOn;
        var cam = Camera.main;
        if (!on || cam == null)
        {
            foreach (var l in lights) if (l.enabled) l.enabled = false;
            if (poolGo != null && poolGo.activeSelf) poolGo.SetActive(false);
            return;
        }
        if (poolGo != null && !poolGo.activeSelf) poolGo.SetActive(true);
        // smooth hand-over between lamps
        // (30, was 55: a bus roof 3-4 m under a lamp had burnt white; the street's own glow is the pool's)
        foreach (var l in lights) if (l.enabled) l.intensity = Mathf.MoveTowards(l.intensity, 30f * Gfx.Lamp, 70f * Gfx.Lamp * Time.deltaTime);   // fade in after a hand-over
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = 0.35f;

        var c = cam.transform.position;
        candidates.Clear();
        void Consider(Vector3 head)
        {
            if ((head - c).sqrMagnitude > PoolRange * PoolRange) return;
            candidates.Add((head, Ground(head)));
        }
        foreach (var h in sceneHeads) Consider(h);
        foreach (var lh in LampHeads.Live) foreach (var p in lh.heads) Consider(lh.transform.TransformPoint(p));
        candidates.Sort((a, b) => (a.head - c).sqrMagnitude.CompareTo((b.head - c).sqrMagnitude));

        for (int i = 0; i < RealLights; i++)
        {
            var l = lights[i];
            if (i < candidates.Count)
            {
                var target = candidates[i].head + Vector3.down * 0.3f;
                if ((l.transform.position - target).sqrMagnitude > 0.25f) { l.transform.position = target; l.intensity = 0f; }
                l.enabled = true;
            }
            else if (l.enabled) l.enabled = false;
        }
        if (poolMesh != null) BuildPools();
    }

    readonly List<Vector3> v = new List<Vector3>(); readonly List<Vector2> uv = new List<Vector2>(); readonly List<int> tri = new List<int>();
    readonly List<Color32> col = new List<Color32>();
    // the pool's brightness (vertex colour: URP's particle shader multiplies by it - the pools had had no colours and had
    // drawn nothing on the road, in the editor and on the phone)
    static readonly Color32 PoolTint = new Color32(255, 235, 205, 150);

    void BuildPools()
    {
        v.Clear(); uv.Clear(); tri.Clear(); col.Clear();
        foreach (var (_, g) in candidates)
        {
            int k = v.Count;
            var p = g + Vector3.up * 0.06f;
            v.Add(p + new Vector3(-PoolRadius, 0f, -PoolRadius)); v.Add(p + new Vector3(PoolRadius, 0f, -PoolRadius));
            v.Add(p + new Vector3(PoolRadius, 0f, PoolRadius)); v.Add(p + new Vector3(-PoolRadius, 0f, PoolRadius));
            uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(0f, 1f));
            col.Add(PoolTint); col.Add(PoolTint); col.Add(PoolTint); col.Add(PoolTint);
            tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); tri.Add(k); tri.Add(k + 3); tri.Add(k + 2);
        }
        poolMesh.Clear();
        poolMesh.SetVertices(v); poolMesh.SetUVs(0, uv); poolMesh.SetColors(col); poolMesh.SetTriangles(tri, 0);
        poolMesh.RecalculateBounds();
    }
}

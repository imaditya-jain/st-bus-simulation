using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

/// <summary>
/// Streams the open-road world around the bus: terrain tiles (512 m) within about a kilometre and road chunks (200 m)
/// within 900 m are built a few milliseconds per frame, nearest first, a little ahead of the bus in the direction it is
/// moving, and dropped (with their meshes and terrain data) once they are well behind. So a route can be tens of
/// kilometres long without a huge scene or a huge download, and the phone only holds what is near.
/// Everything is rebuilt from WorldSpec (saved by RoadBuilder) and the same seed, so it always comes back the same.
/// The area around the start is built before the first frame.
/// </summary>
[DefaultExecutionOrder(-500)]
public class WorldStreamer : MonoBehaviour
{
    public static WorldStreamer Instance { get; private set; }

    public WorldSpec spec = new WorldSpec();
    public WorldAssets assets = new WorldAssets();
    public RoadPath road;
    public Material terrainMaterial;
    public GameObject parkedTruck, roadRoller;

    [Header("Streaming")]
    public float terrainRadius = 1150f;
    public float chunkRadius = 950f;
    public float frameBudgetMs = 5f;

    public RoadGeo Geo { get; private set; }
    public TerrainField Field { get; private set; }
    public Transform TileRoot { get; private set; }
    public Transform ChunkRoot { get; private set; }
    public Material FacadesInstance { get; private set; }
    public Material LampInstance { get; private set; }
    /// <summary>True once everything around the start has been built.</summary>
    public bool Ready { get; private set; }
    public int LoadedTiles => tiles.Count;
    public int LoadedChunks => chunks.Count;

    readonly Dictionary<long, GameObject> tiles = new Dictionary<long, GameObject>();
    readonly Dictionary<int, GameObject> chunks = new Dictionary<int, GameObject>();
    readonly HashSet<long> tileWanted = new HashSet<long>();
    readonly HashSet<int> chunkWanted = new HashSet<int>();
    readonly List<long> tileQueue = new List<long>();
    readonly List<int> chunkQueue = new List<int>();
    IEnumerator tileJob;
    long tileJobKey;
    TileBuilder.Result tileJobResult;
    IEnumerator chunkJob;
    int chunkJobIndex;
    CorridorBuilder.ChunkResult chunkJobResult;
    double streamAvg;
    float lastHitchLog = -10f;
    /// <summary>The slowest single streaming step (ms) and the steps over 12 ms (a dropped frame at 60 fps) since the
    /// perf log last read them.</summary>
    public static double WorstStepMs;
    public static int Hitches;
    /// <summary>The same, never cleared by the perf overlay (STREAMTEST's own totals).</summary>
    public static double TotalWorstMs;
    public static int TotalHitches;
    Vector3[] villageCentres = new Vector3[0];
    float[] villageRadius = new float[0];
    Transform focus;
    Rigidbody focusBody;
    float planTimer;
    int chunkCount;
    float lastGlow = -1f; bool lastLamps;

    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
    static void Unkey(long k, out int x, out int z) { x = (int)(k >> 32); z = (int)(k & 0xffffffff); }

    // ------------------------------------------------------------------ setup

    void Awake()
    {
        Instance = this;
        var sw = Stopwatch.StartNew();
        if (!Init()) return;
        BuildNow(FocusPosition(), 620f, 600f);               // the rest streams in during the first seconds of the trip
        Ready = true;
        UnityEngine.Debug.Log($"WorldStreamer: start area built in {sw.ElapsedMilliseconds} ms ({tiles.Count} terrain tiles, {chunks.Count} road chunks)");
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    /// <summary>Prepares the geometry and indexes (also used by the editor to preview).</summary>
    public bool Init()
    {
        if (road == null) road = GetComponent<RoadPath>() ?? FindAnyObjectByType<RoadPath>();
        if (road == null || road.points == null || road.points.Length < 2) { UnityEngine.Debug.LogError("WorldStreamer: no road"); return false; }
        if (road.carriage == null || road.carriage.Length != road.points.Length) { UnityEngine.Debug.LogError("WorldStreamer: road has no cross-section (rebuild the route)"); return false; }
        Geo = new RoadGeo(road, spec);
        Field = new TerrainField(Geo, spec);
        chunkCount = Mathf.CeilToInt(Geo.Length / CorridorBuilder.ChunkLength);
        if (TileRoot == null) { TileRoot = new GameObject("Tiles").transform; TileRoot.SetParent(transform, false); if (!Application.isPlaying) TileRoot.gameObject.hideFlags = HideFlags.DontSave; }
        if (ChunkRoot == null) { ChunkRoot = new GameObject("Chunks").transform; ChunkRoot.SetParent(transform, false); if (!Application.isPlaying) ChunkRoot.gameObject.hideFlags = HideFlags.DontSave; }
        if (FacadesInstance == null && assets.facades != null) { FacadesInstance = new Material(assets.facades) { name = "Town_Facades (village)" }; }
        if (LampInstance == null && assets.lamp != null) { LampInstance = new Material(assets.lamp) { name = "StreetLamp (corridor)" }; LampInstance.EnableKeyword("_EMISSION"); }
        if (LampInstance != null) assets.lamp = LampInstance;
        villageCentres = new Vector3[spec.villages.Length];
        villageRadius = new float[spec.villages.Length];
        for (int i = 0; i < spec.villages.Length; i++)
        {
            villageCentres[i] = VillageBuilder.Centre(this, spec.villages[i], out _);
            villageRadius[i] = VillageBuilder.Radius(spec.villages[i]);
        }
        return true;
    }

    Vector3 FocusPosition()
    {
        if (focus == null)
        {
            var bus = FindAnyObjectByType<BusController>();
            if (bus != null) { focus = bus.transform; focusBody = bus.GetComponent<Rigidbody>(); }
            else if (Camera.main != null) focus = Camera.main.transform;
        }
        if (focus == null) return road.points[0];
        var p = focus.position;
        if (focusBody != null) p += Vector3.ClampMagnitude(focusBody.linearVelocity * 4f, 140f);    // look ahead
        return p;
    }

    // ------------------------------------------------------------------ queries used by the builders

    public bool NearVillageHouses(float x, float z)
    {
        for (int i = 0; i < villageCentres.Length; i++)
        {
            float dx = x - villageCentres[i].x, dz = z - villageCentres[i].z;
            if (dx * dx + dz * dz < villageRadius[i] * villageRadius[i]) return true;
        }
        return false;
    }

    public bool NearDhaba(float s, float lat)
    {
        if (lat > 0f) return false;
        foreach (var d in spec.dhabas) if (Mathf.Abs(s - d) < 24f) return true;
        return false;
    }

    public void AddCollider(Transform parent, Vector3 worldCentre, Quaternion rot, Vector3 size)
    {
        var go = new GameObject("Block");
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(worldCentre, rot);
        go.AddComponent<BoxCollider>().size = size;
    }

    static readonly Color[] TruckBodies = { new Color(0.92f, 0.45f, 0.08f), new Color(0.14f, 0.32f, 0.62f), new Color(0.12f, 0.48f, 0.24f), new Color(0.72f, 0.10f, 0.08f) };

    public void ParkedTruck(Transform parent, Vector3 local, Quaternion rot)
    {
        GameObject t;
        if (parkedTruck != null) { t = Instantiate(parkedTruck, parent); foreach (var mb in t.GetComponentsInChildren<MonoBehaviour>()) mb.enabled = false; }
        else
        {
            var r = new System.Random(Mathf.RoundToInt(parent.position.x * 7f + parent.position.z));
            t = TrafficFactory.Model("truck", TruckBodies[r.Next(TruckBodies.Length)], TruckBodies[r.Next(TruckBodies.Length)], new Color(0.62f, 0.42f, 0.22f));
            t.transform.SetParent(parent, false);
        }
        t.transform.localPosition = local; t.transform.localRotation = rot;
    }

    /// <summary>A road roller parked at the road works: steel drum in front, cab with a canopy, wheels behind.</summary>
    public void RoadRoller(Transform parent, Vector3 world, Quaternion rot)
    {
        if (roadRoller != null) { var p = Instantiate(roadRoller, parent); p.transform.SetPositionAndRotation(world, rot); return; }
        var mk = new MeshKit(3);
        mk.m = Matrix4x4.TRS(world, rot, Vector3.one);
        mk.Tube(1, new Vector3(-1.0f, 0.75f, 1.6f), new Vector3(1.0f, 0.75f, 1.6f), 0.75f, 0.75f, 14);
        mk.Box(0, new Vector3(0f, 1.3f, 0.6f), Quaternion.identity, new Vector3(1.6f, 0.7f, 1.6f));
        mk.Box(0, new Vector3(0f, 1.2f, -1.0f), Quaternion.identity, new Vector3(1.8f, 1.2f, 1.8f));
        mk.Box(2, new Vector3(0f, 2.75f, -0.8f), Quaternion.identity, new Vector3(1.9f, 0.08f, 2.0f));
        foreach (float x in new[] { -0.85f, 0.85f })
        {
            mk.Tube(1, new Vector3(x - 0.25f, 0.6f, -1.5f), new Vector3(x + 0.25f, 0.6f, -1.5f), 0.6f, 0.6f, 12);
            mk.Post(2, new Vector3(x, 1.8f, -0.1f), 0.95f, 0.04f, 6);
            mk.Post(2, new Vector3(x, 1.8f, -1.6f), 0.95f, 0.04f, 6);
        }
        var go = mk.Emit(parent, "RoadRoller", new[] { assets.cone, assets.steel, assets.post }, true, true);
        if (go != null) { go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity; }
    }

    // ------------------------------------------------------------------ planning

    void Plan(Vector3 p)
    {
        // terrain tiles near the focus that touch the road corridor
        tileWanted.Clear();
        float ts = TileBuilder.Size;
        int r = Mathf.CeilToInt(terrainRadius / ts) + 1;
        int cx = Mathf.FloorToInt(p.x / ts), cz = Mathf.FloorToInt(p.z / ts);
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                var c = new Vector3((cx + dx + 0.5f) * ts, 0f, (cz + dz + 0.5f) * ts);
                float d = Vector2.Distance(new Vector2(c.x, c.z), new Vector2(p.x, p.z));
                if (d > terrainRadius + ts * 0.72f) continue;
                if (road.NearestIndex(c, ts * 0.72f + 820f) < 0) continue;      // no road anywhere near: nothing to see there
                tileWanted.Add(Key(cx + dx, cz + dz));
            }
        // road chunks within reach
        chunkWanted.Clear();
        for (int c = 0; c < chunkCount; c++)
        {
            int a = Geo.Index(c * CorridorBuilder.ChunkLength), b = Geo.Index(Mathf.Min(Geo.Length, (c + 1) * CorridorBuilder.ChunkLength));
            for (int i = a; i <= b; i += 25)
            {
                var q = Geo.pts[i];
                float dx = q.x - p.x, dz = q.z - p.z;
                if (dx * dx + dz * dz < chunkRadius * chunkRadius) { chunkWanted.Add(c); break; }
            }
        }
        // queue what is missing, nearest first
        tileQueue.Clear();
        foreach (var k in tileWanted) if (!tiles.ContainsKey(k) && !(tileJob != null && tileJobKey == k)) tileQueue.Add(k);
        tileQueue.Sort((x, y) => TileDist(x, p).CompareTo(TileDist(y, p)));
        chunkQueue.Clear();
        foreach (var c in chunkWanted) if (!chunks.ContainsKey(c)) chunkQueue.Add(c);
        chunkQueue.Sort((x, y) => ChunkDist(x, p).CompareTo(ChunkDist(y, p)));
    }

    float TileDist(long k, Vector3 p) { Unkey(k, out int x, out int z); float ts = TileBuilder.Size; return Vector2.Distance(new Vector2((x + 0.5f) * ts, (z + 0.5f) * ts), new Vector2(p.x, p.z)); }
    float ChunkDist(int c, Vector3 p) { var q = Geo.pts[Geo.Index((c + 0.5f) * CorridorBuilder.ChunkLength)]; return Vector2.Distance(new Vector2(q.x, q.z), new Vector2(p.x, p.z)); }

    void Unload(Vector3 p)
    {
        var drop = new List<long>();
        foreach (var kv in tiles) if (TileDist(kv.Key, p) > terrainRadius + 420f) drop.Add(kv.Key);
        foreach (var k in drop) { DestroyTile(tiles[k]); tiles.Remove(k); }
        var dropC = new List<int>();
        foreach (var kv in chunks) if (ChunkDist(kv.Key, p) > chunkRadius + 350f && !chunkWanted.Contains(kv.Key)) dropC.Add(kv.Key);
        foreach (var c in dropC) { DestroyChunk(chunks[c]); chunks.Remove(c); }
    }

    // terrain data is freed a frame after its terrain: destroying both in the same frame crashes Unity's terrain system
    readonly List<TerrainData> deadData = new List<TerrainData>();

    void DestroyTile(GameObject go)
    {
        if (go == null) return;
        var t = go.GetComponent<Terrain>();
        go.SetActive(false);
        if (t != null && t.terrainData != null) deadData.Add(t.terrainData);
        CorridorBuilder.Kill(go);
        if (!Application.isPlaying) FlushDeadData();
    }

    void FlushDeadData()
    {
        foreach (var d in deadData) if (d != null) CorridorBuilder.Kill(d);
        deadData.Clear();
    }

    static void DestroyChunk(GameObject go)
    {
        if (go == null) return;
        ColliderBaker.Complete();                    // no mesh destroyed while a worker thread cooks it
        // the meshes made for this chunk go with it; shared ones stay: Unity's primitives and the meshes of placed prefabs
        // (the median trees carry an LODGroup; destroying their mesh in a player would blank every other tree using it)
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh != null && mf.sharedMesh.name.Length > 0 && !mf.sharedMesh.name.StartsWith("Cube") && !mf.sharedMesh.name.StartsWith("Quad") && !mf.sharedMesh.name.StartsWith("Cylinder")
                && mf.GetComponentInParent<LODGroup>() == null)
                CorridorBuilder.Kill(mf.sharedMesh);
        foreach (var mc in go.GetComponentsInChildren<MeshCollider>()) if (mc.sharedMesh != null && mc.GetComponentInParent<LODGroup>() == null) CorridorBuilder.Kill(mc.sharedMesh);
        CorridorBuilder.Kill(go);
    }

    // ------------------------------------------------------------------ building

    /// <summary>Builds everything around a point at once (start of a trip, the editor's preview and check pictures).</summary>
    public void BuildNow(Vector3 p, float tileRadius, float chunkRad)
    {
        float tr = terrainRadius, cr = chunkRadius;
        terrainRadius = tileRadius; chunkRadius = chunkRad;
        Plan(p);
        terrainRadius = tr; chunkRadius = cr;
        foreach (var k in new List<long>(tileQueue))
        {
            var tsw = Stopwatch.StartNew();
            Unkey(k, out int x, out int z);
            var res = new TileBuilder.Result();
            var job = TileBuilder.Build(this, x, z, res);
            while (job.MoveNext()) { }
            if (res.go != null) tiles[k] = res.go;
            if (tsw.ElapsedMilliseconds > 400) UnityEngine.Debug.Log($"WorldStreamer: tile {x},{z} took {tsw.ElapsedMilliseconds} ms");
        }
        foreach (var c in new List<int>(chunkQueue)) { var go = CorridorBuilder.Build(this, c); if (go != null) chunks[c] = go; }
        tileQueue.Clear(); chunkQueue.Clear();
        Terrain.SetConnectivityDirty();
    }

    /// <summary>Removes everything that was built (editor preview).</summary>
    public void ClearAll()
    {
        if (chunkJob != null && chunkJobResult != null && chunkJobResult.go != null) DestroyChunk(chunkJobResult.go);
        chunkJob = null; chunkJobResult = null; tileJob = null;
        foreach (var kv in tiles) DestroyTile(kv.Value);
        foreach (var kv in chunks) DestroyChunk(kv.Value);
        tiles.Clear(); chunks.Clear();
        if (TileRoot != null) CorridorBuilder.Kill(TileRoot.gameObject);
        if (ChunkRoot != null) CorridorBuilder.Kill(ChunkRoot.gameObject);
        TileRoot = ChunkRoot = null;
    }

    void Update()
    {
        if (Geo == null) return;
        if (deadData.Count > 0) FlushDeadData();
        var p = FocusPosition();
        planTimer -= Time.unscaledDeltaTime;
        if (planTimer <= 0f)
        {
            planTimer = 0.3f;
            Plan(p);
            Unload(p);
            NightMaterials();
        }
        // this frame's slice: the builders yield as soon as it is spent (StreamClock); a road chunk is built a part a step
        StreamClock.Begin(StreamBudget(p));
        // the colliders cooked on the worker threads go in first; what is built in this slice queues its own (ColliderBaker)
        ColliderBaker.Defer = Application.isPlaying;
        { double tc = StreamClock.Ms; ColliderBaker.Tick(); HitchAs("colliders", StreamClock.Ms - tc); }
        bool connect = false;
        while (!StreamClock.Over)
        {
            double t0 = StreamClock.Ms;
            if (chunkJob != null)
            {
                bool more = chunkJob.MoveNext();
                Hitch(true, StreamClock.Ms - t0);
                if (!more) FinishChunk();
                continue;
            }
            if (chunkQueue.Count > 0 && (tileJob == null || ChunkDist(chunkQueue[0], p) < 450f))
            {
                int c = chunkQueue[0]; chunkQueue.RemoveAt(0);
                if (chunks.ContainsKey(c) || !chunkWanted.Contains(c)) continue;
                chunkJobIndex = c;
                chunkJobResult = new CorridorBuilder.ChunkResult();
                chunkJob = CorridorBuilder.BuildSteps(this, c, chunkJobResult);
                continue;
            }
            if (tileJob == null)
            {
                if (tileQueue.Count == 0) break;
                tileJobKey = tileQueue[0]; tileQueue.RemoveAt(0);
                if (tiles.ContainsKey(tileJobKey) || !tileWanted.Contains(tileJobKey)) continue;
                Unkey(tileJobKey, out int x, out int z);
                tileJobResult = new TileBuilder.Result();
                tileJob = TileBuilder.Build(this, x, z, tileJobResult);
            }
            bool going = tileJob.MoveNext();
            Hitch(false, StreamClock.Ms - t0);
            if (!going)
            {
                if (tileJobResult.go != null) { tiles[tileJobKey] = tileJobResult.go; connect = true; }
                tileJob = null;
            }
        }
        double spent = StreamClock.Ms;
        StreamClock.End();
        ColliderBaker.Defer = false;
        streamAvg = streamAvg * 0.95 + spent * 0.05;
        if (connect) Terrain.SetConnectivityDirty();
    }

    void FinishChunk()
    {
        var go = chunkJobResult != null ? chunkJobResult.go : null;
        if (go != null)
        {
            if (!chunks.ContainsKey(chunkJobIndex) && chunkWanted.Contains(chunkJobIndex)) chunks[chunkJobIndex] = go;
            else DestroyChunk(go);                   // the bus has gone the other way, or it was built meanwhile
        }
        chunkJob = null; chunkJobResult = null;
    }

    /// <summary>
    /// The milliseconds the streamer may spend this frame. On a phone: what the frame has spare (the target frame time
    /// less the rest of the CPU's work as AdaptiveQuality measures it, less 3 ms of headroom), 1.5 to 4 ms; 8 ms while
    /// something close is still missing (a road chunk within 350 m, a terrain tile within 400 m), so the bus never drives
    /// off the end of the built road. In the Editor frameBudgetMs.
    /// </summary>
    double StreamBudget(Vector3 p)
    {
        if (Application.isEditor && EditorPhone <= 0f) return frameBudgetMs;
        double frame = 1000.0 / Mathf.Max(30, GameSettings.TargetFps);
        double rest = !Application.isEditor && AdaptiveQuality.CpuMs > 0f ? AdaptiveQuality.CpuMs - streamAvg : frame * 0.6;
        double b = System.Math.Max(1.5, System.Math.Min(4.0, frame - rest - 3.0));
        bool urgent = (chunkJob != null && ChunkDist(chunkJobIndex, p) < 350f) || (chunkQueue.Count > 0 && ChunkDist(chunkQueue[0], p) < 350f)
                      || (tileJob != null && TileEdge(tileJobKey, p) < 400f) || (tileQueue.Count > 0 && TileEdge(tileQueue[0], p) < 400f);
        return (urgent ? System.Math.Max(b, 6.0) : b) / (Application.isEditor ? EditorPhone : 1f);
    }

    /// <summary>STREAMTEST: the editor works with a phone's slice, divided by STREAMSCALE (how much slower the phone's
    /// cores are than this PC); 0 = the editor's own frameBudgetMs.</summary>
    public static float EditorPhone;

    /// <summary>STREAMTEST: whether the road chunk at s and the terrain tile under p are built.</summary>
    public bool ChunkBuilt(float s) => chunks.ContainsKey(Mathf.FloorToInt(s / CorridorBuilder.ChunkLength));
    public bool TileBuilt(Vector3 p) => tiles.ContainsKey(Key(Mathf.FloorToInt(p.x / TileBuilder.Size), Mathf.FloorToInt(p.z / TileBuilder.Size)));

    static float TileEdge(long k, Vector3 p)
    {
        Unkey(k, out int x, out int z);
        float s = TileBuilder.Size;
        float dx = p.x - Mathf.Clamp(p.x, x * s, (x + 1) * s), dz = p.z - Mathf.Clamp(p.z, z * s, (z + 1) * s);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>A streaming step over 12 ms is a dropped frame at 60 fps: counted, and named in the log (STREAMHITCH;
    /// on a phone at most one line in 2 s) so what is still too big to build in one go shows up.</summary>
    /// <summary>A step longer than this is a hitch (user: "within 8 ms").</summary>
    public const double HitchMs = 8.0;

    void HitchAs(string what, double ms)
    {
        if (Application.isEditor && EditorPhone > 0f) ms *= EditorPhone;
        if (ms > WorstStepMs) WorstStepMs = ms;
        if (ms > TotalWorstMs) TotalWorstMs = ms;
        if (ms < HitchMs) return;
        Hitches++; TotalHitches++;
        if (!Application.isEditor && Time.unscaledTime - lastHitchLog < 2f) return;
        lastHitchLog = Time.unscaledTime;
        UnityEngine.Debug.Log($"STREAMHITCH {what} {ms:0.0} ms");
    }

    // ------------------------------------------------------------------ terrain trees without colliders

    GameObject[] terrainTrees;
    /// <summary>Per tree kind: its prefab's capsule (centre height, radius, height), radius 0 when it has none.</summary>
    public Vector3[] TreeCapsules { get; private set; }

    /// <summary>
    /// The prefab a terrain tile plants for tree kind p. In play a copy without the prefab's collider: a terrain collider
    /// makes a capsule for every tree it holds (hundreds a tile, in one 10-30 ms step); TileBuilder gives capsules only to
    /// the trees within 40 m of the road, the ones a bus can reach. In the editor the prefab itself.
    /// </summary>
    public GameObject TerrainTree(int p)
    {
        if (!Application.isPlaying) return assets.trees[p];
        if (terrainTrees == null) PrepareTerrainTrees();
        return terrainTrees[p];
    }

    void PrepareTerrainTrees()
    {
        int n = assets.trees.Length;
        terrainTrees = new GameObject[n];
        TreeCapsules = new Vector3[n];
        var holder = new GameObject("TerrainTreeKinds");
        holder.SetActive(false);                                     // the copies are only patterns: never drawn, never in physics
        holder.transform.SetParent(transform, false);
        for (int p = 0; p < n; p++)
        {
            var src = assets.trees[p];
            if (src == null) continue;
            var cap = src.GetComponent<CapsuleCollider>();
            if (cap != null) TreeCapsules[p] = new Vector3(cap.center.y, cap.radius, cap.height);
            if (src.GetComponentInChildren<Collider>(true) == null) { terrainTrees[p] = src; continue; }
            var copy = Instantiate(src, holder.transform, false);
            copy.name = src.name;
            foreach (var c in copy.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            terrainTrees[p] = copy;
        }
    }

    void Hitch(bool chunk, double ms)
    {
        if (Application.isEditor && EditorPhone > 0f) ms *= EditorPhone;      // STREAMTEST: as phone milliseconds
        if (ms > WorstStepMs) WorstStepMs = ms;
        if (ms > TotalWorstMs) TotalWorstMs = ms;
        if (ms < HitchMs) return;
        Hitches++; TotalHitches++;
        if (!Application.isEditor && Time.unscaledTime - lastHitchLog < 2f) return;
        lastHitchLog = Time.unscaledTime;
        if (chunk) UnityEngine.Debug.Log($"STREAMHITCH chunk {chunkJobIndex} {chunkJobResult?.step} {ms:0.0} ms");
        else { Unkey(tileJobKey, out int x, out int z); UnityEngine.Debug.Log($"STREAMHITCH tile {x},{z} {tileJobResult?.step} {ms:0.0} ms"); }
    }

    /// <summary>The corridor's street lamps and village windows follow the day (DayNight).</summary>
    void NightMaterials()
    {
        bool lamps = DayNight.LampsOn;
        if (LampInstance != null && (lamps != lastLamps || lastGlow < 0f))
            LampInstance.SetColor("_EmissionColor", lamps ? new Color(1f, 0.85f, 0.5f) * 1.6f : Color.black);
        lastLamps = lamps;
        float glow = DayNight.WindowGlow;
        if (FacadesInstance != null && Mathf.Abs(glow - lastGlow) > 0.02f)
        {
            FacadesInstance.EnableKeyword("_EMISSION");
            FacadesInstance.SetColor("_EmissionColor", Color.white * (0.9f * glow));
        }
        lastGlow = glow;
    }
}

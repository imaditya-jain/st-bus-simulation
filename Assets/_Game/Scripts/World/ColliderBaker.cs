using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

/// <summary>
/// Mesh colliders of the streamed road, cooked on worker threads. Cooking a mesh collider (PhysX's mid-phase structure) is
/// the costly part of adding one - several milliseconds for a bridge deck or a flyover on a phone, on the main thread, in
/// the frame the collider is added. While the streamer builds (Defer), MeshKit and the builders hand their colliders here:
/// the meshes are baked in a job (Physics.BakeMesh, the default cooking options a MeshCollider uses, so the collider takes
/// the cooked data as it is) and the colliders are added a few frames later, inside the streamer's slice. Outside the
/// streamer (the start area, the editor) a collider is added at once. The road is built 350 m and more ahead of the bus,
/// so a collider a few frames late is never driven on.
/// </summary>
public static class ColliderBaker
{
    struct Item { public GameObject go; public Mesh mesh; }

    struct BakeJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<EntityId> ids;
        public void Execute(int i) => Physics.BakeMesh(ids[i], false);
    }

    /// <summary>True while WorldStreamer builds in its slice: colliders are queued and cooked off the main thread.</summary>
    public static bool Defer;
    static readonly List<Item> waiting = new List<Item>(), baked = new List<Item>();
    static NativeArray<EntityId> ids;
    static JobHandle handle;
    static bool running;

    /// <summary>Colliders queued or cooked and not yet added.</summary>
    public static int Pending => waiting.Count + baked.Count;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Complete(); waiting.Clear(); baked.Clear(); Defer = false; }

    /// <summary>A MeshCollider on go for mesh (a readable mesh): now, or while streaming once it is cooked.</summary>
    public static void Add(GameObject go, Mesh mesh)
    {
        if (go == null) return;
        if (!Defer || mesh == null) { go.AddComponent<MeshCollider>().sharedMesh = mesh; return; }
        waiting.Add(new Item { go = go, mesh = mesh });
    }

    /// <summary>Once a frame from the streamer, inside its slice: adds the cooked colliders while the slice lasts, then sends
    /// the next batch to the worker threads.</summary>
    public static void Tick()
    {
        if (running)
        {
            if (!handle.IsCompleted) return;
            Complete();
        }
        while (baked.Count > 0 && !StreamClock.Over)
        {
            var it = baked[baked.Count - 1];
            baked.RemoveAt(baked.Count - 1);
            if (it.go != null && it.mesh != null) it.go.AddComponent<MeshCollider>().sharedMesh = it.mesh;
        }
        if (baked.Count > 0 || waiting.Count == 0) return;
        foreach (var it in waiting) if (it.go != null && it.mesh != null) baked.Add(it);
        waiting.Clear();
        if (baked.Count == 0) return;
        ids = new NativeArray<EntityId>(baked.Count, Allocator.Persistent);
        for (int i = 0; i < baked.Count; i++) ids[i] = baked[i].mesh.GetEntityId();
        handle = new BakeJob { ids = ids }.Schedule(baked.Count, 1);
        running = true;
        JobHandle.ScheduleBatchedJobs();
    }

    /// <summary>Waits for the worker threads (before the streamer destroys a chunk's meshes).</summary>
    public static void Complete()
    {
        if (!running) return;
        handle.Complete();
        running = false;
        if (ids.IsCreated) ids.Dispose();
    }
}

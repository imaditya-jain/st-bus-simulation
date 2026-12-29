using UnityEditor.SceneManagement;
using UnityEngine;
public static class DebugLayby
{
    public static void Run()
    {
        var spec = RouteSpecs.ById("nagpur_amravati");
        EditorSceneManager.OpenScene($"Assets/_Game/Scenes/{spec.sceneName}.unity");
        var ws = Object.FindAnyObjectByType<WorldStreamer>();
        ws.Init();
        var g = ws.Geo;
        Debug.Log($"DBG edgeBarriers={ws.spec.edgeBarriers} N={g.N} len={g.Length} laybys={ws.spec.laybys.Length} surfLen={ws.spec.surface?.Length}");
        foreach (var l in ws.spec.laybys)
        {
            int i = g.Index(l.s);
            Debug.Log($"DBG layby s={l.s} side={l.side} w={l.width} idx={i} cum={g.cum[i]} LW={CorridorBuilder.LaybyWidth(ws, i, -1)} outer={g.outer[i]} carriage={g.carriage[i]} surf={ws.spec.surface[i]} y={g.pts[i].y} ground={g.Ground(i)} bridge={(ws.spec.BridgeAt(l.s, 300f)?.kind)}");
        }
        foreach (var s in Object.FindObjectsByType<BusStop>()) { ws.road.Project(s.transform.position, out float ss, out float lat); Debug.Log($"DBG stop {s.displayName} s={ss} lat={lat}"); }
        foreach (var b in ws.spec.bridges) Debug.Log($"DBG bridge {b.kind} {b.s0}-{b.s1} {b.name}");
        UnityEditor.EditorApplication.Exit(0);
    }
}

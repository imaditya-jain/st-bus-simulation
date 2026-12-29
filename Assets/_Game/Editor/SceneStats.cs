using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Menu 17: estimates what the phone has to draw near the road in each built route scene, without a device.
/// At five spots along the road it counts renderers within 350 m: draw calls (static-batched objects count once per material)
/// and triangles, plus an allowance for traffic (22 vehicles, one draw each) and passengers. Compares with the plan's budget:
/// under 200 draw calls and under 500k triangles. It is an estimate: the Profiler on the A35 has the real numbers.
/// </summary>
public static class SceneStats
{
    const float Radius = 350f;
    const int DrawBudget = 200, TriBudget = 500000;

    [MenuItem("ST Bus Sim/17. Scene statistics (draw calls and triangles near the road)")]
    internal static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var sb = new StringBuilder("SCENE STATISTICS (estimate, radius 350 m)\n");
        bool any = false;
        foreach (var r in BusCatalog.Routes)
        {
            string path = $"Assets/_Game/Scenes/{r.scene}.unity";
            if (string.IsNullOrEmpty(r.scene) || !File.Exists(path)) continue;
            any = true;
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var road = Object.FindAnyObjectByType<RoadPath>();
            if (road == null) continue;
            var renderers = Object.FindObjectsByType<Renderer>()
                .Where(x => x.enabled && x.gameObject.activeInHierarchy && !(x is ParticleSystemRenderer) && !(x is TrailRenderer)).ToArray();

            sb.AppendLine($"\n{r.name} ({r.scene}): {renderers.Length} renderers in the scene");
            int worstDraws = 0, worstTris = 0;
            var worstGroups = new Dictionary<string, int>();
            foreach (float f in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
            {
                var centre = road.PointAt(road.Length * f);
                int draws = 0, tris = 0;
                var staticMats = new HashSet<Material>();
                var groups = new Dictionary<string, int>();
                foreach (var rend in renderers)
                {
                    var d = rend.bounds.center - centre; d.y = 0f;
                    if (d.magnitude - rend.bounds.extents.magnitude > Radius) continue;
                    var filter = rend.GetComponent<MeshFilter>();
                    var mesh = filter != null ? filter.sharedMesh : null;
                    int subs = Mathf.Max(1, rend.sharedMaterials.Length);
                    bool batched = GameObjectUtility.AreStaticEditorFlagsSet(rend.gameObject, StaticEditorFlags.BatchingStatic);
                    if (batched) { foreach (var m in rend.sharedMaterials) if (m != null) staticMats.Add(m); }
                    else draws += subs;
                    if (mesh != null) for (int i = 0; i < mesh.subMeshCount; i++) tris += (int)(mesh.GetIndexCount(i) / 3);
                    string key = rend.transform.root.name;
                    groups[key] = groups.TryGetValue(key, out var n) ? n + 1 : 1;
                }
                draws += staticMats.Count;
                draws += 22 + 10;      // traffic (one draw per vehicle) and a handful of people
                tris += 22 * 350 + 10 * 500;
                if (draws + tris / 1000 > worstDraws + worstTris / 1000) { worstDraws = draws; worstTris = tris; worstGroups = groups; }
                sb.AppendLine($"    at {f * 100,3:0}% of the road: about {draws,3} draw calls, {tris / 1000,4} k triangles (terrain and trees not included)");
            }
            sb.AppendLine($"    worst spot: {worstDraws} draws {(worstDraws <= DrawBudget ? "OK" : "OVER " + DrawBudget)}, {worstTris / 1000} k triangles {(worstTris <= TriBudget ? "OK" : "OVER " + TriBudget / 1000 + " k")}");
            sb.AppendLine("    renderers by top-level object: " + string.Join(", ", worstGroups.OrderByDescending(kv => kv.Value).Take(6).Select(kv => $"{kv.Key} {kv.Value}")));
        }
        if (!any) sb.AppendLine("No route scene built yet (menu 12 / 13).");
        sb.AppendLine("\nThe terrain draws a few batches and its triangles depend on the pixel error (Low 20, Medium 12, High 6). Trees are instanced.");
        Debug.Log(sb.ToString());
    }
}

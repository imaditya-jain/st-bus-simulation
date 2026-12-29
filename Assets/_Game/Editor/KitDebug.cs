using UnityEditor;
using UnityEngine;

/// <summary>
/// Diagnostics for imported models: per mesh the vertex count, which UV channels it has and their ranges (before and after
/// MeshReduce), and per part (renderer) its bounds and materials. Env SLUGS=a,b (kit or traffic slugs).
/// Run: Unity -batchmode -quit -projectPath . -executeMethod KitDebug.Run
/// </summary>
public static class KitDebug
{
    public static void Run()
    {
        string env = System.Environment.GetEnvironmentVariable("SLUGS") ?? "b_commercial,b_balkan9,leyland1";
        foreach (var slug in env.Split(','))
        {
            string path = IncomingModels.Imported(slug.Trim());
            var asset = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
            if (asset == null) { Debug.Log($"KITDEBUG {slug}: not imported"); continue; }
            var go = Object.Instantiate(asset);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh; if (m == null) continue;
                var r = mf.GetComponent<Renderer>();
                Debug.Log($"KITDEBUG {slug} part {mf.name}: bounds {r.bounds.min} - {r.bounds.max}, verts {m.vertexCount}, subs {m.subMeshCount}, {Uvs(m)}");
                if (m.vertexCount > 3000)
                {
                    var red = MeshReduce.Reduce(m, 0.3f);
                    Debug.Log($"KITDEBUG {slug} part {mf.name} reduced: verts {red.vertexCount}, subs {red.subMeshCount}, {Uvs(red)}");
                }
            }
            Object.DestroyImmediate(go);
        }
        Debug.Log("KITDEBUG done");
    }

    static string Uvs(Mesh m)
    {
        var s = "";
        for (int ch = 0; ch < 4; ch++)
        {
            var l = new System.Collections.Generic.List<Vector2>();
            m.GetUVs(ch, l);
            if (l.Count == 0) continue;
            Vector2 mn = l[0], mx = l[0];
            foreach (var u in l) { mn = Vector2.Min(mn, u); mx = Vector2.Max(mx, u); }
            s += $"uv{ch} {l.Count} [{mn.x:0.00},{mn.y:0.00}]-[{mx.x:0.00},{mx.y:0.00}] ";
        }
        return s == "" ? "NO UVs" : s;
    }
}

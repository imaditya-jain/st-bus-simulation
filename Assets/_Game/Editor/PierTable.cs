using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// The pier numbers of the route being built (PierNumbers) and where each stands: Logs/piers_&lt;route&gt;.txt, one line a
/// number with its place along the road, in route order. A number read off a column in the game is a place to go and look
/// at (PlayShotsRunner AT=s). RouteBuilder.Build begins and writes it; CityBuilder adds the metro and flyover piers it
/// builds; the bridges on our road (built while driving) are added from the route's bridges as their builders count them.
/// </summary>
static class PierTable
{
    struct Row { public string code, what; public float s, lat; public Vector3 at; }
    static readonly List<Row> rows = new List<Row>();
    static readonly Dictionary<string, int> next = new Dictionary<string, int>();
    static RoadPath road;

    internal static void Begin() { rows.Clear(); next.Clear(); road = null; }

    /// <summary>The next number of a kind (M metro piers, F the city's flyovers), from 1 for each route.</summary>
    internal static int Next(string prefix) { next.TryGetValue(prefix, out int n); next[prefix] = ++n; return n; }

    internal static void Add(string code, string what, Vector3 at)
    {
        if (road == null) road = Object.FindAnyObjectByType<RoadPath>();
        float s = 0f, lat = 0f;
        if (road != null) road.Project(at, out s, out lat);
        rows.Add(new Row { code = code, what = what, s = s, lat = lat, at = at });
    }

    /// <summary>Adds the piers of the bridges on our road (B&lt;bridge&gt;-&lt;pier&gt;) and writes the table.</summary>
    internal static void Write(RouteSpec spec)
    {
        if (road == null) road = Object.FindAnyObjectByType<RoadPath>();
        var ws = RoadBuilder.Streamer;
        if (ws != null && road != null && ws.spec.bridges != null)
        {
            var br = ws.spec.bridges;
            for (int i = 0; i < br.Length; i++)
            {
                var b = br[i];
                string name = string.IsNullOrEmpty(b.name) ? "" : " (" + b.name + ")";
                if (b.Water || b.Over || b.Mid)
                {
                    int spans = PierNumbers.Spans(b);
                    for (int k = 1; k < spans; k++)
                    {
                        float ps = Mathf.Lerp(b.s0, b.s1, k / (float)spans);
                        if (b.Mid && (ws.spec.InGap(ps) || ws.spec.InGap(ps - 8f) || ws.spec.InGap(ps + 8f))) continue;
                        road.PoseAt(ps, 0f, out var p, out _);
                        rows.Add(new Row { code = $"B{i}-{k}", what = (b.Mid ? "town flyover, in the median" : b.kind + " bridge, under our road") + name, s = ps, at = p });
                    }
                }
                else if (b.kind == "rail_over")
                    foreach (int k in new[] { 1, 2 })
                    {
                        float lat = (k == 1 ? -1f : 1f) * (road.HalfWidthAt(b.Centre) + 4f);
                        road.PoseAt(b.Centre, lat, out var p, out _);
                        rows.Add(new Row { code = $"B{i}-{k}", what = "railway bridge over the road" + name, s = b.Centre, lat = lat, at = p });
                    }
            }
        }
        rows.Sort((x, y) => x.s.CompareTo(y.s));
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"# Pier numbers on {spec.id} ({spec.fromCity} - {spec.toCity}): the number painted on each column and where it stands.");
        sb.AppendLine("# s: metres along the route from the start; lat: metres right (+) or left (-) of the road's centre line.");
        sb.AppendLine("# M-n metro piers, F-n the city's flyovers, B<bridge>-<pier> the bridges on our road (pier 1 nearest the start).");
        sb.AppendLine("code\ts\tlat\tx\tz\twhat");
        foreach (var r in rows) sb.AppendLine($"{r.code}\t{r.s:0}\t{r.lat:0.0}\t{r.at.x:0}\t{r.at.z:0}\t{r.what}");
        Directory.CreateDirectory("Logs");
        File.WriteAllText($"Logs/piers_{spec.id}.txt", sb.ToString());
        Debug.Log($"PIERS: {rows.Count} numbered piers -> Logs/piers_{spec.id}.txt");
    }
}

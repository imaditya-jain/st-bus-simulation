using System.Collections;
using UnityEngine;

/// <summary>Development check: puts the bus off the road beside fields and trees and logs whether the ground holds it.</summary>
public class GroundProbe : MonoBehaviour
{
    IEnumerator Start()
    {
        var bus = FindAnyObjectByType<BusController>();
        var road = FindAnyObjectByType<RoadPath>();
        Debug.Log($"GROUNDPROBE start timeScale {Time.timeScale} frame {Time.frameCount}"); yield return new WaitForSecondsRealtime(6f); Debug.Log($"GROUNDPROBE after wait timeScale {Time.timeScale} frame {Time.frameCount} t {Time.time:0.0}");
        foreach (float frac in new[] { 0.3f, 0.5f })
            foreach (float off in new[] { -18f, -40f, 30f })
            {
                float s = road.Length * frac;
                road.PoseAt(s, -(road.HalfWidthAt(s)) + off * (off < 0 ? -1f : 1f) * (off < 0 ? -1f : 1f), out var p, out var r);
                road.PoseAt(s, off < 0 ? -(road.HalfWidthAt(s) - off) : road.HalfWidthAt(s) + off, out p, out r);
                var rb = bus.GetComponent<Rigidbody>();
                float startY = p.y + 6f;
                rb.position = new Vector3(p.x, startY, p.z); rb.rotation = r; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                bus.transform.SetPositionAndRotation(rb.position, r);
                yield return new WaitForSecondsRealtime(5f);
                string hitInfo = "none";
                if (Physics.Raycast(new Vector3(p.x, startY + 50f, p.z), Vector3.down, out var hit, 400f, ~0, QueryTriggerInteraction.Ignore))
                    hitInfo = $"{hit.collider.GetType().Name} '{hit.collider.name}' at y {hit.point.y:0.0}";
                var terr = Terrain.activeTerrains;
                float th = float.NaN; Terrain tt = null;
                foreach (var t in terr) { var tp = t.transform.position; var sz = t.terrainData.size; if (p.x >= tp.x && p.x <= tp.x + sz.x && p.z >= tp.z && p.z <= tp.z + sz.z) { th = t.SampleHeight(p) + tp.y; tt = t; } }
                var tc = tt != null ? tt.GetComponent<TerrainCollider>() : null;
                Debug.Log($"GROUNDPROBE s {s:0} off {off} busY {bus.transform.position.y:0.0} terrainY {th:0.0} ray {hitInfo} terrains {terr.Length} collider {(tc == null ? "MISSING" : (tc.enabled ? "on" : "off") + " data " + (tc.terrainData != null))} layer {(tt != null ? tt.gameObject.layer : -1)} busLayer {bus.gameObject.layer}");
            }
        Debug.Log("GROUNDPROBE done");
        UnityEditorBridge.Quit?.Invoke();
    }
}

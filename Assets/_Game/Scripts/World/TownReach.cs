using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Draws a town's buildings, streets and props only within Reach of the camera (Medium 600 m, Low 450 m, High 850 m): in a
/// town the next blocks hide what lies beyond, and drawing all of it to the view distance (1.1-1.8 km) was ~11 ms of the
/// phone's GPU frame in Nagpur (GPUCUT 2026-12-17, 7 146 renderers). A slice of the town's renderers is checked each frame
/// (the whole town in about a fifth of a second); only renderers this hid are shown again. Put on the scene's "Towns" root.
/// </summary>
public class TownReach : MonoBehaviour
{
    public static float Reach => GameSettings.Graphics == GameSettings.Preset.Ultra ? 1100f : GameSettings.Graphics == GameSettings.Preset.High ? 800f : GameSettings.Graphics == GameSettings.Preset.Medium ? 600f : 450f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded += (s, m) => Attach();
        Attach();
    }

    static void Attach()
    {
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            if (root.name == "Towns" && root.GetComponent<TownReach>() == null) root.AddComponent<TownReach>();
    }

    Renderer[] rs;
    Bounds[] bounds;
    bool[] hidden;
    int cursor;

    void Start()
    {
        rs = GetComponentsInChildren<Renderer>(false);
        bounds = new Bounds[rs.Length];
        hidden = new bool[rs.Length];
        for (int i = 0; i < rs.Length; i++)
        {
            bounds[i] = rs[i].bounds;
            // small things (people, signs, poles, bins) cast no shadow: the town had ~300 shadow casters within 40 m
            var e = bounds[i].extents;
            if (Mathf.Max(e.x, Mathf.Max(e.y, e.z)) < 0.6f) rs[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    void Update()
    {
        var cam = Camera.main;
        if (cam == null || rs == null || rs.Length == 0) return;
        var p = cam.transform.position;
        float r2 = Reach * Reach;
        int n = Mathf.Min(rs.Length, 700);
        for (int k = 0; k < n; k++)
        {
            if (cursor >= rs.Length) cursor = 0;
            int i = cursor++;
            var r = rs[i];
            if (r == null) continue;
            bool far = bounds[i].SqrDistance(p) > r2;
            if (far) { if (!hidden[i] && r.enabled) { r.enabled = false; hidden[i] = true; } }
            else if (hidden[i]) { r.enabled = true; hidden[i] = false; }
        }
    }

    void OnDisable()
    {
        if (rs == null) return;
        for (int i = 0; i < rs.Length; i++) if (hidden[i] && rs[i] != null) { rs[i].enabled = true; hidden[i] = false; }
    }
}

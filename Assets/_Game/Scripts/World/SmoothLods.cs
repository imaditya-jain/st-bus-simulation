using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Detail levels change smoothly (user, 2026-12-17: "smoothly load graphics as frame loads as per industry standards"):
/// every LOD group of a loaded scene cross-fades - URP's dithered LOD cross-fade, over 0.45 s - instead of popping from one
/// level to the next or out of sight. The tree prefabs (TreeFix) and the traffic (TrafficFactory) are set where they are
/// made. Runs once per scene, under the loading screen.
/// </summary>
public static class SmoothLods
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        LODGroup.crossFadeAnimationDuration = 0.45f;
        SceneManager.sceneLoaded += (s, m) => Apply(s);
        Apply(SceneManager.GetActiveScene());
    }

    public static void Apply(Scene s)
    {
        if (!s.IsValid() || !s.isLoaded) return;
        int n = 0;
        foreach (var root in s.GetRootGameObjects())
            foreach (var lg in root.GetComponentsInChildren<LODGroup>(true))
                if (lg.fadeMode != LODFadeMode.CrossFade) { lg.fadeMode = LODFadeMode.CrossFade; lg.animateCrossFading = true; n++; }
        if (n > 0) Debug.Log($"SmoothLods: {n} LOD groups cross-fade in {s.name}");
    }
}

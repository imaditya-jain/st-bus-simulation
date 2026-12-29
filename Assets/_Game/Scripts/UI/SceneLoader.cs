using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Loads a scene behind a loading screen (progress bar and a driving tip), then fades into it.
/// Use SceneLoader.Load("MainMenu") instead of SceneManager.LoadScene everywhere.
/// </summary>
public class SceneLoader : MonoBehaviour
{
    static SceneLoader running;

    static readonly string[] Tips =
    {
        "Stop inside the painted bay and open the door to let passengers on and off.",
        "Ordinary buses stop at every village. Semi-fast and non-stop buses only stop at city stands.",
        "Brake gently with passengers on board: harsh braking costs points.",
        "The fare depends on the distance and the bus type, just like on the real road.",
        "Overtake only when the oncoming lane is clear. Slow tractors are common on state roads.",
        "Turn on your indicator before you pull out of a stop.",
        "At night the headlights come on by themselves. Rain makes the road slippery.",
        "Earn money on every trip to unlock the Hirkani, Shivshahi and other buses.",
    };

    public static void Load(string scene)
    {
        if (running != null) return;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        var go = new GameObject("SceneLoader");
        DontDestroyOnLoad(go);
        running = go.AddComponent<SceneLoader>();
        running.StartCoroutine(running.Run(scene));
    }

    IEnumerator Run(string scene)
    {
        var canvas = UiKit.NewCanvas("LoadingCanvas", 200, transform);
        var group = UiKit.Group(canvas.gameObject);
        UiKit.Fill(canvas, UiKit.Bg, "Bg");
        const float BarW = 720f;
        Image bar;
        Text pctText = null;
        // Strada's loading screen: the world (the key art, or the plain dark), the title top left, the bus and the route top
        // right, the controls bottom left, "Preparing the road" with its percentage over a thin amber bar bottom right
        UiKit.KeyArt(canvas);
        {
            var bus = BusCatalog.Get(SessionConfig.BusId);
            var route = BusCatalog.GetRoute(SessionConfig.RouteId);
            bool world = scene.StartsWith("World_");
            UiKit.StradaFrame(canvas, world && bus != null ? bus.name : "ST Bus", world && route != null ? route.name : "Main menu");
            var st = UiKit.StradaStatus(canvas, world ? "Preparing the road" : "Loading");
            bar = st.fill; pctText = st.pct;
            bar.rectTransform.sizeDelta = new Vector2(0f, bar.rectTransform.sizeDelta.y);
            var tip = UiKit.Label(canvas, Tips[Random.Range(0, Tips.Length)], 24, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.75f));
            UiKit.Place(tip.rectTransform, 0.04f, 0.13f, 0.62f, 0.19f);
        }
        float barH = bar.rectTransform.sizeDelta.y;

        yield return UiKit.Fade(group, 0f, 1f, 0.2f);

        // behind the loading screen the load may take 50 ms of a frame (the default BelowNormal gives it ~4 ms: a route
        // scene's ~1 500 city meshes took minutes to come in)
        var priority = Application.backgroundLoadingPriority;
        Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.High;
        float t0 = Time.realtimeSinceStartup;
        var op = SceneManager.LoadSceneAsync(scene);
        op.allowSceneActivation = false;
        float shown = 0f;
        while (op.progress < 0.9f || shown < 0.99f)
        {
            float target = Mathf.Clamp01(op.progress / 0.9f);
            shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * 1.6f);
            if (pctText != null) { bar.fillAmount = shown; bar.rectTransform.sizeDelta = new Vector2(420f, barH); pctText.text = Mathf.RoundToInt(shown * 100f) + "%"; }
            else bar.rectTransform.sizeDelta = new Vector2(BarW * shown, barH);
            yield return null;
        }
        float tData = Time.realtimeSinceStartup - t0;
        op.allowSceneActivation = true;
        while (!op.isDone) yield return null;
        float tActive = Time.realtimeSinceStartup - t0;
        yield return null;                                       // let the new scene's Start() run under the cover
        Application.backgroundLoadingPriority = priority;
        Debug.Log($"LOADTIME {scene}: data read {tData:0.0} s, activated {tActive:0.0} s, first frame {Time.realtimeSinceStartup - t0:0.0} s");
        yield return UiKit.Fade(group, 1f, 0f, 0.35f);
        running = null;
        Destroy(gameObject);
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Boot scene: loads settings and progress and plays a short animated intro (red and yellow ST stripes sweep in,
/// the logo settles, the tagline fades up), about two seconds, skippable with a tap. Then the main menu loads.
/// </summary>
public class BootLoader : MonoBehaviour, IPointerClickHandler
{
    public string nextScene = "MainMenu";
    bool skip, leaving;

    IEnumerator Start()
    {
        GameSettings.Load();
        GameSettings.Apply();
        SaveSystem.Load();
        UiKit.EnsureEventSystem();

        var canvas = UiKit.NewCanvas("IntroCanvas", 0, transform);
        var bg = UiKit.Fill(canvas, Color.black, "Bg");
        bg.gameObject.AddComponent<TapCatcher>().owner = this;

        // two stripes that sweep in from opposite sides
        var red = UiKit.Area(canvas, "Red", 0f, 0.555f, 0f, 0.565f).gameObject.AddComponent<Image>(); red.color = UiKit.Red;
        var yel = UiKit.Area(canvas, "Yellow", 1f, 0.540f, 1f, 0.548f).gameObject.AddComponent<Image>(); yel.color = UiKit.Selected;
        red.raycastTarget = yel.raycastTarget = false;

        var logo = UiKit.Label(canvas, "ST BUS SIM", 170, TextAnchor.MiddleCenter, Color.white, -1f, true);
        UiKit.Place(logo.rectTransform, 0f, 0.57f, 1f, 0.80f);
        var logoGroup = UiKit.Group(logo.gameObject); logoGroup.alpha = 0f;
        var tag = UiKit.Label(canvas, "S T A T E   T R A N S P O R T   S I M U L A T O R", 30, TextAnchor.MiddleCenter, UiKit.Selected);
        UiKit.Place(tag.rectTransform, 0f, 0.46f, 1f, 0.53f);
        var tagGroup = UiKit.Group(tag.gameObject); tagGroup.alpha = 0f;
        var note = UiKit.Label(canvas, "A fan-made game. Not affiliated with MSRTC.", 24, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.35f));
        UiKit.Place(note.rectTransform, 0f, 0.04f, 1f, 0.10f);
        var tap = UiKit.Label(canvas, "TAP TO SKIP", 24, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.35f), -1f, true);
        UiKit.Place(tap.rectTransform, 0.8f, 0.04f, 0.98f, 0.10f);

        // 0.0 - 0.6 s: stripes sweep across
        for (float t = 0f; t < 0.6f && !skip; t += Time.unscaledDeltaTime)
        {
            float k = 1f - Mathf.Pow(1f - t / 0.6f, 3f);
            red.rectTransform.anchorMax = new Vector2(k, 0.565f);
            yel.rectTransform.anchorMin = new Vector2(1f - k, 0.540f);
            yield return null;
        }
        red.rectTransform.anchorMax = new Vector2(1f, 0.565f);
        yel.rectTransform.anchorMin = new Vector2(0f, 0.540f);

        // 0.6 - 1.3 s: logo settles from slightly larger, tagline fades up
        for (float t = 0f; t < 0.7f && !skip; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / 0.7f);
            logoGroup.alpha = k;
            float s = Mathf.Lerp(1.08f, 1f, k);
            logo.rectTransform.localScale = new Vector3(s, s, 1f);
            tagGroup.alpha = Mathf.Clamp01((t - 0.3f) / 0.4f);
            yield return null;
        }
        logoGroup.alpha = 1f; tagGroup.alpha = 1f; logo.rectTransform.localScale = Vector3.one;

        for (float t = 0f; t < 0.9f && !skip; t += Time.unscaledDeltaTime) yield return null;
        Leave();
    }

    void Leave()
    {
        if (leaving) return;
        leaving = true;
        SceneLoader.Load(nextScene);
    }

    public void OnPointerClick(PointerEventData e) { skip = true; }
    public void Skip() { skip = true; }

    /// <summary>Receives taps on the full-screen background.</summary>
    class TapCatcher : MonoBehaviour, IPointerClickHandler
    {
        public BootLoader owner;
        public void OnPointerClick(PointerEventData e) { owner.Skip(); }
    }
}

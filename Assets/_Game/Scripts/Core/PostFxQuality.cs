using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Colour grading and glow follow the graphics preset, or the player's own choice for each (Settings > EFFECTS):
/// Low = off (fastest), Medium = grading and vignette, High = also bloom. Sits on the global post-processing Volume that
/// the scene builders add; ColorGrade sets the colours themselves by the hour and the weather.
/// </summary>
[RequireComponent(typeof(Volume))]
public class PostFxQuality : MonoBehaviour
{
    Volume volume;
    int applied = -1;                   // GameSettings.Version this was last set for
    int cameras = -1;

    void Awake() { volume = GetComponent<Volume>(); }

    void Update()
    {
        // again when the player changes a setting, and when a camera has come or gone (a mirror, the reflections)
        if (applied == GameSettings.Version && cameras == Camera.allCamerasCount) return;
        applied = GameSettings.Version; cameras = Camera.allCamerasCount;
        bool grade = GameSettings.Level(GameSettings.Effect.Grading) > 0, glow = GameSettings.Level(GameSettings.Effect.Glow) > 0;
        bool on = grade || glow;
        volume.weight = on ? 1f : 0f;
        var profile = volume.profile;                                           // this scene's own copy, the asset untouched
        // bloom (and the HDR buffers it wants) only on High: on a phone at 60 fps it is the costliest pass after the shadows
        if (profile != null)
        {
            // glow without grading: the picture's colours as they are drawn
            foreach (var c in profile.components) if (c != null && !(c is Bloom)) c.active = grade;
            if (profile.TryGet<Bloom>(out var bloom))
            {
                bloom.active = glow;
                bool full = GameSettings.Level(GameSettings.Effect.Glow) == 2;
                bloom.highQualityFiltering.Override(full);                      // Ultra: the wide glow without its blocky steps
                bloom.downscale.Override(full ? BloomDownscaleMode.Half : BloomDownscaleMode.Quarter);   // else the glow from a quarter-size picture: a phone's cheap bloom
                // the glow is for lamps (a lens's own light, ~2-5), not for a surface the headlights burn white a few metres
                // ahead: unclamped, a car's tail or the people at the stand (100+) had spread a white haze over the view
                bloom.clamp.Override(6f);
            }
        }
        foreach (var cam in Camera.allCameras)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            // the post pass on the player's own camera only, never on a mirror's texture
            if (data != null) data.renderPostProcessing = on && cam.targetTexture == null;
            // edges smoothed by FXAA (MSAA is off: its full-size resolve was the costliest pass on the phone's GPU)
            if (data != null && cam.targetTexture == null)
            {
                data.antialiasing = on ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;
                data.antialiasingQuality = AntialiasingQuality.Medium;
            }
        }
    }
}

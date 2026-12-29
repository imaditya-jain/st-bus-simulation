using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Colour grading follows the graphics preset: Low = off (fastest), Medium = grading and vignette,
/// High = also bloom. Sits on the global post-processing Volume that the scene builders add.
/// </summary>
[RequireComponent(typeof(Volume))]
public class PostFxQuality : MonoBehaviour
{
    Volume volume;
    GameSettings.Preset applied = (GameSettings.Preset)(-1);

    void Awake() { volume = GetComponent<Volume>(); }

    void Update()
    {
        if (applied == GameSettings.Graphics) return;
        applied = GameSettings.Graphics;
        bool on = applied != GameSettings.Preset.Low;
        volume.weight = on ? 1f : 0f;
        // bloom (and the HDR buffers it wants) only on High: on a phone at 60 fps it is the costliest pass after the shadows
        if (volume.profile != null && volume.profile.TryGet<Bloom>(out var bloom))
        {
            bloom.active = applied >= GameSettings.Preset.High;
            bloom.highQualityFiltering.Override(false);
            bloom.downscale.Override(BloomDownscaleMode.Quarter);       // the glow from a quarter-size picture: a phone's cheap bloom
            // the glow is for lamps (a lens's own light, ~2-5), not for a surface the headlights burn white a few metres
            // ahead: unclamped, a car's tail or the people at the stand (100+) had spread a white haze over the view
            bloom.clamp.Override(6f);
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

using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Development check pictures of the menus (PlayShotsRunner with MENU=1): the title screen, the hub and the settings
/// panel, with the overlay canvases drawn into the picture; the HUD layout check runs on each screen too.
/// Saved to Logs/shots/menu_*.png.
/// </summary>
public class MenuShots : MonoBehaviour
{
    IEnumerator Start()
    {
        Directory.CreateDirectory("Logs/shots");
        yield return new WaitForSecondsRealtime(6f);
        yield return Snap("menu_title");
        var mm = FindAnyObjectByType<MainMenuUI>();
        if (mm != null) { mm.SendMessage("ShowModes", SendMessageOptions.DontRequireReceiver); for (int k = 0; k < 40; k++) yield return null; }
        yield return Snap("menu_modes");
        var menu = FindAnyObjectByType<MainMenuUI>();
        if (menu != null) menu.SendMessage("ShowHub", false, SendMessageOptions.DontRequireReceiver);
        yield return new WaitForSecondsRealtime(2f);
        HudLayoutCheck.Run("menu hub");
        yield return Snap("menu_hub");
        // the garage look of an AC coach and the sleeper (BusSkin), then back to the ordinary bus
        var backdrop = FindAnyObjectByType<MenuBackdrop>();
        if (backdrop != null)
        {
            backdrop.SetView(MenuBackdrop.View.Garage);
            var menuCanvas = GameObject.Find("MenuCanvas");
            if (menuCanvas != null) menuCanvas.SetActive(false);      // the bus alone in these pictures
            foreach (var id in new[] { "shivneri", "shivshahi", "shivai", "shayanyaan", "hirkani", "lalpari" })
            {
                backdrop.Show(BusCatalog.Get(id), null);
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Snap("menu_bus_" + id);
            }
            if (menuCanvas != null) menuCanvas.SetActive(true);
            backdrop.SetView(MenuBackdrop.View.Menu);
        }
        var canvas = GameObject.Find("MenuCanvas");
        if (canvas != null)
        {
            var panel = SettingsPanel.Show(canvas.transform, null, true);
            yield return new WaitForSecondsRealtime(1f);
            HudLayoutCheck.Run("settings");
            yield return Snap("menu_settings");
            // the page with the graphics effects one by one
            foreach (var b in panel.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                bool it = false;
                foreach (var label in b.GetComponentsInChildren<UnityEngine.UI.Text>(true)) it |= label.text == "EFFECTS";
                if (!it) continue;
                b.onClick.Invoke();
                yield return new WaitForSecondsRealtime(0.6f);
                HudLayoutCheck.Run("settings effects");
                yield return Snap("menu_settings_effects");
                break;
            }
            Destroy(panel);
        }
        Debug.Log("MENUSHOTS: done");
        UnityEditorBridge.Quit?.Invoke();
    }

    IEnumerator Snap(string name)
    {
        for (int k = 0; k < 20; k++) yield return null;
        var cam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
        if (cam == null) yield break;
        // the interface is drawn by a camera of its own and laid over the 3D picture, which alone is graded: as in the game
        var uiGo = new GameObject("UiCamera"); var ui = uiGo.AddComponent<Camera>(); ui.nearClipPlane = 0.1f; ui.farClipPlane = 5f;
        uiGo.transform.position = new Vector3(0f, -5000f, 0f);
        ui.enabled = false; ui.clearFlags = CameraClearFlags.SolidColor; ui.backgroundColor = Color.clear; ui.allowHDR = false;
        ui.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        var uiRt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); ui.targetTexture = uiRt;
        var moved = new System.Collections.Generic.List<Canvas>();
        foreach (var cv in FindObjectsByType<Canvas>())
            if (cv.isRootCanvas && cv.renderMode == RenderMode.ScreenSpaceOverlay) { cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = ui; cv.planeDistance = 0.5f; moved.Add(cv); }
        Canvas.ForceUpdateCanvases();
        var rt = new RenderTexture(1280, 720, 24);
        var prev = cam.targetTexture;
        // at the end of LateUpdate, when the land's plants have been handed in for the frame (see GfxShots)
        var late = gameObject.GetComponent<LateShot>(); if (late == null) late = gameObject.AddComponent<LateShot>();
        bool taken = false;
        late.Now = () => { cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev; Canvas.ForceUpdateCanvases(); ui.Render(); taken = true; };
        while (!taken) yield return null;
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
        RenderTexture.active = uiRt;
        var top = new Texture2D(1280, 720, TextureFormat.RGBA32, false);
        top.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); top.Apply();
        Color[] below = tex.GetPixels(), above = top.GetPixels();
        for (int i = 0; i < below.Length; i++) below[i] = (below[i].linear * (1f - above[i].a) + above[i].linear).gamma;     // blended as light, as in Linear colour
        tex.SetPixels(below); tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes($"Logs/shots/{name}.png", tex.EncodeToPNG());
        Destroy(tex); rt.Release();
        foreach (var cv in moved) { cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.worldCamera = null; }
        Destroy(uiGo); Destroy(top); uiRt.Release();
    }
}

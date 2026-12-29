using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The 3D scene behind the main menu and the garage: the chosen bus parked on a road.
///   Menu      the camera circles slowly at a distance
///   Garage    closer; drag to turn around the bus; it keeps turning slowly when you let go
///   Interior  inside the bus, among the seats; drag to look around
/// Also opens and closes the door, switches the headlights, sounds the horn, and renders a picture of every bus
/// (each paint scheme, from the same front three-quarter angle) for the garage cards.
/// </summary>
public class MenuBackdrop : MonoBehaviour
{
    public enum View { Menu, Garage, Interior }

    public Transform bus;
    public Camera cam;
    public float radius = 12.5f;
    public float height = 3.2f;
    public float degreesPerSecond = 5f;
    public Vector3 lookOffset = new Vector3(0f, 1.5f, 0f);

    public View Current { get; private set; } = View.Menu;
    public bool DoorOpen { get; private set; }
    public bool LightsOn { get; private set; }

    float angle = 205f, lookYaw, lookPitch, lastDrag = -10f, door;
    float camRadius, camHeight;
    Renderer[] bodyRenderers, accentRenderers;
    Material[] headMats;
    TextMesh destination;
    Transform doorPivot;
    Quaternion doorClosed;
    AudioSource audioSource;

    void Awake()
    {
        if (cam == null) cam = Camera.main;
        if (bus == null)
        {
            var b = GameObject.Find("Bus_Lalpari_Placeholder");
            if (b != null) bus = b.transform;
        }
        camRadius = radius; camHeight = height;
        if (bus == null) return;
        var body = new List<Renderer>();
        var accent = new List<Renderer>();
        var heads = new List<Material>();
        foreach (var r in bus.GetComponentsInChildren<Renderer>(true))
        {
            var m = r.sharedMaterial;
            if (m == null) continue;
            if (m.name == "Bus_Red") body.Add(r);
            else if (m.name == "Bus_Yellow") accent.Add(r);
            if (r.name == "Headlight") { var inst = r.material; inst.EnableKeyword("_EMISSION"); heads.Add(inst); }
        }
        bodyRenderers = body.ToArray();
        accentRenderers = accent.ToArray();
        headMats = heads.ToArray();
        foreach (var t in bus.GetComponentsInChildren<TextMesh>(true))
            if (t.name == "DestText") destination = t;
        doorPivot = bus.Find("Door_Front");
        if (doorPivot != null) doorClosed = doorPivot.localRotation;
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 0f; audioSource.playOnAwake = false;
    }

    // ------------------------------------------------------------------ look

    public void Show(BusOption option, string toCity)
    {
        if (bus == null) return;
        foreach (var r in bodyRenderers) Tint(r, option.body);
        foreach (var r in accentRenderers) Tint(r, option.accent);
        BusSkin.Apply(bus, option);      // AC coach / sleeper looks, the roof AC unit, the roof carrier
        if (!string.IsNullOrEmpty(toCity)) DestBoard.Apply(bus, toCity);
        var parts = GfxDirector.Instance != null ? GfxDirector.Instance.GetComponent<BusDetail>() : null;
        if (parts != null) parts.Refit();
    }

    static void Tint(Renderer r, Color c)
    {
        var m = r.material;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    public void SetView(View v)
    {
        Current = v;
        lookYaw = lookPitch = 0f;
    }

    /// <summary>Finger drag on the empty part of the garage screen (pixels).</summary>
    public void Drag(Vector2 delta)
    {
        lastDrag = Time.unscaledTime;
        if (Current == View.Interior)
        {
            lookYaw = Mathf.Clamp(lookYaw + delta.x * 0.15f, -150f, 150f);
            lookPitch = Mathf.Clamp(lookPitch - delta.y * 0.12f, -30f, 30f);
        }
        else angle += delta.x * 0.25f;
    }

    public void ToggleDoor() => DoorOpen = !DoorOpen;

    public void ToggleLights()
    {
        LightsOn = !LightsOn;
        foreach (var m in headMats) m.SetColor("_EmissionColor", LightsOn ? new Color(1f, 0.95f, 0.75f) * 2.5f : Color.black);
    }

    public void Horn() => audioSource.PlayOneShot(SoundBank.Get("horn_loop"), 0.8f);

    void LateUpdate()
    {
        if (bus == null || cam == null) return;
        float dt = Time.deltaTime;

        // door swings open outwards
        if (doorPivot != null)
        {
            door = Mathf.MoveTowards(door, DoorOpen ? 1f : 0f, dt / 0.8f);
            doorPivot.localRotation = doorClosed * Quaternion.Euler(0f, 100f * Mathf.SmoothStep(0f, 1f, door), 0f);
        }

        if (Current == View.Interior)
        {
            // standing in the aisle near the back, looking towards the driver
            var eye = bus.TransformPoint(new Vector3(0.15f, 2.45f, -3.8f));
            var rot = bus.rotation * Quaternion.Euler(4f + lookPitch, lookYaw, 0f);
            cam.transform.SetPositionAndRotation(eye, rot);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 70f, 4f * dt);
            return;
        }

        bool garage = Current == View.Garage;
        if (Time.unscaledTime - lastDrag > 2f) angle += (garage ? 9f : degreesPerSecond) * dt;   // keeps turning gently
        camRadius = Mathf.Lerp(camRadius, garage ? 10.5f : radius, 3f * dt);
        camHeight = Mathf.Lerp(camHeight, garage ? 2.6f : height, 3f * dt);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, garage ? 46f : 42f, 3f * dt);
        var target = bus.position + lookOffset;
        var dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        float bob = garage ? 0f : Mathf.Sin(Time.time * 0.4f) * 0.25f;
        cam.transform.position = target + dir * camRadius + Vector3.up * (camHeight - lookOffset.y + bob);
        cam.transform.LookAt(target);
    }

    // ------------------------------------------------------------------ pictures for the garage

    /// <summary>Renders one picture per bus type (front three-quarter view) and puts the bus back as it was.</summary>
    public Dictionary<string, RenderTexture> RenderPictures(BusOption current, string toCity)
    {
        var pics = new Dictionary<string, RenderTexture>();
        if (bus == null || cam == null) return pics;
        var go = new GameObject("PictureCamera");
        var pc = go.AddComponent<Camera>();
        pc.CopyFrom(cam);
        pc.enabled = false;
        pc.fieldOfView = 32f;
        pc.clearFlags = CameraClearFlags.SolidColor;
        pc.backgroundColor = new Color(0.10f, 0.12f, 0.16f, 1f);
        var centre = bus.position + new Vector3(0f, 1.6f, 0f);
        go.transform.position = centre + Quaternion.Euler(0f, 145f, 0f) * Vector3.forward * 19f + Vector3.up * 2.2f;
        go.transform.LookAt(centre);
        bool fog = RenderSettings.fog;
        RenderSettings.fog = false;
        foreach (var option in BusCatalog.Buses)
        {
            Show(option, toCity);
            var rt = new RenderTexture(512, 288, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2, name = "Picture_" + option.id };
            pc.targetTexture = rt;
            pc.Render();
            pc.targetTexture = null;
            pics[option.id] = rt;
        }
        RenderSettings.fog = fog;
        Destroy(go);
        Show(current, toCity);
        return pics;
    }
}

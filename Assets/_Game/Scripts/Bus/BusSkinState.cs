using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What BusSkin changed on the bus when it put a downloaded body on it (renderers hidden, parts moved, the collider, the
/// seat layout, the wheels hung under the physics wheels), so that dressing the bus for another service puts it all back.
/// </summary>
public class BusSkinState : MonoBehaviour
{
    public readonly List<Renderer> hidden = new List<Renderer>();
    public readonly List<(Transform t, Vector3 pos, Quaternion rot)> moved = new List<(Transform, Vector3, Quaternion)>();
    public readonly List<GameObject> added = new List<GameObject>();
    public readonly List<(Transform t, Vector3 scale)> scaled = new List<(Transform, Vector3)>();
    public bool colliderSaved; public Vector3 colCenter, colSize;
    public bool seatsSaved; public float floorY, firstRowZ, rowPitch; public Vector3 doorEntry, doorApproach;

    public void Restore()
    {
        CameraRig.EyeOverride = null;
        foreach (var r in hidden) if (r != null) r.enabled = true;
        hidden.Clear();
        foreach (var (t, pos, rot) in moved) if (t != null) { t.localPosition = pos; t.localRotation = rot; }
        moved.Clear();
        foreach (var (t, scale) in scaled) if (t != null) t.localScale = scale;
        scaled.Clear();
        foreach (var g in added) if (g != null) { g.transform.SetParent(null, false); if (Application.isPlaying) Destroy(g); else DestroyImmediate(g); }
        added.Clear();
        var box = GetComponent<BoxCollider>();
        if (colliderSaved && box != null) { box.center = colCenter; box.size = colSize; }
        colliderSaved = false;
        var seats = GetComponent<BusSeats>();
        if (seatsSaved && seats != null)
        {
            seats.floorY = floorY; seats.firstRowZ = firstRowZ; seats.rowPitch = rowPitch;
            seats.doorEntryLocal = doorEntry; seats.doorApproachLocal = doorApproach;
            seats.SetCapacity(seats.capacity);
        }
        seatsSaved = false;
    }
}

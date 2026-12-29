using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A stop zone (trigger box) at one bay or roadside pull-out. The stop counts when the bus is inside,
/// slower than 1 km/h, doors open and roughly parallel to the zone. The zone's forward (blue axis)
/// is the direction the bus should face.
/// Several bays of one stand share a stopId: serving any bay serves the stand.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class BusStop : MonoBehaviour
{
    public string stopId = "WARDHA";
    public string displayName = "Wardha Bus Stand";
    public string bayLabel = "Bay 1";
    [Tooltip("Required stops must be served on this service (Ordinary serves all).")]
    public bool required = true;
    [Tooltip("A roadside village stop: only Ordinary services serve it.")]
    public bool villageStop;
    public int order = 1;

    [Header("Passengers")]
    [Tooltip("City size weight: how many people wait here (Nagpur 10, Wardha 5, village 1).")]
    public int population = 3;
    public Transform[] waitPoints;     // where people stand while waiting (platform / shelter)
    public Transform exitPoint;        // where people walk to after getting off

    [Header("Detection")]
    public float maxSpeedKmh = 1f;
    public float maxAngle = 25f;
    public float dwellSeconds = 0.4f;

    public static event Action<BusStop> Served;
    static readonly HashSet<string> servedIds = new HashSet<string>();
    public static bool IsServed(string id) => servedIds.Contains(id);
    /// <summary>The stop zone the bus is standing in right now (centre inside the bay), or null.</summary>
    public static BusStop Occupied { get; private set; }

    float timer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        servedIds.Clear(); Served = null; Occupied = null;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) => { servedIds.Clear(); Occupied = null; };   // every new trip starts with nothing served
    }

    void Reset() { GetComponent<BoxCollider>().isTrigger = true; }

    void OnTriggerStay(Collider other)
    {
        var rb = other.attachedRigidbody;
        var bus = rb != null ? rb.GetComponent<BusController>() : null;
        if (bus == null) return;
        bool inside = CentreInside(bus.transform.position);
        if (inside) Occupied = this; else if (Occupied == this) Occupied = null;
        if (servedIds.Contains(stopId)) return;
        var doors = bus.GetComponent<BusDoors>();

        bool ok = bus.SpeedKmh < maxSpeedKmh
                  && doors != null && doors.IsOpen
                  && Vector3.Angle(bus.transform.forward, transform.forward) < maxAngle
                  && CentreInside(bus.transform.position);

        timer = ok ? timer + Time.fixedDeltaTime : 0f;
        if (timer >= dwellSeconds)
        {
            servedIds.Add(stopId);
            Served?.Invoke(this);
        }
    }

    void OnTriggerExit(Collider other)
    {
        timer = 0f;
        var rb = other.attachedRigidbody;
        if (rb != null && rb.GetComponent<BusController>() != null && Occupied == this) Occupied = null;
    }

    bool CentreInside(Vector3 world)
    {
        var box = GetComponent<BoxCollider>();
        var local = box.transform.InverseTransformPoint(world) - box.center;
        return Mathf.Abs(local.x) <= box.size.x * 0.5f && Mathf.Abs(local.z) <= box.size.z * 0.5f;
    }

    void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = IsServed(stopId) ? new Color(0f, 1f, 0f, 0.35f) : new Color(1f, 0.8f, 0f, 0.35f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawCube(box.center, box.size);
    }
}

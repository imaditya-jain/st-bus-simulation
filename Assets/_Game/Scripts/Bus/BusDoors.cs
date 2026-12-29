using UnityEngine;

/// <summary>Hinged doors that swing open/closed. Hinge = the door transform's pivot.</summary>
public class BusDoors : MonoBehaviour
{
    public BusInput input;
    public Transform[] doors;
    public float openAngle = 100f;
    public float duration = 0.8f;

    public bool IsOpen { get; private set; }
    Quaternion[] closed;
    float t;

    void Awake()
    {
        closed = new Quaternion[doors.Length];
        for (int i = 0; i < doors.Length; i++) closed[i] = doors[i].localRotation;
    }

    void OnEnable() { if (input != null) input.DoorToggled += Toggle; }
    void OnDisable() { if (input != null) input.DoorToggled -= Toggle; }

    public void Toggle() => IsOpen = !IsOpen;

    void Update()
    {
        t = Mathf.MoveTowards(t, IsOpen ? 1f : 0f, Time.deltaTime / duration);
        float a = openAngle * Mathf.SmoothStep(0f, 1f, t);
        for (int i = 0; i < doors.Length; i++)
            doors[i].localRotation = closed[i] * Quaternion.Euler(0f, a, 0f);
    }
}

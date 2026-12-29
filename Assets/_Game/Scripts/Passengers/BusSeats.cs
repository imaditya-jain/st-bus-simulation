using UnityEngine;

/// <summary>
/// Seats and door points of one bus, in the bus's local space (+z forward, -x = left, entry door front-left).
/// Seats are generated as 2+2 rows from the front. Change the door and floor numbers when the real model is in.
/// </summary>
public class BusSeats : MonoBehaviour
{
    public int capacity = 44;                                   // Lalpari; see the bus table in the plan
    public float floorY = 1.0f;                                 // passenger feet height inside the bus
    public Vector3 doorApproachLocal = new Vector3(-2.4f, 0f, 3.8f);    // outside, in front of the door
    public Vector3 doorEntryLocal = new Vector3(-0.75f, 1.0f, 3.8f);    // just inside the door
    public float firstRowZ = 2.7f;                             // matches the seat meshes of the placeholder bus
    public float rowPitch = 0.72f;

    static readonly float[] ColumnX = { -0.95f, -0.50f, 0.50f, 0.95f };

    bool[] taken;
    Vector3[] seat;

    public int Free { get; private set; }

    void Awake() { Init(); }

    /// <summary>Different bus type = different number of seats (call before passengers board).</summary>
    public void SetCapacity(int seats) { capacity = seats; Init(); }

    void Init()
    {
        taken = new bool[capacity];
        seat = new Vector3[capacity];
        for (int i = 0; i < capacity; i++)
            seat[i] = new Vector3(ColumnX[i % 4], floorY, firstRowZ - (i / 4) * rowPitch);
        Free = capacity;
    }

    public bool TryReserve(out int index)
    {
        for (int i = 0; i < capacity; i++)
            if (!taken[i]) { taken[i] = true; Free--; index = i; return true; }
        index = -1;
        return false;
    }

    public void Release(int index)
    {
        if (index < 0 || index >= capacity || !taken[index]) return;
        taken[index] = false;
        Free++;
    }

    public Vector3 SeatLocal(int i) => seat[i];
    public Vector3 AisleLocal(int i) => new Vector3(0f, floorY, seat[i].z);
    /// <summary>
    /// The gangway beside the driver's cabin (entry door front-left, the driver front-right): the walk between the aisle
    /// and the door goes through here, so it keeps to the left of the cabin partition and never passes through the
    /// driver's seat (people had walked through the driver's view at the stands). Behind the door, in the aisle's
    /// left half, at the first row.
    /// </summary>
    public Vector3 GangwayLocal => new Vector3(Mathf.Min(-0.35f, doorEntryLocal.x * 0.5f), floorY, Mathf.Min(firstRowZ + 0.4f, doorEntryLocal.z - 0.3f));
    public Vector3 ApproachWorld => transform.TransformPoint(doorApproachLocal);
    public Vector3 EntryWorld => transform.TransformPoint(doorEntryLocal);
}

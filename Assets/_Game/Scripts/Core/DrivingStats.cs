using UnityEngine;

/// <summary>Counts harsh braking while passengers are on board, top speed and distance, for the trip score.</summary>
[RequireComponent(typeof(Rigidbody))]
public class DrivingStats : MonoBehaviour
{
    public float harshBrakeMs2 = 6f;          // deceleration that counts as harsh (m/s^2)
    public int HarshBrakes { get; private set; }
    public float TopSpeedKmh { get; private set; }
    public float DistanceM { get; private set; }

    BusController bus;
    TripManager trip;
    float lastSpeed, cooldown;
    public bool Recording;

    void Start()
    {
        bus = GetComponent<BusController>();
        trip = FindAnyObjectByType<TripManager>();
    }

    void FixedUpdate()
    {
        if (bus == null || !Recording) return;
        float v = bus.SpeedKmh / 3.6f;
        float decel = (lastSpeed - v) / Time.fixedDeltaTime;
        lastSpeed = v;
        cooldown -= Time.fixedDeltaTime;

        TopSpeedKmh = Mathf.Max(TopSpeedKmh, bus.SpeedKmh);
        DistanceM += v * Time.fixedDeltaTime;
        if (decel > harshBrakeMs2 && bus.SpeedKmh > 15f && cooldown <= 0f && trip != null && trip.OnBoard > 0)
        {
            HarshBrakes++;
            cooldown = 2f;
        }
    }
}

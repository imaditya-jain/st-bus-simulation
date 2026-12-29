using UnityEngine;

/// <summary>
/// Seats people in a vehicle that is placed in the scene (the buses in the stand bays, the ones that come and go): set by
/// StandBuilder with the vehicle's seat layout (Occupants), filled when the scene starts. pick: which ready-made filling
/// (-1: any).
/// </summary>
public class SeatedPeople : MonoBehaviour
{
    public string layout = "parked";
    public int pick = -1;

    void Start()
    {
        var factory = FindAnyObjectByType<PassengerFactory>();
        Occupants.Fill(gameObject, layout, factory != null ? factory.placeholderMaterial : null, pick);
    }
}

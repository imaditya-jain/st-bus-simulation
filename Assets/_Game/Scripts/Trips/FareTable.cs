using System;
using UnityEngine;

[Serializable]
public class FareService
{
    public string id;
    public string name;
    public float ratePerStage;
    public float correction = 1f;   // per-service fix after comparing real MSRTC fares on long routes
}

[Serializable]
public class FareData
{
    public float stageKm = 6f;
    public float childFactor = 0.5f;
    public FareService[] services;
}

/// <summary>
/// Ticket price = number of 6 km stages x the per-stage rate for the bus type, rounded to the nearest rupee.
/// Child = about half the adult fare. Rates live in Resources/fares.json so they can be updated when MSRTC revises fares.
/// </summary>
public static class FareTable
{
    static FareData data;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { data = null; }

    public static FareData Data
    {
        get { if (data == null) Load(); return data; }
    }

    public static void Load()
    {
        var text = Resources.Load<TextAsset>("fares");
        data = text != null ? JsonUtility.FromJson<FareData>(text.text) : null;
        if (data == null || data.services == null || data.services.Length == 0)
        {
            Debug.LogWarning("fares.json missing or empty, using built-in Lalpari rate.");
            data = new FareData { services = new[] { new FareService { id = "ordinary", name = "Ordinary", ratePerStage = 11.40f } } };
        }
    }

    public static FareService Service(string id)
    {
        foreach (var s in Data.services) if (s.id == id) return s;
        return Data.services[0];
    }

    /// <summary>ceil(km / 6), at least 1. The small offset stops 78.0000001 km becoming 14 stages.</summary>
    public static int Stages(float km) => Mathf.Max(1, Mathf.CeilToInt(km / Data.stageKm - 0.001f));

    static int RoundHalfUp(float v) => Mathf.FloorToInt(v + 0.5f);

    public static int Adult(string serviceId, float km)
    {
        var s = Service(serviceId);
        return RoundHalfUp(Stages(km) * s.ratePerStage * s.correction);
    }

    public static int Child(string serviceId, float km) => RoundHalfUp(Adult(serviceId, km) * Data.childFactor);

    public static int Fare(string serviceId, float km, bool child) => child ? Child(serviceId, km) : Adult(serviceId, km);
}

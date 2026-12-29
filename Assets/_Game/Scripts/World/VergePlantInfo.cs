using UnityEngine;

/// <summary>A roadside plant prefab's kind and real height range (VergeImport makes them, VergePlants draws them).</summary>
public class VergePlantInfo : MonoBehaviour
{
    public int kind;          // 0 shrub, 1 weeds / flowers, 2 grass, 3 rock / stump, 4 dry branches
    public float h0 = 0.5f, h1 = 1f;
}

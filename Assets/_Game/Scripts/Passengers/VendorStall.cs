using UnityEngine;

/// <summary>A roadside stall at a stop (tea, vada pav, fruit, peanuts and chikki); Vendors puts its seller there.</summary>
public class VendorStall : MonoBehaviour
{
    public int kind;                     // 0 tea, 1 vada pav, 2 fruit, 3 peanuts and chikki
    public string stopId;

    public static readonly string[] Calls =
    {
        "Chaha! Garam chaha! (Hot tea!)",
        "Vada pav! Garam vada pav! (Hot vada pav!)",
        "Keli, peru, santra! (Bananas, guavas, oranges!)",
        "Shengdana, chikki! Pani bottle! (Peanuts, chikki, water!)",
    };
}

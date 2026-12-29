using UnityEngine;

/// <summary>
/// The bus's destination board, in Marathi like real MSRTC buses: an orange LED texture per city from
/// Resources/DestBoards (made by tools/make_art.py) on the quad named DestQuad. Falls back to the English TextMesh.
/// </summary>
public static class DestBoard
{
    public static void Apply(Transform bus, string city)
    {
        if (bus == null || string.IsNullOrEmpty(city)) return;
        string id = city.Trim().ToUpperInvariant();
        var tex = Resources.Load<Texture2D>("DestBoards/" + id);
        Renderer quad = null;
        TextMesh text = null;
        foreach (var r in bus.GetComponentsInChildren<Renderer>(true)) if (r.name == "DestQuad") quad = r;
        foreach (var t in bus.GetComponentsInChildren<TextMesh>(true)) if (t.name == "DestText") text = t;
        if (text != null) text.text = id;
        if (quad == null || tex == null)
        {
            if (quad != null) quad.enabled = false;
            if (text != null) text.GetComponent<Renderer>().enabled = true;
            return;
        }
        var m = quad.material;                           // instance
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", tex);
        quad.enabled = true;
        if (text != null) text.GetComponent<Renderer>().enabled = false;
    }
}

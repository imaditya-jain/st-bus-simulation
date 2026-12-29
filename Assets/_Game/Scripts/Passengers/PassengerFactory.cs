using UnityEngine;

/// <summary>
/// Creates passengers. Uses prefabs from Resources/Passengers (made by ST Bus Sim > 6b from Mixamo files);
/// when there are none it builds a person with HumanBuilder (men, women in sarees, elders, children, students)
/// that walks, climbs the step and sits with bent knees.
/// </summary>
public class PassengerFactory : MonoBehaviour
{
    public Material placeholderMaterial;   // any lit material; tinted per passenger

    GameObject[] prefabs;

    static readonly Color[] Shirts =
    {
        new Color(0.80f, 0.20f, 0.18f), new Color(0.15f, 0.35f, 0.70f), new Color(0.90f, 0.75f, 0.15f),
        new Color(0.20f, 0.55f, 0.30f), new Color(0.85f, 0.85f, 0.80f), new Color(0.50f, 0.25f, 0.55f),
        new Color(0.95f, 0.50f, 0.15f), new Color(0.25f, 0.25f, 0.30f),
    };
    static readonly Color[] Skins =
    {
        new Color(0.55f, 0.38f, 0.26f), new Color(0.45f, 0.30f, 0.20f), new Color(0.65f, 0.47f, 0.33f), new Color(0.36f, 0.24f, 0.16f),
    };

    void Awake() { prefabs = Resources.LoadAll<GameObject>("Passengers"); }

    public PassengerAgent Create(Vector3 position, Quaternion rotation, bool child)
    {
        GameObject go;
        if (prefabs != null && prefabs.Length > 0)
        {
            go = Instantiate(prefabs[Random.Range(0, prefabs.Length)], position, rotation);
        }
        else
        {
            go = HumanBuilder.Create(HumanBuilder.RandomKind(child), placeholderMaterial);
            go.transform.SetPositionAndRotation(position, rotation);
        }
        go.name = child ? "Passenger_Child" : "Passenger";
        var agent = go.GetComponent<PassengerAgent>();
        if (agent == null) agent = go.AddComponent<PassengerAgent>();
        agent.child = child;
        return agent;
    }

    GameObject BuildPlaceholder()
    {
        var root = new GameObject("Passenger");
        var vis = new GameObject("Visual").transform;
        vis.SetParent(root.transform, false);

        float height = Random.Range(0.92f, 1.08f);
        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.transform.SetParent(vis, false);
        body.transform.localScale = new Vector3(0.42f, 0.78f * height, 0.30f);
        body.transform.localPosition = new Vector3(0f, 0.78f * height, 0f);
        Tint(body, Shirts[Random.Range(0, Shirts.Length)]);

        var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.transform.SetParent(vis, false);
        head.transform.localScale = Vector3.one * 0.24f;
        head.transform.localPosition = new Vector3(0f, 1.72f * height, 0f);
        Tint(head, Skins[Random.Range(0, Skins.Length)]);

        foreach (var c in root.GetComponentsInChildren<Collider>()) Destroy(c);
        return root;
    }

    void Tint(GameObject go, Color c)
    {
        var r = go.GetComponent<Renderer>();
        if (placeholderMaterial != null) r.sharedMaterial = placeholderMaterial;
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", c);
        block.SetColor("_Color", c);
        r.SetPropertyBlock(block);
    }
}

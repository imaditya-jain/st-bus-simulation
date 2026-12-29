using UnityEngine;

/// <summary>The people of one vehicle: a single static mesh, hidden beyond the layout's distance (LODGroup).</summary>
public class OccupantSet : MonoBehaviour
{
    MeshFilter mf;
    MeshRenderer mr;
    LODGroup lod;
    public string LayoutId { get; private set; }

    public void Init(Material mat)
    {
        mf = gameObject.AddComponent<MeshFilter>();
        mr = gameObject.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        lod = gameObject.AddComponent<LODGroup>();
    }

    /// <summary>Shows one of the layout's fillings (pick &lt; 0: a random one).</summary>
    public void Show(Occupants.Layout layout, int pick = -1)
    {
        LayoutId = layout.id;
        var mesh = Occupants.Filling(layout, pick);
        mf.sharedMesh = mesh;
        gameObject.SetActive(mesh.vertexCount > 0);
        if (mesh.vertexCount == 0) return;
        // cull at the layout's distance: LODGroup size is the largest side of the people's bounds, seen at 60 degrees
        float size = Mathf.Max(1.2f, Mathf.Max(mesh.bounds.size.x, Mathf.Max(mesh.bounds.size.y, mesh.bounds.size.z)));
        lod.localReferencePoint = mesh.bounds.center;
        lod.size = size;
        float h = size / (2f * layout.cullDistance * Mathf.Tan(30f * Mathf.Deg2Rad));
        lod.SetLODs(new[] { new LOD(Mathf.Clamp(h, 0.002f, 0.5f), new Renderer[] { mr }) });
    }
}

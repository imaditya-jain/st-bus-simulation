using UnityEngine;

/// <summary>
/// On a downloaded city building (a CityKit prefab; set up by NightWindowsSetup in the editor): what lights its windows
/// after dark. glowMaterials - its photographed facades, whose night picture (tools/night_windows.py) has lit windows, or a
/// texture pack's own; glass - its window glass, lit as a whole; paneVariants / panes - glowing panes set into the window
/// openings of a model without glass (apartment01), a few draws of which windows are lit, one per building. (Its own file:
/// a component class sharing NightWindows.cs had been saved on the prefabs with no script, its fields lost.)
/// </summary>
public class NightWindowsTag : MonoBehaviour
{
    public Material[] glowMaterials = new Material[0];
    public Material[] glass = new Material[0];
    public Mesh[] paneVariants = new Mesh[0];
    public MeshFilter panes;
}

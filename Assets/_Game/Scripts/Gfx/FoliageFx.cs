using UnityEngine;

/// <summary>
/// What the plants' shader (STBus/Foliage) is told each frame: whether they move in the wind (Settings > EFFECTS > Wind),
/// that no two look the same (part of "Ground and road detail"), and how much of the low sun shines through their leaves
/// (the golden hour, with the colour grading). The wind itself is WetWorld's: rising before a storm, coming in gusts.
/// </summary>
[DefaultExecutionOrder(520)]
public class FoliageFx : MonoBehaviour
{
    static readonly int Id = Shader.PropertyToID("_STFoliage");

    void OnDisable() => Shader.SetGlobalVector(Id, Vector4.zero);

    void LateUpdate()
    {
        float through = GameSettings.Level(GameSettings.Effect.Grading) > 0 ? Mathf.Lerp(0.35f, 1.15f, Gfx.Golden) : 0f;
        Shader.SetGlobalVector(Id, new Vector4(GameSettings.Level(GameSettings.Effect.Wind) > 0 ? 1f : 0f, GameSettings.Level(GameSettings.Effect.Detail) > 0 ? 1f : 0f, through, 0f));
    }
}

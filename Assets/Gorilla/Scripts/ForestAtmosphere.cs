using UnityEngine;

/// <summary>
/// The Big Forest's air: tells the forest shaders (Gorilla/ForestGround, Foliage, ForestLit, LightShaft) where the
/// low sun is and how the fog looks (warm looking toward the sun, cool blue away from it, thicker in the hollows),
/// and sets Unity's own fog to match for everything else (players, the gore gorilla, the computer).
/// </summary>
[ExecuteAlways]
public class ForestAtmosphere : MonoBehaviour
{
    public Vector3 towardSun = new Vector3(-0.9f, 0.26f, 0.33f);
    public Color fogShade = new Color(0.44f, 0.49f, 0.56f);
    public Color fogSun = new Color(1.05f, 0.68f, 0.4f);
    [Tooltip("How thick the fog is.")] public float density = 0.018f;
    [Tooltip("How fast it thins out going up (per metre).")] public float heightFalloff = 0.06f;
    [Tooltip("Height where the fog is thickest.")] public float baseHeight;
    [Tooltip("How tight the glow round the sun is.")] public float sunGlow = 5f;

    void OnEnable() => Apply();
    void OnValidate() => Apply();
    void OnDisable() => Shader.SetGlobalVector("_ForestFogShade", Vector4.zero);   // no forest fog on other maps

    public void Apply()
    {
        Shader.SetGlobalVector("_ForestSunDir", towardSun.normalized);
        Shader.SetGlobalVector("_ForestFogSun", fogSun);
        Shader.SetGlobalVector("_ForestFogShade", new Vector4(fogShade.r, fogShade.g, fogShade.b, 1f));
        Shader.SetGlobalVector("_ForestFogParams", new Vector4(density, heightFalloff, baseHeight, sunGlow));
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = Color.Lerp(fogShade, fogSun, 0.12f);
        RenderSettings.fogDensity = density * 0.8f;
    }
}

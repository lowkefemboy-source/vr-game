// ApeFurColor.cs
// Changes the ape's FUR colour at runtime. Face, hands, eyes and teeth keep their colours.
// Put it on the ape model (the object that holds the Ape_Body SkinnedMeshRenderer, or any parent).
// Works with Built-in (Standard) and URP / HDRP Lit materials.
using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
public class ApeFurColor : MonoBehaviour
{
    [Tooltip("Fur colour. Only the fur changes; face, hands, eyes and teeth keep their colours.")]
    public Color furColor = new Color32(0x67, 0x47, 0x35, 0xFF);

    [Tooltip("Material slot of the fur. The exported model uses slot 0 (Ape_Fur).")]
    public int furMaterialIndex = 0;

    [Tooltip("Ape renderers to colour. Leave empty to find every child named Ape_Body... automatically.")]
    public Renderer[] apeRenderers;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP / HDRP Lit
    static readonly int ColorId = Shader.PropertyToID("_Color");         // Built-in Standard

    MaterialPropertyBlock block;

    void OnEnable() { Apply(); }
    void OnValidate() { Apply(); }

    /// <summary>Set the fur colour, e.g. ape.SetFurColor(new Color(0.2f, 0.4f, 1f));</summary>
    public void SetFurColor(Color c)
    {
        furColor = c;
        Apply();
    }

    /// <summary>Gorilla-game style 0-9 sliders: SetFurColor09(9, 0, 0) is red.</summary>
    public void SetFurColor09(int r, int g, int b)
    {
        SetFurColor(new Color(Mathf.Clamp01(r / 9f), Mathf.Clamp01(g / 9f), Mathf.Clamp01(b / 9f)));
    }

    public void Apply()
    {
        if (apeRenderers == null || apeRenderers.Length == 0)
        {
            var found = new System.Collections.Generic.List<Renderer>();
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.gameObject.name.StartsWith("Ape_Body")) found.Add(r);
            apeRenderers = found.ToArray();
        }
        if (block == null) block = new MaterialPropertyBlock();
        foreach (var r in apeRenderers)
        {
            if (r == null || furMaterialIndex < 0 || furMaterialIndex >= r.sharedMaterials.Length) continue;
            r.GetPropertyBlock(block, furMaterialIndex);
            block.SetColor(BaseColorId, furColor);
            block.SetColor(ColorId, furColor);
            r.SetPropertyBlock(block, furMaterialIndex);
        }
    }
}

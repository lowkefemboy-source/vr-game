using UnityEngine;

/// <summary>
/// Puts a TextMesh on the Gorilla/Text3D material (Resources/Text3D), so it hides behind things instead of
/// drawing on top of everything like Unity's own font material (labels and name tags showed through walls).
/// Keeps the material's font texture current when Unity rebuilds the font's letters.
/// </summary>
public static class DepthText
{
    static Material s_Mat;
    static Font s_Font;

    public static void Apply(TextMesh t)
    {
        if (!t || !t.font) return;
        if (!s_Mat)
        {
            var src = Resources.Load<Material>("Text3D");
            if (!src) return;                                   // keep the font's own material
            s_Mat = new Material(src) { name = "Text3D (runtime)" };
            s_Font = t.font;
            Font.textureRebuilt += f =>
            {
                if (s_Mat && f == s_Font) s_Mat.mainTexture = f.material.mainTexture;
            };
        }
        if (t.font != s_Font) return;                           // only the one font is handled
        s_Mat.mainTexture = t.font.material.mainTexture;
        var r = t.GetComponent<MeshRenderer>();
        if (r) r.sharedMaterial = s_Mat;
    }
}

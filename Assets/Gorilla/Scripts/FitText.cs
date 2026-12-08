using UnityEngine;

/// <summary>
/// Scales a TextMesh so its text fits a box (width x height in the parent's units).
/// Fills the box the first time, then only ever shrinks: a screen whose pages change keeps one text size
/// that fits the biggest page shown so far.
/// </summary>
[RequireComponent(typeof(TextMesh))]
public class FitText : MonoBehaviour
{
    public Vector2 size = new Vector2(0.1f, 0.03f);

    MeshRenderer m_Renderer;
    bool m_Fitted;

    void Awake()
    {
        m_Renderer = GetComponent<MeshRenderer>();
        DepthText.Apply(GetComponent<TextMesh>());         // hidden behind things, not drawn through walls
    }

    void LateUpdate()
    {
        Vector3 s = m_Renderer.localBounds.size;
        if (s.x < 1e-5f || s.y < 1e-5f) return;
        float fit = Mathf.Min(size.x / s.x, size.y / s.y);
        if (m_Fitted && fit >= transform.localScale.x - 1e-6f) return;
        transform.localScale = Vector3.one * fit;
        m_Fitted = true;
    }
}

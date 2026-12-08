using UnityEngine;

/// <summary>
/// A real 3D item on a mine screen (a piece of ore, a pickaxe, the backpack, the head lamp). It sits just in front
/// of the screen in its box, lit like the room around it, slowly turning (long things like pickaxes sway instead).
/// Dimmed, it goes dark and still: something you don't have yet.
/// </summary>
public class ScreenItem : MonoBehaviour
{
    public enum Motion { Spin, Sway, Still }

    /// <summary>The layer the items are drawn on (the UI layer): each screen's little display lamp lights only this.</summary>
    public const int Layer = 5;

    Transform m_Pivot, m_Model;
    Renderer[] m_Renderers;
    string m_Key;
    Motion m_Motion = Motion.Spin;
    Quaternion m_Base = Quaternion.identity;
    float m_Size, m_Phase;
    bool m_Dim;
    static MaterialPropertyBlock s_Block;
    static int s_Count;

    /// <summary>Called once by MineUI.Item: the box is w by h millimetres.</summary>
    public void Setup(float w, float h)
    {
        m_Size = Mathf.Min(w, h);
        var go = new GameObject("Pivot");
        Keep(go);
        go.layer = gameObject.layer;
        m_Pivot = go.transform;
        m_Pivot.SetParent(transform, false);
        m_Pivot.localPosition = new Vector3(w * 0.5f, -h * 0.5f, -m_Size * 0.5f - 6f);  // out of the screen, toward you
        m_Phase = s_Count++ % 17 * 0.61f;                                  // so they don't all turn in step
    }

    static void Keep(GameObject go)
    {
        if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;     // built for a picture in the editor: never saved
    }

    /// <summary>A piece of ore (the same model you pick up in the cave).</summary>
    public void ShowOre(Ore o, float fill = 0.9f) => Show("ore" + (int)o, () => MineUI.OreModel(o), Motion.Spin, Quaternion.Euler(0f, 0f, 12f), fill);

    /// <summary>Shows this model (built by make) unless it's already showing the one called key.</summary>
    public void Show(string key, System.Func<GameObject> make, Motion motion, Quaternion baseRotation, float fill = 0.9f)
    {
        m_Motion = motion;
        m_Base = baseRotation;
        if (key == m_Key && m_Model) { Pose(); return; }
        m_Key = key;
        if (m_Model)
        {
            if (Application.isPlaying) Destroy(m_Model.gameObject);
            else DestroyImmediate(m_Model.gameObject);
        }
        m_Model = null;
        m_Renderers = null;
        var go = make != null ? make() : null;
        if (!go) return;
        // how big it is: the ball round all its corners, in its own space
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        var filters = go.GetComponentsInChildren<MeshFilter>(true);
        var w2l = go.transform.worldToLocalMatrix;
        foreach (var mf in filters)
        {
            if (!mf.sharedMesh) continue;
            var m = w2l * mf.transform.localToWorldMatrix;
            var b = mf.sharedMesh.bounds;
            for (int c = 0; c < 8; c++)
            {
                var p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
        }
        if (float.IsInfinity(min.x)) { min = -Vector3.one * 0.5f; max = Vector3.one * 0.5f; }
        Vector3 center = (min + max) * 0.5f;
        float radius = 1e-4f;
        foreach (var mf in filters)
        {
            if (!mf.sharedMesh) continue;
            var m = w2l * mf.transform.localToWorldMatrix;
            if (mf.sharedMesh.isReadable)
                foreach (var v in mf.sharedMesh.vertices) radius = Mathf.Max(radius, (m.MultiplyPoint3x4(v) - center).magnitude);
            else radius = Mathf.Max(radius, (max - min).magnitude * 0.5f);
        }
        float s = m_Size * 0.5f * fill / radius;
        m_Model = go.transform;
        m_Model.SetParent(m_Pivot, false);
        m_Model.localScale = Vector3.one * s;
        m_Model.localRotation = Quaternion.identity;
        m_Model.localPosition = -center * s;
        m_Renderers = go.GetComponentsInChildren<Renderer>(true);
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer = Layer;
            Keep(t.gameObject);
        }
        foreach (var r in m_Renderers)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbes;
        }
        Apply();
        Pose();
    }

    /// <summary>Dark and still (you don't have it yet) or lit and turning.</summary>
    public void SetDim(bool dim)
    {
        if (dim == m_Dim) return;
        m_Dim = dim;
        Apply();
        Pose();
    }

    public void SetVisible(bool on)
    {
        if (m_Pivot && m_Pivot.gameObject.activeSelf != on) m_Pivot.gameObject.SetActive(on);
    }

    void Apply()
    {
        if (m_Renderers == null) return;
        s_Block ??= new MaterialPropertyBlock();
        foreach (var r in m_Renderers)
        {
            if (!r) continue;
            if (!m_Dim)
            {
                r.SetPropertyBlock(null);
                continue;
            }
            var mat = r.sharedMaterial;
            Color c = mat && mat.HasProperty("_Color") ? mat.color : Color.white;
            s_Block.Clear();
            s_Block.SetColor("_Color", new Color(c.r * 0.16f, c.g * 0.16f, c.b * 0.16f, 1f));
            s_Block.SetColor("_EmissionColor", Color.black);
            r.SetPropertyBlock(s_Block);
        }
    }

    void Update() => Pose();

    void Pose()
    {
        if (!m_Pivot) return;
        float t = (Application.isPlaying ? Time.time : 0f) + m_Phase;
        Motion motion = m_Dim ? Motion.Still : m_Motion;
        Quaternion turn;
        switch (motion)
        {
            case Motion.Spin: turn = Quaternion.Euler(0f, 30f + t * 32f, 0f); break;
            case Motion.Sway: turn = Quaternion.Euler(0f, Mathf.Sin(t * 0.9f) * 24f, 0f); break;
            default: turn = Quaternion.Euler(0f, 30f, 0f); break;
        }
        m_Pivot.localRotation = Quaternion.Euler(-16f, 0f, 0f) * turn * m_Base;              // a little from above, like on a turntable
    }
}

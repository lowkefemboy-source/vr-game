using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Real wounds on a body's skin (Gorilla/WoundSkin shader): each wound dents the actual mesh where it landed and
/// follows the bone it hit. Up to 8 at once; the oldest heals first. Also drives the stretch of a body being torn
/// in half. Put it on anything with skinned bodies that can get hurt (gore gorilla, players, other players).
/// </summary>
[DefaultExecutionOrder(150)]   // after the bones are posed
public class WoundSkin : MonoBehaviour
{
    public Renderer[] renderers;

    const int Max = 8;

    class Wound
    {
        public Transform anchor;
        public Vector3 axisLocal;
        public float radius, depth, elong, born;
    }

    readonly List<Wound> m_Wounds = new List<Wound>();
    readonly Vector4[] m_Pos = new Vector4[Max], m_Axis = new Vector4[Max], m_Depth = new Vector4[Max];
    MaterialPropertyBlock m_Block;
    Vector4 m_Split, m_SplitAxis, m_StretchA, m_StretchB;
    bool m_Dirty = true;

    /// <summary>The damageable skin of this body (added the first time it gets hurt, covering every skinned mesh under it).</summary>
    public static WoundSkin On(Component body)
    {
        if (!body) return null;
        var ws = body.GetComponent<WoundSkin>();
        if (!ws)
        {
            ws = body.gameObject.AddComponent<WoundSkin>();
            ws.renderers = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        }
        return ws;
    }

    /// <summary>Make a wound: where on the skin, which bone it moves with, how big and deep, and (for gashes) which way it runs.</summary>
    public void AddWound(Transform bone, Vector3 point, Vector3 runs, float radius, float depth, float elong, float age = 0f)
    {
        if (!bone) bone = transform;
        var a = new GameObject("Wound Anchor").transform;
        a.SetParent(bone, true);
        a.position = point;
        if (m_Wounds.Count >= Max)
        {
            if (m_Wounds[0].anchor) Destroy(m_Wounds[0].anchor.gameObject);
            m_Wounds.RemoveAt(0);
        }
        Vector3 axis = runs.sqrMagnitude > 1e-6f ? runs.normalized : Vector3.up;
        m_Wounds.Add(new Wound { anchor = a, axisLocal = bone.InverseTransformDirection(axis), radius = radius, depth = depth, elong = Mathf.Max(1f, elong), born = Time.time - age });
        m_Dirty = true;
    }

    /// <summary>
    /// Carry the wounds over to a body made from this one (a half of a body torn in two): the ones on its side of
    /// the cut (and the tears right on it), moved with it by offset, following its new bone.
    /// </summary>
    public void CopyTo(WoundSkin other, Transform bone, Vector3 offset, Vector3 planePoint, Vector3 keepSide)
    {
        if (!other) return;
        foreach (var w in m_Wounds)
        {
            if (!w.anchor || Vector3.Dot(w.anchor.position - planePoint, keepSide) < -w.radius) continue;
            Vector3 axis = w.anchor.parent ? w.anchor.parent.TransformDirection(w.axisLocal) : w.axisLocal;
            other.AddWound(bone, w.anchor.position + offset, axis, w.radius, w.depth, w.elong, 1f);
        }
    }

    /// <summary>All healed (respawn).</summary>
    public void Clear()
    {
        foreach (var w in m_Wounds) if (w.anchor) Destroy(w.anchor.gameObject);
        m_Wounds.Clear();
        ClearSplit();
    }

    /// <summary>Being torn in half: each side follows its pulling hand, the middle thins and shows raw tissue.</summary>
    public void SetSplit(Vector3 center, Vector3 axis, float band, Vector3 stretchA, Vector3 stretchB, float torn)
    {
        m_Split = new Vector4(center.x, center.y, center.z, band);
        m_SplitAxis = new Vector4(axis.x, axis.y, axis.z, Mathf.Clamp01(torn));
        m_StretchA = stretchA;
        m_StretchB = stretchB;
        m_Dirty = true;
    }

    public void ClearSplit()
    {
        m_Split = Vector4.zero;
        m_StretchA = m_StretchB = Vector4.zero;
        m_Dirty = true;
    }

    void LateUpdate()
    {
        if (!m_Dirty && m_Wounds.Count == 0) return;
        for (int i = 0; i < Max; i++)
        {
            if (i < m_Wounds.Count && m_Wounds[i].anchor)
            {
                var w = m_Wounds[i];
                float open = Mathf.Clamp01((Time.time - w.born) / 0.12f);            // it bursts open
                Vector3 p = w.anchor.position;
                Vector3 axis = w.anchor.parent ? w.anchor.parent.TransformDirection(w.axisLocal) : w.axisLocal;
                m_Pos[i] = new Vector4(p.x, p.y, p.z, w.radius);
                m_Axis[i] = new Vector4(axis.x, axis.y, axis.z, w.elong);
                m_Depth[i] = new Vector4(w.depth, open, 0f, 0f);
            }
            else
            {
                m_Pos[i] = Vector4.zero;
                m_Axis[i] = new Vector4(0f, 1f, 0f, 1f);
                m_Depth[i] = Vector4.zero;
            }
        }
        if (m_Block == null) m_Block = new MaterialPropertyBlock();
        foreach (var r in renderers)
        {
            if (!r) continue;
            int count = r.sharedMaterials.Length;
            for (int k = 0; k < count; k++)
            {
                r.GetPropertyBlock(m_Block, k);                                        // keep the fur colour etc.
                m_Block.SetVectorArray("_Wounds", m_Pos);
                m_Block.SetVectorArray("_WoundAxis", m_Axis);
                m_Block.SetVectorArray("_WoundDepth", m_Depth);
                m_Block.SetVector("_Split", m_Split);
                m_Block.SetVector("_SplitAxis", m_SplitAxis);
                m_Block.SetVector("_StretchA", m_StretchA);
                m_Block.SetVector("_StretchB", m_StretchB);
                r.SetPropertyBlock(m_Block, k);
            }
        }
        m_Dirty = false;
    }
}

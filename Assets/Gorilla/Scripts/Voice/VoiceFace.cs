using System;
using UnityEngine;

/// <summary>
/// Moves an avatar's face with its voice: the jaw drops open as it talks (wider the louder), and the eyes pop wide
/// open while it screams. On your own body (you see it in the mirror) and on everyone else's.
/// </summary>
[DefaultExecutionOrder(105)]   // after the avatar has posed its bones, before the mirror body copies them
public class VoiceFace : MonoBehaviour
{
    public float maxJaw = 26f;
    public float bigEyes = 1.6f;

    Func<float> m_Level;
    Func<bool> m_Screaming;
    Transform m_Jaw, m_EyeL, m_EyeR;
    Quaternion m_JawRest;
    Vector3 m_EyeRestL, m_EyeRestR, m_Axis;
    float m_Sign = 1f, m_Open, m_Eyes = 1f;
    bool m_Ready;

    /// <summary>Gives a model (with jaw, eye.L and eye.R bones) a voice-driven face.</summary>
    public static VoiceFace Add(Transform model, Func<float> level, Func<bool> screaming, float maxJaw = 26f)
    {
        if (!model) return null;
        var face = model.GetComponent<VoiceFace>();
        if (!face) face = model.gameObject.AddComponent<VoiceFace>();
        face.m_Level = level;
        face.m_Screaming = screaming;
        face.maxJaw = maxJaw;
        return face;
    }

    void Start()
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "jaw") m_Jaw = t;
            else if (t.name == "eye.L") m_EyeL = t;
            else if (t.name == "eye.R") m_EyeR = t;
        }
        if (m_Jaw && m_Jaw.parent)
        {
            m_JawRest = m_Jaw.localRotation;
            var parent = m_Jaw.parent;
            // the hinge runs from eye to eye; all in the head's own space, so it doesn't matter how the head is
            // turned right now (or that it's shrunk away on your own first-person body)
            Vector3 eyeMid;
            if (m_EyeL && m_EyeR && m_EyeL.parent == parent && m_EyeR.parent == parent)
            {
                m_Axis = (m_EyeR.localPosition - m_EyeL.localPosition).normalized;
                eyeMid = (m_EyeL.localPosition + m_EyeR.localPosition) * 0.5f;
            }
            else
            {
                m_Axis = parent.InverseTransformDirection(transform.right).normalized;
                eyeMid = m_Jaw.localPosition + parent.InverseTransformDirection(transform.up) * 0.1f;
            }
            // which way is "open": the chin moves away from the eyes
            Vector3 chinLocal = m_Jaw.childCount > 0 ? m_Jaw.GetChild(0).localPosition : Vector3.up * 0.05f;
            Vector3 pivot = m_Jaw.localPosition;
            Vector3 chin = pivot + m_Jaw.localRotation * chinLocal;
            Vector3 opened = pivot + Quaternion.AngleAxis(10f, m_Axis) * (chin - pivot);
            m_Sign = (opened - eyeMid).sqrMagnitude >= (chin - eyeMid).sqrMagnitude ? 1f : -1f;
        }
        if (m_EyeL) m_EyeRestL = m_EyeL.localScale;
        if (m_EyeR) m_EyeRestR = m_EyeR.localScale;
        m_Ready = m_Jaw || m_EyeL || m_EyeR;
    }

    /// <summary>For the picture tool: set the face now (open 0..1, screaming or not), no waiting for frames.</summary>
    public void PoseNow(float open, bool scream)
    {
        if (!m_Ready && m_Jaw == null && m_EyeL == null) Start();
        m_Open = open;
        m_Eyes = scream ? bigEyes : 1f;
        Apply();
    }

    void LateUpdate()
    {
        if (!m_Ready) return;
        float target = m_Level != null ? Mathf.Clamp01(m_Level()) : 0f;
        m_Open = Mathf.Lerp(m_Open, target, Time.deltaTime * (target > m_Open ? 25f : 14f));
        bool scream = m_Screaming != null && m_Screaming();
        m_Eyes = Mathf.MoveTowards(m_Eyes, scream ? bigEyes : 1f, Time.deltaTime * (scream ? 7f : 2.2f));
        Apply();
    }

    void Apply()
    {
        if (m_Jaw) m_Jaw.localRotation = Quaternion.AngleAxis(m_Sign * m_Open * maxJaw, m_Axis) * m_JawRest;
        if (m_EyeL) m_EyeL.localScale = m_EyeRestL * m_Eyes;
        if (m_EyeR) m_EyeR.localScale = m_EyeRestR * m_Eyes;
    }
}

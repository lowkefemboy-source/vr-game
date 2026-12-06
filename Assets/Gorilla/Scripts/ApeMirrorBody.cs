using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Copies the first-person gorilla's pose onto a second copy that only mirrors can see.
/// The copy keeps its head (the first-person body hides it so the camera doesn't see inside it).
/// </summary>
[DefaultExecutionOrder(110)]
public class ApeMirrorBody : MonoBehaviour
{
    public Transform source;
    public Transform copy;

    Transform[] m_From, m_To;

    void Start()
    {
        if (!source || !copy) return;
        // Same bone layout as the first-person body (ApeAvatar detaches forearms and hands).
        ApeAvatar.DetachArm(copy, "L");
        ApeAvatar.DetachArm(copy, "R");
        var byName = new Dictionary<string, Transform>();
        foreach (var t in source.GetComponentsInChildren<Transform>(true))
            byName[t.name] = t;
        var from = new List<Transform>();
        var to = new List<Transform>();
        foreach (var t in copy.GetComponentsInChildren<Transform>(true))
        {
            if (t == copy || !byName.TryGetValue(t.name, out var s)) continue;
            from.Add(s);
            to.Add(t);
        }
        m_From = from.ToArray();
        m_To = to.ToArray();
    }

    void LateUpdate()
    {
        if (m_From == null) return;
        copy.SetPositionAndRotation(source.position, source.rotation);
        copy.localScale = source.localScale;
        for (int i = 0; i < m_From.Length; i++)
        {
            var s = m_From[i];
            var d = m_To[i];
            d.localPosition = s.localPosition;
            d.localRotation = s.localRotation;
            d.localScale = s.name == "head" ? Vector3.one : s.localScale;
        }
    }
}

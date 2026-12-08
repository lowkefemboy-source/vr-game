using UnityEngine;

/// <summary>
/// A barricade of planks across the way into a deeper part of the mine, with a sign saying which level opens it.
/// Buy that level in the shop and it's gone for you (other players see their own gates).
/// </summary>
public class CaveGate : MonoBehaviour
{
    public int level = 2;
    public Collider[] blockers;
    public Renderer[] visuals;
    [Tooltip("Its signs (hidden with it once it's open).")]
    public GameObject[] signs;
    bool m_Open, m_Known;

    void OnEnable()
    {
        CaveSave.Changed += Check;
        Check();
    }

    void OnDisable() => CaveSave.Changed -= Check;

    void Check()
    {
        bool open = CaveSave.Level >= level;
        if (m_Known && open == m_Open) return;
        if (m_Known && open) CaveAudio.Play(CaveSound.Break, transform.position, 1f, 0.8f);
        m_Open = open;
        m_Known = true;
        foreach (var c in blockers) if (c) c.enabled = !open;
        foreach (var r in visuals) if (r) r.enabled = !open;
        if (signs != null) foreach (var g in signs) if (g) g.SetActive(!open);
    }
}

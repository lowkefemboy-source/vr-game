using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An extra spot on the gore gorilla the monster can tear out: an eye (gouged out on its nerve, leaving a
/// bloody socket) or the guts (the belly tears open and the intestines come out as a chain you can drag).
/// Works while the gorilla is whole and on a head that has been ripped off.
/// </summary>
public class NpcGoreSpot : MonoBehaviour, IPullable
{
    public enum Kind { EyeLeft, EyeRight, Guts }

    public Kind kind;
    public GorillaNPC npc;
    [Tooltip("Eye radius, or half the size of the belly wound.")]
    public float radius = 0.02f;
    public Material eyeMaterial;

    public bool Done { get; private set; }

    readonly List<HandGrabber> m_Holders = new List<HandGrabber>();
    float m_Full;

    public void AddHolder(HandGrabber g)
    {
        if (!m_Holders.Contains(g)) m_Holders.Add(g);
    }

    public void RemoveHolder(HandGrabber g)
    {
        m_Holders.Remove(g);
        m_Full = 0f;
    }

    public bool Pull(HandGrabber by, float pull)
    {
        if (Done) return true;
        float need = kind == Kind.Guts ? 0.13f : 0.06f;
        float t = Mathf.InverseLerp(0.01f, need, pull);
        by.Buzz(0.05f + 0.5f * t * t);
        m_Full = t >= 1f ? m_Full + Time.deltaTime : 0f;
        if (m_Full < 0.12f) return false;
        TearOut(by, null, null);
        return true;
    }

    /// <summary>Out it comes: into this hand, or (another player did it) following their hand.</summary>
    public void TearOut(HandGrabber by, Transform remoteHand, System.Func<bool> held)
    {
        if (Done || !npc) return;
        Done = true;
        foreach (var h in m_Holders.ToArray())
            if (h && h != by) h.Drop();
        npc.SpotTorn(this, by, remoteHand, held);
        var c = GetComponent<Collider>();
        if (c) c.enabled = false;
    }
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An extra spot on the gore gorilla the monster can tear out: an eye (gouged out on its nerve, leaving a
/// bloody socket) or the guts (the belly tears open and the intestines come out as a chain you can drag).
/// Works while the gorilla is whole and on a head that has been ripped off.
/// </summary>
public class NpcGoreSpot : MonoBehaviour, IPullable
{
    public enum Kind { EyeLeft, EyeRight, Guts, Torso }

    public Kind kind;
    public GorillaNPC npc;
    [Tooltip("Eye radius, or half the size of the belly wound.")]
    public float radius = 0.02f;
    public Material eyeMaterial;

    public bool Done { get; private set; }

    readonly List<HandGrabber> m_Holders = new List<HandGrabber>();
    float m_Full, m_StartSpan, m_NextSeep;
    bool m_Hint1, m_Hint2;
    AudioSource m_Creak;

    /// <summary>The hands holding it right now (both halves go to them when the body splits).</summary>
    public List<HandGrabber> Holders => m_Holders;

    public void AddHolder(HandGrabber g)
    {
        if (!m_Holders.Contains(g)) m_Holders.Add(g);
        if (m_Holders.Count == 2) m_StartSpan = Vector3.Distance(m_Holders[0].transform.position, m_Holders[1].transform.position);
    }

    public void RemoveHolder(HandGrabber g)
    {
        m_Holders.Remove(g);
        m_Full = 0f;
        if (m_Creak) m_Creak.volume = 0f;
    }

    public bool Pull(HandGrabber by, float pull)
    {
        if (Done) return true;
        if (kind == Kind.Torso)                          // both hands on the body, pulled apart: it splits in half
        {
            if (m_Holders.Count < 2) return false;
            float grow = (Vector3.Distance(m_Holders[0].transform.position, m_Holders[1].transform.position) - m_StartSpan) / Mathf.Max(by.Scale, 0.01f);
            float tt = Mathf.InverseLerp(0.05f, 0.32f, grow);
            by.Buzz(0.1f + 0.6f * tt * tt);
            Strain(tt);
            m_Full = tt >= 1f ? m_Full + Time.deltaTime * 0.5f : 0f;
            if (m_Full < 0.3f) return false;
            TearOut(by, null, null);
            return true;
        }
        float need = kind == Kind.Guts ? 0.13f : 0.06f;
        float t = Mathf.InverseLerp(0.01f, need, pull);
        by.Buzz(0.05f + 0.5f * t * t);
        m_Full = t >= 1f ? m_Full + Time.deltaTime : 0f;
        if (m_Full < 0.12f) return false;
        TearOut(by, null, null);
        return true;
    }

    // Being pulled apart: the body creaks louder and higher, blood seeps out of the middle, fibres start to go.
    void Strain(float t)
    {
        if (!m_Creak)
        {
            m_Creak = gameObject.AddComponent<AudioSource>();
            m_Creak.clip = GoreAudio.CreakLoop;
            m_Creak.loop = true;
            m_Creak.spatialBlend = 1f;
            m_Creak.minDistance = 0.6f;
            m_Creak.volume = 0f;
            m_Creak.Play();
        }
        m_Creak.volume = Mathf.MoveTowards(m_Creak.volume, t * t, Time.deltaTime * 4f);
        m_Creak.pitch = 0.6f + 0.5f * t;
        if (t > 0.35f && Time.time > m_NextSeep && npc)
        {
            m_NextSeep = Time.time + Mathf.Lerp(0.45f, 0.12f, t);
            npc.Bleed(transform, transform.position + Random.insideUnitSphere * 0.08f, Vector3.down + transform.forward * 0.3f, 1f, false);
        }
        if (t > 0.5f && !m_Hint1 && npc) { m_Hint1 = true; npc.PlayAt(GoreSound.Tear, transform.position, 0.45f, 1.2f); }
        if (t > 0.85f && !m_Hint2 && npc) { m_Hint2 = true; npc.PlayAt(GoreSound.Crunch, transform.position, 0.6f, 1.1f); }
    }

    /// <summary>Out it comes: into this hand, or (another player did it) following their hand.</summary>
    public void TearOut(HandGrabber by, Transform remoteHand, System.Func<bool> held)
    {
        if (Done || !npc) return;
        Done = true;
        if (m_Creak) m_Creak.Stop();
        if (kind != Kind.Torso)
            foreach (var h in m_Holders.ToArray())
                if (h && h != by) h.Drop();
        npc.SpotTorn(this, by, remoteHand, held);
        var c = GetComponent<Collider>();
        if (c) c.enabled = false;
    }
}

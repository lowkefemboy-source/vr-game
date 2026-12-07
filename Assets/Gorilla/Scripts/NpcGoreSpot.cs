using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An extra spot on the gore gorilla the monster can tear out: an eye (gouged out on its nerve, leaving a
/// bloody socket), the guts (the belly tears open and the intestines come out as a chain you can drag), or the
/// whole body (grab it with both hands and pull it apart: it stretches toward your hands, tears open in spots
/// along the middle with strings of tissue across the tears, then rips in half).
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

    // the stretch before the rip
    HandGrabber m_HandA, m_HandB;
    Vector3 m_StretchA, m_StretchB, m_Axis, m_Center;
    float m_Tension, m_PulledAt = -1f, m_NextTear;
    bool m_Stretching;
    int m_Tears;
    readonly List<(Transform a, Transform b)> m_Pre = new List<(Transform, Transform)>();
    readonly List<(Vector3 a, Vector3 b)> m_PreRest = new List<(Vector3, Vector3)>();
    static readonly float[] TearAt = { 0.26f, 0.42f, 0.57f, 0.7f, 0.82f, 0.93f };

    /// <summary>The hands holding it right now (both halves go to them when the body splits).</summary>
    public List<HandGrabber> Holders => m_Holders;
    /// <summary>The way it is being pulled apart: from the second hand's side toward the first's (flat, or zero).</summary>
    public Vector3 SplitAxis => m_Axis;
    /// <summary>Where the middle of the stretch is (the cut goes through here).</summary>
    public Vector3 SplitCenter => m_Stretching ? m_Center : transform.position;
    /// <summary>How far each side of the body has been stretched toward its hand.</summary>
    public Vector3 StretchA => m_StretchA;
    public Vector3 StretchB => m_StretchB;
    /// <summary>Strings of tissue across the tears that opened while it stretched (they stay on the halves).</summary>
    public List<(Transform a, Transform b)> PreStrands => m_Pre;

    float Scale => npc ? npc.transform.lossyScale.x : 1f;

    /// <summary>The skin under this hand has been stretched this far: the visible hand stays on it.</summary>
    public Vector3 HandOffset(HandGrabber g)
    {
        if (kind != Kind.Torso || Done || !m_Stretching) return Vector3.zero;
        return g == m_HandA ? m_StretchA : g == m_HandB ? m_StretchB : Vector3.zero;
    }

    public void AddHolder(HandGrabber g)
    {
        if (!m_Holders.Contains(g)) m_Holders.Add(g);
        if (m_Holders.Count == 2)
        {
            m_StartSpan = Vector3.Distance(m_Holders[0].transform.position, m_Holders[1].transform.position);
            m_HandA = m_Holders[0];
            m_HandB = m_Holders[1];
        }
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
            m_Tension = Mathf.Max(m_Tension, tt);
            m_PulledAt = Time.time;
            by.Buzz(0.1f + 0.6f * tt * tt);
            Strain(tt);
            m_Full = tt >= 1f && m_Tears >= TearAt.Length ? m_Full + Time.deltaTime * 0.5f : 0f;
            if (m_Full < 0.25f) return false;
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

    void LateUpdate()
    {
        if (kind != Kind.Torso || Done) return;
        bool pulling = m_Holders.Count >= 2 && m_HandA && m_HandB && m_Holders.Contains(m_HandA) && m_Holders.Contains(m_HandB)
                       && Time.time - m_PulledAt < 0.15f;
        Vector3 targetA = Vector3.zero, targetB = Vector3.zero;
        float sc = Scale;
        if (pulling)
        {
            Vector3 ga = m_HandA.GrabPoint, gb = m_HandB.GrabPoint;
            Vector3 axis = Vector3.ProjectOnPlane(ga - gb, Vector3.up);
            if (axis.sqrMagnitude < 0.0025f * sc * sc)
                axis = transform.right * (Vector3.Dot(ga - gb, transform.right) >= 0f ? 1f : -1f);
            m_Axis = axis.normalized;
            Vector3 mid = (ga + gb) * 0.5f;
            m_Center = transform.position + m_Axis * Mathf.Clamp(Vector3.Dot(mid - transform.position, m_Axis), -0.06f * sc, 0.06f * sc);
            targetA = Soft((m_HandA.transform.position - ga) * 0.8f, 0.3f * sc);       // each side gives toward its hand,
            targetB = Soft((m_HandB.transform.position - gb) * 0.8f, 0.3f * sc);       // less and less the further it goes
            m_Stretching = true;
        }
        else m_Tension = Mathf.MoveTowards(m_Tension, 0f, Time.deltaTime * 2f);
        if (!m_Stretching) return;

        float k = 1f - Mathf.Exp(-(pulling ? 18f : 9f) * Time.deltaTime);         // let go and it sags back together
        m_StretchA = Vector3.Lerp(m_StretchA, targetA, k);
        m_StretchB = Vector3.Lerp(m_StretchB, targetB, k);
        var skin = npc ? npc.Skin : null;
        float band = 0.1f * sc;
        if (!pulling && m_StretchA.sqrMagnitude < 1e-6f && m_StretchB.sqrMagnitude < 1e-6f)
        {
            m_Stretching = false;
            m_StretchA = m_StretchB = Vector3.zero;
            if (skin) skin.ClearSplit();
        }
        else if (skin)
        {
            float torn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 1f, m_Tension));
            skin.SetSplit(m_Center, m_Axis, band, m_StretchA, m_StretchB, torn);
        }
        if (pulling && m_Tears < TearAt.Length && m_Tension >= TearAt[m_Tears] && Time.time >= m_NextTear) TearSpot(band);

        for (int i = 0; i < m_Pre.Count; i++)                                        // the strings across the tears stretch with it
        {
            var (a, b) = m_Pre[i];
            var (ra, rb) = m_PreRest[i];
            if (a) { Vector3 p = transform.TransformPoint(ra); a.position = p + StretchAt(p, band); }
            if (b) { Vector3 p = transform.TransformPoint(rb); b.position = p + StretchAt(p, band); }
        }
    }

    static Vector3 Soft(Vector3 v, float max)
    {
        float m = v.magnitude;
        if (m < 1e-6f) return Vector3.zero;
        return v * (max * (float)System.Math.Tanh(m / max) / m);
    }

    // How far the skin at this (unstretched) point has moved: the same blend the skin shader uses.
    Vector3 StretchAt(Vector3 p, float band)
    {
        float s = Vector3.Dot(p - m_Center, m_Axis);
        float wA = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-band, band, s));
        return m_StretchA * wA + m_StretchB * (1f - wA);
    }

    // The stretched middle gives way in one spot: the skin splits open across the pull (a real gash in the body),
    // blood runs out, it makes a wet tearing sound, and strings of tissue stay stretched across the opening.
    void TearSpot(float band)
    {
        m_Tears++;
        m_NextTear = Time.time + 0.05f;
        if (!npc) return;
        float sc = Scale;
        var cam = Camera.main;
        Vector3 side = Vector3.ProjectOnPlane(cam ? cam.transform.position - m_Center : transform.forward, m_Axis);
        if (side.sqrMagnitude < 1e-4f) side = Vector3.ProjectOnPlane(transform.forward, m_Axis);
        side.Normalize();
        float h = Mathf.Lerp(0.26f, -0.3f, (m_Tears - 1f) / (TearAt.Length - 1f)) + Random.Range(-0.05f, 0.05f);   // down the middle, chest to belly
        Vector3 guess = m_Center + Vector3.up * h * sc + side * 0.3f * sc;
        guess -= m_Axis * Vector3.Dot(guess - m_Center, m_Axis);
        if (!GorillaNPC.SnapToSkin(npc.VisibleSkin, guess, out Vector3 p, out Vector3 n))
        {
            p = guess - side * 0.17f * sc;
            n = side;
        }
        Vector3 runs = Vector3.Cross(m_Axis, n);                                     // the split runs across the pull
        if (runs.sqrMagnitude < 1e-4f) runs = Vector3.up;
        runs.Normalize();
        var skin = npc.Skin;
        if (skin) skin.AddWound(transform, p, runs, Random.Range(0.03f, 0.045f) * sc, Random.Range(0.028f, 0.042f) * sc, Random.Range(2.2f, 3.2f));

        int strings = Random.Range(2, 4);
        for (int i = 0; i < strings; i++)
        {
            Vector3 q = p - n * Random.Range(0.008f, 0.025f) * sc + runs * Random.Range(-0.03f, 0.03f) * sc;
            Vector3 ra = q + m_Axis * 0.045f * sc, rb = q - m_Axis * 0.045f * sc;
            var a = new GameObject("tear string").transform;
            var b = new GameObject("tear string").transform;
            a.SetParent(transform, false);
            b.SetParent(transform, false);
            a.position = ra + StretchAt(ra, band);
            b.position = rb + StretchAt(rb, band);
            m_Pre.Add((a, b));
            m_PreRest.Add((transform.InverseTransformPoint(ra), transform.InverseTransformPoint(rb)));
            var mat = i == 1 && npc.chunkMaterial ? npc.chunkMaterial : npc.strandMaterial;
            GoreStrand.Create(npc, a, b, Random.Range(0.006f, 0.02f) * sc, Random.Range(0.45f, 1.5f) * sc, mat);
        }
        npc.PlayAt(GoreSound.Tear, p, 0.5f + 0.08f * m_Tears, Random.Range(0.85f, 1.25f));
        if (m_Tears % 2 == 0) npc.PlayAt(GoreSound.Squelch, p, 0.55f, Random.Range(0.95f, 1.2f), 0.04f);
        if (m_Tears == 4) npc.PlayAt(GoreSound.Crunch, p, 0.6f, 0.9f, 0.08f);
        npc.Bleed(transform, p + n * 0.01f * sc, n + Vector3.down * 0.5f, Random.Range(2.5f, 4.5f), m_Tears > 3);
        foreach (var hold in m_Holders) if (hold) hold.Buzz(0.9f);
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
            Vector3 at = SplitCenter + (m_StretchA + m_StretchB) * 0.5f + Random.insideUnitSphere * 0.06f;
            npc.Bleed(transform, at, Vector3.down + transform.forward * 0.3f, 1f, false);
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

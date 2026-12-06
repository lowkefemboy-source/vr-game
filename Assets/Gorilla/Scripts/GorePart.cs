using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A body part (head or arm) held on by a stretchy joint. Grab it (HandGrabber) and pull: it stretches
/// out of the body against growing resistance while sinew creaks, fibres pop and blood seeps from the
/// seam. Only the monster can finish it: keep it pulled all the way out to tear it off, squeeze a head
/// between both hands to crush it, punch it until it gives, or chop it off with an axe.
/// The part's pivot (transform position) is the cut point. Matching FX points on the body
/// (stumpPoints) and on this part (partPoints) mark arteries / spinal cord for blood and strands.
/// </summary>
public class GorePart : MonoBehaviour
{
    public enum Kind { Head, Arm }

    public Kind kind;
    public GorillaNPC npc;
    public Joint joint;
    [Tooltip("Bit for this part in the body variant mask: head 1, left arm 2, right arm 4.")]
    public int bit;
    [Tooltip("The gory cut piece, hidden until the part is ripped off.")]
    public Renderer pieceRenderer;
    [Tooltip("Artery / cord points on the body side of this cut.")]
    public Transform[] stumpPoints;
    [Tooltip("Matching points on this part, same order as stumpPoints.")]
    public Transform[] partPoints;

    [Header("Tearing")]
    [Tooltip("How far (metres) the part stretches out of the body before it tears. Same as the joint's linear limit.")]
    public float maxStretch = 0.06f;
    [Tooltip("Seconds it has to stay pulled all the way out before it tears.")]
    public float ripHold = 0.45f;
    [Tooltip("Radius of the seam that seeps blood while it's stretched.")]
    public float seamRadius = 0.05f;
    [Tooltip("Punch / blade damage it takes before it gives.")]
    public float health = 100f;

    public bool Attached => joint != null;
    /// <summary>0 = resting, 1 = stretched as far as it goes (about to tear).</summary>
    public float Tension { get; private set; }
    /// <summary>How far (world) the part is pulled out of its socket right now.</summary>
    public Vector3 Stretch { get; private set; }
    /// <summary>Goes up each time a fibre pops while it's pulled (grabbers pulse the controller on it).</summary>
    public int Pops { get; private set; }
    public int Holders => m_Holders.Count;

    readonly List<HandGrabber> m_Holders = new List<HandGrabber>();
    Rigidbody m_Base, m_Body;
    Vector3 m_RestLocal;
    AudioSource m_Creak;
    ParticleSystem m_Seep;
    float m_Full, m_NextPop, m_Squeeze;

    void Start()
    {
        m_Base = joint ? joint.connectedBody : null;
        m_Body = GetComponent<Rigidbody>();
        if (m_Base) m_RestLocal = m_Base.transform.InverseTransformPoint(transform.position);
    }

    public void AddHolder(HandGrabber g)
    {
        if (!m_Holders.Contains(g)) m_Holders.Add(g);
        if (m_Holders.Count == 2) m_Squeeze = HandSpan();
    }

    public void RemoveHolder(HandGrabber g) => m_Holders.Remove(g);

    bool MonsterHolds()
    {
        foreach (var h in m_Holders)
            if (h && h.IsMonster) return true;
        return false;
    }

    float HandSpan() => m_Holders.Count >= 2 && m_Holders[0] && m_Holders[1]
        ? Vector3.Distance(m_Holders[0].transform.position, m_Holders[1].transform.position) : 0f;

    float YankSpeed()
    {
        float s = 0f;
        foreach (var h in m_Holders)
            if (h) s = Mathf.Max(s, h.Velocity.magnitude / h.Scale);
        return s;
    }

    void Update()
    {
        if (!joint || !m_Base) return;
        Vector3 rest = m_Base.transform.TransformPoint(m_RestLocal);
        Stretch = transform.position - rest;
        Vector3 outward = rest - m_Base.worldCenterOfMass;
        outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.up;
        float along = Vector3.Dot(Stretch, outward);
        float pulled = Mathf.Max(0f, along) + 0.85f * (Stretch - along * outward).magnitude;   // pushing it in doesn't count
        Tension = Mathf.InverseLerp(maxStretch * 0.2f, maxStretch * 0.96f, pulled);

        UpdateCreak();
        UpdateSeep(rest);

        if (Holders > 0 && Tension > 0.6f && Time.time >= m_NextPop)       // ligaments popping
        {
            Pops++;
            if (npc) npc.PlayAt(GoreSound.Crack, transform.position, 0.12f + 0.35f * Tension, 1.4f);
            m_NextPop = Time.time + Random.Range(0.16f, 0.42f) * (1.5f - Tension);
        }

        bool monster = MonsterHolds();
        if (monster && kind == Kind.Head && m_Holders.Count >= 2 && m_Squeeze > 0.12f && HandSpan() < m_Squeeze * 0.55f)
        {
            Crush();                                                       // squeezed between both hands
            return;
        }
        m_Full = monster && Tension >= 0.97f ? m_Full + Time.deltaTime : 0f;
        if (m_Full >= ripHold) Rip(YankSpeed());
    }

    void UpdateCreak()
    {
        float target = Tension > 0.03f ? Tension * Tension * 0.9f : 0f;
        if (!m_Creak)
        {
            if (target <= 0f) return;
            m_Creak = gameObject.AddComponent<AudioSource>();
            m_Creak.clip = GoreAudio.CreakLoop;
            m_Creak.loop = true;
            m_Creak.playOnAwake = false;
            m_Creak.spatialBlend = 1f;
            m_Creak.minDistance = 0.6f;
            m_Creak.maxDistance = 20f;
            m_Creak.dopplerLevel = 0f;
            m_Creak.volume = 0f;
            m_Creak.time = Random.value * m_Creak.clip.length * 0.9f;   // each limb starts somewhere else in the loop
            m_Creak.Play();
        }
        m_Creak.volume = Mathf.MoveTowards(m_Creak.volume, target, Time.deltaTime * 4f);
        m_Creak.pitch = 0.75f + 0.45f * Tension;
    }

    // Blood trickles out around the stretched seam, more the harder it's pulled.
    void UpdateSeep(Vector3 rest)
    {
        float rate = Tension > 0.3f ? Mathf.Lerp(6f, 80f, (Tension - 0.3f) / 0.7f) : 0f;
        if (!m_Seep)
        {
            if (rate <= 0f || !npc) return;
            m_Seep = npc.MakeSeep(seamRadius);
        }
        var emission = m_Seep.emission;
        emission.rateOverTime = rate;
        Vector3 axis = Stretch.sqrMagnitude > 1e-6f ? Stretch.normalized : (transform.position - m_Base.worldCenterOfMass).normalized;
        m_Seep.transform.SetPositionAndRotation(rest + Stretch * 0.5f, Quaternion.LookRotation(axis));
    }

    /// <summary>Punches and blade hits. Enough damage knocks the part off (a hard enough blow pops a head).</summary>
    public void Damage(float amount, Vector3 point, Vector3 dir)
    {
        if (!joint) return;
        health -= amount;
        if (npc) npc.HitEffect(point, dir, amount);
        if (m_Body) m_Body.AddForceAtPosition(dir * amount * 0.04f, point, ForceMode.Impulse);
        if (health > 0f) return;
        if (kind == Kind.Head && amount >= 45f) Crush();
        else
        {
            Rip(amount * 0.06f);
            if (m_Body) m_Body.AddForce(dir * 3f, ForceMode.VelocityChange);
        }
    }

    public void Rip(float yank = 0f)
    {
        if (!joint) return;
        var body = joint.connectedBody;
        Detach();
        if (pieceRenderer) pieceRenderer.enabled = true;
        if (npc) npc.OnRip(this, body, yank);
    }

    public void Crush()
    {
        if (!joint) return;
        var body = joint.connectedBody;
        Detach();
        foreach (var h in m_Holders.ToArray())
            if (h) h.Drop();
        m_Holders.Clear();
        if (npc) npc.OnCrush(this, body);
    }

    void Detach()
    {
        Destroy(joint);
        joint = null;
        Tension = 0f;
        Stretch = Vector3.zero;
        m_Full = 0f;
        if (m_Creak)
        {
            m_Creak.Stop();
            Destroy(m_Creak);
        }
        if (m_Seep)
        {
            m_Seep.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(m_Seep.gameObject, 3f);
            m_Seep = null;
        }
    }

    /// <summary>Dead: stop holding the pose (keeps the stretchy linear hold).</summary>
    public void GoLimp()
    {
        if (joint is ConfigurableJoint cj) cj.slerpDrive = new JointDrive();
    }
}

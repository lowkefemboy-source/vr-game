using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Grab physics objects with the grip button. Holding a gorilla's head or arm and pulling stretches it out
/// of the body, but only the monster can tear it off - or crush a head between both hands, punch parts
/// loose, or chop them off with an axe. Let go to throw. Put it on the hand follower transform.
/// </summary>
public class HandGrabber : MonoBehaviour
{
    public XRNode node = XRNode.LeftHand;
    public LayerMask grabLayers;
    public float grabRadius = 0.08f;
    [Tooltip("Spring between your hand and a part that's still attached (higher = it follows your hand more).")]
    public float pullSpring = 4000f;
    [Tooltip("If the monster's hand gets this far (metres) from a part that won't come off, it tears anyway.")]
    public float forceRipDistance = 0.32f;
    public float throwMultiplier = 1.4f;
    [Tooltip("Hand speed (m/s) that counts as a punch.")]
    public float punchSpeed = 3.2f;

    Rigidbody m_Anchor;
    ConfigurableJoint m_Joint;
    Rigidbody m_Held;
    GorePart m_HeldPart;
    IPullable m_Pull;
    GoreWeapon m_Weapon;
    MiningTool m_Tool;
    PlayerRole m_Role;
    Vector3 m_LocalPoint, m_HandLocal, m_LastPos, m_Velocity;
    bool m_WasDown, m_PartAttached, m_Static;
    int m_LastPops;
    float m_NextPunch;
    InputDevice m_Device;
    Collider[] m_PlayerColliders;
    readonly Collider[] m_Hits = new Collider[12];

    public bool IsMonster => m_Role && m_Role.isMonster;
    /// <summary>The monster weapon on this hand, if your monster has one (set by PlayerRole).</summary>
    [System.NonSerialized] public MonsterArm arm;
    public Vector3 Velocity => m_Velocity;
    public float Scale => transform.lossyScale.x;
    /// <summary>Holding a torn-off body part or chunk (other players see it in your hand).</summary>
    public bool HoldingGore => m_Held && !m_Static && m_Held.GetComponent<GoreImpact>() != null;
    public bool IsHolding(GameObject go) => m_Held && m_Held.gameObject == go;
    /// <summary>Something is in this hand (a held hand doesn't punch ore).</summary>
    public bool Holding => m_Held;
    /// <summary>The pickaxe in this hand, if any (tier 1-4, 0 = none).</summary>
    public int HeldToolTier => m_Tool ? m_Tool.tier : 0;

    /// <summary>Put something in this hand right away (a head you just tore off another player).</summary>
    public void ForceGrab(Rigidbody rb, bool keepPose = false)
    {
        if (!rb || !enabled) return;
        if (m_Held) Drop();
        if (!keepPose)                                  // a small piece jumps into the palm; a big one is held where it is
        {
            rb.position = transform.position + transform.forward * 0.05f * Scale;
            rb.transform.position = rb.position;
        }
        m_Held = rb;
        m_LocalPoint = m_HandLocal = rb.transform.InverseTransformPoint(transform.position);
        foreach (var mine in rb.GetComponentsInChildren<Collider>())
            foreach (var pc in m_PlayerColliders)
                if (mine && pc) Physics.IgnoreCollision(mine, pc, true);
        MakeJoint(true);
        Buzz(1f);
    }

    void OnDisable()
    {
        if (m_Held) Drop();
        m_WasDown = false;
    }

    /// <summary>
    /// While holding something that won't come with you (a part that's still attached, or the live
    /// gorilla's pinned body) the visible hand stays wrapped around it instead of following the controller.
    /// </summary>
    public bool TryGetHeldHandPosition(out Vector3 position)
    {
        position = default;
        if (!m_Held || !(m_Static || (m_HeldPart && m_HeldPart.Attached))) return false;
        position = m_Held.transform.TransformPoint(m_HandLocal);
        if (m_Pull is NpcGoreSpot spot) position += spot.HandOffset(this);   // the skin you're stretching pulls it along
        return true;
    }

    /// <summary>Where on what you're holding your hand took hold (moves with it).</summary>
    public Vector3 GrabPoint => m_Held ? m_Held.transform.TransformPoint(m_HandLocal) : transform.position;

    public void Buzz(float amount)
    {
        if (m_Device.isValid) m_Device.SendHapticImpulse(0u, Mathf.Clamp01(amount), 0.06f);
    }

    void Start()
    {
        var go = new GameObject(name + " Grab Anchor");
        go.transform.SetPositionAndRotation(transform.position, transform.rotation);
        m_Anchor = go.AddComponent<Rigidbody>();
        m_Anchor.isKinematic = true;
        m_LastPos = transform.position;
        m_Role = GetComponentInParent<PlayerRole>();
        m_PlayerColliders = transform.root.GetComponentsInChildren<Collider>(true);
    }

    void OnDestroy()
    {
        if (m_Anchor) Destroy(m_Anchor.gameObject);
    }

    void FixedUpdate()
    {
        m_Anchor.MovePosition(transform.position);
        m_Anchor.MoveRotation(transform.rotation);
        m_Velocity = (transform.position - m_LastPos) / Time.fixedDeltaTime;
        m_LastPos = transform.position;
    }

    void Update()
    {
        bool down = false;
        m_Device = InputDevices.GetDeviceAtXRNode(node);
        if (arm && arm.ReplacesHand)                    // a chainsaw or drill where the hand was: nothing to grab with
        {
            if (m_Held) Drop();
            m_WasDown = false;
            return;
        }
        if (m_Device.isValid && m_Device.TryGetFeatureValue(CommonUsages.grip, out float grip)) down = grip > 0.6f;
        if (down && !m_WasDown) TryGrab();
        if (!down && m_WasDown) Release();
        m_WasDown = down;

        if (!m_Held)
        {
            if (!arm) Punch();                          // a weapon hand hits with its weapon instead
            return;
        }
        if (m_Static)
        {
            float pull = (transform.position - m_Held.transform.TransformPoint(m_HandLocal)).magnitude;
            if (m_Pull != null && (m_Pull as Object))                   // a head, an arm, an eye, the guts
            {
                var net = m_Pull;
                if (IsMonster && net.Pull(this, pull / Scale))
                {
                    if (m_Pull == net) Drop();                          // (unless what came out is in this hand now)
                }
                else if (pull > (IsMonster ? 1.2f : 0.35f) * Scale) Release();   // a carried player lags behind your hand a bit
                return;
            }
            if (pull > 0.35f * Scale) Release();
            else if (!m_Held.isKinematic) { m_Static = false; MakeJoint(true); }     // it died while you held it
            return;
        }
        if (!m_HeldPart) return;
        if (m_HeldPart.Attached)
        {
            float stretch = (transform.position - m_Held.transform.TransformPoint(m_LocalPoint)).magnitude;
            if (IsMonster && stretch > forceRipDistance * Scale) m_HeldPart.Rip(m_Velocity.magnitude);
            else Rumble(m_HeldPart.Tension);
        }
        if (m_PartAttached && m_HeldPart && !m_HeldPart.Attached && m_Held)   // it just tore off: it's yours now
        {
            MakeJoint(true);
            Buzz(1f);
        }
        m_PartAttached = m_HeldPart && m_HeldPart.Attached;
    }

    void Rumble(float tension)
    {
        if (m_HeldPart.Pops != m_LastPops)
        {
            m_LastPops = m_HeldPart.Pops;
            m_Device.SendHapticImpulse(0u, 0.55f + 0.45f * tension, 0.035f);
        }
        else if (tension > 0.03f)
        {
            m_Device.SendHapticImpulse(0u, (0.06f + 0.5f * tension * tension) * Random.Range(0.7f, 1f), 0.05f);
        }
    }

    // A fast empty-handed swing into a gorilla is a punch (only the monster's punches do real damage).
    void Punch()
    {
        if (Time.time < m_NextPunch || m_Velocity.magnitude < punchSpeed * Scale) return;
        int n = Physics.OverlapSphereNonAlloc(transform.position, grabRadius * Scale, m_Hits, grabLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var net = m_Hits[i].GetComponent<NetBodyPart>();
            if (net)
            {
                m_NextPunch = Time.time + 0.3f;
                if (IsMonster) net.Punch(this, m_Hits[i].ClosestPoint(transform.position), m_Velocity / Scale);
                Buzz(0.4f + Mathf.Clamp01(m_Velocity.magnitude / 8f));
                return;
            }
            var npc = m_Hits[i].GetComponentInParent<GorillaNPC>();
            if (!npc) continue;
            m_NextPunch = Time.time + 0.3f;
            npc.Punch(m_Hits[i], m_Hits[i].ClosestPoint(transform.position), m_Velocity / Scale, IsMonster);
            Buzz(0.4f + Mathf.Clamp01(m_Velocity.magnitude / 8f));
            return;
        }
    }

    void TryGrab()
    {
        int n = Physics.OverlapSphereNonAlloc(transform.position, grabRadius * Scale, m_Hits, grabLayers, QueryTriggerInteraction.Ignore);
        Rigidbody best = null;
        Vector3 bestPoint = Vector3.zero;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var rb = m_Hits[i].attachedRigidbody;
            if (!rb) continue;
            Vector3 p = m_Hits[i].ClosestPoint(transform.position);
            float d = (p - transform.position).sqrMagnitude + (rb.isKinematic ? 0.0004f : 0f);   // prefer what can move
            var spot = m_Hits[i].GetComponent<NpcGoreSpot>();
            if (spot) d -= spot.kind == NpcGoreSpot.Kind.Torso ? 0.0006f : 0.0012f;              // eyes/guts first, then the body beats the plain torso                              // ...but an eye or the guts wins
            if (d < bestDistance)
            {
                bestDistance = d;
                best = rb;
                bestPoint = p;
            }
        }
        if (!best) return;
        m_Held = best;
        m_HeldPart = best.GetComponent<GorePart>();
        m_Pull = best.GetComponent<IPullable>();
        if (m_Pull != null) m_Pull.AddHolder(this);
        m_Weapon = best.GetComponent<GoreWeapon>();
        if (m_Weapon) m_Weapon.wielder = this;
        m_Tool = best.GetComponent<MiningTool>();
        if (m_Tool) m_Tool.wielder = this;
        m_LocalPoint = best.transform.InverseTransformPoint(bestPoint);
        m_HandLocal = best.transform.InverseTransformPoint(transform.position);
        m_PartAttached = m_HeldPart && m_HeldPart.Attached;
        m_Static = best.isKinematic;
        if (m_HeldPart)
        {
            m_HeldPart.AddHolder(this);
            m_LastPops = m_HeldPart.Pops;
        }
        foreach (var mine in best.GetComponentsInChildren<Collider>())                   // what you hold never shoves you
            foreach (var pc in m_PlayerColliders)
                if (mine && pc) Physics.IgnoreCollision(mine, pc, true);
        if (!m_Static) MakeJoint(!m_PartAttached);
        Buzz(0.25f);
    }

    /// <summary>Rigid hold for loose objects; a spring you pull against while the part is still attached.</summary>
    void MakeJoint(bool rigid)
    {
        if (m_Joint) Destroy(m_Joint);
        var j = m_Held.gameObject.AddComponent<ConfigurableJoint>();
        j.connectedBody = m_Anchor;
        j.autoConfigureConnectedAnchor = false;
        j.anchor = m_LocalPoint;
        j.connectedAnchor = Vector3.zero;
        if (rigid)          // held firmly: it moves and turns with your hand
        {
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
            j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Locked;
        }
        else
        {
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Free;
            var drive = new JointDrive { positionSpring = pullSpring, positionDamper = 90f, maximumForce = 2000f };
            j.xDrive = drive;
            j.yDrive = drive;
            j.zDrive = drive;
        }
        m_Joint = j;
    }

    /// <summary>Let go without throwing (the thing you held is gone, e.g. a crushed head).</summary>
    public void Drop()
    {
        if (m_Joint) Destroy(m_Joint);
        Clear();
    }

    void Release()
    {
        if (m_Joint) Destroy(m_Joint);
        if (m_Held && !m_Static && !m_Held.isKinematic && !(m_HeldPart && m_HeldPart.Attached))
        {
            m_Held.linearVelocity = Vector3.ClampMagnitude(m_Velocity * throwMultiplier, 9f * Scale);
            m_Held.angularVelocity = Vector3.zero;
        }
        Clear();
    }

    void Clear()
    {
        if (m_HeldPart) m_HeldPart.RemoveHolder(this);
        if (m_Pull != null && (m_Pull as Object)) m_Pull.RemoveHolder(this);
        m_Pull = null;
        if (m_Weapon && m_Weapon.wielder == this) m_Weapon.wielder = null;
        if (m_Tool && m_Tool.wielder == this) m_Tool.wielder = null;
        m_Tool = null;
        m_Joint = null;
        m_Held = null;
        m_HeldPart = null;
        m_Weapon = null;
        m_PartAttached = false;
        m_Static = false;
    }
}

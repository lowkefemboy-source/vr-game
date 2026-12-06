using UnityEngine;

/// <summary>
/// Gorilla-style arm locomotion: put your hands on any surface and push to run, climb and jump.
/// Hands stick where they touch; moving the controller then moves your body the other way.
/// When you let go while moving, your arm speed turns into a jump.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[DefaultExecutionOrder(-50)]
public class ApeLocomotion : MonoBehaviour
{
    [Header("Tracked rig")]
    public Transform head;
    public Transform leftController;
    public Transform rightController;

    [Header("Physical hands (where the hands really are, set every frame)")]
    public Transform leftHand;
    public Transform rightHand;

    [Header("Body colliders")]
    public SphereCollider headCollider;
    public CapsuleCollider bodyCollider;
    [Tooltip("How far below your eyes the body collider reaches. Sets how tall the gorilla stands.")]
    public float bodyHeight = 1.0f;

    [Header("Hands")]
    [Tooltip("Offset from the controller to the middle of the hand, in controller space.")]
    public Vector3 leftHandOffset = new Vector3(0.01f, -0.02f, -0.03f);
    public Vector3 rightHandOffset = new Vector3(-0.01f, -0.02f, -0.03f);
    public float handRadius = 0.07f;
    [Tooltip("Gorilla arms: your in-game hands reach this much farther than your real hands.")]
    [Range(1f, 2f)] public float armLengthMultiplier = 1.35f;
    public float maxArmLength = 1.8f;
    [Tooltip("If a stuck hand ends up this far from the controller, it lets go.")]
    public float unstickDistance = 0.45f;

    [Header("Feel")]
    [Tooltip("1 = normal gravity. Lower = floatier jumps, easier to move.")]
    [Range(0.1f, 1.5f)] public float gravityScale = 0.7f;
    [Tooltip("How much of your arm speed turns into a jump.")]
    public float jumpMultiplier = 1.2f;
    [Tooltip("Fastest you can launch yourself, in m/s.")]
    public float maxJumpSpeed = 7f;
    [Tooltip("How fast sliding stops when your body is on the ground. 0 = ice.")]
    public float groundFriction = 7f;
    [Tooltip("Arm speed (m/s) needed before a push becomes a jump.")]
    public float velocityLimit = 0.3f;
    [Range(2, 32)] public int velocityHistorySize = 8;
    [Tooltip("What the hands can grab. Leave out the player's own layer (Ignore Raycast).")]
    public LayerMask locomotionLayers = ~(1 << 2);

    public bool LeftTouching { get; private set; }
    public bool RightTouching { get; private set; }
    /// <summary>A ripped-off arm can't push or climb.</summary>
    [System.NonSerialized] public bool leftDisabled, rightDisabled;
    /// <summary>Dead (head ripped off): no moving until you respawn.</summary>
    [System.NonSerialized] public bool frozen;
    public Vector3 SpawnPoint { get; private set; }

    Rigidbody m_Body;
    Vector3 m_LastLeft, m_LastRight, m_LastHead, m_LastBodyPos;
    readonly Vector3[] m_Velocities = new Vector3[32];
    int m_VelocityCount, m_VelocityIndex;
    readonly Collider[] m_Overlap = new Collider[8];

    void Awake()
    {
        m_Body = GetComponent<Rigidbody>();
        m_Body.useGravity = false;
        m_Body.freezeRotation = true;
        m_Body.interpolation = RigidbodyInterpolation.None;
        m_Body.collisionDetectionMode = CollisionDetectionMode.Continuous;

        // Slide off walls instead of sticking to them.
        var slippery = new PhysicsMaterial("ApeNoFriction")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        if (headCollider) headCollider.sharedMaterial = slippery;
        if (bodyCollider) bodyCollider.sharedMaterial = slippery;

        // a hand-sized sphere (never in the world) used to measure how deep a hand is inside something
        var probe = new GameObject("Hand Probe") { layer = 2, hideFlags = HideFlags.HideInHierarchy };
        probe.transform.position = new Vector3(0f, -10000f, 0f);          // parked far below the world: touches nothing
        m_Probe = probe.AddComponent<SphereCollider>();
        m_Probe.isTrigger = true;
    }

    SphereCollider m_Probe;

    void Start()
    {
        PlaceBodyCollider();
        m_LastLeft = HandTarget(leftController, leftHandOffset);
        m_LastRight = HandTarget(rightController, rightHandOffset);
        m_LastHead = head.position;
        m_LastBodyPos = transform.position;
        SpawnPoint = transform.position;
    }

    /// <summary>Thrown: fly off with this velocity.</summary>
    public void Fling(Vector3 velocity)
    {
        m_Body.linearVelocity = velocity;
    }

    /// <summary>Move the whole player somewhere (respawn), hands and fling history included.</summary>
    public void Teleport(Vector3 position)
    {
        Vector3 delta = position - transform.position;
        transform.position = position;
        m_Body.position = position;
        m_Body.linearVelocity = Vector3.zero;
        m_LastLeft += delta;
        m_LastRight += delta;
        m_LastHead += delta;
        m_LastBodyPos = position;
        m_VelocityCount = 0;
    }

    void FixedUpdate()
    {
        if (frozen)
        {
            m_Body.linearVelocity = Vector3.zero;
            return;
        }
        m_Body.AddForce(Physics.gravity * gravityScale, ForceMode.Acceleration);

        // Ground friction: stop sliding once the body rests on something (not while jumping up).
        Vector3 v = m_Body.linearVelocity;
        if (groundFriction > 0f && bodyCollider && v.y < 0.5f && IsGrounded())
        {
            float keep = Mathf.Exp(-groundFriction * Time.fixedDeltaTime);
            m_Body.linearVelocity = new Vector3(v.x * keep, v.y, v.z * keep);
        }
    }

    bool IsGrounded()
    {
        Transform t = bodyCollider.transform;
        float r = bodyCollider.radius * Mathf.Abs(t.lossyScale.x);
        Vector3 bottom = t.position + Vector3.down * (bodyCollider.height * 0.5f - r);
        return Physics.CheckSphere(bottom + Vector3.down * 0.04f, r * 0.95f, locomotionLayers,
                                   QueryTriggerInteraction.Ignore);
    }

    void Update()
    {
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        PlaceBodyCollider();

        // A tiny downward nudge keeps a resting hand pressed onto the surface it is on.
        Vector3 sink = Physics.gravity * gravityScale * (2f * dt * dt);

        Vector3 targetLeft = HandTarget(leftController, leftHandOffset);
        Vector3 targetRight = HandTarget(rightController, rightHandOffset);

        Vector3 contactLeft = targetLeft, contactRight = targetRight;
        bool hitLeft = !frozen && !leftDisabled && Sweep(m_LastLeft, targetLeft - m_LastLeft + sink, handRadius, out contactLeft);
        bool hitRight = !frozen && !rightDisabled && Sweep(m_LastRight, targetRight - m_LastRight + sink, handRadius, out contactRight);

        // A stuck hand stays put, so the body moves opposite to the controller.
        Vector3 pushLeft = hitLeft ? (LeftTouching ? m_LastLeft : contactLeft) - targetLeft : Vector3.zero;
        Vector3 pushRight = hitRight ? (RightTouching ? m_LastRight : contactRight) - targetRight : Vector3.zero;
        Vector3 move = hitLeft && hitRight ? (pushLeft + pushRight) * 0.5f : pushLeft + pushRight;

        if (hitLeft || hitRight) m_Body.linearVelocity = Vector3.zero;

        if (move.sqrMagnitude > 0f)
        {
            // Never push the head through a wall.
            float headRadius = headCollider ? headCollider.radius * headCollider.transform.lossyScale.x : 0.12f;
            Vector3 headTarget = head.position + move;
            if (Sweep(m_LastHead, headTarget - m_LastHead, headRadius, out Vector3 headStop))
                move = headStop - head.position;
            transform.position += move;
        }
        m_LastHead = head.position;

        // Where the hands end up after the body moved.
        targetLeft = HandTarget(leftController, leftHandOffset);
        targetRight = HandTarget(rightController, rightHandOffset);
        LeftTouching = !frozen && !leftDisabled ? ResolveHand(ref m_LastLeft, targetLeft, sink) : Free(ref m_LastLeft, targetLeft);
        RightTouching = !frozen && !rightDisabled ? ResolveHand(ref m_LastRight, targetRight, sink) : Free(ref m_LastRight, targetRight);
        if (leftHand)
        {
            leftHand.position = m_LastLeft;
            leftHand.rotation = leftController.rotation;
        }
        if (rightHand)
        {
            rightHand.position = m_LastRight;
            rightHand.rotation = rightController.rotation;
        }

        // Fling: while a hand touches, recent body speed becomes velocity, kept when you let go.
        int size = Mathf.Clamp(velocityHistorySize, 2, m_Velocities.Length);
        m_Velocities[m_VelocityIndex % size] = (transform.position - m_LastBodyPos) / dt;
        m_VelocityIndex = (m_VelocityIndex + 1) % size;
        m_VelocityCount = Mathf.Min(m_VelocityCount + 1, size);
        m_LastBodyPos = transform.position;

        if (hitLeft || hitRight)
        {
            Vector3 average = Vector3.zero;
            for (int i = 0; i < m_VelocityCount; i++) average += m_Velocities[i];
            average /= Mathf.Max(1, m_VelocityCount);
            if (average.magnitude > velocityLimit)
                m_Body.linearVelocity = Vector3.ClampMagnitude(average * jumpMultiplier, maxJumpSpeed);
        }
    }

    /// <summary>The player turned in place (right stick): planted hands and the fling history turn with the body.</summary>
    public void TurnAround(Vector3 pivot, float angle)
    {
        Quaternion q = Quaternion.AngleAxis(angle, Vector3.up);
        m_LastLeft = pivot + q * (m_LastLeft - pivot);
        m_LastRight = pivot + q * (m_LastRight - pivot);
        m_LastHead = pivot + q * (m_LastHead - pivot);
        m_VelocityCount = 0;
    }

    Vector3 HandTarget(Transform controller, Vector3 offset)
    {
        Vector3 p = controller.TransformPoint(offset);
        p = head.position + (p - head.position) * armLengthMultiplier;   // long gorilla arms
        Vector3 fromHead = p - head.position;
        if (fromHead.magnitude > maxArmLength) p = head.position + fromHead.normalized * maxArmLength;
        return p;
    }

    static bool Free(ref Vector3 last, Vector3 target)
    {
        last = target;
        return false;
    }

    bool ResolveHand(ref Vector3 last, Vector3 target, Vector3 sink)
    {
        bool touching = Sweep(last, target - last + sink, handRadius, out Vector3 contact);
        last = touching ? contact : target;
        if ((last - target).magnitude > unstickDistance * transform.lossyScale.x)
        {
            last = target;
            touching = false;
        }
        return touching;
    }

    /// <summary>
    /// Moves a sphere from 'from' by 'delta' and stops it at the first surface. A hand that has ended up inside
    /// something (the body got pushed, a thin wall, a moving prop) is first pushed back out; it only holds on
    /// while you keep pushing into the surface, and comes free the moment you pull away.
    /// </summary>
    bool Sweep(Vector3 from, Vector3 delta, float radius, out Vector3 end)
    {
        bool pressed = false;
        Vector3 outward = Vector3.zero;
        int n = Physics.OverlapSphereNonAlloc(from, radius * 0.98f, m_Overlap, locomotionLayers, QueryTriggerInteraction.Ignore);
        if (n > 0)
        {
            m_Probe.radius = radius;
            for (int i = 0; i < n; i++)
            {
                var c = m_Overlap[i];
                if (Physics.ComputePenetration(m_Probe, from, Quaternion.identity, c, c.transform.position, c.transform.rotation,
                                               out Vector3 dir, out float dist))
                {
                    from += dir * (dist + 0.001f);
                    outward += dir;
                    pressed = true;
                }
            }
        }
        end = from + delta;
        if (pressed && Vector3.Dot(delta, outward) <= 0f)
        {
            end = from;   // still pushing into the surface: hold on
            return true;
        }
        float distance = delta.magnitude;
        if (distance < 1e-5f)
        {
            end = from;
            return pressed;
        }
        Vector3 direction = delta / distance;
        if (Physics.SphereCast(from, radius, direction, out RaycastHit hit, distance, locomotionLayers,
                QueryTriggerInteraction.Ignore))
        {
            end = from + direction * Mathf.Max(0f, hit.distance - 0.002f);
            return true;
        }
        return false;
    }

    void PlaceBodyCollider()
    {
        if (!bodyCollider) return;
        Transform t = bodyCollider.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f) forward = transform.forward;
        t.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        float height = Mathf.Max(bodyHeight - 0.1f, bodyCollider.radius * 2f);
        bodyCollider.direction = 1;
        bodyCollider.height = height;
        bodyCollider.center = Vector3.zero;
        t.position = head.position + Vector3.down * (0.1f + height * 0.5f);
    }
}

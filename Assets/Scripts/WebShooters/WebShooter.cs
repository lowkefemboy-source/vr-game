using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Web shooter on one hand.
/// Hold the trigger: shoot a web where the hand points; it sticks and you swing on it.
/// Let go of the trigger: the web breaks.
/// Yank your hand back toward you fast while attached: you get flung toward where the web is stuck.
/// The web is drawn as a stretchy rope (it sags when slack and wobbles when it snaps tight).
/// </summary>
public class WebShooter : MonoBehaviour
{
    [Tooltip("The tracked controller of this hand; the web shoots along its forward axis")]
    public Transform hand;

    [Tooltip("Trigger value (0-1), e.g. XRI Left Interaction/Activate Value")]
    public InputActionProperty triggerAction;

    public WebSwingMotor motor;

    [Header("Shooting")]
    public float range = 60f;
    public float webTravelSpeed = 110f;
    [Tooltip("How much shorter than the shot distance the web settles to (1 = no pull, 0.8 = pulls you in a bit)")]
    public float restLengthFactor = 0.88f;

    [Header("Yank (fast pull) fling")]
    [Tooltip("How fast you must pull your hand back (m/s) to trigger a fling")]
    public float yankSpeed = 1.6f;
    [Tooltip("Speed added toward the web anchor when you yank")]
    public float flingSpeed = 16f;
    [Tooltip("Extra upward kick on a fling")]
    public float flingLift = 3f;
    public float yankCooldown = 0.6f;

    [Header("Rope look")]
    public int ropePoints = 28;
    public float ropeWidth = 0.012f;
    public Color ropeColor = new Color(0.95f, 0.95f, 0.97f);

    public Vector3 Anchor => m_AnchorParent != null ? m_AnchorParent.TransformPoint(m_AnchorLocal) : m_AnchorWorld;
    public float RestLength { get; private set; }
    public bool Attached => m_State == State.Attached;

    enum State { Idle, Shooting, Attached, Missed }

    State m_State;
    Vector3 m_Target;
    Transform m_AnchorParent;
    Vector3 m_AnchorLocal, m_AnchorWorld;
    float m_Travel;
    bool m_TargetHit;
    bool m_TriggerWasDown;

    Vector3 m_LastHandLocal;
    Vector3 m_HandVelocity;
    float m_LastYank = -10f;

    LineRenderer m_Line;
    Vector3[] m_Points, m_Prev;

    void Awake()
    {
        m_Line = gameObject.AddComponent<LineRenderer>();
        m_Line.useWorldSpace = true;
        m_Line.startWidth = ropeWidth;
        m_Line.endWidth = ropeWidth * 0.7f;
        m_Line.material = new Material(Shader.Find("Sprites/Default"));
        m_Line.startColor = m_Line.endColor = ropeColor;
        m_Line.numCapVertices = 2;
        m_Line.enabled = false;
        m_Points = new Vector3[ropePoints];
        m_Prev = new Vector3[ropePoints];
    }

    void OnEnable() => triggerAction.action?.Enable();

    void OnDisable()
    {
        Break();
    }

    void Update()
    {
        TrackHandVelocity();

        var down = triggerAction.action != null && triggerAction.action.ReadValue<float>() > 0.5f;
        if (down && !m_TriggerWasDown) Shoot();
        if (!down && m_TriggerWasDown) Break();
        m_TriggerWasDown = down;

        switch (m_State)
        {
            case State.Shooting:
            case State.Missed:
                FlyWeb();
                break;
            case State.Attached:
                CheckYank();
                break;
        }

        UpdateRope();
    }

    void TrackHandVelocity()
    {
        // Hand speed relative to the player's body, so flying fast doesn't count as "yanking".
        var local = motor.transform.InverseTransformPoint(hand.position);
        var v = (local - m_LastHandLocal) / Mathf.Max(Time.deltaTime, 0.0001f);
        m_HandVelocity = Vector3.Lerp(m_HandVelocity, motor.transform.TransformDirection(v), 0.5f);
        m_LastHandLocal = local;
    }

    void Shoot()
    {
        Break();
        var origin = hand.position;
        var dir = hand.forward;
        m_TargetHit = false;
        m_Target = origin + dir * range;
        var best = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(origin, dir, range, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(motor.transform)) continue; // ignore the player and their hands
            if (hit.distance < best)
            {
                best = hit.distance;
                m_Target = hit.point;
                m_TargetHit = true;
                m_AnchorParent = hit.collider.transform;
            }
        }

        m_State = m_TargetHit ? State.Shooting : State.Missed;
        m_Travel = 0f;
        for (var i = 0; i < ropePoints; i++) m_Points[i] = m_Prev[i] = origin;
        m_Line.enabled = true;
    }

    void FlyWeb()
    {
        var dist = Vector3.Distance(hand.position, m_Target);
        m_Travel += webTravelSpeed * Time.deltaTime;
        if (m_Travel < dist) return;

        if (m_State == State.Missed)
        {
            Break();
            return;
        }

        m_State = State.Attached;
        m_AnchorWorld = m_Target;
        m_AnchorLocal = m_AnchorParent != null ? m_AnchorParent.InverseTransformPoint(m_Target) : m_Target;
        RestLength = Vector3.Distance(motor.SwingPoint, m_Target) * restLengthFactor;
        motor.Attach(this);
    }

    void CheckYank()
    {
        if (Time.time - m_LastYank < yankCooldown) return;
        var toAnchor = (Anchor - hand.position).normalized;
        // Pulling the hand back = moving away from the anchor.
        var pullSpeed = Vector3.Dot(m_HandVelocity, -toAnchor);
        if (pullSpeed < yankSpeed) return;

        m_LastYank = Time.time;
        var bodyToAnchor = (Anchor - motor.SwingPoint).normalized;
        motor.Fling(bodyToAnchor * flingSpeed + Vector3.up * flingLift);
        RestLength = Mathf.Max(2f, RestLength * 0.55f);
        // Snap the rope tight so the yank is visible.
        for (var i = 1; i < ropePoints - 1; i++) m_Prev[i] = m_Points[i] + bodyToAnchor * 0.15f;
    }

    void Break()
    {
        if (m_State == State.Attached) motor.Detach(this);
        m_State = State.Idle;
        m_AnchorParent = null;
        if (m_Line != null) m_Line.enabled = false;
    }

    void UpdateRope()
    {
        if (m_State == State.Idle) return;

        var start = hand.position;
        Vector3 end;
        if (m_State == State.Attached) end = Anchor;
        else
        {
            var full = m_Target - start;
            end = start + full.normalized * Mathf.Min(m_Travel, full.magnitude);
        }

        // Verlet rope: gravity + inertia make it sag and wobble; segment length makes it stretchy.
        var span = Vector3.Distance(start, end);
        var ropeLength = m_State == State.Attached ? Mathf.Max(span * 0.98f, Mathf.Min(RestLength, span * 1.15f)) : span;
        var seg = ropeLength / (ropePoints - 1);
        var dt = Time.deltaTime;
        for (var i = 1; i < ropePoints - 1; i++)
        {
            var p = m_Points[i];
            var vel = (p - m_Prev[i]) * 0.97f;
            m_Prev[i] = p;
            m_Points[i] = p + vel + Vector3.down * (9.81f * dt * dt);
        }
        m_Points[0] = start;
        m_Points[ropePoints - 1] = end;
        for (var iter = 0; iter < 12; iter++)
        {
            for (var i = 0; i < ropePoints - 1; i++)
            {
                var a = m_Points[i];
                var b = m_Points[i + 1];
                var d = b - a;
                var len = d.magnitude;
                if (len < 1e-5f) continue;
                // 0.5 stiffness per pass: stretchy instead of a rigid bar.
                var corr = d * ((len - seg) / len) * 0.5f * 0.5f;
                if (i != 0) m_Points[i] += corr;
                if (i + 1 != ropePoints - 1) m_Points[i + 1] -= corr;
            }
            m_Points[0] = start;
            m_Points[ropePoints - 1] = end;
        }

        if (m_State != State.Attached)
        {
            // Web still flying: keep it a clean straight shot.
            for (var i = 0; i < ropePoints; i++) m_Points[i] = m_Prev[i] = Vector3.Lerp(start, end, i / (ropePoints - 1f));
        }

        m_Line.positionCount = ropePoints;
        m_Line.SetPositions(m_Points);
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

/// <summary>
/// Moves the player with real momentum while webs are attached (or while flying after letting go).
/// Each attached web pulls like a stretchy rubber band toward its anchor.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class WebSwingMotor : MonoBehaviour
{
    [Tooltip("Player head camera, used to find the body's swing point")]
    public Transform head;

    [Tooltip("XRI gravity, switched off while this motor is in control")]
    public GravityProvider gravityProvider;

    public float gravity = 12f;

    [Tooltip("How strongly a stretched web pulls back (higher = less stretchy)")]
    public float webStiffness = 28f;

    [Tooltip("Stops the web from bouncing forever")]
    public float webDamping = 2.5f;

    [Tooltip("Air resistance while swinging / flying")]
    public float airDrag = 0.08f;

    [Tooltip("Fastest the player can go, in m/s")]
    public float maxSpeed = 45f;

    public Vector3 Velocity => m_Velocity;
    public bool InControl => m_InControl;

    /// <summary>The point on the body the webs pull on (chest height).</summary>
    public Vector3 SwingPoint => head.position - transform.up * 0.35f;

    readonly List<WebShooter> m_Webs = new List<WebShooter>();
    CharacterController m_Controller;
    Vector3 m_Velocity;
    Vector3 m_LastPosition;
    bool m_InControl;

    void Awake()
    {
        m_Controller = GetComponent<CharacterController>();
        m_LastPosition = transform.position;
    }

    public void Attach(WebShooter web)
    {
        if (!m_Webs.Contains(web)) m_Webs.Add(web);
        TakeControl();
    }

    public void Detach(WebShooter web) => m_Webs.Remove(web);

    /// <summary>Adds an instant push (used by the fast-pull fling).</summary>
    public void Fling(Vector3 velocityChange)
    {
        TakeControl();
        // Cancel velocity that points away from the fling so it always feels snappy.
        var dir = velocityChange.normalized;
        var against = Vector3.Dot(m_Velocity, dir);
        if (against < 0f) m_Velocity -= dir * against;
        m_Velocity += velocityChange;
        m_Grounded = false;
    }

    bool m_Grounded;

    void TakeControl()
    {
        if (m_InControl) return;
        m_InControl = true;
        // Carry over whatever speed the player already had (walking, falling).
        m_Velocity = (transform.position - m_LastPosition) / Mathf.Max(Time.deltaTime, 0.0001f);
        if (gravityProvider != null) gravityProvider.enabled = false;
    }

    void ReleaseControl()
    {
        m_InControl = false;
        m_Velocity = Vector3.zero;
        if (gravityProvider != null) gravityProvider.enabled = true;
    }

    void Update()
    {
        var dt = Time.deltaTime;
        if (!m_InControl)
        {
            m_LastPosition = transform.position;
            return;
        }

        m_Velocity += Vector3.down * gravity * dt;

        var body = SwingPoint;
        foreach (var web in m_Webs)
        {
            var toAnchor = web.Anchor - body;
            var dist = toAnchor.magnitude;
            if (dist < 0.01f || dist <= web.RestLength) continue; // slack web: no pull

            var dir = toAnchor / dist;
            var stretch = dist - web.RestLength;
            var outward = -Vector3.Dot(m_Velocity, dir); // speed moving away from the anchor
            var pull = webStiffness * stretch + (outward > 0f ? webDamping * outward : 0f);
            m_Velocity += dir * pull * dt;
        }

        m_Velocity *= 1f - airDrag * dt;
        if (m_Velocity.magnitude > maxSpeed) m_Velocity = m_Velocity.normalized * maxSpeed;

        var flags = m_Controller.Move(m_Velocity * dt);
        m_Grounded = (flags & CollisionFlags.Below) != 0;
        if (m_Grounded && m_Velocity.y < 0f) m_Velocity.y = 0f;
        if ((flags & CollisionFlags.Above) != 0 && m_Velocity.y > 0f) m_Velocity.y = 0f;
        if ((flags & CollisionFlags.Sides) != 0) m_Velocity *= 0.6f;

        // Landed with no webs: skid to a stop, then hand control back to normal walking.
        if (m_Grounded && m_Webs.Count == 0)
        {
            m_Velocity *= Mathf.Exp(-8f * dt);
            if (m_Velocity.magnitude < 0.5f) ReleaseControl();
        }

        m_LastPosition = transform.position;
    }
}

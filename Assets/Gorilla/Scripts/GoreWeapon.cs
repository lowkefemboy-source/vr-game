using UnityEngine;

/// <summary>
/// A fire axe: swing the blade into a gorilla's neck or shoulder to chop that part clean off.
/// Only the monster can chop; blunt hits and weak swings bruise and bleed.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class GoreWeapon : MonoBehaviour
{
    public Transform blade;
    public float chopSpeed = 2.4f;
    public float bladeReach = 0.14f;
    [System.NonSerialized] public HandGrabber wielder;

    Rigidbody m_Body;
    float m_Next;

    void Awake() => m_Body = GetComponent<Rigidbody>();

    void OnCollisionEnter(Collision c)
    {
        if (!wielder || Time.time < m_Next || c.contactCount == 0) return;
        Vector3 v = m_Body.linearVelocity;
        float speed = Mathf.Max(v.magnitude, c.relativeVelocity.magnitude);
        if (speed < 1.2f) return;
        var cp = c.GetContact(0);
        var net = c.collider.GetComponent<NetBodyPart>();
        if (net)                                                        // another player
        {
            m_Next = Time.time + 0.2f;
            bool sharp = blade && Vector3.Distance(cp.point, blade.position) < bladeReach && speed >= chopSpeed * wielder.Scale;
            wielder.Buzz(0.3f + 0.7f * Mathf.Clamp01(speed / 6f));
            if (wielder.IsMonster) net.Chop(wielder, cp.point, m_Body.linearVelocity, sharp, speed);
            return;
        }
        var part = c.rigidbody ? c.rigidbody.GetComponent<GorePart>() : null;
        var npc = part ? part.npc : c.collider.GetComponentInParent<GorillaNPC>();
        if (!npc) return;
        m_Next = Time.time + 0.2f;
        Vector3 dir = v.sqrMagnitude > 0.01f ? v.normalized : -c.relativeVelocity.normalized;
        bool edge = blade && Vector3.Distance(cp.point, blade.position) < bladeReach;
        wielder.Buzz(0.3f + 0.7f * Mathf.Clamp01(speed / 6f));
        if (!wielder.IsMonster)
        {
            npc.PlayAt(GoreSound.Thud, cp.point, 0.4f, 1.3f);
            return;
        }
        if (part && part.Attached && edge && speed >= chopSpeed * wielder.Scale) npc.Chop(part, cp.point, v);
        else if (part) part.Damage(speed * (edge ? 12f : 7f), cp.point, dir);
        else npc.HitEffect(cp.point, dir, speed * 6f);
    }
}

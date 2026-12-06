using UnityEngine;

/// <summary>
/// One vertebra of a torn-out spine. Held by the monster and swung, a fast lash that hits another player
/// tears their head off; hitting the gore gorilla splatters it.
/// </summary>
public class SpineWhip : MonoBehaviour
{
    public Rigidbody[] links;
    public GorillaNPC npc;
    public float killSpeed = 4.5f;

    static float s_Next;
    Rigidbody m_Body;

    void Awake() => m_Body = GetComponent<Rigidbody>();

    void OnCollisionEnter(Collision c)
    {
        if (Time.time < s_Next || c.contactCount == 0) return;
        float speed = Mathf.Max(c.relativeVelocity.magnitude, m_Body ? m_Body.linearVelocity.magnitude : 0f);
        if (speed < killSpeed) return;
        var wielder = Wielder();
        if (!wielder) return;
        Vector3 p = c.GetContact(0).point;
        Vector3 dir = m_Body && m_Body.linearVelocity.sqrMagnitude > 0.01f ? m_Body.linearVelocity.normalized : -c.relativeVelocity.normalized;
        var net = c.collider.GetComponent<NetBodyPart>();
        if (net && net.owner)
        {
            s_Next = Time.time + 0.4f;
            if (npc) npc.PlayAt(GoreSound.Crack, p, 1f, 1.4f);
            if (wielder.IsMonster) net.owner.RequestRip(1, wielder, false);   // the lash takes their head off
            wielder.Buzz(1f);
            return;
        }
        var hitNpc = c.collider.GetComponentInParent<GorillaNPC>();
        if (hitNpc)
        {
            s_Next = Time.time + 0.25f;
            hitNpc.HitEffect(p, dir, speed * 9f);
            wielder.Buzz(0.7f);
        }
    }

    // Whoever is holding any part of this spine (on this machine).
    HandGrabber Wielder()
    {
        var role = PlayerRole.Local;
        if (!role || links == null) return null;
        foreach (var g in role.GetComponentsInChildren<HandGrabber>())
            foreach (var l in links)
                if (l && g.IsHolding(l.gameObject)) return g;
        return null;
    }
}

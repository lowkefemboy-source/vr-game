using UnityEngine;

/// <summary>
/// Ripped-off parts and meat chunks: a wet thud (or slap) when they hit the floor or a wall,
/// and a blood splat where they land.
/// </summary>
public class GoreImpact : MonoBehaviour
{
    public GorillaNPC npc;
    public GoreSound sound = GoreSound.Thud;
    public float volume = 1f;
    [Tooltip("Slowest hit (m/s) that makes a sound.")]
    public float minSpeed = 1.2f;
    [Tooltip("Size of the blood splat it leaves (0 = none).")]
    public float splatScale = 1f;

    float m_Next;

    public GoreImpact Setup(GorillaNPC owner, GoreSound kind, float vol, float speed, float splat)
    {
        npc = owner;
        sound = kind;
        volume = vol;
        minSpeed = speed;
        splatScale = splat;
        return this;
    }

    void OnCollisionEnter(Collision c)
    {
        if (!npc || Time.time < m_Next || c.contactCount == 0 || ((1 << c.gameObject.layer) & npc.bloodHitLayers) == 0) return;
        float speed = c.relativeVelocity.magnitude;
        if (speed < minSpeed) return;
        m_Next = Time.time + 0.18f;
        var contact = c.GetContact(0);
        float k = Mathf.Clamp01((speed - minSpeed) / 4f);
        npc.PlayAt(sound, contact.point, volume * (0.35f + 0.65f * k));
        if (splatScale > 0f) npc.Splat(contact.point, contact.normal, splatScale * (0.6f + 0.6f * k), false);
    }
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A killed player's body going limp. The avatar stops following the player, and its hips, chest and arms become
/// physics bodies joined at the waist, shoulders and elbows, so the body drops and sprawls on whatever is under it
/// (torn-off parts stay gone). Everything is put back exactly as it was when the player comes back to life.
/// Works on every avatar (gorilla or any monster): they all share the same bones.
/// </summary>
public class Ragdoll : MonoBehaviour
{
    ApeAvatar m_Avatar;
    readonly List<Component> m_Made = new List<Component>();
    readonly List<(Transform t, Vector3 p, Quaternion r, Vector3 s)> m_Rest = new List<(Transform, Vector3, Quaternion, Vector3)>();

    /// <summary>Make this avatar's body go limp. push = starting velocity (metres per second); ignore = colliders it
    /// must not bump into (the player's own hit boxes).</summary>
    public static Ragdoll Begin(ApeAvatar avatar, Vector3 push, Transform ignore = null)
    {
        if (!avatar || !avatar.model) return null;
        var r = avatar.gameObject.AddComponent<Ragdoll>();
        r.m_Avatar = avatar;
        r.Go(push, ignore);
        return r;
    }

    void Go(Vector3 push, Transform ignore)
    {
        Transform root = m_Avatar.model;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            m_Rest.Add((t, t.localPosition, t.localRotation, t.localScale));
        m_Avatar.enabled = false;                                        // stop posing it: physics has it now
        var bones = new Dictionary<string, Transform>();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (!bones.ContainsKey(t.name)) bones[t.name] = t;
        Transform B(string n) => bones.TryGetValue(n, out var t) ? t : null;
        Transform hips = B("hips"), chest = B("chest"), neck = B("neck");
        if (!hips || !chest) return;
        float s = Mathf.Max(root.lossyScale.x, 0.01f);
        foreach (var side in new[] { "L", "R" })                         // undo the reach stretch on arms still there
            foreach (var n in new[] { "upper_arm.", "forearm.", "hand." })
            {
                var t = B(n + side);
                if (t && t.localScale.x > 0.01f) t.localScale = Vector3.one;       // bones are unscaled in the model
            }

        var hipsBody = Body(hips, hips.position, chest.position, 0.17f * s, 10f);
        var chestBody = Body(chest, chest.position, neck ? neck.position : chest.position + (chest.position - hips.position) * 0.6f, 0.16f * s, 8f);
        Joint(chestBody, hipsBody, 18f, 22f, 15f);
        foreach (var side in new[] { "L", "R" })
        {
            Transform up = B("upper_arm." + side), lo = B("forearm." + side), hand = B("hand." + side);
            if (!up || !lo || up.lossyScale.x < 0.05f * s) continue;   // that arm was torn off
            var upBody = Body(up, up.position, lo.position, 0.075f * s, 3f);
            Joint(upBody, chestBody, 70f, 60f, 50f);
            if (!hand) continue;
            Vector3 tip = hand.position + (hand.position - lo.position).normalized * 0.12f * s;
            var loBody = Body(lo, lo.position, tip, 0.065f * s, 2.2f);
            var j = Joint(loBody, upBody, 10f, 10f, 0f);
            j.lowTwistLimit = new SoftJointLimit { limit = -110f };
            j.highTwistLimit = new SoftJointLimit { limit = 5f };
        }
        var mine = new List<Collider>();
        foreach (var c in m_Made) if (c is Collider col) mine.Add(col);
        if (ignore)
            foreach (var other in ignore.GetComponentsInChildren<Collider>(true))
                if (!mine.Contains(other))
                    foreach (var c in mine) Physics.IgnoreCollision(c, other, true);
        foreach (var c in m_Made)
            if (c is Rigidbody rb)
            {
                rb.linearVelocity = push;
                rb.angularVelocity = Random.insideUnitSphere * 2.5f;
            }
    }

    Rigidbody Body(Transform bone, Vector3 from, Vector3 to, float radius, float mass)
    {
        var rb = bone.gameObject.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearDamping = 0.15f;
        rb.angularDamping = 0.6f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        m_Made.Add(rb);
        var cap = bone.gameObject.AddComponent<CapsuleCollider>();
        Vector3 a = bone.InverseTransformPoint(from), b = bone.InverseTransformPoint(to);
        Vector3 d = b - a;
        int axis = Mathf.Abs(d.x) >= Mathf.Abs(d.y) && Mathf.Abs(d.x) >= Mathf.Abs(d.z) ? 0 : Mathf.Abs(d.y) >= Mathf.Abs(d.z) ? 1 : 2;
        float scale = Mathf.Max(bone.lossyScale.x, 1e-4f);
        cap.direction = axis;
        cap.center = (a + b) * 0.5f;
        cap.radius = radius / scale;
        cap.height = d.magnitude + cap.radius * 2f;
        m_Made.Add(cap);
        return rb;
    }

    CharacterJoint Joint(Rigidbody body, Rigidbody parent, float swing1, float swing2, float twist)
    {
        var j = body.gameObject.AddComponent<CharacterJoint>();
        j.connectedBody = parent;
        j.swing1Limit = new SoftJointLimit { limit = swing1 };
        j.swing2Limit = new SoftJointLimit { limit = swing2 };
        j.lowTwistLimit = new SoftJointLimit { limit = -twist };
        j.highTwistLimit = new SoftJointLimit { limit = twist };
        j.enableProjection = true;
        m_Made.Insert(0, j);                                             // joints go first when it's undone
        return j;
    }

    /// <summary>Back to life: physics off, every bone exactly where it was, the avatar follows the player again.</summary>
    public void Stop()
    {
        foreach (var c in m_Made) if (c && c is Joint) DestroyImmediate(c);
        foreach (var c in m_Made) if (c && c is Collider) DestroyImmediate(c);
        foreach (var c in m_Made) if (c) DestroyImmediate(c);
        m_Made.Clear();
        foreach (var (t, p, r, s) in m_Rest)
            if (t) t.SetLocalPositionAndRotation(p, r);
        foreach (var (t, p, r, s) in m_Rest)
            if (t) t.localScale = s;
        if (m_Avatar) m_Avatar.enabled = true;
        if (Application.isPlaying) Destroy(this);
        else DestroyImmediate(this);
    }
}

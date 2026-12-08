using UnityEngine;

/// <summary>
/// A rigid weapon part carried by one bone (a chainsaw on the stump, a claw on a fingertip). It copies the bone's
/// position and turn after the avatar posed it, but not the bone's stretch, so the weapon never gets squashed when
/// the arm stretches to reach. When the bone is shrunk away (arm torn off, head hidden) the part hides too.
/// </summary>
[DefaultExecutionOrder(120)]
public class BoneFollow : MonoBehaviour
{
    public Transform bone;
    public Transform root;
    public Vector3 offsetPos;
    public Quaternion offsetRot = Quaternion.identity;
    public Vector3 restScale = Vector3.one;

    /// <summary>Remember where the part sits on the bone right now (call at the model's rest pose).</summary>
    public void Bind(Transform bone, Transform root)
    {
        this.bone = bone;
        this.root = root;
        float s = Mathf.Max(root.lossyScale.x, 1e-6f);
        Quaternion inv = Quaternion.Inverse(bone.rotation);
        offsetPos = inv * (transform.position - bone.position) / s;
        offsetRot = inv * transform.rotation;
        restScale = transform.localScale;
    }

    void LateUpdate()
    {
        if (!bone) return;
        float s = root ? root.lossyScale.x : 1f;
        bool gone = bone.lossyScale.x < s * 0.05f;
        transform.SetPositionAndRotation(bone.position + bone.rotation * (offsetPos * s), bone.rotation * offsetRot);
        transform.localScale = gone ? restScale * 0.001f : restScale;
    }
}

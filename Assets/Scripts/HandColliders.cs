using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Gives a rigged hand solid colliders (palm + every finger bone) so it can push physics objects.
/// While the hand's interactor holds something, the hand stops colliding with that object.
/// </summary>
public class HandColliders : MonoBehaviour
{
    [Tooltip("Interactor on the same controller; held objects are ignored while grabbed")]
    public XRBaseInteractor interactor;

    [Tooltip("Radius of each finger bone capsule, in meters")]
    public float fingerRadius = 0.009f;

    readonly List<Collider> m_Colliders = new List<Collider>();

    void Awake()
    {
        var body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        // No interpolation: the hand is moved by its controller's transform, and an
        // interpolated body would keep overwriting that with its own stale pose.
        body.interpolation = RigidbodyInterpolation.None;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        foreach (var bone in GetComponentsInChildren<Transform>())
        {
            if (bone.name.EndsWith("Palm"))
            {
                var palm = bone.gameObject.AddComponent<BoxCollider>();
                palm.size = new Vector3(0.08f, 0.025f, 0.09f);
                palm.center = new Vector3(0f, -0.005f, -0.005f);
                m_Colliders.Add(palm);
            }
            else if (IsFingerBone(bone) && bone.childCount > 0)
            {
                var next = bone.GetChild(0).localPosition;
                var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                capsule.direction = 2; // along local Z, the bone's length axis
                capsule.radius = fingerRadius;
                capsule.height = next.magnitude + fingerRadius * 2f;
                capsule.center = next * 0.5f;
                m_Colliders.Add(capsule);
            }
        }
    }

    static bool IsFingerBone(Transform bone)
    {
        var n = bone.name;
        return n.EndsWith("Proximal") || n.EndsWith("Intermediate") || n.EndsWith("Distal");
    }

    void OnEnable()
    {
        if (interactor == null) return;
        interactor.selectEntered.AddListener(OnGrab);
        interactor.selectExited.AddListener(OnRelease);
    }

    void OnDisable()
    {
        if (interactor == null) return;
        interactor.selectEntered.RemoveListener(OnGrab);
        interactor.selectExited.RemoveListener(OnRelease);
    }

    void OnGrab(SelectEnterEventArgs args) => SetIgnore(args.interactableObject.colliders, true);

    void OnRelease(SelectExitEventArgs args) => SetIgnore(args.interactableObject.colliders, false);

    void SetIgnore(List<Collider> others, bool ignore)
    {
        foreach (var mine in m_Colliders)
            foreach (var other in others)
                if (other != null)
                    Physics.IgnoreCollision(mine, other, ignore);
    }
}

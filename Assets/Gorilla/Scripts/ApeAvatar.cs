using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Poses the gorilla model from the VR rig: the body follows the headset, the head turns with it,
/// the arms reach the hands with two-bone IK, and the buttons curl the fingers:
/// trigger = pointer finger, A/B (X/Y) = thumb, grip = the big grip finger.
/// Bones are found by name (head, upper_arm.L, forearm.L, hand.L, index_01.L ...).
/// </summary>
[DefaultExecutionOrder(100)]
public class ApeAvatar : MonoBehaviour
{
    [Header("Rig")]
    public Transform model;
    public Transform head;
    public Transform leftHand;
    public Transform rightHand;

    [Header("Look")]
    [Tooltip("Hide the head for the local player so the camera doesn't see the inside of it.")]
    public bool hideHeadForLocalPlayer = true;
    [Tooltip("Where the model's eyes sit relative to the camera (x right, y up, z forward).")]
    public Vector3 eyeOffset = new Vector3(0f, -0.02f, -0.06f);
    [Tooltip("How quickly the body turns to face where you look.")]
    public float bodyTurnSpeed = 6f;
    [Tooltip("Distance from the wrist to the middle of the palm, in metres.")]
    public float palmOffset = 0.10f;
    [Tooltip("Arms may stretch up to this much so the hands always reach the controllers.")]
    [Range(1f, 2.5f)] public float maxArmStretch = 2.0f;

    [Header("Fingers")]
    public bool readControllerButtons = true;
    /// <summary>Another player's finger curls (thumb, pointer, grip), used when not reading controllers.</summary>
    [System.NonSerialized] public Vector3 remoteLeftFingers, remoteRightFingers;
    /// <summary>Ripped-off parts to hide: 1 head, 2 left arm, 4 right arm.</summary>
    [System.NonSerialized] public int hiddenParts;
    float m_RestScale = 1f;
    Vector3 m_HeadScale = Vector3.one;
    [Tooltip("Finger bend at full grip, in degrees.")]
    public float fingerCurl = 70f;
    [Range(0f, 1f)] public float relaxedCurl = 0.12f;

    class Finger
    {
        public Transform bone;
        public Quaternion rest;
        public Vector3 axis;
        public float weight;
        public int input;   // 0 thumb (A/B), 1 pointer (trigger), 2 grip finger (grip)
    }

    class Arm
    {
        public XRNode node;
        public float side;
        public Transform upper, lower, hand, index2, index3;
        public Vector3 upperScale, lowerScale, handScale;
        public Quaternion upperOffset, lowerOffset;
        public int upperAxis, lowerAxis;
        public float len1, len2;
        public Quaternion handFromBasis;
        public readonly List<Finger> fingers = new List<Finger>();
        public readonly float[] curl = new float[3];
        public HandGrabber grabber;
        public bool grabberChecked;
        public float holdBlend;
        public Vector3 holdPos;
    }

    Transform m_Head;
    Quaternion m_HeadRel, m_ModelAlign, m_BodyYaw = Quaternion.identity;
    Vector3 m_EyeLocal;
    Arm m_Left, m_Right;
    bool m_Ready;

    static readonly string[] Digits = { "thumb", "index", "middle" };
    static readonly float[] ThumbWeights = { 0.5f, 0.8f, 0.8f };
    static readonly float[] FingerWeights = { 0.9f, 1.15f, 0.8f };

    void Awake()
    {
        if (!model) return;
        m_Head = Find("head");
        var eyeL = Find("eye.L");
        var eyeR = Find("eye.R");
        if (!m_Head || !eyeL || !eyeR)
        {
            Debug.LogWarning("ApeAvatar: could not find head/eye bones on " + model.name);
            return;
        }

        // Rest-pose measurements (the model is still in its bind pose here).
        Vector3 eyeMid = (eyeL.position + eyeR.position) * 0.5f;
        Vector3 forward = Vector3.ProjectOnPlane(eyeMid - m_Head.position, Vector3.up).normalized;
        Quaternion restFrame = Quaternion.LookRotation(forward, Vector3.up);
        m_HeadRel = Quaternion.Inverse(restFrame) * m_Head.rotation;
        m_ModelAlign = Quaternion.Inverse(restFrame) * model.rotation;
        m_EyeLocal = model.InverseTransformPoint(eyeMid);
        m_BodyYaw = restFrame;

        m_RestScale = Mathf.Max(model.lossyScale.x, 1e-5f);
        m_HeadScale = m_Head.localScale;
        m_Left = BuildArm("L", XRNode.LeftHand, -1f);
        m_Right = BuildArm("R", XRNode.RightHand, 1f);
        if (hideHeadForLocalPlayer) m_Head.localScale = Vector3.one * 0.001f;
        m_Ready = m_Left != null && m_Right != null;
    }

    Arm BuildArm(string s, XRNode node, float side)
    {
        var arm = new Arm
        {
            node = node,
            side = side,
            upper = Find("upper_arm." + s),
            lower = Find("forearm." + s),
            hand = Find("hand." + s),
            index2 = Find("index_02." + s),
            index3 = Find("index_03." + s)
        };
        var mid1 = Find("middle_01." + s);
        var mid2 = Find("middle_02." + s);
        var mid3 = Find("middle_03." + s);
        if (!arm.upper || !arm.lower || !arm.hand || !mid1 || !mid2 || !mid3)
        {
            Debug.LogWarning("ApeAvatar: missing arm bones for side " + s);
            return null;
        }
        // Detach forearm and hand (skinning only needs world poses) so stretching an arm bone
        // along its length doesn't squash or thicken the bones after it.
        DetachArm(model, s);
        Vector3 S = arm.upper.position, E = arm.lower.position, W = arm.hand.position;
        arm.len1 = (E - S).magnitude;
        arm.len2 = (W - E).magnitude;
        Vector3 bend = Vector3.Cross(E - S, W - E).normalized;
        arm.upperOffset = Quaternion.Inverse(Quaternion.LookRotation(E - S, bend)) * arm.upper.rotation;
        arm.lowerOffset = Quaternion.Inverse(Quaternion.LookRotation(W - E, bend)) * arm.lower.rotation;
        arm.upperAxis = LongestAxis(arm.upper.InverseTransformDirection(E - S));
        arm.lowerAxis = LongestAxis(arm.lower.InverseTransformDirection(W - E));
        arm.upperScale = arm.upper.localScale;
        arm.lowerScale = arm.lower.localScale;
        arm.handScale = arm.hand.localScale;

        // Hand basis at rest: fingers forward, back of the hand "up".
        Vector3 fingerDir = (mid1.position - arm.hand.position).normalized;
        Vector3 palm = PalmDirection(mid1, mid2, mid3);
        Vector3 back = -Vector3.ProjectOnPlane(palm, fingerDir).normalized;
        arm.handFromBasis = Quaternion.Inverse(Quaternion.LookRotation(fingerDir, back)) * arm.hand.rotation;

        foreach (var digit in Digits)
        {
            var b1 = Find(digit + "_01." + s);
            var b2 = Find(digit + "_02." + s);
            var b3 = Find(digit + "_03." + s);
            if (!b1 || !b2 || !b3) continue;
            Vector3 palmDir = PalmDirection(b1, b2, b3);
            var bones = new[] { b1, b2, b3 };
            for (int k = 0; k < 3; k++)
            {
                Vector3 segment = k < 2 ? bones[k + 1].position - bones[k].position
                                        : bones[k].position - bones[k - 1].position;
                Vector3 axisWorld = Vector3.Cross(segment.normalized, palmDir).normalized;
                arm.fingers.Add(new Finger
                {
                    bone = bones[k],
                    rest = bones[k].localRotation,
                    axis = Quaternion.Inverse(bones[k].rotation) * axisWorld,
                    weight = digit == "thumb" ? ThumbWeights[k] : FingerWeights[k],
                    input = digit == "thumb" ? 0 : digit == "index" ? 1 : 2
                });
            }
        }
        return arm;
    }

    // Fingers are modelled slightly curled, so the 3rd joint sits toward the palm.
    static Vector3 PalmDirection(Transform j1, Transform j2, Transform j3)
    {
        Vector3 seg = (j2.position - j1.position).normalized;
        return Vector3.ProjectOnPlane(j3.position - j1.position, seg).normalized;
    }

    void LateUpdate()
    {
        if (!m_Ready || !head) return;

        // Body yaw follows where you look.
        Vector3 look = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (look.sqrMagnitude > 1e-4f)
        {
            Quaternion target = Quaternion.LookRotation(look.normalized, Vector3.up);
            m_BodyYaw = Quaternion.Slerp(m_BodyYaw, target, 1f - Mathf.Exp(-bodyTurnSpeed * Time.deltaTime));
        }

        // Hang the model so its eyes sit at the camera.
        model.rotation = m_BodyYaw * m_ModelAlign;
        Vector3 eyeTarget = head.position + m_BodyYaw * eyeOffset;
        model.position += eyeTarget - model.TransformPoint(m_EyeLocal);

        m_Head.rotation = head.rotation * m_HeadRel;
        m_Head.localScale = hideHeadForLocalPlayer || (hiddenParts & 1) != 0 ? Vector3.one * 0.001f : m_HeadScale;

        PoseArm(m_Left, leftHand);
        PoseArm(m_Right, rightHand);
        if ((hiddenParts & 2) != 0) Shrink(m_Left);
        if ((hiddenParts & 4) != 0) Shrink(m_Right);
    }

    /// <summary>Tip of the pointer finger and how curled it is (0 straight .. 1 curled). False if that arm is gone.</summary>
    public bool TryGetIndexTip(bool left, out Vector3 tip, out float curl)
    {
        var a = left ? m_Left : m_Right;
        tip = default;
        curl = 1f;
        if (!m_Ready || a == null || !a.index2 || !a.index3) return false;
        tip = a.index3.position + (a.index3.position - a.index2.position) * 0.9f;
        curl = a.curl[1];
        return (hiddenParts & (left ? 2 : 4)) == 0;
    }

    /// <summary>Curl of thumb, pointer and grip finger (0..1) on one hand, as shown right now.</summary>
    public Vector3 Fingers(bool left)
    {
        var a = left ? m_Left : m_Right;
        return a == null ? Vector3.zero : new Vector3(a.curl[0], a.curl[1], a.curl[2]);
    }

    /// <summary>A bone of this body: 0 head, 1/3 left/right elbow, 2/4 left/right wrist, 5/6 left/right shoulder.</summary>
    public Transform Bone(int i)
    {
        if (!m_Ready) return null;
        switch (i)
        {
            case 0: return m_Head;
            case 1: return m_Left.lower;
            case 2: return m_Left.hand;
            case 3: return m_Right.lower;
            case 4: return m_Right.hand;
            case 5: return m_Left.upper;
            default: return m_Right.upper;
        }
    }

    static void Shrink(Arm arm)          // ripped off: the arm is gone
    {
        arm.upper.localScale = arm.lower.localScale = arm.hand.localScale = Vector3.one * 0.001f;
    }

    void PoseArm(Arm arm, Transform target)
    {
        if (!target) return;
        Quaternion controller = target.rotation;
        Vector3 fingers = controller * Vector3.forward;
        Vector3 back = controller * (arm.side < 0f ? Vector3.left : Vector3.right);
        Quaternion handRotation = Quaternion.LookRotation(fingers, back) * arm.handFromBasis;

        // Holding something that won't come off yet: the hand stays clamped on it while you pull.
        if (!arm.grabberChecked)
        {
            arm.grabber = target.GetComponent<HandGrabber>();
            arm.grabberChecked = true;
        }
        Vector3 held = default;
        bool holding = arm.grabber && arm.grabber.TryGetHeldHandPosition(out held);
        if (holding) arm.holdPos = held;
        arm.holdBlend = Mathf.MoveTowards(arm.holdBlend, holding ? 1f : 0f, Time.deltaTime * (holding ? 30f : 8f));
        Vector3 handPos = Vector3.Lerp(target.position, arm.holdPos, arm.holdBlend);

        // Two-bone IK that stretches the arm (length only) when the hand is far away.
        // Bone lengths were measured at the size the model had then; the monster is scaled up since.
        float grow = model.lossyScale.x / m_RestScale;
        float len1 = arm.len1 * grow, len2 = arm.len2 * grow;
        Vector3 S = arm.upper.position;
        Vector3 W = handPos - fingers * palmOffset * model.lossyScale.x;
        Vector3 toW = W - S;
        float d = toW.magnitude;
        float k = Mathf.Clamp(d / Mathf.Max((len1 + len2) * 0.98f, 1e-4f), 1f, maxArmStretch);
        float l1 = len1 * k, l2 = len2 * k;
        float reach = Mathf.Clamp(d, 1e-4f, (l1 + l2) * 0.999f);
        Vector3 dir = d > 1e-5f ? toW / d : m_BodyYaw * Vector3.down;
        Vector3 hint = arm.upper.position + m_BodyYaw * new Vector3(arm.side * 0.35f, -0.35f, -0.25f) * grow;
        Vector3 toHint = Vector3.ProjectOnPlane(hint - S, dir);
        if (toHint.sqrMagnitude < 1e-6f) toHint = Vector3.ProjectOnPlane(m_BodyYaw * Vector3.back, dir);
        toHint.Normalize();
        float a = (l1 * l1 - l2 * l2 + reach * reach) / (2f * reach);
        float h = Mathf.Sqrt(Mathf.Max(l1 * l1 - a * a, 0f));
        Vector3 E = S + dir * a + toHint * h;
        Vector3 wrist = S + dir * reach;
        Vector3 bend = Vector3.Cross(E - S, wrist - E);
        if (bend.sqrMagnitude < 1e-8f) bend = Vector3.Cross(dir, toHint);
        bend.Normalize();

        arm.upper.rotation = Quaternion.LookRotation(E - S, bend) * arm.upperOffset;
        arm.upper.localScale = Stretch(arm.upperScale, arm.upperAxis, k);
        arm.lower.position = E;
        arm.lower.rotation = Quaternion.LookRotation(wrist - E, bend) * arm.lowerOffset;
        arm.lower.localScale = Stretch(arm.lowerScale, arm.lowerAxis, k);
        arm.hand.position = wrist;
        arm.hand.rotation = handRotation;
        arm.hand.localScale = arm.handScale;

        float thumb = 0f, trigger = 0f, grip = 0f;
        if (readControllerButtons)
        {
            var device = InputDevices.GetDeviceAtXRNode(arm.node);
            if (device.isValid)
            {
                device.TryGetFeatureValue(CommonUsages.trigger, out trigger);
                device.TryGetFeatureValue(CommonUsages.grip, out grip);
                // Thumb goes down when pressing or resting on A/B (X/Y on the left hand).
                if ((device.TryGetFeatureValue(CommonUsages.primaryButton, out bool aDown) && aDown) ||
                    (device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool bDown) && bDown) ||
                    (device.TryGetFeatureValue(CommonUsages.primaryTouch, out bool aTouch) && aTouch) ||
                    (device.TryGetFeatureValue(CommonUsages.secondaryTouch, out bool bTouch) && bTouch))
                    thumb = 1f;
            }
        }
        else
        {
            Vector3 net = arm.side < 0f ? remoteLeftFingers : remoteRightFingers;   // another player's hand
            thumb = net.x;
            trigger = net.y;
            grip = net.z;
        }
        float[] wanted = { thumb, trigger, grip };
        for (int i = 0; i < 3; i++)
            arm.curl[i] = Mathf.MoveTowards(arm.curl[i], Mathf.Max(wanted[i], relaxedCurl), Time.deltaTime * 10f);
        foreach (var f in arm.fingers)
            f.bone.localRotation = f.rest * Quaternion.AngleAxis(fingerCurl * f.weight * arm.curl[f.input], f.axis);
    }

    /// <summary>Moves forearm.X and hand.X under the model root, keeping their world pose.</summary>
    public static void DetachArm(Transform root, string side)
    {
        foreach (var bone in new[] { "forearm." + side, "hand." + side })
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != bone) continue;
                if (t.parent != root) t.SetParent(root, true);
                break;
            }
        }
    }

    static int LongestAxis(Vector3 v)
    {
        v = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        return v.x >= v.y && v.x >= v.z ? 0 : (v.y >= v.z ? 1 : 2);
    }

    static Vector3 Stretch(Vector3 baseScale, int axis, float k)
    {
        baseScale[axis] *= k;
        return baseScale;
    }

    Transform Find(string boneName)
    {
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
            if (t.name == boneName) return t;
        return null;
    }
}

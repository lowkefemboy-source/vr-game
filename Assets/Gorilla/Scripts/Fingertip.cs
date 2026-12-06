using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// The tip of your pointer finger: presses keys on the computer. It sits on the end of the visible index
/// finger and only presses while that finger is straight (trigger not squeezed), like pointing at a button.
/// </summary>
[DefaultExecutionOrder(200)]   // after ApeAvatar has posed the fingers
public class Fingertip : MonoBehaviour
{
    public XRNode node = XRNode.RightHand;
    [Tooltip("The finger counts as pointing while its curl is below this (0 straight, 1 fist).")]
    public float pointCurl = 0.45f;

    public bool Pointing { get; private set; } = true;

    Collider m_Collider;
    ApeAvatar[] m_Avatars;
    Vector3 m_Home;

    void Awake()
    {
        m_Collider = GetComponent<Collider>();
        m_Home = transform.localPosition;
    }

    void Start() => m_Avatars = transform.root.GetComponents<ApeAvatar>();

    void LateUpdate()
    {
        ApeAvatar avatar = null;
        if (m_Avatars != null)
            foreach (var a in m_Avatars)
                if (a && a.enabled) { avatar = a; break; }
        if (avatar && avatar.TryGetIndexTip(node == XRNode.LeftHand, out Vector3 tip, out float curl))
        {
            transform.position = tip;
            Pointing = curl < pointCurl;
        }
        else
        {
            transform.localPosition = m_Home;
            Pointing = true;
        }
        if (m_Collider && m_Collider.enabled != Pointing) m_Collider.enabled = Pointing;
    }

    public void Tap(float strength = 0.3f)
    {
        var d = InputDevices.GetDeviceAtXRNode(node);
        if (d.isValid) d.SendHapticImpulse(0u, strength, 0.04f);
    }
}

using UnityEngine;
using UnityEngine.XR;

/// <summary>Tip of the pointing finger: presses keys on the computer (small trigger sphere on each hand).</summary>
public class Fingertip : MonoBehaviour
{
    public XRNode node = XRNode.RightHand;

    public void Tap(float strength = 0.3f)
    {
        var d = InputDevices.GetDeviceAtXRNode(node);
        if (d.isValid) d.SendHapticImpulse(0u, strength, 0.04f);
    }
}

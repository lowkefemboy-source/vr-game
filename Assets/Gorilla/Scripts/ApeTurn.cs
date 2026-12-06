using UnityEngine;
using UnityEngine.XR;

/// <summary>Turn with the right thumbstick: snap (default), smooth or off, chosen on the computer and saved.</summary>
public class ApeTurn : MonoBehaviour
{
    public enum Mode { Snap, Smooth, Off }

    public Transform trackingSpace;
    public Transform head;

    public static Mode CurrentMode
    {
        get => (Mode)PlayerPrefs.GetInt("turnMode", 0);
        set { PlayerPrefs.SetInt("turnMode", (int)value); PlayerPrefs.Save(); }
    }

    /// <summary>0-9: snap angle 15-82 degrees (4 = 45) or smooth speed 40-265 degrees/s.</summary>
    public static int Speed
    {
        get => PlayerPrefs.GetInt("turnSpeed", 4);
        set { PlayerPrefs.SetInt("turnSpeed", Mathf.Clamp(value, 0, 9)); PlayerPrefs.Save(); }
    }

    ApeLocomotion m_Loco;
    bool m_Armed = true;

    void Awake() => m_Loco = GetComponent<ApeLocomotion>();

    void Update()
    {
        var mode = CurrentMode;
        if (mode == Mode.Off || !trackingSpace || !head) return;
        var device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!device.isValid || !device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick)) return;
        float angle = 0f;
        if (mode == Mode.Snap)
        {
            if (Mathf.Abs(stick.x) < 0.35f) m_Armed = true;
            else if (m_Armed && Mathf.Abs(stick.x) > 0.75f)
            {
                angle = Mathf.Sign(stick.x) * (15f + Speed * 7.5f);
                m_Armed = false;
            }
        }
        else if (Mathf.Abs(stick.x) > 0.2f)
        {
            angle = stick.x * (40f + Speed * 25f) * Time.deltaTime;
        }
        if (angle == 0f) return;
        Vector3 pivot = head.position;
        trackingSpace.RotateAround(pivot, Vector3.up, angle);
        if (m_Loco) m_Loco.TurnAround(pivot, angle);
    }
}

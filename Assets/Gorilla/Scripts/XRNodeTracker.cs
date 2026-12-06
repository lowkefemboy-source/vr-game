using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Moves this transform to a tracked XR device (headset or controller) every frame.
/// Uses Unity's built-in XR input, so it works with OpenXR without any extra setup.
/// Put it on objects under a "TrackingSpace" parent; local position = real-world position.
/// </summary>
[DefaultExecutionOrder(-100)]
public class XRNodeTracker : MonoBehaviour
{
    public XRNode node = XRNode.Head;

    [Tooltip("Ask the runtime for floor-level tracking. Turn on for the headset tracker.")]
    public bool requestFloorOrigin;

    [Tooltip("Update again right before rendering for lower latency. Good for the headset.")]
    public bool updateBeforeRender;

    public bool IsTracked { get; private set; }

    static readonly List<XRInputSubsystem> s_Subsystems = new List<XRInputSubsystem>();
    bool m_OriginSet;

    void OnEnable()
    {
        if (updateBeforeRender) Application.onBeforeRender += Apply;
    }

    void OnDisable()
    {
        Application.onBeforeRender -= Apply;
    }

    void Update()
    {
        if (requestFloorOrigin && !m_OriginSet) TrySetFloorOrigin();
        Apply();
    }

    void Apply()
    {
        var device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid)
        {
            IsTracked = false;
            return;
        }
        if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position))
            transform.localPosition = position;
        if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation))
            transform.localRotation = rotation;
        IsTracked = true;
    }

    void TrySetFloorOrigin()
    {
        SubsystemManager.GetSubsystems(s_Subsystems);
        foreach (var subsystem in s_Subsystems)
        {
            if (subsystem.running && subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor))
                m_OriginSet = true;
        }
    }
}

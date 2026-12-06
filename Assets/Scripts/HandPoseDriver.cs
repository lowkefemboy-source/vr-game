using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Curls the fingers of a rigged hand model from controller buttons.
/// Grip curls middle, ring and little fingers; trigger curls the index finger.
/// </summary>
public class HandPoseDriver : MonoBehaviour
{
    [Tooltip("Grip button value (0-1), e.g. XRI Left Interaction/Select Value")]
    public InputActionProperty gripAction;

    [Tooltip("Trigger value (0-1), e.g. XRI Left Interaction/Activate Value")]
    public InputActionProperty triggerAction;

    [Tooltip("How far each finger joint bends when fully pressed, in degrees")]
    public float fingerCurlAngle = 70f;

    [Tooltip("How far the thumb joints bend when fully pressed, in degrees")]
    public float thumbCurlAngle = 35f;

    [Tooltip("How fast fingers move toward the target pose")]
    public float smoothing = 20f;

    class Joint
    {
        public Transform bone;
        public Quaternion rest;
    }

    readonly List<Joint> m_Index = new List<Joint>();
    readonly List<Joint> m_Grip = new List<Joint>();
    readonly List<Joint> m_Thumb = new List<Joint>();

    float m_GripValue;
    float m_TriggerValue;

    void Awake()
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            var n = t.name;
            if (n.EndsWith("Tip") || n.EndsWith("Metacarpal"))
                continue;

            var joint = new Joint { bone = t, rest = t.localRotation };
            if (n.Contains("Index")) m_Index.Add(joint);
            else if (n.Contains("Middle") || n.Contains("Ring") || n.Contains("Little")) m_Grip.Add(joint);
            else if (n.Contains("Thumb")) m_Thumb.Add(joint);
        }
    }

    void OnEnable()
    {
        gripAction.action?.Enable();
        triggerAction.action?.Enable();
    }

    void Update()
    {
        var grip = gripAction.action != null ? gripAction.action.ReadValue<float>() : 0f;
        var trigger = triggerAction.action != null ? triggerAction.action.ReadValue<float>() : 0f;

        var k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
        m_GripValue = Mathf.Lerp(m_GripValue, grip, k);
        m_TriggerValue = Mathf.Lerp(m_TriggerValue, trigger, k);

        Curl(m_Grip, m_GripValue * fingerCurlAngle);
        Curl(m_Index, m_TriggerValue * fingerCurlAngle);
        Curl(m_Thumb, Mathf.Max(m_GripValue, m_TriggerValue) * thumbCurlAngle);
    }

    static void Curl(List<Joint> joints, float angle)
    {
        foreach (var j in joints)
            j.bone.localRotation = j.rest * Quaternion.Euler(angle, 0f, 0f);
    }
}

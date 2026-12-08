using UnityEngine;

/// <summary>
/// The head lamp you can buy in the mine: a warm beam from your forehead while you're in the cave. It's the one real
/// moving light in the mine (everything else is baked), so it's kept to one per player, and only on your own head.
/// </summary>
public class HeadLamp : MonoBehaviour
{
    Light m_Light;

    public static void Ensure(Transform head)
    {
        if (!head || head.GetComponentInChildren<HeadLamp>()) return;
        var go = new GameObject("Head Lamp");
        go.transform.SetParent(head, false);
        go.transform.localPosition = new Vector3(0f, 0.07f, 0.05f);
        go.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
        var lamp = go.AddComponent<HeadLamp>();
        var l = go.AddComponent<Light>();
        l.type = LightType.Spot;
        l.range = 13f;
        l.spotAngle = 62f;
        l.innerSpotAngle = 28f;
        l.intensity = 1.6f;
        l.color = new Color(1f, 0.9f, 0.75f);
        l.shadows = LightShadows.None;
        l.renderMode = LightRenderMode.ForcePixel;
        l.enabled = false;
        lamp.m_Light = l;
    }

    void Update()
    {
        bool on = CaveSave.Lamp && CaveWorld.Instance && CaveWorld.Instance.Inside;
        if (m_Light.enabled != on) m_Light.enabled = on;
    }
}

using System.Collections;
using UnityEngine;

/// <summary>
/// The way into the mine and back out: walk into the dark at the back of the rock cave in the Big Forest and the
/// world fades to black and back, and you're standing in the mine's entrance tunnel; walk toward the daylight at the
/// end of that tunnel to come back out by the rock cave. Only moves your own player.
/// </summary>
public class CavePortal : MonoBehaviour
{
    public Vector3 size = new Vector3(3f, 3f, 2f);
    public Transform destination;
    public Transform lookAt;
    public bool intoCave = true;
    public Material fadeMaterial;

    static bool s_Busy;
    static float s_Ready, s_Since;
    static int s_Trips;                  // goes up with every trip through a door
    int m_SeenTrips = -1;
    bool m_Armed;
    static GameObject s_Fade;
    static Material s_FadeMat;

    ApeLocomotion m_Loco;
    ApeTurn m_Turn;

    void Start()
    {
        m_Loco = FindAnyObjectByType<ApeLocomotion>();
        m_Turn = m_Loco ? m_Loco.GetComponent<ApeTurn>() : null;
    }

    void Update()
    {
        if (s_Busy || Time.time < s_Ready || !m_Loco || !destination) return;
        if (CaveWorld.Instance && CaveWorld.Instance.Inside != !intoCave) return;   // only the door on your side works
        Vector3 local = transform.InverseTransformPoint(m_Loco.head.position);
        if (m_SeenTrips != s_Trips)                                      // you just came through a door: this one waits
        {
            m_SeenTrips = s_Trips;
            m_Armed = false;
        }
        bool inside = Mathf.Abs(local.x) <= size.x * 0.5f && Mathf.Abs(local.y) <= size.y * 0.5f && Mathf.Abs(local.z) <= size.z * 0.5f;
        if (!inside)
        {
            // it only works once you've been well clear of it (a metre past its edges), so arriving next to the way
            // back out can never bounce you straight back
            if (Mathf.Abs(local.x) > size.x * 0.5f + 1f || Mathf.Abs(local.y) > size.y * 0.5f + 1f || Mathf.Abs(local.z) > size.z * 0.5f + 1f)
                m_Armed = true;
            return;
        }
        if (!m_Armed) return;
        // Run the fade on the mine itself: going in hides the forest (this door with it) and coming out hides the
        // mine's insides, and a hidden door would stop its own fade half way, leaving you staring at black.
        MonoBehaviour host = CaveWorld.Instance ? CaveWorld.Instance : (MonoBehaviour)this;
        host.StartCoroutine(Go());
    }

    /// <summary>Safety net, called every frame by the mine: a fade that got stuck is cleared.</summary>
    public static void Heal()
    {
        if (!s_Busy || Time.time - s_Since < 4f) return;
        s_Busy = false;
        s_Ready = Time.time + 1f;
        if (s_Fade) SetFade(s_Fade.GetComponent<Renderer>(), 0f);
    }

    IEnumerator Go()
    {
        s_Busy = true;
        s_Since = Time.time;
        var fade = Fade();
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
        {
            SetFade(fade, t);
            yield return null;
        }
        SetFade(fade, 1f);
        // keep your real-world offset from the rig: put your head over the destination, facing the way in
        Vector3 headOffset = m_Loco.head.position - m_Loco.transform.position;
        headOffset.y = 0f;
        m_Loco.Teleport(destination.position - headOffset);
        s_Trips++;
        if (lookAt && m_Turn && m_Turn.trackingSpace)
        {
            Vector3 want = lookAt.position - destination.position;
            want.y = 0f;
            Vector3 have = m_Loco.head.forward;
            have.y = 0f;
            if (want.sqrMagnitude > 1e-4f && have.sqrMagnitude > 1e-4f)
            {
                float angle = Vector3.SignedAngle(have, want, Vector3.up);
                Vector3 pivot = m_Loco.head.position;
                m_Turn.trackingSpace.RotateAround(pivot, Vector3.up, angle);
                m_Loco.TurnAround(pivot, angle);
            }
        }
        if (CaveWorld.Instance) CaveWorld.Instance.SetInside(intoCave);
        yield return null;
        for (float t = 1f; t > 0f; t -= Time.deltaTime / 0.5f)
        {
            SetFade(fade, t);
            yield return null;
        }
        SetFade(fade, 0f);
        s_Ready = Time.time + 2f;
        s_Busy = false;
    }

    // a black card right in front of your eyes
    Renderer Fade()
    {
        if (!s_Fade)
        {
            var cam = Camera.main ? Camera.main.transform : m_Loco.head;
            s_Fade = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(s_Fade.GetComponent<Collider>());
            s_Fade.name = "Cave Fade";
            s_Fade.transform.SetParent(cam, false);
            s_Fade.transform.localPosition = new Vector3(0f, 0f, 0.12f);
            s_Fade.transform.localScale = new Vector3(1f, 1f, 1f);
            s_FadeMat = new Material(fadeMaterial ? fadeMaterial : new Material(Shader.Find("Sprites/Default")));
            s_FadeMat.renderQueue = 4000;
            s_Fade.GetComponent<Renderer>().sharedMaterial = s_FadeMat;
            s_Fade.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        return s_Fade.GetComponent<Renderer>();
    }

    static void SetFade(Renderer r, float a)
    {
        if (!r) return;
        r.enabled = a > 0.001f;
        s_FadeMat.color = new Color(0f, 0f, 0f, Mathf.Clamp01(a));
    }
}

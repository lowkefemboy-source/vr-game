using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Real-time planar mirror for VR (built-in render pipeline). Renders a reflection for each eye
/// so it looks right in the headset. Put it on a Quad that uses the "Gorilla/VRMirror" shader.
/// The Quad's visible side faces its local -Z.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Renderer))]
public class VRMirror : MonoBehaviour
{
    [Tooltip("Layers the mirror shows.")]
    public LayerMask reflectLayers = -1;
    [Tooltip("Mirror resolution compared to the eye resolution. Lower = faster.")]
    [Range(0.25f, 1f)] public float resolutionScale = 0.6f;
    public float clipPlaneOffset = 0.01f;

    static readonly int LeftId = Shader.PropertyToID("_LeftEyeTex");
    static readonly int RightId = Shader.PropertyToID("_RightEyeTex");
    static bool s_Rendering;

    Camera m_Camera;
    RenderTexture m_Left, m_Right;
    Renderer m_Renderer;
    MaterialPropertyBlock m_Block;

    void OnEnable()
    {
        m_Renderer = GetComponent<Renderer>();
        m_Block = new MaterialPropertyBlock();
    }

    void OnDisable()
    {
        Release(ref m_Left);
        Release(ref m_Right);
        if (m_Camera) DestroyImmediate(m_Camera.gameObject);
    }

    void OnWillRenderObject()
    {
        var cam = Camera.current;
        if (!enabled || !cam || cam == m_Camera || s_Rendering) return;
        if (cam.cameraType == CameraType.Reflection || cam.cameraType == CameraType.Preview) return;

        s_Rendering = true;
        try
        {
            bool stereo = cam.stereoEnabled;
            int w = stereo ? XRSettings.eyeTextureWidth : cam.pixelWidth;
            int h = stereo ? XRSettings.eyeTextureHeight : cam.pixelHeight;
            w = Mathf.Max(64, (int)(w * resolutionScale));
            h = Mathf.Max(64, (int)(h * resolutionScale));
            EnsureCamera(cam);
            Ensure(ref m_Left, w, h);
            if (stereo)
            {
                Ensure(ref m_Right, w, h);
                RenderEye(cam.GetStereoViewMatrix(Camera.StereoscopicEye.Left),
                          cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left), m_Left);
                RenderEye(cam.GetStereoViewMatrix(Camera.StereoscopicEye.Right),
                          cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right), m_Right);
            }
            else
            {
                RenderEye(cam.worldToCameraMatrix, cam.projectionMatrix, m_Left);
            }
            m_Renderer.GetPropertyBlock(m_Block);
            m_Block.SetTexture(LeftId, m_Left);
            m_Block.SetTexture(RightId, stereo ? m_Right : m_Left);
            m_Renderer.SetPropertyBlock(m_Block);
        }
        finally
        {
            s_Rendering = false;
        }
    }

    void RenderEye(Matrix4x4 view, Matrix4x4 projection, RenderTexture target)
    {
        Vector3 pos = transform.position;
        Vector3 normal = -transform.forward;   // the Quad's visible side
        float d = -Vector3.Dot(normal, pos) - clipPlaneOffset;
        Matrix4x4 reflection = ReflectionMatrix(new Vector4(normal.x, normal.y, normal.z, d));

        Matrix4x4 eyeToWorld = view.inverse;
        m_Camera.transform.position = reflection.MultiplyPoint(eyeToWorld.MultiplyPoint(Vector3.zero));
        m_Camera.worldToCameraMatrix = view * reflection;
        m_Camera.projectionMatrix = projection;
        m_Camera.projectionMatrix = m_Camera.CalculateObliqueMatrix(CameraSpacePlane(m_Camera.worldToCameraMatrix, pos, normal));
        m_Camera.cullingMask = reflectLayers;
        m_Camera.targetTexture = target;

        bool oldCulling = GL.invertCulling;
        GL.invertCulling = !oldCulling;
        m_Camera.Render();
        GL.invertCulling = oldCulling;
    }

    void EnsureCamera(Camera source)
    {
        if (m_Camera) return;
        var go = new GameObject("Mirror Camera (" + name + ")") { hideFlags = HideFlags.HideAndDontSave };
        m_Camera = go.AddComponent<Camera>();
        m_Camera.CopyFrom(source);
        m_Camera.enabled = false;
        m_Camera.stereoTargetEye = StereoTargetEyeMask.None;
        m_Camera.cameraType = CameraType.Reflection;
        m_Camera.allowMSAA = false;
    }

    static void Ensure(ref RenderTexture rt, int w, int h)
    {
        if (rt && rt.width == w && rt.height == h) return;
        Release(ref rt);
        rt = new RenderTexture(w, h, 24) { name = "MirrorEye", hideFlags = HideFlags.DontSave };
        rt.Create();
    }

    static void Release(ref RenderTexture rt)
    {
        if (!rt) return;
        rt.Release();
        DestroyImmediate(rt);
        rt = null;
    }

    Vector4 CameraSpacePlane(Matrix4x4 worldToCamera, Vector3 pos, Vector3 normal)
    {
        Vector3 cpos = worldToCamera.MultiplyPoint(pos + normal * clipPlaneOffset);
        Vector3 cnormal = worldToCamera.MultiplyVector(normal).normalized;
        return new Vector4(cnormal.x, cnormal.y, cnormal.z, -Vector3.Dot(cpos, cnormal));
    }

    static Matrix4x4 ReflectionMatrix(Vector4 p)
    {
        var m = Matrix4x4.identity;
        m.m00 = 1f - 2f * p.x * p.x; m.m01 = -2f * p.x * p.y;      m.m02 = -2f * p.x * p.z;      m.m03 = -2f * p.w * p.x;
        m.m10 = -2f * p.y * p.x;      m.m11 = 1f - 2f * p.y * p.y; m.m12 = -2f * p.y * p.z;      m.m13 = -2f * p.w * p.y;
        m.m20 = -2f * p.z * p.x;      m.m21 = -2f * p.z * p.y;      m.m22 = 1f - 2f * p.z * p.z; m.m23 = -2f * p.w * p.z;
        return m;
    }
}

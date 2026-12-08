using UnityEngine;

/// <summary>
/// A vein of ore in the cave wall. Punch it or hit it with a pickaxe: it chips (sparks, dust, a clink you can feel),
/// and when it has taken enough it cracks apart into pieces of ore and leaves a stub of rock that grows back later.
/// Some ores are too hard for fists or a weak pickaxe. What it can take is decided by CaveWorld (one place for
/// everyone online, so a vein only ever breaks once).
/// </summary>
public class OreNode : MonoBehaviour
{
    public int id;
    public Ore ore;
    public Renderer full;
    public GameObject stub;
    public Collider solid;
    public Collider detect;
    [Tooltip("The direction the ore faces in the mesh (out of the wall).")]
    public Vector3 outLocal = Vector3.right;

    ParticleSystem m_Chips;
    float m_Shake;
    Vector3 m_Rest;

    public bool Broken { get; private set; }
    public Vector3 Out => transform.TransformDirection(outLocal).normalized;

    void Start()
    {
        m_Rest = full ? full.transform.localPosition : Vector3.zero;
        if (stub) stub.SetActive(false);
    }

    /// <summary>Feedback on the machine that hit it: chips fly, a clink or a thud, a tiny shake.</summary>
    public void Chip(Vector3 point, float strength, bool tooHard)
    {
        if (!m_Chips) m_Chips = MakeChips();
        m_Chips.transform.position = point;
        m_Chips.transform.rotation = Quaternion.LookRotation(Out);
        var main = m_Chips.main;
        main.startColor = tooHard ? new Color(0.45f, 0.42f, 0.4f) : Color.Lerp(new Color(0.5f, 0.47f, 0.43f), CaveSave.Colors[(int)ore], 0.5f);
        m_Chips.Emit(tooHard ? 4 : 6 + Mathf.RoundToInt(strength * 2f));
        CaveAudio.Play(tooHard ? CaveSound.Thud : CaveSound.Clink, point, Mathf.Clamp01(0.4f + strength * 0.12f), tooHard ? 0.8f : Random.Range(0.9f, 1.15f));
        m_Shake = 0.12f;
    }

    void Update()
    {
        if (m_Shake <= 0f || !full) return;
        m_Shake -= Time.deltaTime;
        full.transform.localPosition = m_Rest + Random.insideUnitSphere * 0.008f * (m_Shake / 0.12f);
        if (m_Shake <= 0f) full.transform.localPosition = m_Rest;
    }

    public void ShowBroken(bool withEffects)
    {
        if (Broken) return;
        Broken = true;
        if (full) full.enabled = false;
        if (stub) stub.SetActive(true);
        if (detect) detect.enabled = false;
        if (!withEffects) return;
        if (!m_Chips) m_Chips = MakeChips();
        m_Chips.transform.position = transform.position + Out * 0.2f;
        m_Chips.Emit(26);
        CaveAudio.Play(CaveSound.Break, transform.position, 1f, Random.Range(0.85f, 1.1f));
    }

    public void ShowIntact()
    {
        if (!Broken) return;
        Broken = false;
        if (full) full.enabled = true;
        if (stub) stub.SetActive(false);
        if (detect) detect.enabled = true;
    }

    ParticleSystem MakeChips()
    {
        var go = new GameObject("Chips");
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.045f);
        main.gravityModifier = 1.4f;
        main.maxParticles = 80;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission;
        em.rateOverTime = 0f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 40f;
        sh.radius = 0.05f;
        var col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.dampen = 0.5f;
        col.bounce = 0.3f;
        col.quality = ParticleSystemCollisionQuality.Low;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = CaveWorld.Instance ? CaveWorld.Instance.chunkMesh : null;
        r.sharedMaterial = CaveWorld.Instance ? CaveWorld.Instance.chipMaterial : null;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }
}

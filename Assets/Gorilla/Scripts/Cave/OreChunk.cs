using UnityEngine;

/// <summary>
/// A piece of ore that popped out of a broken vein. It tumbles to the floor and glints so you can find it in the
/// dark; reach for it and it goes in your backpack (online, only the first player to reach it gets it). Unclaimed
/// pieces crumble away after a while.
/// </summary>
public class OreChunk : MonoBehaviour
{
    public int id;
    public Ore ore;
    [System.NonSerialized] public float pendingUntil;          // asked to take it, waiting for the answer
    float m_Born;
    Transform m_FlyTo;
    float m_Fly;
    Light m_Glint;

    /// <summary>How big a piece of each ore is, in metres: gems are small, bones and fossils big.</summary>
    static readonly float[] Size = { 0.11f, 0.11f, 0.09f, 0.13f, 0.075f, 0.075f, 0.14f, 0.19f };

    public static OreChunk Spawn(int id, Ore ore, Vector3 at, Vector3 velocity, CaveWorld world)
    {
        var go = new GameObject("Ore " + CaveSave.Names[(int)ore]) { layer = 0 };
        go.transform.SetPositionAndRotation(at, Random.rotation);
        go.transform.localScale = Vector3.one * Size[(int)ore];
        go.AddComponent<MeshFilter>().sharedMesh = ItemMeshes.OrePiece(ore);           // each ore has its own shape
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = world.oreMaterials != null && (int)ore < world.oreMaterials.Length ? world.oreMaterials[(int)ore] : null;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var col = go.AddComponent<SphereCollider>();
        col.radius = ore == Ore.Bones ? 0.25f : 0.42f;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.3f;
        rb.linearDamping = 0.4f;
        rb.angularDamping = 1f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.linearVelocity = velocity;
        rb.angularVelocity = Random.insideUnitSphere * 8f;
        var c = go.AddComponent<OreChunk>();
        c.id = id;
        c.ore = ore;
        c.m_Born = Time.time;
        return c;
    }

    void Start()
    {
        // valuable pieces glint: a soft coloured glow you can see across a dark cave
        if (CaveSave.Price[(int)ore] < 25) return;
        var g = new GameObject("Glint");
        g.transform.SetParent(transform, false);
        m_Glint = g.AddComponent<Light>();
        m_Glint.type = LightType.Point;
        m_Glint.range = 0.9f;
        m_Glint.intensity = 0.6f;
        m_Glint.color = CaveSave.Colors[(int)ore];
        m_Glint.shadows = LightShadows.None;
        m_Glint.renderMode = LightRenderMode.ForceVertex;           // cheap on the Quest
    }

    public float Age => Time.time - m_Born;

    /// <summary>It's yours: it flies into your backpack (over your shoulder) and is gone.</summary>
    public void FlyTo(Transform target)
    {
        m_FlyTo = target;
        var rb = GetComponent<Rigidbody>();
        if (rb) rb.isKinematic = true;
        var col = GetComponent<Collider>();
        if (col) col.enabled = false;
    }

    void Update()
    {
        if (m_Glint) m_Glint.intensity = 0.45f + 0.25f * Mathf.Sin(Time.time * 5f + id);
        if (!m_FlyTo) return;
        m_Fly += Time.deltaTime * 4f;
        Vector3 goal = m_FlyTo.position - m_FlyTo.forward * 0.25f + Vector3.down * 0.25f;
        transform.position = Vector3.Lerp(transform.position, goal, Mathf.Clamp01(m_Fly));
        transform.localScale *= 0.92f;
        if (m_Fly >= 1f) Destroy(gameObject);
    }
}
